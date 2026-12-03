using System.Globalization;
using Eden.Gameplay.Exploration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

internal sealed record ProvingEventsReply(IReadOnlyList<ProvingEvent> Events) : BlueModel
{
    public override object ToBlue() =>
        Events.ToDictionary(
            e => string.Create(CultureInfo.InvariantCulture, $"{e.Format.Id}_{e.ScheduleId}"),
            e => (object?)new ProvingEventReply(e)
        );
}

internal sealed record ProvingEventReply(ProvingEvent Event) : BlueModel
{
    public override object ToBlue()
    {
        var format = Event.Format;
        return new BlueInstance(
            "util.KeyVal",
            new Dictionary<string, object?>
            {
                ["matchTypeID"] = format.Id,
                ["scheduleID"] = Event.ScheduleId,
                ["filamentTypeID"] = format.FilamentType,
                ["fleetSize"] = format.TeamSize,
                ["numberOfFleets"] = format.TeamCount,
                ["shipRestrictions"] = format.HullList,
                ["moduleAndImplantMetaLevelRestrictions"] = format.MetaLimit,
                ["maxOfShipTypeRestriction"] = format.IdenticalHullLimit,
                ["maxOfShipGroupRestriction"] = format.HullGroupLimit,
                ["bannedModulesTypeListID"] = format.BannedList,
                ["limitedAmountOfModulesTypeListID"] = format.LimitedList,
                ["numberOfLimitedModules"] = format.LimitedCount,
                ["minimumQueueSizeMultiplier"] = format.QueueMultiplier,
                ["provingGroundLootTableID"] = format.LootTable,
                ["eventNameID"] = format.Labels.Name,
                ["eventDescriptionID"] = format.Labels.Description,
                ["filamentDescriptionID"] = format.Labels.Filament,
                ["restrictionsDescriptionID"] = format.Labels.Restrictions,
                ["rewardsHintID"] = format.Labels.PrizeHint,
                ["shipRestrictionsHintID"] = format.Labels.HullHint,
                ["rulesHintID"] = format.Labels.Rules,
                ["QA"] = Event.Qa ? 1 : 0,
                ["rewards"] = format
                    .Prizes.Select(reward =>
                        (object?)
                            new BlueInstance(
                                "util.KeyVal",
                                new Dictionary<string, object?> { ["typeID"] = reward.TypeId, ["amount"] = reward.Quantity }
                            )
                    )
                    .ToList(),
                ["startDate"] = Date(Event.Starts),
                ["endDate"] = Date(Event.Ends),
            }
        );
    }

    internal static BlueConstructor Date(DateOnly date) =>
        new("datetime.date", [new byte[] { (byte)(date.Year >> 8), (byte)date.Year, (byte)date.Month, (byte)date.Day }]);
}

internal sealed record ProvingLocationEntered(long Match) : PilotNotification("OnAbyssalLocationEntered")
{
    public override object?[] Arguments =>
        [
            new Dictionary<string, object?>
            {
                ["content_id"] = Match,
                ["location_id"] = 1,
                ["difficulty_tier"] = 0,
                ["nebula_graphic_id"] = AbyssalContent.Nebula(AbyssalWeather.Dark, 0),
                ["num_rooms"] = 1,
            },
        ];
}

internal sealed record ProvingDeadline(long Deadline) : PilotNotification("OnAddExpiryDurationForAbyssalPvpContent")
{
    public override object?[] Arguments => [Deadline];
}

internal sealed record ProvingFinished(long Match) : PilotNotification("OnAbyssalContentFinished")
{
    private const int ProvingTimer = 14;
    public override object?[] Arguments => [Match, ProvingTimer];
}

internal sealed record ProvingMatchFound() : PilotNotification("OnMatchFound")
{
    public override object?[] Arguments => [];
}

internal sealed record ProvingQueueFailed(ProvingRejection Error) : PilotNotification("OnMatchMakingFailure")
{
    public override object?[] Arguments => [ProvingErrors.List(Error)];
}

internal sealed record ProvingErrors(ProvingRejection Error) : BlueModel
{
    public override object ToBlue() => new Dictionary<string, object?> { ["errors"] = List(Error) };

    internal static List<object?> List(ProvingRejection error) =>
        [new object?[] { (int)error.Error, error.Arguments.Cast<object>().ToArray() }];
}

internal sealed record ProvingEmptyFields : BlueModel
{
    public override object ToBlue() => BlueEmpty.Dictionary;
}

internal sealed record ProvingStatistics(int MatchType, int Schedule, ProvingStanding Standing)
    : PilotNotification("OnPVPFilamentsCharacterStatistics")
{
    public override object?[] Arguments =>
        [
            new Dictionary<string, object?>
            {
                ["matchTypeID"] = MatchType,
                ["scheduleID"] = Schedule,
                ["statistics"] = new Dictionary<string, object?>
                {
                    ["rank"] = Standing.Rank,
                    ["wins"] = Standing.Wins,
                    ["losses"] = Standing.Losses,
                    ["draws"] = Standing.Draws,
                },
            },
        ];
}

internal sealed record ProvingLeaderboard(int MatchType, int Schedule, IReadOnlyList<ProvingStanding> Entries)
    : PilotNotification("OnPVPFilamentsLeaderboard")
{
    public override object?[] Arguments =>
        [
            new Dictionary<string, object?>
            {
                ["matchTypeID"] = MatchType,
                ["scheduleID"] = Schedule,
                ["entries"] = Entries
                    .Select(entry =>
                        (object?)
                            new Dictionary<string, object?>
                            {
                                ["character_id"] = entry.PilotId,
                                ["rank"] = entry.Rank,
                                ["wins"] = entry.Wins,
                            }
                    )
                    .ToList(),
            },
        ];
}
