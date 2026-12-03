using System.Globalization;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;

namespace Eden.Gameplay.Agents;

public sealed record WarpathSchedule(
    DateOnly? StartsOn,
    string? PresentationPath = null,
    bool RequireEnrollment = false,
    bool ObserveLandmark = false
)
{
    // Hosted identity from EVE.js 261130.2 warpathMissionRuntime.js, preserved for existing Eden progress.
    public const int SeasonId = 9012360;

    public long? Start => StartsOn?.ToDateTime(new TimeOnly(11, 0), DateTimeKind.Utc).ToFileTimeUtc();
    public long? End => Start + TimeSpan.FromDays(33).Ticks;

    public static WarpathSchedule Read(
        string? value,
        string? presentationPath = null,
        bool requireEnrollment = false,
        bool observeLandmark = false
    ) =>
        string.IsNullOrWhiteSpace(value) ? new((DateOnly?)null)
        : DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? new(
                date,
                string.IsNullOrWhiteSpace(presentationPath) ? null : Path.GetFullPath(presentationPath),
                requireEnrollment,
                observeLandmark
            )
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
    bool Once,
    string EventType = "agentDungeonMissionCompleted",
    string Category = "PvE"
);

public sealed record WarpathChallenge(long Id, WarpathTask Task, int Progress, long StartedAt, long? ReadyAt, long? CompletedAt = null);

public sealed record WarpathGoal(int Index, int Points, int TypeId, int Quantity, bool Completed, bool Claimed);

public sealed record WarpathProgress(
    long PilotId,
    long Start,
    long End,
    long PresentationRevision,
    int Points,
    IReadOnlyList<WarpathGoal> Goals,
    WarpathChallenge? Challenge,
    WarpathChallenge? Observation = null
);

public sealed record WarpathSeasonView(long Start, long End, WarpathProgress? Progress, bool ObservationAvailable = false);

public sealed record WarpathEnrollment(WarpathProgress Progress, bool Joined);

public interface IWarpathChallenges
{
    WarpathProgress? Read(long pilotId);
    WarpathSeasonView? ReadSeason(long pilotId);
    WarpathEnrollment? SelectSeason(long pilotId, long seasonId);
    bool ReloadPresentation();
    WarpathProgress? ClaimChallenge(long pilotId, long challengeId);
    bool ClaimGoal(long pilotId, int index);
    WarpathProgress? RecordObservation(WarpathLandmarkVisit visit);
}

public static class WarpathLandmark
{
    public const int SystemId = 30_000_146;
    public const int TypeId = 52_203;
    public const long ObjectId = 6_204_000_000_001L;
    public const string EventType = "client_lookAtObject";
    public const double ObservationDistance = 150_000;
}

public sealed record WarpathLandmarkVisit(long PilotId, long ShipId);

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
