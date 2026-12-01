using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Content;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Docking;
using Eden.World.Fittings;
using Eden.World.Flight;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Eden.World.Structures;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Corporations;

[Injectable]
internal sealed class PilotFleetStore(WorldDatabase database, SqliteWorld lookup, TimeProvider? clock = null) : IPilotFleet
{
    private static readonly (int TypeId, InventoryFlag Slot)[] s_corvetteEquipment =
    [
        (BuildContentPolicy.Current.StartingEquipment.MinerType, InventoryFlag.HighSlot0),
        (BuildContentPolicy.Current.StartingEquipment.WeaponType, InventoryFlag.HighSlot1),
    ];

    internal static OwnedItem[] FitNewCorvette(WorldAction world, long pilotId, long shipId)
    {
        var modules = new OwnedItem[s_corvetteEquipment.Length];
        for (int index = 0; index < modules.Length; index++)
        {
            var (typeId, slot) = s_corvetteEquipment[index];
            var module = new OwnedItem
            {
                Id = world.NextItemId(),
                OwnerId = pilotId,
                TypeId = typeId,
                LocationId = shipId,
                FlagId = (int)slot,
                Quantity = 1,
                Singleton = true,
                Online = true,
            };
            world.Add(module);
            modules[index] = module;
        }
        return modules;
    }

    internal static InventoryItem Read(CatalogDbContext catalog, Ship ship)
    {
        var type = catalog.RequireItem(ship.TypeId);
        var location = ShipStoragePersistence.Location(ship);
        return new(
            ship.Id,
            ship.TypeId,
            ship.OwnerId,
            location.LocationId,
            location.FlagId,
            1,
            type.GroupId,
            type.CategoryId,
            PilotInventoryStore.Volume(catalog, ship.TypeId, singleton: true),
            true
        );
    }

    public IReadOnlyList<InventoryItem> Ships(long pilotId, long stationId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
                world
                    .Filter<Ship>(s =>
                        s.OwnerId == pilotId
                        && (s.StructureId ?? (long)s.StationId) == stationId
                        && s.Position == null
                        && s.StoredInId == null
                    )
                    .OrderBy(s => s.Id)
                    .AsEnumerable()
                    .Select(s => Read(catalog, s))
                    .ToArray()
        );
    }

    public InventoryItem? Find(long pilotId, long shipId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (LiveWorld.Find(database.Path) is { } live)
        {
            return live.Economy.Inspect(world => Owned(world.Ships.Find(shipId)), new(ships: [shipId]));
        }
        using WorldDbContext world = new(database.Path);
        return Owned(world.Ships.AsNoTracking().Include(s => s.Position).SingleOrDefault(s => s.Id == shipId && s.OwnerId == pilotId));

        InventoryItem? Owned(Ship? ship) => ship?.OwnerId == pilotId ? Read(catalog, ship) : null;
    }

    public string Name(long pilotId, long shipId) =>
        WorldActionScope.Inspect(
            database,
            world => world.Filter<Ship>(s => s.OwnerId == pilotId && s.Id == shipId).Select(s => s.Name).Single()
        );

    public string RenameDockedShip(long pilotId, long shipId, string name)
    {
        if (name.Length > FleetDefinitions.MaximumShipNameLength || name.Any(char.IsControl))
        {
            throw new InvalidDataException("Choose a valid ship name.");
        }

        using WorldActionScope transaction = new(database, new(pilots: [pilotId], ships: [shipId]));
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var active = world.Filter<Pilot>(p => p.Id == pilotId).Single().ActiveShip;
        var target = world.Filter<Ship>(s => s.Id == shipId && s.OwnerId == pilotId).SingleOrDefault();
        if (
            active.Position is not null
            || target is not { Position: null, StoredInId: null }
            || target.DockedLocationId != active.DockedLocationId
        )
        {
            throw new InvalidDataException("Rename an owned ship at your current docked location.");
        }

        target.Name = string.IsNullOrWhiteSpace(name) ? catalog.RequireItem(target.TypeId).Name : name.Trim();
        transaction.Commit();
        return target.Name;
    }

    public ShipAssembly Assemble(long pilotId, IReadOnlyList<long> itemIds, string? name, IReadOnlyList<long>? subsystemIds = null)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId], ships: itemIds));
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var result = Assemble(world, catalog, pilotId, itemIds, name, subsystemIds);
        transaction.Commit();
        return result;
    }

    internal static ShipAssembly Assemble(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        IReadOnlyList<long> itemIds,
        string? name,
        IReadOnlyList<long>? subsystemIds = null,
        bool deferSubsystems = false
    )
    {
        var pilot = world.Filter<Pilot>(p => p.Id == pilotId).Single();
        if (
            pilot.ActiveShip.Position is not null
            || itemIds.Count == 0
            || itemIds.Distinct().Count() != itemIds.Count
            || name?.Length > FleetDefinitions.MaximumShipNameLength
            || name?.Any(char.IsControl) == true
            || subsystemIds is { Count: > 0 }
                && (
                    itemIds.Count != 1
                    || subsystemIds.Count != StrategicCruiserRules.RequiredSubsystems
                    || subsystemIds.Distinct().Count() != subsystemIds.Count
                )
        )
        {
            throw new InvalidDataException("Assemble distinct packaged ships in your current station hangar with a valid name.");
        }
        List<long> ships = [];
        List<InventoryChange> changes = [];
        long nextId = world.NextItemId();
        foreach (long id in itemIds)
        {
            // Retrying an assembled ID must not consume a second unit from its old stack.
            if (world.Ships.Find(id) is { } assembled)
            {
                if (
                    assembled.OwnerId != pilotId
                    || assembled.DockedLocationId != pilot.ActiveShip.DockedLocationId
                    || assembled.Position is not null
                    || assembled.StoredInId is not null
                )
                {
                    throw new InvalidDataException("The ship is unavailable in your current hangar.");
                }
                ships.Add(id);
                continue;
            }
            var item = world.Set<OwnedItem>().Find(id);
            if (
                item is null
                || item.OwnerId != pilotId
                || item.LocationId != pilot.ActiveShip.DockedLocationId
                || item.FlagId != (int)InventoryFlag.Hangar
                || item.Singleton
            )
            {
                throw new InvalidDataException("The packaged ship is unavailable in your current hangar.");
            }
            var type = catalog.RequireItem(item.TypeId);
            if (!HullCatalog.CanAssemble(catalog, type, type.CategoryId))
            {
                throw new InvalidDataException("This hull is not supported for assembly yet.");
            }
            bool strategic = type.GroupId == (int)HullClass.StrategicCruiser;
            if (!deferSubsystems && strategic != (subsystemIds is { Count: > 0 }))
            {
                throw new InvalidDataException("A strategic cruiser requires exactly four compatible subsystems for assembly.");
            }
            if (
                CapitalTravelRules.Supercapital(type.GroupId)
                && (
                    pilot.ActiveShip.StructureId is not long structureId
                    || world.Set<SavedStructure>().Find(structureId) is not { } host
                    || !StructureRules.Operational(host.State)
                    || host.TypeId != StructureIndustryRules.Sotiyo
                        && !StructureRules.CanDock(StructureCatalog.Require(catalog, host.TypeId), host.State, type.GroupId)
                )
            )
            {
                throw new InvalidDataException("Assemble supercapitals in a Keepstar or Sotiyo.");
            }
            var (ship, remainder, previous) = AssembleHull(
                world,
                catalog,
                item,
                type,
                pilot.ActiveShip.StationId,
                pilot.ActiveShip.StructureId,
                name,
                nextId
            );
            if (remainder is not null)
            {
                changes.Add(remainder);
                nextId++;
            }
            changes.Add(new(Read(catalog, ship), previous));
            if (PilotTacticalStanceStore.EnsureDefault(world, catalog, ship, nextId) is { } mode)
            {
                changes.Add(mode);
                nextId++;
            }
            ships.Add(ship.Id);
            if (strategic && subsystemIds is { Count: > 0 })
            {
                var selected = subsystemIds.Select(RequireSubsystem).ToArray();
                changes.AddRange(SubsystemFitting.Install(world, catalog, pilot, ship, selected, replace: false));
                SubsystemFitting.RequireComplete(world, catalog, ship);
            }
        }
        world.SaveChanges();
        return new(ships, changes);

        (OwnedItem Item, int Flag) RequireSubsystem(long id)
        {
            var item = world.Set<OwnedItem>().Find(id);
            if (
                item is null
                || item.OwnerId != pilotId
                || item.LocationId != pilot.ActiveShip.DockedLocationId
                || item.FlagId != (int)InventoryFlag.Hangar
            )
            {
                throw new InvalidDataException("Choose owned subsystems in your current personal hangar.");
            }
            return (item, (int)InventoryFlag.AutoFit);
        }
    }

    internal static (Ship Hull, InventoryChange? Remainder, InventoryItem? Previous) AssembleHull(
        WorldAction world,
        CatalogDbContext catalog,
        OwnedItem item,
        CatalogItemDefinition type,
        int stationId,
        long? structureId = null,
        string? name = null,
        long? splitId = null
    )
    {
        if (item.Singleton || item.Quantity <= 0)
        {
            throw new InvalidDataException("Choose a packaged ship with at least one unit.");
        }
        var before = PilotInventoryStore.Read(catalog, item);
        bool whole = item.Quantity == 1;
        long shipId = whole ? item.Id : splitId ?? world.NextItemId();
        InventoryChange? remainder = null;
        if (whole)
        {
            world.Remove(item);
        }
        else
        {
            item.Quantity--;
            remainder = new(PilotInventoryStore.Read(catalog, item), before);
        }
        var ship = world
            .Ships.Add(
                new()
                {
                    Id = shipId,
                    OwnerId = item.OwnerId,
                    TypeId = item.TypeId,
                    StationId = stationId,
                    StructureId = structureId,
                    Name = string.IsNullOrWhiteSpace(name) ? type.Name : name.Trim(),
                }
            )
            .Entity;
        return (ship, remainder, whole ? before : null);
    }

    public ShipBoarding Leave(long pilotId, long expectedShipId)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId], ships: [expectedShipId]));
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = world.Filter<Pilot>(p => p.Id == pilotId).Single();
        var old = pilot.ActiveShip;
        if (
            old.Id != expectedShipId
            || old.OwnerId != pilotId
            || old.Position is not null
            || old.StoredInId is not null
            || catalog.FittingType(old.TypeId)?.GroupId == FleetDefinitions.CapsuleGroup
        )
        {
            throw new InvalidDataException("Leave the ship you are currently piloting while docked in a station.");
        }
        var type =
            (
                catalog.FittingType(FleetDefinitions.CapsuleType) is { GroupId: FleetDefinitions.CapsuleGroup } capsuleDefinition
                    ? capsuleDefinition
                    : null
            ) ?? throw new InvalidDataException("The catalog has no capsule.");
        var capsule = world
            .Filter<Ship>(s =>
                s.OwnerId == pilotId
                && s.TypeId == type.Id
                && (s.StructureId ?? (long)s.StationId) == old.DockedLocationId
                && s.Position == null
                && s.StoredInId == null
            )
            .OrderBy(s => s.Id)
            .FirstOrDefault();
        bool created = capsule is null;
        capsule ??= world
            .Add(
                new Ship
                {
                    Id = world.NextItemId(),
                    OwnerId = pilotId,
                    TypeId = type.Id,
                    StationId = old.StationId,
                    StructureId = old.StructureId,
                    Name = type.Name,
                }
            )
            .Entity;
        pilot.ActiveShip = capsule;
        pilot.ActiveShipId = capsule.Id;
        world.SaveChanges();
        var changes = created ? new InventoryChange[] { new(Read(catalog, capsule), null) } : [];
        var activePilot = lookup.FindPilot(world, pilot.AccountId, pilotId)!;
        transaction.Commit();
        return new(activePilot, changes);
    }

    public ShipBoarding Board(long pilotId, long shipId, long previousShipId)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId], ships: [shipId, previousShipId]));
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var changes = Board(
            world,
            catalog,
            pilotId,
            shipId,
            previousShipId,
            (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime.ToFileTimeUtc()
        );
        var activePilot = lookup.FindPilot(world, world.Pilots.Find(pilotId)!.AccountId, pilotId)!;
        transaction.Commit();
        return new(activePilot, changes);
    }

    internal static IReadOnlyList<InventoryChange> Board(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long shipId,
        long previousShipId,
        long now
    )
    {
        var pilot = world.Filter<Pilot>(p => p.Id == pilotId).Single();
        var ship = world.Filter<Ship>(s => s.Id == shipId && s.OwnerId == pilotId).SingleOrDefault();
        if (
            pilot.ActiveShip.Position is not null
            || ship is null
            || ship.Position is not null
            || ship.StoredInId is not null
            || ship.DockedLocationId != pilot.ActiveShip.DockedLocationId
            || (pilot.ActiveShipId != previousShipId && pilot.ActiveShipId != shipId)
        )
        {
            throw new InvalidDataException("Board an assembled ship you own at your current docked station.");
        }
        PilotSkillReader.CheckRequirements(world, catalog, pilotId, ship.TypeId);
        SubsystemFitting.RequireComplete(world, catalog, ship);
        if (pilot.ActiveShipId != shipId)
        {
            PilotTaskTrackingStore.Record(world, catalog, pilotId, now, TaskEvents.Boarded);
        }
        List<InventoryChange> changes = [];
        if (PilotTacticalStanceStore.EnsureDefault(world, catalog, ship) is { } mode)
        {
            changes.Add(mode);
        }
        AdoptShip(world, catalog, pilot, ship, changes);
        return changes;
    }

    public ShipBoarding RecoverCorvette(long pilotId, long previousShipId, long stationId)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId], ships: [previousShipId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var result = RecoverCorvette(transaction.World, catalog, pilotId, previousShipId, stationId);
        transaction.Commit();
        return result;
    }

    internal ShipBoarding RecoverCorvette(WorldAction world, CatalogDbContext catalog, long pilotId, long previousShipId, long stationId)
    {
        var pilot = world.Filter<Pilot>(p => p.Id == pilotId).Single();
        var active = pilot.ActiveShip;
        if (active.Position is not null || active.DockedLocationId != stationId)
        {
            throw new InvalidDataException("Board your recovery corvette while docked at your current station.");
        }
        int activeGroup = catalog.RequireItem(active.TypeId).GroupId;
        if (pilot.ActiveShipId != previousShipId)
        {
            // A repeated request cannot create another kit, even after its old capsule was removed.
            if (
                activeGroup == FleetDefinitions.CorvetteGroup
                && (
                    !world.Ships.Any(s => s.Id == previousShipId)
                    || world.Ships.Any(s =>
                        s.Id == previousShipId
                        && s.OwnerId == pilotId
                        && (s.StructureId ?? (long)s.StationId) == stationId
                        && s.Position == null
                        && s.StoredInId == null
                    )
                )
            )
            {
                return new(lookup.FindPilot(world, pilot.AccountId, pilotId)!, []);
            }
            throw new InvalidDataException("The active ship changed before recovery.");
        }
        if (activeGroup == FleetDefinitions.CorvetteGroup)
        {
            throw new InvalidDataException("You are already aboard a corvette.");
        }
        int typeId = checked(
            (int)(
                catalog.Require(CatalogData.Client.Races, (long)pilot.RaceId).ShipTypeID
                ?? throw new InvalidDataException("The pilot's race has no starter corvette.")
            )
        );
        var type = catalog.RequireItem(typeId);
        if (type.GroupId != FleetDefinitions.CorvetteGroup)
        {
            throw new InvalidDataException("The recovery hull is not a corvette.");
        }
        PilotSkillReader.CheckRequirements(world, catalog, pilotId, typeId);
        foreach (var equipment in s_corvetteEquipment)
        {
            PilotSkillReader.CheckRequirements(world, catalog, pilotId, equipment.TypeId);
        }

        var candidates = world
            .Ships.Include(s => s.Position)
            .Where(s =>
                s.OwnerId == pilotId
                && s.TypeId == typeId
                && (s.StructureId ?? (long)s.StationId) == stationId
                && s.Position == null
                && s.StoredInId == null
            )
            .OrderBy(s => s.Id)
            .ToArray();
        // Eden reuses an undamaged, equipped recovery hull at this station.
        // Stripped/damaged hulls and ships elsewhere remain untouched.
        var recovered = candidates.FirstOrDefault(s =>
            !world.Set<ShipHealthState>().Any(h => h.ShipId == s.Id && (h.ArmorDamage > 0 || h.StructureDamage > 0))
            && s_corvetteEquipment.All(e =>
                world
                    .Set<OwnedItem>()
                    .Any(i =>
                        i.OwnerId == pilotId
                        && i.LocationId == s.Id
                        && i.TypeId == e.TypeId
                        && i.FlagId == (int)e.Slot
                        && i.Singleton
                        && i.Online
                    )
            )
        );
        List<InventoryChange> changes = [];
        if (recovered is null)
        {
            var attributes = catalog.FittingAttributes(typeId);
            double Load(DogmaAttributeId attribute) =>
                s_corvetteEquipment.Sum(e => catalog.FittingAttributes(e.TypeId).GetValueOrDefault(attribute));
            if (
                attributes.GetValueOrDefault(DogmaAttributeId.HighSlots) < s_corvetteEquipment.Length
                || attributes.GetValueOrDefault(DogmaAttributeId.TurretSlotsLeft) < s_corvetteEquipment.Length
                || Load(DogmaAttributeId.Cpu) > attributes.GetValueOrDefault(DogmaAttributeId.CpuOutput)
                || Load(DogmaAttributeId.Power) > attributes.GetValueOrDefault(DogmaAttributeId.PowerOutput)
            )
            {
                throw new InvalidDataException("The catalog's corvette cannot support the recovery equipment.");
            }
            recovered = world
                .Ships.Add(
                    new()
                    {
                        Id = world.NextItemId(),
                        OwnerId = pilotId,
                        TypeId = typeId,
                        StationId = active.StationId,
                        StructureId = active.StructureId,
                        Name = type.Name,
                    }
                )
                .Entity;
            changes.Add(new(Read(catalog, recovered), null));
            foreach (var module in FitNewCorvette(world, pilotId, recovered.Id))
            {
                changes.Add(new(PilotInventoryStore.Read(catalog, module), null));
            }
        }
        PilotTaskTrackingStore.Record(
            world,
            catalog,
            pilotId,
            (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime.ToFileTimeUtc(),
            TaskEvents.Boarded
        );
        AdoptShip(world, catalog, pilot, recovered, changes);
        return new(lookup.FindPilot(world, pilot.AccountId, pilotId)!, changes);
    }

    private static void AdoptShip(WorldAction world, CatalogDbContext catalog, Pilot pilot, Ship ship, List<InventoryChange> changes)
    {
        var old = pilot.ActiveShip;
        pilot.ActiveShip = ship;
        pilot.ActiveShipId = ship.Id;
        // Save the active-ship FK before removing the capsule, within the caller's transaction.
        world.SaveChanges();
        if (old.Id != ship.Id && catalog.FittingType(old.TypeId)?.GroupId == FleetDefinitions.CapsuleGroup)
        {
            var previous = Read(catalog, old);
            ShipStoragePersistence.Destroy(world, old);
            world.SaveChanges();
            changes.Add(new(previous with { Quantity = 0 }, previous));
        }
    }
}
