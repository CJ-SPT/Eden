using System.Globalization;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;

namespace Eden.Gameplay.Agents;

public sealed record WarpathSchedule(DateOnly? StartsOn)
{
    public long? Start => StartsOn?.ToDateTime(new TimeOnly(11, 0), DateTimeKind.Utc).ToFileTimeUtc();
    public long? End => Start + TimeSpan.FromDays(33).Ticks;

    public static WarpathSchedule Read(string? value) =>
        string.IsNullOrWhiteSpace(value) ? new((DateOnly?)null)
        : DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? new(date)
        : throw new InvalidDataException("EDEN_WARPATH_START must be a date in yyyy-MM-dd format.");
}

public sealed record WarpathTask(
    int TypeId,
    int NameId,
    int DescriptionId,
    int ProgressId,
    int Target,
    int Points,
    int? RewardType,
    int RewardQuantity,
    IReadOnlyList<int> FactionIds,
    int NextTypeId,
    bool StartsActive,
    bool Once
);

public sealed record WarpathChallenge(long Id, WarpathTask Task, int Progress, long StartedAt, long? ReadyAt);

public sealed record WarpathGoal(int Index, int Points, int TypeId, int Quantity, bool Completed, bool Claimed);

public sealed record WarpathProgress(
    long PilotId,
    long Start,
    long End,
    int Points,
    IReadOnlyList<WarpathGoal> Goals,
    WarpathChallenge? Challenge
);

public interface IWarpathChallenges
{
    WarpathProgress? Read(long pilotId);
    WarpathProgress? ClaimChallenge(long pilotId, long challengeId);
    bool ClaimGoal(long pilotId, int index);
}

public static class WarpathRewardTypes
{
    public const int OperationalIntel = 93592;
    public const int CommandIntel = 93593;
    public const int AdvancingLines = 93359;
    public const int ChaoticSkies = 93355;
    public const int JitaAscendent = 93351;
    public const int GlamourexCrate = 93781;

    public static bool Physical(int type, InventoryCategory category) =>
        category switch
        {
            InventoryCategory.Accessories => type == MarketDefinitions.PlexTypeId,
            InventoryCategory.Personalization => type is AdvancingLines or ChaoticSkies or JitaAscendent,
            InventoryCategory.SpecialEditionAssets => type is OperationalIntel or CommandIntel or GlamourexCrate,
            _ => false,
        };
}
