using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

[Injectable]
internal sealed partial class DungeonEditorHandler(
    IDungeonEditorCatalog catalog,
    IDungeonPlaytest? playtest = null,
    ISystemObjects? systems = null,
    PilotUpdateCoordinator? updates = null
) : ISelectedPilotCallHandler
{
    internal const string BoundService = "@keeper";

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service is not ("keeper" or BoundService))
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            return (service, method) switch
            {
                ("keeper", "GetLevelEditor") => LevelEditor(context, args, keywords),
                ("keeper", "MachoResolveObject") => Resolve(context, args, keywords),
                ("keeper", "MachoBindObject") => Bind(context, args, keywords),
                (BoundService, _) => EditorCall(context, method, args, keywords),
                _ => PilotCallResult.Unsupported,
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static DungeonEditorMoniker LevelEditor(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords)
    {
        EnsureContent(context);
        RequireNoArguments(args, keywords);
        return new(context.AccountId);
    }

    private static long Resolve(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords)
    {
        EnsureContent(context);
        if (args is not [long account] || account != context.AccountId || keywords is { Count: > 0 })
        {
            throw new InvalidDataException("Resolve the dungeon editor for your account.");
        }
        return PilotLogin.NodeId;
    }

    private PilotCallResult Bind(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords)
    {
        EnsureContent(context);
        if (args is not [long account, var firstCall] || account != context.AccountId || keywords is { Count: > 0 })
        {
            throw new InvalidDataException("Bind the dungeon editor for your account.");
        }
        var first = firstCall switch
        {
            null => PilotCallResult.None,
            object?[] and [var method, object?[] arguments, null] => EditorCall(context, BlueRead.Text(method), arguments, null),
            object?[] and [var method, object?[] arguments, Dictionary<string, object?> named] => EditorCall(
                context,
                BlueRead.Text(method),
                arguments,
                named
            ),
            _ => throw new InvalidDataException("Supply a valid first dungeon editor call."),
        };
        return first is PilotCallResult.Success success ? new BoundPilotReply(context.Reference(BoundService), success.Reply) : first;
    }

    private PilotCallResult EditorCall(PilotCallContext context, string method, object?[] args, Dictionary<string, object?>? keywords)
    {
        EnsureContent(context);
        if (method == "EditDungeon")
        {
            return Edit(context, args, keywords);
        }
        if (method == "GotoRoom")
        {
            return GoTo(context, args, keywords);
        }
        if (method == "PlayDungeon")
        {
            return PlayDungeon(context, args, keywords);
        }
        switch (method)
        {
            case "Bind":
                RequireNoArguments(args, keywords);
                return PilotCallResult.None;
            case "GetCurrentlyEditedRoomID":
                RequireNoArguments(args, keywords);
                return context.DungeonEditor is { } selection ? (PilotCallResult)selection.Room.Id : PilotCallResult.None;
            case "Reset":
                RequireNoArguments(args, keywords);
                AdvancePlaytest(context, reset: true);
                context.DungeonEditor = null;
                return PilotCallResult.None;
            default:
                return PilotCallResult.Unsupported;
        }
    }

    private PilotCallResult Edit(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords)
    {
        if (args is not [long dungeon] || dungeon is <= 0 or > int.MaxValue)
        {
            throw new InvalidDataException("Choose an installed dungeon.");
        }
        int? roomId = keywords switch
        {
            null or { Count: 0 } => null,
            { Count: 1 } when keywords.TryGetValue("roomID", out var room) => room is null ? null : PositiveRoom(room),
            _ => throw new InvalidDataException("Choose a room using the roomID keyword."),
        };
        return SelectRoom(context, (int)dungeon, roomId);
    }

    private PilotCallResult GoTo(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords)
    {
        if (args is not [var room] || keywords is { Count: > 0 } || context.DungeonEditor is not { } selection)
        {
            throw new InvalidDataException("Open an installed dungeon before moving to one of its rooms.");
        }
        return SelectRoom(context, selection.DungeonId, PositiveRoom(room));
    }

    private PilotCallResult SelectRoom(PilotCallContext context, int dungeonId, int? roomId)
    {
        var room = catalog.PreviewRooms(dungeonId).FirstOrDefault(room => roomId is null || room.Id == roomId);
        if (room is null)
        {
            throw new InvalidDataException("That room does not belong to the installed dungeon.");
        }
        var selection = new DungeonEditorPosition(dungeonId, room);
        if (context.DungeonEditor != selection)
        {
            context.DungeonEditor = selection;
            context.Notifications.Add(new DungeonEditorRoomSelected(selection));
        }
        return PilotCallResult.None;
    }

    private static void EnsureContent(PilotCallContext context)
    {
        if ((context.Roles & (long)PilotRole.Content) == 0)
        {
            throw new InvalidDataException("Dungeon editor access requires the content role.");
        }
    }

    private static int PositiveRoom(object? value) =>
        value is long and > 0 and <= int.MaxValue and var room
            ? (int)room
            : throw new InvalidDataException("Choose a positive dungeon room ID.");

    private static void RequireNoArguments(object?[] args, Dictionary<string, object?>? keywords)
    {
        if (args.Length != 0 || keywords is { Count: > 0 })
        {
            throw new InvalidDataException("This dungeon editor call does not accept arguments.");
        }
    }
}

internal sealed record DungeonEditorPosition(int DungeonId, DungeonEditorRoom Room);

internal sealed record DungeonEditorMoniker(long AccountId) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "carbon.common.script.net.moniker.Moniker",
            new object?[]
            {
                "keeper",
                PilotLogin.NodeId,
                AccountId,
                new Dictionary<string, object?> { ["userid"] = AccountId },
            }
        );
}

internal sealed record DungeonEditorRoomSelected(DungeonEditorPosition Selection) : PilotNotification("OnDungeonEdit")
{
    public override object?[] Arguments =>
        [
            Selection.DungeonId,
            Selection.Room.Id,
            new object?[] { Selection.Room.Origin.X, Selection.Room.Origin.Y, Selection.Room.Origin.Z },
        ];
}
