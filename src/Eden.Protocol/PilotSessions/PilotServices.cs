using System.Diagnostics;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Tournaments;
using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Operations;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Chat;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.Skills;
using Eden.Protocol.Trading;

namespace Eden.Protocol.PilotSessions;

[Injectable(InjectionType.Scoped)]
internal sealed class PilotServices(
    IPilotLookup pilots,
    PilotCallRouter router,
    TimeProvider clock,
    FlightSessionFactory flights,
    PilotUpdateCoordinator updates,
    SkillHandler skills,
    IAsteroidField asteroids,
    ILoginIdentity identity,
    StationGuestHandler guests,
    Eden.Protocol.Exploration.CombatAnomalyHandler anomalies,
    PlayerTradeHandler trades,
    IPilotOperationScope? operations = null,
    ChatHandler? chat = null,
    SessionDiagnostics? diagnostics = null,
    ICapsuleerHandoff? handoff = null,
    ICapsuleerPresentation? presentation = null,
    Eden.Modding.IModSessionEvents? modEvents = null,
    Eden.Protocol.Mining.AutoMiningHandler? autoMining = null,
    Eden.Protocol.Exploration.AbyssalHandler? abyss = null,
    Eden.Protocol.Exploration.WormholeEnvironmentHandler? environments = null,
    SessionFrameMonitor? frames = null,
    Eden.Gameplay.FactionWarfare.IFactionWarzones? warzones = null,
    ExpertSystemHandler? expertSystems = null,
    Eden.Protocol.Exploration.IncursionAgencyMonitor? incursionAgency = null,
    SafeLogoffHandler? safeLogoff = null,
    ShipSelfDestructHandler? selfDestruct = null,
    Eden.Protocol.Exploration.ProvingGroundsHandler? proving = null,
    Eden.Gameplay.Structures.IStructureContacts? structures = null,
    Eden.Gameplay.Structures.StarbaseOptions? starbases = null,
    TournamentHostOptions? tournament = null,
    MissionDialogStyleSession? missionDialogStyle = null,
    Eden.Protocol.Exploration.VoidSpaceHandler? voidSpace = null,
    Eden.Protocol.Exploration.DungeonEditorHandler? dungeonEditor = null,
    Eden.Protocol.Exploration.AbyssalPlaytestHandler? abyssalPlaytest = null,
    FittingOperations? stabilityFitting = null
) : IPilotSession
{
    public async Task RunAsync(
        Func<Task<object?>> read,
        Func<object?, Task> write,
        Action<string> report,
        long accountId,
        long clientId,
        SignedSettings signedSettings,
        CancellationToken cancellationToken,
        string languageId = SessionLanguage.DefaultId
    )
    {
        long sessionStartedAt = clock.GetTimestamp();
        // Release station presence even when a read, write or cancellation ends
        // the session before the connection's dependency scope is disposed.
        using var stationPresence = guests;
        using var tradePresence = trades;
        using var chatPresence = chat;
        using var context = CreateContext();
        using var modSession = new Eden.Protocol.Modding.ModSessionObserver(context, modEvents, operations);

        PilotCallContext CreateContext()
        {
            using var operation = operations?.Begin();
            return new(accountId, pilots.ReadAccount(accountId), pilots.ListPilots(accountId), flights.Create, clientId, signedSettings)
            {
                Roles = PilotRoleWire.Advertise(identity.ReadRoles(accountId), tournament?.IsReferee(accountId) == true),
                StartedTimestamp = sessionStartedAt,
                LanguageId = languageId,
            };
        }

        PilotSessionOutput output = new(context, accountId, clientId, write, report, diagnostics);
        PilotSessionCalls calls = new(
            context,
            output,
            router,
            updates,
            skills,
            clock,
            report,
            accountId,
            clientId,
            operations,
            diagnostics,
            handoff,
            presentation,
            expertSystems,
            safeLogoff,
            selfDestruct,
            dungeonEditor,
            abyssalPlaytest
        );
        PilotSessionTick tick = new(
            clock,
            updates,
            skills,
            asteroids,
            operations,
            diagnostics,
            anomalies,
            handoff,
            presentation,
            structures: starbases?.Enabled == true ? structures : null,
            autoMining: autoMining,
            abyss: abyss,
            environments: environments,
            warzoneUpdates: warzones is null ? null : new Eden.Protocol.FactionWarfare.FactionWarzoneUpdates(warzones),
            expertSystems: expertSystems,
            incursionAgency: incursionAgency,
            safeLogoff: safeLogoff,
            pilots: pilots,
            selfDestruct: selfDestruct,
            proving: proving,
            voidSpace: voidSpace,
            dungeonEditor: dungeonEditor,
            abyssalPlaytest: abyssalPlaytest,
            stabilityFitting: stabilityFitting
        );
        long? CountdownDeadline() => context.SafeLogoff?.Deadline ?? context.ActiveFlight?.SelfDestructTime;

        async Task<(object? Packet, long Received, long? CountdownReceivedAt)> ReadArrivalAsync()
        {
            var packet = await read();
            long received = Stopwatch.GetTimestamp();
            long? countdownReceivedAt = CountdownDeadline() is null ? null : clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
            return (packet, received, countdownReceivedAt);
        }
        // A rental keeps an otherwise idle pilot's session asleep until its deadline.
        async Task WaitForExpertSystemExpiryAsync(Task incoming)
        {
            while (expertSystems is not null && !incoming.IsCompleted && context.NextExpertSystemExpiry is long deadline)
            {
                long remaining = deadline - clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
                if (remaining > 0)
                {
                    using var stopWait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    // Split long waits within the timer's supported range.
                    var delay = TimeSpan.FromTicks(Math.Clamp(remaining, TimeSpan.TicksPerMillisecond, TimeSpan.FromDays(30).Ticks));
                    var deadlineWait = Task.Delay(delay, clock, stopWait.Token);
                    if (await Task.WhenAny(incoming, deadlineWait) == incoming)
                    {
                        await stopWait.CancelAsync();
                        return;
                    }
                    await deadlineWait;
                    if (deadline > clock.GetUtcNow().UtcDateTime.ToFileTimeUtc())
                    {
                        continue;
                    }
                }

                await tick.AdvanceAsync(context, output, report, accountId, clientId);
                modSession.Observe();
            }
        }

        Task? checkpoint = null;
        SessionTickSchedule? schedule = null;
        Task WaitForPacketOrDialogStyle(Task incoming) =>
            missionDialogStyle is null ? incoming : Task.WhenAny(incoming, missionDialogStyle.Changed);

        async Task NotifyDialogStyleAsync()
        {
            if (missionDialogStyle?.Changed.IsCompleted == true && missionDialogStyle.Refresh() is { } update)
            {
                await output.SendNotificationAsync(update);
            }
        }

        async Task AdvanceFrameAsync(SessionTickSchedule frameSchedule)
        {
            bool measure = frames is not null && context.Selected;
            long started = measure ? clock.GetTimestamp() : 0;
            var startDelay = measure ? frameSchedule.StartDelay(started) : TimeSpan.Zero;
            await tick.AdvanceAsync(context, output, report, accountId, clientId);
            modSession.Observe();
            var elapsed = measure ? clock.GetElapsedTime(started) : TimeSpan.Zero;
            frameSchedule.Complete();
            if (measure)
            {
                frames!.Record(elapsed, startDelay);
            }
            checkpoint = null;
        }
        try
        {
            while (true)
            {
                var incoming = ReadArrivalAsync();
                Task ready = WaitForPacketOrDialogStyle(incoming);
                bool advanceAfterCall = false;
                // Account rewards can change while the native character selector is open.
                bool ticking;
                while (
                    ticking =
                        updates.IsAccountMonitoring
                        || (
                            context.ActiveFlight is { } flight
                            && (
                                flight.Moving
                                || flight.InBallpark
                                || flight.SelfDestructTime is not null
                                || flight.Pilot.SystemId == Eden.Gameplay.Exploration.DungeonPlaytestRules.SystemId
                                || abyssalPlaytest?.IsPlaying(context) == true
                                || context.SafeLogoff is not null
                                || context.NextSkillCompletion.HasValue
                                || updates.IsMonitoring
                            )
                        )
                )
                {
                    schedule ??= new SessionTickSchedule(clock);
                    schedule.ResumeMeasurement();
                    checkpoint ??= Task.Delay(schedule.Remaining, clock, cancellationToken);
                    await Task.WhenAny(ready, checkpoint);
                    if (CountdownDeadline() is not null && (incoming.IsFaulted || incoming.IsCanceled))
                    {
                        break;
                    }
                    if (checkpoint.IsCompleted)
                    {
                        await checkpoint;
                        if (CountdownDeadline() is long deadline)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (
                                clock.GetUtcNow().UtcDateTime.ToFileTimeUtc() >= deadline
                                && incoming.IsCompletedSuccessfully
                                && (await incoming).CountdownReceivedAt < deadline
                            )
                            {
                                // Process one buffered call before the deadline frame, then advance even if more calls are ready.
                                advanceAfterCall = true;
                                break;
                            }
                        }
                        await AdvanceFrameAsync(schedule);
                    }
                    if (incoming.IsCompleted)
                    {
                        break;
                    }
                    if (ready.IsCompleted)
                    {
                        await NotifyDialogStyleAsync();
                        ready = WaitForPacketOrDialogStyle(incoming);
                    }
                }
                if (!ticking)
                {
                    schedule?.PauseMeasurement();
                    while (!incoming.IsCompleted)
                    {
                        await WaitForExpertSystemExpiryAsync(ready);
                        await ready;
                        if (!incoming.IsCompleted)
                        {
                            await NotifyDialogStyleAsync();
                            ready = WaitForPacketOrDialogStyle(incoming);
                        }
                    }
                }
                var arrived = await incoming;
                SessionPerformance.ReportQueue(arrived.Received, diagnostics?.Trace ?? report);
                await calls.ProcessAsync(arrived.Packet, arrived.Received, arrived.CountdownReceivedAt);
                modSession.Observe();
                if (advanceAfterCall)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await AdvanceFrameAsync(schedule!);
                }
                await NotifyDialogStyleAsync();
            }
        }
        finally
        {
            if (context.Selected)
            {
                using var operation = operations?.Begin();
                using var system = context.Flight.UseSystem();
                abyssalPlaytest?.Advance(context, disconnect: true);
                updates.Disconnect(context);
            }
        }
    }
}
