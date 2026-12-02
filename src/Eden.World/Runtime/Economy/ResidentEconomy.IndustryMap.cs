using Eden.Data.World.Economy;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Market;
using Eden.World.Industry;
using Eden.World.Maps;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private readonly IndustryMapHistory _industryMapHistory = new();
    private readonly Dictionary<IndustryActivity, IndustryCostHistory> _industryCosts = [];
    private readonly Dictionary<IndustryActivity, (long Revision, IReadOnlyList<IndustryMapCostModifier> Rows)> _industryMapCosts = [];
    private long _industryFacilityRevision;
    private long _industryCostDeadline = long.MaxValue;
    private bool _industryCostsEnabled;

    private void IndustryJobChanged(EconomyIndustryJob? before, EconomyIndustryJob? after)
    {
        if (_live is null)
        {
            return;
        }
        if (
            before is not null
            && after is not null
            && before.StartTime == after.StartTime
            && before.StationId == after.StationId
            && before.Activity == after.Activity
            && before.DurationSeconds == after.DurationSeconds
        )
        {
            return;
        }
        if (before is not null)
        {
            _industryMapHistory.Remove(before.Id, before.StartTime);
            if (_industryCosts.TryGetValue(before.Activity, out var history))
            {
                long revision = history.Revision;
                history.Remove(before.Id);
                PublishIndustryCostChange(history, revision);
            }
        }
        long now = _owner.SimulationTime;
        if (after is null || after.StartTime <= now - IndustryCostRules.LookbackTicks)
        {
            return;
        }
        int system = Structure(after.StationId)?.SystemId ?? _database.Catalog.FindStation(after.StationId)?.SolarSystemId ?? 0;
        if (_database.Catalog.Systems.ContainsKey(system))
        {
            var history = CostHistory(after.Activity);
            long revision = history.Revision;
            history.Record(after.Id, system, after.StartTime, after.DurationSeconds, now);
            PublishIndustryCostChange(history, revision);
        }
        if (MapStatistics.IsKnownSpace(system) && after.StartTime > now - TimeSpan.TicksPerDay)
        {
            _industryMapHistory.Record(after.Id, after.StartTime, new(system, after.Activity), now);
        }
    }

    private IndustryCostHistory CostHistory(IndustryActivity activity)
    {
        if (!_industryCosts.TryGetValue(activity, out var history))
        {
            _industryCosts.Add(activity, history = new());
        }
        return history;
    }

    internal decimal IndustryCostIndex(int system, IndustryActivity activity, long now, decimal minimum)
    {
        var history = CostHistory(activity);
        AdvanceIndustryCosts(history, now);
        return history.Index(system, minimum);
    }

    private void PublishIndustryCostChange(IndustryCostHistory history, long previousRevision)
    {
        if (previousRevision != history.Revision && _industryCostsEnabled)
        {
            RefreshIndustryFacilities();
        }
        if (history.Deadline < _industryCostDeadline)
        {
            Volatile.Write(ref _industryCostDeadline, history.Deadline);
        }
    }

    private void AdvanceIndustryCosts(IndustryCostHistory history, long now)
    {
        long revision = history.Revision;
        history.Advance(now);
        PublishIndustryCostChange(history, revision);
    }

    private void IndustryCostSettingsChanged()
    {
        _industryMapCosts.Clear();
        RefreshIndustryFacilities();
    }

    internal void RefreshIndustryFacilities() => Interlocked.Increment(ref _industryFacilityRevision);

    internal long IndustryFacilityRevision()
    {
        long now = _owner.SimulationTime;
        if (Volatile.Read(ref _industryCostsEnabled) && now >= Volatile.Read(ref _industryCostDeadline))
        {
            using var owner = _owner.EnterPersistence("industry cost expiry");
            foreach (var history in _industryCosts.Values)
            {
                AdvanceIndustryCosts(history, now);
            }
            Volatile.Write(
                ref _industryCostDeadline,
                _industryCosts.Values.Select(history => history.Deadline).DefaultIfEmpty(long.MaxValue).Min()
            );
        }
        return Volatile.Read(ref _industryFacilityRevision);
    }

    internal IReadOnlyList<IndustryMapJobCount> IndustryMapJobs(IndustryActivity? activity)
    {
        using var owner = _owner.EnterPersistence("industry map history");
        if (!_loaded)
        {
            Warm();
        }
        return _industryMapHistory.Read(activity, _owner.SimulationTime);
    }

    internal IReadOnlyList<IndustryMapCostModifier> IndustryMapCosts(IndustryActivity activity)
    {
        using var owner = _owner.EnterPersistence("industry map cost indices");
        if (!_loaded)
        {
            Warm();
        }
        var history = CostHistory(activity);
        AdvanceIndustryCosts(history, _owner.SimulationTime);
        if (_industryMapCosts.TryGetValue(activity, out var cached) && cached.Revision == history.Revision)
        {
            return cached.Rows;
        }
        var policy = Peek<SavedEconomicPolicy>(WorldEconomySettings.SingletonId)!;
        var indices = (EconomyTable<SavedManufacturingIndex, EconomySavedManufacturingIndex>)_tables[typeof(SavedManufacturingIndex)];
        var systems = _database.Catalog.Systems.Keys.Where(MapStatistics.IsKnownSpace).Order();
        var rows = Array.AsReadOnly(
            systems
                .Select(system => new IndustryMapCostModifier(
                    system,
                    policy.ChargeServiceCosts
                        ? indices.Snapshot(new(system))?.Index ?? history.Index(system, policy.DefaultManufacturingIndex)
                        : 0
                ))
                .ToArray()
        );
        _industryMapCosts[activity] = (history.Revision, rows);
        return rows;
    }

    internal IReadOnlyDictionary<IndustryActivity, double> MaximumCostIndices()
    {
        using var owner = _owner.EnterPersistence("industry cost limits");
        if (!_loaded)
        {
            Warm();
        }
        long now = _owner.SimulationTime;
        var policy = Peek<SavedEconomicPolicy>(WorldEconomySettings.SingletonId)!;
        var table = (EconomyTable<SavedManufacturingIndex, EconomySavedManufacturingIndex>)_tables[typeof(SavedManufacturingIndex)];
        var overrides = table.Keys.ToDictionary(key => (int)key.Id, key => table.Snapshot(key)!.Index);
        return IndustryDefinitions.Activities.ToDictionary(activity => activity, Maximum);

        double Maximum(IndustryActivity activity)
        {
            if (!policy.ChargeServiceCosts)
            {
                return 1;
            }
            var history = CostHistory(activity);
            AdvanceIndustryCosts(history, now);
            decimal maximum = history.Maximum(policy.DefaultManufacturingIndex, overrides);
            // The pinned facility gauge divides the displayed rate by this value.
            return maximum == 0 ? 1 : (double)maximum;
        }
    }
}
