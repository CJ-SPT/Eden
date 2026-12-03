using Eden.Gameplay.Redemption;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Redemption;

[Injectable]
internal sealed class SeasonalLoginCampaignHandler(IAccountSeasonalLoginCampaign campaign) : IPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        if (arguments is not object?[] { Length: 0 } || keywords is { Count: > 0 })
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            return (service, method) switch
            {
                ("seasonalLoginCampaignManager", "get_active_campaign") => new SeasonalCampaignState(campaign.Active(context.AccountId)),
                ("seasonalLoginCampaignManager", "get_claim_history") => new SeasonalCampaignHistory(campaign.History(context.AccountId)),
                ("seasonalLoginCampaignManager", "claim_reward") => Claim(context),
                _ => PilotCallResult.Unsupported,
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private bool Claim(PilotCallContext context)
    {
        if (!campaign.Claim(context.AccountId))
        {
            return false;
        }
        context.Notifications.Add(new RedeemingQueueUpdated());
        return true;
    }
}

internal sealed record SeasonalCampaignState(SeasonalLoginCampaign? Campaign = null) : BlueModel
{
    // Build 3662168 SeasonalLoginCampaignService.prime_campaign_data expects Python date ordinals and a UTC time string.
    public override object ToBlue() =>
        Campaign is { } active
            ? new object?[] { active.Id, active.EndsOn, SeasonalLoginSchedule.TurnoverText, active.RemainingRewards }
            : new object?[] { null, null, null, 0 };
}

internal sealed record SeasonalCampaignHistory(IReadOnlyList<SeasonalLoginClaim> Claims) : BlueModel
{
    public override object ToBlue() =>
        new BlueDictionary(Claims.Select(claim => ((object?)claim.Day, (object?)(int)claim.Grade)).ToArray());
}
