using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Market;

public enum PersonalOrderStatus
{
    Open,
    Filled,
    Cancelled,
    Expired,
}

public sealed record PersonalMarketHistoryEntry(MarketOrder Order, PersonalOrderStatus Status, long? ClosedAt);

public sealed record PersonalMarketBuy(
    long StationId,
    int TypeId,
    long PriceCents,
    int Quantity,
    int DurationDays,
    int MinimumVolume = 1,
    int Range = MarketDefinitions.StationRange,
    decimal? ExpectedBrokerRate = null
);

public sealed class MarketBrokerQuoteChanged(decimal expectedRate, decimal actualRate) : Exception("The Upwell market broker rate changed.")
{
    public decimal ExpectedRate { get; } = expectedRate;
    public decimal ActualRate { get; } = actualRate;
}

public sealed record PersonalMarketModification(
    long OrderId,
    long PriceCents,
    bool Bid,
    long StationId,
    int SystemId,
    long PreviousPriceCents,
    int Remaining,
    long Issued,
    int Range = MarketDefinitions.StationRange,
    int? ExpectedTypeId = null
);

public sealed record MarketEscrow(long IskCents, long ItemsValueCents);

public sealed record MarketMatch(int Quantity, long PriceCents, long GrossCents, long ReservedCents, long RefundCents);

public sealed record MarketPayment(
    long Id,
    long PilotId,
    long CounterpartyId,
    long OrderId,
    WalletEntryType Kind,
    long AmountCents,
    long BalanceCents,
    long Time
);

public enum MarketOrderChangeKind
{
    Placed,
    Modified,
    Settled,
}

public sealed record PersonalMarketChange(long Id, MarketOrder Order, MarketOrderChangeKind Kind, IReadOnlyList<InventoryChange> Inventory);

public sealed record WorldEconomySettings(
    bool TestingMarket = true,
    bool TestingGrants = true,
    int InstitutionalStock = NpcSupplyRules.Stock
)
{
    public const int SingletonId = 1;
}

public interface IPersonalMarket
{
    long Revision { get; }
    long NextExpiry { get; }
    long Observe(long pilotId);
    IReadOnlyList<PersonalMarketChange> Changes(long pilotId, long after);
    IReadOnlyList<MarketOrder> PersonalOrders(long pilotId, bool history = false);
    IReadOnlyList<PersonalMarketHistoryEntry> PersonalOrderHistory(long pilotId);
    IReadOnlyList<MarketOrder> CorporationOrders(long pilotId);
    MarketEscrow Escrow(long pilotId);
    void PlaceBuy(long pilotId, PersonalMarketBuy request);
    void PlaceSell(long pilotId, IReadOnlyList<MarketSale> items, int durationDays, decimal? expectedBrokerRate = null);
    void Modify(long pilotId, PersonalMarketModification request);
    void Cancel(long pilotId, long orderId, int regionId);
    int Expire(int limit = PersonalMarketRules.MaintenanceBatch);
    WorldEconomySettings Economy();
}

public static class PersonalMarketRules
{
    // Disjoint from NPC orders and the protocol's synthetic immediate-order IDs.
    public const long FirstOrderId = 6_000_000_000_000;
    public const long FirstPaymentJournalId = 18_000_000_000_000;
    public const int MaintenanceBatch = 100;
    public const int ChangeBatch = 100;
    public const int ModificationSeconds = 300;
    public const long MinimumBrokerFeeCents = 100 * MarketDefinitions.CentsPerIsk;

    // Build 3662168 carbon.common.lib.const.FLOAT_TOLERANCE, applied to fractional rates.
    private const decimal BrokerQuoteTolerance = 0.001m;

    public static void ValidateBrokerQuote(decimal? expectedRate, decimal actualRate)
    {
        if (expectedRate is decimal expected && Math.Abs(expected - actualRate) >= BrokerQuoteTolerance)
        {
            throw new MarketBrokerQuoteChanged(expected, actualRate);
        }
    }

    public static bool Crosses(bool bid, long offer, long resting) => bid ? resting <= offer : resting >= offer;

    public static MarketMatch Match(bool bid, long offer, int requested, long resting, int available, bool npc)
    {
        if (!Crosses(bid, offer, resting))
        {
            throw new InvalidDataException("These market orders do not cross.");
        }
        // Personal orders execute at the incoming offer. Development NPC orders
        // retain the existing advertised-price behavior.
        long price = npc ? resting : offer;
        var fill = MarketRules.Fill(requested, available, price);
        long reserved = checked((bid ? offer : resting) * fill.Quantity);
        return new(fill.Quantity, price, fill.GrossCents, reserved, reserved - fill.GrossCents);
    }

    // Pinned marketutil.skilllimits.GetSkillLimits.
    public static int OrderLimit(int trade, int retail, int wholesale, int tycoon) =>
        5 + 4 * trade + 8 * retail + 16 * wholesale + 32 * tycoon;

    // Build 3662168 marketutil.skilllimits.JUMPS_PER_SKILL_LEVEL.
    public static int RemoteTradeRange(int level) =>
        level switch
        {
            1 => 0,
            2 => 5,
            3 => 10,
            4 => 20,
            5 => StandardMarketRules.RegionRange,
            _ => MarketDefinitions.StationRange,
        };

    public static bool ValidBuyRange(int range) =>
        range is MarketDefinitions.StationRange or 0 or 1 or 2 or 3 or 4 or 5 or 10 or 20 or 30 or 40 or StandardMarketRules.RegionRange;

    // CCP NPC-station broker formula and relist discount; server-side values
    // unavailable from catalog are pinned here rather than trusted client quotes.
    public static decimal BrokerRate(int level, decimal corporationStanding, decimal factionStanding) =>
        Math.Max(0.01m, 0.03m - 0.003m * level - 0.0002m * corporationStanding - 0.0003m * factionStanding);

    public static long BrokerFee(long price, int quantity, decimal rate) =>
        Math.Max(MinimumBrokerFeeCents, Round(checked(price * quantity) * rate));

    public static long RelistFee(
        long previous,
        long price,
        int quantity,
        decimal rate,
        int advancedLevel,
        long minimum = MinimumBrokerFeeCents
    ) =>
        Math.Max(minimum, Round(quantity * (Math.Max(0, rate * (price - previous)) + (1 - (0.5m + 0.06m * advancedLevel)) * rate * price)));

    // Build 3662168 marketutil.brokerFee and appConst: 0.5% with a 25 ISK floor.
    public static long StructureSurcharge(long price, int quantity, long? previous = null, int advancedLevel = 0)
    {
        const decimal rate = 0.005m;
        const long minimum = 25 * MarketDefinitions.CentsPerIsk;
        return previous is long former
            ? RelistFee(former, price, quantity, rate, advancedLevel, minimum)
            : Math.Max(minimum, Round(checked(price * quantity) * rate));
    }

    public static long Round(decimal amount) => checked((long)Math.Round(amount, 0, MidpointRounding.ToEven));

    public static void Validate(int quantity, long price, int duration)
    {
        if (quantity <= 0 || price <= 0 || price > MarketDefinitions.MaximumOrderPrice * MarketDefinitions.CentsPerIsk)
        {
            throw new InvalidDataException("Choose a positive quantity and valid market price.");
        }
        if (duration is not (0 or 1 or 3 or 7 or 14 or 30 or 90))
        {
            throw new InvalidDataException("Choose a supported market order duration.");
        }
        _ = checked(price * quantity);
    }
}
