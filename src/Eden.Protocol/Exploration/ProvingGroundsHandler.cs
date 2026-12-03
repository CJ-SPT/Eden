using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

[Injectable]
internal sealed class ProvingGroundsHandler(IProvingGrounds proving, ISystemObjects systems, TimeProvider clock) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "pvpFilamentMgr")
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 })
        {
            return Fail(new(ProvingError.Unknown));
        }

        try
        {
            return method switch
            {
                "GetAllEvents" when args.Length == 0 => new ProvingEventsReply(proving.Events()),
                "GetActiveEvents" when args.Length == 0 => new ProvingEventsReply(proving.Events().Where(e => e.IsOpen(Now)).ToArray()),
                "GetMostRecentEvent" when args.Length == 0 => MostRecent(),
                "GetNextEventDate" when args.Length == 0 => NextDate(),
                "GetLeaderboard" or "GetCharacterStatistics" => Standings(context, method, args),
                "JoinPVPQueue" or "LeavePVPQueue" => Queue(context, method, args),
                "AbyssalPVPEndGateActivation" => Exit(context, args),
                "GetAllEvents" or "GetActiveEvents" or "GetMostRecentEvent" or "GetNextEventDate" => Fail(new(ProvingError.Unknown)),
                _ => PilotCallResult.Unsupported,
            };
        }
        catch (ProvingRejection error)
        {
            return Fail(error);
        }
        catch (InvalidDataException)
        {
            return method == "AbyssalPVPEndGateActivation"
                ? new PilotCallResult.NamedFailure("DeniedTargetAttemptFailed", new ProvingEmptyFields())
                : Fail(new(ProvingError.Unknown));
        }
    }

    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    internal bool Adopt(PilotCallContext context)
    {
        if (!context.Selected)
        {
            return false;
        }
        if (proving.TakeRejection(context.Pilot.PilotId) is { } error)
        {
            context.Notifications.Add(new ProvingQueueFailed(error));
        }
        if (
            context.Flight.TakeProvingArrival() is not { } arrival
            || context.Pilot.ShipId != arrival.Pilot.ShipId
            || context.Pilot.SystemId == arrival.Pilot.SystemId
        )
        {
            return false;
        }
        var destination = arrival.Pilot;
        Relocate(context, destination);
        if (arrival.Consumed is { } consumed)
        {
            InventoryChangesWire.NotifyItemChange(context, consumed, beforeFlight: true);
        }
        if (ProvingRules.IsArenaSystem(destination.SystemId))
        {
            context.NotificationsBeforeFlight.Add(new ProvingMatchFound());
            NotifyEntry(context, arrival.Arena);
        }
        else
        {
            context.Notifications.Add(new ProvingFinished(arrival.Arena.Id));
        }
        return true;
    }

    internal bool Advance(PilotCallContext context)
    {
        if (proving.Read(context.Pilot.SystemId, context.Pilot.PilotId) is null)
        {
            return false;
        }
        context.Flight.RefreshAbyssal(proving.Objects(context.Pilot.SystemId));
        return true;
    }

    internal static void NotifyEntry(PilotCallContext context, ProvingArena arena)
    {
        context.Notifications.Add(new ProvingLocationEntered(arena.Id));
        if (!arena.Resolved)
        {
            context.Notifications.Add(new ProvingDeadline(arena.Deadline));
        }
    }

    private PilotCallResult Queue(PilotCallContext context, string method, object?[] args)
    {
        var values = BlueRead.Tuple(args, 2);
        long item = BlueRead.PositiveInteger(values[0]);
        int type = ReadId(values[1]);
        if (method == "LeavePVPQueue")
        {
            proving.Leave(context.Pilot.PilotId, item, type);
            return PilotCallResult.None;
        }
        var flight = context.Flight;
        long pilot = context.Pilot.PilotId;
        if (context.Pilot.Position is null)
        {
            throw new ProvingRejection(ProvingError.Docked, pilot);
        }
        if (flight.InWarp || flight.PreparingWarp)
        {
            throw new ProvingRejection(ProvingError.Warping, pilot);
        }
        if (flight.Cloaked)
        {
            throw new ProvingRejection(ProvingError.Cloaked, pilot);
        }
        if (flight.SelfDestructTime is not null)
        {
            throw new ProvingRejection(ProvingError.SelfDestruct, pilot);
        }
        if (!flight.CanUseSelfModules || flight.MicroJumpSpooling || flight.CapitalModuleActive)
        {
            throw new ProvingRejection(ProvingError.SessionChange, pilot);
        }
        flight.Checkpoint();
        proving.Join(pilot, context.Pilot.ShipId, item, type);
        SafeLogoffHandler.Cancel(context, SafeLogoffBlocker.Launching);
        return 0L;
    }

    private PilotCallResult Exit(PilotCallContext context, object?[] args)
    {
        long gate = BlueRead.PositiveInteger(BlueRead.Tuple(args, 1)[0]);
        context.Flight.Checkpoint();
        var arena =
            proving.Read(context.Pilot.SystemId, context.Pilot.PilotId)
            ?? throw new InvalidDataException("No active Proving Grounds match.");
        var destination = proving.Exit(context.Pilot.PilotId, context.Pilot.ShipId, context.Pilot.SystemId, gate);
        Relocate(context, destination);
        context.Notifications.Add(new ProvingFinished(arena.Id));
        return PilotCallResult.None;
    }

    private void Relocate(PilotCallContext context, DockedPilot destination)
    {
        context.Flight.RelocateAbyssal(
            destination,
            ProvingRules.IsArenaSystem(destination.SystemId) ? proving.Objects(destination.SystemId) : systems.Load(destination.SystemId)
        );
        context.ReleaseLocationReferences();
        context.Roster = context.Roster.Select(pilot => pilot.PilotId == destination.PilotId ? destination : pilot).ToArray();
    }

    private PilotCallResult MostRecent()
    {
        long now = Now;
        var recent = proving.Events().LastOrDefault(e => !e.Qa && e.ClosesAt <= now);
        return recent is null ? PilotCallResult.None : new ProvingEventReply(recent);
    }

    private PilotCallResult NextDate()
    {
        long now = Now;
        var next = proving.Events().FirstOrDefault(e => !e.Qa && e.OpensAt > now);
        return next is null ? PilotCallResult.None : ProvingEventReply.Date(next.Starts);
    }

    private PilotCallResult Standings(PilotCallContext context, string method, object?[] args)
    {
        var values = BlueRead.Tuple(args, 2);
        int match = ReadId(values[0]);
        int schedule = ReadId(values[1]);
        if (!proving.Events().Any(e => e.Format.Id == match && e.ScheduleId == schedule))
        {
            return Fail(new(ProvingError.Closed));
        }
        var standings = proving.Standings(match, schedule);
        var own = standings.SingleOrDefault(row => row.PilotId == context.Pilot.PilotId);
        if (method == "GetCharacterStatistics")
        {
            context.Notifications.Add(new ProvingStatistics(match, schedule, own ?? new(context.Pilot.PilotId, 0, 0, 0, 0)));
        }
        else
        {
            var leaders = standings.Take(ProvingRules.RankedPrizes);
            context.Notifications.Add(
                new ProvingLeaderboard(
                    match,
                    schedule,
                    own is { Rank: > ProvingRules.RankedPrizes } ? [.. leaders, own] : leaders.ToArray()
                )
            );
        }
        return PilotCallResult.None;
    }

    private static int ReadId(object? value)
    {
        long id = BlueRead.PositiveInteger(value);
        return id <= int.MaxValue ? (int)id : throw new InvalidDataException("Invalid event or type identity.");
    }

    private static PilotCallResult Fail(ProvingRejection error) =>
        new PilotCallResult.NamedFailure("PVPJumpError", new ProvingErrors(error));
}
