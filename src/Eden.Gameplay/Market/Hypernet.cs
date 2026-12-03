using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Market;

public enum HypernetStatus
{
    Running = 6,
    Unclaimed = 7,
    Delivered = 8,
    Expired = 9,
}

public enum HypernetBlueprintFilter
{
    Any,
    Original,
    Copy,
}

public sealed record HypernetDraft(
    long OwnerId,
    long ItemId,
    int TypeId,
    int StationId,
    long CoreItemId,
    int CoreStationId,
    int TicketCount,
    long TicketPriceIsk,
    bool Private
);

public sealed record HypernetTicket(long RunningId, string OfferId, long OwnerId, int Number);

public sealed record HypernetOffer(
    long RunningId,
    string Id,
    HypernetDraft Draft,
    int SystemId,
    long CreatedAt,
    long ExpiresAt,
    long? EndedAt,
    HypernetStatus Status,
    bool BlueprintCopy,
    IReadOnlyList<HypernetTicket> Tickets,
    HypernetTicket? Winner
);

public sealed record HypernetSearch(
    int? TypeId = null,
    int? GroupId = null,
    int? CategoryId = null,
    int? SystemId = null,
    int? MetaGroupId = null,
    HypernetBlueprintFilter Blueprint = HypernetBlueprintFilter.Any,
    long? MinimumPrice = null,
    long? MaximumPrice = null,
    int? MinimumCount = null,
    int? MaximumCount = null,
    int Size = HypernetRules.BrowseLimit
);

public sealed record HypernetPage(IReadOnlyList<HypernetOffer> Offers, int PageSize);

public sealed record HypernetPriceSummary(int Count, long Minimum, long Maximum, long Average);

public sealed record HypernetTypeStatistics(HypernetPriceSummary Active, HypernetPriceSummary Historic);

public sealed record HypernetPilotStatistics(int Participated, int Won, int Active, int Delivered, int Unclaimed, int Expired);

public sealed record HypernetAction(HypernetOffer Offer, IReadOnlyList<InventoryChange> InventoryChanges, long? BalanceCents = null);

public enum HypernetUpdateKind
{
    Created,
    Purchased,
    Completed,
    Expired,
    Delivered,
}

public sealed record HypernetUpdate(
    long Revision,
    HypernetUpdateKind Kind,
    HypernetOffer Offer,
    IReadOnlyList<InventoryChange> InventoryChanges
);

public interface IHypernet
{
    long Revision { get; }
    HypernetOffer? Find(long pilotId, string offerId);
    IReadOnlyList<HypernetOffer> Browse(long pilotId, HypernetSearch search);
    HypernetPage History(long pilotId, long? beforeId);
    IReadOnlyList<HypernetTicket> ActiveTickets(long pilotId);
    HypernetPilotStatistics PilotStatistics(long pilotId);
    HypernetTypeStatistics TypeStatistics(long pilotId, int typeId);
    HypernetAction Create(long pilotId, HypernetDraft draft);
    int SeedQaOffers(long pilotId, int requested);
    HypernetAction Buy(long pilotId, string offerId, int count, int? ticketNumber);
    HypernetAction Claim(long pilotId, string offerId);
    IReadOnlyList<HypernetUpdate> Updates(long after);
}

public interface IHypernetMaintenance
{
    long NextExpiry { get; }
    void Expire();
}

public sealed class HypernetRejected(string reason) : Exception(reason);

public static class HypernetRules
{
    // Build 3662168 raffles.common.const, inventorycommon.const and evetypes.const.
    public const int CoreTypeId = 52568;
    public const int CustodyFlag = 178;
    public const int BlockedTypeList = 133;
    public const int AcceptedSingletonTypeList = 134;
    public const int UntradableTypeList = 36;
    public const int SoulboundTypeList = 142;
    public const int BrokerCorporation = 1000300;
    public const int BrowseLimit = 256;
    public const int PageSize = 50;
    public const long DurationTicks = 3 * TimeSpan.TicksPerDay;
    public const long MinimumPriceIsk = 1000;
    public const long MaximumPriceIsk = 10_000_000_000_000;
    public const int MinimumTicketCount = 8;
    public const int MaximumTicketCount = 512;
    public const int MaximumQaRequestCount = 10_000;
    public const int MaximumQaBatch = 64;
    public const int QaPrizeTypeId = 34;
    public const long DefaultPlexPriceIsk = 3_500_000;
    public const decimal SalesTaxRate = .05m;

    public static bool ValidTicketCount(int count) => count is MinimumTicketCount or 16 or 48 or MaximumTicketCount;

    public static int RequiredCores(long totalIsk, decimal plexIsk) =>
        Math.Max(1, checked((int)decimal.Truncate(totalIsk / Math.Max(1, plexIsk / 10) * SalesTaxRate)));
}
