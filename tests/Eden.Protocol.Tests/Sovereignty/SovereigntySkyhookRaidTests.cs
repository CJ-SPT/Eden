using Eden.Data.World.Inventory;
using Eden.Data.World.Sovereignty;
using Eden.Data.World.Structures;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Structures;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Eden.World.Structures;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Sovereignty;

public sealed class SovereigntySkyhookRaidTests
{
    private const long Owner = SovereigntyCaptureFixture.PilotId;
    private const long Raider = SovereigntyCaptureFixture.OtherPilotId;
    private const int System = SovereigntyCaptureFixture.SystemId;
    private static readonly DamageVector s_blow = new(100_000_000, 0, 0, 0);

    [Fact]
    public async Task NativeRaidSettlesSurplusExactlyOnceAndRetainsTheSecuredBayAfterCheckpoint()
    {
        using SovereigntyCaptureFixture fixture = new();
        var hook = SovereigntyUpgradeTests.Deploy(fixture, workforce: false);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromHours(3));
        var services = fixture.World.Services;
        var resources = services.GetRequiredService<ISovereigntyResources>();
        var contacts = services.GetRequiredService<IStructureContacts>();
        var wrecks = services.GetRequiredService<IWrecks>();
        var inbox = services.GetRequiredService<IPilotInbox>();
        long raiderShip = fixture.Ship(Raider);
        var database = new WorldDatabase(fixture.World.Path);
        using CatalogDbContext catalog = new(database.CatalogPath);
        var before = resources.Skyhook(Owner, hook.Id);
        Assert.True(before.Surplus > 0);
        var closed = Assert.Single(contacts.Contacts(System), row => row.SkyhookSilo?.SkyhookId == hook.Id);
        Assert.False(closed.SkyhookSilo!.Vulnerable);
        long silo = closed.Id;
        long start = fixture.Clock.Now;

        using (var action = fixture.Live.Economy.Begin(new(systems: [System])))
        {
            var row = action.Set<SavedSovereigntySkyhook>().Find(hook.Id)!;
            row.TheftStartsAt = start;
            action.Commit();
        }
        fixture.Position(closed.Position + new SpacePosition(1_000, 0, 0), Raider);
        using (var localObserver = services.GetRequiredService<IHumanPresence>().Select(Owner, System))
        using (CorporationTestClient client = new(fixture.World, 1000002))
        {
            client.Context.Flight.Snapshot();
            object?[] link = [silo, "linkWithShip", "InitiateLink"];
            Assert.IsType<PilotCallResult.Failure>(client.CallService("beyonce", "CallComponentFromClient", link));
            using (var action = fixture.Live.Economy.Begin(new(systems: [System], pilots: [Raider])))
            {
                var target = StructureCombatTargets.Find(action, catalog, silo, start)!;
                StructureCombatTargets.Check(action, catalog, target, start, Raider);
                var hit = StructureCombatTargets.Apply(action, catalog, target, new(27_200, 0, 0, 0), start, Attacker(fixture));
                Assert.True(hit.Health.Remaining.Fractions(hit.Health.Defense).Shield <= SkyhookRaidRules.LinkShieldFraction);
                Assert.False(hit.Destroyed);
                action.Commit();
            }

            Assert.Same(PilotCallResult.None, client.CallService("beyonce", "CallComponentFromClient", link));
            Assert.IsType<PilotCallResult.Failure>(client.CallService("beyonce", "CallComponentFromClient", link));
            Assert.Single(inbox.Read(Owner, new()), row => row.SkyhookRaid is { Reminder: 0 });
            long due = start + SkyhookRaidRules.LinkDuration;
            fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(SkyhookRaidRules.LinkDuration - 1));
            Assert.Equal(before.Surplus, resources.Skyhook(Owner, hook.Id).Surplus);
            Assert.DoesNotContain(wrecks.List(System, fixture.Clock.Now), row => row.SourceId == hook.Id);
            fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            client.Context.Flight.Checkpoint();
            Assert.False(client.Context.Flight.SkyhookRaidLinkActive);
            Assert.Single(wrecks.List(System, fixture.Clock.Now), row => row.SourceId == hook.Id);
            var after = resources.Skyhook(Owner, hook.Id);
            var alerts = inbox.Read(Owner, new()).Where(row => row.SkyhookRaid is not null).OrderBy(row => row.Created).ToArray();
            Assert.Equal(new[] { 0, 1, 2 }, alerts.Select(row => row.SkyhookRaid!.Reminder));
            Assert.Equal(
                new[] { start, start + 2 * TimeSpan.TicksPerMinute, start + 5 * TimeSpan.TicksPerMinute },
                alerts.Select(row => row.Created)
            );
            Assert.Equal(0, after.Surplus);
            Assert.Equal(before.Secured, after.Secured);
            Assert.True(after.TheftWindow!.StartsAt > due);
            var completed = Assert.Single(contacts.Contacts(System), row => row.Id == silo).SkyhookSilo!;
            Assert.Equal(due, completed.LinkEndsAt);
            Assert.Null(completed.LinkedShipId);
            var loot = Assert.Single(wrecks.List(System, fixture.Clock.Now), row => row.SourceId == hook.Id);
            fixture.Position(loot.Position + new SpacePosition(1_000, 0, 0), Raider);
            var stack = Assert.Single(wrecks.Read(Raider, loot.Id, fixture.Clock.Now).Items);
            Assert.Equal(before.Surplus, stack.Quantity);
            Assert.Equal(hook.ReagentTypeId, stack.TypeId);
            Assert.IsType<PilotCallResult.Failure>(client.CallService("beyonce", "CallComponentFromClient", link));
        }

        await fixture.Live.FlushAsync();
        services.Dispose();
        using var reopened = ServerServices.Build(database, fixture.Clock, liveWorld: true);
        var restored = reopened.GetRequiredService<ISovereigntyResources>().Skyhook(Owner, hook.Id);
        Assert.Equal(before.Secured, restored.Secured);
        Assert.Equal(0, restored.Surplus);
        var restoredLoot = reopened.GetRequiredService<IWrecks>();
        var container = Assert.Single(restoredLoot.List(System, fixture.Clock.Now), row => row.SourceId == hook.Id);
        reopened
            .GetRequiredService<Eden.World.Docking.SqliteWorld>()
            .SetPosition(raiderShip, container.Position + new SpacePosition(1_000, 0, 0), System);
        Assert.Equal(before.Surplus, Assert.Single(restoredLoot.Read(Raider, container.Id, fixture.Clock.Now).Items).Quantity);
        Assert.Single(restoredLoot.List(System, fixture.Clock.Now), row => row.SourceId == hook.Id);
    }

    [Fact]
    public void NativeTransferAndACombatLossUpdateOwnershipAndResourceViewsAtomically()
    {
        using SovereigntyCaptureFixture fixture = new();
        long hub = SovereigntyUpgradeTests.Claim(fixture);
        var hook = SovereigntyUpgradeTests.Deploy(fixture, workforce: true);
        var services = fixture.World.Services;
        var resources = services.GetRequiredService<ISovereigntyResources>();
        var contacts = services.GetRequiredService<IStructureContacts>();
        using CatalogDbContext catalog = new(new WorldDatabase(fixture.World.Path).CatalogPath);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromHours(1));
        var before = resources.Read(Owner, hub);
        Assert.True(before.Local.Workforce > 0);
        var point = Assert.Single(contacts.Contacts(System), row => row.Id == hook.Id).Position;
        fixture.Position(point + new SpacePosition(50_000, 0, 0));
        int recipient = fixture.Live.Economy.Inspect(world => world.Pilots.Find(Raider)!.CorporationId);
        services.GetRequiredService<ICorporationAdministration>().SetAcceptStructureTransfers(Raider, true);

        using (CorporationTestClient client = new(fixture.World, 1000001))
        {
            client.Context.Flight.Snapshot();
            Assert.Same(
                PilotCallResult.None,
                client.CallService("beyonce", "CmdTransferCorpAssetOwnership", [hook.Id, (long)fixture.CorporationId, (long)recipient])
            );
            Assert.Equal(recipient, resources.Skyhook(Owner, hook.Id).CorporationId);
            Assert.Equal(recipient, Assert.Single(contacts.Contacts(System), row => row.Id == hook.Id).OwnerId);
            Assert.Equal(0, resources.Read(Owner, hub).Local.Workforce);
            Assert.IsType<PilotCallResult.Failure>(
                client.CallService("beyonce", "CmdTransferCorpAssetOwnership", [hook.Id, (long)fixture.CorporationId, (long)recipient])
            );
        }

        long starts = fixture.Clock.Now;
        long reinforcedUntil;
        using (var action = fixture.Live.Economy.Begin(new(systems: [System], pilots: [Raider])))
        {
            var target = StructureCombatTargets.Find(action, catalog, hook.Id, starts)!;
            var hit = StructureCombatTargets.Apply(action, catalog, target, s_blow, starts, Attacker(fixture));
            Assert.False(hit.Destroyed);
            var battle = StructureBattlePersistence.Read(action, catalog, target.Structure!);
            reinforcedUntil = battle.EndsAt!.Value;
            Assert.Equal(StructureState.ArmorReinforced, battle.State);
            Assert.InRange(
                reinforcedUntil - starts,
                StructureCombatRules.SkyhookArmorDelay,
                StructureCombatRules.SkyhookArmorDelay + TimeSpan.TicksPerDay
            );
            Assert.False(StructureCombatTargets.Available(action, catalog, target, reinforcedUntil - 1));
            action.Commit();
        }

        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(reinforcedUntil - starts));
        using (var action = fixture.Live.Economy.Begin(new(systems: [System], pilots: [Raider])))
        {
            var target = StructureCombatTargets.Find(action, catalog, hook.Id, reinforcedUntil)!;
            StructureCombatTargets.Check(action, catalog, target, reinforcedUntil, Raider);
            var structure = target.Structure!;
            var battle = StructureBattlePersistence.Read(action, catalog, structure);
            Assert.Equal(StructureState.ArmorVulnerable, battle.State);
            Assert.Equal(reinforcedUntil + StructureRules.RepairDuration, battle.RepairAt);
            StructureBattlePersistence.Write(action, catalog, structure, battle with { Health = new(0, 100, 100) });
            var destroyed = StructureCombatTargets.Apply(action, catalog, target, s_blow, reinforcedUntil, Attacker(fixture));
            Assert.True(destroyed.Destroyed);
            action.Commit();
        }
        Assert.DoesNotContain(contacts.Contacts(System), row => row.Id == hook.Id);
        Assert.Throws<InvalidDataException>(() => resources.Skyhook(Owner, hook.Id));
        Assert.Equal(0, resources.Read(Owner, hub).Local.Workforce);
    }

    private static CombatParty Attacker(SovereigntyCaptureFixture fixture) =>
        new(
            fixture.Ship(Raider),
            Raider,
            fixture.Live.Economy.Inspect(world => world.Pilots.Find(Raider)!.CorporationId),
            null,
            643,
            null,
            null,
            0,
            fixture.OtherAllianceId
        );
}
