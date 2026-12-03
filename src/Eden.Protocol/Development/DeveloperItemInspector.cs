using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Development;

[Injectable]
internal sealed class DeveloperItemInspector(IPilotInventory inventory) : ISelectedPilotCallHandler
{
    internal const string BoundService = "@i2";

    // Build 3662168 menusvc.GetGMMenu exposes the Attribute Inspector to these account roles.
    internal static bool CanInspect(PilotCallContext context) => (context.Roles & (long)DeveloperCommands.WorldTools) != 0;

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service is not ("i2" or BoundService) || method is not ("IsPrimed" or "GetItem"))
        {
            return PilotCallResult.Unsupported;
        }
        if (service != BoundService || !CanInspect(context))
        {
            return new PilotCallResult.Failure("Bind the item inspector as a game master or world moderator.");
        }
        if (args is not [{ } rawId] || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Specify one item ID to inspect.");
        }
        long itemId;
        try
        {
            itemId = BlueRead.PositiveInteger(rawId);
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
        var item = Find(context, itemId);
        return method == "IsPrimed" ? (PilotCallResult)(item is not null)
            : item is not null ? item
            : PilotCallResult.None;
    }

    private InventoryRow? Find(PilotCallContext context, long itemId)
    {
        var pilot = context.Pilot;
        if (itemId == pilot.PilotId)
        {
            return ShipDogmaBuilder.Item(pilot, "pilot");
        }
        if (itemId == pilot.ShipId)
        {
            return ShipDogmaBuilder.Item(pilot, "ship");
        }
        if (pilot.Position is null && itemId == pilot.DockedLocationId)
        {
            return ShipDogmaBuilder.Item(pilot, "station");
        }
        var owned = inventory.List(pilot.PilotId, pilot.ShipId).FirstOrDefault(item => item.Id == itemId);
        if (owned is null && pilot.Position is null)
        {
            owned = inventory.List(pilot.PilotId, pilot.DockedLocationId).FirstOrDefault(item => item.Id == itemId);
        }
        if (owned is not null)
        {
            return InventoryRow.From(owned);
        }
        if (pilot.Position is null)
        {
            return null;
        }
        if (context.Flight.VisiblePeers.FirstOrDefault(peer => peer.Pilot.ShipId == itemId) is { } peer)
        {
            return new(
                itemId,
                peer.Pilot.ShipTypeId,
                peer.Pilot.PilotId,
                pilot.SystemId,
                (int)InventoryFlag.AutoFit,
                InventoryWireDefinitions.AssembledQuantity,
                peer.Pilot.ShipGroupId,
                peer.Pilot.ShipCategoryId
            );
        }
        if (context.Flight.VisibleNpcs.FirstOrDefault(npc => npc.Id == itemId) is { } npc)
        {
            return new(
                itemId,
                npc.TypeId,
                npc.CorporationId,
                npc.SystemId,
                (int)InventoryFlag.AutoFit,
                InventoryWireDefinitions.AssembledQuantity,
                npc.GroupId,
                npc.CategoryId
            );
        }
        return context.Flight.LocalObject(itemId) is { } body
            ? new(
                itemId,
                body.TypeId,
                body.OwnerId,
                pilot.SystemId,
                (int)InventoryFlag.AutoFit,
                InventoryWireDefinitions.AssembledQuantity,
                body.GroupId,
                body.CategoryId
            )
            : null;
    }
}
