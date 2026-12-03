using System.Collections.Immutable;

namespace Eden.Gameplay.Tournaments;

public sealed record TournamentOfferIdentity(long Id, int SystemId, long MatchId, TournamentSide Side, long PilotId, long ExpiresAt);

public abstract record TournamentOffer(TournamentOfferIdentity Identity)
{
    public sealed record Captain(TournamentOfferIdentity Details, long RefereeId) : TournamentOffer(Details);

    public sealed record Bans(
        TournamentOfferIdentity Details,
        int TournamentId,
        int Quantity,
        ImmutableArray<int> OwnBans,
        ImmutableArray<int> OtherBans
    ) : TournamentOffer(Details);
}
