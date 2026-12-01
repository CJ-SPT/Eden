using System.Collections.Concurrent;
using Eden.Data.World.Characters;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.World.Runtime.Combat;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private readonly ConcurrentDictionary<long, long> _boosterDeadlines = [];
    private readonly BoosterExpiryIndex _allBoosterExpiries = new();
    private readonly ConcurrentDictionary<int, BoosterExpiryIndex> _systemBoosterExpiries = [];
    private readonly Dictionary<long, (EconomySavedBooster State, int System)> _timedCombatBoosters = [];
    private readonly Dictionary<long, HashSet<long>> _pilotsWithCombatBoosters = [];

    private sealed class BoosterExpiryIndex
    {
        private long _first = long.MaxValue;
        internal long First => Volatile.Read(ref _first);
        internal SortedSet<(long Deadline, long Pilot, long Item)> Entries { get; } = [];

        internal void UpdateFirst() => Volatile.Write(ref _first, Entries.Count == 0 ? long.MaxValue : Entries.Min.Deadline);
    }

    internal long CombatBoosterDeadline(long pilot, long now)
    {
        if (_boosterDeadlines.TryGetValue(pilot, out long cached) && cached > now)
        {
            return cached;
        }
        var table = (EconomyTable<SavedBooster, EconomySavedBooster>)_tables[typeof(SavedBooster)];
        long deadline = table
            .Indexed(nameof(SavedBooster.PilotId), pilot)
            .Select(table.Snapshot)
            .OfType<EconomySavedBooster>()
            .Where(row => row.DogmaJson is not null && row.ExpiresAt > now)
            .Select(row => row.ExpiresAt)
            .DefaultIfEmpty(long.MaxValue)
            .Min();
        _boosterDeadlines[pilot] = deadline;
        return deadline;
    }

    private void CombatBoosterChanged(EconomySavedBooster? before, EconomySavedBooster? after)
    {
        if (before?.DogmaJson is null && after?.DogmaJson is null)
        {
            return;
        }
        lock (_allBoosterExpiries)
        {
            if (before is { DogmaJson: not null } && _timedCombatBoosters.Remove(before.ItemId, out var expired))
            {
                _allBoosterExpiries.Entries.Remove((before.ExpiresAt, before.PilotId, before.ItemId));
                RemoveBoosterSystem(expired.State, expired.System);
                var pilotItems = _pilotsWithCombatBoosters[before.PilotId];
                pilotItems.Remove(before.ItemId);
                if (pilotItems.Count == 0)
                {
                    _pilotsWithCombatBoosters.Remove(before.PilotId);
                }
            }
            if (after is { DogmaJson: not null })
            {
                _allBoosterExpiries.Entries.Add((after.ExpiresAt, after.PilotId, after.ItemId));
                if (!_pilotsWithCombatBoosters.TryGetValue(after.PilotId, out var pilotItems))
                {
                    _pilotsWithCombatBoosters[after.PilotId] = pilotItems = [];
                }
                pilotItems.Add(after.ItemId);
                AddBoosterSystem(after, CombatBoosterSystem(after.PilotId));
            }
            _allBoosterExpiries.UpdateFirst();
        }
    }

    private void ClearCombatBoosters()
    {
        _boosterDeadlines.Clear();
        lock (_allBoosterExpiries)
        {
            _allBoosterExpiries.Entries.Clear();
            _allBoosterExpiries.UpdateFirst();
            _systemBoosterExpiries.Clear();
            _timedCombatBoosters.Clear();
            _pilotsWithCombatBoosters.Clear();
        }
    }

    private int CombatBoosterSystem(long pilot)
    {
        if (Peek<Pilot>(pilot) is not { } owner || Peek<Ship>(owner.ActiveShipId) is not { } ship)
        {
            return 0;
        }
        return Peek<FlightPosition>(ship.Id)?.SystemId
            ?? (ship.StructureId is long structure ? Structure(structure)?.SystemId : null)
            ?? _database.Catalog.FindStation(ship.StationId)?.SolarSystemId
            ?? 0;
    }

    private void AddBoosterSystem(EconomySavedBooster state, int system)
    {
        _timedCombatBoosters[state.ItemId] = (state, system);
        var index = _systemBoosterExpiries.GetOrAdd(system, static _ => new());
        index.Entries.Add((state.ExpiresAt, state.PilotId, state.ItemId));
        index.UpdateFirst();
    }

    private void RemoveBoosterSystem(EconomySavedBooster state, int system)
    {
        var index = _systemBoosterExpiries[system];
        index.Entries.Remove((state.ExpiresAt, state.PilotId, state.ItemId));
        index.UpdateFirst();
        if (index.Entries.Count == 0)
        {
            _systemBoosterExpiries.TryRemove(system, out _);
        }
    }

    private void ReindexBoosterPilot(long pilot)
    {
        if (!_pilotsWithCombatBoosters.TryGetValue(pilot, out var items))
        {
            return;
        }
        int system = CombatBoosterSystem(pilot);
        foreach (long item in items)
        {
            var (booster, before) = _timedCombatBoosters[item];
            if (before != system)
            {
                RemoveBoosterSystem(booster, before);
                AddBoosterSystem(booster, system);
            }
        }
    }

    private void ReindexLoadedCombatBoosters()
    {
        lock (_allBoosterExpiries)
        {
            // Clone/training rows can load before the pilot's location or the station is restored.
            foreach (long pilot in _pilotsWithCombatBoosters.Keys)
            {
                ReindexBoosterPilot(pilot);
            }
        }
    }

    private void ReindexCombatBoosters(IReadOnlyCollection<CombatRowChange> changes)
    {
        if (
            _allBoosterExpiries.First == long.MaxValue
            || !changes.Any(change => change.Table == "WorldPilot" || ShipLocationChanged(change))
        )
        {
            return;
        }
        lock (_allBoosterExpiries)
        {
            foreach (var change in changes)
            {
                if (change.Table == "WorldPilot")
                {
                    ReindexBoosterPilot(change.Id);
                }
                else if (ShipLocationChanged(change) && ActivePilot(change.Id) is long pilot)
                {
                    ReindexBoosterPilot(pilot);
                }
            }
        }

        static bool ShipLocationChanged(CombatRowChange change) =>
            change.Table is "WorldShip" or "WorldPositionMembership" || !change.Resident && change.Table == "WorldPosition";
    }

    internal void ExpireCombatBoosters(int? system, long now)
    {
        var index = system is int id ? _systemBoosterExpiries.GetValueOrDefault(id) : _allBoosterExpiries;
        if (index is null || now < index.First)
        {
            return;
        }
        (long Deadline, long Pilot, long Item)[] due;
        lock (_allBoosterExpiries)
        {
            due = index.Entries.GetViewBetween((0, long.MinValue, long.MinValue), (now, long.MaxValue, long.MaxValue)).ToArray();
        }
        if (due.Length == 0)
        {
            return;
        }
        using var action = Begin(new(pilots: due.Select(row => row.Pilot).Distinct().ToArray()));
        foreach (var entry in due)
        {
            if (action.Set<SavedBooster>().Find(entry.Item) is { DogmaJson: not null } row && row.ExpiresAt <= now)
            {
                action.Remove(row);
            }
        }
        action.Commit();
    }
}
