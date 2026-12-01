using Eden.Data.World.Inventory;
using Eden.Data.World.Propulsion;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Tests.Combat;
using Eden.World.Catalog;
using Eden.World.Propulsion;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Propulsion;

public sealed class InterdictionDeployableTests
{
    private const int Small = 12198;
    private static readonly SpacePosition s_site = new(900_000_000, 0, 0);
    private static readonly SpacePosition s_destination = s_site + new SpacePosition(1_000_000, 0, 0);

    [Fact]
    public void MobileDisruptorLaunchAnchoringScoopAndCheckpointUseExactDeadlines()
    {
        using var fixture = InterdictionTests.Prepare();
        fixture.Train(CargoContainerAnchorRules.AnchoringSkill, 5);
        fixture.Train(3435, 5);
        long ship = fixture.ShipId;
        long stack = fixture.Grant(Small, 2, cargo: true);
        int system = fixture.Db.Store.FindPilot(1000001)!.SystemId;
        fixture.Db.Store.SetPosition(ship, s_site, system);
        using LiveWorld live = new(new(fixture.Db.Path), fixture.Clock, _ => { });
        var travel = fixture.Db.Services.GetRequiredService<IPilotCapitalTravel>();
        var interdiction = fixture.Db.Services.GetRequiredService<IPilotInterdiction>();
        long pilot = fixture.PilotId;
        var deployment = travel.Deploy(pilot, ship, [stack], new(1, 0, 0));
        long id = deployment.Launched[stack];
        Assert.Equal(1, Assert.Single(deployment.Changes).Item.Quantity);
        Assert.Equal(fixture.Clock.Now + 2 * TimeSpan.TicksPerDay, Contact().CynoDeployable!.ExpiresAt);
        Assert.False(Blocked());
        Assert.False(Contact().CynoDeployable!.InterdictionAnchoring!.Fixed);
        travel.SetDisruptorAnchoring(pilot, ship, id, true);
        Assert.True(Contact().CynoDeployable!.InterdictionAnchoring!.Anchoring);
        Assert.Throws<InvalidDataException>(() => travel.ScoopDisruptor(pilot, ship, id, InventoryFlag.Cargo));
        Assert.Throws<InvalidDataException>(() => travel.SetDisruptorAnchoring(pilot, ship, id, false));
        fixture.Clock.AdvanceWallTime(TimeSpan.FromMinutes(2) - TimeSpan.FromTicks(1));
        Assert.False(Blocked());
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.True(Blocked());
        var contact = Contact();
        Assert.True(contact.CynoDeployable!.InterdictionAnchoring!.Fixed);
        Assert.False(contact.IsGlobal);
        Assert.Equal(id, interdiction.Resolve(ship, system, s_site, s_destination, fixture.Clock.Now).FieldId);
        using (var metrics = SessionPerformance.Begin("warmed mobile bubble", _ => { }, force: true)!)
        {
            Assert.True(Blocked());
            Assert.True(Blocked());
            Assert.Equal(0, metrics.Commands);
            Assert.Equal(0, metrics.Connections);
            Assert.Equal(0, metrics.FittingCalculations);
        }
        travel.SetDisruptorAnchoring(pilot, ship, id, false);
        Assert.False(Contact().CynoDeployable!.InterdictionAnchoring!.Anchoring);
        using (var snapshot = live.CaptureSnapshot())
        {
            Assert.NotNull(snapshot);
            snapshot.Project();
            string copy = Path.Combine(Path.GetDirectoryName(fixture.Db.Path)!, "mobile-reopened.sqlite");
            using (var output = WorldConnections.FileConnection(copy))
            {
                output.Open();
                snapshot.Database.BackupDatabase(output);
            }
            using LiveWorld reopened = new(new(copy), fixture.Clock, _ => { });
            Assert.True(new PilotInterdictionStore(new(copy)).Resolve(ship, system, s_site, s_destination, fixture.Clock.Now).Blocked);
        }
        Assert.True(Blocked());
        fixture.Clock.AdvanceWallTime(TimeSpan.FromMinutes(2));
        Assert.False(Blocked());
        var scooped = travel.ScoopDisruptor(pilot, ship, id, InventoryFlag.Cargo);
        Assert.Equal(id, scooped.Item.Id);
        Assert.Equal(Small, scooped.Item.TypeId);
        Assert.Empty(travel.Deployables(system));
        Assert.Throws<InvalidDataException>(() => travel.ScoopDisruptor(pilot, ship, id, InventoryFlag.Cargo));

        bool Blocked() => interdiction.Resolve(ship, system, s_site, s_destination, fixture.Clock.Now).Blocked;
        StaticSpaceObject Contact() => Assert.Single(travel.Deployables(system));
    }

    [Fact]
    public void StasisProbeRefreshesOneSpeedModifierAcrossLauncherLossAndExactExpiry()
    {
        using var fixture = InterdictionTests.Prepare();
        long ship = fixture.ShipId;
        long launcher = fixture.Fit(InterdictionTests.Launcher);
        InterdictionTests.Load(fixture, launcher, InterdictionRules.WebificationProbe);
        int system = fixture.Db.Store.FindPilot(1000001)!.SystemId;
        fixture.Db.Store.SetPosition(ship, s_site, system);
        using LiveWorld live = new(new(fixture.Db.Path), fixture.Clock, _ => { });
        var affected = fixture.Db.Services.GetRequiredService<IPilotElectronicWarfare>();
        var interdiction = fixture.Db.Services.GetRequiredService<IPilotInterdiction>();
        var area = fixture.Db.Services.GetRequiredService<IPilotAreaWeapons>();
        double speed = Speed();
        var first = interdiction.Launch(fixture.PilotId, ship, launcher, fixture.Clock.Now);
        Assert.Equal(2, first.Magazine!.Current!.Quantity);
        var contact = Assert.Single(interdiction.Contacts(system, fixture.Clock.Now));
        Assert.Equal(InterdictionRules.WebificationProbeGroup, contact.GroupId);
        Assert.Equal(fixture.Clock.Now + 2 * TimeSpan.TicksPerSecond, contact.InterdictionExpiresAt);
        Assert.Null(contact.InterdictionStartedAt);
        Assert.False(interdiction.Resolve(ship, system, s_site, s_destination, fixture.Clock.Now).Blocked);
        using (var metrics = SessionPerformance.Begin("pending web probe", _ => { }, force: true)!)
        {
            for (int turn = 0; turn < 3; turn++)
            {
                area.Advance(system, fixture.Clock.Now);
                Assert.Single(interdiction.Contacts(system, fixture.Clock.Now));
                Assert.Empty(affected.Incoming(ship));
            }
            Assert.Equal(0, metrics.Commands);
            Assert.Equal(0, metrics.Connections);
            Assert.Equal(0, metrics.FittingCalculations);
        }
        fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(2) - TimeSpan.FromTicks(1));
        area.Advance(system, fixture.Clock.Now);
        Assert.Empty(affected.Incoming(ship));
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        area.Advance(system, fixture.Clock.Now);
        Assert.Empty(interdiction.Contacts(system, fixture.Clock.Now));
        var effect = Assert.Single(affected.Incoming(ship));
        Assert.Equal(-20, effect.Applied!.WebPercent);
        Assert.Equal(speed * 0.8, Speed(), 5);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(3));
        interdiction.Launch(fixture.PilotId, ship, launcher, fixture.Clock.Now);
        using (var transaction = live.Economy.Begin(new(ships: [ship])))
        {
            transaction.Remove(transaction.Set<OwnedItem>().Find(launcher)!);
            transaction.Commit();
        }
        fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(2));
        area.Advance(system, fixture.Clock.Now);
        area.Advance(system, fixture.Clock.Now);
        var refreshed = Assert.Single(affected.Incoming(ship));
        Assert.Equal(effect.Module.ItemId, refreshed.Module.ItemId);
        Assert.Equal(fixture.Clock.Now + TimeSpan.FromSeconds(30).Ticks, refreshed.ExpiresAt);
        Assert.Equal(speed * 0.8, Speed(), 5);
        using (var snapshot = live.CaptureSnapshot())
        {
            Assert.NotNull(snapshot);
            snapshot.Project();
            using WorldDbContext saved = new(snapshot.Database);
            Assert.Equal(refreshed.ExpiresAt, Assert.Single(saved.Set<SavedWebification>()).ExpiresAt);
            Assert.Empty(saved.Set<SavedInterdictionField>());
            string copy = Path.Combine(Path.GetDirectoryName(fixture.Db.Path)!, "web-reopened.sqlite");
            using (var output = WorldConnections.FileConnection(copy))
            {
                output.Open();
                snapshot.Database.BackupDatabase(output);
            }
            using LiveWorld reopened = new(new(copy), fixture.Clock, _ => { });
            var reloaded = reopened.Economy.Inspect(world => Eden.World.Combat.PlayerEwarStore.Active(world, ship));
            Assert.Equal(refreshed, Assert.Single(reloaded));
        }
        fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(30) - TimeSpan.FromTicks(1));
        Assert.Equal(speed * 0.8, Speed(), 5);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.Equal(speed, Speed(), 5);
        Assert.Empty(affected.Incoming(ship));
        using (var metrics = SessionPerformance.Begin("settled web probe", _ => { }, force: true)!)
        {
            area.Advance(system, fixture.Clock.Now);
            Assert.Empty(interdiction.Contacts(system, fixture.Clock.Now));
            Assert.Empty(affected.Incoming(ship));
            Assert.Equal(0, metrics.Commands);
            Assert.Equal(0, metrics.Connections);
            Assert.Equal(0, metrics.FittingCalculations);
        }

        double Speed() =>
            LiveWorld.Execute(
                fixture.Db.Path,
                system,
                () => fixture.Fitting.ShipAttributes(fixture.PilotId)[DogmaAttributeId.MaxVelocity],
                "web speed"
            );
    }

    [Fact]
    public void MissilesDamageAnAnchoredDisruptorAndDestructionClearsItsField()
    {
        const int launcherType = 499;
        const int chargeType = 212;
        using var fixture = MissileCombatTests.Prepare(launcherType, chargeType);
        PassiveCatalogFixture.LoadInterdiction(fixture.CatalogPath);
        fixture.Train(CargoContainerAnchorRules.AnchoringSkill, 5);
        fixture.Train(3435, 5);
        long ship = fixture.ShipId;
        long module = MissileCombatTests.Load(fixture, launcherType, chargeType);
        int system = fixture.Db.Store.FindPilot(1000001)!.SystemId;
        using (CatalogDbContext catalog = new(fixture.CatalogPath, writable: true))
        {
            const string security = "{\"securityStatus\":0}";
            catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ('client/systems',{system.ToString()},{security})");
        }
        long stack = fixture.Grant(Small, cargo: true);
        fixture.Db.Store.SetPosition(ship, s_site, system);
        using LiveWorld live = new(new(fixture.Db.Path), fixture.Clock, _ => { });
        var travel = fixture.Db.Services.GetRequiredService<IPilotCapitalTravel>();
        var interdiction = fixture.Db.Services.GetRequiredService<IPilotInterdiction>();
        long id = travel.Deploy(fixture.PilotId, ship, [stack], new(1, 0, 0)).Launched[stack];
        travel.SetDisruptorAnchoring(fixture.PilotId, ship, id, true);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromMinutes(2));
        Assert.True(interdiction.Resolve(ship, system, s_site, s_destination, fixture.Clock.Now).Blocked);
        using (var action = live.Economy.Begin(new(systems: [system])))
        {
            var row = action.Set<Eden.Data.World.Flight.SavedCynoDeployable>().Find(id)!;
            (row.Shield, row.Armor, row.Structure, row.DamagedAt) = (0, 0, 1, fixture.Clock.Now);
            action.Commit();
        }
        var missiles = MissileCombatTests.Missiles(fixture);
        var launch = MissileCombatTests.Launch(fixture, module, id);
        for (int i = 0; i < 4 && !missiles.Impacted(launch.Projectile.Id); i++)
        {
            fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
            missiles.Advance(system, fixture.Clock.Now);
        }
        var hit = Assert.Single(missiles.TakeImpacts(fixture.PilotId));
        Assert.True(hit.Destroyed);
        Assert.Equal(id, hit.TargetId);
        Assert.Empty(travel.Deployables(system));
        Assert.False(interdiction.Resolve(ship, system, s_site, s_destination, fixture.Clock.Now).Blocked);
    }
}
