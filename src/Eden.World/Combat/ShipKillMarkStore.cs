using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Ships;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Combat;

[Injectable]
internal sealed class ShipKillMarkStore(WorldDatabase database) : IShipKillMarks
{
    public int Count(long shipId)
    {
        var economy = LiveWorld.Find(database.Path)?.Economy ?? throw new InvalidDataException("The resident world is unavailable.");
        return economy.Inspect(world => world.Set<SavedShipKillMarks>().Find(shipId)?.PlayerKills ?? 0);
    }

    internal static void Award(WorldAction world, CatalogDbContext catalog, Pilot victim, Ship lostHull, CombatParty attacker)
    {
        if (
            attacker.CharacterId is not long killer
            || killer == victim.Id
            || attacker.CorporationId == victim.CorporationId
            || attacker.EntityId == lostHull.Id
            || world.Ships.Find(attacker.EntityId) is not { } killerHull
            || killerHull.OwnerId != killer
            || !ShipKillMarkRules.EligibleVictim((HullClass)catalog.RequireItem(lostHull.TypeId).GroupId)
        )
        {
            return;
        }

        var marks = world.Set<SavedShipKillMarks>().Find(killerHull.Id);
        if (marks is null)
        {
            world.Add(new SavedShipKillMarks { ShipId = killerHull.Id, PlayerKills = 1 });
        }
        else if (marks.PlayerKills < ShipKillMarkRules.Maximum)
        {
            marks.PlayerKills++;
        }
    }
}
