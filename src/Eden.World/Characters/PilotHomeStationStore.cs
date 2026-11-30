using System.Globalization;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.FactionWarfare;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Eden.World.Structures;

namespace Eden.World.Characters;

[Injectable]
internal sealed class PilotHomeStationStore(
    WorldDatabase database,
    SqliteWorld lookup,
    TimeProvider clock,
    PilotTrainingStore training,
    IPilotStructureControl structureControl,
    UpwellOfficeBillingStore officeBilling
) : IPilotHomeStation
{
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    private static Pilot Pilot(WorldAction world, long id) => world.Pilots.Find(id) ?? throw new InvalidDataException("Unknown pilot.");

    private static HomeStation Snapshot(CatalogStationDefinition station, bool fallback = false) =>
        new(station.Id, station.TypeId, station.SolarSystemId, fallback);

    private static int? SchoolHeadquarters(CatalogDbContext catalog, Pilot pilot)
    {
        long? corporation = catalog.Read(CatalogData.Client.Schools, (long)pilot.SchoolId)?.CorporationID;
        long? station = corporation is long id ? catalog.Read(CatalogData.Client.Npccorporations, (long)id)?.StationID : null;
        return station is > 0 and <= int.MaxValue ? (int)station : null;
    }

    internal static int NpcFallback(CatalogDbContext catalog, Pilot pilot) =>
        SchoolHeadquarters(catalog, pilot) is int school && catalog.FindStation(school) is not null ? school : pilot.ActiveShip.StationId;

    private static SavedStructure? AvailableStructure(WorldAction world, CatalogDbContext catalog, long id, long now) =>
        id >= StructureRules.FirstStructureId
        && world.Set<SavedStructure>().Find(id) is { } structure
        && (structure.UnanchorAt is null || structure.UnanchorAt > now)
        && StructureRules.CanDock(StructureCatalog.Require(catalog, structure.TypeId), structure.State, FleetDefinitions.CapsuleGroup)
            ? structure
            : null;

    internal static HomeStation Read(WorldAction world, CatalogDbContext catalog, Pilot pilot, long now) =>
        Resolve(world, catalog, pilot, now) ?? throw new InvalidDataException("No valid home station is available.");

    private static HomeStation? Resolve(WorldAction world, CatalogDbContext catalog, Pilot pilot, long now)
    {
        var saved = world.Set<SavedHomeStation>().Find(pilot.Id);
        long id = saved?.StationId ?? pilot.ActiveShip.StationId;
        if (catalog.FindStation(id) is { } station)
        {
            return Snapshot(station, saved?.IsFallback ?? false);
        }
        if (AvailableStructure(world, catalog, id, now) is { } structure)
        {
            return new(structure.Id, structure.TypeId, structure.SystemId);
        }
        return catalog.FindStation(NpcFallback(catalog, pilot)) is { } fallback ? Snapshot(fallback, true) : null;
    }

    public HomeStation Read(long pilotId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = Now;
        return WorldActionScope.Inspect(database, world => Read(world, catalog, Pilot(world, pilotId), now));
    }

    public IReadOnlyList<HomeStationCandidate> Candidates(long pilotId)
    {
        long now = Now;
        officeBilling.AdvanceForPilot(pilotId, now);
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(database, world => Candidates(world, catalog, Pilot(world, pilotId), now));
    }

    private long? DockedLocation(Pilot pilot) =>
        pilot.ActiveShip is { Position: null, StoredInId: null } ship
        && ship.OwnerId == pilot.Id
        && (ship.StructureId is not long structure || structureControl.Pilot(structure) != pilot.Id)
            ? ship.DockedLocationId
            : null;

    private IReadOnlyList<HomeStationCandidate> Candidates(WorldAction world, CatalogDbContext catalog, Pilot pilot, long now)
    {
        var home = Read(world, catalog, pilot, now);
        long? current = DockedLocation(pilot);
        int? school = SchoolHeadquarters(catalog, pilot);
        var stations = new long?[] { current, school }.OfType<long>();
        if (world is EconomyTransaction && world.Set<SavedCorporation>().Find(pilot.CorporationId) is { ClosedAt: null })
        {
            stations = stations.Concat(
                world
                    .Filter<SavedCorporationOffice>(office => office.CorporationId == pilot.CorporationId)
                    .AsEnumerable()
                    .Where(office => UpwellOfficeBillingStore.IsActive(world, office, now))
                    .Select(office => office.StationId)
            );
        }
        bool onCooldown = ActiveRemoteChange(world, pilot.Id, now) is not null;
        var faction = MilitiaEnlistmentStore.Effective(world, pilot);
        bool EnemyOccupation(int system) =>
            faction is not null && MilitiaRules.AreEnemies(faction, FactionWarzoneStore.System(world, system)?.Occupier);
        return stations.Distinct().Order().Select(Candidate).OfType<HomeStationCandidate>().ToArray();

        HomeStationCandidate? Candidate(long location)
        {
            HomeStation place;
            int region;
            bool isStructure = false;
            if (catalog.FindStation(location) is { } station)
            {
                place = Snapshot(station);
                region = station.RegionId;
            }
            else if (
                world is EconomyTransaction
                && AvailableStructure(world, catalog, location, now) is { } structure
                && PilotStructureStore.Access(world, structure, pilot.Id)
            )
            {
                var system = catalog.RequireSystem(structure.SystemId);
                place = new(location, structure.TypeId, system.Id);
                region = system.RegionId;
                isStructure = true;
            }
            else
            {
                return null;
            }
            bool here = location == current;
            bool schoolHeadquarters = location == school;
            return new(
                place,
                here,
                schoolHeadquarters,
                HomeStationRules.Errors(
                    location,
                    home.IsFallback ? 0 : home.Id,
                    place.SystemId,
                    region,
                    onCooldown && !here && !schoolHeadquarters,
                    structure: isStructure,
                    factionWarfareEnemy: EnemyOccupation(place.SystemId)
                )
            );
        }
    }

    private static long? ActiveRemoteChange(WorldAction world, long pilotId, long now) =>
        world is EconomyTransaction && world.Set<SavedHomeStation>().Find(pilotId)?.NextRemoteChange is long next && next > now
            ? next
            : null;

    public long? NextRemoteChange(long pilotId) =>
        WorldActionScope.Inspect(database, world => ActiveRemoteChange(world, Pilot(world, pilotId).Id, Now));

    public HomeStation Set(long pilotId, long stationId, bool allowRemote)
    {
        long now = Now;
        officeBilling.AdvanceForPilot(pilotId, now);
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = Pilot(world, pilotId);
        var candidate =
            Candidates(world, catalog, pilot, now).SingleOrDefault(candidate => candidate.Station.Id == stationId)
            ?? throw new HomeStationValidationException([HomeStationError.InvalidCandidate]);
        if (candidate.Errors.Count > 0)
        {
            throw new HomeStationValidationException(candidate.Errors);
        }
        if (candidate.Remote && !allowRemote)
        {
            throw new HomeStationRemoteConfirmationException();
        }
        var saved = world.Set<SavedHomeStation>().Find(pilotId) ?? world.Add(new SavedHomeStation { PilotId = pilotId }).Entity;
        saved.StationId = stationId;
        saved.IsFallback = false;
        if (candidate.Remote)
        {
            saved.NextRemoteChange = checked(now + HomeStationRules.RemoteChangeCooldownTicks);
        }
        world.SaveChanges();
        transaction.Commit();
        return candidate.Station;
    }

    internal static void MoveFromStructure(EconomyTransaction world, CatalogDbContext catalog, long structureId)
    {
        foreach (var saved in world.Filter<SavedHomeStation>(home => home.StationId == structureId).ToArray())
        {
            var pilot = Pilot(world, saved.PilotId);
            saved.StationId = NpcFallback(catalog, pilot);
            saved.IsFallback = true;
            world.HomeStationMovedFromStructure(pilot.Id);
        }
    }

    internal static Ship ReplacementCapsule(WorldAction world, CatalogDbContext catalog, Pilot pilot, HomeStation home)
    {
        var type = catalog.RequireItem(FleetDefinitions.CapsuleType);
        if (type.GroupId != FleetDefinitions.CapsuleGroup)
        {
            throw new InvalidDataException("The catalog has no supported replacement capsule.");
        }
        bool structure = home.Id >= StructureRules.FirstStructureId;
        return world
            .Ships.Add(
                new Ship
                {
                    Id = world.NextItemId(),
                    OwnerId = pilot.Id,
                    TypeId = type.Id,
                    Name = type.Name,
                    StationId = structure ? pilot.ActiveShip.StationId : checked((int)home.Id),
                    StructureId = structure ? home.Id : null,
                }
            )
            .Entity;
    }

    public HomeCloneTransfer SelfDestruct(long pilotId, long expectedShipId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = Now;
        using WorldActionScope transaction = new(
            database,
            new(pilots: [pilotId]),
            select: world => new(pilots: [pilotId], systems: [TransferDestination(world, Pilot(world, pilotId)).SystemId])
        );
        var world = transaction.World;
        var pilot = Pilot(world, pilotId);
        var old = pilot.ActiveShip;
        var home = TransferDestination(world, pilot);
        if (old.Id != expectedShipId || old.OwnerId != pilotId)
        {
            throw new HomeCloneTransferValidationException([HomeCloneTransferError.Unhandled]);
        }
        var type = catalog.FittingType(old.TypeId);
        long? docked = DockedLocation(pilot);
        HomeStationRules.CheckSelfDestruct(docked.HasValue, type?.GroupId == FleetDefinitions.CapsuleGroup, docked == home.Id);
        if (
            home.Id >= StructureRules.FirstStructureId
            && !PilotStructureStore.Access(world, PilotStructureStore.Require(world, home.Id), pilotId)
        )
        {
            throw new HomeCloneTransferValidationException([HomeCloneTransferError.Unhandled]);
        }
        var previous = PilotFleetStore.Read(catalog, old);
        var capsule = ReplacementCapsule(world, catalog, pilot, home);
        world.Add(
            new SavedHomeCloneTransfer
            {
                PilotId = pilotId,
                OldShipId = old.Id,
                NewShipId = capsule.Id,
                SourceStationId = old.DockedLocationId,
                DestinationStationId = home.Id,
                Time = now,
            }
        );
        PilotTaskTrackingStore.Record(world, catalog, pilotId, now, TaskEvents.PodLost);
        training.ChangeAttributes(world, pilotId, () => PilotJumpCloneStore.ResetActive(world, pilotId));
        pilot.ActiveShip = capsule;
        pilot.ActiveShipId = capsule.Id;
        world.SaveChanges();
        ShipStoragePersistence.Destroy(world, old);
        world.SaveChanges();
        var incoming = PilotFleetStore.Read(catalog, capsule);
        var activePilot = lookup.FindPilot(world, pilot.AccountId, pilotId)!;
        transaction.Commit();
        return new(activePilot, [new(previous with { Quantity = 0 }, previous), new(incoming, null)]);

        HomeStation TransferDestination(WorldAction action, Pilot owner) =>
            Resolve(action, catalog, owner, now) ?? throw new HomeCloneTransferValidationException([HomeCloneTransferError.Unhandled]);
    }
}

[Injectable]
internal sealed class NpcCorporationDirectory(WorldDatabase database) : INpcCorporationDirectory
{
    public NpcCorporationInfo Read(int id)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (catalog.NpcCorporationName(id) is null)
        {
            throw new InvalidDataException("Unknown NPC corporation.");
        }
        return Read(catalog, id);
    }

    public IReadOnlyList<NpcCorporationInfo> Read(IReadOnlyList<int> ids)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return ids.Distinct().Where(id => catalog.NpcCorporationName(id) is not null).Order().Select(id => Read(catalog, id)).ToArray();
    }

    private static NpcCorporationInfo Read(CatalogDbContext catalog, int id) => catalog.Definition(s_info, id);

    private static readonly CatalogDefinition<NpcCorporationInfo> s_info = new("directory/npc-corporation", Load);

    private static NpcCorporationInfo Load(CatalogDbContext catalog, int id)
    {
        var data =
            catalog.Read(CatalogData.Client.Npccorporations, (long)id)
            ?? throw new InvalidDataException("Missing NPC corporation metadata.");
        return new(
            id,
            catalog.NpcCorporationName(id)!,
            data.TickerName ?? "",
            checked((int?)data.StationID),
            checked((int?)data.SolarSystemID),
            data.FactionID,
            data.CeoID,
            data.TaxRate ?? 0,
            data.Shares ?? 0,
            data.MemberLimit ?? 0,
            data.Url ?? ""
        );
    }
}
