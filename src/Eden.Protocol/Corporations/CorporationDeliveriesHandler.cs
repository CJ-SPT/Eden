using Eden.Gameplay.Corporations;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Corporations;

[Injectable]
internal sealed class CorporationDeliveriesHandler(ICorporationStorage storage) : ISelectedPilotCallHandler
{
    private const string DeliveriesService = "@corporationDeliveries";

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        bool bind =
            service == "invbroker" && method == "GetInventory" && args is [(long)CorporationStorageRules.MarketDeliveriesContainer, ..];
        bool deliver = service == "invbroker" && method is "DeliverToCorpMember" or "DeliverToCorpHangar";
        if (!bind && !deliver && service != DeliveriesService)
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            if (deliver)
            {
                if (
                    keywords is { Count: > 0 }
                    || args is not [long first, long station, List<object?> items, var quantity, long corporation, long deliveryFlag]
                    || first <= 0
                    || station <= 0
                    || corporation is <= 0 or > int.MaxValue
                    || deliveryFlag is < 0 or > int.MaxValue
                    || quantity is not (null or long and > 0 and <= int.MaxValue)
                )
                {
                    throw new InvalidDataException("Choose local corporation assets and a delivery destination.");
                }
                long actor = context.Pilot.PilotId;
                var ids = BlueRead.PositiveIds(items, "item IDs");
                int? count = quantity is long selected ? (int)selected : null;
                if (method == "DeliverToCorpHangar")
                {
                    CorporationStorageHandler.NotifyItems(
                        context,
                        storage.DeliverToHangar(actor, new(first, station, (int)corporation, ids, count, (int)deliveryFlag))
                    );
                    return PilotCallResult.None;
                }
                long recipient = first;
                var changes = storage.DeliverToMember(actor, new(recipient, station, (int)corporation, ids, count, (int)deliveryFlag));
                if (recipient == actor)
                {
                    CorporationStorageHandler.NotifyItems(context, changes);
                }
                else
                {
                    foreach (var change in changes)
                    {
                        if (change.Item.OwnerId == corporation)
                        {
                            InventoryChangesWire.NotifyItemChange(context, change);
                        }
                        else if (change.Previous is { } previous)
                        {
                            InventoryChangesWire.NotifyItemChange(context, new(previous with { Quantity = 0 }, previous));
                        }
                    }
                }
                return PilotCallResult.None;
            }
            if (bind)
            {
                if (
                    args.Length > 2
                    || args.Length == 2 && args[1] is not null && !Equals(args[1], (long)context.Pilot.CorpId)
                    || keywords is { Count: > 0 }
                        && (keywords.Count != 1 || !Equals(keywords.GetValueOrDefault("stationid"), context.Pilot.DockedLocationId))
                )
                {
                    throw new InvalidDataException("Invalid corporation deliveries binding.");
                }
                _ = storage.Deliveries(context.Pilot.PilotId);
                return context.Reference(DeliveriesService, PilotBindingLifetime.Location);
            }
            if (
                method == "List"
                && (args is [] or [null] or [(long)CorporationStorageRules.MarketDeliveriesFlag])
                && (
                    keywords is null or { Count: 0 }
                    || args.Length == 0
                        && keywords.Count == 1
                        && keywords.TryGetValue("flag", out var flag)
                        && flag is null or (long)CorporationStorageRules.MarketDeliveriesFlag
                )
            )
            {
                return new BlueList<InventoryRow>(storage.Deliveries(context.Pilot.PilotId).Select(InventoryRow.From).ToArray());
            }
            throw new InvalidDataException("Invalid corporation deliveries request.");
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
        catch (OverflowException)
        {
            return new PilotCallResult.Failure("The requested delivery exceeds the supported limit.");
        }
    }
}
