using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Fittings;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Combat;

internal static partial class ConcordPersistence
{
    private sealed record IdleResponseSquad(long CommanderId, double Distance);

    internal static SavedConcordResponse? Schedule(WorldAction world, CatalogDbContext catalog, Pilot pilot, long now)
    {
        var existing = world.Set<SavedConcordResponse>().Find(pilot.ActiveShipId);
        if (existing is not null)
        {
            return existing.CompletedAt is null ? existing : null;
        }
        var ship = world.Ships.Include(s => s.Position).Single(s => s.Id == pilot.ActiveShipId);
        if (ship.Position is not { } position || catalog.RequireItem(ship.TypeId).GroupId == FleetDefinitions.CapsuleGroup)
        {
            return null;
        }
        int system = CrimewatchPersistence.System(catalog, ship);
        double security = CrimewatchPersistence.Security(catalog, system, false);
        if (security < CrimewatchRules.HighSecurity || (world.Set<SavedCrimewatch>().Find(pilot.Id)?.CriminalUntil ?? 0) <= now)
        {
            return null;
        }
        // Validate both native profiles before admitting an unpoliced offense.
        foreach (int typeId in new[] { ConcordRules.CaptainType, ConcordRules.CommanderType })
        {
            _ = catalog.RequireItem(typeId);
            var attributes = PilotFittingStore.ReadAttributes(catalog, typeId);
            if (!NpcPopulationRules.HasDirectWeapon(attributes) || ShipHealth.DefenseFrom(attributes).Structure <= 0)
            {
                throw new InvalidDataException("The catalog is missing a CONCORD response profile.");
            }
        }
        var origin = new SpacePosition(position.X, position.Y, position.Z);
        var squad = IdleSquad(world, system, origin);
        var presence =
            squad is null ? ConcordSquadPresence.Fresh
            : squad.Distance <= ConcordRules.LocalSquadRange ? ConcordSquadPresence.Local
            : ConcordSquadPresence.ElsewhereInSystem;
        long respondAt = checked(now + ConcordRules.ResponseDelay(security, presence).Ticks);
        return world
            .Add(
                new SavedConcordResponse
                {
                    ShipId = ship.Id,
                    PilotId = pilot.Id,
                    SystemId = system,
                    RespondAt = respondAt,
                    DestroyAt = checked(respondAt + ConcordRules.CommanderDelay.Ticks),
                    ReservedCommanderId = squad?.CommanderId,
                }
            )
            .Entity;
    }

    private static IdleResponseSquad? IdleSquad(WorldAction world, int system, SpacePosition origin)
    {
        var responses = world.Set<SavedConcordResponse>();
        var busy = world
            .Filter<SavedConcordResponse>(r => r.SystemId == system && r.CompletedAt == null)
            .AsEnumerable()
            .Concat(responses.Local)
            .Where(r => r.SystemId == system && r.CompletedAt is null)
            .Select(r => r.ReservedCommanderId ?? r.CommanderId)
            .ToHashSet();
        return world
            .Filter<WorldNpc>(npc =>
                npc.SystemId == system
                && npc.TypeId == ConcordRules.CommanderType
                && npc.Role == NpcRole.Concord
                && npc.RetiredAt == null
                && npc.DestroyedAt == null
            )
            .AsEnumerable()
            .Where(npc => !busy.Contains(npc.Id))
            .Select(npc => Squad(world, npc))
            .OfType<WorldNpc[]>()
            .Select(squad => new IdleResponseSquad(squad[^1].Id, SquadDistance(squad, origin)))
            .MinBy(squad => (squad.Distance, squad.CommanderId));
    }

    internal static double SquadDistance(WorldNpc[] squad, SpacePosition origin) =>
        squad.Min(npc => origin.DistanceTo(NpcMotion.Position(npc)));

    internal static WorldNpc[]? ReservedSquad(WorldAction world, SavedConcordResponse response) =>
        response.ReservedCommanderId is long id
        && world.Set<WorldNpc>().Find(id) is { } commander
        && commander.SystemId == response.SystemId
            ? Squad(world, commander)
            : null;

    private static WorldNpc[]? Squad(WorldAction world, WorldNpc commander)
    {
        // EncounterId identifies the hull that originally spawned the squad. Keep it stable through reassignments.
        if (
            world.Set<SavedConcordResponse>().Find(commander.EncounterId)
                is not { CompletedAt: not null, FirstCaptainId: long first, SecondCaptainId: long second } origin
            || origin.CommanderId != commander.Id
        )
        {
            return null;
        }
        var npcs = world.Set<WorldNpc>();
        WorldNpc?[] members = [npcs.Find(first), npcs.Find(second), commander];
        return members.All(npc =>
            npc is { Role: NpcRole.Concord, RetiredAt: null, DestroyedAt: null } && npc.SystemId == commander.SystemId
        )
            ? [members[0]!, members[1]!, commander]
            : null;
    }

    internal static void Attack(WorldAction world, CatalogDbContext catalog, WorldNpc npc, long shipId, long now)
    {
        var pilot = world.Pilots.SingleOrDefault(p => p.ActiveShipId == shipId);
        if (pilot is null)
        {
            return;
        }
        var decision = CrimewatchRules.Decide(
            new(
                CrimewatchPersistence.Security(catalog, npc.SystemId),
                pilot.SafetyLevel,
                world.Set<Account>().Find(pilot.AccountId)!.GradeAt(now) == AccountCloneGrade.Alpha,
                false,
                CrimewatchFlag.None,
                false,
                false
            )
        );
        var state = CrimewatchPersistence.State(world, pilot.Id);
        state.SystemId = npc.SystemId;
        state.Apply(CrimewatchRules.Player(state.Timers(), now, decision.Flag, true, now));
        Schedule(world, catalog, pilot, now);
    }

    internal static void Complete(WorldAction world, SavedConcordResponse response, long now)
    {
        if (response.CompletedAt is not null)
        {
            return;
        }
        response.CompletedAt = now;
        response.ReservedCommanderId = null;
        if (response.CommanderId is not long commander)
        {
            return;
        }
        long[] ids = [commander, response.FirstCaptainId!.Value, response.SecondCaptainId!.Value];
        foreach (long id in ids)
        {
            if (world.Set<WorldNpc>().Find(id) is { Role: NpcRole.Concord } npc)
            {
                npc.Navigation = NpcNavigationState.Idle;
                (npc.VelocityX, npc.VelocityY, npc.VelocityZ) = (0, 0, 0);
                npc.MotionAt = now;
            }
            if (world.Set<NpcAggression>().Find(id) is { } aggression && aggression.TargetShipId == response.ShipId)
            {
                world.Remove(aggression);
            }
        }
        world.RemoveRange(
            world.Filter<WorldNpcEwar>(e => e.TargetShipId == response.ShipId).AsEnumerable().Where(e => ids.Contains(e.NpcId))
        );
    }
}
