using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Docking;

[Injectable]
internal sealed class RepackagingHandler(IPilotRepackaging repackaging) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "repackagingSvc" || method != "RepackageItems")
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            // Build 3662168 groups (itemID, locationID) tuples by station ID.
            // Destroyable confirms fitted rigs. Ordinary empty-container requests use the same tuple shape.
            if (
                keywords?.Keys.Any(key => key != "destroyable") == true
                || keywords?.ContainsKey("destroyable") == true && keywords["destroyable"] is not bool
                || args is not [Dictionary<long, object?> stations]
                || stations.Count != 1
                || !stations.TryGetValue((long)context.Pilot.DockedLocationId, out var values)
                || values is not List<object?> entries
            )
            {
                throw new InvalidDataException("Select ordinary items in your current station for repackaging.");
            }
            var items = entries
                .Select(value =>
                    value is object?[] { Length: 2 } pair && pair[0] is long id && pair[1] is long location
                        ? new RepackageItem(id, location)
                        : throw new InvalidDataException("Invalid repackaging item.")
                )
                .ToArray();
            bool destroyable = keywords?.GetValueOrDefault("destroyable") is true;
            foreach (var change in repackaging.Repackage(context.Pilot.PilotId, context.Pilot.DockedLocationId, items, destroyable))
            {
                InventoryChangesWire.NotifyItemChange(context, change);
            }
            return PilotCallResult.None;
        }
        catch (RepackagingRigConfirmationException)
        {
            return new PilotCallResult.NamedFailure("ConfirmRepackageSomethingWithUpgrades", BlueEmpty.Dictionary);
        }
        catch (RepackagingDroneDamageException)
        {
            return new PilotCallResult.NamedFailure("CantRepackageDamagedItem", BlueEmpty.Dictionary);
        }
        catch (CargoContainerRecentAuditException)
        {
            return new PilotCallResult.NamedFailure("CanNotRepackageALSC", BlueEmpty.Dictionary);
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}
