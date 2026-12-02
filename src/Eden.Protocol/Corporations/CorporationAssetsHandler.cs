using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Corporations;

[Injectable]
internal sealed class CorporationAssetsHandler(ICorporationStorage storage, IPilotAssetSafety safety) : ISelectedPilotCallHandler
{
    private const string Offices = "offices";
    private const string Impounded = "impounded";
    private const string Deliveries = "deliveries";
    private const string CapsuleerDeliveries = "capsuleerdeliveries";
    private const string AssetWraps = "assetwraps";

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "corpmgr" || method is not ("GetAssetInventory" or "GetAssetInventoryForLocation" or "SearchAssets"))
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            if (keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Unexpected corporation asset arguments.");
            }
            long actor = context.Pilot.PilotId;
            if (method == "SearchAssets")
            {
                if (args is not [var searchSelector, var category, var group, var type, null or long and >= 0])
                {
                    throw new InvalidDataException("Choose corporation assets and valid search filters.");
                }
                var search = new CorporationOfficeAssetSearch(
                    OptionalInt(category),
                    OptionalInt(group),
                    OptionalInt(type),
                    args[4] as long? ?? 0
                );
                string categoryBucket = BlueRead.Text(searchSelector);
                return categoryBucket switch
                {
                    Offices => new CorporationAssetSearchReply(storage.SearchOfficeAssets(actor, search)),
                    Impounded => new CorporationAssetSearchReply(storage.SearchImpoundedAssets(actor, search)),
                    Deliveries or CapsuleerDeliveries => new CorporationAssetSearchReply(
                        storage
                            .DeliveryAssetLocations(actor, context.Pilot.CorpId, search, DeliveryBucket(categoryBucket))
                            .Select(location => location.StationId)
                            .ToArray()
                    ),
                    AssetWraps => new CorporationAssetSearchReply(
                        safety.SearchCorporationWrapLocations(actor, context.Pilot.CorpId, search)
                    ),
                    _ => throw new InvalidDataException("Choose a corporation asset category."),
                };
            }
            if (
                args.Length == 0
                || args[0] is not long corporation
                || corporation != context.Pilot.CorpId
                || corporation is <= 0 or > int.MaxValue
            )
            {
                throw new InvalidDataException("Read assets for your current corporation.");
            }
            if (method == "GetAssetInventory" && args is [_, var selector])
            {
                string bucketName = BlueRead.Text(selector);
                switch (bucketName)
                {
                    case Offices:
                        storage.Assets(actor, (int)corporation, context.Pilot.DockedLocationId);
                        var offices = storage.Offices(actor);
                        return new CorporationOfficeAssetsReply(
                            offices
                                .Select(o => new CorporationOfficeAssetRow(o, storage.Assets(actor, (int)corporation, o.StationId).Count))
                                .ToArray()
                        );
                    case Impounded:
                        return new CorporationImpoundedAssetLocationsReply(storage.ImpoundedOffices(actor));
                    case Deliveries or CapsuleerDeliveries:
                        return new CorporationDeliveryAssetLocationsReply(
                            storage.DeliveryAssetLocations(actor, (int)corporation, bucket: DeliveryBucket(bucketName))
                        );
                    case AssetWraps:
                        return new CorporationAssetSafetyLocationsReply(safety.CorporationLocations(actor, (int)corporation));
                }
            }
            if (method == "GetAssetInventoryForLocation" && args is [_, long location, var which] && location > 0)
            {
                string bucket = BlueRead.Text(which);
                if (bucket == AssetWraps)
                {
                    return new CorporationAssetDetailsReply(
                        safety.CorporationWraps(actor, (int)corporation, location).Select(AssetWrapRow).ToArray()
                    );
                }
                if (bucket is Offices or Impounded)
                {
                    var items =
                        bucket == Impounded
                            ? storage.ImpoundedAssets(actor, (int)corporation, location)
                            : storage.Assets(actor, (int)corporation, location);
                    return new CorporationAssetDetailsReply(items.Select(InventoryRow.From).ToArray());
                }
                if (bucket == CapsuleerDeliveries || bucket == Deliveries && location <= int.MaxValue)
                {
                    return new CorporationAssetDetailsReply(
                        storage
                            .DeliveryAssets(actor, (int)corporation, location, DeliveryBucket(bucket))
                            .Select(InventoryRow.From)
                            .ToArray()
                    );
                }
            }
            throw new InvalidDataException("Choose a corporation asset category and valid location.");
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static CorporationDeliveryBucket DeliveryBucket(string bucket) =>
        bucket == CapsuleerDeliveries ? CorporationDeliveryBucket.Capsuleer : CorporationDeliveryBucket.Market;

    private static InventoryRow AssetWrapRow(CorporationAssetSafetyWrap wrap) =>
        new(
            wrap.WrapId,
            AssetSafetyRules.WrapTypeId,
            wrap.CorporationId,
            wrap.LocationId,
            (int)InventoryFlag.AssetSafety,
            InventoryWireDefinitions.AssembledQuantity,
            wrap.GroupId,
            wrap.CategoryId,
            wrap.Name
        );

    private static int OptionalInt(object? value) =>
        value switch
        {
            null => 0,
            long id when id is >= 0 and <= int.MaxValue => (int)id,
            _ => throw new InvalidDataException("Choose a valid asset category, group or type."),
        };
}

internal sealed record CorporationAssetSafetyLocationsReply(IReadOnlyList<CorporationAssetSafetyLocation> Locations) : BlueModel
{
    private static readonly BlueConstructor s_header = BlueRows.Descriptor([
        ("locationID", BlueColumnType.Int64),
        ("solarsystemID", BlueColumnType.Int64),
        ("typeID", BlueColumnType.Int32),
    ]);

    public override object ToBlue() =>
        new BlueConstructor(
            "carbon.common.script.sys.crowset.CRowset",
            [
                s_header,
                Locations
                    .Select(location =>
                        (object?)
                            new BlueConstructor(
                                "blue.DBRow",
                                [s_header, new object?[] { (long)location.LocationId, (long)location.SystemId, location.TypeId }]
                            )
                    )
                    .ToList(),
            ]
        );
}

internal sealed record CorporationDeliveryAssetLocationsReply(IReadOnlyList<CorporationDeliveryAssetLocation> Locations) : BlueModel
{
    private static readonly BlueConstructor s_header = BlueRows.Descriptor([
        ("locationID", BlueColumnType.Int64),
        ("itemCount", BlueColumnType.Int64),
        ("solarsystemID", BlueColumnType.Int64),
        ("typeID", BlueColumnType.Int32),
    ]);

    public override object ToBlue() =>
        new BlueConstructor(
            "carbon.common.script.sys.crowset.CRowset",
            [
                s_header,
                Locations
                    .Select(location =>
                        (object?)
                            new BlueConstructor(
                                "blue.DBRow",
                                [
                                    s_header,
                                    new object?[]
                                    {
                                        location.StationId,
                                        (long)location.ItemCount,
                                        (long)location.SystemId,
                                        location.TypeId,
                                    },
                                ]
                            )
                    )
                    .ToList(),
            ]
        );
}

internal sealed record CorporationImpoundedAssetLocationsReply(IReadOnlyList<CorporationOffice> Offices) : BlueModel
{
    private static readonly BlueConstructor s_header = BlueRows.Descriptor([
        ("locationID", BlueColumnType.Int64),
        ("solarsystemID", BlueColumnType.Int64),
        ("typeID", BlueColumnType.Int32),
    ]);

    public override object ToBlue() =>
        new BlueConstructor(
            "carbon.common.script.sys.crowset.CRowset",
            [
                s_header,
                Offices
                    .Select(office =>
                        (object?)
                            new BlueConstructor(
                                "blue.DBRow",
                                [s_header, new object?[] { office.StationId, (long)office.SystemId, office.TypeId }]
                            )
                    )
                    .ToList(),
            ]
        );
}

internal sealed record CorporationAssetSearchReply(IReadOnlyList<long> Locations) : BlueModel
{
    private static readonly BlueConstructor s_header = BlueRows.Descriptor([("locationID", BlueColumnType.Int64)]);

    public override object ToBlue() =>
        new BlueConstructor(
            "carbon.common.script.sys.crowset.CRowset",
            [
                s_header,
                Locations.Select(location => (object?)new BlueConstructor("blue.DBRow", [s_header, new object?[] { location }])).ToList(),
            ]
        );
}

internal sealed record CorporationOfficeAssetsReply(IReadOnlyList<CorporationOfficeAssetRow> Offices) : BlueModel
{
    public override object ToBlue() => new CompatibilityRowset(["locationID", "solarsystemID", "itemCount"], Offices).ToBlue();
}

internal sealed record CorporationAssetDetailsReply(IReadOnlyList<InventoryRow> Items) : BlueModel
{
    // Build 3662168 CorpAccounts.GetSubContent extends the rowset header's virtual columns.
    public override object ToBlue() =>
        new BlueConstructor("carbon.common.script.sys.crowset.CRowset", [InventoryWire.Descriptor(), Items.Cast<object?>().ToList()]);
}

internal sealed record CorporationOfficeAssetRow(CorporationOffice Office, int Count) : BlueModel
{
    public override object ToBlue() => new object?[] { Office.StationId, Office.SystemId, Count };
}
