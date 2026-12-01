using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Flight;

[Injectable]
internal sealed class TravelFilamentHandler(IPilotTravelFilaments travel, ISystemObjects systems) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        bool deployment = (service, method) == ("randomJumpMgr", "ActivateRandomJumpFilament");
        bool jump =
            (service, method) == ("beyonce", "CallComponentFromClient")
            && args.Length >= 2
            && args[1] is string or byte[]
            && BlueRead.Text(args[1]) == "filamentSpoolup";
        if (!deployment && !jump)
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 })
        {
            return Fail(new(TravelFilamentError.Unknown));
        }
        if (jump)
        {
            return args is [long traceId, _, string or byte[]] && traceId > 0 && BlueRead.Text(args[2]) == "JumpThroughRandomFilamentGate"
                ? Jump(context, traceId, null)
                : Fail(new(TravelFilamentError.Unknown));
        }
        if (args is not [long item] || item <= 0)
        {
            return Fail(new(TravelFilamentError.KeyNotFound));
        }
        try
        {
            Prepare(context);
            var deployed = travel.Deploy(context.Pilot.PilotId, context.Pilot.ShipId, item);
            SafeLogoffHandler.Cancel(context, SafeLogoffBlocker.Launching);
            InventoryChangesWire.NotifyItemChange(context, deployed.Consumed, beforeFlight: true);
            Advance(context);
            return PilotCallResult.None;
        }
        catch (TravelFilamentException error)
        {
            return Fail(error);
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    internal void Advance(PilotCallContext context)
    {
        if (context.Pilot.Position is not null)
        {
            context.Flight.RefreshTravelFilaments(travel.Traces(context.Pilot.SystemId));
        }
    }

    internal bool AdoptPassenger(PilotCallContext context)
    {
        if (!context.Selected || context.Flight.TakeFilamentArrival() is not { } arrival)
        {
            return false;
        }
        Relocate(context, arrival);
        return true;
    }

    private PilotCallResult Jump(PilotCallContext context, long traceId, IReadOnlySet<long>? confirmed)
    {
        try
        {
            Prepare(context);
            var result = travel.Jump(context.Pilot.PilotId, context.Pilot.ShipId, traceId, confirmed);
            if (result.Arrival is { } arrival)
            {
                Relocate(context, arrival);
                return PilotCallResult.None;
            }
            return new PilotCallResult.ClientCall(
                new ConfirmFilamentJump(
                    result.LeftBehind.Values.ToArray(),
                    answer => answer is true ? Jump(context, traceId, result.LeftBehind.Keys.ToHashSet()) : PilotCallResult.None
                )
            );
        }
        catch (TravelFilamentException error)
        {
            return Fail(error);
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private static void Prepare(PilotCallContext context)
    {
        var flight = context.Flight;
        long pilot = context.Pilot.PilotId;
        if (context.Pilot.Position is null)
        {
            throw new TravelFilamentException(TravelFilamentError.Docked, pilot);
        }
        if (flight.InWarp || flight.PreparingWarp)
        {
            throw new TravelFilamentException(TravelFilamentError.InWarp, pilot);
        }
        if (flight.Cloaked)
        {
            throw new TravelFilamentException(TravelFilamentError.Cloaked, pilot);
        }
        if (flight.HasUndockProtection)
        {
            throw new TravelFilamentException(TravelFilamentError.Invulnerable, pilot);
        }
        if (flight.SelfDestructTime is not null)
        {
            throw new TravelFilamentException(TravelFilamentError.SelfDestructing, pilot);
        }
        if (!flight.CanUseSelfModules || flight.MicroJumpSpooling || flight.CapitalModuleActive)
        {
            throw new TravelFilamentException(TravelFilamentError.SessionChange, pilot);
        }
        flight.Checkpoint();
    }

    private void Relocate(PilotCallContext context, TravelFilamentArrival arrival)
    {
        context.Flight.Relocate(arrival.Pilot, systems.Load(arrival.Pilot.SystemId));
        context.ReleaseLocationReferences();
        context.Roster = context.Roster.Select(pilot => pilot.PilotId == arrival.Pilot.PilotId ? arrival.Pilot : pilot).ToArray();
        InventoryChangesWire.NotifyItemChange(context, arrival.ShipChange);
    }

    private static PilotCallResult Fail(TravelFilamentException error) =>
        new PilotCallResult.NamedFailure("RandomJumpError", new FilamentErrorValues(error.Error, error.Arguments));

    private sealed record FilamentErrorValues(TravelFilamentError Error, IReadOnlyList<object> Arguments) : BlueModel
    {
        public override object ToBlue() =>
            new Dictionary<string, object?> { ["errors"] = new List<object?> { new object?[] { (int)Error, Arguments.ToArray() } } };
    }

    private sealed record ConfirmFilamentJump(string[] LeftBehind, Func<object?, PilotCallResult> Resolve) : PilotClientDialog
    {
        internal override string Method => "YesNo";

        public override object ToBlue() =>
            new object?[]
            {
                1,
                Method,
                new object?[]
                {
                    "Jump through trace",
                    $"These fleet members cannot jump: {string.Join(", ", LeftBehind)}. Jump anyway?",
                    0L,
                    null,
                    null,
                },
                BlueEmpty.Dictionary,
            };

        internal override PilotCallResult Complete(object? answer) => Resolve(answer);
    }
}
