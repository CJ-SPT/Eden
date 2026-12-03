namespace Eden.Gameplay.Fleets;

public sealed record FleetSetup(
    string Name,
    IReadOnlyList<FleetSetupWing> Wings,
    string? Motd,
    bool? FreeMove,
    int? MaximumSize,
    FleetSetupSquad? DefaultSquad
)
{
    // Build 3662168 StoreFleetSetupWnd.ConstructLayout.
    public const int MaximumSetupNameLength = 15;

    public static bool IsValidName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= MaximumSetupNameLength && !name.Any(char.IsControl);
}

public sealed record FleetSetupWing(string Name, IReadOnlyList<string> SquadNames);

public sealed record FleetSetupSquad(string WingName, int Index, string Name);

public sealed record FleetSetupOmission(string WingName, string? SquadName = null);
