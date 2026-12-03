using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;

namespace Eden.Gameplay.Trading;

public sealed record TradeAsset(InventoryItem Root, IReadOnlyList<InventoryItem> Contents, string? ShipName)
{
    public double? VolumeOverride { get; init; }
}

public sealed record TradeItemOffer(TradeAsset Asset, int Quantity)
{
    public IReadOnlyList<TradeItemOffer> Merged { get; init; } = [];
    public IEnumerable<TradeItemOffer> Sources => Merged.Prepend(this);
}

public sealed record TradeSide(long PilotId, long MoneyCents, IReadOnlyList<TradeItemOffer> Items, long VaultPlex = 0);

public sealed record TradeSettlement(IReadOnlyList<InventoryChange> InitiatorChanges, IReadOnlyList<InventoryChange> PartnerChanges);

public readonly record struct TradeStackKey(
    int TypeId,
    long OwnerId,
    double Volume,
    double? VolumeOverride,
    double CrystalDamage,
    int BlueprintRuns,
    int MaterialEfficiency,
    int TimeEfficiency
);

public interface IPlayerTradeStore
{
    long Balance(long pilotId);
    IReadOnlyList<TradeItemOffer> Quote(long pilotId, long stationId, InventoryMoveRequest request);
    InventoryItem QuoteVaultPlex(long pilotId, long partnerId, long stationId, int quantity, long alreadyOffered);
    TradeSettlement Settle(long stationId, TradeSide initiator, TradeSide partner);
}

public static class PlayerTradeRules
{
    public const int MaximumItemsPerPilot = 250;
    public const long MaximumVaultPlex = (long)MaximumItemsPerPilot * int.MaxValue;

    public static long MoneyCents(double isk)
    {
        if (!double.IsFinite(isk) || isk < 0 || isk > (double)MarketDefinitions.MaximumOrderPrice)
        {
            throw new InvalidDataException("Enter a valid trade amount in ISK.");
        }
        return decimal.ToInt64(decimal.Round((decimal)isk * MarketDefinitions.CentsPerIsk, 0, MidpointRounding.AwayFromZero));
    }

    public static int Quantity(TradeAsset asset, int? requested)
    {
        var root = asset.Root;
        int quantity = requested ?? root.Quantity;
        if (quantity <= 0 || quantity > root.Quantity || (root.Singleton || asset.Contents.Count > 0) && quantity != root.Quantity)
        {
            throw new InvalidDataException("Choose an available quantity or offer the whole assembled item.");
        }
        return quantity;
    }

    public static int MergeQuantity(TradeItemOffer target, TradeItemOffer source)
    {
        if (
            StackKey(target) is not { } targetKey
            || StackKey(source) != targetKey
            || source.Merged.Count != 0
            || (long)target.Quantity + source.Quantity > int.MaxValue
        )
        {
            throw new InvalidDataException("Choose compatible stacks that fit in one offer row.");
        }
        return InventoryStackRules.Merge(source.Asset.Root, target.Asset.Root with { Quantity = target.Quantity }, source.Quantity).Target;
    }

    public static TradeStackKey? StackKey(TradeItemOffer offer)
    {
        var item = offer.Asset.Root;
        if (offer.Asset.Contents.Count != 0 || item.HasDynamicAttributes || item.Singleton || item.Online)
        {
            return null;
        }
        return new(
            item.TypeId,
            item.OwnerId,
            item.Volume,
            offer.Asset.VolumeOverride,
            item.CrystalDamage,
            item.BlueprintRuns,
            item.MaterialEfficiency,
            item.TimeEfficiency
        );
    }

    public static int StackedQuantity(IEnumerable<int> quantities)
    {
        long total = quantities.Sum(quantity => (long)quantity);
        return total <= int.MaxValue
            ? (int)total
            : throw new InvalidDataException("The combined trade stack exceeds the item quantity limit.");
    }

    public static long BalanceAfterTrade(long balance, long offered, long received)
    {
        if (offered < 0 || received < 0 || balance < offered)
        {
            throw new InvalidDataException("A pilot no longer has enough ISK to complete the trade.");
        }
        if (received > long.MaxValue - (balance - offered))
        {
            throw new InvalidDataException("The trade would exceed a pilot's wallet limit.");
        }
        return balance - offered + received;
    }
}
