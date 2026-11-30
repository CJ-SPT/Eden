using Eden.Data.World.Combat;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Protocol.Combat;
using Eden.Protocol.Flight;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Combat;

public sealed class ShipSelfDestructSettlementTests
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void OnlyRecentAggressorsStillInSpaceReceiveTheFinalBlow(bool present, bool recent)
    {
        using var fixture = new NpcCombatTests.Fixture(liveWorld: true, useTestClock: true);
        var db = fixture.Db;
        var clock = fixture.Clock;
        var victim = fixture.Pilot;
        var aggressor = db.Store.FindPilot(1000002)!;
        db.Store.SetPosition(victim.ShipId, new SpacePosition(500_000_000, 0, 0), victim.SystemId);
        db.Store.SetPosition(aggressor.ShipId, new SpacePosition(500_010_000, 0, 0), victim.SystemId);
        using var observer = present
            ? new FlightSession(db.Store, db.Store.FindPilot(1000002)!, clock, db.Services.GetRequiredService<SharedSpace>(), [])
            : null;
        observer?.Snapshot();

        var resident = db.Services.GetRequiredService<LiveWorld>();
        using (var action = resident.Economy.Begin(new(pilots: [victim.PilotId, aggressor.PilotId], systems: [victim.SystemId])))
        using (var catalog = new CatalogDbContext(new WorldDatabase(db.Path).CatalogPath))
        {
            long attackAt = recent ? clock.Now : clock.Now - CrimewatchRules.PvpDuration.Ticks;
            var actor = action.Pilots.Find(aggressor.PilotId)!;
            CrimewatchPersistence.Player(
                action,
                catalog,
                actor.Id,
                victim.PilotId,
                victim.SystemId,
                new(CrimewatchFlag.None, false),
                attackAt,
                attackAt
            );
            PilotInteractionHistoryStore.Damage(
                action,
                victim.ShipId,
                PilotInteractionHistoryStore.Player(action, actor, aggressor.ShipId),
                11
            );
            if (!recent)
            {
                // An active pilot timer is insufficient to make the old attacker eligible again.
                var state = action.Set<SavedCrimewatch>().Find(victim.PilotId)!;
                state.Apply(
                    state.Timers() with
                    {
                        Pvp = CrimewatchRules.Extend(state.Timers().Pvp, clock.Now, CrimewatchRules.PvpDuration),
                    }
                );
            }
            action.Commit();
        }

        List<PilotDamage> damage = [];
        db.Services.GetRequiredService<PilotDamageSignal>().Applied += damage.Add;
        var destruct = db.Services.GetRequiredService<IPilotSelfDestruct>();
        Assert.True(destruct.Complete(victim.PilotId, victim.ShipId, victim.SystemId));
        Assert.False(destruct.Complete(victim.PilotId, victim.ShipId, victim.SystemId));
        var eventData = Assert.Single(damage);
        Assert.Equal(PilotDamageCause.SelfDestruct, eventData.Cause);
        var reports = db.Services.GetRequiredService<IPilotInteractionHistory>();
        if (present && recent)
        {
            Assert.Equal(aggressor.PilotId, eventData.AttackerId);
            var report = Assert.Single(reports.Combat(victim.PilotId, 10, null));
            Assert.Equal(aggressor.PilotId, report.FinalBlow.CharacterId);
            Assert.Equal(11, report.FinalBlow.Damage);
            Assert.Single(reports.Combat(aggressor.PilotId, 10, null));
        }
        else
        {
            Assert.Equal(0, eventData.AttackerId);
            Assert.Empty(reports.Combat(victim.PilotId, 10, null));
            Assert.Empty(reports.Combat(aggressor.PilotId, 10, null));
        }
        Assert.Empty(resident.Economy.Inspect(action => PilotInteractionHistoryStore.DamageContributions(action, victim.ShipId).ToArray()));
    }
}
