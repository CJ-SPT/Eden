using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Insurance;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Maps;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Flight;
using Eden.World.Inventory;
using Eden.World.Maps;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;

namespace Eden.World.Combat;

[Injectable]
internal sealed class PilotLossSettlement(
    PilotTrainingStore training,
    IShipLootRoll lootRoll,
    ICooperativeFleets fleets,
    IPilotCombatPresence presence
)
{
    internal PilotLossResult Apply(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        long shipId,
        int system,
        FlightPosition position,
        long now,
        CombatParty? attacker,
        bool suppressWreck = false
    )
    {
        var old = pilot.ActiveShip;
        if (old.Id != shipId || old.OwnerId != pilot.Id || old.Position is null || world.Set<ShipLoss>().Find(shipId) is not null)
        {
            throw new InvalidDataException("The destroyed ship is no longer the pilot's active ship.");
        }
        if (catalog.RequireItem(old.TypeId).GroupId != FleetDefinitions.CapsuleGroup)
        {
            return new(
                ShipLossPersistence.Apply(world, catalog, pilot, null, shipId, system, position, now, lootRoll, attacker, suppressWreck),
                []
            );
        }
        var previous = PilotFleetStore.Read(catalog, old);
        var items = ShipStoragePersistence.Contents(world, pilot.Id, shipId);
        var implants = PilotImplantStore.ActiveImplants(world, pilot.Id);
        var lostItems = PilotInteractionHistoryStore
            .LostItems(shipId, items, new HashSet<long>())
            .Concat(
                implants
                    .Where(i => i.TypeId != ImplantRules.AuroralType)
                    .Select(i => new CombatLostItem(i.TypeId, (int)InventoryFlag.Implant, true, 0, 1, []))
            )
            .ToArray();
        var replacement = TryTacticalReclone(world, catalog, pilot, system, position, now);
        if (replacement is null)
        {
            var home = PilotHomeStationStore.Read(world, catalog, pilot, now);
            replacement = PilotHomeStationStore.ReplacementCapsule(world, catalog, pilot, home);
            world.Add(
                new SavedHomeCloneTransfer
                {
                    PilotId = pilot.Id,
                    OldShipId = shipId,
                    NewShipId = replacement.Id,
                    SourceStationId = old.StationId,
                    DestinationStationId = home.Id,
                    Time = now,
                }
            );
        }
        world.Add(
            new ShipLoss
            {
                ShipId = shipId,
                PilotId = pilot.Id,
                AttackerPilotId = attacker?.CharacterId,
                CapsuleId = replacement.Id,
                TypeId = old.TypeId,
                SystemId = system,
                Time = now,
                Name = old.Name,
                ItemsJson = JsonSerializer.Serialize(items),
                StoredShipsJson = "[]",
                DroppedItemIdsJson = "[]",
                X = position.X,
                Y = position.Y,
                Z = position.Z,
            }
        );
        if (attacker is not null)
        {
            PilotInteractionHistoryStore.Destroyed(
                world,
                pilot.Id,
                $"ship:{shipId}",
                now,
                system,
                PilotInteractionHistoryStore.Player(world, pilot, shipId),
                attacker,
                lostItems,
                shareWithAttackers: true,
                catalog: catalog
            );
        }
        else
        {
            PilotInteractionHistoryStore.ForgetDamage(world, shipId);
        }
        PilotTaskTrackingStore.Record(world, catalog, pilot.Id, now, TaskEvents.PodLost);
        training.ChangeAttributes(world, pilot.Id, () => PilotJumpCloneStore.ResetActive(world, pilot.Id), effectiveTime: now);
        pilot.ActiveShip = replacement;
        pilot.ActiveShipId = replacement.Id;
        if (world.Set<SavedLogoff>().Find(pilot.Id) is { } logoff)
        {
            world.Remove(logoff);
        }
        // Release the active-ship FK before removing the dead capsule. The caller
        // owns one transaction for damage, body/implant loss, history and respawn.
        world.SaveChanges();
        ShipStoragePersistence.Destroy(world, old);
        MapStatisticsStore.Record(world, system, now, MapActivityKind.CapsuleLoss);
        return new(null, [new(previous with { Quantity = 0 }, previous), new(PilotFleetStore.Read(catalog, replacement), null)]);
    }

    private Ship? TryTacticalReclone(WorldAction world, CatalogDbContext catalog, Pilot pilot, int system, FlightPosition loss, long now)
    {
        if (
            world is not EconomyTransaction transaction
            || !world
                .Filter<SavedBooster>(b => b.PilotId == pilot.Id && b.TypeId == BoosterRules.NanoheuristicCloneMapper && b.ExpiresAt > now)
                .Any()
        )
        {
            return null;
        }
        SpacePosition origin = new(loss.X, loss.Y, loss.Z);
        List<(Ship Ship, SpacePosition Point)> sites = [];
        foreach (var member in fleets.Fleetmates(pilot.Id))
        {
            if (
                member.SystemId != system
                || member.InTransit
                || world.Pilots.Find(member.Id)?.ActiveShip is not { Position: { } saved } host
                || host.Id != member.ShipId
                || CrimewatchPersistence.System(catalog, host) != system
                || PilotCapitalTravelStore.ActiveRecloner(world, host.Id, now)?.PilotId != member.Id
            )
            {
                continue;
            }
            var point = presence.FindOnline(system, host.Id)?.Position ?? new SpacePosition(saved.X, saved.Y, saved.Z);
            sites.Add((host, point));
        }
        if (sites.Count == 0)
        {
            return null;
        }
        int quantity = checked(
            (int)catalog.FittingAttributes(CapitalModeRules.TacticalRecloner).GetValueOrDefault(DogmaAttributeId.ReclonerFuelQuantity)
        );
        if (quantity <= 0)
        {
            return null;
        }
        foreach (var (host, point) in sites.OrderBy(site => origin.DistanceTo(site.Point)).ThenBy(site => site.Ship.Id))
        {
            int type = checked((int)catalog.FittingAttributes(host.TypeId).GetValueOrDefault(DogmaAttributeId.ReclonerFuelType));
            if (type <= 0)
            {
                continue;
            }
            var fuel = PilotCapitalTravelStore
                .FuelStacks(world, host.OwnerId, host.Id, InventoryFlag.FleetHangar, type)
                .Concat(PilotCapitalTravelStore.FuelStacks(world, host.OwnerId, host.Id, InventoryFlag.Cargo, type))
                .ToArray();
            if (fuel.Sum(stack => (long)stack.Quantity) < quantity)
            {
                continue;
            }
            var fuelChanges = PilotCapitalTravelStore.SpendFuel(world, catalog, fuel, quantity);
            if (transaction.InventoryEvents is { } events)
            {
                world.AfterCommit(() => events.Publish(host.OwnerId, fuelChanges));
            }
            // Put the replacement outside the host hull with the same clearance used by ship clone arrivals.
            const double clearance = 5000;
            double separation = (catalog.RequireItem(host.TypeId).Radius ?? 0) + clearance;
            var direction = (origin - point).Unit;
            var spawn = point + (direction == SpacePosition.Zero ? new SpacePosition(1, 0, 0) : direction) * separation;
            var replacement = ShipLossPersistence.CreateCapsule(
                world,
                catalog,
                pilot.ActiveShip,
                system,
                new()
                {
                    SystemId = system,
                    X = spawn.X,
                    Y = spawn.Y,
                    Z = spawn.Z,
                }
            );
            TacticalRecloneProtection.Start(world, replacement.Id, checked(now + TacticalRecloneProtection.DurationTicks));
            return replacement;
        }
        return null;
    }
}
