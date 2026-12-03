using Eden.Gameplay.Exploration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

internal sealed partial class DungeonEditorHandler
{
    private const long PlaytestRoles = (long)(PilotRole.Programmer | PilotRole.Content);

    // Bound keeper.PlayDungeon is exposed by the content editor and /dplay in build 3662168.
    private PilotCallResult PlayDungeon(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords)
    {
        if (!CanPlaytest(context) || playtest?.Enabled != true)
        {
            return new PilotCallResult.Failure("Dungeon playtesting requires an enabled host slot and the Programmer and Content roles.");
        }
        if (
            args is not [long dungeon]
            || dungeon is <= 0 or > int.MaxValue
            || keywords is null
            || keywords.GetValueOrDefault("godmode") is not 0L
            || keywords.GetValueOrDefault("coords") is not null
            || keywords.Keys.Any(key => key is not ("roomID" or "godmode" or "coords"))
        )
        {
            return new PilotCallResult.Failure(
                "Use /dplay with a QA dungeon ID and godmode set to 0. The exercise provides its own start."
            );
        }
        int? room = keywords.GetValueOrDefault("roomID") is { } requested ? PositiveRoom(requested) : null;
        var flight = context.Flight;
        if (context.Pilot.SystemId != DungeonPlaytestRules.SystemId)
        {
            flight.Checkpoint();
            if (
                !flight.CanStartSystemTravel
                || flight.AnalysisLinkActive
                || flight.SelfDestructTime is not null
                || context.ControlledStructureId.HasValue
                || context.SafeLogoff is not null
            )
            {
                return new PilotCallResult.Failure("Finish your current flight activity before entering the playtest.");
            }
        }
        var pilot = context.Pilot;
        if (playtest.Play(context.AccountId, pilot.PilotId, pilot.ShipId, (int)dungeon, room) is { } transition)
        {
            ApplyPlaytest(context, transition);
        }
        return PilotCallResult.None;
    }

    internal bool AdvancePlaytest(PilotCallContext context, bool reset = false)
    {
        var pilot = context.Pilot;
        if (pilot.SystemId != DungeonPlaytestRules.SystemId || playtest is null)
        {
            return false;
        }
        if (playtest.Advance(context.AccountId, pilot.PilotId, pilot.ShipId, reset || !CanPlaytest(context)) is not { } transition)
        {
            return false;
        }
        ApplyPlaytest(context, transition);
        return context.Pilot.SystemId != pilot.SystemId;
    }

    private void ApplyPlaytest(PilotCallContext context, DungeonPlaytestTransition transition)
    {
        if (context.Pilot.SystemId != transition.Pilot.SystemId)
        {
            // The authoritative transfer has committed. Relocate before resuming ordinary location callbacks.
            context.Flight.Relocate(transition.Pilot, systems?.Load(transition.Pilot.SystemId) ?? []);
            context.ReleaseLocationReferences();
            context.Roster = context.Roster.Select(pilot => pilot.PilotId == transition.Pilot.PilotId ? transition.Pilot : pilot).ToArray();
            updates?.Enter(context);
        }
        context.Notifications.Add(new DungeonPlaytestNotice(transition.Progress));
    }

    private static bool CanPlaytest(PilotCallContext context) => (context.Roles & PlaytestRoles) == PlaytestRoles;

    internal static bool AllowsPlaytestCall(string service, string method, object?[] args)
    {
        if (method is "MachoBindObject")
        {
            // Binding can execute a first call directly. Apply the playtest restrictions to that call too.
            return args is [_, null]
                || args is [_, object?[] and [(string or byte[]) and var name, object?[], ..]]
                    && AllowsDirectPlaytestCall(service, BlueRead.Text(name));
        }
        return AllowsDirectPlaytestCall(service, method);
    }

    private static bool AllowsDirectPlaytestCall(string service, string method)
    {
        if (method == "MachoBindObject")
        {
            return false;
        }
        if (service is "keeper" or BoundService || method == "MachoResolveObject")
        {
            return true;
        }
        if (service == "beyonce")
        {
            return method
                is "UpdateStateRequest"
                    or "CmdGotoDirection"
                    or "CmdSteerDirection"
                    or "CmdFollowBall"
                    or "CmdOrbit"
                    or "CmdSetSpeedFraction"
                    or "CmdStop"
                    or "GetFormations"
                    or "GetCynoJammerState"
                    or "GetFleetState";
        }
        return method.StartsWith("Get", StringComparison.Ordinal)
            || method.StartsWith("List", StringComparison.Ordinal)
            || method.StartsWith("Has", StringComparison.Ordinal)
            || method.StartsWith("Is", StringComparison.Ordinal)
            || (service, method) is ("userSvc", "UserLogOffCharacter");
    }
}

internal sealed record DungeonPlaytestNotice(DungeonPlaytestProgress Progress) : PilotNotification("OnRemoteMessage")
{
    public override object?[] Arguments => ["CustomNotify", new Dictionary<string, object?> { ["notify"] = Message }];

    private string Message =>
        Progress switch
        {
            DungeonPlaytestProgress.Started => "Approach the QA navigation checkpoint first, then the QA return checkpoint.",
            DungeonPlaytestProgress.Checkpoint => "First checkpoint reached. Approach the QA return checkpoint.",
            DungeonPlaytestProgress.Completed => "Dungeon playtest complete. Your ship has returned to its starting position.",
            DungeonPlaytestProgress.Reset => "Dungeon playtest reset. Your ship has returned to its starting position.",
            _ => "Dungeon playtest expired. Your ship has returned to its starting position.",
        };
}
