using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Corporations;

public sealed record CorporationOffice(
    long Id,
    int CorporationId,
    long StationId,
    int SystemId,
    long RentedAt,
    long FeeCents,
    int TypeId = 0
);

public sealed record CorporationDeliveryAssetLocation(long StationId, int SystemId, int TypeId, int ItemCount);

public enum CorporationDeliveryBucket
{
    Market,
    Capsuleer,
}

public sealed record CorporationOfficeAssetSearch(int CategoryId, int GroupId, int TypeId, long MinimumQuantity)
{
    public bool HasFilters => CategoryId != 0 || GroupId != 0 || TypeId != 0 || MinimumQuantity != 0;
}

public sealed record CorporationStorageChange(
    long ActorId,
    CorporationOffice? Office,
    bool RentalChanged,
    IReadOnlyList<InventoryChange> Items,
    bool MarketDelivery = false,
    bool ContainerContents = false,
    bool CapsuleerDelivery = false
);

public sealed record CorporationMemberDelivery(
    long RecipientId,
    long StationId,
    int CorporationId,
    IReadOnlyList<long> ItemIds,
    int? Quantity,
    int SourceFlag
);

public sealed record CorporationHangarDelivery(
    long SourceId,
    long StationId,
    int CorporationId,
    IReadOnlyList<long> ItemIds,
    int? Quantity,
    int DestinationFlag
);

public interface ICorporationStorage
{
    IReadOnlyList<CorporationOffice> Offices(long actorId);
    IReadOnlyList<int> Tenants(long actorId);
    int? EmptyOffices(long actorId);
    long Quote(long actorId);
    CorporationOffice Rent(long actorId, long quotedCents);
    CorporationOffice Unrent(long actorId, long? locationId = null);
    bool HasImpoundedItems(long actorId, long stationId);
    long GetImpoundReleasePrice(long actorId, long stationId);
    CorporationOffice ReleaseImpoundedItems(long actorId, long stationId, long quotedPriceCents);
    CorporationOffice TrashImpoundedOffice(long actorId, long stationId);
    CorporationOffice Office(long actorId, long officeId);
    IReadOnlyList<InventoryItem> List(long actorId, long officeId, int? flag);
    IReadOnlyList<InventoryItem> Assets(long actorId, int corporationId, long stationId);
    IReadOnlyList<long> SearchOfficeAssets(long actorId, CorporationOfficeAssetSearch search);
    IReadOnlyList<CorporationOffice> ImpoundedOffices(long actorId);
    IReadOnlyList<InventoryItem> ImpoundedAssets(long actorId, int corporationId, long stationId);
    IReadOnlyList<long> SearchImpoundedAssets(long actorId, CorporationOfficeAssetSearch search);
    IReadOnlyList<CorporationDeliveryAssetLocation> DeliveryAssetLocations(
        long actorId,
        int corporationId,
        CorporationOfficeAssetSearch? search = null,
        CorporationDeliveryBucket bucket = CorporationDeliveryBucket.Market
    );
    IReadOnlyList<InventoryItem> DeliveryAssets(
        long actorId,
        int corporationId,
        long stationId,
        CorporationDeliveryBucket bucket = CorporationDeliveryBucket.Market
    );
    IReadOnlyList<InventoryChange> Move(long actorId, long destinationId, InventoryMoveRequest request);
    IReadOnlyList<InventoryChange> Stack(long actorId, long officeId, int flag);
    bool CanObserve(long actorId, long officeId, int flag);
    IReadOnlyList<InventoryItem> Deliveries(long actorId, CorporationDeliveryBucket bucket = CorporationDeliveryBucket.Market);
    IReadOnlyList<InventoryChange>? TryWithdrawCapsuleerDeliveries(long actorId, long destination, InventoryMoveRequest request);
    IReadOnlyList<InventoryChange>? TryWithdrawMarketDeliveries(long actorId, long destination, InventoryMoveRequest request);
    IReadOnlyList<InventoryChange> DeliverToMember(long actorId, CorporationMemberDelivery request);
    IReadOnlyList<InventoryChange> DeliverToHangar(long actorId, CorporationHangarDelivery request);
}

public static class CorporationStorageRules
{
    // Build 3662168 inventorycommon.const.flagCorpSAG1..7 and appConst hangar role families.
    public const int FirstFlag = 115;
    public const int LastFlag = 121;
    public const int DivisionCount = 7;

    // Build 3662168 inventorycommon.const includes Goals Deliveries in flagCorpSAGs, at division index 14.
    public const int GoalDeliveriesFlag = 184;
    public const int MarketDeliveriesContainer = 10012;
    public const int MarketDeliveriesFlag = 62;

    // Build 3662168 inventorycommon.const.flagCapsuleerDeliveries and containerCapsuleerDeliveries.
    public const int CapsuleerDeliveriesContainer = 10015;
    public const int CapsuleerDeliveriesFlag = 187;
    public const int MaximumBatch = 1000;
    public const long FirstOfficeId = 66000000;
    public const int OfficeTypeId = 27;
    public const long LastOfficeId = 67999999;

    // Explicit Eden fallback policy: the catalog does not contain the live station rental quote.
    // Saved once per world and used to quote NPC office terms.
    public const long DefaultRentalFeeCents = 1000000;
    public const int DefaultOfficeSlots = 24;

    public static bool IsDivision(int flag) => flag is >= FirstFlag and <= LastFlag;

    public static bool IsHangarFlag(int flag) => IsDivision(flag) || flag == GoalDeliveriesFlag;

    public static int DeliveryFlag(CorporationDeliveryBucket bucket) =>
        bucket == CorporationDeliveryBucket.Capsuleer ? CapsuleerDeliveriesFlag : MarketDeliveriesFlag;

    public static bool CanReadOfficeAssetReport(CorporationMemberAccess member) =>
        member.Roles.Has(CorporationRole.Director | CorporationRole.Accountant | CorporationRole.JuniorAccountant);

    public static bool CanTakeMarketDeliveries(CorporationRoleSet roles) =>
        roles.Has(CorporationRole.Director | CorporationRole.Accountant | CorporationRole.Trader);

    public static bool CanQueryMarketDeliveries(CorporationRoleSet roles) =>
        CanTakeMarketDeliveries(roles) || roles.Has(CorporationRole.JuniorAccountant);

    public static bool CanReadOfficeAssetReportFlag(CorporationMemberAccess member, int flag) =>
        IsDivision(flag) || flag == GoalDeliveriesFlag && member.Roles.Has(CorporationRole.DeliveriesHangarQuery);

    public static bool CanQuery(CorporationMemberAccess member, long station, int headquarters, int flag) =>
        Has(member, station, headquarters, flag, CorporationRole.HangarCanQuery1);

    public static bool CanTake(CorporationMemberAccess member, long station, int headquarters, int flag) =>
        Has(member, station, headquarters, flag, CorporationRole.HangarCanTake1);

    public static bool CanTakeContainer(CorporationMemberAccess member, long station, int headquarters, int flag) =>
        Has(member, station, headquarters, flag, CorporationRole.ContainerCanTake1);

    private static bool Has(CorporationMemberAccess member, long station, int headquarters, int flag, CorporationRole first)
    {
        if (flag == GoalDeliveriesFlag)
        {
            return member.Roles.Has(
                first switch
                {
                    CorporationRole.HangarCanQuery1 => CorporationRole.DeliveriesHangarQuery,
                    CorporationRole.ContainerCanTake1 => CorporationRole.DeliveriesHangarContainerTake,
                    _ => CorporationRole.DeliveriesHangarTake,
                }
            );
        }
        if (!IsDivision(flag))
        {
            return false;
        }
        long roles = member.Roles.At(station, headquarters, member.BaseId);
        return (roles & (long)CorporationRole.Director) != 0 || (roles & ((long)first << (flag - FirstFlag))) != 0;
    }
}
