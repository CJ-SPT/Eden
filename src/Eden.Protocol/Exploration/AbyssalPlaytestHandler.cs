using System.Globalization;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

[Injectable]
internal sealed class AbyssalPlaytestHandler(IAbyssalPlaytest playtest, ISystemObjects systems, PilotUpdateCoordinator updates)
    : ISelectedPilotCallHandler
{
    private const int System = AbyssalPlaytestRules.SystemId;

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (
            service is not ("abyssal_content_manager" or "@abyssal_content_manager")
            || method is not ("GenerateAbyssEncounterContent" or "GenerateContentFromExistingPlan")
        )
        {
            return PilotCallResult.Unsupported;
        }
        if (
            service != AbyssalContentInspectionHandler.BoundService
            || !AbyssalContentInspectionHandler.CanInspect(context)
            || context.Pilot.SystemId != System
            || context.Pilot.Position is null
            || keywords is { Count: > 0 }
        )
        {
            return new PilotCallResult.Failure("Bind the content tool inside your private Abyssal playtest as QA.");
        }

        try
        {
            // The stock selectors use Python None for Random. This geometry preview supports only the native tier-zero defaults.
            string? plan = (method, args) switch
            {
                ("GenerateAbyssEncounterContent", [0L, null, null, null, null, null]) => null,
                ("GenerateContentFromExistingPlan", [string or byte[]]) => ReadPlan(args[0]),
                _ => throw new InvalidDataException("Choose tier zero and the default selectors, or load an issued QA geometry plan."),
            };
            context.Flight.Checkpoint();
            var preview = playtest.Generate(Pilot(context), plan);
            context.Flight.RefreshAbyssalPlaytest(playtest.Objects());
            return new AbyssalPlaytestPreviewReply(preview);
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    internal bool IsPlaying(PilotCallContext context) => context.Pilot.SystemId == System && playtest.Owns(Pilot(context));

    internal PilotCallResult? Travel(PilotCallContext context, string[] command)
    {
        bool playing = IsPlaying(context);
        if (
            command is not [var verb, var subject, var value]
            || !verb.Equals("/tr", StringComparison.OrdinalIgnoreCase)
            || !subject.Equals("me", StringComparison.OrdinalIgnoreCase)
            || !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long destination)
            || (destination != System || !playtest.Reserved) && !AbyssalPlaytestRules.IsMarker(destination)
        )
        {
            return playing ? new PilotCallResult.Failure("Use your QA room button or approach a QA return beacon.") : null;
        }
        if (!AbyssalContentInspectionHandler.CanInspect(context))
        {
            return new PilotCallResult.Failure("The private Abyssal playtest requires QA.");
        }
        var flight = context.Flight;
        flight.Checkpoint();
        if (
            !flight.CanStartSystemTravel
            || flight.AnalysisLinkActive
            || flight.SelfDestructTime is not null
            || context.ControlledStructureId.HasValue
            || context.SafeLogoff is not null
            || flight.Translocating
        )
        {
            return new PilotCallResult.Failure("Finish your current flight activity before using Abyssal playtest travel.");
        }

        var arrived = destination == System ? playtest.Enter(Pilot(context)) : playtest.MoveToRoom(Pilot(context), destination);
        ApplyMove(context, arrived);
        return PilotCallResult.None;
    }

    internal bool Advance(PilotCallContext context, bool disconnect = false, bool checkSavedPosition = false)
    {
        if (context.Pilot.SystemId != System)
        {
            return false;
        }
        var pilot = Pilot(context);
        var returned = IsPlaying(context)
            ? playtest.Return(pilot, disconnect || !AbyssalContentInspectionHandler.CanInspect(context))
            : null;
        // Recovery can commit a return between the roster read and registration of the selected flight.
        returned ??= checkSavedPosition ? playtest.ReadRestored(pilot) : null;
        if (returned is null)
        {
            return false;
        }
        ApplyMove(context, returned, disconnect);
        return true;
    }

    private void ApplyMove(PilotCallContext context, DockedPilot arrived, bool disconnect = false)
    {
        bool changed = context.Pilot.SystemId != arrived.SystemId;
        context.Flight.RelocateAbyssal(arrived, systems.Load(arrived.SystemId));
        if (changed)
        {
            context.ReleaseLocationReferences();
            context.Roster = context.Roster.Select(pilot => pilot.PilotId == arrived.PilotId ? arrived : pilot).ToArray();
            if (!disconnect)
            {
                // The ship has adopted its committed position, so cleanup checkpoints cannot write the previous system back.
                updates.PrepareTranslocation(context);
                updates.Enter(context);
                string message =
                    arrived.SystemId == System
                        ? "Create an Abyssal geometry preview with the QA tool. Approach a return beacon to leave."
                        : "The Abyssal playtest returned your ship to its original position.";
                context.Notifications.Add(new AbyssalPlaytestNotice(message));
            }
        }
    }

    internal static AbyssalPlaytestPilot Pilot(PilotCallContext context) =>
        new(context.AccountId, context.Pilot.PilotId, context.Pilot.ShipId, context.SessionId);

    private static string ReadPlan(object? raw)
    {
        string plan = BlueRead.Text(raw);
        return plan.Length is > 0 and <= AbyssalPlaytestRules.MaximumPlanLength
            ? plan
            : throw new InvalidDataException("Supply an issued QA geometry plan within the size limit.");
    }

    internal static bool AllowsCall(string service, string method, object?[] args)
    {
        if (method == "MachoBindObject")
        {
            // A moniker can dispatch its first request inline during binding.
            return args is [_, null]
                || args is [_, object?[] and [(string or byte[]) and var name, object?[], ..]]
                    && AllowsDirectCall(service, BlueRead.Text(name));
        }
        return AllowsDirectCall(service, method);
    }

    private static bool AllowsDirectCall(string service, string method) =>
        (service, method) switch
        {
            (_, "MachoResolveObject") => true,
            (
                "abyssal_content_manager"
                    or "@abyssal_content_manager",
                "GenerateAbyssEncounterContent"
                    or "GenerateContentFromExistingPlan"
                    or "GetContentDetailsForShipLocation"
            ) => true,
            (
                "beyonce",
                "UpdateStateRequest"
                    or "CmdGotoDirection"
                    or "CmdSteerDirection"
                    or "CmdFollowBall"
                    or "CmdOrbit"
                    or "CmdSetSpeedFraction"
                    or "CmdStop"
                    or "GetFormations"
                    or "GetCynoJammerState"
                    or "GetFleetState"
            ) => true,
            ("abyssalMgr", "ClientIsReady") or ("slash", "SlashCmd") or ("userSvc", "UserLogOffCharacter") => true,
            (
                "dogmaIM"
                    or "invbroker"
                    or "@ship"
                    or "@inventory"
                    or "ship"
                    or "config"
                    or "map"
                    or "charMgr"
                    or "charUnboundMgr"
                    or "shipAccess"
                    or "corpRegistry"
                    or "standing2"
                    or "objectCaching",
                var read
            ) => read.StartsWith("Get", StringComparison.Ordinal)
                || read.StartsWith("List", StringComparison.Ordinal)
                || read.StartsWith("Has", StringComparison.Ordinal)
                || read.StartsWith("Is", StringComparison.Ordinal),
            _ => false,
        };
}

internal sealed record AbyssalPlaytestPreviewReply(AbyssalPlaytestPreview Preview) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["content_id"] = Preview.ContentId.ToString(CultureInfo.InvariantCulture),
            ["plan"] = Preview.Plan,
            ["entry_item_ids_by_location_id"] = new Dictionary<long, object?> { [1] = Preview.EntryId },
        };
}

internal sealed record AbyssalPlaytestNotice(string Message) : PilotNotification("OnRemoteMessage")
{
    public override object?[] Arguments => ["CustomNotify", new Dictionary<string, object?> { ["notify"] = Message }];
}
