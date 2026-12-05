namespace Eden.Gameplay.Capsuleers;

public sealed record CapsuleerMiningPolicy
{
    public const int MaximumBeltCount = 100;
    public const int MaximumBeltMemorySeconds = 86_400;
    public const int MinimumDepletedCooldownSeconds = 30;
    public const int MaximumUnavailableRetrySeconds = 3_600;
    public const int MaximumMercoxitRouteJumps = 8;
    internal const int DefaultBeltMemorySeconds = 720;
    internal const int DefaultUnavailableRetrySeconds = 60;

    public static CapsuleerMiningPolicy Default { get; } = new();

    public int CrewSize { get; init; } = CapsuleerMiningRules.MaximumCrew;
    public int LargerCrewMinimumBelts { get; init; } = 3;
    public bool UseExhumers { get; init; } = true;
    public bool PreferCrewBelt { get; init; } = true;
    public int BeltDangerMemorySeconds { get; init; } = DefaultBeltMemorySeconds;
    public int DepletedBeltCooldownSeconds { get; init; } = DefaultBeltMemorySeconds;
    public int UnavailableRetrySeconds { get; init; } = DefaultUnavailableRetrySeconds;
    public bool MineOre { get; init; } = true;
    public bool VisitNeighboringBelts { get; init; } = true;
    public bool MineIce { get; init; } = true;
    public bool MineMoonOre { get; init; } = true;
    public bool MineMercoxit { get; init; } = true;
    public int MercoxitMaximumJumps { get; init; } = MaximumMercoxitRouteJumps;

    public void Validate()
    {
        if (CrewSize is < 1 or > CapsuleerMiningRules.MaximumCrew || LargerCrewMinimumBelts is < 1 or > MaximumBeltCount)
        {
            throw new InvalidDataException("Mining crew size must be 1 to 3 and the required belt count must be 1 to 100.");
        }
        if (
            BeltDangerMemorySeconds is < 0 or > MaximumBeltMemorySeconds
            || DepletedBeltCooldownSeconds is < MinimumDepletedCooldownSeconds or > MaximumBeltMemorySeconds
            || UnavailableRetrySeconds is < 1 or > MaximumUnavailableRetrySeconds
        )
        {
            throw new InvalidDataException(
                "Mining danger memory must be 0 to 86400 seconds, depleted belt cooldown 30 to 86400 seconds, and retry 1 to 3600 seconds."
            );
        }
        if (MercoxitMaximumJumps is < 1 or > MaximumMercoxitRouteJumps)
        {
            throw new InvalidDataException("Mercoxit expeditions must use a range of 1 to 8 jumps.");
        }
    }
}
