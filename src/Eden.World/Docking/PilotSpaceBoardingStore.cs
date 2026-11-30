using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Docking;
using Eden.Data.World.FactionWarfare;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Insurance;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Targeting;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Combat.Npcs;
using Eden.World.Corporations;
using Eden.World.Drones;
using Eden.World.Fittings;
using Eden.World.Flight;
using Eden.World.Insurance;
using Eden.World.Inventory;
using Eden.World.Loot;
using Eden.World.Propulsion;
using Eden.World.Repair;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Eden.World.Thermal;

namespace Eden.World.Docking;

[Injectable]
internal sealed class PilotSpaceBoardingStore(
    WorldDatabase database,
    TimeProvider clock,
    SqliteWorld lookup,
    IShipLootRoll lootRoll,
    IPilotTargetLocks? locks = null
) : IPilotSpaceBoarding
{
    private const int EscapeFlag = (int)InventoryFlag.FrigateEscapeBay;
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public IReadOnlyList<VacantShipContact> List(int systemId, SpacePosition origin)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return [];
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = Now;
        return live.Economy.Inspect(world =>
            world
                .Filter<SavedVacantShip>(row => row.SystemId == systemId)
                .AsEnumerable()
                .Select(row => ReadContact(world, catalog, row, now))
                .OfType<VacantShipContact>()
                .Where(contact => origin.DistanceTo(contact.Position) <= NpcEncounterDefinitions.VisibilityRange)
                .OrderBy(contact => contact.Id)
                .ToArray()
        );
    }

    public SpaceBoardingResult Eject(long pilotId, long shipId, SpaceShipDeparture departure)
    {
        using var scope = Begin(pilotId, shipId, departure.SystemId);
        var world = scope.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = Now;
        var pilot = RequireActive(world, catalog, pilotId, shipId, departure, now);
        var ship = pilot.ActiveShip;
        var type = catalog.RequireItem(ship.TypeId);
        if (type.GroupId == FleetDefinitions.CapsuleGroup)
        {
            throw new InvalidDataException("You cannot eject from a capsule.");
        }
        SqliteWorld.SetPosition(world, catalog, shipId, departure.Position, departure.SystemId, now);
        SetCooldown(world, pilotId, now);
        if (LosesStructure(world, catalog, pilot, now))
        {
            var payout = ShipLossPersistence.Apply(world, catalog, pilot, null, shipId, departure.SystemId, ship.Position!, now, lootRoll);
            return Complete(scope, pilot, [], null, null, destroyedDeparture: true, insurance: payout);
        }
        RetireEffects(world, catalog, pilot, now);
        var stored = EscapeBayShips(world, shipId);
        var before = stored.Length == 1 ? PilotFleetStore.Read(catalog, stored[0]) : null;
        var escaped = ShipLossPersistence.LaunchEscapeFrigate(world, catalog, ship, stored, departure.SystemId, ship.Position!, now);
        var replacement = escaped ?? ShipLossPersistence.CreateCapsule(world, catalog, ship, departure.SystemId, ship.Position!);
        var vacant = Vacate(world, catalog, ship, departure, now);
        Adopt(world, pilot, replacement);
        return Complete(scope, pilot, [new(PilotFleetStore.Read(catalog, replacement), escaped is null ? null : before)], vacant, null);
    }

    public SpaceBoardingResult Board(long pilotId, long shipId, long targetShipId, SpaceShipDeparture departure)
    {
        using var scope = Begin(pilotId, shipId, departure.SystemId, targetShipId);
        var world = scope.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = Now;
        var pilot = RequireActive(world, catalog, pilotId, shipId, departure, now);
        var ship = pilot.ActiveShip;
        RequireNoFactionPursuit(world, pilotId, shipId);
        if (
            world.Set<SavedVacantShip>().Find(targetShipId) is not { } vacant
            || vacant.SystemId != departure.SystemId
            || world.Ships.Find(targetShipId) is not { } target
            || ReadContact(world, catalog, vacant, now) is not { } contact
            || departure.Position.DistanceTo(contact.Position) - (catalog.RequireItem(ship.TypeId).Radius ?? 0) - contact.Flight.ShipRadius
                > SpaceBoardingRules.MaximumDistance
        )
        {
            throw new InvalidDataException("Approach a vacant ship within boarding range.");
        }
        if (target.OwnerId != pilotId && (locks ?? world.TargetLocks)?.IsTargetedByOther(targetShipId, shipId) == true)
        {
            throw new InvalidDataException("Another ship is targeting this hull.");
        }
        PilotSkillReader.CheckRequirements(world, catalog, pilotId, target.TypeId);
        var stored = EscapeBayShips(world, targetShipId);
        // Build 3662168 message 561451 requires skills for the frigate already in the target's escape bay.
        foreach (var frigate in stored)
        {
            PilotSkillReader.CheckRequirements(world, catalog, pilotId, frigate.TypeId);
        }
        var before = PilotFleetStore.Read(catalog, target);
        RetireEffects(world, catalog, pilot, now);
        if (target.OwnerId != pilotId)
        {
            TransferClaim(world, target, pilotId);
        }
        SqliteWorld.SetPosition(world, catalog, target.Id, contact.Position, vacant.SystemId, now);
        world.Remove(vacant);
        List<InventoryChange> changes = [new(PilotFleetStore.Read(catalog, target), before)];
        VacantShipContact? vacated = null;
        bool retireCapsule = catalog.RequireItem(ship.TypeId).GroupId == FleetDefinitions.CapsuleGroup;
        if (retireCapsule)
        {
            var capsule = PilotFleetStore.Read(catalog, ship);
            changes.Add(new(capsule with { Quantity = 0 }, capsule));
        }
        else if (stored.Length == 0 && MayStowFrigate(world, catalog, pilot, ship, target))
        {
            var frigate = PilotFleetStore.Read(catalog, ship);
            SqliteWorld.SetPosition(world, catalog, shipId, null, null, now);
            ship.StoredInId = targetShipId;
            ship.StorageFlagId = EscapeFlag;
            ship.StructureId = null;
            changes.Add(new(PilotFleetStore.Read(catalog, ship), frigate));
        }
        else
        {
            vacated = Vacate(world, catalog, ship, departure, now);
        }
        Adopt(world, pilot, target);
        if (retireCapsule)
        {
            ShipStoragePersistence.Destroy(world, ship);
        }
        SetCooldown(world, pilotId, now);
        PilotTaskTrackingStore.Record(world, catalog, pilotId, now, TaskEvents.Boarded);
        return Complete(scope, pilot, changes, vacated, targetShipId, velocity: contact.Velocity);
    }

    private WorldActionScope Begin(long pilot, long ship, int system, long? target = null)
    {
        if (LiveWorld.Find(database.Path) is null)
        {
            throw new InvalidOperationException("In-space boarding requires the resident world.");
        }
        return new(
            database,
            select: world =>
            {
                var ships = target is long id ? new[] { ship, id } : [ship];
                var pilots = target is long hull && world.Ships.Find(hull) is { } claim ? new[] { pilot, claim.OwnerId } : [pilot];
                var npcs = ShipLossPersistence.LossNpcParticipants(world, database.Path, ship);
                return new(
                    pilots: pilots,
                    ships: ships,
                    systems: [system],
                    resources: npcs.Select(npc => new SimulationResource(SharedSimulationResource.Npc, npc))
                );
            }
        );
    }

    private static Pilot RequireActive(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long shipId,
        SpaceShipDeparture departure,
        long now
    )
    {
        if (
            world.Pilots.Find(pilotId) is not { ActiveShip.Position: not null } pilot
            || pilot.ActiveShipId != shipId
            || pilot.ActiveShip.OwnerId != pilotId
            || CrimewatchPersistence.System(catalog, pilot.ActiveShip) != departure.SystemId
            || !double.IsFinite(departure.Position.Length)
            || !double.IsFinite(departure.Velocity.Length)
            || AbyssalRules.IsSystem(departure.SystemId)
            || world.Set<SavedLogoff>().Find(pilotId) is not null
        )
        {
            throw new InvalidDataException("The current ship cannot be changed here.");
        }
        if (world.Set<SavedPilotSpaceBoarding>().Find(pilotId)?.ReadyAt > now)
        {
            throw new InvalidDataException("Wait for the session change timer to end.");
        }
        world.RequireUncloaked(shipId);
        PilotCapitalTravelStore.RequireMobile(world, catalog, pilotId, shipId, now);
        CrimewatchPersistence.CheckTravel(world, catalog, pilot, CrimewatchTravel.ChangeShip, now);
        return pilot;
    }

    private static void RequireNoFactionPursuit(WorldAction world, long pilot, long ship)
    {
        if (
            world.Set<SavedMilitiaNavyPursuit>().Find(pilot)?.ShipId == ship
            || world
                .Filter<NpcAggression>(row => row.TargetShipId == ship)
                .AsEnumerable()
                .Any(row =>
                    world.Set<WorldNpc>().Find(row.NpcId)
                        is { DestroyedAt: null, RetiredAt: null, Role: NpcRole.Navy or NpcRole.MilitiaNavy }
                )
        )
        {
            throw new InvalidDataException("Faction authorities prevent boarding.");
        }
    }

    private static void SetCooldown(WorldAction world, long pilot, long now)
    {
        var cooldown =
            world.Set<SavedPilotSpaceBoarding>().Find(pilot) ?? world.Add(new SavedPilotSpaceBoarding { PilotId = pilot }).Entity;
        cooldown.ReadyAt = checked(now + SpaceBoardingRules.SessionChangeDelay.Ticks);
    }

    private static bool LosesStructure(WorldAction world, CatalogDbContext catalog, Pilot pilot, long now)
    {
        var baseHealth = ShipHealth.DefenseFrom(catalog.FittingAttributes(pilot.ActiveShip.TypeId));
        var defense = ShipHealth.DefenseFrom(PilotFittingStore.ShipAttributes(world, catalog, pilot));
        var health = PilotHealthStore.Read(world, pilot.ActiveShipId, defense, now);
        return defense.Structure - health.Remaining.Structure >= baseHealth.Structure;
    }

    private static void RetireEffects(WorldAction world, CatalogDbContext catalog, Pilot pilot, long now)
    {
        long ship = pilot.ActiveShipId;
        PilotDroneStore.Release(world, pilot.Id, ship);
        NpcCombatStore.Disengage(world, catalog, ship);
        GateCloakPersistence.Cancel(world, ship);
        Eden.World.Fleets.CommandBurstStore.Clear(world, ship);
        ShipHeatPersistence.CancelForTravel(world, ship);
        PilotRemoteAssistanceStore.ClearForTravel(world, ship);
    }

    private static void Adopt(WorldAction world, Pilot pilot, Ship replacement)
    {
        pilot.ActiveShip = replacement;
        pilot.ActiveShipId = replacement.Id;
        world.SaveChanges();
    }

    private static Ship[] EscapeBayShips(WorldAction world, long ship) =>
        world.Filter<Ship>(row => row.StoredInId == ship && row.StorageFlagId == EscapeFlag).ToArray();

    private static void TransferClaim(WorldAction world, Ship hull, long owner)
    {
        long previousOwner = hull.OwnerId;
        HashSet<long> visited = [hull.Id];
        Stack<long> containers = new();
        containers.Push(hull.Id);
        ClaimHull(hull);
        while (containers.TryPop(out long container))
        {
            foreach (long id in world.ContainedInventoryIds(container))
            {
                if (!visited.Add(id))
                {
                    throw new InvalidDataException("The hull contains a circular inventory location.");
                }
                if (world.Set<OwnedItem>().Find(id) is { } item && item.OwnerId == previousOwner && item.TypeId != CourierRules.PackageType)
                {
                    item.OwnerId = owner;
                }
                else if (world.Ships.Find(id) is { } stored && stored.StoredInId == container)
                {
                    if (stored.OwnerId != previousOwner && stored.StorageFlagId == (int)InventoryFlag.ShipMaintenanceBay)
                    {
                        continue;
                    }
                    if (stored.OwnerId != previousOwner || stored.Position is not null)
                    {
                        throw new InvalidDataException("The hull contains a ship that cannot change owners.");
                    }
                    ClaimHull(stored);
                }
                else
                {
                    throw new InvalidDataException("The hull contains an item that cannot change owners.");
                }
                containers.Push(id);
            }
        }

        void ClaimHull(Ship claimed)
        {
            claimed.OwnerId = owner;
            PilotInsuranceStore.VoidRemovedHull(world, claimed.Id);
            if (world.Set<SavedShipSharing>().Find(claimed.Id) is { } sharing)
            {
                world.Remove(sharing);
            }
            if (world.Set<SavedAppliedShipSkin>().Find(claimed.Id) is { } skin)
            {
                world.Remove(skin);
            }
        }
    }

    private static bool MayStowFrigate(WorldAction world, CatalogDbContext catalog, Pilot pilot, Ship ship, Ship target)
    {
        if (
            ShipHoldRules.Capacity(EscapeFlag, catalog.FittingAttributes(target.TypeId)) < 1
            || !ShipHoldRules.Definition(EscapeFlag)!.Allows(PilotFleetStore.Read(catalog, ship))
        )
        {
            return false;
        }
        try
        {
            PilotSkillReader.CheckRequirements(world, catalog, pilot.Id, ship.TypeId);
            ShipStorageRules.CheckContents(
                PilotInventoryStore.List(world, catalog, pilot.Id, ship.Id),
                world.Filter<Ship>(row => row.StoredInId == ship.Id).Any()
            );
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private static VacantShipContact Vacate(WorldAction world, CatalogDbContext catalog, Ship ship, SpaceShipDeparture departure, long now)
    {
        SqliteWorld.SetPosition(world, catalog, ship.Id, departure.Position, departure.SystemId, now);
        world.Add(
            new SavedVacantShip
            {
                ShipId = ship.Id,
                SystemId = departure.SystemId,
                DepartedAt = now,
                VelocityX = departure.Velocity.X,
                VelocityY = departure.Velocity.Y,
                VelocityZ = departure.Velocity.Z,
            }
        );
        return Contact(catalog, ship, departure.Position, departure.Velocity, TimeSpan.Zero);
    }

    private static VacantShipContact? ReadContact(WorldAction world, CatalogDbContext catalog, SavedVacantShip vacant, long now) =>
        world.Ships.Find(vacant.ShipId) is { Position: { } position, StoredInId: null } ship
        && position.SystemId == vacant.SystemId
        && !world.Filter<Pilot>(pilot => pilot.ActiveShipId == vacant.ShipId).Any()
            ? Contact(
                catalog,
                ship,
                new(position.X, position.Y, position.Z),
                new(vacant.VelocityX, vacant.VelocityY, vacant.VelocityZ),
                TimeSpan.FromTicks(Math.Max(0, now - vacant.DepartedAt))
            )
            : null;

    private static VacantShipContact Contact(
        CatalogDbContext catalog,
        Ship ship,
        SpacePosition position,
        SpacePosition velocity,
        TimeSpan elapsed
    )
    {
        var type = catalog.RequireItem(ship.TypeId);
        var attributes = catalog.FittingAttributes(ship.TypeId);
        FlightProperties flight = new(
            0,
            (float)(type.Radius ?? 0),
            type.Mass ?? 0,
            (float)attributes.GetValueOrDefault(DogmaAttributeId.Agility),
            (float)attributes.GetValueOrDefault(DogmaAttributeId.MaxVelocity),
            attributes.GetValueOrDefault(DogmaAttributeId.BaseWarpSpeed)
                * attributes.GetValueOrDefault(DogmaAttributeId.WarpSpeedMultiplier)
        );
        var movement = SpaceBoardingRules.Drift(position, velocity, flight, elapsed);
        return new(ship.Id, ship.TypeId, type.GroupId, type.CategoryId, ship.Name, movement.Position, movement.Velocity, flight);
    }

    private SpaceBoardingResult Complete(
        WorldActionScope scope,
        Pilot pilot,
        IReadOnlyList<InventoryChange> changes,
        VacantShipContact? vacated,
        long? boarded,
        bool destroyedDeparture = false,
        SpacePosition? velocity = null,
        InsurancePayout? insurance = null
    )
    {
        var active = lookup.FindPilot(scope.World, pilot.AccountId, pilot.Id)!;
        scope.Commit();
        return new(active, changes, vacated, boarded, destroyedDeparture, velocity, insurance);
    }
}
