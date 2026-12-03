using System.Collections.Concurrent;
using Eden.Data.World.Tournaments;
using Eden.Gameplay.Tournaments;
using Eden.World.Runtime.Economy;

namespace Eden.World.Tournaments;

internal sealed partial class TournamentStore
{
    // The native autobanning prompt stays open for 60 seconds. Captain offers reuse that hosted time limit.
    private const long OfferDuration = 60 * TimeSpan.TicksPerSecond;
    private const string OfferSequence = "HostedTournamentOffer";
    private readonly ConcurrentDictionary<long, TournamentOffer> _offers = new();
    private long _nextOfferExpiry = long.MaxValue;

    public TournamentOffer? PendingOffer(long pilotId) =>
        _rules.Count != 0 && _offers.TryGetValue(pilotId, out var offer) && offer.Identity.ExpiresAt > Now ? offer : null;

    public void AcceptCaptain(long pilotId, long offerId) =>
        Respond<TournamentOffer.Captain>(
            pilotId,
            offerId,
            TournamentPhase.Pregame,
            (world, state, offer) =>
                EditRoster(
                    state,
                    offer.Identity.Side,
                    (team, other) =>
                    {
                        var captain = RequireNewCaptain(world, team, other, pilotId);
                        var revised = team with { Definition = team.Definition with { CaptainId = captain.Id } };
                        return revised with { Pilots = FleetRoster(world, state, revised, other) };
                    }
                )
        );

    public void SubmitBans(long pilotId, long offerId, int[] shipTypes) =>
        Respond<TournamentOffer.Bans>(
            pilotId,
            offerId,
            TournamentPhase.Banning,
            (world, state, offer) =>
            {
                var side = offer.Identity.Side;
                var (own, other) = Teams(state, side);
                RequireBanningPilot(world, own, other, pilotId);
                if (shipTypes.Length > offer.Quantity || shipTypes.Distinct().Count() != shipTypes.Length)
                {
                    throw new InvalidDataException("Select up to the permitted number of distinct tournament hulls.");
                }
                return EditTeam(state, side, team => shipTypes.Aggregate(team, (current, type) => Ban(state, current, new(side, type))));
            }
        );

    private void Respond<T>(
        long pilotId,
        long offerId,
        TournamentPhase phase,
        Func<WorldAction, TournamentMatchState, T, TournamentMatchState> response
    )
        where T : TournamentOffer
    {
        if (PendingOffer(pilotId) is not T requested || requested.Identity.Id != offerId)
        {
            throw new InvalidDataException("No matching tournament request is pending for this pilot.");
        }
        var details = requested.Identity;
        using var world = Resident().Economy.Begin(new(systems: [details.SystemId], pilots: [pilotId]));
        if (
            PendingOffer(pilotId)?.Identity.Id != offerId
            || !CanBind(details.SystemId)
            || Find(world, details.SystemId, details.MatchId) is not { } row
            || row.State.Phase != phase
        )
        {
            throw new InvalidDataException("This tournament request is no longer available.");
        }
        var state = row.State;
        row.State = response(world, state, requested) with { Revision = state.Revision + 1 };
        world.AfterCommit(() => _offers.TryRemove(pilotId, out _));
        world.Commit();
    }

    private TournamentMatchState NominateCaptain(WorldAction world, SavedTournamentMatch row, TournamentAction.NominateCaptain request)
    {
        var state = row.State;
        var (own, other) = Teams(state, request.Side);
        RequireNewCaptain(world, own, other, request.PilotId);
        RequireNoOffers(row.Id, request.PilotId, request.Side);
        var offer = OfferIdentity(world, row, request.Side, request.PilotId, Now + OfferDuration);
        SendOffer(world, new TournamentOffer.Captain(offer, request.RefereeId));
        return state;
    }

    private TournamentMatchState RequestBans(WorldAction world, SavedTournamentMatch row, TournamentAction.RequestBans request)
    {
        var state = row.State;
        var red = RequireBanningPilot(world, state.Red, state.Blue, request.RedPilotId);
        var blue = RequireBanningPilot(world, state.Blue, state.Red, request.BluePilotId);
        if (
            request.TournamentId != row.TournamentId
            || red.AccountId == blue.AccountId
            || request.Quantity < 1
            || request.Quantity + Math.Max(state.Red.Bans.Length, state.Blue.Bans.Length) > state.BansPerTeam
        )
        {
            throw new InvalidDataException("Choose separate team representatives and a quantity within both remaining ban allowances.");
        }
        RequireNoOffers(row.Id, red.Id, TournamentSide.Red);
        RequireNoOffers(row.Id, blue.Id, TournamentSide.Blue);
        long deadline = Now + OfferDuration;
        var redOffer = OfferIdentity(world, row, TournamentSide.Red, red.Id, deadline);
        var blueOffer = OfferIdentity(world, row, TournamentSide.Blue, blue.Id, deadline);
        SendOffer(world, new TournamentOffer.Bans(redOffer, row.TournamentId, request.Quantity, state.Red.Bans, state.Blue.Bans));
        SendOffer(world, new TournamentOffer.Bans(blueOffer, row.TournamentId, request.Quantity, state.Blue.Bans, state.Red.Bans));
        return state;
    }

    private static Eden.Data.World.Characters.Pilot RequireBanningPilot(
        WorldAction world,
        TournamentTeamState own,
        TournamentTeamState other,
        long pilotId
    )
    {
        var pilot = RequirePilot(world, own.Definition, pilotId);
        if (AccountOnTeam(world, other, pilot.AccountId))
        {
            throw new InvalidDataException("The pilot account is already on the opposing team.");
        }
        return pilot;
    }

    private static Eden.Data.World.Characters.Pilot RequireNewCaptain(
        WorldAction world,
        TournamentTeamState own,
        TournamentTeamState other,
        long pilotId
    )
    {
        if (own.Locked || own.Definition.CaptainId == pilotId)
        {
            throw new InvalidDataException("Nominate a different pilot on an unlocked team.");
        }
        return RequireBanningPilot(world, own, other, pilotId);
    }

    private void RequireNoOffers(long matchId, long pilotId, TournamentSide side)
    {
        long now = Now;
        if (
            PendingOffer(pilotId) is not null
            || _offers.Values.Any(offer =>
                offer.Identity.MatchId == matchId && offer.Identity.Side == side && offer.Identity.ExpiresAt > now
            )
        )
        {
            throw new InvalidDataException("A tournament request is already pending for this pilot or team.");
        }
    }

    private static (TournamentTeamState Own, TournamentTeamState Other) Teams(TournamentMatchState state, TournamentSide side) =>
        side == TournamentSide.Red ? (state.Red, state.Blue) : (state.Blue, state.Red);

    private static TournamentOfferIdentity OfferIdentity(
        WorldAction world,
        SavedTournamentMatch row,
        TournamentSide side,
        long pilotId,
        long deadline
    ) => new(world.Next(OfferSequence), row.SystemId, row.Id, side, pilotId, deadline);

    private void SendOffer(WorldAction world, TournamentOffer offer) =>
        world.AfterCommit(() =>
        {
            _offers[offer.Identity.PilotId] = offer;
            Volatile.Write(ref _nextOfferExpiry, Math.Min(_nextOfferExpiry, offer.Identity.ExpiresAt));
        });

    private void CloseOffers(WorldAction world, long matchId) =>
        RemoveOffers(world, _offers.Values.Where(offer => offer.Identity.MatchId == matchId));

    private void ExpireOffers(WorldAction world, long now)
    {
        if (now < _nextOfferExpiry)
        {
            return;
        }
        var offers = _offers.Values;
        RemoveOffers(world, offers.Where(offer => offer.Identity.ExpiresAt <= now));
        long next = offers
            .Where(offer => offer.Identity.ExpiresAt > now)
            .Select(offer => offer.Identity.ExpiresAt)
            .DefaultIfEmpty(long.MaxValue)
            .Min();
        world.AfterCommit(() => Volatile.Write(ref _nextOfferExpiry, next));
    }

    private void RemoveOffers(WorldAction world, IEnumerable<TournamentOffer> offers)
    {
        var pilots = offers.Select(offer => offer.Identity.PilotId).ToArray();
        if (pilots.Length != 0)
        {
            world.AfterCommit(() =>
            {
                foreach (long pilot in pilots)
                {
                    _offers.TryRemove(pilot, out _);
                }
            });
        }
    }
}
