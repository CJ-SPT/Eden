using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class StoreHandler(IPlexVault vault) : IPilotCallHandler
{
    // Build 3662168 vgs.common.const.PLX_CURRENCY.
    private const string PlexCurrency = "PLX";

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
                && BlueRead.Text(currency[0]) == PlexCurrency
                && keywords is null or { Count: 0 }
                ? vault.Balance(context.AccountId)
                : new PilotCallResult.Failure("Choose PLEX for the vault balance.");
        }
        if (service != "storeManager" || method is not ("get_offers" or "get_products" or "get_categories"))
        {
            return PilotCallResult.Unsupported;
        }
        if (
            arguments is not object?[] { Length: 1 } args
            || args[0] is not long storeId
            || !Enum.IsDefined((NativeStoreId)storeId)
            || keywords is { Count: > 0 }
        )
        {
            return new PilotCallResult.Failure("Choose a supported store for catalog information.");
        }

        // VgsClient expects a Python list. Empty catalogs select its existing
        // StoreUnavailableError path; Eden has no commercial offers or products.
        return BlueEmpty.List;
    }

    // Build 3662168 vgs/common/const.pyj store identifiers.
    private enum NativeStoreId : long
    {
        InGame = 4,
        Code = 5,
        RealMoney = 9,
    }
}
