using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Exploration;
using Eden.Data.World.Flight;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Docking;
using Eden.World.Runtime;
using Eden.World.Runtime.Combat;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Combat;

[Injectable(InjectionType.Singleton)]
internal sealed class PilotCrimewatchStore(WorldDatabase database, TimeProvider clock) : IPilotCrimewatch
{
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    internal static void Reconcile(WorldDbContext world, CatalogDbContext catalog, long now)
    {
        // A crash cannot turn a saved combat timer into immediate disappearance.
        // Keep original deadlines: repeated restarts must never renew aggression.
        using var transaction = world.Database.BeginTransaction();
        var timers = world.Set<SavedCrimewatch>().AsNoTracking().Where(s => s.PvpUntil > now || s.NpcUntil > now).ToArray();
        foreach (var state in timers)
        {
            var pilot = world.Pilots.Include(p => p.ActiveShip).ThenInclude(s => s.Position).SingleOrDefault(p => p.Id == state.PilotId);
            if (
                pilot?.ActiveShip.Position is null
                || world.Set<SavedLogoff>().Any(s => s.PilotId == state.PilotId)
                || world.Set<ShipLoss>().Any(s => s.ShipId == pilot.ActiveShipId)
            )
            {
                continue;
            }
            world.Add(
                new SavedLogoff
                {
                    PilotId = pilot.Id,
                    ShipId = pilot.ActiveShipId,
                    SystemId = CrimewatchPersistence.System(catalog, pilot.ActiveShip),
                    ExpiresAt = Math.Max(state.PvpUntil, state.NpcUntil),
                }
            );
        }
        foreach (var response in world.Set<SavedConcordResponse>().Where(r => r.CompletedAt == null).ToArray())
        {
            if (response.CommanderId is not null && world.Pilots.Any(p => p.Id == response.PilotId && p.ActiveShipId == response.ShipId))
            {
                foreach (long npc in new[] { response.FirstCaptainId!.Value, response.SecondCaptainId!.Value })
                {
                    if (world.Set<NpcAggression>().Find(npc) is null)
                    {
                        world.Add(NpcAggression.Start(npc, response.ShipId, 0, now));
                    }
                }
            }
            if (
                world.Set<SavedLogoff>().Find(response.PilotId) is null
                && world.Pilots.Any(p => p.Id == response.PilotId && p.ActiveShipId == response.ShipId)
            )
            {
                world.Add(
                    new SavedLogoff
                    {
                        PilotId = response.PilotId,
                        ShipId = response.ShipId,
                        SystemId = response.SystemId,
                        ExpiresAt = Math.Max(response.DestroyAt, now + TimeSpan.TicksPerSecond),
                    }
                );
            }
        }
        world.SaveChanges();
        transaction.Commit();
    }

    public CrimewatchSnapshot Read(long pilotId, int systemId)
    {
        long now = Now;
        var state = LiveReadModels.Find(database.Path) is { } resident
            ? resident.Crimewatch(pilotId, systemId, now, () => ReadSavedState(pilotId, systemId, now))
            : ReadSavedState(pilotId, systemId, now).Snapshot;
        if (LiveCombatRuntime.Find(database.Path, pilotId)?.NpcTimer(pilotId) is { } npc)
        {
            state = state with
            {
                Timers = state.Timers with
                {
                    Npc = new CombatTimer(
                        Math.Max(state.Timers.Npc.ActiveUntil, npc.ActiveUntil),
                        Math.Max(state.Timers.Npc.ExpiresAt, npc.ExpiresAt)
                    ),
                },
            };
        }
        return LiveCombatRuntime.Find(database.Path, pilotId)?.DroneCrimewatch(pilotId, systemId, state) ?? state;
    }

    private CrimewatchRead ReadSavedState(long pilotId, int systemId, long now)
    {
        return LiveWorld.Execute(database.Path, () => ReadSavedStateOwned(pilotId, systemId, now), nameof(ReadSavedState));
    }

    private CrimewatchRead ReadSavedStateOwned(long pilotId, int systemId, long now)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(database, world => ReadSavedState(world, catalog, pilotId, systemId, now));
    }

    private static CrimewatchRead ReadSavedState(WorldAction world, CatalogDbContext catalog, long pilotId, int systemId, long now)
    {
        var pilot = world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Unknown crimewatch pilot.");
        var timers = world.Set<SavedCrimewatch>().Find(pilotId)?.Timers() ?? CrimewatchTimers.Empty;
        var engagements = world
            .Filter<SavedEngagement>(e => e.LowerPilotId == pilotId || e.HigherPilotId == pilotId)
            .OrderBy(e => e.LowerPilotId)
            .ThenBy(e => e.HigherPilotId)
            .AsEnumerable()
            .Select(e => new LimitedEngagement(e.LowerPilotId == pilotId ? e.HigherPilotId : e.LowerPilotId, e.ActiveUntil, e.ExpiresAt))
            .ToArray();
        var flags = world
            .Filter<SavedCrimewatch>(s => s.SystemId == systemId && (s.CriminalUntil > 0 || s.SuspectUntil > 0))
            .OrderBy(s => s.PilotId)
            .AsEnumerable()
            .Select(s => new FlaggedPilot(s.PilotId, s.Timers()))
            .ToArray();
        var safety = pilot.SafetyLevel;
        long validUntil = long.MaxValue;
        if (safety != ShipSafetyLevel.Full && CrimewatchPersistence.Security(catalog, systemId, false) >= CrimewatchRules.HighSecurity)
        {
            var account = world.Set<Account>().Find(pilot.AccountId)!;
            if (account.GradeAt(now) == AccountCloneGrade.Alpha)
            {
                safety = ShipSafetyLevel.Full;
            }
            else
            {
                validUntil = account.OmegaAvailableUntil;
            }
        }
        return new(new(safety, timers, engagements, flags), validUntil);
    }

    public void CheckTravel(long pilotId, CrimewatchTravel action, int? destinationSystemId = null)
    {
        if (LiveWorld.Find(database.Path) is { } live)
        {
            using CatalogDbContext residentCatalog = new(database.CatalogPath);
            live.Economy.Inspect(
                world =>
                {
                    var pilot = world.Pilots.Single(p => p.Id == pilotId);
                    CrimewatchPersistence.CheckTravel(world, residentCatalog, pilot, action, Now, destinationSystemId);
                    return true;
                },
                new(pilots: [pilotId])
            );
            return;
        }
        using WorldDbContext world = new(database.Path);
        using var transaction = world.Database.BeginTransaction();
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = world.Pilots.Include(p => p.ActiveShip).ThenInclude(s => s.Position).Single(p => p.Id == pilotId);
        CrimewatchPersistence.CheckTravel(world, catalog, pilot, action, Now, destinationSystemId);
    }

    public void Connect(long pilotId)
    {
        using WorldActionScope action = new(database, TransactionParticipants.None);
        if (action.World.Set<SavedLogoff>().Find(pilotId) is { } logoff)
        {
            action.World.Remove(logoff);
        }
        action.Commit();
    }

    public void Disconnect(long pilotId, long shipId)
    {
        using WorldActionScope action = new(database, new(pilots: [pilotId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = world.Filter<Pilot>(p => p.Id == pilotId).Single();
        if (pilot.ActiveShipId != shipId || pilot.ActiveShip.Position is null || world.Set<ShipLoss>().Find(shipId) is not null)
        {
            return;
        }
        var timers = world.Set<SavedCrimewatch>().Find(pilotId)?.Timers() ?? CrimewatchTimers.Empty;
        var row = world.Set<SavedLogoff>().Find(pilotId) ?? world.Add(new SavedLogoff { PilotId = pilotId }).Entity;
        row.ShipId = shipId;
        row.SystemId = CrimewatchPersistence.System(catalog, pilot.ActiveShip);
        row.ExpiresAt = Math.Max(row.ExpiresAt, CrimewatchRules.LogoffDeadline(timers, Now));
        if (
            world is EconomyTransaction
            && world.Set<Eden.Data.World.Flight.SavedCynosuralField>().Find(pilotId) is { } cyno
            && cyno.ShipId == shipId
            && cyno.SystemId == row.SystemId
        )
        {
            row.ExpiresAt = Math.Max(row.ExpiresAt, cyno.EndsAt);
        }
        if (
            world.Set<Eden.Data.World.Exploration.SavedAbyssalParticipant>().Find(pilotId) is { Finished: false } participant
            && world.Set<Eden.Data.World.Exploration.SavedAbyssalRun>().Find(participant.RunId) is { } run
        )
        {
            row.ExpiresAt = Math.Max(row.ExpiresAt, run.ExpiresAt);
        }
        action.Commit();
    }

    public bool TryCompleteSafeLogoff(long pilotId, long shipId, int systemId)
    {
        using WorldActionScope action = new(database, new(pilots: [pilotId], systems: [systemId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (
            world.Pilots.Find(pilotId) is not { ActiveShipId: var activeShip, ActiveShip.Position: not null } pilot
            || activeShip != shipId
            || CrimewatchPersistence.System(catalog, pilot.ActiveShip) != systemId
            || world.Set<ShipLoss>().Find(shipId) is not null
            || world.Set<SavedLogoff>().Find(pilotId) is not null
        )
        {
            return false;
        }

        long now = Now;
        var combat = LiveWorld.Find(database.Path)?.CombatForSystem(systemId);
        if (
            combat?.NpcTimer(pilotId)?.Running(now) == true
            || combat?.DroneLogoffDeadline(pilotId, now) > now
            || world.Set<SavedCynosuralField>().Find(pilotId) is { } cyno && cyno.ShipId == shipId && cyno.EndsAt > now
            || world.Set<SavedAbyssalParticipant>().Find(pilotId) is { Finished: false } participant
                && world.Set<SavedAbyssalRun>().Find(participant.RunId)?.ExpiresAt > now
        )
        {
            return false;
        }
        try
        {
            CrimewatchPersistence.CheckTravel(world, catalog, pilot, CrimewatchTravel.SafeLogoff, now);
        }
        catch (InvalidDataException)
        {
            return false;
        }

        // The FILETIME epoch stays expired even if the wall clock moves back after completion.
        world.Add(
            new SavedLogoff
            {
                PilotId = pilotId,
                ShipId = shipId,
                SystemId = systemId,
                ExpiresAt = 0,
            }
        );
        action.Commit();
        return true;
    }

    public IReadOnlyList<LoggedOffPilot> LoggedOff(int systemId)
    {
        var saved = LiveReadModels.Find(database.Path) is { } resident
            ? resident.LoggedOff(systemId, () => LoadLoggedOff(systemId))
            : LoadLoggedOff(systemId);
        var combat = LiveWorld.Find(database.Path)?.CombatForSystem(systemId);
        return saved
            .Select(s => s with { ExpiresAt = combat?.DroneLogoffDeadline(s.Pilot.PilotId, s.ExpiresAt) ?? s.ExpiresAt })
            .Where(s => s.ExpiresAt > Now)
            .ToArray();
    }

    private IReadOnlyList<LoggedOffPilot> LoadLoggedOff(int system)
    {
        if (LiveWorld.Find(database.Path) is { } live)
        {
            return live.Economy.Read(world => LoggedOff(world, system), new(systems: [system]));
        }
        using WorldDbContext world = new(database.Path);
        var rows = world.Set<SavedLogoff>().AsNoTracking().Where(s => s.SystemId == system && s.ExpiresAt > Now).ToArray();
        List<LoggedOffPilot> result = [];
        foreach (var row in rows)
        {
            var owner = world.Pilots.SingleOrDefault(p => p.Id == row.PilotId && p.ActiveShipId == row.ShipId);
            if (
                owner is not null
                && new SqliteWorld(database, clock).FindPilot(owner.AccountId, owner.Id) is { Position: not null } pilot
                && pilot.SystemId == system
                && !world.Set<ShipLoss>().Any(s => s.ShipId == row.ShipId)
            )
            {
                result.Add(new(pilot, row.ExpiresAt));
            }
        }
        return result;
    }

    private IReadOnlyList<LoggedOffPilot> LoggedOff(WorldAction world, int system)
    {
        List<LoggedOffPilot> result = [];
        var lookup = new SqliteWorld(database, clock);
        foreach (var row in world.Filter<SavedLogoff>(s => s.SystemId == system))
        {
            var owner = world.Pilots.Find(row.PilotId);
            if (
                owner?.ActiveShipId == row.ShipId
                && world.Set<ShipLoss>().Find(row.ShipId) is null
                && lookup.FindPilot(world, owner.AccountId, owner.Id) is { Position: not null } pilot
                && pilot.SystemId == system
            )
            {
                // Apply the current combat deadline after loading; resident drone
                // aggression can extend an otherwise expired saved logoff timer.
                result.Add(new(pilot, row.ExpiresAt));
            }
        }
        return result;
    }
}
