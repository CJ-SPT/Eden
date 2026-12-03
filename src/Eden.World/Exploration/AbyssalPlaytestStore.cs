using System.Text.Json;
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
internal sealed class AbyssalPlaytestStore(
    WorldDatabase database,
    SqliteWorld lookup,
    CapsuleerActivitySource presence,
    TimeProvider clock,
    AbyssalPlaytestOptions options
) : IAbyssalPlaytest
{
    internal const int Slot = 1;
    private const int SystemId = AbyssalPlaytestRules.SystemId;
    private const int BeaconType = 10124;
    private const int BeaconGroup = 226;
    private const int CrystalType = 47938;
    private const int CrystalGroup = 1975;
    private const int MaximumPlans = 8;
    private const int Variants = 4;
    private const int MarkersPerContent = 4;
    private const double ReturnRange = 2_000;
    private static readonly SpacePosition s_stagingReturn = new(0, 8_000, 0);
    private static readonly JsonSerializerOptions s_planFormat = new(JsonSerializerDefaults.Web)
    {
        IgnoreReadOnlyProperties = true,
        WriteIndented = true,
    };

    private LiveWorld? Live => LiveWorld.Find(database.Path);
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
    public bool Reserved => options.Enabled || Occupied;
    public bool Occupied => Live?.Economy.Inspect(HasLease) == true;

    internal static bool HasLease(WorldAction world) => Row(world)?.State.Lease is not null;

    public bool Owns(AbyssalPlaytestPilot pilot) => Live?.Economy.Inspect(world => Row(world)?.State.Lease?.Pilot == pilot) == true;

    public AbyssalPlaytestPreview? Read(AbyssalPlaytestPilot pilot) =>
        Live?.Economy.Inspect(world =>
            options.Enabled && Row(world)?.State.Lease is { Plan: not null } lease && IsCurrent(world, pilot, lease, Now)
                ? Preview(lease)
                : null
        );

    public DockedPilot Enter(AbyssalPlaytestPilot requested)
    {
        var live = RequireLive();
        using var reservation = live.EnterPersistence("admit the Abyssal playtest", TransactionParticipants.None);
        var current =
            lookup.FindPilot(requested.AccountId, requested.PilotId)
            ?? throw new InvalidDataException("Select your current pilot in space.");
        using var world = live.Economy.Begin(
            new(pilots: [requested.PilotId], ships: [requested.ShipId], systems: [current.SystemId, SystemId])
        );
        var pilot = RequirePilot(world, requested);
        var position = pilot.ActiveShip.Position!;
        long now = Now;
        var row = Row(world);
        if (row?.State.Lease is { } active)
        {
            return IsCurrent(world, requested, active, now)
                ? current
                : throw new InvalidDataException("The private Abyssal playtest is occupied.");
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        int origin = CrimewatchPersistence.System(catalog, pilot.ActiveShip);
        if (origin != current.SystemId || origin is < 30_000_000 or >= 31_000_000)
        {
            throw new InvalidDataException("Enter the Abyssal playtest from your ship in known space.");
        }

        if (
            catalog.FindSystem(SystemId) is null
            || catalog.FittingType(BeaconType) is not { GroupId: BeaconGroup }
            || catalog.FittingType(CrystalType) is not { GroupId: CrystalGroup }
            || catalog.GatesInSystem(SystemId).Any()
            || catalog.StationsInSystem(SystemId).Any()
            || catalog.CelestialsInSystem(SystemId).Any()
            || world.Filter<SavedAbyssalRun>(run => run.SystemId == SystemId && run.Status < (int)AbyssalStatus.Completed).Any()
            || world.Filter<FlightPosition>(ship => ship.SystemId == SystemId).Any()
        )
        {
            throw new InvalidDataException("The private Abyssal playtest system is unavailable.");
        }
        world.RequireUncloaked(requested.ShipId);
        CrimewatchPersistence.CheckTravel(world, catalog, pilot, CrimewatchTravel.SafeLogoff, now, origin);
        PilotCapitalTravelStore.RequireMobile(world, catalog, requested.PilotId, requested.ShipId, now);
        PilotCapitalTravelStore.RequireFreeOfWarpDisruption(world, catalog, pilot, origin, now);
        EntosisPersistence.RequireTravel(world, requested.ShipId, now);

        row ??= world.Add(new SavedAbyssalPlaytest { Slot = Slot, State = new(0, null, []) }).Entity;
        long admission = Next(row.State);
        row.State = row.State with
        {
            Sequence = admission,
            Lease = new(requested, origin, Point(position), checked(now + AbyssalPlaytestRules.Duration), admission),
        };
        PilotProbeScanningStore.RecoverForTravel(world, catalog, requested.PilotId, requested.ShipId, origin, now);
        SqliteWorld.SetPosition(world, catalog, requested.ShipId, SpacePosition.Zero, SystemId, now, recordTravelTasks: false);
        var arrival = lookup.FindPilot(world, requested.AccountId, requested.PilotId)!;
        world.Commit();
        return arrival;
    }

    public AbyssalPlaytestPreview Generate(AbyssalPlaytestPilot pilot, string? plan)
    {
        using var world = RequireLive().Economy.Begin(new(pilots: [pilot.PilotId], systems: [SystemId]));
        var row = Row(world);
        var lease = RequireCurrent(world, pilot, row);
        long generation = Next(row!.State);
        var plans = row.State.Plans;
        AbyssalPlaytestPlan source;
        if (plan is null)
        {
            int variant = (int)(generation % Variants);
            var room = Room(variant);
            source = new(pilot.AccountId, variant, JsonSerializer.Serialize(new GeometryPlan(1, generation, room), s_planFormat));
            plans = plans.Length == MaximumPlans ? plans.RemoveAt(0).Add(source) : plans.Add(source);
        }
        else
        {
            source =
                plans.FirstOrDefault(candidate => candidate.AccountId == pilot.AccountId && candidate.Text == plan)
                ?? throw new InvalidDataException("Select an unchanged recent geometry plan issued to your account.");
        }
        lease = lease with { ContentId = generation, Plan = source };
        row.State = row.State with { Sequence = generation, Lease = lease, Plans = plans };
        world.Commit();
        return Preview(lease);
    }

    public DockedPilot MoveToRoom(AbyssalPlaytestPilot pilot, long markerId)
    {
        using var world = RequireLive().Economy.Begin(new(pilots: [pilot.PilotId], ships: [pilot.ShipId], systems: [SystemId]));
        var lease = RequireCurrent(world, pilot, Row(world));
        if (lease.Plan is not { } plan || markerId != Marker(lease.ContentId))
        {
            throw new InvalidDataException("Choose the current room entry from your Abyssal playtest.");
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var point = Room(plan.Variant).Entry + new SpacePosition(0, 0, -250);
        SqliteWorld.SetPosition(world, catalog, pilot.ShipId, point, SystemId, Now, recordTravelTasks: false);
        var arrived = lookup.FindPilot(world, pilot.AccountId, pilot.PilotId)!;
        world.Commit();
        return arrived;
    }

    public DockedPilot? Return(AbyssalPlaytestPilot pilot, bool reset = false)
    {
        if (Live is not { } live)
        {
            return null;
        }
        var expected = live.Economy.Inspect(world =>
        {
            var lease = Row(world)?.State.Lease;
            var position = world.Positions.Find(pilot.ShipId);
            return lease?.Pilot == pilot && ShouldReturn(lease, position, reset) ? lease : null;
        });
        if (expected is null)
        {
            return null;
        }
        using var world = live.Economy.Begin(
            new(pilots: [pilot.PilotId], ships: [pilot.ShipId], systems: [SystemId, expected.OriginSystemId])
        );
        return
            Row(world) is { State.Lease: { } lease } row
            && lease.Pilot == pilot
            && lease.AdmissionId == expected.AdmissionId
            && ShouldReturn(lease, world.Positions.Find(pilot.ShipId), reset)
            ? Restore(world, row, lease)
            : null;
    }

    public void ExpireOffline(bool recovering = false)
    {
        if (Live is not { } live || live.Economy.Inspect(world => Row(world)?.State.Lease) is not { } expected)
        {
            return;
        }
        if (!recovering && options.Enabled && Now < expected.EndsAt)
        {
            return;
        }
        using var reservation = live.EnterPersistence("expire the Abyssal playtest", TransactionParticipants.None);
        var pilot = expected.Pilot;
        if (
            live.Economy.Inspect(world => Row(world)?.State.Lease == expected)
            && !presence.Read().Pilots.Any(selected => selected.PilotId == pilot.PilotId)
        )
        {
            _ = Return(pilot, reset: true);
        }
    }

    public DockedPilot? ReadRestored(AbyssalPlaytestPilot pilot) =>
        Live?.Economy.Inspect(world =>
            CurrentPilot(world, pilot)?.ActiveShip.Position?.SystemId is int system && system != SystemId
                ? lookup.FindPilot(world, pilot.AccountId, pilot.PilotId)
                : null
        );

    public IReadOnlyList<StaticSpaceObject> Objects() =>
        Live?.Economy.Inspect(world =>
        {
            if (!options.Enabled || Row(world)?.State.Lease is not { } lease || Now >= lease.EndsAt)
            {
                return [];
            }
            var staging = Beacon(Marker(lease.AdmissionId), s_stagingReturn, "QA staging return");
            if (lease.Plan is not { } plan)
            {
                return [staging];
            }
            var room = Room(plan.Variant);
            long entryId = Marker(lease.ContentId);
            return new StaticSpaceObject[]
            {
                staging,
                Beacon(entryId, room.Entry, "QA room entry"),
                Beacon(entryId + 1, room.Return, "QA room return"),
                Contact(entryId + 2, CrystalType, CrystalGroup, room.Crystal, "QA crystal landmark"),
                Contact(entryId + 3, CrystalType, CrystalGroup, room.SecondCrystal, "QA crystal landmark"),
            };
        })
        ?? [];

    private DockedPilot? Restore(EconomyTransaction world, SavedAbyssalPlaytest row, AbyssalPlaytestLease lease)
    {
        var owner = lease.Pilot;
        DockedPilot? returned = null;
        if (CurrentPilot(world, owner)?.ActiveShip.Position?.SystemId == SystemId)
        {
            using CatalogDbContext catalog = new(database.CatalogPath);
            SqliteWorld.SetPosition(world, catalog, owner.ShipId, lease.Origin, lease.OriginSystemId, Now, recordTravelTasks: false);
            returned = lookup.FindPilot(world, owner.AccountId, owner.PilotId);
        }
        row.State = row.State with { Lease = null };
        world.Commit();
        return returned;
    }

    private bool ShouldReturn(AbyssalPlaytestLease lease, FlightPosition? position, bool reset) =>
        reset || !options.Enabled || Now >= lease.EndsAt || (position?.SystemId == SystemId && ReachedReturn(lease, Point(position)));

    private static bool ReachedReturn(AbyssalPlaytestLease lease, SpacePosition position) =>
        position.DistanceTo(s_stagingReturn) <= ReturnRange
        || (lease.Plan is { } plan && position.DistanceTo(Room(plan.Variant).Return) <= ReturnRange);

    private LiveWorld RequireLive() =>
        options.Enabled && Live is { } live ? live : throw new InvalidDataException("The hosted Abyssal geometry preview is disabled.");

    private AbyssalPlaytestLease RequireCurrent(WorldAction world, AbyssalPlaytestPilot pilot, SavedAbyssalPlaytest? row) =>
        row?.State.Lease is { } lease && IsCurrent(world, pilot, lease, Now)
            ? lease
            : throw new InvalidDataException("Enter your private Abyssal playtest before using the content tool.");

    private static bool IsCurrent(WorldAction world, AbyssalPlaytestPilot pilot, AbyssalPlaytestLease lease, long now) =>
        lease.Pilot == pilot && now < lease.EndsAt && CurrentPilot(world, pilot)?.ActiveShip.Position?.SystemId == SystemId;

    private static Pilot RequirePilot(WorldAction world, AbyssalPlaytestPilot pilot) =>
        CurrentPilot(world, pilot) ?? throw new InvalidDataException("Use the current ship of your selected pilot in space.");

    private static Pilot? CurrentPilot(WorldAction world, AbyssalPlaytestPilot pilot) =>
        world.Pilots.Find(pilot.PilotId) is { } current
        && current.AccountId == pilot.AccountId
        && current.ActiveShipId == pilot.ShipId
        && current.ActiveShip.OwnerId == pilot.PilotId
        && current.ActiveShip.Position is not null
        && world.Set<SavedCharacterDeletion>().Find(pilot.PilotId)?.DeletedAt is null
            ? current
            : null;

    private static SavedAbyssalPlaytest? Row(WorldAction world) => world.Set<SavedAbyssalPlaytest>().Find(Slot);

    private static SpacePosition Point(FlightPosition position) => new(position.X, position.Y, position.Z);

    private static long Marker(long generation) => AbyssalPlaytestRules.FirstMarkerId + generation * MarkersPerContent;

    private static long Next(AbyssalPlaytestState state) =>
        Marker(state.Sequence + 1) + MarkersPerContent <= AbyssalPlaytestRules.MarkerLimit
            ? state.Sequence + 1
            : throw new InvalidDataException("The Abyssal playtest has exhausted its room identifiers.");

    private static AbyssalPlaytestPreview Preview(AbyssalPlaytestLease lease) =>
        new(lease.ContentId, Marker(lease.ContentId), lease.Plan!.Text);

    private static StaticSpaceObject Beacon(long id, SpacePosition position, string name) =>
        Contact(id, BeaconType, BeaconGroup, position, name);

    private static StaticSpaceObject Contact(long id, int type, int group, SpacePosition position, string name) =>
        new(id, type, group, (int)InventoryCategory.Celestial, 1, position, 10) { Name = name };

    private static GeometryRoom Room(int variant)
    {
        double side = variant % 2 == 0 ? 1 : -1;
        double rise = variant < 2 ? 1 : -1;
        return new(
            1,
            new(110_000, 6_000 * rise, 4_000 * side),
            new(124_000, 6_000 * rise, 12_000 * side),
            new(117_000, 9_000 * rise, 2_000 * side),
            new(120_000, 3_000 * rise, 15_000 * side)
        );
    }

    private sealed record GeometryPlan(int Version, long PlanId, GeometryRoom Room);

    private sealed record GeometryRoom(
        int LocationId,
        SpacePosition Entry,
        SpacePosition Return,
        SpacePosition Crystal,
        SpacePosition SecondCrystal
    );
}
