using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Loot;

[Injectable]
internal sealed class DeployedCargoContainerHandler(IDeployedCargoContainers deployed, TimeProvider clock) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) == ("beyonce", "GetContainerExpiryDate"))
        {
            return ContainerExpiry(context, args, keywords);
        }
        if (
            service != "ship"
            || method is not ("Scoop" or "ScoopToFleetHangar")
            || args is not [long id, ..]
            || !deployed.HandlesDeployed(id)
        )
        {
            return PilotCallResult.Unsupported;
        }
        bool fleet = method == "ScoopToFleetHangar";
        if (keywords is { Count: > 0 } || (args is not [long] && (fleet || args is not [long, string or byte[]])))
        {
            return new PilotCallResult.Failure("Choose a deployed cargo container to scoop.");
        }
        try
        {
            CargoContainerHandler.CheckpointDeployedAccess(context);
            var pilot = context.Pilot;
            var changes = deployed.Scoop(
                pilot.PilotId,
                pilot.ShipId,
                id,
                fleet ? InventoryFlag.FleetHangar : InventoryFlag.Cargo,
                args.Length == 2 ? BlueMarshal.Text(args[1]) : null,
                clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()
            );
            context.Flight.RefreshWrecks();
            foreach (var change in changes)
            {
                InventoryChangesWire.NotifyItemChange(context, change);
            }
            SafeLogoffHandler.Cancel(context, SafeLogoffBlocker.CargoScooped);
            return PilotCallResult.None;
        }
        catch (CargoContainerPasswordRequiredException)
        {
            return new PilotCallResult.NamedFailure("ShpScoopSecureCC", BlueEmpty.Dictionary);
        }
        catch (CargoCapacityException error)
        {
            return new PilotCallResult.NamedFailure("NotEnoughCargoSpace", new CargoSpaceErrorValues(error.Available, error.Required));
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult ContainerExpiry(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords)
    {
        if (
            args is not [long and > 0 and var id]
            || keywords is { Count: > 0 }
            || context.Pilot.Position is null
            || !context.Flight.VisibleWrecks.Any(contact => contact.Id == id && contact.AnchorState.HasValue)
        )
        {
            return new PilotCallResult.Failure("Choose an anchored secure container on grid.");
        }

        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        return deployed.AnchoredExpiry(context.Pilot.SystemId, id, now) is long expiry
            ? expiry
            : new PilotCallResult.Failure("The anchored secure container is unavailable.");
    }

    internal PilotCallResult SetAnchoring(PilotCallContext context, long id, bool anchor)
    {
        try
        {
            CargoContainerHandler.CheckpointDeployedAccess(context);
            var pilot = context.Pilot;
            deployed.SetAnchoring(pilot.PilotId, pilot.ShipId, id, anchor, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
            context.Flight.RefreshWrecks();
            return 1;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}
