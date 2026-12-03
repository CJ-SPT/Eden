using System.Collections.Concurrent;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Tournaments;

namespace Eden.Protocol.Flight;

internal sealed partial class SharedSpace : ITournamentTelemetryPresence
{
    private readonly ConcurrentDictionary<long, TournamentTravelSession> _tournamentSessions = new();
    private readonly ConcurrentDictionary<long, TournamentArrival> _tournamentArrivals = new();

    public TournamentTravelSession? Session(long pilotId) => _tournamentSessions.GetValueOrDefault(pilotId);

    public SpacePosition? TournamentPosition(int systemId, long shipId) =>
        _ships.TryGetValue(shipId, out var contact)
        && contact.Pilot.SystemId == systemId
        && contact.Warp is null
        && contact.DepartureGate is null
            ? contact.Pilot.Position
            : null;

    internal void TrackTournament(TournamentTravelSession session)
    {
        if (
            _tournamentSessions.TryGetValue(session.PilotId, out var previous)
            && (previous == session || previous.ConnectionId > session.ConnectionId)
        )
        {
            return;
        }
        var registered = _tournamentSessions.AddOrUpdate(
            session.PilotId,
            session,
            (_, prior) => prior.ConnectionId > session.ConnectionId ? prior : session
        );
        if (
            registered == session
            && previous is not null
            && (previous.ShipId != session.ShipId || previous.ConnectionId != session.ConnectionId)
        )
        {
            _ = TakeTournament(previous.ShipId, previous.ConnectionId);
        }
    }

    internal void ForgetTournament(long pilot, long ship, long connection)
    {
        if (_tournamentSessions.TryGetValue(pilot, out var session) && session.ConnectionId == connection)
        {
            _tournamentSessions.TryRemove(new KeyValuePair<long, TournamentTravelSession>(pilot, session));
        }
        _ = TakeTournament(ship, connection);
    }

    public void Deliver(TournamentArrival arrival)
    {
        RunMotion(
            arrival.OriginSystem,
            () =>
            {
                long ship = arrival.Pilot.ShipId;
                using var motion = EnterMotion(systemId: arrival.OriginSystem);
                if (
                    Session(arrival.Pilot.PilotId) is not { } session
                    || session.ConnectionId != arrival.ConnectionId
                    || session.ShipId != ship
                    || session.SystemId != arrival.OriginSystem
                    || session.LocationId != arrival.OriginLocation
                )
                {
                    return;
                }
                if (SystemFor(ship) == arrival.OriginSystem)
                {
                    LeaveOwned(ship);
                }
                _tournamentArrivals[ship] = arrival;
            },
            nameof(Deliver)
        );
    }

    internal TournamentArrival? TakeTournament(long ship, long connection) =>
        _tournamentArrivals.TryGetValue(ship, out var arrival)
        && arrival.ConnectionId == connection
        && _tournamentArrivals.TryRemove(new KeyValuePair<long, TournamentArrival>(ship, arrival))
            ? arrival
            : null;
}
