using System.Globalization;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class StoreHandler(IPlexVault vault, IAccountEntitlements entitlements) : IPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        if (service == "vaultManager" && method == "get_account_balance")
        {
            return
                arguments is object?[] currency
                && currency is [string or byte[]]
                && BlueRead.Text(currency[0]) == NativeStore.PlexCurrency
                && keywords is null or { Count: 0 }
                ? vault.Balance(context.AccountId)
                : new PilotCallResult.Failure("Choose PLEX for the vault balance.");
        }
        if (service != "storeManager" || method is not ("get_offers" or "get_products" or "get_categories" or "can_purchase_offer"))
        {
            return PilotCallResult.Unsupported;
        }
        if (method == "can_purchase_offer")
        {
            return CheckOffer(context.AccountId, arguments, keywords);
        }
        if (
            arguments is not object?[] { Length: 1 } args
            || args[0] is not long storeId
            || !Enum.IsDefined((NativeStore.Id)storeId)
            || keywords is { Count: > 0 }
        )
        {
            return new PilotCallResult.Failure("Choose a supported store for catalog information.");
        }

        if (storeId != (long)NativeStore.Id.InGame)
        {
            return BlueEmpty.List;
        }
        if (method == "get_categories")
        {
            return new BlueList<StoreCategoryReply>(NativeStore.Categories);
        }
        var offers = entitlements.Offers();
        if (method == "get_products")
        {
            return new BlueList<StoreProductReply>(
                offers.Select(offer => new StoreProductReply(StoreOfferDisplay.For(offer.Product))).ToArray()
            );
        }
        bool permanentOmega = entitlements.Read(context.AccountId).PermanentOmega;
        return new BlueList<StoreOfferReply>(
            offers
                .Select(offer => new StoreOfferReply(offer, StoreOfferDisplay.For(offer.Product), Available(offer, permanentOmega)))
                .ToArray()
        );
    }

    private PilotCallResult CheckOffer(long accountId, object? arguments, Dictionary<string, object?>? keywords)
    {
        if (arguments is not object?[] { Length: 1 } args || args[0] is not (string or byte[]) || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Choose a store offer to check.");
        }
        // Build 3662168 CanPurchaseAnyOffers uses the VEVC-prefixed store identifier.
        const string prefix = "VEVC-";
        string identifier = BlueRead.Text(args[0]);
        if (!identifier.StartsWith(prefix, StringComparison.Ordinal))
        {
            return new StoreOfferAvailability(null, false);
        }
        ReadOnlySpan<char> key = identifier.AsSpan(prefix.Length);
        int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out int id);
        foreach (var offer in entitlements.Offers())
        {
            if (offer.Id == id || key.Equals(StoreOfferDisplay.For(offer.Product).StoreKey, StringComparison.Ordinal))
            {
                return new StoreOfferAvailability(offer, Available(offer, entitlements.Read(accountId).PermanentOmega));
            }
        }
        return new StoreOfferAvailability(null, false);
    }

    private static bool Available(EntitlementOffer offer, bool permanentOmega) =>
        offer.Product != EntitlementProduct.Omega30Days || !permanentOmega;
}
