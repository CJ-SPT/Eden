using System.Collections.Concurrent;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Contracts;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.Data.World.Propulsion;
using Eden.Data.World.Repair;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Propulsion;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private readonly ConcurrentDictionary<long, byte> _pilotIdentities = new();
    private readonly ConcurrentDictionary<long, bool> _shipStorage = new();
    private readonly ConcurrentDictionary<int, int> _pilotMissileSystems = new();
    private readonly ConcurrentDictionary<int, int> _structureMissileSystems = new();
    private readonly ConcurrentDictionary<long, int> _npcMissilePilots = new();
    private readonly ConcurrentDictionary<long, int> _missileReportPilots = new();
    private readonly ConcurrentDictionary<long, byte> _missileImpacts = new();
    private readonly ConcurrentDictionary<long, MissileMotionHistory> _missileMotion = [];
    private readonly SortedSet<(long EndedAt, long Id)> _npcMissileEnds = [];
    private readonly SortedSet<(long EndedAt, long Id)> _reportedMissileEnds = [];
    private long _oldestNpcMissileEnd = long.MaxValue;
    private readonly ConcurrentDictionary<long, long> _npcEwarTargets = new();
    private readonly ConcurrentDictionary<long, long> _npcEwarSources = new();
    private readonly ConcurrentDictionary<long, long> _tackleTargets = new();
    private readonly ConcurrentDictionary<long, long> _playerEwarTargets = new();
    private long _effectRevision;
    private int _tackleRows;
    private int _playerEwarRows;

    private void ClearCombatIndexes()
    {
        _pilotIdentities.Clear();
        _shipStorage.Clear();
        _vacantShipIdentities.Clear();
        _pilotMissileSystems.Clear();
        _structureMissileSystems.Clear();
        _npcMissilePilots.Clear();
        _missileReportPilots.Clear();
        _missileImpacts.Clear();
        _missileMotion.Clear();
        _npcMissileEnds.Clear();
        _reportedMissileEnds.Clear();
        Volatile.Write(ref _oldestNpcMissileEnd, long.MaxValue);
        _npcEwarTargets.Clear();
        _npcEwarSources.Clear();
        _tackleTargets.Clear();
        _playerEwarTargets.Clear();
        _independentEwarEnds.Clear();
        _structureTackleEnds.Clear();
        _effectRevision = 0;
        _tackleRows = 0;
        _playerEwarRows = 0;
    }

    private void PilotIdentityChanged(EconomyPilot? before, EconomyPilot? after)
    {
        if (after is not null)
        {
            _pilotIdentities.TryAdd(after.Id, 0);
        }
        else if (before is not null)
        {
            _pilotIdentities.TryRemove(before.Id, out _);
        }
    }

    private void ShipIdentityChanged(EconomyShip? before, EconomyShip? after)
    {
        if (after is not null)
        {
            bool stored = after.StoredInId.HasValue;
            if (before is null || before.StoredInId.HasValue != stored)
            {
                _shipStorage[after.Id] = stored;
            }
        }
        else if (before is not null)
        {
            _shipStorage.TryRemove(before.Id, out _);
        }
    }

    internal bool IsShip(long ship) => _shipStorage.ContainsKey(ship);

    internal bool CanPublishShipMotion(long ship) => _shipStorage.TryGetValue(ship, out bool stored) && !stored;

    internal bool CanProbeDefenseShip(long pilot, long ship, int system, bool cold)
    {
        if (!_loaded || _transaction || _owner.SqlConnections != 0 && (_owner.HasOpenSqlTransaction || _owner.HasUnpublishedSqlChanges))
        {
            return false;
        }
        var pilots = (EconomyTable<Pilot, EconomyPilot>)_tables[typeof(Pilot)];
        var ships = (EconomyTable<Ship, EconomyShip>)_tables[typeof(Ship)];
        var positions = (EconomyTable<FlightPosition, EconomyFlightPosition>)_tables[typeof(FlightPosition)];
        if (
            pilots.Snapshot(new(pilot))?.ActiveShipId != ship
            || ships.Snapshot(new(ship))?.OwnerId != pilot
            || positions.Snapshot(new(ship))?.SystemId != system
            || _tables[typeof(SavedContractEscrow)].Contains(new(ship))
        )
        {
            return false;
        }
        // A cold hydrate applies completed paid repairs. Keep it whenever this hull has pending repairs.
        var repairs = (EconomyTable<PendingLocalRepair, EconomyPendingLocalRepair>)_tables[typeof(PendingLocalRepair)];
        return !cold || repairs.Indexed(nameof(PendingLocalRepair.ShipId), ship).Count == 0;
    }

    internal bool HasUnexpiredPlayerHostility(long ship, long now)
    {
        var attacks = (EconomyTable<SavedPilotHostility, EconomySavedPilotHostility>)_tables[typeof(SavedPilotHostility)];
        foreach (var key in attacks.Indexed(nameof(SavedPilotHostility.TargetShipId), ship))
        {
            if (attacks.Snapshot(key) is { ExpiresAt: var expires } && expires > now)
            {
                return true;
            }
        }
        return false;
    }

    internal bool CanSkipAutomaticStructureTackle(long ship)
    {
        if (!_owner.HasPersistenceOwnership || !_loaded || _transaction || _owner.SqlConnections != 0)
        {
            return false;
        }
        var attacks = (EconomyTable<SavedPilotHostility, EconomySavedPilotHostility>)_tables[typeof(SavedPilotHostility)];
        return attacks.Indexed(nameof(SavedPilotHostility.SourceShipId), ship).Count == 0;
    }

    internal bool HasPilotMissiles(int system) => _pilotMissileSystems.ContainsKey(system);

    internal bool HasStructureMissiles(int system) => _structureMissileSystems.ContainsKey(system);

    internal IReadOnlyCollection<int> StructureMissileSystems => _structureMissileSystems.Keys.ToArray();

    internal bool HasShipLoss(long ship) => _tables[typeof(ShipLoss)].Contains(new(ship));

    private EconomyTable<WorldNpc, EconomyWorldNpc> NpcTable => (EconomyTable<WorldNpc, EconomyWorldNpc>)_tables[typeof(WorldNpc)];

    internal int? NpcSystem(long id) => NpcTable.Snapshot(new(id))?.SystemId;

    internal bool NpcAvailable(long id) => NpcTable.Snapshot(new(id)) is { DestroyedAt: null, RetiredAt: null };

    internal IEnumerable<EconomyWorldNpc> PopulationMembers(int system)
    {
        var npcs = NpcTable;
        return npcs.Indexed(nameof(WorldNpc.SystemId), system).Select(npcs.Snapshot).OfType<EconomyWorldNpc>();
    }

    internal bool HasMissileReports(long pilot) => _missileReportPilots.ContainsKey(pilot);

    internal bool MissileImpacted(long id) => _missileImpacts.ContainsKey(id);

    internal bool HasIncomingNpcMissiles(long pilot) => _npcMissilePilots.ContainsKey(pilot);

    internal bool HasNpcMissileWork(long pilot, long oldest) =>
        HasIncomingNpcMissiles(pilot) || Volatile.Read(ref _oldestNpcMissileEnd) < oldest;

    internal IEnumerable<long> ExpiredMissileHistory(long oldest, bool npcOnly) =>
        (npcOnly ? _npcMissileEnds : _reportedMissileEnds).TakeWhile(row => row.EndedAt < oldest).Select(row => row.Id);

    internal bool HasTackleRows => Volatile.Read(ref _tackleRows) != 0;
    internal bool HasPlayerEwarRows => Volatile.Read(ref _playerEwarRows) != 0;

    // Both version maps have an entry only while a committed row targets this ship.
    internal bool CanSkipMiningEffectReads(long ship) =>
        _owner.HasPersistenceOwnership
        && _loaded
        && !_transaction
        && _owner.SqlConnections == 0
        && !_npcEwarTargets.ContainsKey(ship)
        && !_tackleTargets.ContainsKey(ship);

    internal long NpcEwarTargetVersion(long ship) => _npcEwarTargets.GetValueOrDefault(ship);

    internal long NpcEwarSourceVersion(long npc) => _npcEwarSources.GetValueOrDefault(npc);

    internal long TackleTargetVersion(long ship) => _tackleTargets.GetValueOrDefault(ship);

    internal long PlayerEwarTargetVersion(long target) => _playerEwarTargets.GetValueOrDefault(target);

    private static void AdjustCount<TKey>(ConcurrentDictionary<TKey, int> counts, TKey key, bool add)
        where TKey : notnull
    {
        if (add)
        {
            counts.AddOrUpdate(key, 1, (_, count) => checked(count + 1));
        }
        else if (counts.TryGetValue(key, out int count))
        {
            if (count == 1)
            {
                counts.TryRemove(key, out _);
            }
            else
            {
                counts[key] = count - 1;
            }
        }
    }

    internal MissileMotionHistory? MissileHistory(long id) => _missileMotion.GetValueOrDefault(id);

    private void MissileChanged(EconomyWorldMissile? before, EconomyWorldMissile? after)
    {
        if (
            before is not null
            && after is not null
            && before.SourceKind == after.SourceKind
            && before.SystemId == after.SystemId
            && before.TargetId == after.TargetId
            && before.TargetKind == after.TargetKind
            && before.PilotId == after.PilotId
            && before.Status == after.Status
            && (before.Outcome is not null && !before.Reported) == (after.Outcome is not null && !after.Reported)
            && before.EndedAt == after.EndedAt
        )
        {
            return;
        }
        if (
            before?.Status == MissileFlightStatus.Flying
            && (after?.Status != MissileFlightStatus.Flying || before.TargetId != after.TargetId)
        )
        {
            if (_missileMotion[before.TargetId].RemoveFlight())
            {
                _missileMotion.TryRemove(before.TargetId, out _);
            }
        }
        if (
            after?.Status == MissileFlightStatus.Flying
            && (before?.Status != MissileFlightStatus.Flying || after.TargetId != before.TargetId)
        )
        {
            _missileMotion.GetOrAdd(after.TargetId, static _ => new()).AddFlight(after);
        }
        void Update(EconomyWorldMissile row, bool add)
        {
            if (row.Status is MissileFlightStatus.Flying or MissileFlightStatus.Attached)
            {
                if (row.SourceKind is MissileSourceKind.Pilot or MissileSourceKind.Structure)
                {
                    AdjustCount(_pilotMissileSystems, row.SystemId, add);
                    if (row.TargetKind == MissileTargetKind.Structure)
                    {
                        AdjustCount(_structureMissileSystems, row.SystemId, add);
                    }
                }
                else if (row.SourceKind == MissileSourceKind.Npc)
                {
                    AdjustCount(_npcMissilePilots, row.PilotId, add);
                }
            }
            if (
                (row.SourceKind == MissileSourceKind.Pilot || row.SourceKind == MissileSourceKind.Structure)
                && row.Outcome is not null
                && !row.Reported
            )
            {
                AdjustCount(_missileReportPilots, row.PilotId, add);
            }
            if (row.Status is MissileFlightStatus.Impact or MissileFlightStatus.Attached)
            {
                if (add)
                {
                    _missileImpacts[row.Id] = 0;
                }
                else
                {
                    _missileImpacts.TryRemove(row.Id, out _);
                }
            }
            if (row.EndedAt is not long ended)
            {
                return;
            }
            if (row.SourceKind == MissileSourceKind.Npc)
            {
                UpdateEnd(_npcMissileEnds, ended, row.Id, add);
            }
            if (row.Outcome is null || row.Reported)
            {
                UpdateEnd(_reportedMissileEnds, ended, row.Id, add);
            }
        }
        if (before is not null)
        {
            Update(before, false);
        }
        if (after is not null)
        {
            Update(after, true);
        }
        Volatile.Write(ref _oldestNpcMissileEnd, _npcMissileEnds.Count == 0 ? long.MaxValue : _npcMissileEnds.Min.EndedAt);
    }

    private static void UpdateEnd(SortedSet<(long EndedAt, long Id)> ends, long ended, long id, bool add)
    {
        if (add)
        {
            ends.Add((ended, id));
        }
        else
        {
            ends.Remove((ended, id));
        }
    }

    private static void EffectVersion(ConcurrentDictionary<long, long> versions, long key, bool present, long revision)
    {
        if (present)
        {
            versions[key] = revision;
        }
        else
        {
            versions.TryRemove(key, out _);
        }
    }

    private void NpcEwarChanged(EconomyWorldNpcEwar? before, EconomyWorldNpcEwar? after)
    {
        if (before == after)
        {
            return;
        }
        long revision = checked(++_effectRevision);
        var table = (EconomyTable<WorldNpcEwar, EconomyWorldNpcEwar>)_tables[typeof(WorldNpcEwar)];
        void Target(long id) =>
            EffectVersion(_npcEwarTargets, id, table.Indexed(nameof(WorldNpcEwar.TargetShipId), id).Count != 0, revision);
        void Source(long id) => EffectVersion(_npcEwarSources, id, table.Indexed(nameof(WorldNpcEwar.NpcId), id).Count != 0, revision);
        if (before is not null && before.TargetShipId != after?.TargetShipId)
        {
            Target(before.TargetShipId);
        }
        if (before is not null && before.NpcId != after?.NpcId)
        {
            Source(before.NpcId);
        }
        if (after is not null)
        {
            Target(after.TargetShipId);
            Source(after.NpcId);
        }
    }

    private void TackleChanged(EconomyWorldTackle? before, EconomyWorldTackle? after)
    {
        if (before == after)
        {
            return;
        }
        if (before?.SourceStructureId is not null)
        {
            _structureTackleEnds.Remove((before.ExpiresAt, before.ModuleId, before.SystemId));
        }
        if (after?.SourceStructureId is not null)
        {
            _structureTackleEnds.Add((after.ExpiresAt, after.ModuleId, after.SystemId));
        }
        if (before is null)
        {
            Interlocked.Increment(ref _tackleRows);
        }
        else if (after is null)
        {
            Interlocked.Decrement(ref _tackleRows);
        }
        long revision = checked(++_effectRevision);
        var table = (EconomyTable<WorldTackle, EconomyWorldTackle>)_tables[typeof(WorldTackle)];
        void Target(long id) =>
            EffectVersion(
                _tackleTargets,
                id,
                table.Indexed(nameof(WorldTackle.TargetId), id).Any(key => table.Snapshot(key)?.TargetKind == TackleTargetKind.Ship),
                revision
            );
        if (
            before?.TargetKind == TackleTargetKind.Ship
            && (before.TargetId != after?.TargetId || after?.TargetKind != TackleTargetKind.Ship)
        )
        {
            Target(before.TargetId);
        }
        if (after?.TargetKind == TackleTargetKind.Ship)
        {
            Target(after.TargetId);
        }
    }

    private readonly SortedSet<(long End, long Module, int System)> _structureTackleEnds = [];

    internal long[] DueStructureTackles(int? system, long now) =>
        _structureTackleEnds.Count == 0 || _structureTackleEnds.Min.End > now ? [] : CollectStructureTackles(system, now);

    private long[] CollectStructureTackles(int? system, long now) =>
        _structureTackleEnds
            .TakeWhile(row => row.End <= now)
            .Where(row => system is null || row.System == system)
            .Select(row => row.Module)
            .ToArray();

    private readonly SortedSet<(long End, long Module, long Target, int System)> _independentEwarEnds = [];

    internal (long Module, long Target)[] DueIndependentEwar(int? system, long now) =>
        _independentEwarEnds.Count == 0 || _independentEwarEnds.Min.End > now ? [] : CollectIndependentEwar(system, now);

    private (long Module, long Target)[] CollectIndependentEwar(int? system, long now) =>
        _independentEwarEnds
            .TakeWhile(row => row.End <= now)
            .Where(row => system is null || row.System == system)
            .Select(row => (row.Module, row.Target))
            .ToArray();

    private void PlayerEwarChanged(EconomyWorldPlayerEwar? before, EconomyWorldPlayerEwar? after)
    {
        void Deadline(EconomyWorldPlayerEwar? row, bool add)
        {
            if (row is null)
            {
                return;
            }
            var contact = System.Text.Json.JsonSerializer.Deserialize<Eden.Gameplay.Combat.ElectronicWarfareContact>(row.ContactJson)!;
            if (
                Eden.Gameplay.Combat.AreaWeaponRules.IsProjector(contact.Module.Effect)
                || Eden.Gameplay.Structures.StructureWeaponRules.IsElectronicWarfare(contact.Module.Effect)
            )
            {
                var key = (contact.ExpiresAt, row.ModuleId, row.TargetId, row.SystemId);
                if (add)
                {
                    _independentEwarEnds.Add(key);
                }
                else
                {
                    _independentEwarEnds.Remove(key);
                }
            }
        }
        Deadline(before, false);
        Deadline(after, true);
        if (before == after)
        {
            return;
        }
        if (before is null)
        {
            Interlocked.Increment(ref _playerEwarRows);
        }
        else if (after is null)
        {
            Interlocked.Decrement(ref _playerEwarRows);
        }
        long revision = checked(++_effectRevision);
        if (before is not null && before.TargetId != after?.TargetId)
        {
            RevisePlayerEwarTarget(before.TargetId, revision);
        }
        if (after is not null)
        {
            RevisePlayerEwarTarget(after.TargetId, revision);
        }
    }

    private void RevisePlayerEwarTarget(long id, long revision)
    {
        var table = (EconomyTable<WorldPlayerEwar, EconomyWorldPlayerEwar>)_tables[typeof(WorldPlayerEwar)];
        bool any = _tables[typeof(SavedWebification)].Contains(new(id)) || table.Indexed(nameof(WorldPlayerEwar.TargetId), id).Count != 0;
        EffectVersion(_playerEwarTargets, id, any, revision);
    }
}
