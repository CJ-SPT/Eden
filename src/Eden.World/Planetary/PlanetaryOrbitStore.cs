using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Data.World.Planetary;
using Eden.Data.World.Propulsion;
using Eden.Data.World.Repair;
using Eden.Data.World.Sovereignty;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Planetary;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Loot;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Eden.World.Structures;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Planetary;

internal static class PlanetaryOrbitStore
{
    internal const int InterbusCorporation = 1000148;
    private const double OrbitAltitude = 1_000_000;

    internal static void EnsureOffice(WorldAction world, PlanetaryPlanet planet)
    {
        if (world.Set<SavedPlanetaryOffice>().Find(planet.Id) is not null || SkyhookAtPlanet(world, planet.Id) is not null)
        {
            return;
        }
        var position = DefaultPosition(planet);
        world.Add(
            new SavedPlanetaryOffice
            {
                PlanetId = planet.Id,
                SystemId = planet.SystemId,
                X = position.X,
                Y = position.Y,
                Z = position.Z,
            }
        );
    }

    internal static (SavedSovereigntySkyhook Hook, SavedStructure Structure)? Skyhook(WorldAction world, long id) =>
        id >= StructureRules.FirstStructureId
        && world.Set<SavedSovereigntySkyhook>().Find(id) is { } hook
        && world.Set<SavedStructure>().Find(id) is { State: not StructureState.Destroyed } structure
            ? (hook, structure)
            : null;

    internal static (SavedSovereigntySkyhook Hook, SavedStructure Structure)? SkyhookAtPlanet(WorldAction world, int planetId) =>
        world
            .Filter<SavedSovereigntySkyhook>(hook => hook.PlanetId == planetId)
            .AsEnumerable()
            .Select(hook => Skyhook(world, hook.Id))
            .FirstOrDefault(hook => hook is not null);

    internal static bool SkyhookOnline(SavedSovereigntySkyhook hook, long now) => hook.Active && hook.OnlineAt <= now;

    internal static SpacePosition DefaultPosition(PlanetaryPlanet planet) =>
        planet.Position with
        {
            X = planet.Position.X + planet.Radius + OrbitAltitude,
        };

    internal static bool OfficeOnline(SavedPlanetaryOffice office, long now) =>
        office.Stage == PlanetaryOfficeStage.Online || office.Stage == PlanetaryOfficeStage.Onlining && office.StageEndsAt <= now;

    internal static int OfficeType(SavedPlanetaryOffice office, long now) =>
        office.Stage switch
        {
            PlanetaryOfficeStage.Destroyed => 0,
            PlanetaryOfficeStage.Unanchored or PlanetaryOfficeStage.Gantry => PlanetaryCustomsRules.GantryType,
            _ => PlanetaryRules.CustomsOfficeType,
        };

    internal static long NextExpiry(WorldAction world, int systemId, long now)
    {
        long next =
            world.Filter<SavedPlanetaryLaunch>(l => l.SystemId == systemId && l.ExpiresAt > now).Min(l => (long?)l.ExpiresAt)
            ?? long.MaxValue;
        foreach (var office in world.Filter<SavedPlanetaryOffice>(o => o.SystemId == systemId && o.Stage != PlanetaryOfficeStage.Destroyed))
        {
            if (office.StageEndsAt > now)
            {
                next = Math.Min(next, office.StageEndsAt);
            }
            if (office.ReinforcedUntil > now)
            {
                next = Math.Min(next, office.ReinforcedUntil);
            }
        }
        return next;
    }

    internal static IReadOnlyList<WreckContact> Contacts(WorldAction world, CatalogDbContext catalog, int systemId, long now)
    {
        var offices = world
            .Filter<SavedPlanetaryOffice>(o => o.SystemId == systemId && o.Stage != PlanetaryOfficeStage.Destroyed)
            .AsEnumerable()
            .Where(office => SkyhookAtPlanet(world, office.PlanetId) is null)
            .ToArray();
        var launches = world.Filter<SavedPlanetaryLaunch>(l => l.SystemId == systemId && l.ExpiresAt > now).ToArray();
        if (offices.Length == 0 && launches.Length == 0)
        {
            return [];
        }
        var ids = launches.Select(l => (long)l.Id).ToHashSet();
        var occupied =
            launches.Length == 0
                ? []
                : world.Filter<OwnedItem>(i => ids.Contains(i.LocationId)).Select(i => i.LocationId).Distinct().ToHashSet();
        return offices
            .Select(o =>
            {
                var type = catalog.RequireItem(OfficeType(o, now));
                int owner = o.CorporationId == 0 ? InterbusCorporation : o.CorporationId;
                return new WreckContact(
                    PlanetaryRules.OfficeId(o.PlanetId),
                    o.PlanetId,
                    owner,
                    owner,
                    type.Id,
                    type.Id == PlanetaryRules.CustomsOfficeType ? "Customs Office" : "Customs Office Gantry",
                    systemId,
                    new(o.X, o.Y, o.Z),
                    type.Mass ?? 0,
                    (float)(type.Radius ?? 0),
                    false,
                    type.GroupId,
                    type.CategoryId,
                    o.PlanetId,
                    Orbital: PlanetaryOfficeCombat.Presentation(world, catalog, o, now)
                );
            })
            .Concat(
                launches.Select(l =>
                {
                    var launchType = catalog.RequireItem(PlanetaryRules.LaunchContainerType);
                    return new WreckContact(
                        l.Id,
                        l.PlanetId,
                        l.PilotId,
                        0,
                        launchType.Id,
                        "Planetary Launch Container",
                        systemId,
                        new(l.X, l.Y, l.Z),
                        launchType.Mass ?? 0,
                        (float)(launchType.Radius ?? 0),
                        !occupied.Contains(l.Id),
                        launchType.GroupId,
                        launchType.CategoryId
                    );
                })
            )
            .ToArray();
    }

    private static (Pilot Pilot, int SystemId, int TypeId, bool Customs) Access(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long containerId,
        long now,
        bool requireProximity = true
    )
    {
        var pilot =
            world.Filter<Pilot>(p => p.Id == pilotId).SingleOrDefault()
            ?? throw new InvalidDataException("Choose an existing pilot before accessing orbital cargo.");
        int systemId;
        int typeId;
        SpacePosition target;
        bool customs = true;
        if (
            PlanetaryRules.IsOffice(containerId)
            && world.Set<SavedPlanetaryOffice>().Find(PlanetaryRules.OfficePlanet(containerId)) is { } office
            && OfficeType(office, now) != 0
        )
        {
            systemId = office.SystemId;
            typeId = OfficeType(office, now);
            target = new(office.X, office.Y, office.Z);
        }
        else if (Skyhook(world, containerId) is { } skyhook && SkyhookOnline(skyhook.Hook, now))
        {
            systemId = skyhook.Structure.SystemId;
            typeId = SovereigntyResourceRules.SkyhookTypeId;
            target = new(skyhook.Structure.X, skyhook.Structure.Y, skyhook.Structure.Z);
        }
        else if (
            PlanetaryRules.IsLaunch(containerId)
            && world.Set<SavedPlanetaryLaunch>().Find((int)containerId) is { } launch
            && launch.PilotId == pilotId
            && launch.ExpiresAt > now
        )
        {
            systemId = launch.SystemId;
            typeId = PlanetaryRules.LaunchContainerType;
            target = new(launch.X, launch.Y, launch.Z);
            customs = false;
        }
        else
        {
            throw new InvalidDataException("This orbital container is unavailable or belongs to another pilot.");
        }
        if (
            pilot.ActiveShip.Position is not { } position
            || (position.SystemId ?? catalog.RequireStation(pilot.ActiveShip.StationId).SolarSystemId) != systemId
            || world.Set<SpatialNavigationState>().Find(pilot.ActiveShipId) is { CloakModuleId: not 0 }
        )
        {
            throw new InvalidDataException("Approach the orbital container in an uncloaked ship in its solar system.");
        }
        if (requireProximity || !customs)
        {
            double distance =
                new SpacePosition(position.X, position.Y, position.Z).DistanceTo(target)
                - (catalog.RequireItem(pilot.ActiveShip.TypeId).Radius ?? 0)
                - (catalog.RequireItem(typeId).Radius ?? 0);
            if (distance > WreckDefinitions.TransferRange)
            {
                throw new InvalidDataException("Approach within 2,500 m of the orbital container.");
            }
        }
        return (pilot, systemId, typeId, customs);
    }

    internal static void RequireOfficePresence(WorldAction world, CatalogDbContext catalog, long pilotId, long officeId, long now)
    {
        if (!Access(world, catalog, pilotId, officeId, now, requireProximity: false).Customs)
        {
            throw new InvalidDataException("Choose a planetary customs office.");
        }
    }

    internal static void RequireNearby(WorldAction world, CatalogDbContext catalog, long pilotId, long officeId, long now) =>
        Access(world, catalog, pilotId, officeId, now);

    internal static PlanetaryOrbitInventory Read(WorldAction world, CatalogDbContext catalog, long pilotId, long containerId, long now)
    {
        var (_, systemId, typeId, _) = Access(world, catalog, pilotId, containerId, now, requireProximity: false);
        var type = catalog.RequireItem(typeId);
        long owner = pilotId;
        if (PlanetaryRules.IsOffice(containerId))
        {
            var office = PilotPlanetaryIndustryStore.RequireOffice(world, containerId);
            if (typeId == PlanetaryCustomsRules.GantryType)
            {
                owner = office.CorporationId;
                PilotPlanetaryIndustryStore.RequireManager(world, pilotId, office.CorporationId, CorporationRole.StarbaseConfig);
                RequireNearby(world, catalog, pilotId, containerId, now);
            }
            else if (!OfficeOnline(office, now))
            {
                throw new InvalidDataException("This customs office is still onlining.");
            }
        }
        return new(
            new(
                containerId,
                typeId,
                owner,
                systemId,
                (int)InventoryFlag.AutoFit,
                1,
                type.GroupId,
                type.CategoryId,
                PilotInventoryStore.Volume(catalog, typeId),
                true
            ),
            PilotInventoryStore.List(world, catalog, owner, containerId)
        );
    }

    internal static IReadOnlyList<InventoryChange> Move(
        WorldDbContext world,
        CatalogDbContext catalog,
        long pilotId,
        long containerId,
        bool toOrbit,
        InventoryMoveRequest request,
        long now,
        PlanetaryPolicy? policy = null
    ) => Move(new SqlWorldAction(world), catalog, pilotId, containerId, toOrbit, request, now, policy);

    internal static IReadOnlyList<InventoryChange> Move(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long containerId,
        bool toOrbit,
        InventoryMoveRequest request,
        long now,
        PlanetaryPolicy? policy = null
    )
    {
        var (pilot, _, type, customs) = Access(world, catalog, pilotId, containerId, now);
        var office = PlanetaryRules.IsOffice(containerId) ? PilotPlanetaryIndustryStore.RequireOffice(world, containerId) : null;
        bool gantry = type == PlanetaryCustomsRules.GantryType;
        if (gantry)
        {
            PilotPlanetaryIndustryStore.RequireManager(world, pilotId, office!.CorporationId, CorporationRole.StarbaseConfig);
            if (office.Stage != PlanetaryOfficeStage.Gantry || office.StageEndsAt > now)
            {
                throw new InvalidDataException("Wait for the gantry to finish anchoring before transferring materials.");
            }
            return MoveMaterials(world, catalog, pilot, office.CorporationId, containerId, request, toOrbit);
        }
        if (office is not null && !OfficeOnline(office, now))
        {
            throw new InvalidDataException("This customs office is still onlining.");
        }
        if (!toOrbit)
        {
            if (request.SourceId != containerId)
            {
                throw new InvalidDataException("Select cargo in this orbital container.");
            }
            return SpaceLootTransfer.Take(
                world,
                catalog,
                pilot,
                pilot.ActiveShipId,
                containerId,
                request.ItemIds,
                request.Quantity,
                (InventoryFlag)request.FlagId
            );
        }
        if (
            !customs
            || request.SourceId != pilot.ActiveShipId
            || request.FlagId != (int)InventoryFlag.Hangar
            || request.ItemIds.Count is < 1 or > 128
            || request.ItemIds.Distinct().Count() != request.ItemIds.Count
            || request.Quantity is <= 0
            || request.Quantity.HasValue && request.ItemIds.Count != 1
        )
        {
            throw new InvalidDataException("Transfer planetary commodities from your ship into the customs office.");
        }
        var definitions = PlanetaryCatalogReader.Read(catalog);
        List<InventoryChange> changes = [];
        foreach (long itemId in request.ItemIds)
        {
            var item = world.Set<OwnedItem>().Find(itemId);
            int quantity = request.Quantity ?? item?.Quantity ?? 0;
            if (
                item is null
                || item.OwnerId != pilotId
                || item.LocationId != pilot.ActiveShipId
                || !ShipHoldRules.IsHold(item.FlagId)
                || item.Singleton
                || quantity <= 0
                || quantity > item.Quantity
                || !definitions.Volumes.ContainsKey(item.TypeId)
            )
            {
                throw new InvalidDataException("The selected commodities are unavailable in your ship's holds.");
            }
            var previous = PilotInventoryStore.Read(catalog, item);
            item.Quantity -= quantity;
            changes.Add(new(PilotInventoryStore.Read(catalog, item), previous));
            if (item.Quantity == 0)
            {
                world.Remove(item);
            }
            changes.Add(
                InventoryPersistence.MergeOutput(world, catalog, pilotId, containerId, (int)InventoryFlag.Hangar, item.TypeId, quantity)
            );
        }
        CheckOfficeCapacity(world, catalog, pilotId, containerId, policy);
        return changes;
    }

    private static IReadOnlyList<InventoryChange> MoveMaterials(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        int corporation,
        long containerId,
        InventoryMoveRequest request,
        bool deposit
    )
    {
        int materialBay = (int)InventoryFlag.SpecializedMaterialBay;
        if (
            request.SourceId != (deposit ? pilot.ActiveShipId : containerId)
            || deposit && request.FlagId != materialBay
            || request.ItemIds.Count is < 1 or > 128
            || request.ItemIds.Distinct().Count() != request.ItemIds.Count
            || request.Quantity is <= 0
            || request.Quantity.HasValue && request.ItemIds.Count != 1
        )
        {
            throw new InvalidDataException("Select gantry upgrade materials.");
        }
        var permitted = PlanetaryCustomsRules.UpgradeMaterials.ToDictionary(item => item.TypeId, item => item.Quantity);
        var hold = deposit ? null : ShipHoldRules.Definition(request.FlagId);
        double free = deposit
            ? 0
            : PilotInventoryStore.HoldCapacity(world, catalog, pilot.Id, pilot.ActiveShipId, request.FlagId)
                - InventoryPersistence.UsedVolume(world, catalog, pilot.Id, pilot.ActiveShipId, request.FlagId);
        List<InventoryChange> changes = [];
        foreach (long id in request.ItemIds)
        {
            var item = world.Set<OwnedItem>().Find(id);
            if (
                item is null
                || item.LocationId != request.SourceId
                || item.OwnerId != (deposit ? pilot.Id : corporation)
                || !permitted.ContainsKey(item.TypeId)
                || item.Singleton
                || (deposit ? !ShipHoldRules.IsHold(item.FlagId) : item.FlagId != materialBay)
            )
            {
                throw new InvalidDataException("The selected upgrade materials are unavailable.");
            }
            int quantity = request.Quantity ?? item.Quantity;
            if (quantity <= 0 || quantity > item.Quantity)
            {
                throw new InvalidDataException("Choose an available upgrade material quantity.");
            }
            if (!deposit)
            {
                var row = PilotInventoryStore.Read(catalog, item);
                double volume = row.Volume * quantity;
                if (hold is null || !hold.Allows(row))
                {
                    throw new InvalidDataException("This hold cannot accept gantry upgrade materials.");
                }
                if (volume > free + InventoryDefinitions.ResourceTolerance)
                {
                    throw new CargoCapacityException(Math.Max(0, free), volume);
                }
                free -= volume;
            }
            changes.Add(PilotPlanetaryIndustryStore.Consume(world, catalog, item, quantity));
            changes.Add(
                InventoryPersistence.MergeOutput(
                    world,
                    catalog,
                    deposit ? corporation : pilot.Id,
                    deposit ? containerId : pilot.ActiveShipId,
                    deposit ? materialBay : request.FlagId,
                    item.TypeId,
                    quantity
                )
            );
        }
        if (deposit)
        {
            var stacks = world
                .Filter<OwnedItem>(i => i.LocationId == containerId && i.FlagId == materialBay)
                .AsEnumerable()
                .Concat(world.Set<OwnedItem>().Local)
                .DistinctBy(i => i.Id)
                .Where(i => i.LocationId == containerId && i.FlagId == materialBay && world.Entry(i).State != EntityState.Deleted)
                .GroupBy(i => i.TypeId);
            if (stacks.Any(group => group.Sum(i => (long)i.Quantity) > permitted.GetValueOrDefault(group.Key)))
            {
                throw new InvalidDataException("Deposit only the quantity required to upgrade the gantry.");
            }
        }
        return changes;
    }

    internal static void CheckOfficeCapacity(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long containerId,
        PlanetaryPolicy? policy = null
    )
    {
        double used = world
            .Filter<OwnedItem>(i => i.OwnerId == pilotId && i.LocationId == containerId)
            .AsEnumerable()
            .Concat(world.Set<OwnedItem>().Local)
            .DistinctBy(i => i.Id)
            .Where(i => i.OwnerId == pilotId && i.LocationId == containerId && world.Entry(i).State != EntityState.Deleted)
            .Sum(i => PilotInventoryStore.Volume(catalog, i.TypeId) * i.Quantity);
        double capacity = PlanetaryRules.CustomsOfficeCapacity(policy);
        if (used > capacity + InventoryDefinitions.ResourceTolerance)
        {
            throw new CargoCapacityException(capacity, used);
        }
    }

    internal static void DeleteLaunch(WorldAction world, SavedPlanetaryLaunch launch)
    {
        world.RemoveRange(world.Filter<OwnedItem>(i => i.LocationId == launch.Id));
        world.Remove(launch);
    }

    internal static void RetireOffice(WorldAction world, SavedPlanetaryOffice office, long now)
    {
        long id = PlanetaryRules.OfficeId(office.PlanetId);
        world.RemoveRange(world.Filter<OwnedItem>(item => item.LocationId == id));
        world.RemoveRange(world.Filter<WorldRemoteRepair>(repair => repair.TargetId == id));
        world.RemoveRange(world.Filter<SavedPilotHostility>(row => row.TargetShipId == id));
        StructureCombatTargets.ClearContributions(world, id);
        office.Stage = PlanetaryOfficeStage.Destroyed;
        office.StageEndsAt = now;
        office.ReinforcedUntil = 0;
        foreach (
            var missile in world.Filter<WorldMissile>(row =>
                row.TargetId == id && row.TargetKind == MissileTargetKind.Structure && row.Status == MissileFlightStatus.Flying
            )
        )
        {
            missile.Status = MissileFlightStatus.Expired;
            missile.EndedAt = now;
        }
        world.AfterCommit(() => world.TargetLocks?.RemoveShip(id));
    }
}
