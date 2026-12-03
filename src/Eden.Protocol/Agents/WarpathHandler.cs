using Eden.Gameplay.Agents;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Agents;

[Injectable]
internal sealed class WarpathHandler(IWarpathChallenges seasons, WarpathMonitor monitor) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (
            service != "seasonManager"
            || method
                is not (
                    "get_season_data_for_character"
                    or "select_season"
                    or "get_character_progress_by_character_id"
                    or "get_max_active_challenges"
                    or "get_season_end_time"
                    or "fill_up_and_return_challenges_for_character"
                    or "get_challenge"
                    or "challenge_is_dormant"
                    or "get_challenge_expiration_date"
                    or "claim_challenge_rewards"
                    or "claim_goal_reward"
                    or "reload_fsd_data"
                    or "process_client_event"
                )
        )
        {
            return PilotCallResult.Unsupported;
        }
        if (method != "process_client_event" && keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Seasonal challenge calls take positional arguments.");
        }
        long pilot = context.Pilot.PilotId;
        try
        {
            return (method, args) switch
            {
                ("get_season_data_for_character", []) => Season(context, pilot),
                ("select_season", [long id]) => SelectSeason(context, pilot, id),
                ("get_character_progress_by_character_id", []) => Progress(context),
                ("get_character_progress_by_character_id", [long owner]) when owner == pilot => Progress(context),
                ("get_max_active_challenges", []) => MaximumChallenges(seasons.Read(pilot)),
                ("get_season_end_time", []) => seasons.ReadSeason(pilot) is { } season ? season.End : PilotCallResult.None,
                ("fill_up_and_return_challenges_for_character", []) => Challenges(pilot),
                ("get_challenge", [var id]) => Find(pilot, BlueRead.PositiveInteger(id)) is { } challenge
                    ? new WarpathChallengeReply(pilot, challenge)
                    : PilotCallResult.None,
                ("challenge_is_dormant", [var id]) => Find(pilot, BlueRead.PositiveInteger(id)) is not { CompletedAt: null },
                ("get_challenge_expiration_date", [var id]) => Expiration(pilot, BlueRead.PositiveInteger(id)),
                ("claim_challenge_rewards", [var id, null or string or byte[] or long]) => Claim(context, BlueRead.PositiveInteger(id)),
                ("claim_goal_reward", [long index]) when index is >= 0 and <= int.MaxValue => ClaimGoal(context, (int)index),
                ("reload_fsd_data", []) => Reload(context),
                ("process_client_event", [var eventType]) => ProcessClientEvent(context, WarpathCameraReport.Read(eventType, keywords)),
                _ => new PilotCallResult.Failure("Invalid seasonal challenge arguments."),
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult Season(PilotCallContext context, long pilot)
    {
        if (seasons.ReadSeason(pilot) is not { } season)
        {
            return PilotCallResult.None;
        }
        var card = new WarpathSeasonReply(season.Start, season.End, season.ObservationAvailable);
        if (season.Progress is not null)
        {
            return card;
        }
        monitor.Observe(context, null, enrollmentOffered: true);
        return new BlueList<WarpathSeasonReply>([card]);
    }

    private PilotCallResult SelectSeason(PilotCallContext context, long pilot, long id)
    {
        if (seasons.SelectSeason(pilot, id) is not { } enrollment)
        {
            return false;
        }
        if (enrollment.Joined)
        {
            context.Notifications.Add(new WarpathSelected(enrollment.Progress));
        }
        monitor.Observe(context, enrollment.Progress, receivedPresentation: enrollment.Joined);
        return PilotCallResult.None;
    }

    private PilotCallResult Reload(PilotCallContext context)
    {
        if ((context.Roles & (long)PilotRole.Programmer) == 0)
        {
            return new PilotCallResult.Failure("Reloading seasonal data requires programmer access.");
        }
        return seasons.ReloadPresentation()
            ? PilotCallResult.None
            : new PilotCallResult.Failure("The host's Warpath presentation is disabled or invalid.");
    }

    private PilotCallResult Progress(PilotCallContext context)
    {
        var progress = seasons.Read(context.Pilot.PilotId);
        monitor.Observe(context, progress, receivedPresentation: true);
        return progress is null ? PilotCallResult.None : new WarpathProgressReply(progress);
    }

    private static int MaximumChallenges(WarpathProgress? progress) =>
        progress is null ? 0
        : progress.Observation is null ? 1
        : 2;

    private WarpathChallengesReply Challenges(long pilot)
    {
        var progress = seasons.Read(pilot);
        return new(pilot, progress?.Challenge, progress?.Observation);
    }

    private WarpathChallenge? Find(long pilot, long challengeId)
    {
        var progress = seasons.Read(pilot);
        return progress?.Challenge is { } mission && mission.Id == challengeId ? mission
            : progress?.Observation is { } observation && observation.Id == challengeId ? observation
            : null;
    }

    private PilotCallResult Expiration(long pilot, long challengeId) =>
        Find(pilot, challengeId) is not null
            ? PilotCallResult.None // The pinned task rows have zero duration; the season end governs their validity.
            : new PilotCallResult.Failure("Unknown active challenge.");

    private PilotCallResult Claim(PilotCallContext context, long id)
    {
        long pilot = context.Pilot.PilotId;
        var before = seasons.Read(pilot);
        if (before?.Challenge?.Id != id || seasons.ClaimChallenge(pilot, id) is not { } progress)
        {
            return new PilotCallResult.Failure("That seasonal challenge reward is unavailable.");
        }
        monitor.Publish(context, before, progress);
        monitor.Observe(context, progress);
        return PilotCallResult.None;
    }

    private PilotCallResult ClaimGoal(PilotCallContext context, int index)
    {
        long pilot = context.Pilot.PilotId;
        if (!seasons.ClaimGoal(pilot, index))
        {
            return false;
        }
        monitor.Observe(context, seasons.Read(pilot));
        return true;
    }

    private PilotCallResult ProcessClientEvent(PilotCallContext context, WarpathCameraReport report)
    {
        var flight = context.Flight;
        if (
            report.TypeId != WarpathLandmark.TypeId
            || LandmarkVisit(flight) is not { } visit
            || seasons.Read(visit.PilotId) is not { Observation: { CompletedAt: null } } before
        )
        {
            return PilotCallResult.None;
        }
        flight.Checkpoint();
        if (LandmarkVisit(flight) == visit && seasons.RecordObservation(visit) is { } progress)
        {
            monitor.Publish(context, before, progress);
            monitor.Observe(context, progress);
        }
        return PilotCallResult.None;
    }

    private static WarpathLandmarkVisit? LandmarkVisit(FlightSession flight)
    {
        var pilot = flight.Pilot;
        return
            pilot.SystemId == WarpathLandmark.SystemId
            && !pilot.InStructure
            && flight.CanUseSelfModules
            && !flight.InWarp
            && !flight.PreparingWarp
            && pilot.Position is { } position
            && flight.LocalObject(WarpathLandmark.ObjectId) is { TypeId: WarpathLandmark.TypeId } landmark
            && position.DistanceTo(landmark.Position) <= WarpathLandmark.ObservationDistance
            ? new(pilot.PilotId, pilot.ShipId)
            : null;
    }
}

[Injectable(InjectionType.Scoped)]
internal sealed class WarpathMonitor(IWarpathChallenges seasons, WarpathSchedule schedule, TimeProvider clock)
{
    private long _pilot;
    private long _next;
    private WarpathProgress? _current;
    private bool _enrollmentOffered;

    internal void Observe(
        PilotCallContext context,
        WarpathProgress? progress,
        bool receivedPresentation = false,
        bool? enrollmentOffered = null
    )
    {
        long pilot = context.Pilot.PilotId;
        if (
            !receivedPresentation
            && _pilot == pilot
            && _current is { } before
            && progress is { } after
            && before.PresentationRevision != after.PresentationRevision
            && !context.Notifications.OfType<WarpathTrackChanged>().Any(change => change.PilotId == pilot)
        )
        {
            context.Notifications.Add(new WarpathTrackChanged(pilot));
        }
        _enrollmentOffered = enrollmentOffered ?? (_pilot == pilot && progress is null && _enrollmentOffered);
        _pilot = pilot;
        _current = progress;
    }

    internal void Advance(PilotCallContext context)
    {
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        if (schedule.StartsOn is null || !context.Selected || now < _next)
        {
            return;
        }
        _next = now + TimeSpan.TicksPerSecond;
        long pilot = context.Pilot.PilotId;
        var season = seasons.ReadSeason(pilot);
        var progress = season?.Progress;
        bool enrollmentOffered = season is { Progress: null };
        if (_pilot == pilot)
        {
            if (_current is null && progress is null && enrollmentOffered != _enrollmentOffered)
            {
                context.Notifications.Add(enrollmentOffered ? new WarpathStarted(pilot) : new WarpathEnded(pilot));
            }
            else
            {
                Publish(context, _current, progress);
            }
        }
        Observe(context, progress, enrollmentOffered: enrollmentOffered);
    }

    internal void Publish(PilotCallContext context, WarpathProgress? before, WarpathProgress? after)
    {
        long pilot = context.Pilot.PilotId;
        if (before is null && after is not null)
        {
            context.Notifications.Add(new WarpathStarted(pilot));
        }
        if (before is not null && after is null)
        {
            context.Notifications.Add(new WarpathEnded(pilot));
        }
        if (before is null || after is null)
        {
            return;
        }
        if (before.Goals.Count != after.Goals.Count)
        {
            context.Notifications.Add(new WarpathTrackChanged(pilot));
        }
        if (before.Points != after.Points)
        {
            context.Notifications.Add(new WarpathPointsUpdated(pilot, after.Points));
            foreach (var goal in after.Goals.Where(goal => goal.Completed && goal.Points > before.Points))
            {
                context.Notifications.Add(new WarpathGoalCompleted(pilot, goal));
            }
        }
        if (before.Challenge is { } old && after.Challenge?.Id != old.Id)
        {
            context.Notifications.Add(new WarpathTaskCompleted(pilot, old.Id));
            context.Notifications.Add(new WarpathTaskReplaced(pilot, old.Id, after.Challenge));
        }
        if (after.Challenge is { } updated && before.Challenge?.Id == updated.Id)
        {
            if (before.Challenge.Progress != updated.Progress)
            {
                context.Notifications.Add(new WarpathTaskAdvanced(pilot, updated.Id, updated.Progress));
            }
            if (before.Challenge.ReadyAt is null && updated.ReadyAt is not null)
            {
                context.Notifications.Add(new WarpathTaskReady(pilot, updated.Id));
            }
        }
        if (
            before.Observation is { CompletedAt: null } observation
            && after.Observation is { CompletedAt: not null } completed
            && observation.Id == completed.Id
        )
        {
            context.Notifications.Add(new WarpathTaskAdvanced(pilot, completed.Id, completed.Progress));
            context.Notifications.Add(new WarpathTaskCompleted(pilot, completed.Id));
        }
    }
}
