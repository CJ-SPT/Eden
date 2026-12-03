using System.Globalization;
using Eden.Gameplay.Tournaments;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Tournaments;

[Injectable]
internal sealed class TournamentHandler(IHostedTournaments tournaments, TournamentMonitor monitor, TournamentTravelHandler travel)
    : ISelectedPilotCallHandler
{
    private const string BoundPrefix = "@tourney:";

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "tourneyMgr" && !service.StartsWith(BoundPrefix, StringComparison.Ordinal))
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            if (!CanReferee(context) && (service, method) != ("tourneyMgr", "QueryShipList"))
            {
                throw new InvalidDataException("Tournament referee access is required.");
            }
            RequirePositional(keywords);
            if (service != "tourneyMgr")
            {
                if (
                    !int.TryParse(service.AsSpan(BoundPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int system)
                    || !tournaments.CanBind(system)
                )
                {
                    throw new InvalidDataException("Bind the match to a published arena.");
                }
                return Bound(context, system, method, args);
            }
            return (method, args) switch
            {
                ("GetTourneySetup", []) => new TournamentSetupReply(tournaments.Directory()),
                ("GetPotentialMatches", [long tournament]) when ValidId(tournament) => new TournamentSeriesReply(
                    tournaments.Series((int)tournament)
                ),
                ("GetAllCurrentSeriesMatchDetails", [long tournament]) when ValidId(tournament) => new TournamentSeriesCounts(
                    tournaments.Series((int)tournament)
                ),
                ("QueryTournamentDetails", [long tournament]) when ValidId(tournament) => new TournamentRulesReply(
                    Rules((int)tournament),
                    true
                ),
                ("QueryShipList", [long tournament]) when ValidId(tournament) => new TournamentRulesReply(Rules((int)tournament), false),
                ("MachoResolveObject", [long system]) when ValidId(system) && tournaments.CanBind((int)system) => PilotLogin.NodeId,
                ("MachoBindObject", [long system, var first]) when ValidId(system) && tournaments.CanBind((int)system) => Bind(
                    context,
                    (int)system,
                    first
                ),
                (
                    "GetTourneySetup"
                        or "GetPotentialMatches"
                        or "GetAllCurrentSeriesMatchDetails"
                        or "QueryTournamentDetails"
                        or "QueryShipList"
                        or "MachoResolveObject"
                        or "MachoBindObject",
                    _
                ) => new PilotCallResult.Failure("Invalid tournament directory or arena arguments."),
                _ => PilotCallResult.Unsupported,
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    internal static bool CanReferee(PilotCallContext context) => (context.Roles & (long)PilotRole.Tournament) != 0;

    private PilotCallResult Bind(PilotCallContext context, int system, object? first)
    {
        var reply = first switch
        {
            null => PilotCallResult.None,
            object?[] and [var method, object?[] args, null] => Bound(context, system, BlueRead.Text(method), args),
            object?[] and [var method, object?[] args, Dictionary<string, object?> keywords] when ValidTransportKeywords(keywords) => Bound(
                context,
                system,
                BlueRead.Text(method),
                args
            ),
            _ => throw new InvalidDataException("Provide a valid first tournament call."),
        };
        return reply is PilotCallResult.Success success
            ? new BoundPilotReply(context.Reference(FormattableString.Invariant($"{BoundPrefix}{system}")), success.Reply)
            : reply;
    }

    private PilotCallResult Bound(PilotCallContext context, int system, string method, object?[] args)
    {
        if (method is "TeleportToArena" or "TeleportToStation" or "TeleportRefHome")
        {
            return RefereeTravel(context, system, method, args);
        }
        if (context.Pilot.SystemId != system || context.Pilot.Position is null)
        {
            throw new InvalidDataException("Enter this tournament arena system in space before using its match tools.");
        }
        return (method, args) switch
        {
            ("CreateMatch", [long id, long series, long points, long seconds, long overtime, null])
                when ValidId(id) && ValidSeries(series) && ValidId(points) && ValidId(seconds) && ValidSeries(overtime) => Create(
                context,
                system,
                (int)id,
                (int)series,
                (int)points,
                (int)seconds,
                (int)overtime
            ),
            ("GetMatchSystem", []) => system,
            ("GetActiveMatchForCamera", []) => tournaments.Current(system) is { } current
                ? new TournamentCameraMatch(current)
                : PilotCallResult.None,
            ("GetTeamMembers", [long match]) when match > 0 => new TournamentCameraTeams(Match(system, match)),
            ("IsOtherMatchInProgress", []) => tournaments.Current(system) is { State.Phase: TournamentPhase.InProgress } existing
                && !monitor.Observes(existing.Id),
            ("RemoveSelfFromReferees", [long match]) when match > 0 => Leave(system, match),
            ("TeleportPlayers", [long match, var side, long beacon]) when match > 0 && ValidSeries(beacon) => TeamTravel(
                context,
                system,
                match,
                Side(side),
                (int)beacon
            ),
            ("ReturnTeamPlayers", [long match, var side]) when match > 0 => TeamTravel(context, system, match, Side(side), null),
            ("ReturnAllPlayers", [long match]) when match > 0 => TeamTravel(context, system, match, null, null),
            (_, [long match, ..]) when match > 0 => Execute(context, system, method, match, args),
            _ => PilotCallResult.Unsupported,
        };
    }

    private PilotCallResult RefereeTravel(PilotCallContext context, int system, string method, object?[] args)
    {
        var pilot = context.Pilot;
        long connection = context.Flight.ConnectionIdentity;
        travel.Track(context);
        switch (method, args)
        {
            case ("TeleportToArena", []):
                tournaments.TeleportReferee(system, pilot.PilotId, pilot.ShipId, connection);
                break;
            case ("TeleportToStation", []):
                tournaments.ReturnReferee(system, null, pilot.PilotId, pilot.ShipId, connection);
                break;
            case ("TeleportRefHome", [long match]) when match > 0:
                tournaments.ReturnReferee(system, match, pilot.PilotId, pilot.ShipId, connection);
                break;
            default:
                return new PilotCallResult.Failure("Invalid tournament referee journey arguments.");
        }
        travel.Adopt(context);
        return PilotCallResult.None;
    }

    private PilotCallResult TeamTravel(PilotCallContext context, int system, long match, TournamentSide? side, int? beacon)
    {
        travel.Track(context);
        if (side is TournamentSide team && beacon is int index)
        {
            tournaments.TeleportTeam(system, match, team, index);
        }
        else
        {
            tournaments.ReturnParticipants(system, match, side);
        }
        travel.Adopt(context);
        monitor.Publish(context, Match(system, match));
        return PilotCallResult.None;
    }

    private PilotCallResult Create(PilotCallContext context, int system, int tournament, int series, int points, int seconds, int overtime)
    {
        var match = tournaments.Create(system, tournament, series, points, seconds, overtime);
        monitor.Publish(context, match);
        return new TournamentCreated(match);
    }

    private PilotCallResult Execute(PilotCallContext context, int system, string method, long match, object?[] args)
    {
        var command = (method, args) switch
        {
            ("BanShipType" or "UnBanShipType", [_, long type, var side]) when ValidId(type) => new TournamentAction.Ban(
                Side(side),
                (int)type,
                method == "UnBanShipType"
            ),
            ("UpdateFleetDetails", [_, var side]) => new TournamentAction.Refresh(Side(side)),
            ("LockMemberList", [_, var side, List<object?> pilots]) => new TournamentAction.Lock(Side(side), PilotIds(pilots)),
            ("UnlockMemberList", [_, var side]) => new TournamentAction.Unlock(Side(side)),
            ("AddPlayer" or "RemovePlayer", [_, var side, long id]) when id > 0 => new TournamentAction.ChangePilot(
                Side(side),
                id,
                method == "AddPlayer"
            ),
            ("FinalizeBans", [_]) => new TournamentAction.Transition(TournamentPhase.Pregame),
            ("CompletePregameChecks", [_]) => new TournamentAction.Transition(TournamentPhase.Warpin, TournamentPhase.Pregame),
            ("AbortCountdown", [_]) => new TournamentAction.Transition(TournamentPhase.Warpin, TournamentPhase.Countdown),
            ("StartCountdown", [_]) => new TournamentAction.Transition(TournamentPhase.Countdown),
            ("MatchCompleted", [_]) => new TournamentAction.Transition(TournamentPhase.Complete),
            ("ResetMatch", [_]) => new TournamentAction.Transition(TournamentPhase.Closed),
            _ => (TournamentAction?)null,
        };
        if (command is null)
        {
            return PilotCallResult.Unsupported;
        }
        if (method == "AbortCountdown" && Match(system, match).State.Phase != TournamentPhase.Countdown)
        {
            return false;
        }
        var updated = tournaments.Update(system, match, command);
        monitor.Publish(context, updated);
        return method switch
        {
            "AbortCountdown" => true,
            "BanShipType" => new BlueList<int>(
                ((TournamentAction.Ban)command).Side == TournamentSide.Red ? updated.State.Red.Bans : updated.State.Blue.Bans
            ),
            _ => PilotCallResult.None,
        };
    }

    private PilotCallResult Leave(int system, long match)
    {
        _ = Match(system, match);
        monitor.Forget(match);
        return PilotCallResult.None;
    }

    private TournamentMatch Match(int system, long match) =>
        tournaments.Read(system, match) ?? throw new InvalidDataException("Choose a match in the bound arena.");

    private TournamentSettings Rules(int tournament) =>
        tournaments.Rules(tournament) ?? throw new InvalidDataException("Choose a hosted tournament.");

    private static void RequirePositional(Dictionary<string, object?>? keywords)
    {
        if (!ValidTransportKeywords(keywords))
        {
            throw new InvalidDataException("Tournament operations take positional arguments.");
        }
    }

    private static bool ValidTransportKeywords(Dictionary<string, object?>? keywords) =>
        keywords is null or { Count: 0 } || keywords.Count == 1 && keywords.ContainsKey("machoVersion");

    private static bool ValidId(long id) => id is > 0 and <= int.MaxValue;

    private static bool ValidSeries(long id) => id is >= 0 and <= int.MaxValue;

    private static TournamentSide Side(object? side) =>
        side switch
        {
            0L => TournamentSide.Red,
            1L => TournamentSide.Blue,
            _ => throw new InvalidDataException("Choose the red or blue team."),
        };

    private static long[] PilotIds(List<object?> values) =>
        values.Count <= 12 && values.All(value => value is long and > 0)
            ? values.Cast<long>().ToArray()
            : throw new InvalidDataException("Supply the roster's pilot IDs.");
}

[Injectable(InjectionType.Scoped)]
internal sealed class TournamentMonitor(IHostedTournaments tournaments, TimeProvider clock)
{
    private (int System, long Match, long Revision)? _watch;
    private long _next;
    internal bool Observing => _watch.HasValue;

    internal bool Observes(long match) => _watch?.Match == match;

    internal void Forget(long match)
    {
        if (Observes(match))
        {
            _watch = null;
        }
    }

    internal void Reset() => _watch = null;

    internal void Publish(PilotCallContext context, TournamentMatch match)
    {
        _watch = match.State.Phase == TournamentPhase.Closed ? null : (match.SystemId, match.Id, match.State.Revision);
        context.Notifications.Add(new TournamentMatchChanged(match));
    }

    internal void Advance(PilotCallContext context)
    {
        if (_watch is not { } watch || !context.Selected)
        {
            return;
        }
        if (context.Pilot.SystemId != watch.System)
        {
            Reset();
            return;
        }
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        if (now < _next)
        {
            return;
        }
        _next = now + TimeSpan.TicksPerSecond;
        if (tournaments.Read(watch.System, watch.Match) is { } match && match.State.Revision != watch.Revision)
        {
            Publish(context, match);
        }
    }
}
