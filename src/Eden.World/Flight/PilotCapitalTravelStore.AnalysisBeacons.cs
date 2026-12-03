using Eden.Data.Catalog;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Flight;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Loot;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Flight;

internal sealed partial class PilotCapitalTravelStore : IAnalysisBeacons
{
    private const int AlvusQueen = 23505;
    private const int RogueDroneInfestationData = 60459;
    private const int AnalysisDataReward = 100;
    private const int RogueDroneFaction = 500025;
    private const int RogueDroneCorporation = 1000287;
    private const double UpwellClearance = 10_000_000;
    private const long RewardAccess = 2 * TimeSpan.TicksPerMinute;
    private static readonly NpcProfileCatalog s_analysisNpcs = new();
    private static readonly CatalogDefinition<AnalysisProfile> s_analysisProfile = new("analysis-beacon", LoadAnalysisProfile);

    private sealed record AnalysisProfile(
        long LinkDuration,
        long PostLinkDuration,
        long ScanDuration,
        double Range,
        double Energy,
        double Interference,
        InventoryTypeList Ships
    );

    bool IAnalysisBeacons.Enabled => AnalysisEnabled;

    private bool AnalysisEnabled => analysisBeacons?.Enabled == true && LiveWorld.Find(database.Path) is not null;

    AnalysisGauge IAnalysisBeacons.Energy(long pilotId)
    {
        long now = Now;
        return Live.Economy.Inspect(
            world =>
            {
                _ = world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Choose an active character to read available qubits.");
                return AnalysisBeaconRules.Recharge(
                    AnalysisBalance(world, AnalysisResourceKind.CharacterEnergy, pilotId, AnalysisBeaconRules.MaximumEnergy, now),
                    now
                );
            },
            new(pilots: [pilotId])
        );
    }

    AnalysisGauge IAnalysisBeacons.Interference(int systemId)
    {
        long now = Now;
        return Live.Economy.Inspect(
            world => AnalysisBeaconRules.Decay(AnalysisBalance(world, AnalysisResourceKind.SystemInterference, systemId, 0, now), now),
            new(systems: [systemId])
        );
    }

    IReadOnlyDictionary<int, string> IAnalysisBeacons.InterferenceBands()
    {
        long now = Now;
        return Live.Economy.Inspect(world =>
            world
                .Filter<SavedAnalysisResource>(row => row.Kind == AnalysisResourceKind.SystemInterference)
                .AsEnumerable()
                .Select(row =>
                    (
                        System: checked((int)row.OwnerId),
                        Band: AnalysisBeaconRules.InterferenceBand(AnalysisBeaconRules.Decay(new(row.Level, row.UpdatedAt), now))
                    )
                )
                .Where(row => row.Band != "N")
                .ToDictionary(row => row.System, row => row.Band)
        );
    }

    bool IAnalysisBeacons.RestrictsShip(long shipId) =>
        AnalysisEnabled && Live.Economy.Inspect(world => AnalysisLinkActive(world, shipId, Now), new(ships: [shipId]));

    internal static bool AnalysisLinkActive(WorldAction world, long shipId, long now) =>
        world is EconomyTransaction
        && world
            .Filter<SavedRogueAnalysis>(row => row.ShipId == shipId && row.RestrictionsEndAt > now)
            .AsEnumerable()
            .Any(row => world.Set<SavedCynoDeployable>().Find(row.BeaconId) is { } beacon && beacon.ExpiresAt > now);

    AnalysisBeaconLink IAnalysisBeacons.Link(long pilotId, long shipId, long beaconId)
    {
        if (!AnalysisEnabled)
        {
            throw new InvalidDataException("Rogue analysis beacons are disabled on this host.");
        }
        long now = Now;
        using var action = Live.Economy.Begin(new(pilots: [pilotId], ships: [shipId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = ActivePilot(action, pilotId, shipId);
        var ship = pilot.ActiveShip;
        if (
            ship.Position?.SystemId is not int system
            || MobileTarget(action, beaconId, now) is not { } beacon
            || beacon.TypeId != AnalysisBeaconRules.TypeId
            || beacon.SystemId != system
            || beacon.OnlineAt > now
        )
        {
            throw new InvalidDataException("Approach an active Rogue Analysis Beacon in this system.");
        }
        RequireReady(action, catalog, pilot, now);
        RequireLiving(action, pilot, PilotFittingStore.ShipAttributes(action, catalog, pilot), now);
        if (action.Set<SavedRogueAnalysis>().Find(beaconId) is not null || AnalysisLinkActive(action, shipId, now))
        {
            throw new InvalidDataException("The beacon or active hull already has a link.");
        }
        var profile = catalog.Definition(s_analysisProfile, beacon.TypeId);
        long ends = checked(now + profile.LinkDuration);
        if (checked(ends + profile.ScanDuration) >= beacon.ExpiresAt)
        {
            throw new InvalidDataException("The beacon cannot complete analysis before it decays.");
        }
        var type = catalog.RequireItem(ship.TypeId);
        if (!profile.Ships.Contains(type.Id, type.GroupId, type.CategoryId))
        {
            throw new InvalidDataException("This ship cannot link to that Rogue Analysis Beacon.");
        }
        if (
            presence.FindOnline(system, shipId) is not { } online
            || online.Position.DistanceTo(MobilePosition(beacon))
                > profile.Range + (type.Radius ?? 0) + (catalog.RequireItem(beacon.TypeId).Radius ?? 0)
            || action.TetherProtected(shipId, now)
            || LiveWorld.StarbaseProtected(action, shipId)
        )
        {
            throw new InvalidDataException("Approach the beacon in space with an uncloaked, untethered ship.");
        }
        var energy = AnalysisBeaconRules.Recharge(
            AnalysisBalance(action, AnalysisResourceKind.CharacterEnergy, pilotId, AnalysisBeaconRules.MaximumEnergy, now),
            now
        );
        var interference = AnalysisBeaconRules.Decay(AnalysisBalance(action, AnalysisResourceKind.SystemInterference, system, 0, now), now);
        if (energy.Level < profile.Energy || interference.Level + profile.Interference > AnalysisBeaconRules.MaximumInterference)
        {
            throw new InvalidDataException("The link needs available qubits and room for more signal interference.");
        }
        energy = energy with { Level = energy.Level - profile.Energy };
        interference = interference with { Level = interference.Level + profile.Interference };
        SaveBalance(action, AnalysisResourceKind.CharacterEnergy, pilotId, energy);
        SaveBalance(action, AnalysisResourceKind.SystemInterference, system, interference);
        action.Add(
            new SavedRogueAnalysis
            {
                BeaconId = beaconId,
                SystemId = system,
                PilotId = pilotId,
                ShipId = shipId,
                LinkEndsAt = ends,
                RestrictionsEndAt = checked(ends + profile.PostLinkDuration),
            }
        );
        action.Commit();
        return new(energy, interference, system);
    }

    private static AnalysisGauge AnalysisBalance(WorldAction world, AnalysisResourceKind kind, long owner, double initial, long now) =>
        world.Set<SavedAnalysisResource>().Find(owner, (long)kind) is { } row ? new(row.Level, row.UpdatedAt) : new(initial, now);

    private static void SaveBalance(WorldAction world, AnalysisResourceKind kind, long owner, AnalysisGauge gauge)
    {
        var row =
            world.Set<SavedAnalysisResource>().Find(owner, (long)kind)
            ?? world.Add(new SavedAnalysisResource { Kind = kind, OwnerId = owner }).Entity;
        (row.Level, row.UpdatedAt) = (gauge.Level, gauge.UpdatedAt);
    }

    private static AnalysisBeaconContact AnalysisContact(
        WorldAction world,
        SavedCynoDeployable beacon,
        long activation,
        CatalogDbContext catalog,
        long now
    )
    {
        long deployed = beacon.OnlineAt - activation;
        if (world.Set<SavedRogueAnalysis>().Find(beacon.Id) is not { } link)
        {
            return new(deployed, null, AnalysisBeaconLinkState.Idle, null, null, null, null);
        }
        var profile = catalog.Definition(s_analysisProfile, beacon.TypeId);
        var state = link.DroneId is null ? AnalysisBeaconLinkState.Linking : AnalysisBeaconLinkState.Complete;
        long start = link.ScanStartedAt ?? link.LinkEndsAt;
        bool paused = state == AnalysisBeaconLinkState.Complete && link.ScanStartedAt is null;
        return new(
            deployed,
            link.ShipId,
            state,
            link.LinkEndsAt,
            state == AnalysisBeaconLinkState.Complete ? checked(start + profile.ScanDuration) : null,
            paused ? start : null,
            link.RewardClosesAt - RewardAccess
        );
    }

    void IAnalysisBeacons.Advance()
    {
        if (!AnalysisEnabled)
        {
            return;
        }
        var economy = Live.Economy;
        long now = Now;
        var runs = economy.Inspect(world =>
            world
                .Set<SavedRogueAnalysis>()
                .Where(row => row.LinkEndsAt <= now || row.RewardClosesAt != null)
                .Select(row => new
                {
                    row.BeaconId,
                    row.PilotId,
                    row.ShipId,
                    row.SystemId,
                    row.DroneId,
                })
                .ToArray()
        );
        if (runs.Length == 0)
        {
            return;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        foreach (var run in runs)
        {
            using var world = economy.Begin(
                new(
                    systems: [run.SystemId],
                    pilots: [run.PilotId],
                    ships: [run.ShipId],
                    resources: run.DroneId is long npc ? [new(SharedSimulationResource.Npc, npc)] : []
                )
            );
            if (world.Set<SavedRogueAnalysis>().Find(run.BeaconId) is not { } link)
            {
                continue;
            }
            var drone = link.DroneId is long droneId ? world.Set<WorldNpc>().Find(droneId) : null;
            if (world.Set<SavedCynoDeployable>().Find(link.BeaconId) is not { } beacon)
            {
                if (drone is { RetiredAt: null, DestroyedAt: null })
                {
                    drone.RetiredAt = now;
                }
                AbandonAnalysisReward(world, link);
                world.Remove(link);
                world.Commit();
                continue;
            }
            if (link.RewardClosesAt is long closes)
            {
                if (closes <= now)
                {
                    AbandonAnalysisReward(world, link);
                    world.Remove(beacon);
                    world.Remove(link);
                    world.Commit();
                }
                continue;
            }
            if (link.DroneId is null)
            {
                if (
                    beacon.ExpiresAt <= now
                    || world.Set<ShipLoss>().Find(link.ShipId) is not null
                    || world.Pilots.Find(link.PilotId) is not { ActiveShipId: var active }
                    || active != link.ShipId
                    || world.Positions.Find(link.ShipId)?.SystemId != link.SystemId
                )
                {
                    world.Remove(beacon);
                    world.Remove(link);
                }
                else
                {
                    link.DroneId = SpawnAnalysisDrone(world, catalog, beacon, now);
                }
                world.Commit();
                continue;
            }
            var profile = catalog.Definition(s_analysisProfile, beacon.TypeId);
            long? started = link.ScanStartedAt ?? drone?.DestroyedAt;
            long? completedAt = started + profile.ScanDuration;
            if (beacon.ExpiresAt <= now && (completedAt is null || completedAt > beacon.ExpiresAt))
            {
                if (drone is { RetiredAt: null, DestroyedAt: null })
                {
                    drone.RetiredAt = now;
                }
                world.Remove(beacon);
                world.Remove(link);
                world.Commit();
                continue;
            }
            if (started is not long scanStarted || world.Pilots.Find(link.PilotId) is not { } recipient)
            {
                continue;
            }
            if (completedAt > now)
            {
                if (link.ScanStartedAt is null)
                {
                    link.ScanStartedAt = scanStarted;
                    world.Commit();
                }
                continue;
            }
            link.ScanStartedAt = scanStarted;
            long expires = checked(completedAt!.Value + RewardAccess);
            long containerExpiresAt = checked(expires + TimeSpan.TicksPerHour);
            if (containerExpiresAt <= now)
            {
                world.Remove(beacon);
                world.Remove(link);
                world.Commit();
                continue;
            }
            var container = JetcanStore.Create(
                world,
                recipient,
                link.SystemId,
                MobilePosition(beacon) + new SpacePosition(400, 0, 0),
                containerExpiresAt,
                abandoned: expires <= now
            );
            container.ShipId = link.ShipId;
            world.Add(
                new OwnedItem
                {
                    Id = InventoryPersistence.NextId(world),
                    OwnerId = recipient.Id,
                    LocationId = container.Id,
                    FlagId = (int)InventoryFlag.Cargo,
                    TypeId = RogueDroneInfestationData,
                    Quantity = AnalysisDataReward,
                }
            );
            if (expires <= now)
            {
                world.Remove(beacon);
                world.Remove(link);
            }
            else
            {
                link.RewardClosesAt = expires;
                link.RewardContainerId = container.Id;
            }
            world.Commit();
        }
    }

    private static void AbandonAnalysisReward(WorldAction world, SavedRogueAnalysis link)
    {
        if (link.RewardContainerId is long id && world.Set<SavedJetcan>().Find(id) is { } remainder)
        {
            remainder.Abandoned = true;
        }
    }

    private static long SpawnAnalysisDrone(WorldAction world, CatalogDbContext catalog, SavedCynoDeployable beacon, long now)
    {
        var profile = s_analysisNpcs.Read(catalog, AlvusQueen);
        var point = MobilePosition(beacon) + new SpacePosition(28_000, 4_000, 0);
        return world
            .Add(
                new WorldNpc
                {
                    SystemId = beacon.SystemId,
                    TypeId = AlvusQueen,
                    Role = NpcRole.Pirate,
                    AnchorKind = NpcAnchorKind.RogueAnalysis,
                    EncounterId = beacon.Id,
                    CorporationId = RogueDroneCorporation,
                    FactionId = RogueDroneFaction,
                    AcquisitionRange = 65_000,
                    X = point.X,
                    Y = point.Y,
                    Z = point.Z,
                    HomeX = point.X,
                    HomeY = point.Y,
                    HomeZ = point.Z,
                    ShieldCharge = profile.Attributes.GetValueOrDefault(DogmaAttributeId.ShieldCapacity),
                    UpdatedAt = now,
                    MotionAt = now,
                    ExpiresAt = beacon.ExpiresAt,
                }
            )
            .Entity.Id;
    }

    private static AnalysisProfile LoadAnalysisProfile(CatalogDbContext catalog, int typeId)
    {
        var components = catalog.Require(CatalogData.Client.Spacecomponentsbytype, (long)typeId);
        long Integer(string component, string key) =>
            components.GetValueOrDefault(component)?.GetValueOrDefault(key) is ClientSpacecomponentsbytypeValueValueChoiceLong entry
                ? entry.Value
                : -1;
        double Cost(string key) =>
            components.GetValueOrDefault("linkWithShip")?.GetValueOrDefault(key) switch
            {
                ClientSpacecomponentsbytypeValueValueChoiceDouble entry => entry.Value,
                ClientSpacecomponentsbytypeValueValueChoiceLong entry => entry.Value,
                _ => 0,
            };
        long duration = Integer("hostileBaiter", "rewardWaitDuration");
        long seconds = Integer("linkWithShip", "linkDuration");
        long after = Integer("linkWithShip", "dbuffPostLinkDuration");
        long range = Integer("linkWithShip", "maxLinkRange");
        long list = Integer("linkWithShip", "linkableShipTypeListID");
        double energy = Cost("characterEnergyCost");
        double interference = Cost("solarsystemInterferenceCost");
        if (
            duration <= 0
            || seconds <= 0
            || after < 0
            || range <= 0
            || list <= 0
            || !double.IsFinite(energy)
            || energy <= 0
            || !double.IsFinite(interference)
            || interference <= 0
        )
        {
            throw new InvalidDataException("The mounted analysis beacon has invalid link requirements.");
        }
        return new(
            checked(seconds * TimeSpan.TicksPerSecond),
            checked(after * TimeSpan.TicksPerSecond),
            checked(duration * TimeSpan.TicksPerSecond),
            range,
            energy,
            interference,
            CatalogTypeLists.Read(catalog, list)
        );
    }
}
