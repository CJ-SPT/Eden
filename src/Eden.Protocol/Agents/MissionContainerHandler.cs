using System.Globalization;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Agents;

[Injectable]
internal sealed class MissionContainerHandler(
    IPilotMissionContainers containers,
    IIncursionCargo? incursions = null,
    IResourceWarsExpeditions? expeditions = null
) : ISelectedPilotCallHandler
{
    private const string BindingPrefix = "@missioncontainer:";

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        bool bind = service == "invbroker" && method == "GetInventoryFromId" && args is [long, ..];
        long id;
        if (bind)
        {
            id = (long)args[0]!;
        }
        else if (
            !service.StartsWith(BindingPrefix, StringComparison.Ordinal)
            || !long.TryParse(service.AsSpan(BindingPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out id)
        )
        {
            return PilotCallResult.Unsupported;
        }
        bool incursion = IncursionObjectIds.IsCargo(id) && incursions is not null;
        bool resourceWars = ResourceWarsRules.IsHauler(id) && expeditions is not null;
        if (!MissionContainerRules.IsContainer(id) && !incursion && !resourceWars)
        {
            return PilotCallResult.Unsupported;
        }
        if (!context.Flight.CanTarget)
        {
            return new PilotCallResult.Failure("Approach the mission container in a ship outside warp before opening it.");
        }
        try
        {
            context.Flight.Checkpoint();
            if (!context.Flight.CanTarget)
            {
                return new PilotCallResult.Failure("Wait until warp or the system transition has finished before opening the container.");
            }
            if (!bind && method is ("Add" or "MultiAdd"))
            {
                if (
                    keywords?.Keys.Any(key => key is not ("flag" or "qty")) == true
                    || InventoryHandler.ReadMoveRequest(method, args, keywords, (int)InventoryFlag.Cargo) is not { } request
                )
                {
                    return new PilotCallResult.Failure("Choose mission cargo to deliver.");
                }
                var changes =
                    resourceWars ? expeditions!.Deposit(context.Flight.ResourceWarsPilot, id, request)
                    : incursion ? incursions!.Deposit(context.Pilot.PilotId, context.Pilot.ShipId, id, request)
                    : containers.Deposit(context.Pilot.PilotId, context.Pilot.ShipId, id, request);
                foreach (var change in changes)
                {
                    InventoryChangesWire.NotifyItemChange(context, change);
                }
                return PilotCallResult.None;
            }
            var contents =
                resourceWars ? expeditions!.ReadCargo(context.Flight.ResourceWarsPilot, id)
                : incursion ? incursions!.Read(context.Pilot.PilotId, id)
                : containers.Read(context.Pilot.PilotId, id);
            if (bind)
            {
                return context.Reference(BindingPrefix + id.ToString(CultureInfo.InvariantCulture), PilotBindingLifetime.Location);
            }
            if (method == "GetSelfInvItem" && args.Length == 0)
            {
                return InventoryRow.From(contents.Container);
            }
            if (method == "List")
            {
                object? flag = args.FirstOrDefault() ?? keywords?.GetValueOrDefault("flag");
                return new BlueList<InventoryRow>(
                    contents.Items.Where(item => flag is null || Equals(flag, (long)item.FlagId)).Select(InventoryRow.From).ToArray()
                );
            }
            if (method == "GetCapacity" && contents.DepositCapacity is double capacity && args is [] or [null or long])
            {
                return new CargoContainerCapacity(capacity, contents.Items.Sum(item => item.Volume * item.Quantity));
            }
            return PilotCallResult.Unsupported;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}
