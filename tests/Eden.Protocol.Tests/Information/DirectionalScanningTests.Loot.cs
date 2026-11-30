using Eden.Data.World.Planetary;
using Eden.Data.World.Structures;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Information;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Planetary;
using Eden.Gameplay.Structures;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Information;

public sealed partial class InformationTests
{
    [Fact]
    public void DirectionalScanWarmCacheFindsHangarAndPlanetaryLootUntilExactExpiry()
    {
        using Fixture f = Prepare();
        PassiveCatalogFixture.LoadPlanetary(f.CatalogPath);
        Space(f);
        var observer = f.Db.Store.FindPilot(1000001)!;
        var owner = f.Db.Store.FindPilot(1000002)!;
        var hangarPosition = observer.Position! + new SpacePosition(400_000, 1000, 0);
        var launchPosition = observer.Position! + new SpacePosition(500_000, 5000, 0);
        const long hangar = AssetSafetyRules.FirstLootContainerId;
        const int launch = (int)PlanetaryRules.FirstLaunchId + 1;
        const string hangarName = "Refinery assets";
        long start = f.Clock.Now;
        long hangarExpiry = start + TimeSpan.TicksPerMinute;
        long launchExpiry = hangarExpiry + TimeSpan.TicksPerMinute;
        int system = observer.SystemId;
        var scan = Store(f);
        using LiveWorld live = new(f.Db.Services.GetRequiredService<WorldDatabase>(), f.Clock, combatObjects: false);
        Assert.DoesNotContain(Scan(start), item => item.Id == hangar || item.Id == launch);
        using (var world = live.Economy.Begin(new(pilots: [owner.PilotId], systems: [system])))
        {
            world.Add(
                new SavedStructureLoot
                {
                    Id = hangar,
                    StructureId = StructureRules.FirstStructureId,
                    OwnerId = owner.PilotId,
                    CorporationId = owner.CorpId,
                    SystemId = system,
                    Name = hangarName,
                    X = hangarPosition.X,
                    Y = hangarPosition.Y,
                    Z = hangarPosition.Z,
                    ExpiresAt = hangarExpiry,
                }
            );
            world.Commit();
        }
        DirectionalScanContact expectedHangar = new(
            hangar,
            AssetSafetyRules.HangarContainerType,
            JetcanRules.GroupId,
            hangarName,
            hangarPosition
        );
        Assert.Equal(expectedHangar, Assert.Single(Scan(start), item => item.Id == hangar));
        Assert.DoesNotContain(Scan(start), item => item.Id == launch);

        using (var world = live.Economy.Begin(new(pilots: [owner.PilotId], systems: [system])))
        {
            world.Add(
                new SavedPlanetaryLaunch
                {
                    Id = launch,
                    PilotId = owner.PilotId,
                    PlanetId = Eden.Protocol.Tests.Planetary.PlanetaryIndustryTests.PlanetId,
                    SystemId = system,
                    CreatedAt = start,
                    X = launchPosition.X,
                    Y = launchPosition.Y,
                    Z = launchPosition.Z,
                    ExpiresAt = launchExpiry,
                }
            );
            world.Commit();
        }
        DirectionalScanContact expectedLaunch = new(
            launch,
            PlanetaryRules.LaunchContainerType,
            JetcanRules.GroupId,
            "Planetary Launch Container",
            launchPosition
        );
        Assert.Equal(expectedLaunch, Assert.Single(Scan(start), item => item.Id == launch));
        Assert.Equal(expectedHangar, Assert.Single(Scan(hangarExpiry - 1), item => item.Id == hangar));
        Assert.DoesNotContain(Scan(hangarExpiry), item => item.Id == hangar);
        Assert.Equal(expectedLaunch, Assert.Single(Scan(launchExpiry - 1), item => item.Id == launch));
        Assert.DoesNotContain(Scan(launchExpiry), item => item.Id == launch);

        IReadOnlyList<DirectionalScanContact> Scan(long at) => scan.Directional(observer.PilotId, Math.PI / 4, 1_000_000, new(1, 0, 0), at);
    }
}
