using System.Collections.Frozen;
using System.Collections.Immutable;
using Eden.Data.World.Characters;
using Eden.Data.World.Tournaments;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Tournaments;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Tournaments;

[Injectable(InjectionType.Singleton)]
internal sealed partial class TournamentStore(
    WorldDatabase database,
    TimeProvider clock,
    ICooperativeFleets fleets,
    TournamentHostOptions options,
    Eden.World.Docking.SqliteWorld lookup,
    ITournamentTravelPresence travelPresence,
    ITournamentTelemetryPresence presence,
    TournamentCombatTelemetry telemetry
) : IHostedTournaments
{
    private const string MatchSequence = "HostedTournamentMatch";
    private const int CountdownSeconds = 10;
    private const int ShipCategory = 6;
    private const string BannedHullError = "Hull banned for this match";

    private sealed record Arena(TournamentArenaSettings Settings, SpacePosition Center, FrozenDictionary<long, StaticSpaceObject> Anchors);

    private readonly FrozenDictionary<int, TournamentSettings> _rules = ValidateRules(options, database);
    private readonly Lazy<FrozenDictionary<int, Arena>> _arenas = new(() => LoadArenas(options, database));
    private readonly Guid _runtime = Guid.NewGuid();
    private long _nextDeadline;
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
    public bool Enabled => _rules.Count != 0;
    public bool TravelEnabled { get; } = options.Arenas?.Any(arena => arena.StagingStations is { Length: > 0 }) == true;

    public bool CanBind(int systemId) => _arenas.Value.ContainsKey(systemId);

    public TournamentDirectory Directory()
    {
        var arenas = _arenas.Value.Values.Select(arena => arena.Settings).OrderBy(arena => arena.SystemId).ToArray();
        var active =
            arenas.Length == 0
                ? []
                : Resident()
                    .Economy.Inspect(world => Matches(world).Where(Active).Select(match => match.SystemId).Distinct().Order().ToArray());
        return new(_rules.Values.OrderBy(rule => rule.Id).ToArray(), arenas, active);
    }

    public TournamentSettings? Rules(int tournamentId) => _rules.GetValueOrDefault(tournamentId);

    public IReadOnlyList<TournamentHullOption> Hulls(int tournamentId) =>
        Rules(tournamentId) is { } rules
            ? rules.ShipPoints.Keys.Order().Select(type => new TournamentHullOption(type, database.Catalog.Items[type].Name)).ToArray()
            : [];

    public IReadOnlyList<TournamentSeries> Series(int tournamentId)
    {
        if (!_rules.TryGetValue(tournamentId, out var rules))
        {
            return [];
        }
        return Resident()
            .Economy.Inspect(world =>
            {
                var played = world
                    .Filter<SavedTournamentMatch>(match => match.TournamentId == tournamentId)
                    .AsEnumerable()
                    .Where(match => match.State.Phase != TournamentPhase.Closed)
                    .ToDictionary(match => match.SeriesId);
                return rules
                    .Series.Where(series => played.GetValueOrDefault(series.Id)?.State.Phase != TournamentPhase.Complete)
                    .OrderBy(series => series.Id)
                    .Select(series => new TournamentSeries(
                        series.Id,
                        series.Red.Name,
                        series.Blue.Name,
                        played.GetValueOrDefault(series.Id)?.SystemId ?? 0
                    ))
                    .ToArray();
            });
    }

    public TournamentMatch? Current(int systemId) =>
        CanBind(systemId)
        && Resident().Economy.Inspect(world => Matches(world).FirstOrDefault(match => match.SystemId == systemId && Active(match))?.Id)
            is long id
            ? Read(systemId, id)
            : null;

    public TournamentMatch? Read(int systemId, long matchId)
    {
        if (!CanBind(systemId))
        {
            return null;
        }
        var live = Resident();
        var arena = _arenas.Value[systemId];
        var scope = new TransactionParticipants(systems: [systemId]);
        var view = live.Economy.Inspect(world => Find(world, systemId, matchId) is { } match ? Snapshot(world, arena, match) : null, scope);
        if (view is null || !Due(view.State, Now))
        {
            return view;
        }
        using var world = live.Economy.Begin(scope);
        var row = Find(world, systemId, matchId);
        if (row is null)
        {
            return null;
        }
        Advance(world, live, arena, row, Now);
        var updated = Snapshot(world, arena, row);
        world.Commit();
        return updated;
    }

    public TournamentMatch Create(int systemId, int tournamentId, int seriesId, int points, int seconds, int overtime)
    {
        var arena = RequireArena(systemId);
        if (
            !_rules.TryGetValue(tournamentId, out var rules)
            || rules.Series.SingleOrDefault(series => series.Id == seriesId) is not { } pair
            || (points, seconds, overtime) != (rules.MaximumPoints, rules.MatchSeconds, rules.OvertimeSeconds)
        )
        {
            throw new InvalidDataException("Choose a hosted series and its configured match rules.");
        }
        _ = Current(systemId);
        using var world = Resident().Economy.Begin(new(systems: [systemId], pilots: [pair.Red.CaptainId, pair.Blue.CaptainId]));
        var prior = Matches(world)
            .FirstOrDefault(row =>
                row.TournamentId == tournamentId && row.SeriesId == seriesId && row.State.Phase != TournamentPhase.Closed
            );
        if (prior is not null && prior.SystemId == systemId && Active(prior))
        {
            return Snapshot(world, arena, prior);
        }
        if (
            prior is not null
            || Matches(world).Any(row => Active(row) && row.SystemId == systemId)
            || world.Filter<SavedTournamentJourney>(journey => journey.ArenaSystemId == systemId && journey.MatchId != null).Any()
        )
        {
            throw new InvalidDataException("This arena or scheduled series already has a match.");
        }
        var red = RequirePilot(world, pair.Red, pair.Red.CaptainId);
        var blue = RequirePilot(world, pair.Blue, pair.Blue.CaptainId);
        if (red.AccountId == blue.AccountId)
        {
            throw new InvalidDataException("The teams require distinct captain accounts.");
        }
        var row = world
            .Add(
                new SavedTournamentMatch
                {
                    Id = world.Next(MatchSequence),
                    SystemId = systemId,
                    TournamentId = tournamentId,
                    SeriesId = seriesId,
                    State = new(
                        TournamentPhase.Banning,
                        new(pair.Red, [red.Id], [], false),
                        new(pair.Blue, [blue.Id], [], false),
                        rules.ShipPoints.ToImmutableDictionary(),
                        points,
                        rules.MaximumPilots,
                        rules.BansPerTeam,
                        seconds,
                        overtime,
                        1
                    ),
                }
            )
            .Entity;
        var match = Snapshot(world, arena, row);
        world.Commit();
        return match;
    }

    public TournamentMatch Update(int systemId, long matchId, TournamentAction action)
    {
        var arena = RequireArena(systemId);
        _ = Read(systemId, matchId);
        var live = Resident();
        using var world = live.Economy.Begin(new(systems: [systemId]));
        var row = Find(world, systemId, matchId) ?? throw new InvalidDataException("Choose a match in the bound arena.");
        var state = row.State;
        var next = action switch
        {
            TournamentAction.Ban ban when state.Phase == TournamentPhase.Banning => EditTeam(
                state,
                ban.Side,
                team => Ban(state, team, ban)
            ),
            TournamentAction.Refresh refresh when state.Phase == TournamentPhase.Pregame => EditRoster(
                state,
                refresh.Side,
                (team, other) => team.Locked ? team : team with { Pilots = FleetRoster(world, state, team, other) }
            ),
            TournamentAction.Lock locked when state.Phase == TournamentPhase.Pregame => EditTeam(
                state,
                locked.Side,
                team => LockRoster(team, locked.Pilots)
            ),
            TournamentAction.Unlock unlocked when state.Phase == TournamentPhase.Pregame => EditTeam(
                state,
                unlocked.Side,
                team => team with { Locked = false }
            ),
            TournamentAction.ChangePilot change when state.Phase == TournamentPhase.Pregame => EditRoster(
                state,
                change.Side,
                (team, other) => ChangePilot(world, state, team, other, change)
            ),
            TournamentAction.Restrict restrict when state.Phase is TournamentPhase.Warpin or TournamentPhase.Countdown =>
                ChangeRestrictions(state, restrict),
            TournamentAction.NominateCaptain nomination when state.Phase == TournamentPhase.Pregame => NominateCaptain(
                world,
                row,
                nomination
            ),
            TournamentAction.RequestBans request when state.Phase == TournamentPhase.Banning => RequestBans(world, row, request),
            TournamentAction.OverrideError exception when state.Phase == TournamentPhase.Pregame => ApproveFlagship(world, row, exception),
            TournamentAction.CleanupGrid when state.Phase == TournamentPhase.Complete => CleanupGrid(world, row, arena),
            TournamentAction.Transition transition when transition.From is null || transition.From == state.Phase => Transition(
                world,
                live,
                arena,
                row,
                transition.Phase
            ),
            _ => throw new InvalidDataException("The requested action is unavailable in this match phase."),
        };
        row.State = next with { Revision = state.Revision + 1 };
        PublishRestrictionChanges(world, systemId, state, row.State);
        PublishFancyChanges(world, arena, row);
        if (next.Phase != state.Phase)
        {
            CloseOffers(world, row.Id);
        }
        var view = Snapshot(world, arena, row);
        world.Commit();
        Volatile.Write(ref _nextDeadline, Math.Min(_nextDeadline, Deadline(view.State)));
        return view;
    }

    public void Advance()
    {
        long now = Now;
        if (
            _rules.Count == 0
            || now < Volatile.Read(ref _nextDeadline) && now < Volatile.Read(ref _nextOfferExpiry)
            || LiveWorld.Find(database.Path) is not { } live
        )
        {
            return;
        }
        using var world = live.Economy.Begin(TransactionParticipants.None);
        ExpireOffers(world, now);
        long next = long.MaxValue;
        foreach (var row in Matches(world).Where(row => row.State.Phase is TournamentPhase.Countdown or TournamentPhase.InProgress))
        {
            if (!_arenas.Value.TryGetValue(row.SystemId, out var arena))
            {
                continue;
            }
            using var system = live.EnterTransactionSystems(new(systems: [row.SystemId]));
            Advance(world, live, arena, row, now);
            next = Math.Min(next, Deadline(row.State));
        }
        world.Commit();
        Volatile.Write(ref _nextDeadline, next);
    }

    private TournamentMatchState Transition(WorldAction world, LiveWorld live, Arena arena, SavedTournamentMatch row, TournamentPhase to)
    {
        var state = row.State;
        switch (state.Phase, to)
        {
            case (TournamentPhase.Banning, TournamentPhase.Pregame):
                return state with
                {
                    Phase = to,
                    Red = state.Red with { Pilots = FleetRoster(world, state, state.Red, state.Blue) },
                    Blue = state.Blue with { Pilots = FleetRoster(world, state, state.Blue, state.Red) },
                };
            case (TournamentPhase.Pregame, TournamentPhase.Warpin):
                RequireReady(world, live, arena, row, requireRange: false);
                return state with { Phase = to, Restrictions = TournamentRestrictions.None };
            case (TournamentPhase.Warpin, TournamentPhase.Countdown):
                var ready = RequireReady(world, live, arena, row, requireRange: true);
                long starts = Now + CountdownSeconds * TimeSpan.TicksPerSecond;
                return state with
                {
                    Phase = to,
                    StartsAt = starts,
                    EndsAt = starts + (state.MatchSeconds + state.OvertimeSeconds) * TimeSpan.TicksPerSecond,
                    RedEntered = ready.Red.ToImmutableArray(),
                    BlueEntered = ready.Blue.ToImmutableArray(),
                    CountdownRuntime = _runtime,
                };
            case (TournamentPhase.Countdown, TournamentPhase.Warpin):
                return Abort(state);
            case (TournamentPhase.InProgress, TournamentPhase.Complete):
                return state with { Phase = to, EndsAt = Now };
            case (TournamentPhase.Banning or TournamentPhase.Pregame or TournamentPhase.Warpin, TournamentPhase.Closed):
                if (world.Filter<SavedTournamentJourney>(journey => journey.MatchId == row.Id).Any())
                {
                    throw new InvalidDataException("Return the match participants before resetting it.");
                }
                return state with { Phase = to, Restrictions = TournamentRestrictions.None };
            default:
                throw new InvalidDataException("The requested match phase does not follow the current phase.");
        }
    }

    private void Advance(WorldAction world, LiveWorld live, Arena arena, SavedTournamentMatch row, long now)
    {
        var state = row.State;
        var originalPhase = state.Phase;
        if (state.Phase == TournamentPhase.Countdown && state.CountdownRuntime != _runtime)
        {
            row.State = Abort(state) with { Revision = state.Revision + 1 };
            PublishFancyChanges(world, arena, row);
            return;
        }
        if (state.Phase == TournamentPhase.Countdown && state.StartsAt <= now)
        {
            var match = Snapshot(world, arena, row);
            if (
                !TryReady(world, live, arena, match, requireRange: true, out var ready)
                || !SameShips(state.RedEntered, ready.Red)
                || !SameShips(state.BlueEntered, ready.Blue)
            )
            {
                row.State = Abort(state) with { Revision = state.Revision + 1 };
                PublishFancyChanges(world, arena, row);
                return;
            }
            state = state with
            {
                Phase = TournamentPhase.InProgress,
                Revision = state.Revision + 1,
                CountdownRuntime = null,
                Restrictions = TournamentRestrictions.None,
            };
        }
        if (state.Phase == TournamentPhase.InProgress && state.EndsAt <= now)
        {
            state = state with { Phase = TournamentPhase.Complete, Revision = state.Revision + 1 };
        }
        PublishRestrictionChanges(world, row.SystemId, row.State, state);
        row.State = state;
        PublishFancyChanges(world, arena, row, invalidate: state.Phase != originalPhase);
    }

    private bool Due(TournamentMatchState state, long now) =>
        state.Phase == TournamentPhase.Countdown && state.CountdownRuntime != _runtime || Deadline(state) <= now;

    private static long Deadline(TournamentMatchState state) =>
        state.Phase switch
        {
            TournamentPhase.Countdown => state.StartsAt ?? long.MaxValue,
            TournamentPhase.InProgress => state.EndsAt ?? long.MaxValue,
            _ => long.MaxValue,
        };

    private static bool SameShips(IEnumerable<TournamentPilot> first, IEnumerable<TournamentPilot> second) =>
        first
            .Select(pilot => (pilot.Id, pilot.ShipId, pilot.ConnectionId))
            .SequenceEqual(second.Select(pilot => (pilot.Id, pilot.ShipId, pilot.ConnectionId)));

    private static TournamentMatchState Abort(TournamentMatchState state) =>
        state with
        {
            Phase = TournamentPhase.Warpin,
            StartsAt = null,
            EndsAt = null,
            RedEntered = [],
            BlueEntered = [],
            CountdownRuntime = null,
        };

    private TournamentMatch RequireReady(WorldAction world, LiveWorld live, Arena arena, SavedTournamentMatch row, bool requireRange)
    {
        var match = Snapshot(world, arena, row);
        return TryReady(world, live, arena, match, requireRange, out var ready)
            ? ready
            : throw new InvalidDataException("Lock both eligible teams and bring their approved ships into the required arena location.");
    }

    private static bool TryReady(
        WorldAction world,
        LiveWorld live,
        Arena arena,
        TournamentMatch match,
        bool requireRange,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out TournamentMatch? ready
    )
    {
        var state = match.State;
        ready = null;
        if (
            !state.Red.Locked
            || !state.Blue.Locked
            || Entrants(state.Red, match.Red) is not { } red
            || Entrants(state.Blue, match.Blue) is not { } blue
            || state.Red.Pilots.Concat(state.Blue.Pilots).Select(id => world.Pilots.Find(id)?.AccountId).Distinct().Count()
                != red.Length + blue.Length
        )
        {
            return false;
        }
        ready = match with { Red = red, Blue = blue };
        return true;

        TournamentPilot[]? Entrants(TournamentTeamState team, TournamentPilot[] members)
        {
            if (members.Length == 0 || members.Length != team.Pilots.Length || members.Sum(pilot => pilot.Points) > state.MaximumPoints)
            {
                return null;
            }
            List<TournamentPilot> verified = [];
            foreach (var pilot in members)
            {
                if (
                    pilot.LocationId != match.SystemId
                    || pilot.Errors.Length != 0
                    || live.CombatPresence?.FindOnline(match.SystemId, pilot.ShipId) is not { ConnectionId: > 0 } contact
                    || requireRange && contact.Position.DistanceTo(arena.Center) > arena.Settings.RadiusMeters
                )
                {
                    return null;
                }
                verified.Add(pilot with { ConnectionId = contact.ConnectionId });
            }
            return verified.ToArray();
        }
    }

    private static TournamentTeamState LockRoster(TournamentTeamState team, IReadOnlyList<long> requested)
    {
        if (requested.Count == 0 || !team.Pilots.Order().SequenceEqual(requested.Order()))
        {
            throw new InvalidDataException("Refresh the team before confirming its current roster.");
        }
        return team with { Locked = true };
    }

    private static TournamentTeamState Ban(TournamentMatchState state, TournamentTeamState team, TournamentAction.Ban change)
    {
        if (!state.ShipPoints.ContainsKey(change.ShipTypeId))
        {
            throw new InvalidDataException("Choose a hull from the tournament's allowed ship list.");
        }
        if (change.Remove)
        {
            return team with { Bans = team.Bans.Remove(change.ShipTypeId) };
        }
        if (team.Bans.Contains(change.ShipTypeId))
        {
            return team;
        }
        if (team.Bans.Length >= state.BansPerTeam)
        {
            throw new InvalidDataException("This team has used its ban allowance.");
        }
        return team with { Bans = team.Bans.Add(change.ShipTypeId) };
    }

    private static TournamentMatchState EditTeam(
        TournamentMatchState match,
        TournamentSide side,
        Func<TournamentTeamState, TournamentTeamState> edit
    ) => side == TournamentSide.Red ? match with { Red = edit(match.Red) } : match with { Blue = edit(match.Blue) };

    private static TournamentMatchState EditRoster(
        TournamentMatchState match,
        TournamentSide side,
        Func<TournamentTeamState, TournamentTeamState, TournamentTeamState> edit
    ) => side == TournamentSide.Red ? match with { Red = edit(match.Red, match.Blue) } : match with { Blue = edit(match.Blue, match.Red) };

    private ImmutableArray<long> FleetRoster(
        WorldAction world,
        TournamentMatchState state,
        TournamentTeamState team,
        TournamentTeamState other
    )
    {
        var captain = RequirePilot(world, team.Definition, team.Definition.CaptainId);
        return
        [
            .. fleets
                .Fleetmates(captain.Id)
                .Select(member => member.Id)
                .Prepend(captain.Id)
                .Distinct()
                .Select(id => Pilot(world, team.Definition, id))
                .OfType<Pilot>()
                .Where(pilot => !AccountOnTeam(world, other, pilot.AccountId))
                .DistinctBy(pilot => pilot.AccountId)
                .Take(state.MaximumPilots)
                .Select(pilot => pilot.Id),
        ];
    }

    private static TournamentTeamState ChangePilot(
        WorldAction world,
        TournamentMatchState state,
        TournamentTeamState team,
        TournamentTeamState other,
        TournamentAction.ChangePilot change
    )
    {
        if (change.PilotId == team.Definition.CaptainId)
        {
            throw new InvalidDataException("The host's registered captain remains on this team.");
        }
        if (!change.Add)
        {
            return team with { Pilots = team.Pilots.Remove(change.PilotId) };
        }
        var pilot = RequirePilot(world, team.Definition, change.PilotId);
        if (
            !team.Locked
            || team.Pilots.Length >= state.MaximumPilots
            || AccountOnTeam(world, team, pilot.AccountId)
            || AccountOnTeam(world, other, pilot.AccountId)
        )
        {
            throw new InvalidDataException("Add a distinct team pilot to a locked roster with an open slot.");
        }
        return team with { Pilots = team.Pilots.Add(pilot.Id) };
    }

    private static bool AccountOnTeam(WorldAction world, TournamentTeamState team, long account) =>
        team.Pilots.Any(id => world.Pilots.Find(id)?.AccountId == account);

    private static Pilot RequirePilot(WorldAction world, TournamentTeamSettings team, long id) =>
        Pilot(world, team, id) ?? throw new InvalidDataException("The pilot must belong to the registered team corporation.");

    private static Pilot? Pilot(WorldAction world, TournamentTeamSettings team, long id) =>
        world.Pilots.Find(id) is { AccountId: > 0 } pilot
        && team.CorporationId == pilot.CorporationId
        && world.Set<SavedCharacterDeletion>().Find(id)?.DeletedAt is null
            ? pilot
            : null;

    private static SavedTournamentMatch? Find(WorldAction world, int systemId, long matchId) =>
        world.Set<SavedTournamentMatch>().Find(matchId) is { } row && row.SystemId == systemId ? row : null;

    private static IEnumerable<SavedTournamentMatch> Matches(WorldAction world) => world.Set<SavedTournamentMatch>().AsEnumerable();

    private static bool Active(SavedTournamentMatch row) => row.State.Phase < TournamentPhase.Complete;

    private static TournamentMatch Snapshot(WorldAction world, Arena arena, SavedTournamentMatch row)
    {
        var state = row.State;
        var red = state.Phase is TournamentPhase.InProgress or TournamentPhase.Complete
            ? state.RedEntered.ToArray()
            : Team(world, state, TournamentSide.Red);
        var blue = state.Phase is TournamentPhase.InProgress or TournamentPhase.Complete
            ? state.BlueEntered.ToArray()
            : Team(world, state, TournamentSide.Blue);
        return new(row.Id, row.TournamentId, row.SeriesId, row.SystemId, state, red, blue, arena.Settings.Beacons);
    }

    private static TournamentPilot[] Team(WorldAction world, TournamentMatchState state, TournamentSide side)
    {
        var (team, _) = Teams(state, side);
        var flagship = state.Flagships.GetValueOrDefault(side);
        List<TournamentPilot> roster = [];
        foreach (long id in team.Pilots)
        {
            if (world.Pilots.Find(id) is not { } pilot || world.Ships.Find(pilot.ActiveShipId) is not { } ship)
            {
                continue;
            }
            List<string> errors = [];
            if (Pilot(world, team.Definition, id) is null)
            {
                errors.Add("Pilot no longer belongs to this team corporation");
            }
            if (!state.ShipPoints.TryGetValue(ship.TypeId, out int points))
            {
                errors.Add("Hull unavailable under this tournament rule set");
            }
            if (Banned(state, ship.TypeId) && flagship != new TournamentFlagship(id, ship.Id, ship.TypeId))
            {
                errors.Add(BannedHullError);
            }
            long location = world.Positions.Find(ship.Id)?.SystemId is int systemId ? systemId : ship.DockedLocationId;
            roster.Add(new(id, ship.TypeId, ship.Id, location, points, errors.ToArray()));
        }
        return roster.ToArray();
    }

    private TournamentMatchState ApproveFlagship(WorldAction world, SavedTournamentMatch row, TournamentAction.OverrideError exception)
    {
        var state = row.State;
        var side = state.Red.Pilots.Contains(exception.PilotId) ? TournamentSide.Red : TournamentSide.Blue;
        var pilot = Team(world, state, side).SingleOrDefault(member => member.Id == exception.PilotId);
        if (
            Rules(row.TournamentId)?.AllowBannedFlagships != true
            || exception.Error != BannedHullError
            || pilot?.Errors is not [BannedHullError]
            || state.Flagships.ContainsKey(side)
        )
        {
            throw new InvalidDataException("This pilot does not qualify for the team's permitted flagship exception.");
        }
        return state with { Flagships = state.Flagships.Add(side, new(pilot.Id, pilot.ShipId, pilot.ShipTypeId)) };
    }

    private static bool Banned(TournamentMatchState state, int type) => state.Red.Bans.Contains(type) || state.Blue.Bans.Contains(type);

    private static FrozenDictionary<int, TournamentSettings> ValidateRules(TournamentHostOptions options, WorldDatabase database)
    {
        if (
            options.Tournaments is null
            || options.Arenas is null
            || options.RefereeAccounts is null
            || options.RefereeAccounts.Any(account => account <= 0)
        )
        {
            throw new InvalidDataException("The tournament host file requires referee, arena and tournament lists.");
        }
        foreach (var rule in options.Tournaments)
        {
            if (
                rule.Id <= 0
                || string.IsNullOrWhiteSpace(rule.Name)
                || rule.Name.Length > 80
                || rule.MaximumPoints is < 1 or > 1000
                || rule.MaximumPilots is < 1 or > 12
                || rule.BansPerTeam is < 0 or > 12
                || rule.MatchSeconds is not (120 or 300 or 360 or 420 or 480 or 540 or 600)
                || rule.OvertimeSeconds is < 0 or > 300
                || rule.OvertimeSeconds % 60 != 0
                || rule.ShipPoints is not { Count: > 0 }
                || rule.ShipPoints.Any(item =>
                    database.Catalog.Items.GetValueOrDefault(item.Key)?.CategoryId != ShipCategory
                    || item.Value < 1
                    || item.Value > rule.MaximumPoints
                )
                || rule.Series is not { Length: > 0 }
                || rule.Series.Select(series => series.Id).Distinct().Count() != rule.Series.Length
                || rule.Series.Any(series =>
                    series.Id < 0
                    || !ValidTeam(series.Red)
                    || !ValidTeam(series.Blue)
                    || series.Red.CorporationId == series.Blue.CorporationId
                    || series.Red.CaptainId == series.Blue.CaptainId
                )
            )
            {
                throw new InvalidDataException("A provisioned tournament has invalid rules or teams.");
            }
        }
        if (options.Tournaments.Select(tournament => tournament.Id).Distinct().Count() != options.Tournaments.Length)
        {
            throw new InvalidDataException("A tournament ID can only be provisioned once.");
        }
        return options.Tournaments.ToFrozenDictionary(rule => rule.Id);
    }

    private static bool ValidTeam(TournamentTeamSettings team) =>
        team.CorporationId > 0 && team.CaptainId > 0 && !string.IsNullOrWhiteSpace(team.Name) && team.Name.Length <= 80;

    private static FrozenDictionary<int, Arena> LoadArenas(TournamentHostOptions options, WorldDatabase database)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        Dictionary<int, Arena> arenas = [];
        foreach (var arena in options.Arenas)
        {
            if (
                arena.SystemId is < 30_000_000 or >= 31_000_000
                || arena.RadiusMeters is < 1000 or > 1_000_000
                || arena.Beacons is not { Length: > 0 }
                || !arena.Beacons.Contains(arena.CenterBeaconId)
                || arena.Beacons.Distinct().Count() != arena.Beacons.Length
                || arenas.ContainsKey(arena.SystemId)
            )
            {
                throw new InvalidDataException("An arena requires a unique system, radius and published approach anchors.");
            }
            var anchors = SystemObjects
                .Geometry(catalog, arena.SystemId)
                .Where(item => arena.Beacons.Contains(item.Id))
                .ToDictionary(item => item.Id);
            if (anchors.Count != arena.Beacons.Length || !anchors.TryGetValue(arena.CenterBeaconId, out var center))
            {
                throw new InvalidDataException("The arena anchors must belong to the published solar system.");
            }
            if (
                arena.StagingStations is { } staging
                && (staging.Distinct().Count() != staging.Length || staging.Any(id => catalog.FindStation(id) is null))
            )
            {
                throw new InvalidDataException("Tournament staging requires published NPC stations.");
            }
            ValidateTeamBeacons(arena.RedBeacons, anchors);
            ValidateTeamBeacons(arena.BlueBeacons, anchors);
            arenas.Add(arena.SystemId, new(arena, center.Position, anchors.ToFrozenDictionary()));
        }
        return arenas.ToFrozenDictionary();
    }

    private static void ValidateTeamBeacons(long[]? beacons, IReadOnlyDictionary<long, StaticSpaceObject> anchors)
    {
        if (
            beacons is not null
            && (beacons.Length is < 1 or > 4 || beacons.Distinct().Count() != beacons.Length || beacons.Any(id => !anchors.ContainsKey(id)))
        )
        {
            throw new InvalidDataException("A team needs one to four distinct published arena anchors.");
        }
    }

    private Arena RequireArena(int systemId) =>
        _arenas.Value.GetValueOrDefault(systemId) ?? throw new InvalidDataException("Choose a published tournament arena.");

    private LiveWorld Resident() =>
        LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Hosted tournaments require the resident world.");
}
