using System.Runtime.CompilerServices;
using Eden.World.Runtime.Combat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime;

internal sealed partial class LiveWorld
{
    internal static T Execute<T>(string path, Func<T> action, string operation)
    {
        return Find(path) is { } live ? live.Run(action, operation) : action();
    }

    internal static T ExecuteForShip<T>(string path, long ship, Func<T> action, string operation)
    {
        if (Find(path) is not { } live || live.CurrentSystem is not null)
        {
            return Execute(path, action, operation);
        }
        if (!live._shipSystems.TryGetValue(ship, out int system))
        {
            using var persistence = live.EnterPersistence("ship membership");
            if (live.Economy.IsLoaded)
            {
                var hull = live.Economy.Peek<Eden.Data.World.Inventory.Ship>(ship);
                if (hull is null)
                {
                    return live.Run(action, operation);
                }
                system =
                    live.Economy.Peek<Eden.Data.World.Docking.FlightPosition>(ship)?.SystemId
                    ?? (
                        hull.StructureId is long structure
                            ? live.Economy.StructureSystemId(structure)
                            : live._database.Catalog.FindStation(hull.StationId)!.SolarSystemId
                    );
            }
            else
            {
                using WorldDbContext world = new(path) { IsResidentProjection = true };
                var membership = world
                    .Ships.Where(s => s.Id == ship)
                    .Select(s => new { s.StationId, System = s.Position == null ? null : s.Position.SystemId })
                    .SingleOrDefault();
                if (membership is null)
                {
                    return live.Run(action, operation);
                }
                system = membership.System ?? live._database.Catalog.FindStation(membership.StationId)!.SolarSystemId;
            }
            live.TrackShip(ship, system);
        }
        using var context = live.UseSystem(system);
        return live.Run(action, operation);
    }

    internal static T Execute<T>(string path, int system, Func<T> action, string operation)
    {
        if (Find(path) is not { } live)
        {
            return action();
        }
        using var context = live.UseSystem(system);
        return live.Run(action, operation);
    }

    internal static void Execute(string path, int system, Action action, string operation) =>
        Execute(
            path,
            system,
            () =>
            {
                action();
                return true;
            },
            operation
        );

    internal LiveCombatRuntime? CombatForPilot(long pilot)
    {
        if (CurrentSystem is not null)
        {
            return Combat;
        }
        return _systems.Get(PilotSystem(pilot)).State.Combat;
    }

    internal LiveCombatRuntime? CombatForKnownPilot(long pilot) =>
        _pilotSystems.TryGetValue(pilot, out int system) ? _systems.Get(system).State.Combat : _shared.Combat;

    internal int? KnownPilotSystem(long pilot) => _pilotSystems.TryGetValue(pilot, out int system) ? system : null;

    internal LiveCombatRuntime? CombatForSystem(int system) => _systems.Get(system).State.Combat;

    internal Eden.Gameplay.Flight.SpacePosition? PublishedPosition(int system, long id)
    {
        var entry = _systems.Get(system);
        using var lease = entry.Enter("published position");
        var state = entry.State;
        ApplyPendingChanges(state);
        return state.Combat?.DirectionalPosition(id)
            ?? state.Tractors.Position(id)
            ?? _shared.Combat?.DirectionalPosition(id)
            ?? _shared.Tractors.Position(id);
    }

    internal LiveShipHeat HeatForKnownShip(long ship) =>
        _heatOwners.TryGetValue(ship, out var owner) ? owner.Heat
        : _shipSystems.TryGetValue(ship, out int system) ? _systems.Get(system).State.Heat
        : Heat;

    internal LiveShipHeat HeatForKnownPilot(long pilot) =>
        _pilotSystems.TryGetValue(pilot, out int system) ? _systems.Get(system).State.Heat : Heat;

    internal int? KnownShipSystem(long ship) => _shipSystems.TryGetValue(ship, out int system) ? system : null;

    internal void PublishHeat(long pilot, long ship, Eden.Gameplay.Thermal.ShipHeatSnapshot state)
    {
        if (_shipSystems.TryGetValue(ship, out int system))
        {
            using var context = UseSystem(system);
            // Replace the committed source before any advancement can reload its invalidated prior image.
            using var ownership = EnterSimulation("committed heat", system, advanceEffects: false);
            Heat.PublishCommitted(pilot, ship, state);
        }
        else
        {
            Heat.PublishCommitted(pilot, ship, state);
        }
    }

    internal bool IsSharedHeat(LiveShipHeat heat) => ReferenceEquals(_shared.Heat, heat);

    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, byte> _sharedHeatSystems = new();

    internal void SharedHeatLoaded(int system) => _sharedHeatSystems[system] = 0;

    internal LiveCombatRuntime? CombatForShip(long ship)
    {
        if (CurrentSystem is not null)
        {
            return Combat;
        }
        return _shipSystems.TryGetValue(ship, out int system) ? CombatForSystem(system) : _shared.Combat;
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<long, int> _shipSystems = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<long, long> _shipOwners = new();

    internal void TrackShip(long ship, int system, long pilot = 0)
    {
        _shipSystems[ship] = system;
        if (pilot != 0)
        {
            _pilotSystems[pilot] = system;
            _shipOwners[ship] = pilot;
        }
    }

    internal void BeforeSharedSql(string sql, bool readsResidentNpcTimer)
    {
        using var context = UseShared();
        _shared.Combat?.BeforeSql(sql, readsResidentNpcTimer);
        _shared.Heat.BeforeSql(sql);
        if (sql.Contains("WorldWreck", StringComparison.Ordinal))
        {
            _shared.Tractors.Flush();
        }
    }

    internal IReadOnlyCollection<long> CapsuleerParticipants(TransactionParticipants? participants)
    {
        if (participants is null)
        {
            return CapsuleerJobs.Keys.Union(MinerCheckpoints.Keys).Union(HaulerCheckpoints.Keys).ToArray();
        }
        // Admission and settlement may precede scheduler registration.
        HashSet<long> pilots = [.. participants.Pilots];
        foreach (long ship in participants.Ships)
        {
            if (_shipOwners.TryGetValue(ship, out long pilot) && HasCapsuleerState(pilot))
            {
                pilots.Add(pilot);
            }
        }
        foreach (int system in participants.Systems)
        {
            if (_capsuleersBySystem.TryGetValue(system, out var capsuleers))
            {
                pilots.UnionWith(capsuleers);
            }
        }
        return pilots;
    }

    internal long? CapsuleerPilot(long ship) =>
        _shipOwners.TryGetValue(ship, out long pilot) && CapsuleerJobs.ContainsKey(pilot) ? pilot : null;

    private bool HasCapsuleerState(long pilot) =>
        CapsuleerJobs.ContainsKey(pilot) || MinerCheckpoints.ContainsKey(pilot) || HaulerCheckpoints.ContainsKey(pilot);

    internal void ProjectShared(TransactionParticipants? participants, WorldDbContext? target = null)
    {
        using var context = UseShared();
        _shared.Combat?.Flush(participants, target: target);
        _shared.Heat.Flush(participants, target);
        _shared.Tractors.Flush(participants, target);
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<long, int> _pilotSystems = new();

    private int PilotSystem(long pilot) =>
        _pilotSystems.GetOrAdd(
            pilot,
            id =>
            {
                using var ownership = EnterShared("pilot membership");
                if (Economy.IsLoaded)
                {
                    Economy.TrackPilot(id);
                    return _pilotSystems.TryGetValue(id, out int assigned)
                        ? assigned
                        : throw new InvalidOperationException($"No system is available for pilot {id}.");
                }
                using WorldDbContext world = new(_path) { IsResidentProjection = true };
                var row = world
                    .Pilots.Where(p => p.Id == id)
                    .Select(p => new
                    {
                        p.ActiveShipId,
                        p.ActiveShip.Position,
                        p.ActiveShip.StationId,
                    })
                    .Single();
                int system = row.Position?.SystemId ?? _database.Catalog.FindStation(row.StationId)!.SolarSystemId;
                TrackShip(row.ActiveShipId, system, id);
                return system;
            }
        );

    internal static void Execute(string path, Action action, string operation)
    {
        if (Find(path) is { } live)
        {
            live.Run(action, operation);
        }
        else
        {
            action();
        }
    }

    private readonly AsyncLocal<int?> _currentSystem = new();
    private readonly ThreadLocal<int> _executionDepth = new();
    private readonly ThreadLocal<Stack<int>> _heldSystems = new(() => new());
    private readonly SystemRuntimeRegistry<LiveSystemState> _systems;
    private readonly LiveSystemState _shared;

    internal int? CurrentSystem => _currentSystem.Value;
    private LiveSystemState Current => CurrentSystem is int system ? _systems.Get(system).State : _shared;

    private readonly Dictionary<int, HashSet<long>> _capsuleersBySystem = [];

    internal int CapsuleerCountInSystem(int system) => _capsuleersBySystem.GetValueOrDefault(system)?.Count ?? 0;

    internal IEnumerable<int> CapsuleerSystems(Func<int, bool> systemMatches, Func<long, bool> pilotMatches) =>
        _capsuleersBySystem.Where(entry => systemMatches(entry.Key) && entry.Value.Any(pilotMatches)).Select(entry => entry.Key);

    internal void TrackCapsuleer(long pilot, int? previous, int system)
    {
        if (!_ownershipMonitor.IsEntered)
        {
            throw new InvalidOperationException("Moving a capsuleer requires persistence coordination.");
        }
        if (previous is int old && old != system && _capsuleersBySystem.TryGetValue(old, out var prior))
        {
            prior.Remove(pilot);
            if (prior.Count == 0)
            {
                _capsuleersBySystem.Remove(old);
            }
        }
        if (!_capsuleersBySystem.TryGetValue(system, out var capsuleers))
        {
            capsuleers = [];
            _capsuleersBySystem.Add(system, capsuleers);
        }
        capsuleers.Add(pilot);
    }

    internal void ReleaseCapsuleerDetails(long pilot, int system)
    {
        // Changes ahead of the checkpoint source still belong to the resident world.
        // Keep their system membership for participant-scoped projection.
        ReleaseIfProjected(pilot, CapsuleerJobs, ProjectedCapsuleerJobs);
        ReleaseIfProjected(pilot, MinerCheckpoints, ProjectedMiners);
        ReleaseIfProjected(pilot, HaulerCheckpoints, ProjectedHaulers);
        if (!HaulerCheckpoints.ContainsKey(pilot))
        {
            MilitiaPatrolPilots.Remove(pilot);
        }
        if (
            !HasCapsuleerState(pilot)
            && !CapsuleerRoutines.HasPending(pilot)
            && _capsuleersBySystem.TryGetValue(system, out var members)
            && members.Remove(pilot)
            && members.Count == 0
        )
        {
            _capsuleersBySystem.Remove(system);
        }
    }

    private static void ReleaseIfProjected<T>(long pilot, Dictionary<long, T> current, Dictionary<long, T> projected)
        where T : class
    {
        if (!current.TryGetValue(pilot, out var value) || EqualityComparer<T>.Default.Equals(value, projected.GetValueOrDefault(pilot)))
        {
            current.Remove(pilot);
            projected.Remove(pilot);
        }
    }

    internal IDisposable UseSystem(int system)
    {
        var context = new SystemContext(this, _currentSystem.Value);
        _currentSystem.Value = system;
        return context;
    }

    private IDisposable UseShared()
    {
        var context = new SystemContext(this, _currentSystem.Value);
        _currentSystem.Value = null;
        return context;
    }

    internal IDisposable EnterShared(string operation = "shared world", TransactionParticipants? participants = null)
    {
        var lease = new CoordinatedLease { First = UseShared() };
        bool nested = _ownershipMonitor.IsEntered;
        try
        {
            lease.Second = EnterPersistence(operation, participants);
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (Volatile.Read(ref _stopping) && !nested)
            {
                throw new InvalidOperationException("The resident world is shutting down.");
            }
            AdvanceEffects(_shared);
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    internal IDisposable? TryEnterShared(string operation)
    {
        if (_heldSystems.Value!.Count != 0 && !_ownershipMonitor.IsEntered)
        {
            return null;
        }
        var lease = new CoordinatedLease();
        if (_ownershipMonitor.TryEnter(operation) is not { } persistence)
        {
            return null;
        }
        lease.Second = persistence;
        // Persistence serializes scheduler metadata and publication. Each actual
        // observation/scene operation enters its participating system separately.
        // Acquiring dormant runtimes here stalls unrelated resident frames.
        try
        {
            lease.First = UseShared();
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    internal IDisposable? TryEnterSystems(string operation, IReadOnlyCollection<int> systems)
    {
        if (!_ownershipMonitor.IsEntered)
        {
            throw new InvalidOperationException("Presentation systems require persistence coordination first.");
        }
        return _systems.TryEnter(systems, operation);
    }

    private sealed class SystemContext(LiveWorld world, int? previous) : IDisposable
    {
        public void Dispose() => world._currentSystem.Value = previous;
    }

    // SQL is discovered before opening a connection. Unwind the complete resident
    // operation, then enter persistence first and rerun its typed validation. No
    // connection can upgrade a retained system lease to persistence ownership.
    internal T Run<T>(Func<T> operation, [CallerMemberName] string name = "")
    {
        if (_executionDepth.Value != 0 || _ownershipMonitor.IsEntered || CurrentSystem is null)
        {
            return operation();
        }
        _executionDepth.Value++;
        try
        {
            try
            {
                using var ownership = EnterSimulation(name, CurrentSystem.Value, advanceEffects: false);
                using var changes = new ResidentChanges();
                AdvanceEffects(Current);
                var result = operation();
                changes.Commit();
                return result;
            }
            catch (PersistenceRequiredException request)
            {
                var entry = _systems.Get(CurrentSystem!.Value);
                long revision = entry.Revision;
                using var persistence = EnterCoordinated(name, request.Participants);
                using var phase = Eden.Infrastructure.Diagnostics.SessionPerformance.Phase(
                    entry.Revision == revision ? "resident.revalidate" : "resident.revalidate.changed"
                );
                // Re-enter the typed operation from its boundary. All memberships,
                // deadlines and mutable resident inputs are read again, including
                // changes published while this request waited for persistence.
                return operation();
            }
        }
        finally
        {
            _executionDepth.Value--;
        }
    }

    internal void Run(Action operation, [CallerMemberName] string name = "") =>
        Run(
            () =>
            {
                operation();
                return true;
            },
            name
        );

    internal sealed class PersistenceRequiredException(TransactionParticipants? participants = null) : Exception
    {
        internal TransactionParticipants? Participants { get; } = participants;
    }

    internal IDisposable EnterPersistence(string operation, TransactionParticipants? participants = null)
    {
        if (!_ownershipMonitor.IsEntered && _heldSystems.Value!.Count != 0)
        {
            throw new PersistenceRequiredException(participants);
        }
        if (!_ownershipMonitor.IsEntered && Volatile.Read(ref _checkpointCopying))
        {
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            var lease = Acquire(operation);
            try
            {
                RecordPersistenceWait(operation, System.Diagnostics.Stopwatch.GetElapsedTime(started));
            }
            catch
            {
                lease.Dispose();
                throw;
            }
            return lease;
        }
        return Acquire(operation);
    }

    private IDisposable EnterCoordinated(string operation, TransactionParticipants? participants = null)
    {
        var lease = new CoordinatedLease { First = EnterPersistence(operation) };
        try
        {
            lease.Second = _systems.Enter(ParticipantSystems(participants), operation);
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    private sealed class CoordinatedLease : IDisposable
    {
        internal IDisposable? First;
        internal IDisposable? Second;

        public void Dispose()
        {
            try
            {
                Second?.Dispose();
            }
            finally
            {
                First?.Dispose();
            }
        }
    }

    private IDisposable EnterSimulation(string operation, int system, bool advanceEffects = true)
    {
        if (!_ownershipMonitor.IsEntered && _heldSystems.Value!.TryPeek(out int held) && held != system)
        {
            throw new InvalidOperationException("Cross-system operations must enter through the persistence coordinator.");
        }
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed), this);
        if (Volatile.Read(ref _stopping) && !_systems.Get(system).Ownership.IsEntered && !_ownershipMonitor.IsEntered)
        {
            throw new InvalidOperationException("The resident world is shutting down.");
        }
        var entry = _systems.Get(system);
        var heldSystems = _heldSystems.Value!;
        heldSystems.EnsureCapacity(heldSystems.Count + 1);
        var lease = new SimulationLease(heldSystems);
        lease.Ownership = entry.Enter(operation);
        heldSystems.Push(system);
        try
        {
            entry.State.SimulationEntered = true;
            if (_sharedHeatSystems.TryRemove(system, out _))
            {
                if (!_ownershipMonitor.IsEntered)
                {
                    SharedHeatLoaded(system);
                    throw new PersistenceRequiredException(new(systems: [system]));
                }
                try
                {
                    _shared.Heat.TransferSystemTo(entry.State.Heat, system);
                }
                catch
                {
                    SharedHeatLoaded(system);
                    throw;
                }
            }
            ApplyPendingChanges(entry.State);
            if (advanceEffects && (_executionDepth.Value != 0 || _ownershipMonitor.IsEntered))
            {
                AdvanceEffects(entry.State);
            }
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    private static void ApplyPendingChanges(LiveSystemState state) => state.ApplyPendingChanges(ObserveState);

    private sealed class SimulationLease(Stack<int> heldSystems) : IDisposable
    {
        internal IDisposable? Ownership;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref Ownership, null) is { } ownership)
            {
                heldSystems.Pop();
                ownership.Dispose();
            }
        }
    }

    private void AdvanceEffects(LiveSystemState state)
    {
        // Nested publication can enter the system while a resident action still owns it.
        // Advance deadlines at the outer boundary so they never use a completed or speculative action.
        if (!Economy.IsLoaded || HasOpenSqlTransaction || HasUnpublishedSqlChanges || Economy.HasActiveAction || state.Expiring)
        {
            return;
        }
        state.Expiring = true;
        try
        {
            long now = _clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
            state.TimedModules.Expire(now);
            state.Heat.Advance(now);
            state.Nanites.Advance(now);
        }
        finally
        {
            state.Expiring = false;
        }
    }

    internal void ProjectSystems(TransactionParticipants? participants, WorldDbContext? target = null)
    {
        using var persistence = EnterPersistence("resident projection");
        foreach (var entry in ParticipantSystems(participants).Order().Select(_systems.Get))
        {
            using var context = UseSystem(entry.Id);
            using var ownership = entry.Enter("transaction projection");
            ApplyPendingChanges(entry.State);
            entry.State.Combat?.Flush(participants, target: target);
            entry.State.Heat.Flush(participants, target);
            entry.State.Tractors.Flush(participants, target);
        }
    }

    internal void SettleTransactionHeat(TransactionParticipants? participants)
    {
        var entries = ParticipantSystems(participants).Select(_systems.Get).Where(entry => entry.State.Heat.HasActive).ToArray();
        using var ownership = _systems.Enter(entries.Select(entry => entry.Id), "transaction heat deadlines");
        foreach (var entry in entries)
        {
            using var context = UseSystem(entry.Id);
            entry.State.Heat.Advance(SimulationTime, participants);
        }
        using var shared = UseShared();
        _shared.Heat.Advance(SimulationTime, participants);
    }

    internal IDisposable EnterTransactionSystems(TransactionParticipants? participants) =>
        _systems.Enter(ParticipantSystems(participants), "transaction participants");

    internal IReadOnlyCollection<int> ParticipantSystems(TransactionParticipants? participants)
    {
        if (participants is null)
        {
            return _systems.Snapshot().Select(entry => entry.Id).ToArray();
        }
        if (participants.Pilots.Count == 0 && participants.Ships.Count == 0 && (participants.Resources.Count == 0 || Economy.IsLoaded))
        {
            // A population action usually names the system containing all its NPCs.
            HashSet<int>? extra = null;
            void Include(int system)
            {
                if (!participants.Systems.Contains(system))
                {
                    (extra ??= [.. participants.Systems]).Add(system);
                }
            }
            if (CurrentSystem is int scoped)
            {
                Include(scoped);
            }
            foreach (var resource in participants.Resources)
            {
                if (ResidentResourceSystem(resource) is int system && system > 0)
                {
                    Include(system);
                }
            }
            return extra is null ? participants.Systems : extra;
        }
        return ResolveParticipantSystems(participants);
    }

    private IReadOnlyCollection<int> ResolveParticipantSystems(TransactionParticipants participants)
    {
        HashSet<int> systems = [.. participants.Systems];
        if (CurrentSystem is int current)
        {
            systems.Add(current);
        }
        foreach (long pilot in participants.Pilots)
        {
            if (_pilotSystems.TryGetValue(pilot, out int system))
            {
                systems.Add(system);
            }
        }
        foreach (long ship in participants.Ships)
        {
            if (_shipSystems.TryGetValue(ship, out int system))
            {
                systems.Add(system);
            }
        }
        var pilots = participants.Pilots.Where(pilot => !_pilotSystems.ContainsKey(pilot)).ToArray();
        var ships = participants.Ships.Where(ship => !_shipSystems.ContainsKey(ship)).ToArray();
        if (pilots.Length + ships.Length == 0 && participants.Resources.Count == 0)
        {
            return systems;
        }
        if (Economy.IsLoaded)
        {
            foreach (long id in ships.Concat(pilots.Select(p => Economy.Peek<Eden.Data.World.Characters.Pilot>(p)?.ActiveShipId ?? 0)))
            {
                if (Economy.Peek<Eden.Data.World.Inventory.Ship>(id) is { } hull)
                {
                    int system =
                        Economy.Peek<Eden.Data.World.Docking.FlightPosition>(id)?.SystemId
                        ?? (hull.StructureId is long structure ? Economy.Structure(structure)?.SystemId : null)
                        ?? _database.Catalog.FindStation(hull.StationId)?.SolarSystemId
                        ?? 0;
                    if (system > 0)
                    {
                        systems.Add(system);
                    }
                }
            }
            foreach (var resource in participants.Resources)
            {
                if (ResidentResourceSystem(resource) is int system && system > 0)
                {
                    systems.Add(system);
                }
            }
            return systems;
        }
        using WorldDbContext world = new(_path) { IsResidentProjection = true };
        var memberships = world
            .Ships.Where(ship => ships.Contains(ship.Id) || world.Pilots.Any(p => pilots.Contains(p.Id) && p.ActiveShipId == ship.Id))
            .Select(ship => new { ship.StationId, System = ship.Position == null ? null : ship.Position.SystemId })
            .ToArray();
        foreach (var membership in memberships)
        {
            systems.Add(membership.System ?? _database.Catalog.FindStation(membership.StationId)!.SolarSystemId);
        }
        var npcs = participants.Resources.Where(r => r.Kind == SharedSimulationResource.Npc).Select(r => r.Id).ToArray();
        if (npcs.Length != 0)
        {
            systems.UnionWith(world.Set<Eden.Data.World.Combat.Npcs.WorldNpc>().Where(n => npcs.Contains(n.Id)).Select(n => n.SystemId));
        }
        var wrecks = participants.Resources.Where(r => r.Kind == SharedSimulationResource.Wreck).Select(r => r.Id).ToArray();
        if (wrecks.Length != 0)
        {
            systems.UnionWith(world.Set<Eden.Data.World.Loot.WorldWreck>().Where(w => wrecks.Contains(w.Id)).Select(w => w.SystemId));
        }
        return systems;
    }

    private int? ResidentResourceSystem(SimulationResource resource) =>
        resource.Kind == SharedSimulationResource.Npc
            ? Economy.NpcSystem(resource.Id)
            : Economy.Peek<Eden.Data.World.Loot.WorldWreck>(resource.Id)?.SystemId
                ?? Economy.Peek<Eden.Data.World.Structures.SavedStructureLoot>(resource.Id)?.SystemId
                ?? Economy.Peek<Eden.Data.World.Loot.SavedJetcan>(resource.Id)?.SystemId
                ?? Economy.Peek<Eden.Data.World.Inventory.SavedDeployedCargoContainer>(resource.Id)?.SystemId;

    internal void BeforeSystemsSql(string sql, bool readsResidentNpcTimer)
    {
        foreach (var entry in _systems.Snapshot())
        {
            using var context = UseSystem(entry.Id);
            using var ownership = entry.Enter("resident query projection");
            entry.State.Combat?.BeforeSql(sql, readsResidentNpcTimer);
            entry.State.Heat.BeforeSql(sql);
            if (sql.Contains("WorldWreck", StringComparison.Ordinal))
            {
                entry.State.Tractors.Flush();
            }
        }
    }

    internal void ClearSystems()
    {
        using var persistence = EnterPersistence("runtime reset");
        foreach (var entry in _systems.Snapshot())
        {
            using var context = UseSystem(entry.Id);
            using var ownership = entry.Enter("runtime reset");
            entry.State.Combat?.Clear();
            entry.State.Reads?.Clear();
            entry.State.Heat.InvalidateProfiles();
        }
    }

    internal CombatCheckpoint CaptureSystemCombat(CombatCheckpoint shared, TransactionParticipants? participants)
    {
        using var persistence = EnterPersistence("resident capture");
        List<CombatCheckpoint> captures = [shared];
        foreach (var entry in ParticipantSystems(participants).Order().Select(_systems.Get))
        {
            using var context = UseSystem(entry.Id);
            using var ownership = entry.Enter("resident capture");
            ApplyPendingChanges(entry.State);
            if (entry.State.Combat?.CaptureCheckpoint(participants) is { } capture)
            {
                captures.Add(capture);
            }
        }
        return new(
            captures.SelectMany(c => c.Ships).ToArray(),
            captures.SelectMany(c => c.Npcs).ToArray(),
            captures.SelectMany(c => c.Positions).ToArray(),
            captures.SelectMany(c => c.Drones).ToArray(),
            captures.SelectMany(c => c.Aggressions).ToArray(),
            captures.SelectMany(c => c.DroneTimers).ToArray(),
            captures.SelectMany(c => c.DroneEngagements).ToArray(),
            captures.SelectMany(c => c.DroneHostilities).ToArray(),
            captures.SelectMany(c => c.DroneTriggers).ToArray()
        );
    }

    private IEnumerable<LiveSystemState> AllStates => new[] { _shared }.Concat(_systems.Snapshot().Select(entry => entry.State));

    internal ShipHeatCheckpoint? CaptureSystemHeat()
    {
        using var persistence = EnterPersistence("heat capture");
        List<ShipHeatProjection> ships = [.. _shared.Heat.CaptureOwn()?.Ships ?? []];
        foreach (var entry in _systems.Snapshot())
        {
            using var context = UseSystem(entry.Id);
            using var ownership = entry.Enter("heat capture");
            entry.State.Heat.Advance(_clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
            ships.AddRange(entry.State.Heat.CaptureOwn()?.Ships ?? []);
        }
        return ships.Count == 0 ? null : new(ships);
    }

    private void AdvanceSystemHeat()
    {
        foreach (var entry in _systems.Snapshot().Where(entry => entry.State.Heat.HasActive))
        {
            using var context = UseSystem(entry.Id);
            using var ownership = EnterSimulation("heat deadline", entry.Id, advanceEffects: false);
            entry.State.Heat.Advance(_clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        }
    }
}
