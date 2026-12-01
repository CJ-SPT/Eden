using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Insurance;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat.Npcs;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Drones;
using Eden.World.Flight;
using Eden.World.Insurance;
using Eden.World.Inventory;
using Eden.World.Loot;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;

namespace Eden.World.Combat;

internal static partial class ShipLossPersistence
{
    internal static InsurancePayout? Apply(
        WorldDbContext world,
        CatalogDbContext catalog,
        Pilot pilot,
        long? npcId,
        long shipId,
        int system,
        FlightPosition position,
        long now,
        IShipLootRoll lootRoll,
        CombatParty? playerAttacker = null
    )
    {
        long pilotId = pilot.Id;
        var action = new SqlWorldAction(world);
        PilotDroneStore.Release(action, pilotId, shipId);
        var old = pilot.ActiveShip;
        var stance = PilotTacticalStanceStore.HiddenModifier(world.Set<OwnedItem>(), old);
        if (stance is not null)
        {
            world.Remove(stance);
        }
        bool concordLoss = npcId is not null && world.Set<WorldNpc>().Find(npcId)?.Role == NpcRole.Concord;
        var moduleIds = world.Set<OwnedItem>().Where(i => i.LocationId == shipId && i.OwnerId == pilotId).Select(i => i.Id).ToArray();
        var items = world
            .Set<OwnedItem>()
            .Where(i => i.OwnerId == pilotId && (i.LocationId == shipId || moduleIds.Contains(i.LocationId)))
            .OrderBy(i => i.Id)
            .AsEnumerable()
            .Where(i => stance is null || i.Id != stance.Id)
            .ToArray();
        var storedShips = world.Ships.Where(s => s.OwnerId == pilotId && s.StoredInId == shipId).OrderBy(s => s.Id).ToArray();
        var escape = concordLoss ? null : LaunchEscapeFrigate(action, catalog, old, storedShips, system, position, now);
        if (escape is not null)
        {
            storedShips = storedShips.Where(s => s.Id != escape.Id).ToArray();
        }
        var storedManifests = IncludeEscapeHull(storedShips.Select(s => ShipStoragePersistence.Manifest(world, s)), escape);
        string storedManifest = JsonSerializer.Serialize(storedManifests);
        string manifest = JsonSerializer.Serialize(items);
        var survivors = items.Where(i => !InventoryDefinitions.IsRigSlot(i.FlagId) && lootRoll.Survives()).Select(i => i.Id).ToHashSet();
        foreach (var stored in storedShips)
        {
            if (lootRoll.Survives())
            {
                survivors.Add(stored.Id);
            }
        }
        var replacement = escape ?? CreateCapsule(action, catalog, old, system, position);
        world
            .Set<ShipLoss>()
            .Add(
                new()
                {
                    ShipId = shipId,
                    PilotId = pilotId,
                    NpcId = npcId,
                    AttackerPilotId = playerAttacker?.CharacterId,
                    CapsuleId = replacement.Id,
                    TypeId = old.TypeId,
                    SystemId = system,
                    Time = now,
                    Name = old.Name,
                    ItemsJson = manifest,
                    StoredShipsJson = storedManifest,
                    DroppedItemIdsJson = JsonSerializer.Serialize(survivors.Order()),
                    X = position.X,
                    Y = position.Y,
                    Z = position.Z,
                }
            );
        // Snapshot original locations and fitted flags before wreck creation
        // moves surviving inventory into loose cargo.
        var reportItems = PilotInteractionHistoryStore.LostShipItems(shipId, items, storedManifests, survivors);
        PilotInteractionHistoryStore.Destroyed(
            world,
            pilotId,
            $"ship:{shipId}",
            now,
            system,
            PilotInteractionHistoryStore.Player(world, pilot, shipId),
            playerAttacker ?? PilotInteractionHistoryStore.Npc(world.Set<WorldNpc>().Find(npcId)!),
            reportItems,
            shareWithAttackers: true
        );
        var wreck = WreckStore.CreatePlayer(world, catalog, old, pilot, system, now, items, survivors);
        foreach (var stored in storedShips)
        {
            if (survivors.Contains(stored.Id))
            {
                stored.StoredInId = wreck.Id;
                stored.StorageFlagId = (int)InventoryFlag.Cargo;
            }
            else
            {
                ShipStoragePersistence.Destroy(world, stored);
            }
        }
        PilotTaskTrackingStore.Record(world, catalog, pilotId, now, TaskEvents.ShipLost);
        InsurancePayout? insurance = null;
        if (concordLoss)
        {
            PilotInsuranceStore.VoidRemovedHull(world, shipId);
        }
        else
        {
            insurance = PilotInsuranceStore.SettleLoss(world, catalog, old, now);
        }
        if (world.Set<SavedConcordResponse>().Find(shipId) is { CompletedAt: null } response)
        {
            ConcordPersistence.Complete(world, response, now);
        }
        pilot.ActiveShip = replacement;
        pilot.ActiveShipId = replacement.Id;
        if (world.Set<SavedLogoff>().Find(pilotId) is { } logoff)
        {
            logoff.ShipId = replacement.Id;
        }
        // Satisfy the active-ship FK before deleting the old hull. Both saves
        // belong to this transaction and roll back the replacement together with the loss.
        world.SaveChanges();
        world.Remove(old);
        return insurance;
    }

    internal static Ship? LaunchEscapeFrigate(
        WorldAction world,
        CatalogDbContext catalog,
        Ship carrier,
        Ship[] storedShips,
        int system,
        FlightPosition position,
        long now
    )
    {
        const int flag = (int)InventoryFlag.FrigateEscapeBay;
        if (storedShips.Length == 0 || AbyssalRules.IsSystem(system))
        {
            return null;
        }
        var candidates = storedShips.Where(ship => ship.StorageFlagId == flag).Take(2).ToArray();
        if (
            candidates is not [var hull]
            || hull.OwnerId != carrier.OwnerId
            || world.Positions.Find(hull.Id) is not null
            || catalog.FittingType(hull.TypeId) is null
            || ShipHoldRules.Capacity(flag, catalog.FittingAttributes(carrier.TypeId)) < 1
        )
        {
            return null;
        }
        if (!ShipHoldRules.Definition(flag)!.Allows(PilotFleetStore.Read(catalog, hull)))
        {
            return null;
        }
        try
        {
            PilotSkillReader.CheckRequirements(world, catalog, carrier.OwnerId, hull.TypeId);
        }
        catch (InvalidDataException)
        {
            return null;
        }
        hull.StoredInId = null;
        hull.StorageFlagId = (int)InventoryFlag.Hangar;
        // Position the inactive hull before changing the pilot's active ship, as in in-space maintenance boarding.
        SqliteWorld.SetPosition(world, catalog, hull.Id, new(position.X, position.Y, position.Z), system, now);
        return hull;
    }

    private static StoredShipManifest[] IncludeEscapeHull(IEnumerable<StoredShipManifest> manifests, Ship? escape) =>
        escape is null
            ? manifests.ToArray()
            : manifests
                .Append(new(escape.Id, escape.TypeId, escape.Name, (int)InventoryFlag.FrigateEscapeBay, [], null, Escaped: true))
                .OrderBy(ship => ship.Id)
                .ToArray();

    internal static Ship CreateCapsule(WorldAction world, CatalogDbContext catalog, Ship old, int system, FlightPosition position)
    {
        var capsuleType = catalog.FittingType(FleetDefinitions.CapsuleType) is { GroupId: FleetDefinitions.CapsuleGroup } replacement
            ? replacement
            : throw new InvalidDataException("The catalog has no supported capsule.");
        return world
            .Add(
                new Ship
                {
                    Id = InventoryPersistence.NextId(world),
                    OwnerId = old.OwnerId,
                    TypeId = capsuleType.Id,
                    StationId = old.StationId,
                    Name = capsuleType.Name,
                    Position = new()
                    {
                        SystemId = system,
                        X = position.X,
                        Y = position.Y,
                        Z = position.Z,
                    },
                }
            )
            .Entity;
    }
}
