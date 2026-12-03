using Eden.Gameplay.Redemption;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Redemption;

[Injectable]
internal sealed class DailyLoginCampaignHandler(IAccountDailyLoginCampaign campaign) : IPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        if ((service, method) is not ("loginCampaignManager", "get_client_campaign_state" or "claim_reward"))
        {
            return PilotCallResult.Unsupported;
        }
        if (arguments is not object?[] { Length: 0 } || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Daily login campaign calls take no arguments.");
        }
        try
        {
            if (method == "get_client_campaign_state")
            {
                return campaign.Active(context.AccountId) is { } active ? new DailyLoginCampaignReply(active) : PilotCallResult.None;
            }
            if (campaign.Claim(context.AccountId) is { } claimed)
            {
                context.Notifications.Add(new RedeemingQueueUpdated());
                return new DailyLoginClaimReply(claimed);
            }
            if (campaign.Active(context.AccountId) is null)
            {
                context.Notifications.Add(new DailyLoginEnrollmentChanged());
            }
            return PilotCallResult.None;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}

internal sealed record DailyLoginCampaignReply(DailyLoginCampaign Campaign) : BlueModel
{
    private const string Banner = "res:/UI/Texture/classes/LoginCampaign/backgrounds/dliBackground.png";
    private static readonly BlueInstance s_static = new(
        "util.KeyVal",
        new Dictionary<string, object?>
        {
            ["campaign_duration"] = DailyLoginSchedule.CampaignDays,
            ["campaign_id"] = DailyLoginSchedule.CampaignId,
            ["titleMessageID"] = DailyLoginRewardReply.CampaignTitle,
            ["subtitleMessageID"] = 598039,
            ["is_rookie_campaign"] = true,
            ["windowHeaderBackgroundNarrow"] = Banner,
            ["windowHeaderBackgroundWide"] = Banner,
            ["item_rewards_by_day"] = new BlueDictionary(
                Enumerable
                    .Range(1, DailyLoginSchedule.CampaignDays)
                    .Select(slot => ((object?)slot, (object?)new DailyLoginRewardReply(slot)))
                    .ToArray()
            ),
        }
    );

    public override object ToBlue() =>
        new BlueInstance(
            "util.KeyVal",
            new Dictionary<string, object?>
            {
                ["static_data"] = s_static,
                ["item_progress"] = new DailyLoginItemProgress(Campaign),
                ["bucket_progress"] = new DailyLoginBucketProgress(Campaign.RewardsClaimed),
            }
        );
}

internal sealed record DailyLoginClaimReply(DailyLoginCampaign Campaign) : BlueModel
{
    public override object ToBlue() =>
        new object?[]
        {
            new DailyLoginRewardReply(Campaign.RewardsClaimed),
            new DailyLoginItemProgress(Campaign),
            null,
            new DailyLoginBucketProgress(Campaign.RewardsClaimed),
        };
}

internal sealed record DailyLoginRewardReply(int Slot) : BlueModel
{
    // Native campaign 2187 presentation from EVE.js 261130.2 loginCampaignPayloads.js.
    internal const int CampaignTitle = 598040;

    public override object ToBlue() =>
        new BlueInstance(
            "util.KeyVal",
            new Dictionary<string, object?>
            {
                ["typeID"] = DailyLoginSchedule.RewardType,
                ["quantity"] = DailyLoginSchedule.RewardQuantity,
                ["tier"] = Slot == DailyLoginSchedule.CampaignDays ? 4 : 1,
                ["labelMessageID"] = CampaignTitle + Slot,
                ["blueprintProductivityLevel"] = null,
                ["blueprintMaterialLevel"] = null,
                ["icon"] = null,
            }
        );
}

internal sealed record DailyLoginItemProgress(DailyLoginCampaign Campaign) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "util.KeyVal",
            new Dictionary<string, object?>
            {
                ["next_reward_index"] = Campaign.RewardsClaimed + 1,
                ["num_claimed_rewards"] = Campaign.RewardsClaimed,
                ["next_reward_timestamp"] = Campaign.NextRewardAt,
            }
        );
}

internal sealed record DailyLoginBucketProgress(int Claims) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "util.KeyVal",
            new Dictionary<string, object?>
            {
                ["bucketID"] = 4,
                ["fill_level"] = Claims / (double)DailyLoginSchedule.CampaignDays,
                ["next_fill_level"] = Math.Min(Claims + 1, DailyLoginSchedule.CampaignDays) / (double)DailyLoginSchedule.CampaignDays,
            }
        );
}

internal sealed record DailyLoginEnrollmentChanged() : PilotNotification("OnCampaignEnrollmentChanged")
{
    public override object?[] Arguments => [];
}
