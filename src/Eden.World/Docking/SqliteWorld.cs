using System.Globalization;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Corporations;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Combat.Npcs;
using Eden.World.Corporations;
using Eden.World.Fittings;
using Eden.World.Flight;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Eden.World.Thermal;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Docking;

[Injectable(InjectionType.Singleton)]
public sealed partial class SqliteWorld : IDockedWorld, IStationDocking, ISystemMotionStore
{
    private readonly WorldDatabase _database;
    private readonly TimeProvider _clock;
    private readonly NpcProfileCatalog _npcProfiles;

    public SqliteWorld(WorldDatabase database, TimeProvider? clock = null, NpcProfileCatalog? npcProfiles = null)
    {
        _database = database;
        _npcProfiles = npcProfiles ?? new NpcProfileCatalog(cache: false);
        _clock = clock ?? TimeProvider.System;
    }

    public void SetPosition(long shipId, SpacePosition? position, int? systemId = null)
    {
        if (LiveWorld.Find(_database.Path) is { } live)
        {
            SetResidentPosition(live, shipId, position, systemId);
            return;
        }
        using WorldDbContext world = new(_database.Path);
        using var transaction = world.Database.BeginTransaction();
        using CatalogDbContext catalog = new(_database.CatalogPath);
        bool transfer = SetPosition(world, catalog, shipId, position, systemId, _clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        transaction.Commit();
        if (transfer && world.Ships.Where(s => s.Id == shipId).Select(s => (long?)s.OwnerId).SingleOrDefault() is long owner)
        {
            LiveWorld.Find(_database.Path)?.Heat.ClearSelection(owner, shipId);
        }
    }

    internal static bool SetPosition(
        WorldDbContext world,
        CatalogDbContext catalog,
        long shipId,
        SpacePosition? position,
        int? systemId,
        long now
    )
    {
        var saved = world.Positions.Find(shipId);
        if (position is not null && systemId is int sameSystem && saved?.SystemId == sameSystem)
        {
            // Ordinary movement changes coordinates only. Membership, crimewatch,
            // task tracking and CONCORD are handled when the ship enters or transfers.
            (saved.X, saved.Y, saved.Z) = (position.X, position.Y, position.Z);
            world.SaveChanges();
            return false;
        }
        var pilot = world.Pilots.SingleOrDefault(pilot => pilot.ActiveShipId == shipId);
        bool transfer =
            position is null
            || systemId is int destinationSystem
                && saved is not null
                && (saved.SystemId ?? catalog.RequireStation(world.Ships.Find(shipId)!.StationId).SolarSystemId) != destinationSystem;
        bool entered = position is not null && (saved is null || transfer);
        if (transfer)
        {
            ShipHeatPersistence.CancelForTravel(world, shipId);
        }
        if (
            position is not null
            && systemId is int currentSystem
            && pilot is not null
            && world.Set<SavedCrimewatch>().Find(pilot.Id) is { } crimewatch
        )
        {
            crimewatch.SystemId = currentSystem;
        }
        if (pilot is not null && position is not null)
        {
            if (saved is null)
            {
                PilotTaskTrackingStore.Record(world, catalog, pilot.Id, now, TaskEvents.Undocked);
            }
            else if (systemId is int destination)
            {
                int origin = saved.SystemId ?? catalog.FindStation(world.Ships.Find(shipId)!.StationId)!.SolarSystemId;
                if (origin != destination)
                {
                    PilotTaskTrackingStore.Record(world, catalog, pilot.Id, now, TaskEvents.Jumped);
                }
            }
        }
        if (position is null)
        {
            if (saved is not null)
            {
                world.Positions.Remove(saved);
            }
        }
        else
        {
            if (saved is null)
            {
                world.Ships.Find(shipId)!.StructureId = null;
            }
            saved ??= world.Positions.Add(new FlightPosition { ShipId = shipId }).Entity;
            saved.SystemId = systemId ?? saved.SystemId;
            (saved.X, saved.Y, saved.Z) = (position.X, position.Y, position.Z);
        }
        world.SaveChanges();
        if (entered && pilot is not null)
        {
            ConcordPersistence.Schedule(world, catalog, pilot, now);
            world.SaveChanges();
        }
        return transfer;
    }

    public AccountProfile ReadAccount(long accountId) =>
        FindAccount(accountId) ?? throw new InvalidOperationException("Account not found.");

    public AccountProfile? FindAccount(long accountId)
    {
        if (LiveWorld.Find(_database.Path) is { } live)
        {
            return live.Economy.Inspect(world => world.Set<Account>().Find(accountId) is { } account ? ReadAccountProfile(account) : null);
        }
        using WorldDbContext world = new(_database.Path);
        return world.Set<Account>().Find(accountId) is { } saved ? ReadAccountProfile(saved) : null;
    }

    private AccountProfile ReadAccountProfile(Account account) =>
        new(account.UserName, account.CreatedAt, account.GradeAt(_clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()));

    public DockedPilot Dock(long pilotId, long shipId, long stationId) => RequireDocked(RequestDock(pilotId, shipId, stationId));

    public bool HasDockingStanding(long pilotId, int stationId)
    {
        using CatalogDbContext catalog = new(_database.CatalogPath);
        return catalog.FindStation(stationId) is { } station
            && WorldActionScope.Inspect(
                _database,
                world => StationCapabilities.MeetsStanding(world, catalog, pilotId, station, StationService.Docking)
            );
    }

    private static DockedPilot RequireDocked(DockingAttempt attempt) =>
        attempt switch
        {
            DockingAttempt.Docked docked => docked.Pilot,
            DockingAttempt.Denied denied => throw new InvalidDataException(denied.Message),
            _ => throw new InvalidOperationException("Unknown docking result."),
        };

    public DockingAttempt RequestDock(long pilotId, long shipId, long stationId)
    {
        if (stationId >= Eden.Gameplay.Structures.StructureRules.FirstStructureId)
        {
            using var scope = new WorldActionScope(_database, new(pilots: [pilotId], ships: [shipId]));
            using CatalogDbContext source = new(_database.CatalogPath);
            var attempt = DockStructure(scope.World, source, pilotId, shipId, stationId);
            if (attempt is DockingAttempt.Docked)
            {
                scope.Commit();
                LiveWorld.Find(_database.Path)?.Heat.ClearSelection(pilotId, shipId);
            }
            return attempt;
        }
        if (stationId is <= 0 or > int.MaxValue)
        {
            throw new InvalidDataException("Dock your active ship at an available station.");
        }
        if (LiveWorld.Find(_database.Path) is { } live)
        {
            return DockResident(live, pilotId, shipId, (int)stationId, requireApproach: true);
        }
        using WorldDbContext world = new(_database.Path);
        using var transaction = world.Database.BeginTransaction();
        using CatalogDbContext catalog = new(_database.CatalogPath);
        var result = Dock(world, catalog, pilotId, shipId, checked((int)stationId));
        transaction.Commit();
        LiveWorld.Find(_database.Path)?.Heat.ClearSelection(pilotId, shipId);
        return new DockingAttempt.Docked(result);
    }

    public DockingAttempt RequestStaffStationDock(long pilotId, long shipId, long stationId)
    {
        if (stationId is <= 0 or > int.MaxValue || LiveWorld.Find(_database.Path) is not { } live)
        {
            return new DockingAttempt.Denied(DockingDenial.Unavailable, "Choose an NPC station in the current resident solar system.");
        }
        return DockResident(live, pilotId, shipId, (int)stationId, requireApproach: false);
    }

    private DockingAttempt DockResident(LiveWorld live, long pilotId, long shipId, int stationId, bool requireApproach)
    {
        using CatalogDbContext source = new(_database.CatalogPath);
        using var action = live.Economy.Begin(new(pilots: [pilotId], ships: [shipId]));
        var docked = Dock(action, source, pilotId, shipId, stationId, requireApproach);
        action.Commit();
        live.Heat.ClearSelection(pilotId, shipId);
        return new DockingAttempt.Docked(docked);
    }

    internal DockedPilot Dock(WorldDbContext world, CatalogDbContext catalog, long pilotId, long shipId, int stationId)
    {
        var pilot = world.Pilots.Include(p => p.ActiveShip).ThenInclude(s => s.Position).Single(p => p.Id == pilotId);
        var destination = catalog.FindStation(stationId);
        if (pilot.ActiveShipId != shipId || pilot.ActiveShip.Position is not { } position || destination is null)
        {
            throw new InvalidDataException("Dock your active ship at an available station.");
        }
        int system = position.SystemId ?? catalog.RequireStation(pilot.ActiveShip.StationId).SolarSystemId;
        CrimewatchPersistence.CheckTravel(
            world,
            catalog,
            pilot,
            Eden.Gameplay.Combat.CrimewatchTravel.Dock,
            _clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()
        );
        double shipRadius = catalog.RequireItem(pilot.ActiveShip.TypeId).Radius ?? 0;
        if (
            destination.SolarSystemId != system
            || new SpacePosition(position.X, position.Y, position.Z).DistanceTo(new(destination.X, destination.Y, destination.Z))
                > (catalog.RequireItem(destination.TypeId).Radius ?? 0) + shipRadius + DockingDefinitions.MaximumRange
        )
        {
            throw new InvalidDataException("The station is outside docking range.");
        }
        RequireDockingStanding(new SqlWorldAction(world), catalog, pilotId, destination);
        PilotTaskTrackingStore.Record(world, catalog, pilotId, _clock.GetUtcNow().UtcDateTime.ToFileTimeUtc(), TaskEvents.Docked);
        pilot.ActiveShip.StationId = stationId;
        pilot.ActiveShip.StructureId = null;
        world.Positions.Remove(position);
        ShipHeatPersistence.CancelForTravel(world, shipId);
        world.SaveChanges();
        return FindPilot(world, pilot.AccountId, pilotId)!;
    }

    private static void RequireDockingStanding(WorldAction world, CatalogDbContext catalog, long pilotId, CatalogStationDefinition station)
    {
        if (!StationCapabilities.MeetsStanding(world, catalog, pilotId, station, StationService.Docking))
        {
            throw new InvalidDataException("Your standings are too low to dock at this NPC station.");
        }
    }

    public IReadOnlyList<DockedPilot> ListPilots(long accountId)
    {
        if (LiveWorld.Find(_database.Path) is { } live)
        {
            using var ownership = live.EnterShared("resident pilot roster");
            return ResidentPilotIds(live, accountId).Select(id => FindPilot(accountId, id)!).ToArray();
        }
        using WorldDbContext world = new(_database.Path);
        return world
            .Pilots.Where(p =>
                p.AccountId == accountId && !world.Set<SavedCharacterDeletion>().Any(d => d.PilotId == p.Id && d.DeletedAt != null)
            )
            .OrderBy(p => p.Id)
            .Select(p => p.Id)
            .ToArray()
            .Select(id => FindPilot(accountId, id)!)
            .ToArray();
    }

    public DockedPilot? FindPilot(long accountId, long? pilotId = null)
    {
        if (LiveWorld.Find(_database.Path) is { } live)
        {
            using var ownership = pilotId is null ? live.EnterShared("resident pilot lookup") : null;
            long? selected = pilotId ?? ResidentPilotIds(live, accountId).Select(id => (long?)id).FirstOrDefault();
            return selected is long residentId
                ? live.Economy.Read(world => FindPilot(world, accountId, residentId), new(pilots: [residentId]))
                : null;
        }
        using WorldDbContext world = new(_database.Path) { Participants = pilotId is long id ? new(pilots: [id]) : null };
        using var transaction = world.Database.BeginTransaction();
        var result = FindPilot(world, accountId, pilotId);
        if (result is not null)
        {
            transaction.Commit();
        }
        return result;
    }

    internal DockedPilot? FindPilot(WorldDbContext world, long accountId, long? pilotId = null)
    {
        if (world.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Pilot snapshots require their owning world transaction.");
        }
        var pilot = world
            .Pilots.AsNoTracking()
            .Include(p => p.Account)
            .Include(p => p.ActiveShip)
                .ThenInclude(s => s.Position)
            .Where(p =>
                p.AccountId == accountId
                && (pilotId == null || p.Id == pilotId)
                && !world.Set<SavedCharacterDeletion>().Any(d => d.PilotId == p.Id && d.DeletedAt != null)
            )
            .OrderBy(p => p.Id)
            .FirstOrDefault();
        if (pilot is null)
        {
            return null;
        }
        var ship = pilot.ActiveShip;
        using CatalogDbContext catalog = new(_database.CatalogPath);
        var type = catalog.RequireItem(ship.TypeId);
        var station = catalog.RequireStation(ship.StationId);
        var system = catalog.RequireSystem(station.SolarSystemId);
        var stationType = catalog.RequireItem(station.TypeId);
        // Hulls with no weapon fittings can omit the zero-valued hardpoint attribute.
        int turretSlots = checked((int)catalog.FittingAttributes(type.Id).GetValueOrDefault(DogmaAttributeId.TurretSlotsLeft));
        var fitted = PilotFittingStore.ShipAttributes(world, catalog, pilot);
        var flight = new FlightProperties(
            (float)stationType.Radius!.Value,
            (float)type.Radius!.Value,
            fitted.GetValueOrDefault(DogmaAttributeId.Mass),
            (float)fitted.GetValueOrDefault(DogmaAttributeId.Agility),
            (float)fitted.GetValueOrDefault(DogmaAttributeId.MaxVelocity),
            fitted.GetValueOrDefault(DogmaAttributeId.BaseWarpSpeed) * fitted.GetValueOrDefault(DogmaAttributeId.WarpSpeedMultiplier)
        );
        var identity = new StationIdentity(catalog.StationName(station.Id), stationType.GroupId, stationType.CategoryId);
        var hull = new HullProperties(
            fitted.GetValueOrDefault(DogmaAttributeId.StructureHitPoints),
            fitted.GetValueOrDefault(DogmaAttributeId.CapacitorCapacity),
            fitted.GetValueOrDefault(DogmaAttributeId.CapacitorRechargeTime),
            fitted.GetValueOrDefault(DogmaAttributeId.ShieldCapacity),
            fitted.GetValueOrDefault(DogmaAttributeId.ArmorHitPoints),
            fitted.GetValueOrDefault(DogmaAttributeId.ShieldRechargeTime)
        );
        var corporation = world.Set<SavedCorporation>().Find(pilot.CorporationId);
        var corporationAccess = CorporationRoleStore.Effective(world, pilot.Id, corporation);
        var exits = StationUndockCatalog.Read(catalog, station.TypeId);
        DockedPilot result = new(
            new(
                pilot.Id,
                pilot.Name,
                pilot.CorporationId,
                ReadAccountProfile(pilot.Account),
                new(pilot.RaceId, pilot.BloodlineId, pilot.GenderId, pilot.AncestryId, pilot.SchoolId, pilot.CreatedAt),
                CorporationRoles: corporationAccess.Roles.At(
                    ship.Position is null ? ship.DockedLocationId : null,
                    corporation?.StationId ?? 0,
                    corporationAccess.BaseId
                ),
                CorporationAccess: corporationAccess,
                CorporationAccountKey: CorporationWalletStore.SelectedKey(world, pilot.Id, corporation)
            ),
            new(
                ship.Id,
                ship.TypeId,
                type.GroupId,
                type.CategoryId,
                ship.Name,
                fitted.GetValueOrDefault(DogmaAttributeId.CargoCapacity),
                turretSlots,
                flight,
                hull,
                PilotTacticalStanceStore.Snapshot(world.Set<OwnedItem>(), ship)
            ),
            new(
                station.Id,
                station.TypeId,
                station.OwnerId,
                new(system.Id, system.ConstellationId, system.RegionId),
                station.OperationId,
                station.OrbitId,
                new(station.X, station.Y, station.Z),
                identity,
                StationUndocking.SelectPoint(ship.Id, type.GroupId, exits)
            )
            {
                Collision = StaticCollisionCatalog.Read(catalog, station.TypeId),
                UndockPoints = exits,
            },
            new(
                ship.Position is { } p ? new(p.X, p.Y, p.Z) : null,
                ship.Position?.SystemId is int id ? SystemObjects.FindSystem(catalog, id) : null
            )
        )
        {
            CorporationTicker =
                corporation?.Ticker ?? catalog.Read(CatalogData.Client.Npccorporations, (long)pilot.CorporationId)?.TickerName ?? "",
        };
        return ship.StructureId is long structureId ? StructurePilot(world, catalog, result, structureId) : result;
    }
}
