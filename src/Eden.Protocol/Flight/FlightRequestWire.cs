using Eden.Gameplay.Flight;
using Eden.Gameplay.Structures;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Flight;

internal sealed record FlightRequest(FlightCommand? Command, bool Checkpoint);

internal static class FlightRequestWire
{
    public static FlightRequest Read(string service, string method, object?[] arguments, Dictionary<string, object?>? keywords = null) =>
        new(ReadCommand(service, method, arguments, keywords), service == "beyonce");

    private static FlightCommand? ReadCommand(
        string service,
        string method,
        object?[] arguments,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service == "ship" && method == "Undock" && arguments is [long shipId, ..])
        {
            return new FlightCommand.Undock(shipId);
        }
        if (
            service == "structureDocking"
            && method == "Dock"
            && arguments is [long structureId, long activeShipId]
            && structureId >= StructureRules.FirstStructureId
            && activeShipId > 0
            && keywords is null or { Count: 0 }
        )
        {
            return new FlightCommand.Dock(structureId, activeShipId);
        }
        if (service == "structureDocking" && method == "Undock" && arguments is [long _, long undockingShipId, ..])
        {
            return new FlightCommand.Undock(undockingShipId);
        }
        if (service != "beyonce")
        {
            return null;
        }
        return (method, arguments) switch
        {
            // Build 3662168 MenuSvc._AlignTo sends both keyword names, with one None.
            ("CmdAlignTo", []) when keywords?.Keys.All(key => key is "dstID" or "bookmarkID") == true => (
                keywords.GetValueOrDefault("dstID"),
                keywords.GetValueOrDefault("bookmarkID")
            ) switch
            {
                (long target, null) when target > 0 => new FlightCommand.AlignTo(target),
                (null, long bookmark) when bookmark > 0 => new FlightCommand.AlignToBookmark(bookmark),
                _ => null,
            },
            ("CmdGotoBookmark", [long bookmark]) when bookmark > 0 && keywords is null or { Count: 0 } => new FlightCommand.GoToBookmark(
                bookmark
            ),
            ("CmdWarpToStuffAutopilot", [long target]) when keywords is null or { Count: 0 } => new FlightCommand.AutopilotWarp(target),
            ("CmdStargateJump", [long source, long exit, long ship]) => new FlightCommand.Jump(source, exit, ship),
            ("CmdWarpToStuff", [string or byte[], string or byte[]])
                when BlueMarshal.Text(arguments[0]) == "scan" && (keywords?.GetValueOrDefault("minRange") ?? 0L) is double or long =>
                new FlightCommand.WarpToScan(
                    BlueMarshal.Text(arguments[1]),
                    Convert.ToDouble(keywords?.GetValueOrDefault("minRange") ?? 0L)
                ),
            ("CmdWarpToStuff", [string or byte[], long contact])
                when contact > 0
                    && BlueMarshal.Text(arguments[0]) == "scan"
                    && (keywords?.GetValueOrDefault("minRange") ?? 0L) is double or long => new FlightCommand.WarpToCombatProbeContact(
                contact,
                Convert.ToDouble(keywords?.GetValueOrDefault("minRange") ?? 0L)
            ),
            ("CmdWarpToStuff", [string or byte[], long member])
                when BlueMarshal.Text(arguments[0]) == "char" && (keywords?.GetValueOrDefault("minRange") ?? 0L) is double or long =>
                new FlightCommand.WarpToFleetMember(member, Convert.ToDouble(keywords?.GetValueOrDefault("minRange") ?? 0L)),
            ("CmdWarpToStuff", [string or byte[], long bookmark])
                when BlueMarshal.Text(arguments[0]) == "bookmark" && (keywords?.GetValueOrDefault("minRange") ?? 0L) is double or long =>
                new FlightCommand.WarpToBookmark(bookmark, Convert.ToDouble(keywords?.GetValueOrDefault("minRange") ?? 0L)),
            ("CmdWarpToStuff", [string or byte[], long escalation])
                when BlueMarshal.Text(arguments[0]) == "epinstance" && (keywords?.GetValueOrDefault("minRange") ?? 0L) is double or long =>
                new FlightCommand.WarpToEscalation(escalation, Convert.ToDouble(keywords?.GetValueOrDefault("minRange") ?? 0L)),
            // Build 3662168 sends the moon ID, not the separate beacon item ID.
            ("CmdWarpToStuff", [string or byte[], long moon])
                when BlueMarshal.Text(arguments[0]) == "moonMiningPoint"
                    && (keywords?.GetValueOrDefault("minRange") ?? 0L) is double or long => new FlightCommand.WarpToMoonMiningPoint(
                moon,
                Convert.ToDouble(keywords?.GetValueOrDefault("minRange") ?? 0L)
            ),
            ("CmdWarpToStuff", [string or byte[], long target])
                when BlueMarshal.Text(arguments[0]) is "item" or "launch"
                    && (keywords?.GetValueOrDefault("minRange") ?? 0L) is double or long => new FlightCommand.WarpTo(
                target,
                Convert.ToDouble(keywords?.GetValueOrDefault("minRange") ?? 0L)
            ),
            ("UpdateStateRequest", _) => new FlightCommand.RefreshState(),
            ("CmdGotoDirection", [double x, double y, double z]) => new FlightCommand.Heading(x, y, z),
            ("CmdSteerDirection", [double x, double y, double z]) when keywords is null or { Count: 0 } => new FlightCommand.Heading(
                x,
                y,
                z
            ),
            // Build 3662168 positional controls send three absolute solar-system coordinates.
            ("CmdGotoPoint", [var x, var y, var z]) when keywords is null or { Count: 0 } => ReadPoint(x, y, z),
            ("CmdFollowBall" or "CmdOrbit", [long target, var distance]) when distance is double or long => new FlightCommand.Follow(
                target,
                Convert.ToDouble(distance),
                method == "CmdOrbit"
            ),
            ("CmdSetSpeedFraction", [var speed]) when speed is double or long => new FlightCommand.Speed(Convert.ToDouble(speed)),
            ("CmdStop", _) => new FlightCommand.Stop(),
            ("CmdDock", [long station, long ship]) => new FlightCommand.Dock(station, ship),
            _ => null,
        };
    }

    private static FlightCommand.GoToPoint? ReadPoint(object? x, object? y, object? z)
    {
        try
        {
            return new(new(BlueRead.Number(x), BlueRead.Number(y), BlueRead.Number(z)));
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}
