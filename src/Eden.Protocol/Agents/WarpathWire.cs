using Eden.Gameplay.Agents;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Agents;

internal sealed record WarpathCameraReport(long TypeId)
{
    internal static WarpathCameraReport Read(object? eventType, Dictionary<string, object?>? keywords)
    {
        if (
            BlueRead.Text(eventType) != WarpathLandmark.EventType
            || keywords is not { Count: 2 }
            || !keywords.TryGetValue("amount", out var amount)
            || BlueRead.PositiveInteger(amount) != 1
            || !keywords.TryGetValue("extra_data", out var rawDetails)
            || BlueRead.Fields(rawDetails) is not { Count: 1 } details
            || !details.TryGetValue("typeID", out var reportedType)
        )
        {
            throw new InvalidDataException("Invalid seasonal camera report.");
        }
        return new(BlueRead.PositiveInteger(reportedType));
    }
}

internal sealed record WarpathSeasonReply(long Start, long End, bool ObservationAvailable = false) : BlueModel
{
    private const int TitleId = 1042469;
    private const string Banner = "res:/UI/Texture/classes/Opportunities/CapDay2026_2_Air_Window_700x242.png";

    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["season_id"] = WarpathSchedule.SeasonId,
                ["template_id"] = WarpathSchedule.SeasonId,
                ["feature_tag_id"] = null,
                ["title"] = TitleId,
                ["news"] = TitleId,
                ["agency_card_title"] = TitleId,
                ["agency_card_description"] = null,
                ["agency_card_hint"] = TitleId,
                ["background_no_logo"] = Banner,
                ["navigation_card_picture_path"] = Banner,
                ["content_card_picture_path"] = Banner,
                ["start_time"] = Start,
                ["end_time"] = End,
                ["tracked_event_types"] = ObservationAvailable ? new List<object?> { WarpathLandmark.EventType } : new List<object?>(),
                ["multiple_season_running"] = false,
                ["is_auto_claim_enabled"] = false,
            }
        );
}

internal sealed record WarpathProgressReply(WarpathProgress Progress) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["character_id"] = Progress.PilotId,
                ["season_id"] = WarpathSchedule.SeasonId,
                ["seasonal_points"] = Progress.Points,
                ["max_seasonal_points"] = Progress.Goals[^1].Points,
                ["seasonal_goals"] = new BlueMap<int, WarpathGoalReply>(
                    Progress.Goals.ToDictionary(r => r.Index, r => new WarpathGoalReply(r))
                ),
                ["next_seasonal_goal"] = Progress.Goals.FirstOrDefault(goal => !goal.Completed) is { } next
                    ? new WarpathGoalReply(next)
                    : null,
                ["last_seasonal_goal"] = new WarpathGoalReply(Progress.Goals[^1]),
                ["challenges"] = new WarpathChallengesReply(Progress.PilotId, Progress.Challenge, Progress.Observation),
            }
        );
}

internal sealed record WarpathGoalReply(WarpathGoal Goal) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["points_required"] = Goal.Points,
            ["reward_type_id"] = Goal.TypeId,
            ["reward_amount"] = Goal.Quantity,
            ["completed"] = Goal.Completed,
            ["claimed"] = Goal.Claimed,
            ["omega_only"] = false,
        };
}

internal sealed record WarpathChallengesReply(long PilotId, WarpathChallenge? Challenge, WarpathChallenge? Observation = null) : BlueModel
{
    public override object ToBlue()
    {
        Dictionary<long, WarpathChallengeReply> challenges = [];
        if (Challenge is { } mission)
        {
            challenges.Add(mission.Id, new(PilotId, mission));
        }
        if (Observation is { } observation)
        {
            challenges.Add(observation.Id, new(PilotId, observation));
        }
        return challenges.Count == 0 ? BlueEmpty.Dictionary : new BlueMap<long, WarpathChallengeReply>(challenges);
    }
}

internal sealed record WarpathChallengeReply(long PilotId, WarpathChallenge Challenge) : BlueModel
{
    public override object ToBlue() =>
        new BlueNewObject(
            BlueNewObject.SeasonChallengeClass,
            new Dictionary<string, object?>
            {
                ["challenge_id"] = Challenge.Id,
                ["challenge_type_id"] = Challenge.Task.TypeId,
                ["character_id"] = PilotId,
                ["event_type"] = Challenge.Task.EventType,
                ["season_id"] = WarpathSchedule.SeasonId,
                ["name"] = Challenge.Task.NameId,
                ["message_text"] = Challenge.Task.DescriptionId,
                ["progress_text"] = Challenge.Task.ProgressId,
                ["challenge_category"] = Challenge.Task.Category,
                ["challenge_security"] = "Any",
                ["progress"] = Challenge.Progress,
                ["max_progress"] = Challenge.Task.Target,
                ["points_awarded"] = Challenge.Task.Points,
                ["isk_awarded"] = 0,
                ["reward_type"] = Challenge.Task.RewardType,
                ["reward_amount"] = Challenge.Task.RewardQuantity,
                ["reward_type_soul_bound"] = false,
                ["received_date"] = Challenge.StartedAt,
                ["start_date"] = Challenge.StartedAt,
                ["expiration_date"] = null,
                ["finish_date"] = Challenge.CompletedAt,
                ["expiration_minutes"] = 0,
                ["reward_date"] = Challenge.ReadyAt,
                ["is_expired"] = false,
                ["is_dormant"] = Challenge.CompletedAt is not null,
                ["is_coop"] = false,
                ["should_be_active_on_season_start"] = Challenge.Task.StartsActive,
                ["should_only_appear_once_per_season"] = Challenge.Task.Once,
                ["should_not_expire_at_downtime"] = true,
                ["is_chained"] = !Challenge.Task.StartsActive,
                ["next_challenge"] = Challenge.Task.NextTypeId,
            }
        );
}

internal sealed record WarpathStarted(long PilotId) : PilotNotification("OnSeasonStarted", PilotId)
{
    public override object?[] Arguments => [];
}

internal sealed record WarpathSelected(WarpathProgress Progress) : PilotNotification("OnSeasonSelected", Progress.PilotId)
{
    public override object?[] Arguments =>
        [
            Progress.PilotId,
            new WarpathSeasonReply(Progress.Start, Progress.End, Progress.Observation is not null),
            new WarpathProgressReply(Progress),
        ];
}

internal sealed record WarpathEnded(long PilotId) : PilotNotification("OnSeasonEnded", PilotId)
{
    public override object?[] Arguments => [];
}

internal sealed record WarpathTrackChanged(long PilotId) : PilotNotification("OnSeasonsFsdDataChanged", PilotId)
{
    public override object?[] Arguments => [];
}

internal sealed record WarpathTaskAdvanced(long PilotId, long ChallengeId, int Progress)
    : PilotNotification("OnChallengeProgressUpdate", PilotId)
{
    public override object?[] Arguments => [ChallengeId, Progress];
}

internal sealed record WarpathTaskReady(long PilotId, long ChallengeId) : PilotNotification("OnChallengeRewardsGranted", PilotId)
{
    public override object?[] Arguments => [ChallengeId];
}

internal sealed record WarpathPointsUpdated(long PilotId, int Points) : PilotNotification("OnSeasonalPointsUpdated", PilotId)
{
    public override object?[] Arguments => [WarpathSchedule.SeasonId, Points];
}

internal sealed record WarpathGoalCompleted(long PilotId, WarpathGoal Goal) : PilotNotification("OnSeasonalGoalCompleted", PilotId)
{
    public override object?[] Arguments => [Goal.Index, new WarpathGoalReply(Goal)];
}

internal sealed record WarpathTaskCompleted(long PilotId, long ChallengeId) : PilotNotification("OnChallengeCompleted", PilotId)
{
    public override object?[] Arguments => [ChallengeId];
}

internal sealed record WarpathTaskReplaced(long PilotId, long ChallengeId, WarpathChallenge? Next)
    : PilotNotification("OnChallengeExpired", PilotId)
{
    public override object?[] Arguments => [ChallengeId, Next is null ? null : new WarpathChallengeReply(PilotId, Next)];
}
