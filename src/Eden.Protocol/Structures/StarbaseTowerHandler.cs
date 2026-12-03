using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Structures;

[Injectable]
internal sealed class StarbaseTowerHandler(IStarbaseTowers towers, IStructureContacts contacts) : ISelectedPilotCallHandler
{
    // Build 3662168 dogma/const.pyj. The menu invokes this two-argument effect for POS unanchoring.
    internal const long UnanchorEffect = 1023;

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "posMgr" || method is not ("GetControlTowers" or "GetMoonForTower" or "AnchorStructure"))
        {
            return PilotCallResult.Unsupported;
        }
        if (!towers.Enabled)
        {
            return new PilotCallResult.Failure("Legacy control tower operations are disabled on this host.");
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Unexpected control tower options.");
        }
        try
        {
            var pilot = context.Pilot;
            switch (method, args)
            {
                case ("GetControlTowers", []):
                    return new BlueList<StarbaseTowerLocationReply>(
                        towers.ReadCorporation(pilot.PilotId).Select(tower => new StarbaseTowerLocationReply(tower)).ToArray()
                    );
                case ("GetMoonForTower", [long id]) when id > 0:
                    Ready(context);
                    return new StarbaseTowerMoonReply(towers.ReadMoon(pilot.PilotId, pilot.ShipId, id));
                case ("AnchorStructure", [long id, object?[] and [var x, var y, var z]]) when id > 0:
                    Ready(context);
                    towers.SetAnchoring(
                        pilot.PilotId,
                        pilot.ShipId,
                        id,
                        true,
                        new(BlueRead.Number(x), BlueRead.Number(y), BlueRead.Number(z))
                    );
                    Refresh(context);
                    return PilotCallResult.None;
                default:
                    return new PilotCallResult.Failure("Invalid control tower request.");
            }
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    internal PilotCallResult? TryLaunch(PilotCallContext context, long item, long corporation)
    {
        var pilot = context.Pilot;
        var launch = towers.TryLaunch(pilot.PilotId, pilot.ShipId, item, corporation, context.Flight.Heading);
        if (launch is null)
        {
            return null;
        }
        InventoryChangesWire.NotifyItemChange(context, launch.Cargo, beforeFlight: true);
        SafeLogoffHandler.Cancel(context, SafeLogoffBlocker.Launching);
        Refresh(context);
        return new BlueMap<long, BlueList<long>>(new Dictionary<long, BlueList<long>> { [item] = new([launch.TowerId]) });
    }

    internal bool OwnsId(long id) => towers.OwnsId(id);

    internal PilotCallResult Release(PilotCallContext context, long id)
    {
        try
        {
            Ready(context);
            towers.SetAnchoring(context.Pilot.PilotId, context.Pilot.ShipId, id, false);
            Refresh(context);
            return 1;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    internal PilotCallResult Scoop(PilotCallContext context, long id)
    {
        try
        {
            Ready(context);
            var changes = towers.Scoop(context.Pilot.PilotId, context.Pilot.ShipId, id);
            foreach (var change in changes)
            {
                InventoryChangesWire.NotifyItemChange(context, change, beforeFlight: true);
            }
            SafeLogoffHandler.Cancel(context, SafeLogoffBlocker.CargoScooped);
            Refresh(context);
            return PilotCallResult.None;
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

    private void Refresh(PilotCallContext context) => context.Flight.RefreshStructures(contacts.Contacts(context.Pilot.SystemId));

    private static void Ready(PilotCallContext context)
    {
        var flight = context.Flight;
        flight.Checkpoint();
        if (context.ControlledStructureId is not null || !flight.CanTarget || flight.PreparingWarp)
        {
            throw new InvalidDataException("Approach the control tower in your active ship outside warp.");
        }
    }
}

internal sealed record StarbaseTowerLocationReply(StarbaseTowerLocation Tower) : BlueModel
{
    public override object ToBlue() => new object?[] { Tower.TypeId, Tower.TowerId, Tower.SystemId };
}

internal sealed record StarbaseTowerMoonReply(int Moon) : BlueModel
{
    // Legacy moon abundance is independent of the refinery ore tables installed by build 3662168.
    public override object ToBlue() => new object?[] { Moon, null };
}
