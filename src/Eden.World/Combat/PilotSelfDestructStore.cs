using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Docking;
using Eden.World.Exploration;
using Eden.World.Fittings;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Combat;

[Injectable]
internal sealed class PilotSelfDestructStore(
    WorldDatabase database,
    TimeProvider clock,
    SqliteWorld lookup,
    PilotLossSettlement losses,
    IPilotDamageEvents damageEvents,
    AbyssalStore abyssal,
    IPilotCombatPresence? presence = null
) : IPilotSelfDestruct
{
    public bool Complete(long pilotId, long shipId, int systemId)
    {
        using WorldActionScope scope = new(
            database,
            select: world =>
                new(pilots: PilotInteractionHistoryStore.DamagePilots(world, shipId).Select(p => p.Id).Append(pilotId), systems: [systemId])
        );
        var world = scope.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (
            world.Pilots.Find(pilotId) is not { ActiveShip: { Position: { } position } ship } pilot
            || pilot.ActiveShipId != shipId
            || ship.OwnerId != pilotId
            || CrimewatchPersistence.System(catalog, ship) != systemId
            || world.Set<ShipLoss>().Find(shipId) is not null
            || world.Set<SavedLogoff>().Find(pilotId) is not null
        )
        {
            return false;
        }

        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        var attacker = FindAttacker(world, pilotId, shipId, systemId, now);
        if (AbyssalRules.IsSystem(systemId))
        {
            if (!abyssal.TrySelfDestruct(world, catalog, pilot, shipId, systemId, now, attacker))
            {
                return false;
            }
        }
        else
        {
            var defense = ShipHealth.DefenseFrom(PilotFittingStore.ShipAttributes(world, catalog, pilot));
            var loss = losses.Apply(world, catalog, pilot, shipId, systemId, position, now, attacker);
            var replacement = lookup.FindPilot(world, pilot.AccountId, pilotId)!;
            var damage = new PilotDamage(
                pilotId,
                attacker?.CharacterId ?? 0,
                attacker?.EntityId ?? 0,
                new(shipId, defense, new(0, 0, 0)),
                DamageVector.None,
                0,
                0,
                0,
                false,
                replacement,
                loss.Insurance
            )
            {
                Cause = PilotDamageCause.SelfDestruct,
                InventoryChanges = loss.Changes,
            };
            world.AfterCommit(() => damageEvents.Publish(damage));
        }
        scope.Commit();
        return true;
    }

    private CombatParty? FindAttacker(WorldAction world, long pilotId, long shipId, int systemId, long now)
    {
        // Inferno 1.2 attributes the loss to the strongest recent aggressor still in this system.
        if (presence is null || world.Set<SavedCrimewatch>().Find(pilotId)?.Timers().Pvp.Running(now) != true)
        {
            return null;
        }
        return PilotInteractionHistoryStore
            .DamageContributions(world, shipId)
            .Where(party =>
                party.CharacterId is long id
                && id != pilotId
                && party.Damage > 0
                && world.Set<SavedPilotHostility>().Find(party.EntityId, shipId)?.ExpiresAt > now
            )
            .GroupBy(party => party.CharacterId!.Value)
            .Where(group =>
                world.Pilots.Find(group.Key) is { ActiveShip.Position: not null } attacker
                && presence.FindArea(systemId, attacker.ActiveShipId) is not null
            )
            .OrderByDescending(group => group.Sum(party => party.Damage))
            .ThenBy(group => group.Key)
            .FirstOrDefault()
            ?.OrderByDescending(party => party.Damage)
            .ThenBy(party => party.EntityId)
            .First();
    }
}
