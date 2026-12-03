using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Data.World.Tournaments;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Tournaments;
using Eden.World.Runtime.Economy;

namespace Eden.World.Tournaments;

internal sealed partial class TournamentStore
{
    private static TournamentMatchState CleanupGrid(WorldAction world, SavedTournamentMatch match, Arena arena)
    {
        var state = match.State;
        if (state.StartsAt is not long starts || state.EndsAt is not long ends)
        {
            throw new InvalidDataException("The match has no recorded combat interval to clean up.");
        }
        foreach (var (team, opponent) in new[] { (state.RedEntered, state.BlueEntered), (state.BlueEntered, state.RedEntered) })
        {
            var opponents = opponent.Select(pilot => pilot.Id).ToHashSet();
            foreach (var entrant in team)
            {
                if (
                    world.Set<ShipLoss>().Find(entrant.ShipId) is { AttackerPilotId: long attacker } loss
                    && opponents.Contains(attacker)
                    && loss.PilotId == entrant.Id
                    && loss.SystemId == match.SystemId
                    && loss.Time >= starts
                    && loss.Time <= ends
                    && OnGrid(new(loss.X, loss.Y, loss.Z))
                    && world.Set<WorldWreck>().Find(WreckDefinitions.FirstPlayerWreckId + entrant.ShipId) is { } wreck
                    && wreck.ShipId == loss.ShipId
                    && wreck.OwnerId == entrant.Id
                    && wreck.SystemId == match.SystemId
                    && wreck.CreatedAt == loss.Time
                    && OnGrid(new(wreck.X, wreck.Y, wreck.Z))
                    && !world.Filter<OwnedItem>(item => item.LocationId == wreck.Id).Any()
                    && !world.Ships.Any(ship => ship.StoredInId == wreck.Id)
                )
                {
                    world.Remove(wreck);
                }
            }
        }
        return state;

        bool OnGrid(SpacePosition point) => point.DistanceTo(arena.Center) <= arena.Settings.RadiusMeters;
    }
}
