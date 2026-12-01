using System.Security.Cryptography;
using Eden.Data.Catalog;
using Eden.Data.World.Capsuleers;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Docking;
using Eden.Data.World.Drones;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Combat.Npcs;
using Eden.World.Docking;
using Eden.World.Exploration;
using Eden.World.FactionWarfare;
using Eden.World.Fighters;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Combat;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Eden.World.Structures;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Drones;

[Injectable]
internal sealed partial class PilotDroneStore(
    WorldDatabase database,
    SecurityStatusSignal security,
    IPilotCombatPresence presence,
    IPilotDamageEvents damageEvents,
    SqliteWorld lookup,
    PilotLossSettlement losses,
    ICooperativeFleets fleets,
    Eden.Gameplay.Repair.IRemoteRepairEvents repairEvents,
    ICapacitorEvents capacitorEvents,
    IPilotStructureTargeting structureTargeting
) : IPilotDrones, IPilotFighterOrders, IStandupFighterCombat
{
    private const int ProbabilityResolution = 1_000_000;

    private static Pilot InSpace(WorldDbContext world, long pilotId, bool requireDroneHull = true) =>
        InSpace(new SqlWorldAction(world), pilotId, requireDroneHull);

    private static Pilot InSpace(WorldAction world, long pilotId, bool requireDroneHull = true)
    {
        var pilot = world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Choose an existing pilot.");
        if (pilot.ActiveShip.Position is null)
        {
            throw new InvalidDataException("Use drones while your ship is in space.");
        }
        if (requireDroneHull && !DroneRules.SupportsHull(pilot.ActiveShip.TypeId))
        {
            throw new InvalidDataException("This ship does not support combat drone control.");
        }
        return pilot;
    }

    private static void CheckIds(IReadOnlyList<long> ids)
    {
        if (ids.Count < 1 || ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Count)
        {
            throw new InvalidDataException("Choose distinct drones.");
        }
    }

    private static SpacePosition Position(FlightPosition position) => new(position.X, position.Y, position.Z);

    // Ordinary undocks inherit the station's system; explicit IDs are saved by travel.
    private static int CurrentSystem(CatalogDbContext catalog, Pilot pilot) =>
        pilot.ActiveShip.Position?.SystemId ?? catalog.RequireStation(pilot.ActiveShip.StationId).SolarSystemId;

    private static DroneSettings Settings(WorldAction world, long pilotId) =>
        world.Set<WorldDroneSettings>().Find(pilotId) is { } settings ? new(settings.Aggressive, settings.FocusFire) : new();

    public DroneControl Control(long pilotId)
    {
        if (LiveWorld.Find(database.Path) is { } live)
        {
            return live.Economy.Inspect(world => ReadControl(world, pilotId), new(pilots: [pilotId]));
        }
        using WorldDbContext world = new(database.Path);
        return ReadControl(new SqlWorldAction(world), pilotId);
    }

    private DroneControl ReadControl(WorldAction world, long pilotId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = world.Pilots.Find(pilotId)!;
        long ship = pilot.ActiveShipId;
        var snapshot = world.CachedFittingSnapshot(pilotId, ship, world.FitRevision(pilotId));
        var limits = snapshot is not null
            ? (Count: checked((int)snapshot.DroneControlLimit), Range: (int)snapshot.DroneControlDistance)
            : CalculateLimits();
        double bandwidth = world
            .Filter<WorldDrone>(d => d.PilotId == pilotId && d.ControllerShipId == ship && d.SystemId != null)
            .AsEnumerable()
            .Sum(d => DroneCatalog.Profile(catalog, world.Set<OwnedItem>().Find(d.ItemId)!.TypeId).Bandwidth);
        return new(limits.Count, limits.Range, bandwidth, Settings(world, pilotId));

        (int Count, int Range) CalculateLimits()
        {
            var fitting = FittingCalculation.Read(world, catalog, pilot);
            return (DroneCatalog.ControlLimit(fitting), (int)fitting.Graph.Read(pilotId, DogmaAttributeId.DroneControlDistance));
        }
    }

    public void ChangeSettings(long pilotId, bool? aggressive, bool? focusFire)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        var settings =
            world.Set<WorldDroneSettings>().Find(pilotId) ?? world.Set<WorldDroneSettings>().Add(new() { PilotId = pilotId }).Entity;
        settings.Aggressive = aggressive ?? settings.Aggressive;
        settings.FocusFire = focusFire ?? settings.FocusFire;
        transaction.Commit();
    }

    public DroneProfile? Profile(long pilotId, int typeId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        try
        {
            return WorldActionScope.Inspect(database, world => DroneCatalog.Skilled(world, catalog, pilotId, typeId));
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    public DroneOperation Launch(long pilotId, IReadOnlyList<DroneStack> stacks, long now)
    {
        CheckIds(stacks.Select(s => s.Id).ToArray());
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = InSpace(world, pilotId);
        var ship = pilot.ActiveShip;
        var position = ship.Position!;
        var fitting = FittingCalculation.Read(world, catalog, pilot);
        var shipAttributes = fitting.Graph.Attributes(ship.Id);
        if (PilotHealthStore.Read(world, ship.Id, ShipHealth.DefenseFrom(shipAttributes), now).Remaining.Destroyed)
        {
            throw new InvalidDataException("A destroyed ship cannot launch drones.");
        }
        var pending = stacks
            .Select(request =>
            {
                var item = InventoryPersistence.OwnedStack(world, pilotId, request.Id);
                if (
                    item is null
                    || item.LocationId != ship.Id
                    || item.FlagId != (int)InventoryFlag.DroneBay
                    || request.Quantity <= 0
                    || request.Quantity > item.Quantity
                )
                {
                    throw new InvalidDataException("Launch owned drones from your active ship's drone bay.");
                }
                PilotSkillReader.CheckRequirements(world, catalog, pilotId, item.TypeId);
                if (UtilityDroneRules.Group(catalog.RequireItem(item.TypeId).GroupId))
                {
                    RequireResident();
                    if (
                        UtilityDroneRules.RequiresRorqual(MutationCatalog.BaseType(catalog, item.TypeId))
                        && ship.TypeId != UtilityDroneRules.Rorqual
                    )
                    {
                        throw new InvalidDataException("Excavator and Pluto drones require a Rorqual.");
                    }
                }
                return (Item: item, Request: request, Profile: DroneCatalog.Skilled(world, catalog, pilotId, item));
            })
            .ToArray();
        var active = world
            .Set<WorldDrone>()
            .Where(d => d.ControllerShipId == ship.Id && d.PilotId == pilotId && d.SystemId != null)
            .ToArray();
        double used = active.Sum(d => DroneCatalog.Profile(catalog, world.Set<OwnedItem>().Find(d.ItemId)!.TypeId).Bandwidth);
        int maximumCount = DroneCatalog.ControlLimit(fitting);
        double maximumBandwidth = WorldTuningRules.ScaleDroneBandwidth(
            world.Settings.ShipFitting,
            shipAttributes.GetValueOrDefault(DogmaAttributeId.DroneBandwidth)
        );
        int remainingSlots = maximumCount - active.Length;
        double remainingBandwidth = maximumBandwidth - used;
        List<InventoryChange> changes = [];
        List<DroneLaunch> launches = [];
        int systemId = CurrentSystem(catalog, pilot);
        double launchOffset = (catalog.FittingType(ship.TypeId)?.Radius ?? 0) + DroneRules.LaunchOffset;
        foreach (var (stack, request, profile) in pending)
        {
            int quantity = DroneRules.LaunchableCount(request.Quantity, profile.Bandwidth, remainingSlots, remainingBandwidth);
            if (quantity == 0)
            {
                continue;
            }
            remainingSlots -= quantity;
            remainingBandwidth -= quantity * profile.Bandwidth;
            var previous = PilotInventoryStore.Read(catalog, stack);
            List<long> ids = [];
            for (int index = 0; index < quantity; index++)
            {
                OwnedItem item;
                InventoryItem? old = null;
                if (stack.Singleton)
                {
                    item = stack;
                    old = PilotInventoryStore.Read(catalog, stack);
                }
                else
                {
                    // Keep the source stack unassembled. Turning its final unit
                    // into a singleton produces an ixQuantity update that the
                    // native inventory cache rejects for negative singleton rows.
                    stack.Quantity--;
                    item = world
                        .Set<OwnedItem>()
                        .Add(
                            new()
                            {
                                Id = InventoryPersistence.NextId(world),
                                OwnerId = pilotId,
                                TypeId = stack.TypeId,
                                Quantity = 1,
                            }
                        )
                        .Entity;
                }
                item.Singleton = true;
                item.LocationId = systemId;
                item.FlagId = (int)InventoryFlag.AutoFit;
                var saved =
                    world.Set<WorldDrone>().Find(item.Id)
                    ?? world
                        .Set<WorldDrone>()
                        .Add(
                            new()
                            {
                                ItemId = item.Id,
                                PilotId = pilotId,
                                Shield = profile.Defense.Shield,
                            }
                        )
                        .Entity;
                saved.PilotId = pilotId;
                DroneDelegationPersistence.Write(saved, null);
                saved.ControllerShipId = ship.Id;
                saved.CorporationId = pilot.CorporationId;
                saved.SystemId = systemId;
                saved.Activity = DroneActivity.Idle;
                saved.TargetId = ship.Id;
                var origin = Position(position) + new SpacePosition(launchOffset + profile.Radius, 0, 0);
                launchOffset += profile.Radius * 2;
                (saved.X, saved.Y, saved.Z) = (origin.X, origin.Y, origin.Z);
                (saved.VelocityX, saved.VelocityY, saved.VelocityZ) = (0, 0, 0);
                saved.UpdatedAt = now;
                saved.CommandedAt = now;
                saved.ShotAt = 0;
                saved.ShotTargetId = 0;
                saved.SpeedLimit = profile.OrbitSpeed;
                saved.Orbiting = true;
                changes.Add(new(PilotInventoryStore.Read(catalog, item), old));
                ids.Add(item.Id);
            }
            if (stack.Quantity == 0)
            {
                world.Set<OwnedItem>().Remove(stack);
                changes.Add(new(previous with { Quantity = 0 }, previous));
            }
            else if (stack.LocationId == ship.Id)
            {
                changes.Add(new(PilotInventoryStore.Read(catalog, stack), previous));
            }
            launches.Add(new(stack.Id, ids));
        }
        if (launches.Count == 0)
        {
            DroneRules.CheckLaunch(active.Length, used, 1, pending[0].Profile.Bandwidth, maximumCount, maximumBandwidth);
        }
        world.SaveChanges();
        transaction.Commit();
        return new(changes, launches);
    }

    public void Order(long pilotId, IReadOnlyList<long> drones, DroneOrder order, long? targetId, IReadOnlySet<long> locks, long now) =>
        Order(pilotId, drones, order, targetId, locks, now, fighter: false);

    public void OrderFighters(long pilotId, IReadOnlyList<long> squads, DroneOrder order, long? target, IReadOnlySet<long> locks, long now)
    {
        RequireResident();
        Order(pilotId, squads, order, target, locks, now, fighter: true);
    }

    private void Order(
        long pilotId,
        IReadOnlyList<long> drones,
        DroneOrder order,
        long? targetId,
        IReadOnlySet<long> locks,
        long now,
        bool fighter
    )
    {
        CheckIds(drones);
        if (!Enum.IsDefined(order))
        {
            throw new InvalidDataException("Unknown drone command.");
        }
        using WorldActionScope transaction = new(
            database,
            select: world =>
                AdvanceParticipants(
                    world,
                    pilotId,
                    now,
                    drones.Select(id => world.Set<WorldDrone>().Find(id)?.TargetId ?? 0).Append(targetId ?? 0).ToArray()
                )
        );
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = InSpace(world, pilotId, requireDroneHull: !fighter);
        if (fighter && !FighterDeckRules.Supports(catalog.RequireItem(pilot.ActiveShip.TypeId).GroupId, pilot.ActiveShip.TypeId))
        {
            throw new InvalidDataException("This ship does not support fighter control.");
        }
        var position = pilot.ActiveShip.Position!;
        int systemId = CurrentSystem(catalog, pilot);
        var fitting = FittingCalculation.Read(world, catalog, pilot);
        double range = fighter
            ? fitting.Graph.Read(pilot.ActiveShipId, DogmaAttributeId.MaxTargetRange)
            : fitting.Graph.Read(pilotId, DogmaAttributeId.DroneControlDistance);
        double droneRange = order == DroneOrder.Reconnect ? NpcEncounterDefinitions.VisibilityRange : DroneRules.ShutdownDistance;
        var selected = drones.Select(id => world.Set<WorldDrone>().Find(id)).ToArray();
        if (
            selected.Any(d =>
                d is null
                || d.PilotId != pilotId
                || d.SystemId != systemId
                || world.Set<OwnedItem>().Find(d.ItemId) is not { } item
                || FighterDeckRules.IsTube(item.FlagId) != fighter
                || (order == DroneOrder.Reconnect ? d.ControllerShipId != 0 : d.ControllerShipId != pilot.ActiveShipId)
                || !fighter && Position(position).DistanceTo(new(d.X, d.Y, d.Z)) > droneRange
                || fighter && order != DroneOrder.ReturnToBay && IsRecallWarping(d)
            )
        )
        {
            throw new InvalidDataException("These drones are unavailable to your current ship.");
        }
        if (order == DroneOrder.Engage)
        {
            Eden.World.Flight.PilotCapitalTravelStore.RequireOffense(world, pilot.ActiveShipId, now);
        }
        bool workOrder = ValidateWorkOrder(world, catalog, pilot, selected!, order, targetId, locks, range, systemId, now);
        if (order == DroneOrder.Engage && !workOrder)
        {
            var sourceDefense = ShipHealth.DefenseFrom(fitting.Graph.Attributes(pilot.ActiveShipId));
            if (PilotHealthStore.Read(world, pilot.ActiveShipId, sourceDefense, now).Remaining.Destroyed)
            {
                throw new InvalidDataException("A destroyed ship cannot command drone attacks.");
            }
            var npc = targetId is long id ? world.Set<WorldNpc>().Find(id) : null;
            var victim = npc is null && targetId is long shipId ? FindVictim(world, catalog, pilot, shipId, systemId, now) : null;
            var victimContact = victim is null ? null : FindContact(world, victim, systemId, now);
            if (targetId is not long locked || !locks.Contains(locked))
            {
                throw new InvalidDataException("Order drones to attack a locked ship within drone control range.");
            }
            var companion =
                fighter && targetId is long companionId ? FighterTarget(world, catalog, pilot, companionId, systemId, now) : null;
            var structure = targetId is long structureId ? StructureCombatTargets.Find(world, structureId) : null;
            if (companion is not null)
            {
                if (
                    Position(position).DistanceTo(companion.Contact.Position) - companion.Contact.Profile.Radius > range
                    || selected.Any(d => !DroneCatalog.Profile(catalog, world.Set<OwnedItem>().Find(d!.ItemId)!.TypeId).SpaceSuperiority)
                )
                {
                    throw new InvalidDataException("Order space-superiority fighters to attack a locked drone or fighter within range.");
                }
                _ = CrimewatchPersistence.CheckPlayer(world, catalog, pilot, companion.Owner, systemId, now);
            }
            else if (structure is not null)
            {
                StructureCombatTargets.Check(world, catalog, structure, now, pilotId);
                if (
                    structure.SystemId != systemId
                    || Position(position).DistanceTo(StructureCombatTargets.Position(structure))
                        - StructureCatalog.Require(catalog, structure.TypeId).Radius
                        > range
                )
                {
                    throw new InvalidDataException("The structure is outside drone control range.");
                }
                StructureCombatTargets.Aggress(world, pilotId, structure.Id, systemId, now, now);
            }
            else if (npc is null)
            {
                if (victim is null || victimContact is null || Position(position).DistanceTo(victimContact.Position) > range)
                {
                    throw new InvalidDataException("The target ship is unavailable or outside drone control range.");
                }
                var decision = CrimewatchPersistence.CheckPlayer(world, catalog, pilot, victim, systemId, now);
                var defense = ShipHealth.DefenseFrom(PilotFittingStore.ShipAttributes(world, catalog, victim.Id));
                if (PilotHealthStore.Read(world, victim.ActiveShipId, defense, now).Remaining.Destroyed)
                {
                    throw new InvalidDataException("The target ship is destroyed.");
                }
                CrimewatchPersistence.Player(world, catalog, pilotId, victim.Id, systemId, decision, now, now);
            }
            else if (
                !locks.Contains(npc.Id)
                || npc.DestroyedAt.HasValue
                || npc.RetiredAt.HasValue
                || npc.Navigation == NpcNavigationState.Warping
                || npc.SystemId != systemId
                || Position(position).DistanceTo(NpcMotion.Position(npc)) > range
            )
            {
                throw new InvalidDataException("Order drones to attack a locked NPC within drone control range.");
            }
            else
            {
                MilitiaHubStore.RequireAttack(world, npc, pilot);
                if (npc.Role == NpcRole.Concord)
                {
                    ConcordPersistence.Attack(world, catalog, npc, pilot.ActiveShipId, now);
                }
            }
        }
        if (order == DroneOrder.Reconnect)
        {
            var controlled = world
                .Set<WorldDrone>()
                .Where(d => d.PilotId == pilotId && d.ControllerShipId == pilot.ActiveShipId && d.SystemId != null)
                .ToArray();
            DroneRules.CheckLaunch(
                controlled.Length,
                controlled.Sum(d => DroneCatalog.Profile(catalog, world.Set<OwnedItem>().Find(d.ItemId)!.TypeId).Bandwidth),
                selected.Length,
                selected.Sum(d => DroneCatalog.Profile(catalog, world.Set<OwnedItem>().Find(d!.ItemId)!.TypeId).Bandwidth),
                DroneCatalog.ControlLimit(fitting),
                WorldTuningRules.ScaleDroneBandwidth(
                    world.Settings.ShipFitting,
                    fitting.Graph.Read(pilot.ActiveShipId, DogmaAttributeId.DroneBandwidth)
                )
            );
        }
        foreach (var entry in selected)
        {
            var drone = entry!;
            if (fighter && order == DroneOrder.ReturnToBay && drone.Activity == DroneActivity.ReturningToBay)
            {
                continue;
            }
            if (order == DroneOrder.Abandon)
            {
                Release(drone);
                continue;
            }
            var item = world.Set<OwnedItem>().Find(drone.ItemId)!;
            PilotSkillReader.CheckRequirements(world, catalog, pilotId, item.TypeId);
            if (order is DroneOrder.Orbit or DroneOrder.ReturnToBay)
            {
                CollectInterruptedMining(world, catalog, pilot, drone, now);
            }
            CancelWork(world, drone, preserveTackle: fighter && order != DroneOrder.ReturnToBay);
            if (fighter && order == DroneOrder.ReturnToBay)
            {
                CancelFighterMicroJump(drone);
            }
            if (workOrder)
            {
                var previous = ReadWork(drone);
                WriteWork(
                    drone,
                    previous with
                    {
                        TargetId = targetId ?? 0,
                        Repeat = order == DroneOrder.MineRepeatedly,
                        Automatic = order == DroneOrder.Salvage && targetId is null,
                    }
                );
            }
            DroneDelegationPersistence.Write(drone, null);
            drone.ControllerShipId = pilot.ActiveShipId;
            drone.CommandedAt = now;
            drone.TargetId = order == DroneOrder.Engage || workOrder ? targetId ?? 0 : pilot.ActiveShipId;
            drone.Activity = order switch
            {
                DroneOrder.Engage or DroneOrder.Mine or DroneOrder.MineRepeatedly or DroneOrder.Salvage => DroneActivity.Fighting,
                DroneOrder.ReturnToBay => DroneActivity.ReturningToBay,
                DroneOrder.Orbit => DroneActivity.Returning,
                _ => DroneActivity.Idle,
            };
            drone.Orbiting = false;
            var profile = DroneCatalog.Skilled(world, catalog, pilotId, item);
            if (workOrder)
            {
                drone.Activity = UtilityDroneRules.Activity(profile.Utility!.Kind);
            }
            drone.SpeedLimit = profile.Kind == CombatDroneKind.Sentry ? 0 : profile.MaximumSpeed;
            if (order == DroneOrder.Reconnect)
            {
                drone.UpdatedAt = now;
            }
        }
        world.SaveChanges();
        transaction.Commit();
    }

    internal static DroneContact Contact(WorldDbContext world, CatalogDbContext catalog, WorldDrone drone)
    {
        var item = world.Set<OwnedItem>().Find(drone.ItemId)!;
        var profile = MutationCatalog.IsResult(catalog, item.TypeId)
            ? DroneCatalog.Skilled(new SqlWorldAction(world), catalog, drone.PilotId, item, drone.ControllerShipId)
            : DroneCatalog.Skilled(world, catalog, drone.PilotId, item.TypeId, drone.ControllerShipId);
        profile = AreaWeaponRules.ApplyDroneEffects(profile, PlayerEwarStore.Active(world, drone.ItemId));
        return new(
            drone.ItemId,
            drone.PilotId,
            drone.ControllerShipId,
            drone.CorporationId,
            drone.SystemId ?? 0,
            profile,
            drone.Activity,
            drone.TargetId,
            new(drone.X, drone.Y, drone.Z),
            new(drone.VelocityX, drone.VelocityY, drone.VelocityZ),
            new(
                drone.ItemId,
                profile.Defense,
                new(
                    Math.Min(profile.Defense.Shield, drone.Shield),
                    Math.Max(0, profile.Defense.Armor - drone.ArmorDamage),
                    Math.Max(0, profile.Defense.Structure - drone.StructureDamage)
                )
            ),
            drone.ShotAt,
            drone.ShotTargetId,
            drone.SpeedLimit,
            drone.Orbiting,
            DroneDelegationPersistence.Read(drone)
        );
    }

    public bool HasControlled(long pilotId, long shipId) =>
        LiveWorld.Find(database.Path)?.CombatForShip(shipId)?.HasControlledDrones(pilotId, shipId)
        ?? ListControllers().Contains((pilotId, shipId));

    private IReadOnlySet<(long Pilot, long Ship)> ListControllers() =>
        LiveReadModels.Find(database.Path)?.DroneControllers(ReadControllers) ?? ReadControllers();

    private IReadOnlySet<(long Pilot, long Ship)> ReadControllers() =>
        WorldActionScope.Inspect(
            database,
            world =>
                world
                    .Filter<WorldDrone>(d => d.ControllerShipId != 0 && d.SystemId != null)
                    .Select(d => new { d.PilotId, d.ControllerShipId })
                    .AsEnumerable()
                    .Select(d => (d.PilotId, d.ControllerShipId))
                    .ToHashSet()
        );

    public IReadOnlyList<DroneContact> List(int systemId, long now) =>
        LiveWorld.Find(database.Path)?.CombatForSystem(systemId)?.Drones(systemId, now)
        ?? (LiveReadModels.Find(database.Path)?.Drones(systemId, () => ReadContacts(systemId)) ?? ReadContacts(systemId))
            .Select(contact => FighterMobilityRules.Apply(contact, now))
            .ToArray();

    private IReadOnlyList<DroneContact> ReadContacts(int systemId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
                world
                    .Filter<WorldDrone>(d => d.SystemId == systemId)
                    .AsEnumerable()
                    .Where(d => world.Set<SavedCapsuleerSuspension>().Find(d.PilotId) is null)
                    .Select(d => Contact(world, catalog, d))
                    .ToArray()
        );
    }

    public bool WasDestroyed(long droneId)
    {
        // NPC destruction moves the item to the graveyard. Scooping a damaged drone
        // can change its owner's durability skills, but must never play an explosion.
        return WorldActionScope.Inspect(
            database,
            world => world.Set<OwnedItem>().Find(droneId)?.LocationId == (int)InventoryLocation.Graveyard
        );
    }

    public IReadOnlyDictionary<long, ShipHealth> BayHealth(long pilotId, long shipId, IReadOnlySet<long> ids)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                var items = ids.Select(id => world.Set<OwnedItem>().Find(id))
                    .OfType<OwnedItem>()
                    .Where(i => i.OwnerId == pilotId && i.LocationId == shipId && i.FlagId == (int)InventoryFlag.DroneBay)
                    .ToArray();
                if (items.Length != ids.Count)
                {
                    throw new InvalidDataException("Read damage only for your ship's stored drones.");
                }
                return items.ToDictionary(
                    i => i.Id,
                    i =>
                    {
                        if (world.Set<WorldDrone>().Find(i.Id) is { } saved)
                        {
                            return Contact(world, catalog, saved).Health;
                        }
                        var defense = ShipHealth.DefenseFrom(MutaplasmidStore.Attributes(world, catalog, i.Id, i.TypeId));
                        return new ShipHealth(i.Id, defense, defense.Undamaged);
                    }
                );
            }
        );
    }

    public DroneUpdate Advance(long pilotId, long now, int stamp) =>
        LiveCombatRuntime
            .Find(database.Path, pilotId)
            ?.AdvanceDrones(
                pilotId,
                now,
                stamp,
                presence,
                damageEvents,
                fleets,
                (rolls, endpoints) => SettleAdvance(pilotId, now, stamp, rolls, endpoints)
            )
        ?? SettleAdvance(pilotId, now, stamp);

    private TransactionParticipants AdvanceParticipants(
        WorldAction world,
        long pilot,
        long now,
        IReadOnlyCollection<long>? endpoints,
        long? standup = null
    )
    {
        var owner = world.Pilots.Find(pilot) ?? throw new InvalidDataException("Choose an existing pilot.");
        long ship = standup ?? owner.ActiveShipId;
        var candidates = new HashSet<long>(endpoints ?? []);
        if (endpoints is null)
        {
            var drones = world
                .Filter<WorldDrone>(row =>
                    row.PilotId == pilot && (standup == null ? row.ControllerShipId != 0 : row.ControllerShipId == ship)
                )
                .ToArray();
            candidates.UnionWith(drones.Select(row => row.TargetId));
            foreach (long delegateShip in drones.Select(row => row.DelegateShipId).Where(id => id > 0).Distinct())
            {
                var triggers = DroneCombatPersistence.Read(world, delegateShip);
                candidates.UnionWith([delegateShip, triggers.Offensive.OtherId, triggers.Incoming.OtherId]);
            }
            if (standup is null && Settings(world, pilot).Aggressive)
            {
                candidates.UnionWith(world.Filter<NpcAggression>(row => row.TargetShipId == ship).Select(row => row.NpcId));
                candidates.UnionWith(
                    world
                        .Filter<SavedPilotHostility>(row => row.TargetShipId == ship && row.ExpiresAt > now)
                        .Select(row => row.SourceShipId)
                );
            }
        }
        HashSet<long> ships = [ship];
        HashSet<long> pilots = [pilot];
        HashSet<long> npcs = [];
        foreach (long id in candidates.Where(id => id > 0 && id != ship))
        {
            if (world.Set<WorldNpc>().Find(id) is not null)
            {
                npcs.UnionWith(NpcHostility.Participants(world, id));
            }
            else if (world.Set<WorldDrone>().Find(id) is { } companion)
            {
                pilots.Add(companion.PilotId);
                if (companion.ControllerShipId > 0)
                {
                    ships.Add(companion.ControllerShipId);
                }
            }
            else
            {
                ships.Add(id);
                npcs.UnionWith(ShipLossPersistence.LossNpcParticipants(world, database.Path, id));
            }
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        return new(
            systems: [standup is null ? CurrentSystem(catalog, owner) : world.Set<SavedStructure>().Find(ship)!.SystemId],
            pilots: pilots,
            ships: ships,
            resources: npcs.Select(id => new SimulationResource(SharedSimulationResource.Npc, id))
        );
    }

    private DroneUpdate SettleAdvance(
        long pilotId,
        long now,
        int stamp,
        IReadOnlyDictionary<long, double>? rolls = null,
        IReadOnlyCollection<long>? endpoints = null,
        StructureControlToken? standup = null,
        IReadOnlySet<long>? structureLocks = null
    )
    {
        using WorldActionScope transaction = new(
            database,
            select: world => AdvanceParticipants(world, pilotId, now, endpoints, standup?.StructureId)
        );
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Choose an existing pilot.");
        var ship = pilot.ActiveShip;
        var host = standup is null ? null : RequireStandupHost(world, catalog, standup, attack: false);
        long hostId = host?.Id ?? ship.Id;
        int hostType = host?.TypeId ?? ship.TypeId;
        SpacePosition? source =
            host is not null ? StructureCombatTargets.Position(host)
            : ship.Position is { } shipPosition ? Position(shipPosition)
            : null;
        int systemId = host?.SystemId ?? CurrentSystem(catalog, pilot);
        List<InventoryChange> changes = [];
        List<DroneHit> hits = [];
        List<PilotDamage> pilotHits = [];
        bool protection = host is null
            ? Eden.World.Flight.PilotCapitalTravelStore.ProtectedIndustry(world, ship.Id, now)
            : !StructureTargetingRules.Active(host.HasCore, host.State);
        var settings = Settings(world, pilotId);
        var shipAttributes = host is null ? PilotFittingStore.ShipAttributes(world, catalog, pilot) : catalog.FittingAttributes(hostType);
        var snapshot = host is null ? world.CachedFittingSnapshot(pilotId, ship.Id, world.FitRevision(pilotId)) : null;
        var fitting = host is null && snapshot is null ? FittingCalculation.Read(world, catalog, pilot) : null;
        int allowedCount = host is null ? checked((int)(snapshot?.DroneControlLimit ?? DroneCatalog.ControlLimit(fitting!))) : 0;
        bool sourceDestroyed =
            host is null && PilotHealthStore.Read(world, ship.Id, ShipHealth.DefenseFrom(shipAttributes), now).Remaining.Destroyed;
        double allowedBandwidth = shipAttributes.GetValueOrDefault(DogmaAttributeId.DroneBandwidth);
        double controlRange = host is null
            ? snapshot?.DroneControlDistance ?? fitting!.Graph.Read(pilotId, DogmaAttributeId.DroneControlDistance)
            : 0;
        int controlledCount = 0;
        double controlledBandwidth = 0;
        bool released = false;
        double incursionDamage = IncursionSystemEffectStore.WeaponDamage(world, systemId, now);
        bool supportsDrones = host is null && DroneRules.SupportsHull(ship.TypeId);
        bool supportsFighters = host is not null || FighterDeckRules.Supports(catalog.RequireItem(ship.TypeId).GroupId, ship.TypeId);
        foreach (
            var drone in world
                .Set<WorldDrone>()
                .Where(d =>
                    d.PilotId == pilotId
                    && d.ControllerShipId != 0
                    && d.SystemId != null
                    && (standup == null || d.ControllerShipId == hostId)
                )
                .OrderBy(d => d.ItemId)
                .ToArray()
        )
        {
            if (
                host is not null
                    ? drone.Activity == DroneActivity.ReturningToBay
                    : drone.ControllerShipId != ship.Id && world.Set<SavedStructure>().Find(drone.ControllerShipId) is not null
            )
            {
                // The structure's recovery clock owns the squadron after the gunner undocks.
                continue;
            }
            bool fighterTube =
                world.Set<OwnedItem>().Find(drone.ItemId) is { } controlledItem && FighterDeckRules.IsTube(controlledItem.FlagId);
            if (
                source is not { } origin
                || !(fighterTube ? supportsFighters : supportsDrones)
                || sourceDestroyed
                || drone.ControllerShipId != hostId
                || systemId != drone.SystemId
                || !fighterTube && origin.DistanceTo(new(drone.X, drone.Y, drone.Z)) > DroneRules.ShutdownDistance
            )
            {
                if (host is null)
                {
                    Release(drone);
                }
                else
                {
                    Abandon(world, drone);
                }
                released = true;
                continue;
            }
            if (fighterTube)
            {
                AdvanceFighterTackle(world, catalog, drone, now);
                if (host is null)
                {
                    CompleteFighterMicroJump(world, drone, now);
                }
            }
            var contact = Contact(world, catalog, drone, now);
            var profile = contact.Profile;
            bool qualified = true;
            try
            {
                if (host is null)
                {
                    PilotSkillReader.CheckRequirements(world, catalog, pilotId, profile.TypeId);
                }
            }
            catch (InvalidDataException)
            {
                qualified = false;
            }
            bool fighter = profile.FighterGroup != 0;
            if (!qualified || !fighter && (controlledCount >= allowedCount || controlledBandwidth + profile.Bandwidth > allowedBandwidth))
            {
                Release(drone);
                released = true;
                continue;
            }
            if (!fighter)
            {
                controlledCount++;
                controlledBandwidth += profile.Bandwidth;
            }
            var anchor = host is null ? AdvanceDelegation(world, catalog, pilot, drone, contact, systemId, now) : null;
            contact = contact with
            {
                Activity = drone.Activity,
                TargetId = drone.TargetId,
                Delegation = DroneDelegationPersistence.Read(drone),
            };
            if (now <= drone.UpdatedAt)
            {
                continue;
            }
            if (fighter && AdvanceFighterMovement(world, catalog, drone, contact, now))
            {
                continue;
            }
            if (
                profile.Sacrifice is not null
                && AdvanceFighterSacrifice(world, catalog, pilot, drone, contact, now, stamp, host, structureLocks, protection)
            )
            {
                continue;
            }
            if (host is not null && drone.Activity == DroneActivity.Fighting)
            {
                try
                {
                    if (protection || structureLocks?.Contains(drone.TargetId) != true)
                    {
                        throw new InvalidDataException("The structure no longer has a target lock.");
                    }
                    _ = ResolveFighterAbilityTarget(world, catalog, pilot, drone.TargetId, systemId, now, host);
                }
                catch (InvalidDataException)
                {
                    CancelWork(world, drone, preserveTackle: true);
                    drone.Activity = DroneActivity.Idle;
                    drone.TargetId = hostId;
                }
            }
            if (profile.Utility is { } utility)
            {
                RequireResident();
                if (protection && utility.Offensive)
                {
                    CancelWork(world, drone);
                    drone.Activity = DroneActivity.Idle;
                    drone.TargetId = hostId;
                    continue;
                }
                if (AdvanceWork(world, catalog, pilot, drone, contact, controlRange, now, stamp, changes, host))
                {
                    continue;
                }
            }
            // One bounded step per observed interval. Offline/late callbacks never replay combat.
            double seconds = Math.Min(1, (now - drone.UpdatedAt) / (double)TimeSpan.TicksPerSecond);
            if (
                !fighter
                && !protection
                && profile.Damage.Total > 0
                && drone.DelegationMode == DroneDelegationMode.None
                && drone.Activity == DroneActivity.Idle
                && settings.Aggressive
            )
            {
                var attacking = world
                    .Set<NpcAggression>()
                    .Where(a => a.TargetShipId == ship.Id && a.LastShotAt > drone.CommandedAt)
                    .Select(a => a.NpcId)
                    .ToArray();
                var candidates = world
                    .Set<WorldNpc>()
                    .Where(n =>
                        Enumerable.Contains(attacking, n.Id)
                        && n.SystemId == drone.SystemId
                        && n.DestroyedAt == null
                        && n.RetiredAt == null
                        && n.Navigation != NpcNavigationState.Warping
                    )
                    .AsEnumerable()
                    .Where(n => origin.DistanceTo(NpcMotion.Position(n)) <= controlRange)
                    .Select(n => n.Id)
                    .Concat(AutomaticTargets(world, catalog, pilot, drone.CommandedAt, systemId, controlRange, now))
                    .Order()
                    .ToArray();
                if (candidates.Length > 0)
                {
                    drone.Activity = DroneActivity.Fighting;
                    drone.TargetId = candidates[settings.FocusFire ? 0 : (int)(drone.ItemId % candidates.Length)];
                }
            }
            if (
                drone.Activity == DroneActivity.Fighting
                && !PlayerEwarRules.CanTarget(PlayerEwarStore.Active(world, drone.ItemId), drone.TargetId)
            )
            {
                drone.Activity = DroneActivity.Idle;
                drone.TargetId = 0;
            }
            var npc = drone.Activity == DroneActivity.Fighting ? world.Set<WorldNpc>().Find(drone.TargetId) : null;
            if (
                npc is not null
                && (
                    npc.DestroyedAt.HasValue
                    || npc.RetiredAt.HasValue
                    || npc.Navigation == NpcNavigationState.Warping
                    || npc.SystemId != drone.SystemId
                    || !MilitiaHubStore.CanAttack(world, npc, pilot)
                    || drone.DelegationMode != DroneDelegationMode.None && origin.DistanceTo(NpcMotion.Position(npc)) > controlRange
                )
            )
            {
                npc = null;
            }
            var structure = drone.Activity == DroneActivity.Fighting ? StructureCombatTargets.Find(world, drone.TargetId) : null;
            if (structure is not null)
            {
                try
                {
                    if (host is null)
                    {
                        StructureCombatTargets.Check(world, catalog, structure, now, pilotId);
                    }
                    if (
                        structure.SystemId != systemId
                        || drone.DelegationMode != DroneDelegationMode.None
                            && origin.DistanceTo(StructureCombatTargets.Position(structure))
                                - StructureCatalog.Require(catalog, structure.TypeId).Radius
                                > controlRange
                    )
                    {
                        structure = null;
                    }
                }
                catch (InvalidDataException)
                {
                    structure = null;
                }
            }
            var companion =
                profile.SpaceSuperiority && drone.Activity == DroneActivity.Fighting
                    ? FighterTarget(world, catalog, pilot, drone.TargetId, systemId, now)
                    : null;
            var victim =
                npc is null && structure is null && companion is null && drone.Activity == DroneActivity.Fighting
                    ? FindVictim(world, catalog, pilot, drone.TargetId, systemId, now)
                    : null;
            var victimContact = victim is null ? null : FindContact(world, victim, systemId, now);
            if (
                drone.DelegationMode != DroneDelegationMode.None
                && victimContact is not null
                && origin.DistanceTo(victimContact.Position) > controlRange
            )
            {
                victimContact = null;
            }
            AggressionDecision? decision = null;
            if (host is null && (victimContact is not null || companion is not null))
            {
                try
                {
                    decision = CrimewatchPersistence.CheckPlayer(world, catalog, pilot, companion?.Owner ?? victim!, systemId, now);
                }
                catch (InvalidDataException)
                {
                    companion = null;
                    victimContact = null;
                }
            }
            if (npc is null && structure is null && companion is null && victimContact is null && drone.Activity == DroneActivity.Fighting)
            {
                drone.Activity = DroneActivity.Idle;
                drone.TargetId = anchor?.ShipId ?? hostId;
            }
            var target =
                companion is not null ? companion.Contact.Position
                : structure is not null ? StructureCombatTargets.Position(structure)
                : npc is null ? victimContact?.Position ?? anchor?.Position ?? origin
                : NpcMotion.Position(npc);
            float radius =
                companion?.Contact.Profile.Radius
                ?? (float)(
                    catalog
                        .FittingType(structure?.TypeId ?? npc?.TypeId ?? (victimContact is null ? hostType : victim!.ActiveShip.TypeId))
                        ?.Radius
                    ?? 0
                );
            if (npc is null && structure is null && companion is null && victimContact is null && anchor is not null)
            {
                radius = (float)anchor.Radius;
            }
            if (
                drone.Activity == DroneActivity.Returning
                && contact.Position.DistanceTo(target) - radius - profile.Radius <= profile.OrbitRange + DroneRules.LaunchOffset
            )
            {
                drone.Activity = DroneActivity.Idle;
            }
            if (fighter && AdvanceRecallWarp(world, drone, contact, target, radius, now))
            {
                continue;
            }
            double recoveryRange = fighter ? FighterDeckRules.RecoveryRange : DroneRules.RecallRange;
            if (
                drone.Activity == DroneActivity.ReturningToBay
                && contact.Position.DistanceTo(target) - radius - profile.Radius <= recoveryRange
            )
            {
                double available =
                    shipAttributes.GetValueOrDefault(DogmaAttributeId.DroneCapacity)
                    - InventoryPersistence.UsedVolume(world, catalog, pilotId, ship.Id, (int)InventoryFlag.DroneBay);
                if (fighter || available >= profile.Volume)
                {
                    var item = world.Set<OwnedItem>().Find(drone.ItemId)!;
                    var previous = PilotInventoryStore.Read(catalog, item);
                    item.LocationId = ship.Id;
                    if (!fighter)
                    {
                        item.FlagId = (int)InventoryFlag.DroneBay;
                    }
                    else
                    {
                        PilotFighterDeckStore.StartRefuelling(world, catalog, drone, item.TypeId, now);
                    }
                    Stow(world, drone);
                    changes.Add(new(PilotInventoryStore.Read(catalog, item), previous));
                    continue;
                }
                drone.Activity = DroneActivity.Idle;
                drone.TargetId = ship.Id;
            }
            contact = DroneRules.Move(
                contact with
                {
                    Activity = drone.Activity,
                    TargetId = drone.TargetId,
                },
                target,
                radius,
                drone.Activity != DroneActivity.ReturningToBay,
                stamp,
                seconds
            );
            (drone.X, drone.Y, drone.Z) = (contact.Position.X, contact.Position.Y, contact.Position.Z);
            (drone.VelocityX, drone.VelocityY, drone.VelocityZ) = (contact.Velocity.X, contact.Velocity.Y, contact.Velocity.Z);
            if (!fighter && contact.Position.DistanceTo(origin) > DroneRules.ShutdownDistance)
            {
                if (host is null)
                {
                    Release(drone);
                }
                else
                {
                    Abandon(world, drone);
                }
                released = true;
                continue;
            }
            drone.SpeedLimit = contact.SpeedLimit;
            drone.Orbiting = contact.Orbiting;
            drone.Shield = ChargedResource.Recharged(
                drone.Shield,
                profile.Defense.Shield,
                profile.Defense.ShieldRechargeMilliseconds,
                seconds * 1000
            );
            drone.UpdatedAt = now;
            if (
                protection
                || profile.Damage.Total <= 0
                || npc is null && structure is null && companion is null && victimContact is null
                || drone.ReadyAt > now
                || contact.Position.DistanceTo(target) - radius - profile.Radius > profile.Optimal + profile.Falloff * 2
            )
            {
                continue;
            }
            var attributes =
                companion is not null ? catalog.FittingAttributes(companion.Contact.Profile.TypeId)
                : structure is not null ? catalog.FittingAttributes(structure.TypeId)
                : npc is null ? PilotFittingStore.ShipAttributes(world, catalog, victim!.Id, incursionTime: now)
                : PlayerEwarStore.NpcAttributes(world, npc.Id, PilotFittingStore.ReadAttributes(catalog, npc.TypeId));
            var damage = DroneRules.Shot(
                contact,
                target,
                companion is not null ? companion.Contact.Velocity
                    : structure is not null ? SpacePosition.Zero
                    : npc is null ? victimContact!.Velocity
                    : NpcMotion.Velocity(npc),
                attributes.GetValueOrDefault(DogmaAttributeId.SignatureRadius) * (companion?.Contact.MobilitySignatureMultiplier ?? 1),
                rolls is not null && rolls.TryGetValue(drone.ItemId, out double roll)
                    ? roll
                    : RandomNumberGenerator.GetInt32(ProbabilityResolution) / (double)ProbabilityResolution,
                radius
            );
            if (profile.SpaceSuperiority)
            {
                damage = damage.Scale(
                    attributes.GetValueOrDefault(
                        DogmaAttributeId.AntiFighterMissileResistance,
                        FighterCombatCatalog.DefaultAntiFighterResistance
                    )
                );
            }
            double quality = damage.Total / (profile.Damage.Total * Math.Max(1, contact.SquadronSize));
            if (!fighter && incursionDamage != 1)
            {
                damage = damage.Scale(incursionDamage);
            }
            drone.ReadyAt = checked(now + (long)Math.Ceiling(profile.CycleMilliseconds * TimeSpan.TicksPerMillisecond));
            if (host is not null)
            {
                StandupAggression(world, catalog, pilot, host, drone.TargetId, companion?.Owner ?? victim, npc, now, drone.ReadyAt);
            }
            DroneHit hit;
            if (companion is not null)
            {
                if (host is null)
                {
                    CrimewatchPersistence.Player(world, catalog, pilot.Id, companion.Owner.Id, systemId, decision!, now, drone.ReadyAt);
                }
                var result = SmartbombStore.DamageDrone(world, companion.Row, companion.Contact, damage, now);
                hit = new(drone.ItemId, profile.TypeId, companion.Row.ItemId, result.Applied, damage, result.Health, quality);
            }
            else if (structure is not null)
            {
                if (host is null)
                {
                    StructureCombatTargets.Aggress(world, pilotId, structure.Id, systemId, now, drone.ReadyAt);
                }
                var attacker = FighterAttacker(world, pilot, profile.TypeId, host);
                var result = StructureCombatTargets.Apply(world, catalog, structure, damage, now, attacker);
                hit = new(drone.ItemId, profile.TypeId, structure.Id, result.Applied, damage, result.Health, quality);
            }
            else if (npc is null)
            {
                if (host is null)
                {
                    CrimewatchPersistence.Player(world, catalog, pilot.Id, victim!.Id, systemId, decision!, now, drone.ReadyAt);
                }
                var impact = ApplyPilotDamage(
                    world,
                    catalog,
                    pilot,
                    victim!,
                    drone,
                    profile,
                    attributes,
                    damage,
                    now,
                    fighter ? null : quality,
                    host
                );
                pilotHits.Add(impact.Damage);
                hit = impact.Hit;
            }
            else
            {
                var result = ApplyFighterNpcDamage(world, catalog, pilot, npc, attributes, damage, now, profile.TypeId, host);
                if (host is null)
                {
                    CrimewatchPersistence.Npc(world, pilot.Id, systemId, drone.ReadyAt);
                }
                hit = new(drone.ItemId, profile.TypeId, npc.Id, result.Applied, damage, result.Health, quality);
            }
            drone.ShotAt = now;
            drone.ShotTargetId = hit.TargetId;
            hits.Add(hit);
        }
        world.SaveChanges();
        transaction.Commit();
        transaction.Dispose();
        foreach (var impact in pilotHits)
        {
            damageEvents.Publish(impact);
        }
        if (hits.Any(h => h.Health.Remaining.Destroyed))
        {
            security.Publish();
        }
        return new(changes, hits, released);
    }

    internal static void Stow(WorldAction world, WorldDrone drone)
    {
        drone.SystemId = null;
        Release(drone);
        LoseCompanionTargets(world, drone.ItemId);
    }

    private static void LoseCompanionTargets(WorldAction world, long itemId)
    {
        if (world is not EconomyTransaction resident)
        {
            return;
        }
        world.AfterCommit(() => world.TargetLocks?.RemoveShip(itemId));
        if (resident.MissileHistory(itemId) is null)
        {
            return;
        }
        // A recovered or warping companion can return with the same ID before the next flight tick.
        foreach (
            var row in world.Filter<WorldMissile>(m =>
                m.TargetId == itemId && m.TargetKind == MissileTargetKind.Drone && m.Status == MissileFlightStatus.Flying
            )
        )
        {
            var payload = row.Payload();
            row.Save(payload with { Flight = MissileFlightRules.LoseTarget(payload.Flight), Target = null });
        }
    }

    private static void Release(WorldDrone drone)
    {
        DroneDelegationPersistence.Write(drone, null);
        drone.ControllerShipId = 0;
        drone.TargetId = 0;
        drone.Activity = DroneActivity.Idle;
        drone.Orbiting = false;
        drone.SpeedLimit = 0;
        drone.ShotAt = 0;
        drone.ShotTargetId = 0;
        drone.VelocityX = drone.VelocityY = drone.VelocityZ = 0;
    }

    public void Release(long pilotId, long shipId) => ReleaseControl(pilotId, shipId, disconnecting: false);

    public void Disconnect(long pilotId, long shipId) => ReleaseControl(pilotId, shipId, disconnecting: true);

    private void ReleaseControl(long pilotId, long shipId, bool disconnecting)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId], ships: [shipId]));
        Release(transaction.World, pilotId, shipId, disconnecting);
        transaction.Commit();
    }

    internal static void Release(WorldAction world, long pilotId, long shipId, bool disconnecting = false)
    {
        foreach (var drone in world.Filter<WorldDrone>(d => d.PilotId == pilotId && d.ControllerShipId == shipId))
        {
            bool retainFighter =
                disconnecting && world.Set<OwnedItem>().Find(drone.ItemId) is { } item && FighterDeckRules.IsTube(item.FlagId);
            if (retainFighter && drone.Activity == DroneActivity.ReturningToBay)
            {
                continue;
            }
            Abandon(world, drone);
            if (retainFighter)
            {
                drone.ControllerShipId = shipId;
                drone.TargetId = shipId;
            }
        }
    }

    internal static void Abandon(WorldAction world, WorldDrone drone)
    {
        CancelWork(world, drone);
        Release(drone);
    }
}
