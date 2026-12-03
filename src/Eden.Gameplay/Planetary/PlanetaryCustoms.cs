using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Planetary;

public enum PlanetaryOfficeStage
{
    Online,
    Gantry,
    Onlining,
    Destroyed,
    Unanchored,
}

public enum PlanetaryGantryAction
{
    Anchor,
    Unanchor,
    Online,
}

public sealed record PlanetaryOfficeRates(
    double Corporation,
    double Alliance,
    double StandingHorrible,
    double StandingBad,
    double StandingNeutral,
    double StandingGood,
    double StandingHigh
)
{
    public static PlanetaryOfficeRates Default { get; } = new(0, 0.05, 0.1, 0.1, 0.1, 0.05, 0.05);

    public double AtStanding(double standing) =>
        standing switch
        {
            <= -10 => StandingHorrible,
            < 0 => StandingBad,
            < 5 => StandingNeutral,
            < 10 => StandingGood,
            _ => StandingHigh,
        };

    public bool IsValid() =>
        Valid(Corporation)
        && Valid(Alliance)
        && Valid(StandingHorrible)
        && Valid(StandingBad)
        && Valid(StandingNeutral)
        && Valid(StandingGood)
        && Valid(StandingHigh);

    private static bool Valid(double rate) => double.IsFinite(rate) && rate is >= 0 and <= 1;
}

public sealed record PlanetaryOfficeSettings(
    int ReinforceHour,
    PlanetaryOfficeRates TaxRates,
    double MinimumStanding,
    bool AllowAlliance,
    bool AllowStandings
)
{
    public static PlanetaryOfficeSettings Default { get; } = new(0, PlanetaryOfficeRates.Default, -10, true, true);

    public void Validate()
    {
        if (ReinforceHour is < 0 or > 23 || !TaxRates.IsValid() || MinimumStanding is not (-10 or -5 or 0 or 5 or 10))
        {
            throw new InvalidDataException("Select valid standing, reinforcement and customs tax settings.");
        }
    }
}

public sealed record PlanetaryGantryDeployment(long OfficeId, InventoryChange Item);

public readonly record struct PlanetaryOrbitalLocation(int SystemId, long OfficeId);

public static class PlanetaryCustomsRules
{
    // Build 3662168 inventorycommon.const and typeMaterials[2233].
    public const int GantryType = 3962;
    public const int AnchoringSkill = 11584;
    public const int ConcordCorporation = 1000125;
    public const long AnchoringDelay = 30 * TimeSpan.TicksPerSecond;
    public const long OnliningDelay = 15 * TimeSpan.TicksPerMinute;
    public const double MaximumDeploymentAltitude = 10_000_000;
    public const int MaximumReversionSystems = 32;
    public const int MaximumReversionOffices = 128;
    public static IReadOnlyList<PlanetaryCommodity> UpgradeMaterials { get; } =
        Array.AsReadOnly<PlanetaryCommodity>([new(2867, 8), new(2871, 8), new(2872, 8), new(2876, 8)]);
}

public interface IPlanetaryCustomsOffices
{
    PlanetaryGantryDeployment? LaunchGantry(long pilotId, long shipId, long itemId, long corporationId);
    InventoryChange ScoopGantry(long pilotId, long officeId, InventoryFlag hold);
    IReadOnlyList<InventoryChange> ManageGantry(long pilotId, long officeId, PlanetaryGantryAction action);
    PlanetaryOfficeSettings ReadSettings(long pilotId, long officeId);
    void Configure(long pilotId, long officeId, PlanetaryOfficeSettings settings);
    void Transfer(long pilotId, long officeId, int oldOwner, int newOwner);
    void RevertClosedCorporationOffices(IReadOnlyList<PlanetaryOrbitalLocation> locations);
}
