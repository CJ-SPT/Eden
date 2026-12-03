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
            if (service == "tourneyMgr" && method is ("BanShip" or "ExecuteMemberChange"))
            {
                RequirePositional(keywords);
                return Respond(context, method, args);
            }
            if (!CanReferee(context) && (service, method) != ("tourneyMgr", "QueryShipList"))
            {
                throw new InvalidDataException("Tournament referee access is required.");
            }
            if (service != "tourneyMgr")
            {
                if (
                    !int.TryParse(service.AsSpan(BoundPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int system)
                    || !tournaments.CanBind(system)
                )
                {
                    throw new InvalidDataException("Bind the match to a published arena.");
                }
                return Bound(context, system, method, args, keywords);
            }
            RequirePositional(keywords);
            return (method, args) switch
            {
                ("GetTourneySetup", []) => new TournamentSetupReply(tournaments.Directory()),
                ("GetPotentialMatches", [long tournament]) when ValidId(tournament) => new TournamentSeriesReply(
                    tournaments.Series((int)tournament)
                ),
                ("GetAllCurrentSeriesMatchDetails", [long tournament]) when ValidId(tournament) => new TournamentSeriesCounts(
                    tournaments.Series((int)tournament)
                ),
                ("QueryTournamentDetails", [long tournament]) when ValidId(tournament) => Rules((int)tournament, true),
                ("QueryShipList", [long tournament]) when ValidId(tournament) => Rules((int)tournament, false),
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
            object?[] and [var method, object?[] args, Dictionary<string, object?> keywords] => Bound(
                context,
                system,
                BlueRead.Text(method),
                args,
                keywords
            ),
            _ => throw new InvalidDataException("Provide a valid first tournament call."),
        };
        return reply is PilotCallResult.Success success
            ? new BoundPilotReply(context.Reference(FormattableString.Invariant($"{BoundPrefix}{system}")), success.Reply)
            : reply;
    }

    private PilotCallResult Bound(
        PilotCallContext context,
        int system,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (method != "StartAutobanning")
        {
            RequirePositional(keywords);
        }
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
            ("StartAutobanning", [long match, long tournament]) when match > 0 && ValidId(tournament) => StartBans(
                context,
                system,
                match,
                (int)tournament,
                keywords
            ),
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
            ("GetFancyDetails", [long match]) when match > 0 => new TournamentFancyReply(tournaments.FancyDetails(system, match)),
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
            ("OverrideMoveRestrict", [_, bool enabled]) => new TournamentAction.Restrict(TournamentRestrictions.Movement, enabled),
            ("OverrideWarpRestrict", [_, bool enabled]) => new TournamentAction.Restrict(TournamentRestrictions.Warp, enabled),
            ("OverrideLockRestrict", [_, bool enabled]) => new TournamentAction.Restrict(TournamentRestrictions.Lock, enabled),
            ("OverrideDroneRestrict", [_, bool enabled]) => new TournamentAction.Restrict(TournamentRestrictions.Drones, enabled),
            ("OverrideFleetBossID", [_, var side, long pilot]) when pilot > 0 => new TournamentAction.NominateCaptain(
                Side(side),
                pilot,
                context.Pilot.PilotId
            ),
            ("OverrideError", [_, long pilot, var error]) when pilot > 0 => new TournamentAction.OverrideError(pilot, BlueRead.Text(error)),
            ("FinalizeBans", [_]) => new TournamentAction.Transition(TournamentPhase.Pregame),
            ("CompletePregameChecks", [_]) => new TournamentAction.Transition(TournamentPhase.Warpin, TournamentPhase.Pregame),
            ("AbortCountdown", [_]) => new TournamentAction.Transition(TournamentPhase.Warpin, TournamentPhase.Countdown),
            ("StartCountdown", [_]) => new TournamentAction.Transition(TournamentPhase.Countdown),
            ("MatchCompleted", [_]) => new TournamentAction.Transition(TournamentPhase.Complete),
            ("CleanupGrid", [_]) => new TournamentAction.CleanupGrid(),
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

    private PilotCallResult StartBans(
        PilotCallContext context,
        int system,
        long match,
        int tournament,
        Dictionary<string, object?>? keywords
    )
    {
        if (
            keywords is null
            || keywords.Count != (keywords.ContainsKey("machoVersion") ? 4 : 3)
            || keywords.GetValueOrDefault("redCharID") is not long red
            || red <= 0
            || keywords.GetValueOrDefault("blueCharID") is not long blue
            || blue <= 0
            || keywords.GetValueOrDefault("totalNumBans") is not long quantity
            || quantity is < 1 or > 12
        )
        {
            throw new InvalidDataException("Choose a pilot from each team and the number of hulls they can ban.");
        }
        monitor.Publish(context, tournaments.Update(system, match, new TournamentAction.RequestBans(tournament, red, blue, (int)quantity)));
        return PilotCallResult.None;
    }

    private PilotCallResult Respond(PilotCallContext context, string method, object?[] args)
    {
        long pilot = context.Pilot.PilotId;
        switch (method, args)
        {
            case ("BanShip", [long offer, List<object?> ships]) when offer > 0 && ships.Count <= 12:
                tournaments.SubmitBans(
                    pilot,
                    offer,
                    ships
                        .Select(ship =>
                            ship is long type && ValidId(type)
                                ? (int)type
                                : throw new InvalidDataException("Choose valid tournament ship type IDs.")
                        )
                        .ToArray()
                );
                break;
            case ("ExecuteMemberChange", []) when monitor.CaptainOffer is long invitation:
                tournaments.AcceptCaptain(pilot, invitation);
                break;
            default:
                throw new InvalidDataException("Choose a pending tournament request and valid response.");
        }
        return PilotCallResult.None;
    }

    private TournamentMatch Match(int system, long match) =>
        tournaments.Read(system, match) ?? throw new InvalidDataException("Choose a match in the bound arena.");

    private TournamentRulesReply Rules(int tournament, bool full) =>
        new(
            tournaments.Rules(tournament) ?? throw new InvalidDataException("Choose a hosted tournament."),
            tournaments.Hulls(tournament),
            full
        );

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
    private long _pilotId;
    private long _deliveredOfferId;
    private long _next;
    internal bool Observing => _watch.HasValue || WaitingOffer() is not null;
    internal long? CaptainOffer { get; private set; }

    internal bool Observes(long match) => _watch?.Match == match;

    internal void Forget(long match)
    {
        if (Observes(match))
        {
            _watch = null;
        }
    }

    internal void Enter(PilotCallContext context) => _pilotId = context.Pilot.PilotId;

    internal void Reset()
    {
        _watch = null;
        _pilotId = 0;
        _deliveredOfferId = 0;
        CaptainOffer = null;
    }

    internal void Publish(PilotCallContext context, TournamentMatch match)
    {
        _watch = match.State.Phase == TournamentPhase.Closed ? null : (match.SystemId, match.Id, match.State.Revision);
        context.Notifications.Add(new TournamentMatchChanged(match));
    }

    internal void Advance(PilotCallContext context)
    {
        if (!context.Selected)
        {
            return;
        }
        if (WaitingOffer() is { } offer)
        {
            _deliveredOfferId = offer.Identity.Id;
            switch (offer)
            {
                case TournamentOffer.Captain captain:
                    CaptainOffer = captain.Identity.Id;
                    context.Notifications.Add(new TournamentCaptainRequested(captain.RefereeId));
                    break;
                case TournamentOffer.Bans bans:
                    context.Notifications.Add(new TournamentBanRequested(bans));
                    break;
            }
        }
        if (_watch is not { } watch)
        {
            return;
        }
        if (context.Pilot.SystemId != watch.System)
        {
            _watch = null;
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

    private TournamentOffer? WaitingOffer() =>
        _pilotId != 0
        && tournaments.PendingOffer(_pilotId) is { } offer
        && offer.Identity.Id != _deliveredOfferId
        && (offer is not TournamentOffer.Captain || CaptainOffer is null)
            ? offer
            : null;
}
