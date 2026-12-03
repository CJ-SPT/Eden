using System.Globalization;

namespace Eden.Gameplay.Redemption;

public sealed record DailyLoginCampaign(int RewardsClaimed, long NextRewardAt);

public interface IAccountDailyLoginCampaign
{
    DailyLoginCampaign? Active(long accountId);
    DailyLoginCampaign? Claim(long accountId);
}

public sealed record DailyLoginSchedule(DateOnly? StartsOn)
{
    // Local reference track in EVE.js 261130.2 loginCampaignCatalog.js and config/schema/gameplay.js.
    public const int CampaignId = 2187;
    public const int CampaignDays = 15;
    public const int RewardType = 49810;
    public const int RewardQuantity = 1;

    public static DailyLoginSchedule Read(string? start)
    {
        if (string.IsNullOrWhiteSpace(start))
        {
            return new((DateOnly?)null);
        }
        if (
            !DateOnly.TryParseExact(start, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            || date <= DateOnly.MinValue
            || date > DateOnly.MaxValue.AddDays(-CampaignDays)
        )
        {
            throw new InvalidDataException("Set EDEN_DAILY_LOGIN_CAMPAIGN_START to a valid YYYY-MM-DD date.");
        }
        return new(date);
    }

    public bool TryActivate(DateTimeOffset now, out int start, out int today)
    {
        today = SeasonalLoginSchedule.RewardDay(now);
        start = StartsOn is { } date ? date.DayNumber + 1 : 0;
        return start != 0 && today >= start && today < start + CampaignDays;
    }

    public static long TurnoverAt(int ordinal) =>
        DateOnly
            .FromDayNumber(ordinal - 1)
            .ToDateTime(new TimeOnly(SeasonalLoginSchedule.TurnoverHourUtc, 0), DateTimeKind.Utc)
            .ToFileTimeUtc();
}
