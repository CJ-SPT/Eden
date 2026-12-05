using System.Text.Json.Serialization;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Maps;

namespace Eden.Gameplay.Capsuleers;

[JsonConverter(typeof(JsonStringEnumConverter<CapsuleerRegionAccess>))]
public enum CapsuleerRegionAccess
{
    WorkAndTransit,
    TransitOnly,
    Excluded,
}

public sealed record CapsuleerRosterOverride(decimal? TrafficMultiplier = null, int? MiningCrewSize = null);

public readonly record struct CapsuleerRosterLimits(decimal TrafficMultiplier, int MiningCrewSize);

public static class CapsuleerPopulationRules
{
    public const int MaximumTrafficMultiplier = 10;
    public const int MaximumGateVisitors = 16;
    public const int MaximumActivePilotCap = 1_000_000;
    public const int MaximumHomeRosterSlots = TrafficJourneyRules.HomeRosterSlots * MaximumTrafficMultiplier;
    private const int FractionPrecision = 1_000_000;

    public static void Validate(CapsuleerPopulationPolicy policy)
    {
        ValidateTraffic(policy.TrafficMultiplier, policy.GateVisitors);
        policy.Freight.Validate();
        if (policy.CivilianTravel is null || policy.MiningRoutine is null || policy.Pve is null)
        {
            throw new InvalidDataException("Civilian travel, mining and PvE bot settings are required.");
        }
        policy.CivilianTravel.Validate();
        policy.MiningRoutine.Validate();
        policy.Pve.Validate();
        if (policy.Patrol is null || policy.CombatRoutine is null || policy.RegionalRoutine is null)
        {
            throw new InvalidDataException("Patrol, combat and regional conflict bot settings are required.");
        }
        policy.Patrol.Validate();
        policy.CombatRoutine.Validate();
        policy.RegionalRoutine.Validate();
        if (
            policy.PreparationRoutine is null
            || policy.IndustryRoutine is null
            || policy.CareerRoutine is null
            || policy.OrganizationRoutine is null
        )
        {
            throw new InvalidDataException("Preparation, industry, career and organization bot settings are required.");
        }
        policy.PreparationRoutine.Validate();
        policy.IndustryRoutine.Validate();
        policy.CareerRoutine.Validate();
        policy.OrganizationRoutine.Validate();
        if (policy.RatDamageReductionPercent is < 0 or > 100)
        {
            throw new InvalidDataException("Bot rat damage reduction must be between 0 and 100 percent.");
        }
        if (policy.ActivePilotCap is < 0 or > MaximumActivePilotCap)
        {
            throw new InvalidDataException("The active bot cap must be between 0 (unlimited) and 1,000,000.");
        }
        if (
            !Configurable(policy.DefaultRegionAccess)
            || policy.RegionAccess is null
            || policy.RegionAccess.Values.Any(value => !Configurable(value))
        )
        {
            throw new InvalidDataException("Region access must be Work and transit or Transit only.");
        }
        if (policy.SystemAccess is null || policy.SystemAccess.Values.Any(value => !Configurable(value)))
        {
            throw new InvalidDataException("System access must be Work and transit or Transit only.");
        }
        ValidateRosterOverrides(policy.RegionRosterOverrides);
        ValidateRosterOverrides(policy.SystemRosterOverrides);
        if (policy.RegionalOperationsPerGroup is < 1 or > 3)
        {
            throw new InvalidDataException("Regional groups may run between one and three simultaneous operations.");
        }
        if (policy.RoamingGangSize is < RoamingGangRules.MinimumMembers or > RoamingGangRules.MaximumMembers)
        {
            throw new InvalidDataException("Roaming gangs must have between three and six members.");
        }
        if (policy.InterdictorPercent is < 0 or > 100 || policy.CampPercent is < 0 or > 100 || policy.CampSeconds is < 30 or > 1800)
        {
            throw new InvalidDataException("Camp chance must be 0 to 100 percent and shifts must be 30 to 1800 seconds.");
        }
        if (policy.RoamPercent is < 0 or > 100 || policy.GeneratedCombatPercent is < 0 or > 100)
        {
            throw new InvalidDataException("Patrol percentages must be between 0 and 100.");
        }
    }

    private static void ValidateRosterOverrides(IReadOnlyDictionary<int, CapsuleerRosterOverride> overrides)
    {
        if (
            overrides is null
            || overrides.Values.Any(value =>
                value is null
                || value is { TrafficMultiplier: null, MiningCrewSize: null }
                || value.TrafficMultiplier is < 0 or > MaximumTrafficMultiplier
                || value.MiningCrewSize is < 0 or > CapsuleerMiningRules.MaximumCrew
            )
        )
        {
            throw new InvalidDataException("Each bot roster override must set station traffic (0 to 10) or mining crew size (0 to 3).");
        }
    }

    private static void ValidateTraffic(decimal multiplier, int gateVisitors)
    {
        if (multiplier is < 0 or > MaximumTrafficMultiplier || gateVisitors is < 0 or > MaximumGateVisitors)
        {
            throw new InvalidDataException("Simulated-pilot traffic density must be between 0 and 10, and gate visitors between 0 and 16.");
        }
    }

    private static bool Configurable(CapsuleerRegionAccess access) =>
        access is CapsuleerRegionAccess.WorkAndTransit or CapsuleerRegionAccess.TransitOnly;

    public static bool AllowsTransit(int regionId) => !JoveEmpire.ContainsRegion(regionId);

    public static CapsuleerRegionAccess WorkAccess(CapsuleerPopulationPolicy policy, int systemId, int regionId) =>
        AllowsTransit(regionId)
            ? policy.SystemAccess.GetValueOrDefault(systemId, policy.RegionAccess.GetValueOrDefault(regionId, policy.DefaultRegionAccess))
            : CapsuleerRegionAccess.Excluded;

    public static bool AllowsWork(CapsuleerPopulationPolicy policy, int systemId, int regionId) =>
        WorkAccess(policy, systemId, regionId) == CapsuleerRegionAccess.WorkAndTransit;

    public static CapsuleerRosterLimits RosterLimits(CapsuleerPopulationPolicy policy, int systemId, int regionId)
    {
        var system = policy.SystemRosterOverrides.GetValueOrDefault(systemId);
        var region = policy.RegionRosterOverrides.GetValueOrDefault(regionId);
        return new(
            system?.TrafficMultiplier ?? region?.TrafficMultiplier ?? policy.TrafficMultiplier,
            system?.MiningCrewSize ?? region?.MiningCrewSize ?? policy.MiningRoutine.CrewSize
        );
    }

    public static string Describe(CapsuleerRegionAccess access) =>
        access switch
        {
            CapsuleerRegionAccess.WorkAndTransit => "Work and transit",
            CapsuleerRegionAccess.TransitOnly => "Transit only",
            _ => "Excluded",
        };

    public static int AvailableSlots(int activePilotCap, int admitted) =>
        activePilotCap == 0 ? int.MaxValue : Math.Max(0, activePilotCap - admitted);

    public static bool Included(CapsuleerCareer career, int slot, int trafficCount, CapsuleerPopulationPolicy policy) =>
        policy.Enabled
        && career switch
        {
            CapsuleerCareer.Mining => policy.Miners,
            CapsuleerCareer.Hauling => slot < MaximumHomeRosterSlots
                ? slot < trafficCount
                : slot / TrafficJourneyRules.VisitorSlotStride < policy.GateVisitors,
            _ => false,
        };

    public static int Traffic(int baseline, long seed, int system, CapsuleerPopulationPolicy policy) =>
        Traffic(baseline, seed, system, policy, policy.TrafficMultiplier);

    public static int Traffic(int baseline, long seed, int system, CapsuleerPopulationPolicy policy, decimal multiplier)
    {
        ValidateTraffic(multiplier, policy.GateVisitors);
        ArgumentOutOfRangeException.ThrowIfNegative(baseline);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(baseline, TrafficJourneyRules.HomeRosterSlots);
        if (!policy.Enabled)
        {
            return 0;
        }
        decimal scaled = baseline * multiplier;
        int count = (int)decimal.Floor(scaled);
        // Stable fractional rounding keeps a reduced density spread across systems, including one-pilot branches.
        decimal fraction = scaled - count;
        ulong draw = CapsuleerProvisioningRules.Seed(seed, system, CapsuleerCareer.Hauling) % FractionPrecision;
        return count + (draw < fraction * FractionPrecision ? 1 : 0);
    }
}
