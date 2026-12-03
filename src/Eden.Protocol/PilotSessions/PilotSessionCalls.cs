using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Docking;
using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Operations;
using Eden.Protocol.Flight;
using Eden.Protocol.Serialization;
using Eden.Protocol.Skills;
using Eden.Protocol.Targeting;
using static Eden.Protocol.PilotSessions.PilotSessionWire;

namespace Eden.Protocol.PilotSessions;

internal sealed class PilotSessionCalls(
    PilotCallContext context,
    PilotSessionOutput output,
    PilotCallRouter router,
    PilotUpdateCoordinator updates,
    SkillHandler skills,
    TimeProvider clock,
    Action<string> report,
    long accountId,
    long clientId,
    IPilotOperationScope? operations = null,
    SessionDiagnostics? diagnostics = null,
    ICapsuleerHandoff? handoff = null,
    ICapsuleerPresentation? presentation = null,
    ExpertSystemHandler? expertSystems = null,
    SafeLogoffHandler? safeLogoff = null,
    ShipSelfDestructHandler? selfDestruct = null,
    Eden.Protocol.Exploration.DungeonEditorHandler? dungeonEditor = null,
    Eden.Protocol.Exploration.AbyssalPlaytestHandler? abyssalPlaytest = null
)
{
    private bool _initialStateSent;
    private readonly PilotClientCalls _clientCalls = new();

    public async Task ProcessAsync(object? incoming, long? received = null, long? countdownReceivedAt = null)
    {
        var packet = IncomingMachoPacket.Read(incoming);
        PilotClientCalls.Pending? resumed = null;
        object? answer = null;
        if (_clientCalls.TryTake(packet, out resumed, out answer))
        {
            packet = resumed!.Request;
        }
        if (packet.Name == PacketNamespace + "PingReq")
        {
            await output.WriteAsync(packet.Ping(clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()));
            return;
        }

        if (packet.Name != PacketNamespace + "CallReq")
        {
            if (packet.Name == PacketNamespace + "Notification" && packet.ReleasedReferences() is { } references)
            {
                updates.ReleaseStarbaseFuelReferences(context, references);
            }
            report($"Received {packet.Name}.");
            return;
        }

        byte[] data = packet.CallBytes();
        PilotCallRequest call;
        try
        {
            call = PilotCallRequest.Read(data);
        }
        catch (InvalidDataException error)
        {
            (diagnostics?.Warning ?? report)($"Invalid service call: {error.Message}");
            await output.WriteAsync(packet.InvalidArguments());
            return;
        }
        var destination = packet.Destination();
        string service = router.ResolveService(context, destination, call.ObjectId);
        string method = call.Method;
        using var operation = operations?.Begin();
        using var systemContext = context.Selected ? context.Flight.UseSystem() : null;
        string description = DescribeCall(service, method, call.Arguments);
        report($"Call {description}.");
        using var performance = SessionPerformance.Begin($"call {description}", diagnostics?.Trace ?? report);
        using var latency = new SessionLatency(
            $"call {description}",
            diagnostics?.Warning ?? report,
            diagnostics?.Trace ?? report,
            received
        );
        // Trusted plugin code runs outside the world owner but inside the call's accounting.
        PilotCallResult? modResult =
            service == "edenMods" ? router.Call(context, service, method, call.Arguments, report, call.Keywords) : null;
        bool selected = context.Selected;
        DockedPilot? previous = context.ActiveFlight?.Pilot;
        long? previousControl = context.ControlledStructureId;
        PilotCallResult result = PilotCallResult.None;
        void Dispatch()
        {
            bool arriving = updates.AdoptConduit(context) || context.Selected && abyssalPlaytest?.Advance(context) == true;
            using var arrivalContext = arriving ? context.Flight.UseSystem() : null;
            if (arriving)
            {
                service = router.ResolveService(context, destination, call.ObjectId);
            }
            expertSystems?.Advance(context);
            using (SessionLatency.Measure(SessionLatencyPhase.TrafficRefresh))
            {
                presentation?.Refresh();
            }
            bool selfDestructed;
            using (SessionLatency.Measure(SessionLatencyPhase.PendingDamage))
            {
                updates.ApplyPlayerDamage(context);
                selfDestructed = selfDestruct?.Advance(context, countdownReceivedAt) == true;
                if (selfDestructed)
                {
                    updates.ApplyPlayerDamage(context);
                }
            }
            using (SessionLatency.Measure(SessionLatencyPhase.Handler))
            using (SessionPerformance.Begin("dispatch", diagnostics?.Trace ?? report))
            {
                result =
                    selfDestructed ? new PilotCallResult.Failure("The ship completed self-destruct before this request could run.")
                    : resumed is not null && context.Selected && abyssalPlaytest?.IsPlaying(context) == true
                        ? new PilotCallResult.Failure("Leave the Abyssal playtest before confirming the action.")
                    : resumed is not null
                        ? context.Selected && context.Pilot.PilotId == resumed.PilotId ? resumed.Dialog.Complete(answer)
                            : new PilotCallResult.Failure("The agent dialog belongs to a previous pilot session.")
                    : modResult ?? router.Call(context, service, method, call.Arguments, report, call.Keywords);
            }
            if (!selected && context.Selected)
            {
                using var entryLatency = SessionLatency.Measure(SessionLatencyPhase.Entry);
                using var entering = SessionPerformance.Begin("enter", diagnostics?.Trace ?? report);
                expertSystems?.Enter(context);
                if (dungeonEditor?.AdvancePlaytest(context) != true && abyssalPlaytest?.Advance(context, checkSavedPosition: true) != true)
                {
                    updates.Enter(context);
                }
            }
            using var currentLocation = context.Selected ? context.Flight.UseSystem() : null;
            using (SessionLatency.Measure(SessionLatencyPhase.Updates))
            using (SessionPerformance.Begin("updates", diagnostics?.Trace ?? report))
            {
                updates.Advance(context);
            }
            safeLogoff?.Observe(context);
            using (SessionLatency.Measure(SessionLatencyPhase.TrafficRefresh))
            {
                presentation?.Refresh();
            }
        }
        if (handoff is not null && context.Selected)
        {
            await handoff.SynchronizeAsync(context.Pilot.SystemId, Dispatch);
        }
        else
        {
            Dispatch();
        }
        using var outputLatency = SessionLatency.Measure(SessionLatencyPhase.Output);
        using var outputPerformance = SessionPerformance.Begin("output", diagnostics?.Trace ?? report);
        // A timer-driven loss can happen while rejecting an unrelated RPC.
        // Its durable capsule transition still has to reach the client.
        if (previous is not null && !context.Selected)
        {
            if (result is not PilotCallResult.Success { Reply: CharacterLogoffReply })
            {
                await output.WriteAsync(
                    new PilotSessionChange(accountId, clientId, null, previous, PreviousControlledStructureId: previousControl).ToBlue()
                );
            }
            (diagnostics?.Information ?? report)(
                $"Logged off pilot {previous.PilotId}; returned account {accountId} to character selection."
            );
        }
        else if (
            previous is not null
            && (
                previous.LocationId != context.Pilot.LocationId
                || previousControl != context.ControlledStructureId
                || previous.ShipId != context.Pilot.ShipId
                || previous.CorpId != context.Pilot.CorpId
                || previous.Identity.AllianceId != context.Pilot.Identity.AllianceId
                || previous.Identity.WarFaction != context.Pilot.Identity.WarFaction
                || previous.Identity.Fleet != context.Pilot.Identity.Fleet
                || previous.Identity.CorporationRoles != context.Pilot.Identity.CorporationRoles
                || previous.Identity.CorporationAccess != context.Pilot.Identity.CorporationAccess
                || previous.Identity.CorporationAccountKey != context.Pilot.Identity.CorporationAccountKey
            )
        )
        {
            await output.AnnounceTransitionAsync(previous, previousControl);
        }
        if (result is PilotCallResult.Failure validationError)
        {
            // The in-game client presents CustomNotify through its text overlay.
            // Character selection and explicit information prompts use CustomInfo.
            result =
                !selected || validationError.ShowInformationDialog
                    ? new PilotCallResult.NamedFailure("CustomInfo", new InformationErrorValues(validationError.Message))
                    : new PilotCallResult.NamedFailure("CustomNotify", new NotificationErrorValues(validationError.Message));
        }
        if (result is PilotCallResult.NamedFailure or PilotCallResult.NativeFailure)
        {
            // ErrorResponse params are original command, code and payload. Code 2 wraps an
            // exception stream. Named errors retain their client-specific handling,
            // including inventory's smaller-quantity retry for cargo capacity.
            await output.WriteAsync(
                result is PilotCallResult.NamedFailure userError
                    ? packet.UserError(userError)
                    : packet.NativeError((PilotCallResult.NativeFailure)result)
            );
            latency.ReplyWritten();
            await output.FlushFlightUpdatesAsync();
            await output.FlushNotificationsAsync();
            return;
        }
        if (result is PilotCallResult.UnsupportedCall)
        {
            await output.WriteAsync(packet.UnsupportedCall(description));
            latency.ReplyWritten();
            await output.FlushFlightUpdatesAsync();
            await output.FlushNotificationsAsync();
            return;
        }
        if (!selected && context.Selected)
        {
            var pilot = context.Pilot;
            skills.Advance(context);
            await output.WriteAsync(new PilotSessionChange(accountId, clientId, pilot).ToBlue());
            (diagnostics?.Information ?? report)(
                $"Accepted selection of {pilot.Name} ({pilot.PilotId}) at {pilot.LocationId} in ship {pilot.ShipId}."
            );
        }

        if (result is PilotCallResult.ClientCall clientCall)
        {
            await output.WriteAsync(_clientCalls.Begin(packet, clientCall.Dialog, accountId, clientId, context.Pilot.PilotId));
            await output.FlushFlightUpdatesAsync();
            await output.FlushNotificationsAsync();
            return;
        }
        var reply = ((PilotCallResult.Success)result).Reply;
        if (reply is TargetLockReply { Completion: { } completion })
        {
            output.DeferTargetLockReply(packet, completion);
        }
        else
        {
            if (reply is CharacterLogoffReply { GraphStop: { } graphStop })
            {
                await output.SendNotificationAsync(graphStop);
            }
            await output.FlushControlPrimesAsync();
            await output.WriteCallReplyAsync(packet, reply);
            latency.ReplyWritten();
            safeLogoff?.AdvanceAfterCall(context);
        }
        if (
            service == "beyonce"
            && method == "MachoBindObject"
            && call.IsBindingWithoutCall
            && (context.Pilot.Position is not null || context.Pilot.InStructure)
        )
        {
            if (handoff is not null)
            {
                await handoff.SynchronizeAsync(
                    context.Pilot.SystemId,
                    () =>
                    {
                        using (SessionLatency.Measure(SessionLatencyPhase.TrafficRefresh))
                        {
                            presentation?.Refresh();
                        }
                        context.Flight.Snapshot();
                    }
                );
            }
            else
            {
                context.Flight.Snapshot();
            }
        }
        await output.FlushFlightUpdatesAsync();
        await output.FlushNotificationsAsync();
        if (!_initialStateSent && service == "machoNet" && method == "GetServiceInfo")
        {
            _initialStateSent = true;
            await output.WriteAsync(InitialState(accountId, clientId, context.Roles, context.LanguageId));
        }
    }

    internal static string DescribeCall(string service, string method, object? arguments)
    {
        return
            method == "MachoBindObject"
            && arguments is object?[] { Length: 2 } args
            && args[1] is object?[] { Length: >= 2 } embedded
            && embedded[0] is string or byte[]
            ? $"{service}.{method} ({BlueMarshal.Text(embedded[0])})"
            : $"{service}.{method}";
    }
}
