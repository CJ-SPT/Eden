using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Structures;
using Eden.Server;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Sovereignty;

public sealed class SovereigntyMigrationTests
{
    [Fact]
    public async Task Version288UpgradePreservesExistingSkyhookAndItsDefaultCollectionRights()
    {
        using SovereigntyCaptureFixture fixture = new();
        long pilot = SovereigntyCaptureFixture.PilotId;
        var skyhook = SovereigntyUpgradeTests.Deploy(fixture, workforce: false);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromHours(2));
        var before = fixture.World.Services.GetRequiredService<ISovereigntyResources>().Skyhook(pilot, skyhook.Id);
        Assert.True(before.Secured > 0);
        await fixture.Live.FlushAsync();
        fixture.World.Services.Dispose();
        using (WorldDbContext old = new(fixture.World.Path))
        {
            old.Database.ExecuteSqlRaw("ALTER TABLE WorldSovereigntySkyhook DROP COLUMN CollectionAccessGroupId; PRAGMA user_version=288;");
        }
        WorldInitialization.Initialize(new(fixture.World.Path));
        using var reopened = ServerServices.Build(new(fixture.World.Path), fixture.Clock, liveWorld: true);
        var resources = reopened.GetRequiredService<ISovereigntyResources>();
        Assert.Equal(before.Secured, resources.Skyhook(pilot, skyhook.Id).Secured);
        Assert.True(resources.CanCollectSkyhookReagents(pilot, skyhook.Id));
        Assert.False(resources.CanCollectSkyhookReagents(SovereigntyCaptureFixture.OtherPilotId, skyhook.Id));
    }

    [Fact]
    public async Task Version287UpgradeKeepsHubFuelAndDefaultsToNoAccessGroup()
    {
        using SovereigntyCaptureFixture fixture = new();
        long hub = SovereigntyUpgradeTests.Claim(fixture);
        SovereigntyUpgradeTests.MoveToHub(fixture, hub);
        long pilot = SovereigntyCaptureFixture.PilotId;
        var resources = fixture.World.Services.GetRequiredService<ISovereigntyResources>();
        resources.AddFuel(pilot, hub, fixture.Grant(81143, 10), 10);
        await fixture.Live.FlushAsync();
        fixture.World.Services.Dispose();
        using (WorldDbContext old = new(fixture.World.Path))
        {
            old.Database.ExecuteSqlRaw("ALTER TABLE WorldSovereigntyResourceHub DROP COLUMN FuelAccessGroupId; PRAGMA user_version=287;");
        }
        WorldInitialization.Initialize(new(fixture.World.Path));
        using var reopened = ServerServices.Build(new(fixture.World.Path), fixture.Clock, liveWorld: true);
        resources = reopened.GetRequiredService<ISovereigntyResources>();
        Assert.Null(resources.FuelAccessGroup(pilot, SovereigntyCaptureFixture.SystemId));
        Assert.Equal(10, Assert.Single(resources.Read(pilot, hub).Allocation.Fuels).Amount);
    }

    [Fact]
    public async Task Version180UpgradePreservesNeutralHubFuelAndPaidReservation()
    {
        using SovereigntyCaptureFixture fixture = new();
        long module = fixture.Fit();
        long fuel = fixture.Grant(SovereigntyCaptureFixture.Strontium, 2);
        long hub = fixture.Deploy();
        fixture.Lock(hub);
        long ship = fixture.Ship();
        var cycle = fixture.Entosis.Activate(SovereigntyCaptureFixture.PilotId, ship, module, hub, 10, fixture.Clock.Now).Cycle;
        await fixture.Live.FlushAsync();
        fixture.World.Services.Dispose();
        using (WorldDbContext old = new(fixture.World.Path))
        {
            old.Database.ExecuteSqlRaw(
                """
                DROP TABLE WorldSovereigntyConflict;
                DROP TABLE WorldSovereigntyPrime;
                DROP TABLE WorldSovereigntyNode;
                PRAGMA user_version=180;
                """
            );
        }
        WorldInitialization.Initialize(new(fixture.World.Path));
        using var services = ServerServices.Build(new(fixture.World.Path), fixture.Clock, liveWorld: true);
        var entosis = services.GetRequiredService<IPilotEntosis>();
        Assert.Equal(hub, entosis.Hub(SovereigntyCaptureFixture.SystemId)!.HubId);
        Assert.Equal(EntosisRules.NeutralCorporationId, entosis.Hub(SovereigntyCaptureFixture.SystemId)!.CorporationId);
        Assert.True(entosis.TravelLocked(ship, fixture.Clock.Now));
        Assert.Equal(cycle.EndsAt, Assert.Single(entosis.Cycles(SovereigntyCaptureFixture.PilotId)).EndsAt);
        var live = services.GetRequiredService<Eden.World.Runtime.LiveWorld>();
        Assert.Equal(1, live.Economy.Inspect(world => world.Set<OwnedItem>().Find(fuel)!.Quantity));
        Assert.Null(services.GetRequiredService<ISovereignty>().Read(SovereigntyCaptureFixture.SystemId));
    }

    [Fact]
    public async Task LegacyGenericHubsBecomeRecoverableWithoutGrantingClaimsOrDuplicatingInventory()
    {
        using SovereigntyCaptureFixture fixture = new(hull: 20183);
        long legacy = StructureRules.FirstStructureId + 50;
        SpacePosition point = new(2_000_000_000, 0, 0);
        fixture.Position(point);
        using (var action = fixture.Live.Economy.Begin(TransactionParticipants.None))
        {
            action.Add(
                new SavedStructure
                {
                    Id = legacy,
                    TypeId = EntosisRules.HubTypeId,
                    Name = "Legacy Hub",
                    CorporationId = fixture.CorporationId,
                    SystemId = SovereigntyCaptureFixture.SystemId,
                    X = point.X,
                    State = StructureState.ShieldVulnerable,
                    StateStartedAt = fixture.Clock.Now,
                    DeployedAt = fixture.Clock.Now,
                }
            );
            action.Commit();
        }
        await fixture.Live.FlushAsync();
        fixture.World.Services.Dispose();
        using (WorldDbContext version = new(fixture.World.Path))
        {
            version.Database.ExecuteSqlRaw("PRAGMA user_version=179;");
        }
        WorldInitialization.Initialize(new(fixture.World.Path));
        using var reopened = ServerServices.Build(new(fixture.World.Path), fixture.Clock, liveWorld: true);
        var structures = reopened.GetRequiredService<IPilotStructures>();
        var old = structures.Read(SovereigntyCaptureFixture.PilotId, legacy)!;
        Assert.Equal(StructureState.Unanchored, old.State);
        Assert.Equal(fixture.CorporationId, old.CorporationId);
        Assert.Null(reopened.GetRequiredService<IPilotEntosis>().Hub(SovereigntyCaptureFixture.SystemId));
        Assert.Null(reopened.GetRequiredService<ISovereignty>().Read(SovereigntyCaptureFixture.SystemId));
        structures.Recover(SovereigntyCaptureFixture.PilotId, legacy);
        Assert.Throws<InvalidDataException>(() => structures.Recover(SovereigntyCaptureFixture.PilotId, legacy));
        var live = reopened.GetRequiredService<Eden.World.Runtime.LiveWorld>();
        Assert.Equal(
            1,
            live.Economy.Inspect(world => world.Filter<OwnedItem>(row => row.TypeId == EntosisRules.HubTypeId).Sum(row => row.Quantity))
        );
        await live.FlushAsync();
    }
}
