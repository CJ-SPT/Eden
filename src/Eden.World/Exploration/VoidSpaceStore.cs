using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Exploration;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Combat.Npcs;
using Eden.World.Docking;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Exploration;

[Injectable(InjectionType.Singleton)]
internal sealed class VoidSpaceStore(WorldDatabase database, SqliteWorld lookup, TimeProvider clock, VoidSpaceOptions options) : IVoidSpace
{
    private const int ObjectiveType = 47847;
    private const int RogueDroneCorporation = 1000001;
    private const double EntryClearance = 1_000_000;
    private const double ExitRange = 2_500;
    private static readonly SpacePosition s_objective = new(8_000, 3_000, 0);
    private static readonly SpacePosition s_exit = new(15_000, -3_000, 0);
    private static readonly NpcProfileCatalog s_profiles = new();

    private LiveWorld Resident =>
        LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Void Space requires the resident world.");
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public bool Available => options.Enabled && LiveWorld.Find(database.Path) is not null;

    public VoidSpaceRun? Read(long pilot) =>
        LiveWorld.Find(database.Path)?.Economy.Inspect(world => world.Set<SavedVoidSpaceRun>().Find(pilot)?.State);

    public VoidSpaceRun? Resume(long pilot, long ship, int system)
    {
        if (Read(pilot) is not { Status: VoidSpaceStatus.Active } run || run.ShipId != ship || run.SystemId != system)
        {
            return null;
        }
        long now = Now;
        if (now < run.EndsAt)
        {
            return run;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        Expire(Resident, catalog, run, now);
        return null;
    }

    public VoidSpaceTransition Enter(long pilotId, long shipId, long itemId, int type)
    {
        if (!Available || type != VoidSpaceRules.FilamentType)
        {
            throw new InvalidDataException("Choose the hosted QA Void Space filament.");
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        using var selection = Resident.EnterPersistence("Void Space admission", TransactionParticipants.None);
        var prior = Read(pilotId);
        if (prior is { Status: VoidSpaceStatus.Active } active)
        {
            if (active is { ShipId: var ship, FilamentId: var item } && ship == shipId && item == itemId && Now < active.EndsAt)
            {
                using var existing = Resident.Economy.Begin(new(pilots: [pilotId], systems: [active.SystemId]));
                var existingPilot = RequirePilot(existing, pilotId, shipId);
                if (existingPilot.ActiveShip.Position?.SystemId == active.SystemId)
                {
                    return new(lookup.FindPilot(existing, existingPilot.AccountId, pilotId)!, active);
                }
            }
            throw new InvalidDataException("Finish your current Void Space run first.");
        }
        var used = Resident.Economy.Inspect(world =>
            world
                .Set<SavedVoidSpaceRun>()
                .Where(run => run.State.Status == VoidSpaceStatus.Active)
                .Select(run => run.State.SystemId)
                .ToHashSet()
        );
        int system = catalog.Definitions.Systems.Keys.Where(VoidSpaceRules.IsSystem).Order().FirstOrDefault(id => !used.Contains(id));
        if (system == 0)
        {
            throw new InvalidDataException("No hosted Void Space pocket is available.");
        }
        var profile = catalog.Definitions.Pin(CatalogData.Client.Voidspaceencounters).GetValueOrDefault(VoidSpaceRules.FilamentType);
        if (
            profile is not { NumberOfPlayers: 1, ValidShipTypeListID: VoidSpaceRules.ShipList }
            || profile.NebulaGraphicIDs is not { Length: 1 } nebula
            || nebula[0] != VoidSpaceRules.Nebula
        )
        {
            throw new InvalidDataException("The hosted QA Void Space filament definition is unavailable.");
        }
        using var world = Resident.Economy.Begin(new(pilots: [pilotId], ships: [shipId], systems: [system]));
        var pilot = RequirePilot(world, pilotId, shipId);
        var at = pilot.ActiveShip.Position!;
        int origin = at.SystemId ?? catalog.RequireStation(pilot.ActiveShip.StationId).SolarSystemId;
        if (origin is < 30_000_000 or >= 31_000_000 || pilot.SafetyLevel == ShipSafetyLevel.Full)
        {
            throw new InvalidDataException("Use the hosted QA filament in known space with safety set to allow its jump.");
        }
        var hull = catalog.RequireItem(pilot.ActiveShip.TypeId);
        if (!CatalogTypeLists.Read(catalog, VoidSpaceRules.ShipList).Contains(hull.Id, hull.GroupId, hull.CategoryId))
        {
            throw new InvalidDataException("This ship is outside the QA filament's allowed hull list.");
        }
        if (
            world.Set<OwnedItem>().Find(itemId) is not { Quantity: > 0, Singleton: false, FlagId: (int)InventoryFlag.Cargo } filament
            || filament.OwnerId != pilotId
            || filament.LocationId != shipId
            || filament.TypeId != type
            || prior?.FilamentId == itemId
        )
        {
            throw new InvalidDataException("Choose an unused hosted QA filament in your active ship's cargo.");
        }
        var point = new SpacePosition(at.X, at.Y, at.Z);
        var proximity = CatalogTypeLists.Read(catalog, 50);
        if (
            SystemObjects
                .Geometry(catalog, origin)
                .Any(body =>
                    proximity.Contains(body.TypeId, body.GroupId, body.CategoryId) && point.DistanceTo(body.Position) < EntryClearance
                )
            || world
                .Filter<Eden.Data.World.Structures.SavedStructure>(body => body.SystemId == origin)
                .AsEnumerable()
                .Any(body =>
                    catalog.FittingType(body.TypeId) is { } structure
                    && proximity.Contains(body.TypeId, structure.GroupId, structure.CategoryId)
                    && point.DistanceTo(new(body.X, body.Y, body.Z)) < EntryClearance
                )
        )
        {
            throw new InvalidDataException("Move away from nearby structures before activating the filament.");
        }
        long now = Now;
        world.RequireUncloaked(shipId);
        CrimewatchPersistence.CheckTravel(world, catalog, pilot, CrimewatchTravel.Jump, now, origin);
        if (world.Set<SavedCrimewatch>().Find(pilotId)?.Timers().Pvp.Running(now) == true)
        {
            throw new InvalidDataException("The capsuleer combat timer prevents entry.");
        }
        long target = SpawnObjective(world, catalog, system, now);
        var run = new VoidSpaceRun(
            pilotId,
            shipId,
            itemId,
            origin,
            point,
            system,
            target,
            now + TimeSpan.FromSeconds(VoidSpaceRules.DurationSeconds).Ticks,
            VoidSpaceStatus.Active
        );
        var row =
            world.Set<SavedVoidSpaceRun>().Find(pilotId) ?? world.Add(new SavedVoidSpaceRun { PilotId = pilotId, State = run }).Entity;
        row.State = run;
        var previousItem = PilotInventoryStore.Read(catalog, filament);
        List<InventoryChange> items = [new(previousItem with { Quantity = 0 }, previousItem)];
        if (filament.Quantity > 1)
        {
            var remainder = InventoryPersistence.SplitTransfer(
                world,
                catalog,
                filament,
                previousItem,
                shipId,
                filament.FlagId,
                filament.Quantity - 1
            );
            items.Add(remainder[1]);
        }
        world.Remove(filament);
        PilotProbeScanningStore.RecoverForTravel(world, catalog, pilotId, shipId, origin, now);
        SqliteWorld.SetPosition(world, catalog, shipId, SpacePosition.Zero, system, now);
        var transition = new VoidSpaceTransition(lookup.FindPilot(world, pilot.AccountId, pilotId)!, run, items);
        world.Commit();
        return transition;
    }

    public VoidSpaceTransition Exit(long pilotId, long shipId, long gate)
    {
        var expected = Read(pilotId) ?? throw new InvalidDataException("There is no hosted Void Space run to leave.");
        if (expected.ExitId != gate || expected.ShipId != shipId)
        {
            throw new InvalidDataException("Choose the origin conduit owned by this run.");
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        using var world = Resident.Economy.Begin(
            new(pilots: [pilotId], ships: [shipId], systems: [expected.SystemId, expected.OriginSystemId])
        );
        var row = world.Set<SavedVoidSpaceRun>().Find(pilotId);
        var pilot = RequirePilot(world, pilotId, shipId);
        if (row?.State is not { } run || run.ExitId != gate)
        {
            throw new InvalidDataException("The Void Space run changed.");
        }
        if (run.Status != VoidSpaceStatus.Active)
        {
            return new(lookup.FindPilot(world, pilot.AccountId, pilotId)!, run);
        }
        long now = Now;
        if (now >= run.EndsAt)
        {
            Restore(world, catalog, row, now, VoidSpaceStatus.Expired);
        }
        else
        {
            var at = pilot.ActiveShip.Position!;
            if (
                at.SystemId != run.SystemId
                || s_exit.DistanceTo(new(at.X, at.Y, at.Z)) > ExitRange
                || world.Set<WorldNpc>().Find(run.ObjectiveId)?.DestroyedAt is null
            )
            {
                throw new InvalidDataException("Destroy the QA target and approach the origin conduit.");
            }
            Restore(world, catalog, row, now, VoidSpaceStatus.Returned);
        }
        var result = new VoidSpaceTransition(lookup.FindPilot(world, pilot.AccountId, pilotId)!, row.State);
        world.Commit();
        return result;
    }

    public IReadOnlyList<StaticSpaceObject> Objects(int system) =>
        Resident.Economy.Inspect(world =>
            world.Set<SavedVoidSpaceRun>().FirstOrDefault(run => run.State.SystemId == system && run.State.Status == VoidSpaceStatus.Active)
                is { State: var run }
                ? [new(run.ExitId, VoidSpaceRules.ExitType, 366, (int)InventoryCategory.Celestial, 1, s_exit, 1000)]
                : Array.Empty<StaticSpaceObject>()
        );

    public void Advance()
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return;
        }
        long now = Now;
        var due = live.Economy.Inspect(world =>
            world
                .Set<SavedVoidSpaceRun>()
                .Where(run => run.State.Status == VoidSpaceStatus.Active && run.State.EndsAt <= now)
                .Select(run => run.State)
                .ToArray()
        );
        if (due.Length == 0)
        {
            return;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        foreach (var run in due)
        {
            Expire(live, catalog, run, now);
        }
    }

    private static void Expire(LiveWorld live, CatalogDbContext catalog, VoidSpaceRun run, long now)
    {
        using var world = live.Economy.Begin(new(pilots: [run.PilotId], systems: [run.SystemId, run.OriginSystemId]));
        if (world.Set<SavedVoidSpaceRun>().Find(run.PilotId) is { } row && row.State == run)
        {
            Restore(world, catalog, row, now, VoidSpaceStatus.Expired);
            world.Commit();
        }
    }

    private static Pilot RequirePilot(WorldAction world, long pilotId, long shipId) =>
        world.Pilots.Find(pilotId) is { } pilot
        && pilot.ActiveShipId == shipId
        && pilot.ActiveShip.Position is not null
        && pilot.ActiveShip.OwnerId == pilotId
        && world.Set<SavedCharacterDeletion>().Find(pilotId)?.DeletedAt is null
            ? pilot
            : throw new InvalidDataException("Select your current ship in space.");

    private static long SpawnObjective(WorldAction world, CatalogDbContext catalog, int system, long now) =>
        world
            .Add(
                new WorldNpc
                {
                    SystemId = system,
                    TypeId = ObjectiveType,
                    Name = "QA Navigation Target",
                    FactionId = AbyssalEncounters.RogueDrones,
                    CorporationId = RogueDroneCorporation,
                    Role = NpcRole.MissionStructure,
                    AnchorKind = NpcAnchorKind.VoidSpace,
                    X = s_objective.X,
                    Y = s_objective.Y,
                    Z = s_objective.Z,
                    HomeX = s_objective.X,
                    HomeY = s_objective.Y,
                    HomeZ = s_objective.Z,
                    ShieldCharge = ShipHealth.DefenseFrom(s_profiles.Read(catalog, ObjectiveType).Attributes).Shield,
                    UpdatedAt = now,
                    MotionAt = now,
                }
            )
            .Entity.Id;

    private static void Restore(WorldAction world, CatalogDbContext catalog, SavedVoidSpaceRun row, long now, VoidSpaceStatus status)
    {
        var run = row.State;
        if (
            world.Pilots.Find(run.PilotId) is { } pilot
            && pilot.ActiveShip.Position?.SystemId == run.SystemId
            && pilot.ActiveShip.OwnerId == run.PilotId
        )
        {
            PilotProbeScanningStore.RecoverForTravel(world, catalog, pilot.Id, pilot.ActiveShipId, run.SystemId, now);
            SqliteWorld.SetPosition(world, catalog, pilot.ActiveShipId, run.OriginPosition, run.OriginSystemId, now);
        }
        if (world.Set<WorldNpc>().Find(run.ObjectiveId) is { } target)
        {
            target.RetiredAt = now;
        }
        row.State = run with { Status = status };
    }
}
