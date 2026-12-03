using System.Globalization;
using Eden.Data.Catalog;
using Eden.Data.World.Alliances;
using Eden.Data.World.Inventory;
using Eden.Data.World.Sovereignty;
using Eden.Data.World.Structures;
using Eden.Gameplay.Alliances;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Structures;
using Eden.Protocol.Tests.Alliances;
using Eden.Protocol.Tests.Sovereignty;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Structures;

public sealed class StructureAnchoringTests
{
    [Fact]
    public void FixedCelestialWarpInBlocksDeploymentBeyondTheMoonsPhysicalClearance()
    {
        using StructureTests.Fixture fixture = new(liveWorld: true);
        const int system = StructureTests.Fixture.SystemId;
        const int moon = 40087654;
        const int moonType = 52673;
        const int moonGroup = 8;
        const int radius = 100_000;
        var center = StructureTests.Fixture.Point;
        using (CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSql(
                $"""
                INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,Radius,OrbitId,X,Y,Z)
                VALUES ({moon},{system},{moonType},{moonGroup},{radius},NULL,{center.X},{center.Y},{center.Z})
                """
            );
        }
        var obstacle = new StaticSpaceObject(moon, moonType, moonGroup, (int)InventoryCategory.Celestial, 1, center, radius);
        var point = CelestialWarpPoint.Resolve(obstacle, center + new SpacePosition(100, 0, 0));
        Assert.True(point.DistanceTo(center) > 4_200_000);
        fixture.Db.Store.SetPosition(fixture.ShipId, point, system);
        long item = fixture.Item(35832);
        var failure = Assert.Throws<InvalidDataException>(() =>
            fixture.Structures.Deploy(fixture.PilotId, new(item, point, 0, "Warp-in reserve"))
        );
        Assert.Contains("celestial warp-in point", failure.Message);
        Assert.Empty(fixture.Structures.List(fixture.PilotId));
    }

    [Theory]
    [InlineData("{\"disallowedAnchorCategories\":[65]}")]
    [InlineData("{\"disallowedAnchorGroups\":[1657]}")]
    public void CatalogDeploymentRestrictionLeavesPackagedHullInCargo(string data)
    {
        using StructureTests.Fixture fixture = new(liveWorld: true);
        using (CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath, writable: true))
        {
            const string dataset = "client/solarsystemcontent";
            string key = StructureTests.Fixture.SystemId.ToString(CultureInfo.InvariantCulture);
            var existing = catalog.Set<SourceRecord>().Find(dataset, key);
            if (existing is null)
            {
                catalog.Add(
                    new SourceRecord
                    {
                        Dataset = dataset,
                        Key = key,
                        Data = data,
                    }
                );
            }
            else
            {
                existing.Data = data;
            }
            catalog.SaveChanges();
        }
        long item = fixture.Item(35832);
        var request = new StructureDeployment(item, StructureTests.Fixture.Point, 0, "Restricted");
        var failure = Assert.Throws<InvalidDataException>(() => fixture.Structures.Deploy(fixture.PilotId, request));
        Assert.Contains("cannot be deployed in this system", failure.Message);
        Assert.Empty(fixture.Structures.List(fixture.PilotId));
        Assert.Equal(1, LiveWorld.Find(fixture.Db.Path)!.Economy.Inspect(world => world.Set<OwnedItem>().Find(item)!.Quantity));
    }

    [Theory]
    [InlineData(false, false, false, 2)]
    [InlineData(false, true, false, 2)]
    [InlineData(false, true, true, 0)]
    [InlineData(true, true, true, 1)]
    public async Task SovereigntyControlsHostilePlacementAndPersistsAnchoringDeadline(
        bool friendly,
        bool highAdm,
        bool medium,
        int delayDays
    )
    {
        using StructureTests.Fixture fixture = new(liveWorld: true);
        PassiveCatalogFixture.LoadSovereignty(new WorldDatabase(fixture.Db.Path).CatalogPath);
        const int system = SovereigntyCaptureFixture.SystemId;
        const long claimant = SovereigntyCaptureFixture.OtherPilotId;
        int corporation = AllianceCreationTests.Corporation(fixture.Db, claimant, "Upwell Claimant", "UWC");
        int alliance = fixture
            .Db.Services.GetRequiredService<IAlliances>()
            .Create(claimant, new("Anchoring Sovereignty", "ANSV", "", ""))
            .Alliance.Id;
        fixture.Db.Store.SetPosition(fixture.ShipId, StructureTests.Fixture.Point, system);
        var live = LiveWorld.Find(fixture.Db.Path)!;
        using (var world = live.Economy.Begin(new(systems: [system])))
        {
            world.Add(
                new SavedSovereigntyClaim
                {
                    SystemId = system,
                    HubId = 9000000000,
                    AllianceId = alliance,
                    CorporationId = corporation,
                    ClaimedAt = fixture.Clock.Now - 8 * TimeSpan.TicksPerDay,
                }
            );
            if (friendly)
            {
                world.Add(new SavedAllianceMember { CorporationId = fixture.CorporationId, AllianceId = alliance });
            }
            if (highAdm)
            {
                world.Add(
                    new SavedSovereigntyActivity
                    {
                        SystemId = system,
                        UpdatedAt = fixture.Clock.Now,
                        MilitaryPoints = 2 * SovereigntyDevelopmentRules.LevelWidth,
                        IndustrialPoints = 3 * SovereigntyDevelopmentRules.LevelWidth,
                    }
                );
            }
            world.Commit();
        }
        long item = fixture.Item(medium ? 35832 : 35833);
        var request = new StructureDeployment(item, StructureTests.Fixture.Point, 0, "Sovereignty boundary");
        if (delayDays == 0)
        {
            var failure = Assert.Throws<InvalidDataException>(() => fixture.Structures.Deploy(fixture.PilotId, request));
            Assert.Contains("Activity Defense Multiplier", failure.Message);
            Assert.Empty(fixture.Structures.List(fixture.PilotId));
            return;
        }
        var structure = fixture.Structures.Deploy(fixture.PilotId, request).Structure;
        long initialEnd = fixture.Clock.Now + StructureRules.InitialAnchorRepairDuration;
        Assert.Equal(StructureState.AnchorVulnerable, structure.State);
        Assert.Equal(initialEnd, structure.StateEndsAt);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(StructureRules.InitialAnchorRepairDuration));
        structure = fixture.Structures.Read(fixture.PilotId, structure.Id)!;
        long deadline = initialEnd + delayDays * TimeSpan.TicksPerDay;
        Assert.Equal(StructureState.Anchoring, structure.State);
        Assert.Equal(deadline, structure.StateEndsAt);
        await live.FlushAsync();
        string checkpoint = Path.Combine(Path.GetDirectoryName(fixture.Db.Path)!, "upwell-anchoring-checkpoint.sqlite");
        File.Copy(fixture.Db.Path, checkpoint);
        using WorldDbContext saved = new(checkpoint);
        Assert.Equal(deadline, saved.Set<SavedStructure>().Find(structure.Id)!.StateEndsAt);
    }

    [Theory]
    [InlineData(InventoryFlag.FleetHangar)]
    [InlineData(InventoryFlag.InfrastructureHold)]
    public void DeploymentConsumesOneHullFromTheSelectedShipHold(InventoryFlag hold)
    {
        using StructureTests.Fixture fixture = new(liveWorld: true);
        long item = fixture.Item(35832, 2);
        var live = LiveWorld.Find(fixture.Db.Path)!;
        using (var world = live.Economy.Begin(new(pilots: [fixture.PilotId])))
        {
            world.Set<OwnedItem>().Find(item)!.FlagId = (int)hold;
            world.Commit();
        }
        fixture.Structures.Deploy(fixture.PilotId, new(item, StructureTests.Fixture.Point, 0, "Hold deployment"));
        Assert.Equal(
            (1, (int)hold),
            live.Economy.Inspect(world =>
            {
                var remaining = world.Set<OwnedItem>().Find(item)!;
                return (remaining.Quantity, remaining.FlagId);
            })
        );
    }

    [Theory]
    [InlineData(1408, 10, InventoryCategory.Celestial, false, 100_000_000)]
    [InlineData(1657, 8, InventoryCategory.Celestial, false, 4_000_000)]
    [InlineData(1406, 8, InventoryCategory.Celestial, true, 1_000_000)]
    [InlineData(2017, 2016, InventoryCategory.Structure, false, 200_000)]
    [InlineData(1408, 1012, InventoryCategory.SovereigntyStructure, false, 10_000_000)]
    public void PinnedPlacementUsesGroupRangesAndMiningBeaconException(
        int structureGroup,
        int obstacleGroup,
        InventoryCategory category,
        bool onMoonMiningPoint,
        double expected
    ) => Assert.Equal(expected, StructureRules.DeploymentSeparation(structureGroup, obstacleGroup, (int)category, onMoonMiningPoint));
}
