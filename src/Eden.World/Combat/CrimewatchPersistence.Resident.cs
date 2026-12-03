using System.Globalization;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.FactionWarfare;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat.Npcs;
using Eden.World.Corporations;
using Eden.World.FactionWarfare;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Combat;

internal static partial class CrimewatchPersistence
{
    internal static SavedCrimewatch State(WorldAction world, long pilotId) =>
        world.Set<SavedCrimewatch>().Find(pilotId) ?? world.Add(new SavedCrimewatch { PilotId = pilotId }).Entity;

    internal static SavedEngagement? Engagement(WorldAction world, long pilot, long other) =>
        world.Set<SavedEngagement>().Find(Math.Min(pilot, other), Math.Max(pilot, other));

    internal static AggressionDecision CheckPlayer(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot source,
        Pilot victim,
        int system,
        long now
    )
    {
        if (world.TetherProtected(victim.ActiveShipId, now))
        {
            throw new InvalidDataException("The target is protected by a structure tether.");
        }
        bool capsule = catalog.RequireItem(victim.ActiveShip.TypeId).GroupId == FleetDefinitions.CapsuleGroup;
        if (capsule && TacticalRecloneProtection.Active(world, victim.ActiveShipId, now))
        {
            throw new InvalidDataException("The replacement capsule is temporarily invulnerable.");
        }
        double security = Security(catalog, system);
        var target = world.Set<SavedCrimewatch>().Find(victim.Id)?.Timers() ?? CrimewatchTimers.Empty;
        return CrimewatchRules.Decide(
            new(
                security,
                source.SafetyLevel,
                world.Set<Account>().Find(source.AccountId)!.GradeAt(now) == AccountCloneGrade.Alpha,
                capsule,
                target.Flag(now),
                (world.Set<SavedSecurityStatus>().Find(victim.Id)?.Value ?? 0) <= CrimewatchRules.OutlawSecurity,
                Engagement(world, source.Id, victim.Id)?.ExpiresAt > now,
                MilitiaRules.AreEnemies(MilitiaEnlistmentStore.Effective(world, source), MilitiaEnlistmentStore.Effective(world, victim)),
                security > 0 && CorporationWarStore.HasActiveWar(world, source.CorporationId, victim.CorporationId, now),
                security is > 0 and < CrimewatchRules.SafeSecurity
                    && CorporationFriendlyFire(world, source.CorporationId, victim.CorporationId, now)
            )
        );
    }

    internal static bool CorporationFriendlyFire(WorldAction world, int sourceCorporation, int targetCorporation, long now)
    {
        if (sourceCorporation != targetCorporation)
        {
            return false;
        }
        if (LiveWorld.Find(world.WorldPath) is { } live)
        {
            return live.OwnerDirectory.Snapshot.CorporationFriendlyFire(sourceCorporation, targetCorporation, now);
        }
        return world.Set<SavedCorporation>().Find(sourceCorporation) is { ClosedAt: null } corporation
            && !string.IsNullOrEmpty(corporation.DetailsJson)
            && CorporationAggressionSettings.From(corporation.Snapshot(0).Details).FriendlyFireLegal(now);
    }

    internal static void Player(
        WorldAction world,
        CatalogDbContext catalog,
        long source,
        long victim,
        int system,
        AggressionDecision decision,
        long now,
        long end
    )
    {
        var attacker = State(world, source);
        var target = State(world, victim);
        attacker.SystemId = target.SystemId = system;
        attacker.Apply(CrimewatchRules.Player(attacker.Timers(), end, decision.Flag, true, now));
        target.Apply(CrimewatchRules.Player(target.Timers(), end, CrimewatchFlag.None, false, now));
        PilotKillRightStore.Earn(world, victim, source, decision, now);
        var offender = world.Pilots.Find(source)!;
        ConcordPersistence.Schedule(world, catalog, offender, now);
        long sourceShip = offender.ActiveShipId;
        if (world is EconomyTransaction && decision.Flag != CrimewatchFlag.None)
        {
            NpcSentryOffenses.Record(world, catalog, sourceShip, system, now);
        }
        var affected = world.Pilots.Find(victim)!;
        long victimShip = affected.ActiveShipId;
        world.RemoveRange(world.Filter<SavedPilotHostility>(h => h.SourceShipId == sourceShip && h.ExpiresAt <= now));
        var hostility =
            world.Set<SavedPilotHostility>().Find(sourceShip, victimShip)
            ?? world.Add(new SavedPilotHostility { SourceShipId = sourceShip, TargetShipId = victimShip }).Entity;
        if (
            world is EconomyTransaction
            && decision.Flag != CrimewatchFlag.None
            && !hostility.SecurityPenaltyRecorded
            && Security(catalog, system) is > 0 and < CrimewatchRules.HighSecurity and var lowsec
        )
        {
            PilotSecurityStatusStore.RecordIllegalAggression(world, catalog, source, victim, system, lowsec, now);
            hostility.SecurityPenaltyRecorded = true;
        }
        if (world is EconomyTransaction && decision.Flag != CrimewatchFlag.None && !hostility.MilitiaPenaltyRecorded)
        {
            hostility.MilitiaPenaltyRecorded = MilitiaFriendlyFire.Record(world, catalog, offender, affected, system, now);
        }
        hostility.ExpiresAt = Math.Max(hostility.ExpiresAt, checked(end + CrimewatchRules.PvpDuration.Ticks));
        hostility.LastAttackAt = Math.Max(hostility.LastAttackAt, now);
        if (decision.Engagement)
        {
            var engagement =
                Engagement(world, source, victim)
                ?? world
                    .Add(new SavedEngagement { LowerPilotId = Math.Min(source, victim), HigherPilotId = Math.Max(source, victim) })
                    .Entity;
            engagement.ActiveUntil = Math.Max(engagement.ActiveUntil, end);
            engagement.ExpiresAt = Math.Max(engagement.ExpiresAt, checked(end + CrimewatchRules.EngagementDuration.Ticks));
        }
        if (world.Set<SavedLogoff>().Find(victim) is { } logoff)
        {
            logoff.ExpiresAt = Math.Max(logoff.ExpiresAt, target.PvpUntil);
        }
    }

    internal static void PlayerImpact(WorldAction world, long source, long victim, int system, long now)
    {
        foreach (long pilotId in new[] { source, victim })
        {
            var state = State(world, pilotId);
            state.SystemId = system;
            state.Apply(state.Timers() with { Pvp = CrimewatchRules.Extend(state.Timers().Pvp, now, CrimewatchRules.PvpDuration) });
            if (world.Set<SavedLogoff>().Find(pilotId) is { } logoff)
            {
                logoff.ExpiresAt = Math.Max(logoff.ExpiresAt, state.PvpUntil);
            }
        }
    }

    internal static void Npc(WorldAction world, long pilot, int system, long end)
    {
        var state = State(world, pilot);
        state.SystemId = system;
        state.Apply(state.Timers() with { Npc = CrimewatchRules.Extend(state.Timers().Npc, end, CrimewatchRules.NpcDuration) });
    }

    internal static void PersonalDeployable(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot attacker,
        long owner,
        int system,
        long now,
        long end
    )
    {
        // Personal deployables carry at most a suspect flag for an unlawful attack.
        var ownerTimers = world.Set<SavedCrimewatch>().Find(owner)?.Timers() ?? CrimewatchTimers.Empty;
        bool authorized = attacker.Id == owner || Engagement(world, attacker.Id, owner)?.ExpiresAt > now;
        double security = Security(catalog, system);
        var victim = security > 0 ? world.Pilots.Find(owner) : null;
        bool war = victim is not null && CorporationWarStore.HasActiveWar(world, attacker.CorporationId, victim.CorporationId, now);
        bool friendlyFire =
            victim is not null
            && security < CrimewatchRules.SafeSecurity
            && CorporationFriendlyFire(world, attacker.CorporationId, victim.CorporationId, now);
        var decision = CrimewatchRules.Decide(
            new(
                Math.Min(security, Math.BitDecrement(CrimewatchRules.HighSecurity)),
                attacker.SafetyLevel,
                false,
                false,
                ownerTimers.Flag(now),
                (world.Set<SavedSecurityStatus>().Find(owner)?.Value ?? 0) <= CrimewatchRules.OutlawSecurity,
                authorized,
                CorporationWarTarget: war,
                CorporationFriendlyFire: friendlyFire
            )
        );
        var state = State(world, attacker.Id);
        state.SystemId = system;
        state.Apply(CrimewatchRules.Player(state.Timers(), end, decision.Flag, true, now));
    }

    internal static void CheckTravel(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        CrimewatchTravel action,
        long now,
        int? destination = null
    )
    {
        var timers = world.Set<SavedCrimewatch>().Find(pilot.Id)?.Timers() ?? CrimewatchTimers.Empty;
        double security =
            catalog.RequireItem(pilot.ActiveShip.TypeId).GroupId == FleetDefinitions.CapsuleGroup
                ? 0
                : Security(catalog, System(catalog, pilot.ActiveShip), false);
        CrimewatchRules.CheckTravel(timers, action, security, now);
        if (world.Set<SavedConcordResponse>().Find(pilot.ActiveShipId) is { CompletedAt: null })
        {
            throw new InvalidDataException("CONCORD enforcement prevents travel or changing ships.");
        }
    }
}
