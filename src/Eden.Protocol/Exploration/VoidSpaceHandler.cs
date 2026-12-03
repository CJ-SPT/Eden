using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Exploration;

[Injectable(InjectionType.Scoped)]
internal sealed class VoidSpaceHandler(IVoidSpace space, IPilotLookup pilots, ISystemObjects systems) : ISelectedPilotCallHandler
{
    internal static bool CanEnter(PilotCallContext context, IVoidSpace? space) =>
        (context.Roles & (long)PilotRole.QualityAssurance) != 0 && space?.Available == true;

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "voidSpaceMgr" || method is not ("VoidSpacePlayerJump" or "VoidSpaceEndGateActivation" or "ClientIsReady"))
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Unexpected Void Space arguments.");
        }
        try
        {
            var pilot = context.Pilot;
            if (method == "ClientIsReady" && args.Length == 0)
            {
                var active = space.Resume(pilot.PilotId, pilot.ShipId, pilot.SystemId);
                if (!AdoptReturn(context) && active is not null)
                {
                    context.Notifications.Add(new VoidSpaceEntered(active, Relog: true));
                    return PilotCallResult.None;
                }
                return new PilotCallResult.Failure("There is no active Void Space run to resume.");
            }
            var current = VoidSpaceRules.IsSystem(pilot.SystemId) ? space.Resume(pilot.PilotId, pilot.ShipId, pilot.SystemId) : null;
            if (AdoptReturn(context))
            {
                return new PilotCallResult.Failure("The Void Space run has ended.");
            }
            if (
                method == "VoidSpacePlayerJump"
                && CanEnter(context, space)
                && args is [long repeatedItem, (long)VoidSpaceRules.FilamentType]
                && current is { FilamentId: var consumedId }
                && consumedId == repeatedItem
            )
            {
                return PilotCallResult.None;
            }
            if (
                method == "VoidSpaceEndGateActivation"
                && args is [long repeatedGate]
                && space.Read(pilot.PilotId) is { Status: VoidSpaceStatus.Returned } returned
                && returned.ShipId == pilot.ShipId
                && returned.OriginSystemId == pilot.SystemId
                && returned.ExitId == repeatedGate
            )
            {
                return PilotCallResult.None;
            }
            context.Flight.Checkpoint();
            if (
                !context.Flight.CanUseSelfModules
                || context.Flight.InWarp
                || context.Flight.PreparingWarp
                || context.Flight.SelfDestructTime is not null
            )
            {
                return new PilotCallResult.Failure("Wait until the ship can travel.");
            }
            if (
                method == "VoidSpacePlayerJump"
                && CanEnter(context, space)
                && args is [long item, (long)VoidSpaceRules.FilamentType]
                && item > 0
            )
            {
                var entry = space.Enter(pilot.PilotId, pilot.ShipId, item, VoidSpaceRules.FilamentType);
                Move(context, entry.Pilot);
                if (entry.Items is { Count: > 0 } items)
                {
                    foreach (var itemChange in items)
                    {
                        InventoryChangesWire.NotifyItemChange(context, itemChange, qaVoidCargo: true);
                    }
                    context.Notifications.Add(new VoidSpaceEntered(entry.Run));
                    context.Notifications.Add(new VoidSpaceDeadline(entry.Run.EndsAt));
                }
                return PilotCallResult.None;
            }
            if (method == "VoidSpaceEndGateActivation" && args is [long gate] && gate > 0)
            {
                var exit = space.Exit(pilot.PilotId, pilot.ShipId, gate);
                if (Move(context, exit.Pilot))
                {
                    context.Notifications.Add(new VoidSpaceFinished(exit.Run.ObjectiveId));
                }
                return exit.Run.Status == VoidSpaceStatus.Expired
                    ? new PilotCallResult.Failure("The Void Space run has expired.")
                    : PilotCallResult.None;
            }
            return new PilotCallResult.Failure("Choose a valid hosted Void Space action.");
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    internal bool AdoptReturn(PilotCallContext context)
    {
        var pilot = context.Pilot;
        if (
            !VoidSpaceRules.IsSystem(pilot.SystemId)
            || space.Read(pilot.PilotId) is not { } run
            || run.Status == VoidSpaceStatus.Active
            || run.SystemId != pilot.SystemId
            || pilots.ListPilots(context.AccountId).SingleOrDefault(saved => saved.PilotId == pilot.PilotId) is not { } returned
            || !Move(context, returned)
        )
        {
            return false;
        }
        context.Notifications.Add(new VoidSpaceFinished(run.ObjectiveId));
        return true;
    }

    private bool Move(PilotCallContext context, DockedPilot destination)
    {
        if (context.Pilot.SystemId == destination.SystemId)
        {
            return false;
        }
        context.Flight.Relocate(destination, destination.Position is not null ? systems.Load(destination.SystemId) : []);
        context.ReleaseLocationReferences();
        return true;
    }
}

internal sealed record VoidSpaceEntered(VoidSpaceRun Run, bool Relog = false)
    : PilotNotification(Relog ? "OnVoidSpaceRelog" : "OnVoidSpaceEntered")
{
    public override object?[] Arguments =>
        [
            new Dictionary<string, object?>
            {
                ["content_id"] = Run.ObjectiveId,
                ["nebula_graphic_id"] = VoidSpaceRules.Nebula,
                ["end_time"] = Run.EndsAt,
            },
        ];
}

internal sealed record VoidSpaceDeadline(long EndsAt) : PilotNotification("OnAddExpiryDurationForVoidSpaceContent")
{
    public override object?[] Arguments => [EndsAt];
}

internal sealed record VoidSpaceFinished(long Id) : PilotNotification("OnVoidSpaceContentFinished")
{
    private const int VoidSpaceExpiration = 16;
    public override object?[] Arguments => [Id, VoidSpaceExpiration];
}
