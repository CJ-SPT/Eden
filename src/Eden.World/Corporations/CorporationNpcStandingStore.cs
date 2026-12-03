using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.FactionWarfare;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Corporations;

[Injectable]
internal sealed class CorporationNpcStandingStore(WorldDatabase database, TimeProvider clock) : ICorporationNpcStandings
{
    private ResidentEconomy Economy =>
        LiveWorld.Find(database.Path)?.Economy ?? throw new InvalidDataException("The resident world is unavailable.");

    public CorporationNpcStandings Read(long actorId) =>
        Economy.Inspect(world =>
        {
            int corporationId = CurrentCorporation(world, actorId);
            if (world.Set<SavedCorporation>().Find(corporationId) is not { } corporation)
            {
                return new CorporationNpcStandings(corporationId, []);
            }

            var standings = StandingMembers(world, corporation)
                .SelectMany(member => world.Filter<SavedNpcStanding>(standing => standing.PilotId == member.Id))
                .GroupBy(standing => standing.SourceId)
                .OrderBy(group => group.Key)
                .Select(group => new NpcStanding(group.Key, group.Average(standing => standing.Value)))
                .ToArray();
            return new CorporationNpcStandings(corporationId, standings);
        });

    public IReadOnlyList<CorporationStandingContribution> Composition(long actorId, long sourceId, int corporationId) =>
        Economy.Inspect(world =>
        {
            if (sourceId <= 0 || CurrentCorporation(world, actorId) != corporationId)
            {
                throw new InvalidDataException("Read NPC standings for your current corporation.");
            }
            if (world.Set<SavedCorporation>().Find(corporationId) is not { } corporation)
            {
                return Array.Empty<CorporationStandingContribution>();
            }

            var standings = world.Set<SavedNpcStanding>();
            return StandingMembers(world, corporation)
                .Select(member => standings.Find(member.Id, sourceId))
                .OfType<SavedNpcStanding>()
                .OrderByDescending(standing => standing.Value)
                .ThenBy(standing => standing.PilotId)
                .Select(standing => new CorporationStandingContribution(standing.PilotId, standing.Value))
                .ToArray();
        });

    private static int CurrentCorporation(WorldAction world, long actorId) =>
        world.Pilots.Find(actorId)?.CorporationId ?? throw new InvalidDataException("Unknown pilot.");

    private IEnumerable<Pilot> StandingMembers(WorldAction world, SavedCorporation corporation)
    {
        long cutoff = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc() - MilitiaOrganizationRules.StandingMembershipAge.Ticks;
        foreach (var member in world.Pilots.Where(pilot => pilot.CorporationId == corporation.Id).OrderBy(pilot => pilot.Id))
        {
            long joined =
                world
                    .Filter<SavedCorporationEmployment>(entry => entry.PilotId == member.Id)
                    .OrderByDescending(entry => entry.Id)
                    .Select(entry => (long?)entry.StartedAt)
                    .FirstOrDefault()
                ?? Math.Max(member.CreatedAt, corporation.CreatedAt);
            if (joined <= cutoff)
            {
                yield return member;
            }
        }
    }
}
