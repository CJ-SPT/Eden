using Eden.Gameplay.Characters;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class StorePurchaseHandler(IAccountEntitlements entitlements) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) != ("storeManager", "buy_offer"))
        {
            return PilotCallResult.Unsupported;
        }
        long pilotId = context.Pilot.PilotId;
        var request = StorePurchaseRequest.Read(args, keywords, pilotId);
        if (request is null)
        {
            return new PilotCallResult.Failure("Choose an in-game PLEX offer for your current character.");
        }
        try
        {
            var receipt = entitlements.Purchase(context.AccountId, pilotId, request.OfferId, request.Quantity);
            return new StorePurchaseReply(request, pilotId, receipt);
        }
        catch (AccountEntitlementRejected)
        {
            // The pinned VgsClient turns a falsy acknowledgement into PurchaseFailedError.
            return PilotCallResult.None;
        }
    }
}

internal sealed record StorePurchaseRequest(int OfferId, int Quantity)
{
    internal static StorePurchaseRequest? Read(object?[] args, Dictionary<string, object?>? keywords, long pilotId)
    {
        // VgsClient.buy_offer sends three positional values and five named fields. Payer and recipient must be the selected owner.
        if (
            args is not [long offerId, string or byte[], long quantity]
            || offerId is <= 0 or > int.MaxValue
            || quantity is <= 0 or > int.MaxValue
            || BlueRead.Text(args[1]) != NativeStore.PlexCurrency
            || keywords is not { Count: 5 }
            || !Equals(keywords.GetValueOrDefault("store_id"), (long)NativeStore.Id.InGame)
            || !Equals(keywords.GetValueOrDefault("from_character_id"), pilotId)
            || !keywords.TryGetValue("to_character_id", out var recipient)
            || (recipient is not null && !Equals(recipient, pilotId))
            || !keywords.TryGetValue("message", out var message)
            || message is not (null or string or byte[])
            || keywords.GetValueOrDefault("is_game_time") is not bool
        )
        {
            return null;
        }
        return new((int)offerId, (int)quantity);
    }
}
