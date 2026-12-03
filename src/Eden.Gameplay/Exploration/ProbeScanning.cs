using Eden.Gameplay.Ammunition;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Exploration;

public sealed record ProbeBonuses(double ShipStrength, double ShipDeviation, double ModuleStrength, double ModuleDeviation);

public sealed record ProbeProfile(
    double Strength,
    double BaseRangeAu,
    double RangeFactor,
    double DeviationAu,
    double LifetimeMs,
    ProbeBonuses? Bonuses = null
);

public sealed record ScanProbe(
    long Id,
    int TypeId,
    int SystemId,
    SpacePosition Position,
    long ExpiresAt,
    ProbeProfile Profile,
    bool Inactive = false,
    ProbeTransit? Transit = null
);

public sealed record ProbeTransit(
    SpacePosition Origin,
    SpacePosition Destination,
    long DepartsAt,
    long ArrivesAt,
    long? ReturnShipId = null
)
{
    public SpacePosition PositionAt(long now) =>
        now >= ArrivesAt ? Destination
        : now <= DepartsAt ? Origin
        : Origin + (Destination - Origin) * ((now - DepartsAt) / (double)(ArrivesAt - DepartsAt));
}

public sealed record ProbePlacement(long Id, SpacePosition Destination, int RangeStep);

public sealed record ProbeScanResult(CombatAnomaly Site, double Certainty, SpacePosition Position, double Deviation);

public enum CombatProbeGroup
{
    Fighter = 2,
    Ship = 4,
    Structure = 5,
    Drone = 6,
    Npc = 10,
    Deployable = 12,
    FilamentTrace = 14,
}

public sealed record CombatProbeContact(
    long ItemId,
    int TypeId,
    int GroupId,
    CombatProbeGroup ScanGroup,
    SpacePosition Position,
    double SignatureRadius,
    double SensorStrength
);

public sealed record CombatProbeScanResult(CombatProbeContact Contact, double Certainty, SpacePosition Position, double Deviation);

public sealed record ProbeScanCompletion(IReadOnlyList<ProbeScanResult> Signatures, IReadOnlyList<CombatProbeScanResult> Contacts)
{
    public static ProbeScanCompletion Empty { get; } = new([], []);
}

public sealed record ProbeScan(
    long ShipId,
    int SystemId,
    long StartedAt,
    long ReadyAt,
    IReadOnlyList<ScanProbe> Probes,
    IReadOnlyList<ProbeScanResult> Results,
    IReadOnlyList<ProbePlacement>? CombatPlacements = null
);

public sealed record MoonSurveyLaunch(
    long Id,
    int TypeId,
    SpacePosition Position,
    long ReadyAt,
    double MaximumRange,
    long? TargetId,
    IReadOnlyList<Structures.MoonOreShare> Composition,
    Magazine Magazine,
    MoonSurveyProbeMotion Motion
);

public sealed record MoonSurveyProbeMotion(
    long StartedAt,
    SpacePosition Destination,
    SpacePosition Velocity,
    double Mass,
    float Radius,
    float MaximumSpeed,
    float Agility
);

public sealed record ProbeLaunch(IReadOnlyList<ScanProbe> Probes, Magazine Magazine);

public sealed record ProbeRecovery(IReadOnlyList<long> Removed, IReadOnlyList<InventoryChange> Items, IReadOnlyList<ScanProbe> Returning);

public sealed record ProbeSignatureSelection(IReadOnlySet<long> SiteIds, IReadOnlySet<string> TargetIds)
{
    public bool Includes(CombatAnomaly site) =>
        SiteIds.Count == 0 && TargetIds.Count == 0 || SiteIds.Contains(site.Id) || TargetIds.Contains(site.TargetId);
}

public interface IPilotProbeScanning
{
    IReadOnlyList<ScanProbe> List(long pilotId, int systemId, long now);
    ProbeScan? Pending(long pilotId);
    bool IsLauncher(long pilotId, long moduleId);
    ProbeLaunch Launch(long pilotId, long moduleId, int count, long now);
    bool IsSurveyLauncher(long pilotId, long moduleId);
    MoonSurveyLaunch LaunchSurvey(long pilotId, long moduleId, SpacePosition heading, long now);
    IReadOnlyList<ScanProbe> SetActivity(long pilotId, IReadOnlyList<long> ids, bool active, long now);
    ProbeRecovery Recover(long pilotId, IReadOnlyList<long> ids, long now);
    void SettleDue(long pilotId, int systemId, long now);
    void Destroy(long pilotId, long id, long now);
    ProbeScan Begin(long pilotId, IReadOnlyList<ProbePlacement> placements, long now);
    ProbeScanCompletion Complete(long pilotId, ProbeScan scan, long now);
    bool Resolved(long pilotId, long siteId, int systemId, long now);
    IReadOnlyList<ScanProbe> OverrideExpiry(long pilotId, long durationMilliseconds, long now);
    IReadOnlyList<ProbeScanResult> ResolveForQualityAssurance(long pilotId, ProbeSignatureSelection selection, long now);
}

public static class ProbeScanRules
{
    // Build 3662168 ProbeScannerPalette.QASetProbeDuration uses a maximum of 7,200 seconds.
    public const long MaximumQaDurationMilliseconds = 7_200 * 1_000L;

    // Build 3662168 probescanning.explorationSites uses the strength attribute as the signature type.
    public static int SignatureTypeOf(CombatAnomaly site) =>
        site.Wormhole ? WormholeRules.StrengthAttribute
        : site.Mining == Mining.MiningFamily.Gas ? Mining.MiningSiteRules.GasStrengthAttribute
        : site.Mining == Mining.MiningFamily.Ore ? Mining.MiningSiteRules.OreStrengthAttribute
        : site.Exploration switch
        {
            ExplorationKind.Data or ExplorationKind.Ghost => HackingRules.DataStrengthAttribute,
            ExplorationKind.Relic => HackingRules.RelicStrengthAttribute,
            _ => CombatAnomalyRules.CombatStrengthAttribute,
        };

    // Eden flight policy for autonomous scanner probes, rounded to whole milliseconds on the wire.
    private const double TransitAuPerSecond = 8;
    private const double MinimumTransitSeconds = 1;
    private const double MaximumTransitSeconds = 15;

    public static ProbeTransit? Transit(SpacePosition origin, SpacePosition destination, long now)
    {
        if (origin == destination)
        {
            return null;
        }
        double seconds = Math.Clamp(
            origin.DistanceTo(destination) / (TransitAuPerSecond * AstronomicalUnit),
            MinimumTransitSeconds,
            MaximumTransitSeconds
        );
        long duration = (long)Math.Ceiling(seconds * 1000) * TimeSpan.TicksPerMillisecond;
        return new(origin, destination, now, checked(now + duration));
    }

    public const int ScienceSkill = 3402;
    public const int AstrometricsSkill = 3412;
    public const int RangefindingSkill = 25739;
    public const int PinpointingSkill = 25810;
    public const int AcquisitionSkill = 25811;
    public static IReadOnlyList<int> Skills { get; } = [AstrometricsSkill, RangefindingSkill, PinpointingSkill, AcquisitionSkill];
    public const int LauncherGroup = 481;
    public const int PrototypeIrisLauncher = 2083;
    public const int ProbeGroup = 479;
    public const int SurveyLauncherGroup = 1226;
    public const int MaximumProbes = 8;
    public const int RangeSteps = 8;
    public const int SignaturesPerSystem = 2;
    public const int MaximumSignatureDifficulty = 2;
    public const long FirstProbeId = 7_300_000_000_000;
    public const double AstronomicalUnit = 149_597_870_700;
    public const double MaximumPosition = 250 * AstronomicalUnit;
    public const double GroupThreshold = 0.25;
    public const double NameThreshold = 0.75;
    public const int SignatureGroup = 502;
    public const int SignatureType = 19728;
    public const int SignatureScanGroup = 3;

    public static void Validate(ProbePlacement placement, ProbeProfile profile)
    {
        if (
            placement.RangeStep is < 1 or > RangeSteps
            || !Finite(placement.Destination)
            || placement.Destination.Length > MaximumPosition
            || !double.IsFinite(profile.Strength)
            || profile.Strength <= 0
            || !double.IsFinite(profile.BaseRangeAu)
            || profile.BaseRangeAu <= 0
            || !double.IsFinite(profile.RangeFactor)
            || profile.RangeFactor <= 1
            || !double.IsFinite(profile.DeviationAu)
            || profile.DeviationAu < 0
        )
        {
            throw new InvalidDataException("Invalid probe position, range or scan profile.");
        }
    }

    public static bool Finite(SpacePosition p) => double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z);

    public static ProbeScanResult? Scan(CombatAnomaly site, IReadOnlyList<(ScanProbe Probe, ProbePlacement Placement)> probes) =>
        new ProbeScanFormation(probes).Scan(site);
}

// CCP's server solver is not exported. Eden measures coverage and three-dimensional
// geometry deterministically, so repeating the same formation cannot reroll a hit.
public sealed class ProbeScanFormation
{
    private const int MinimumResolvingProbes = 4;
    private const double StrengthPerDifficulty = 20;
    private const double MinimumCombatStrength = 0.25;
    private const double MinimumGeometry = 0.05;
    private const double BaseGeometryContribution = 0.5;
    private const double UnusableSignal = 0.001;
    private readonly ProbeSphere[] _spheres;

    private readonly record struct ProbeSphere(SpacePosition Center, double Radius, double Strength, double Deviation);

    public ProbeScanFormation(IReadOnlyList<(ScanProbe Probe, ProbePlacement Placement)> probes)
    {
        _spheres = probes
            .Select(p =>
            {
                ProbeScanRules.Validate(p.Placement, p.Probe.Profile);
                double scale = Math.Pow(p.Probe.Profile.RangeFactor, p.Placement.RangeStep - 1);
                return new ProbeSphere(
                    p.Placement.Destination,
                    p.Probe.Profile.BaseRangeAu * scale * ProbeScanRules.AstronomicalUnit,
                    p.Probe.Profile.Strength / scale,
                    p.Probe.Profile.DeviationAu * scale * ProbeScanRules.AstronomicalUnit
                );
            })
            .ToArray();
    }

    public bool Covers(SpacePosition position) => _spheres.Any(p => p.Center.DistanceTo(position) < p.Radius);

    public ProbeScanResult? Scan(CombatAnomaly site) =>
        Measure(site.Id, site.Position, StrengthPerDifficulty * Math.Max(1, site.Difficulty)) is { } measured
            ? new(site, measured.Certainty, measured.Position, measured.Deviation)
            : null;

    public CombatProbeScanResult? Scan(CombatProbeContact contact)
    {
        // EVE.js 261108.1 scales the strength needed by the sensor/signature ratio.
        double required = Math.Max(
            MinimumCombatStrength,
            StrengthPerDifficulty * Math.Max(1, contact.SensorStrength) / Math.Max(1, contact.SignatureRadius)
        );
        return Measure(contact.ItemId, contact.Position, required) is { } measured
            ? new(contact, measured.Certainty, measured.Position, measured.Deviation)
            : null;
    }

    private (double Certainty, SpacePosition Position, double Deviation)? Measure(long itemId, SpacePosition position, double required)
    {
        var covering = _spheres
            .Select(p => p with { Strength = p.Strength * Math.Max(0, 1 - Math.Pow(p.Center.DistanceTo(position) / p.Radius, 2)) })
            .Where(p => p.Strength > 0)
            .OrderByDescending(p => p.Strength)
            .Take(ProbeScanRules.MaximumProbes)
            .ToArray();
        if (covering.Length == 0)
        {
            return null;
        }
        double geometry = 0;
        for (int a = 0; a < covering.Length; a++)
        {
            for (int b = a + 1; b < covering.Length; b++)
            {
                for (int c = b + 1; c < covering.Length; c++)
                {
                    var x = (covering[a].Center - position).Unit;
                    var y = (covering[b].Center - position).Unit;
                    var z = (covering[c].Center - position).Unit;
                    geometry = Math.Max(geometry, Math.Abs(x.Dot(y.Cross(z))));
                }
            }
        }
        double count = Math.Min(1, covering.Length / (double)MinimumResolvingProbes);
        double certainty = Math.Clamp(
            covering.Average(p => p.Strength) / required * count * (BaseGeometryContribution * (1 + geometry)),
            0,
            1
        );
        if (covering.Length < MinimumResolvingProbes || geometry < MinimumGeometry)
        {
            certainty = Math.Min(certainty, ProbeScanRules.NameThreshold - UnusableSignal);
        }
        double deviation = certainty >= 1 ? 0 : covering.Min(p => p.Deviation) * (1 - certainty);
        var direction = new SpacePosition((itemId % 7) - 3, (itemId % 11) - 5, (itemId % 13) - 6);
        return (certainty, position + (direction == SpacePosition.Zero ? new(1, 0, 0) : direction.Unit) * deviation, deviation);
    }
}
