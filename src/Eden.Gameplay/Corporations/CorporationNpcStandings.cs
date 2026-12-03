using Eden.Gameplay.Characters;

namespace Eden.Gameplay.Corporations;

public sealed record CorporationNpcStandings(int CorporationId, IReadOnlyList<NpcStanding> Values);

public sealed record CorporationStandingContribution(long MemberId, double Value);

public interface ICorporationNpcStandings
{
    CorporationNpcStandings Read(long actorId);
    IReadOnlyList<CorporationStandingContribution> Composition(long actorId, long sourceId, int corporationId);
}
