using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Drones;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Drones;

internal sealed partial class PilotDroneStore
{
    private static Pilot? FindVictim(WorldAction world, CatalogDbContext catalog, Pilot source, long ship, int system, long now)
    {
        var victim = world.Filter<Pilot>(p => p.ActiveShipId == ship).SingleOrDefault();
        return
            victim is null
            || victim.Id == source.Id
            || victim.ActiveShip.Position is null
            || CrimewatchPersistence.System(catalog, victim.ActiveShip) != system
            || world.Set<ShipLoss>().Any(l => l.ShipId == ship)
            || world.Set<SavedLogoff>().Find(victim.Id) is { } logoff && logoff.ExpiresAt <= now
            ? null
            : victim;
    }

    private PilotCombatPresence? FindContact(WorldAction world, Pilot victim, int system, long now)
    {
        if (presence.FindOnline(system, victim.ActiveShipId) is { } online)
        {
            return online;
        }
        var offline = world.Set<SavedLogoff>().Find(victim.Id);
        return
            offline is not null
            && offline.ShipId == victim.ActiveShipId
            && offline.SystemId == system
            && offline.ExpiresAt > now
            && victim.ActiveShip.Position is { } position
            ? new(victim.ActiveShipId, new(position.X, position.Y, position.Z), SpacePosition.Zero)
            : null;
    }

    private IEnumerable<long> AutomaticTargets(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot source,
        long commandedAt,
        int system,
        double range,
        long now
    )
    {
        var attackers = world
            .Set<SavedPilotHostility>()
            .Where(h => h.TargetShipId == source.ActiveShipId && h.ExpiresAt > now && h.LastAttackAt > commandedAt)
            .Select(h => h.SourceShipId)
            .ToArray();
        foreach (long id in attackers)
        {
            var victim = FindVictim(world, catalog, source, id, system, now);
            if (
                victim is null
                || FindContact(world, victim, system, now) is not { } contact
                || Position(source.ActiveShip.Position!).DistanceTo(contact.Position) > range
            )
            {
                continue;
            }
            try
            {
                _ = CrimewatchPersistence.CheckPlayer(world, catalog, source, victim, system, now);
            }
            catch (InvalidDataException)
            {
                continue;
            }
            yield return id;
        }
    }

    private sealed record FighterCompanionTarget(WorldDrone Row, DroneContact Contact, Pilot Owner);

    private static FighterCompanionTarget? FighterTarget(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot source,
        long id,
        int system,
        long now
    )
    {
        if (
            world.Set<WorldDrone>().Find(id) is not { } row
            || row.SystemId != system
            || row.PilotId == source.Id
            || IsRecallWarping(row)
            || world.Set<OwnedItem>().Find(row.ItemId) is null
            || world.Pilots.Find(row.PilotId) is not { } owner
        )
        {
            return null;
        }
        var contact = Contact(world, catalog, row, now);
        return contact.Health.Remaining.Destroyed ? null : new(row, contact, owner);
    }

    private sealed record PendingDroneDamage(DroneHit Hit, PilotDamage Damage);

    private static CombatParty FighterAttacker(WorldAction world, Pilot pilot, int weapon, SavedStructure? source)
    {
        var party = PilotInteractionHistoryStore.Player(world, pilot, source?.Id ?? pilot.ActiveShipId, weapon);
        return source is null ? party : party with { ShipTypeId = source.TypeId, CorporationId = source.CorporationId };
    }

    private PendingDroneDamage ApplyPilotDamage(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot source,
        Pilot victim,
        WorldDrone drone,
        DroneProfile profile,
        IReadOnlyDictionary<DogmaAttributeId, double> attributes,
        DamageVector damage,
        long now,
        double? shotQuality = null,
        SavedStructure? sourceStructure = null
    )
    {
        long shipId = victim.ActiveShipId;
        var defense = ShipHealth.DefenseFrom(attributes);
        var result = PilotHealthStore.Apply(world, shipId, defense, damage, now);
        long attackerShip = sourceStructure?.Id ?? source.ActiveShipId;
        DroneCombatPersistence.Incoming(world, shipId, attackerShip, now);
        var party = FighterAttacker(world, source, profile.TypeId, sourceStructure);
        PilotInteractionHistoryStore.Damage(world, catalog, victim, party, result.Applied, drone.SystemId!.Value, now);
        var loss = result.Remaining.Destroyed
            ? losses.Apply(world, catalog, victim, shipId, drone.SystemId!.Value, victim.ActiveShip.Position!, now, party)
            : null;
        ShipHealth health = new(shipId, defense, result.Remaining);
        double quality =
            shotQuality
            ?? damage.Total
                / (profile.Damage.Total * (profile.FighterGroup == 0 ? 1 : world.Set<OwnedItem>().Find(drone.ItemId)!.Quantity));
        world.SaveChanges();
        var capsule = result.Remaining.Destroyed ? lookup.FindPilot(world, victim.AccountId, victim.Id)! : null;
        return new(
            new(drone.ItemId, profile.TypeId, shipId, result.Applied, damage, health, quality),
            new(
                victim.Id,
                source.Id,
                attackerShip,
                health,
                damage,
                result.Applied,
                quality,
                profile.TypeId,
                false,
                capsule,
                loss?.Insurance
            )
            {
                InventoryChanges = loss?.Changes ?? [],
            }
        );
    }
}
