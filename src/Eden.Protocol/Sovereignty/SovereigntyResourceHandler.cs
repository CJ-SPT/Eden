using Eden.Gameplay.Inventory;
using Eden.Gameplay.Sovereignty;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Sovereignty;

[Injectable]
internal sealed class SovereigntyResourceHandler(ISovereigntyResources resources) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        bool component =
            service == "beyonce"
            && method == "CallComponentFromClient"
            && args.Length >= 3
            && args[1] is string or byte[]
            && BlueMarshal.Text(args[1]) == "orbitalSkyhook";
        bool listing = service == "colonyResourcesMgr" && method == "GetMyCorporationSkyhooks";
        bool access =
            service == "sovMgr" && method is "GetSovHubFuelAccessGroup" or "SetSovHubFuelAccessGroup" or "IsOnLocalSovHubFuelAccessGroup";
        bool cleanup = service == "sovMgr" && method is "AcquireSkyhooks" or "DestroySkyhooks";
        if (!component && !listing && !access && !cleanup)
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Unexpected sovereignty resource arguments.");
        }
        try
        {
            if (listing && args.Length == 0)
            {
                return new CorporationSkyhooksReply(resources.Skyhooks(context.Pilot.PilotId, true));
            }
            if (access && method == "GetSovHubFuelAccessGroup" && args is [long system] && system is > 0 and <= int.MaxValue)
            {
                // Build 3662168's HubController passes its solar-system ID, unlike the fuel gateway.
                return FuelGroup(resources.FuelAccessGroup(context.Pilot.PilotId, (int)system));
            }
            if (access && method == "SetSovHubFuelAccessGroup" && args is [long target, var list] && target is > 0 and <= int.MaxValue)
            {
                long? group = list is null ? null : BlueRead.PositiveInteger(list);
                return FuelGroup(resources.SetFuelAccessGroup(context.Pilot.PilotId, (int)target, group));
            }
            if (access && method == "IsOnLocalSovHubFuelAccessGroup" && args.Length == 0)
            {
                return resources.CanDepositFuel(context.Pilot.PilotId, context.Pilot.SystemId);
            }
            if (cleanup && method == "AcquireSkyhooks" && args is [List<object?> acquiring, var accessGroup])
            {
                long? groupId = accessGroup is null ? null : BlueRead.PositiveInteger(accessGroup);
                return new BlueList<long>(
                    resources.AcquireSkyhooks(context.Pilot.PilotId, BlueRead.PositiveIds(acquiring, "Skyhook IDs"), groupId)
                );
            }
            if (cleanup && method == "DestroySkyhooks" && args is [List<object?> destroying])
            {
                return new BlueList<long>(
                    resources.DestroySkyhooks(context.Pilot.PilotId, BlueRead.PositiveIds(destroying, "Skyhook IDs"))
                );
            }
            if (component && args is [long id, _, var operation] && BlueMarshal.Text(operation) == "IsCharacterAuthorised")
            {
                return resources.CanCollectSkyhookReagents(context.Pilot.PilotId, id);
            }
            if (
                component
                && args is [long skyhook, _, var command, long flag, long quantity]
                && BlueMarshal.Text(command) == "ExtractReagentsToShip"
                && flag == (long)InventoryFlag.Cargo
                && quantity is > 0 and <= int.MaxValue
            )
            {
                var result = resources.CollectReagents(context.Pilot.PilotId, skyhook, (int)quantity);
                foreach (var change in result.Changes)
                {
                    InventoryChangesWire.NotifyItemChange(context, change);
                }
                return result.Changes.Sum(change => change.Item.Quantity - (change.Previous?.Quantity ?? 0));
            }
            return new PilotCallResult.Failure("Invalid sovereignty resource request.");
        }
        catch (Exception error) when (error is InvalidDataException or UnauthorizedAccessException or OverflowException)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static PilotCallResult FuelGroup(long? group) => group is long id ? id : PilotCallResult.None;
}

internal sealed record CorporationSkyhooksReply(IReadOnlyList<SovereigntySkyhook> Skyhooks) : BlueModel
{
    public override object ToBlue() =>
        new BlueList<CorporationSkyhookRow>(Skyhooks.Select(row => new CorporationSkyhookRow(row)).ToArray());
}

internal sealed record CorporationSkyhookRow(SovereigntySkyhook Skyhook) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["skyhookID"] = Skyhook.Id,
                ["itemID"] = Skyhook.Id,
                ["solarSystemID"] = Skyhook.SystemId,
                ["planetID"] = Skyhook.PlanetId,
                ["typeID"] = SovereigntyResourceRules.SkyhookTypeId,
                ["state"] = (int)Skyhook.State,
                ["corporationID"] = Skyhook.CorporationId,
                ["ownerCorpID"] = Skyhook.CorporationId,
                ["allianceID"] = Skyhook.AllianceId == 0 ? null : Skyhook.AllianceId,
            }
        );
}
