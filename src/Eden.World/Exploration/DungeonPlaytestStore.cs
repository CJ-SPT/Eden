using Eden.Data.World.Characters;
using Eden.Data.World.Docking;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Docking;
using Eden.World.Flight;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Sovereignty;
using Eden.World.Storage;

namespace Eden.World.Exploration;

[Injectable(InjectionType.Singleton)]
internal sealed class DungeonPlaytestStore(
    WorldDatabase database,
    SqliteWorld lookup,
    IDungeonEditorCatalog editor,
    CapsuleerActivitySource presence,
    TimeProvider clock,
    DungeonPlaytestOptions options
) : IDungeonPlaytest
{
    internal const int Slot = 1;
    private const int SystemId = DungeonPlaytestRules.SystemId;
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public bool Enabled => options.Enabled && LiveWorld.Find(database.Path) is not null;

    private DungeonPlaytestRun? Active() =>
        LiveWorld.Find(database.Path)?.Economy.Inspect(world => world.Set<SavedDungeonPlaytest>().Find(Slot)?.Run);

    public DungeonPlaytestRun? Read(long pilotId) => Active() is { } run && run.PilotId == pilotId ? run : null;

    public DungeonPlaytestTransition? Play(long accountId, long pilotId, long shipId, int dungeonId, int? roomId)
    {
        if (!options.Enabled || LiveWorld.Find(database.Path) is not { } live)
        {
            throw new InvalidDataException("The hosted dungeon playtest is disabled.");
        }
        if (editor.Sites(dungeonId, null, DungeonPlaytestRules.TestSitesArchetype).Count != 1)
        {
            throw new InvalidDataException("Choose an installed QA test dungeon.");
        }
        var room = editor.Rooms(dungeonId).FirstOrDefault(candidate => roomId is null || candidate.Id == roomId);
        if (room is null)
        {
            throw new InvalidDataException("Choose a room belonging to that QA test dungeon.");
        }

        using CatalogDbContext catalog = new(database.CatalogPath);
        var current = lookup.FindPilot(accountId, pilotId) ?? throw new InvalidDataException("Select your current pilot in space.");
        using var world = live.Economy.Begin(new(pilots: [pilotId], ships: [shipId], systems: [current.SystemId, SystemId]));
        var pilot = RequirePilot(world, accountId, pilotId, shipId);
        var position = pilot.ActiveShip.Position!;
        int origin = position.SystemId ?? catalog.RequireStation(pilot.ActiveShip.StationId).SolarSystemId;
        long now = Now;
        if (world.Set<SavedDungeonPlaytest>().Find(Slot) is { Run: var active })
        {
            if (
                active.PilotId == pilotId
                && active.ShipId == shipId
                && active.DungeonId == dungeonId
                && active.RoomId == room.Id
                && origin == SystemId
                && now < active.EndsAt
            )
            {
                return null;
            }
            throw new InvalidDataException("The private playtest slot is occupied. Finish or reset the current exercise first.");
        }
        if (current.SystemId != origin || origin is < 30_000_000 or >= 31_000_000)
        {
            throw new InvalidDataException("Start the playtest from your ship in known space.");
        }
        if (
            catalog.FindSystem(SystemId) is null
            || catalog.FittingType(DungeonPlaytestRules.BeaconType) is not { GroupId: DungeonPlaytestRules.BeaconGroup }
            || catalog.GatesInSystem(SystemId).Any()
            || catalog.StationsInSystem(SystemId).Any()
            || catalog.CelestialsInSystem(SystemId).Any()
            || world.Filter<FlightPosition>(ship => ship.SystemId == SystemId).Any()
        )
        {
            throw new InvalidDataException("The private test system is unavailable.");
        }
        world.RequireUncloaked(shipId);
        CrimewatchPersistence.CheckTravel(world, catalog, pilot, CrimewatchTravel.SafeLogoff, now, origin);
        PilotCapitalTravelStore.RequireMobile(world, catalog, pilotId, shipId, now);
        PilotCapitalTravelStore.RequireFreeOfWarpDisruption(world, catalog, pilot, origin, now);
        EntosisPersistence.RequireTravel(world, shipId, now);
        world.Add(
            new SavedDungeonPlaytest
            {
                Slot = Slot,
                Run = new(pilotId, shipId, dungeonId, room.Id, origin, Point(position), checked(now + DungeonPlaytestRules.LifetimeTicks)),
            }
        );
        PilotProbeScanningStore.RecoverForTravel(world, catalog, pilotId, shipId, origin, now);
        SqliteWorld.SetPosition(world, catalog, shipId, SpacePosition.Zero, SystemId, now, recordTravelTasks: false);
        var arrival = lookup.FindPilot(world, accountId, pilotId)!;
        world.Commit();
        return new(arrival, DungeonPlaytestProgress.Started);
    }

    public DungeonPlaytestTransition? Advance(long accountId, long pilotId, long shipId, bool reset = false)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return null;
        }
        long now = Now;
        var observed = live.Economy.Inspect(world =>
        {
            var run = world.Set<SavedDungeonPlaytest>().Find(Slot)?.Run;
            return (Run: run, Reached: run is not null && ReachedWaypoint(world.Positions.Find(shipId), run));
        });
        if (observed.Run is not { } expected || expected.PilotId != pilotId)
        {
            // Offline maintenance may have restored the ship before its reconnected flight was published.
            return lookup.FindPilot(accountId, pilotId) is { } returned && returned.ShipId == shipId && returned.SystemId != SystemId
                ? new(returned, DungeonPlaytestProgress.Expired)
                : null;
        }
        if (!reset && options.Enabled && now < expected.EndsAt && !observed.Reached)
        {
            return null;
        }
        using var world = live.Economy.Begin(new(pilots: [pilotId], ships: [shipId], systems: [SystemId, expected.OriginSystemId]));
        var pilot = RequirePilot(world, accountId, pilotId, shipId);
        if (world.Set<SavedDungeonPlaytest>().Find(Slot) is not { Run: var run } row || run != expected || run.ShipId != shipId)
        {
            return null;
        }
        var position = pilot.ActiveShip.Position!;
        if (position.SystemId != SystemId)
        {
            return null;
        }
        now = Now;
        if (now >= run.EndsAt || !options.Enabled || reset)
        {
            return Return(
                world,
                row,
                pilot,
                now,
                reset && now < run.EndsAt ? DungeonPlaytestProgress.Reset : DungeonPlaytestProgress.Expired
            );
        }
        if (!ReachedWaypoint(position, run))
        {
            return null;
        }
        if (run.Reached == 1)
        {
            return Return(world, row, pilot, now, DungeonPlaytestProgress.Completed);
        }
        row.Run = run with { Reached = 1 };
        var checkpoint = lookup.FindPilot(world, accountId, pilotId)!;
        world.Commit();
        return new(checkpoint, DungeonPlaytestProgress.Checkpoint);
    }

    public void ExpireOffline()
    {
        if (LiveWorld.Find(database.Path) is not { } live || Active() is not { } run)
        {
            return;
        }
        long now = Now;
        if (options.Enabled && now < run.EndsAt)
        {
            return;
        }
        using var selection = live.EnterPersistence("expire the dungeon playtest", TransactionParticipants.None);
        if (presence.Read().Pilots.Any(selected => selected.PilotId == run.PilotId))
        {
            return;
        }
        using var world = live.Economy.Begin(new(pilots: [run.PilotId], ships: [run.ShipId], systems: [SystemId, run.OriginSystemId]));
        if (world.Set<SavedDungeonPlaytest>().Find(Slot) is not { } row || row.Run != run)
        {
            return;
        }
        if (
            world.Pilots.Find(run.PilotId) is { } pilot
            && pilot.ActiveShipId == run.ShipId
            && pilot.ActiveShip.OwnerId == run.PilotId
            && pilot.ActiveShip.Position?.SystemId == SystemId
        )
        {
            Return(world, row, pilot, now, DungeonPlaytestProgress.Expired);
        }
        else
        {
            world.Remove(row);
            world.Commit();
        }
    }

    public IReadOnlyList<StaticSpaceObject> Objects() => Active() is { } run ? [Beacon(run.RoomId, 0), Beacon(run.RoomId, 1)] : [];

    private static StaticSpaceObject Beacon(int roomId, int index) =>
        new(
            DungeonPlaytestRules.FirstBeacon + index,
            DungeonPlaytestRules.BeaconType,
            DungeonPlaytestRules.BeaconGroup,
            (int)InventoryCategory.Celestial,
            1,
            DungeonPlaytestRules.Waypoint(roomId, index),
            10
        )
        {
            Name = index == 0 ? "QA navigation checkpoint" : "QA return checkpoint",
        };

    private DungeonPlaytestTransition Return(
        EconomyTransaction world,
        SavedDungeonPlaytest row,
        Pilot pilot,
        long now,
        DungeonPlaytestProgress progress
    )
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        var run = row.Run;
        SqliteWorld.SetPosition(world, catalog, run.ShipId, run.Origin, run.OriginSystemId, now, recordTravelTasks: false);
        world.Remove(row);
        var returned = lookup.FindPilot(world, pilot.AccountId, pilot.Id)!;
        world.Commit();
        return new(returned, progress);
    }

    private static Pilot RequirePilot(WorldAction world, long account, long pilotId, long shipId) =>
        world.Pilots.Find(pilotId) is { } pilot
        && pilot.AccountId == account
        && pilot.ActiveShipId == shipId
        && pilot.ActiveShip.OwnerId == pilotId
        && pilot.ActiveShip.Position is not null
        && world.Set<SavedCharacterDeletion>().Find(pilotId)?.DeletedAt is null
            ? pilot
            : throw new InvalidDataException("Use the current ship of your selected pilot in space.");

    private static SpacePosition Point(FlightPosition position) => new(position.X, position.Y, position.Z);

    private static bool ReachedWaypoint(FlightPosition? position, DungeonPlaytestRun run) =>
        position?.SystemId == SystemId
        && Point(position).DistanceTo(DungeonPlaytestRules.Waypoint(run.RoomId, run.Reached)) <= DungeonPlaytestRules.CheckpointRange;
}
