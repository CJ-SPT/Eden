using System.Globalization;
using Eden.Gameplay.Docking;

namespace Eden.Gameplay.Redemption;

public sealed record SeasonalLoginCampaign(int Id, int EndsOn, int RemainingRewards);

public sealed record SeasonalLoginClaim(int Day, AccountCloneGrade Grade);

public interface IAccountSeasonalLoginCampaign
{
    SeasonalLoginCampaign? Active(long accountId);
    IReadOnlyList<SeasonalLoginClaim> History(long accountId);
    bool Claim(long accountId);
}

public sealed record SeasonalLoginSchedule(DateOnly? StartsOn)
{
    // Build 3662168 seasonal campaign 2223. The historical replay runs for three downtime intervals.
    public const int CampaignId = 2223;
    public const int CampaignDays = 3;
    public const int TurnoverHourUtc = 11;
    public const string TurnoverText = "11:00:00";

    public static SeasonalLoginSchedule Read(string? start)
    {
        if (string.IsNullOrWhiteSpace(start))
        {
            return new((DateOnly?)null);
        }
        if (
            !DateOnly.TryParseExact(start, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            || date <= DateOnly.MinValue
            || date > DateOnly.MaxValue.AddDays(-35)
        )
        {
            throw new InvalidDataException("Set EDEN_BONUS_SKILL_POINT_WEEKEND_START to a valid YYYY-MM-DD date.");
        }
        return new(date);
    }

    public static int RewardDay(DateTimeOffset now) => DateOnly.FromDateTime(now.UtcDateTime.AddHours(-TurnoverHourUtc)).DayNumber + 1;
}
