using Eden.Data.Catalog;
using Eden.Data.World.Capsuleers;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Docking;
using Eden.Data.World.Drones;
using Eden.Data.World.Flight;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Combat.Npcs;
using Eden.World.Docking;
using Eden.World.Fittings;
using Eden.World.Flight;
using Eden.World.Propulsion;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Structures;

namespace Eden.World.Exploration;

internal static class CombatProbeContacts
{
    // Build 3662168 probescanning/const.py uses these inventory groups in the native filters.
    private enum StructureGroup
    {
        IndustrialArray = 1404,
        DrillingPlatform = 1406,
        JumpBridge = 1408,
        Citadel = 1657,
        ForwardOperatingBase = 1924,
        CynoJammer = 2016,
        CynoBeacon = 2017,
        MoonDrill = 4744,
    }

    private enum NpcGroup
    {
        Boss = 1530,
        MiningFrigate = 1764,
        MiningBarge = 1765,
        MiningExhumer = 1766,
        MiningHauler = 1767,
        Frigate = 1803,
        Cruiser = 1813,
        Battleship = 1814,
        Titan = 1878,
        ForceAuxiliary = 1879,
        Dreadnought = 1880,
        Invasion = 4028,
        AmarrInvasion = 4034,
        CaldariInvasion = 4035,
        GallenteInvasion = 4036,
        MinmatarInvasion = 4037,
        Capsule = 4053,
        InsurgencyPirate = 4637,
        InsurgencyEnforcer = 4638,
        Vanguard = 4909,
        IndustrialCommandShip = 4917,
        RoamingYuleLads = 4949,
        FabricatorFrigate = 5032,
        FabricatorDestroyer = 5122,
        FabricatorCruiser = 5123,
        FabricatorBattlecruiser = 5124,
        FabricatorBattleship = 5125,
        FabricatorDreadnought = 5154,
    }

    private const int CynoInhibitorGroup = 1249;
    private const int DeployableCynoGeneratorGroup = 4093;

    internal static IEnumerable<CombatProbeContact> Read(
        WorldAction world,
        CatalogDbContext catalog,
        int system,
        long ownShipId,
        long now,
        Func<SpacePosition, bool> inRange
    )
    {
        // Completion already owns the scanner's system. Read its current simulation motion before using saved positions.
        var live = LiveWorld.Find(world.WorldPath);
        var combat = live?.Combat;
        bool ownsSystem = live?.CurrentSystem == system;
        foreach (
            var ship in world
                .Filter<FlightPosition>(row => row.SystemId == system)
                .Concat(world.Filter<FlightPosition>(row => row.SystemId == null))
        )
        {
            if (
                ship.ShipId == ownShipId
                || world.Ships.Find(ship.ShipId) is not { StoredInId: null } hull
                || ship.SystemId is null && catalog.RequireStation(hull.StationId).SolarSystemId != system
                || world.Pilots.Find(hull.OwnerId) is not { } pilot
                || pilot.ActiveShipId != hull.Id
                || world.Set<SavedCapsuleerSuspension>().Find(pilot.Id) is not null
                || world.Set<ShipLoss>().Find(hull.Id) is not null
                || ShipType(catalog, hull.TypeId) is not { } type
            )
            {
                continue;
            }
            var position = Current(ship.ShipId, new(ship.X, ship.Y, ship.Z));
            if (
                !inRange(position)
                || PilotSpatialModuleStore.ReadStatus(world, catalog, hull.Id).Cloaked(now)
                || world.Set<SavedLogoff>().Find(pilot.Id) is { } logoff
                    && logoff.ShipId == hull.Id
                    && (combat?.DroneLogoffDeadline(pilot.Id, logoff.ExpiresAt) ?? logoff.ExpiresAt) <= now
            )
            {
                continue;
            }
            var attributes = PilotFittingStore.ShipAttributes(world, catalog, pilot, incursionTime: now);
            yield return Contact(hull.Id, type, CombatProbeGroup.Ship, position, attributes);
        }

        foreach (var anchor in VacantShipMotion.ReadSystem(world, catalog, system))
        {
            var hull = anchor.Contact;
            var position = anchor.PositionAt(now);
            if (
                inRange(position)
                && world.Set<ShipLoss>().Find(hull.Id) is null
                && world.Set<SavedCapsuleerSuspension>().Find(hull.OwnerId) is null
                && ShipType(catalog, hull.TypeId) is { } type
            )
            {
                yield return Contact(hull.Id, type, CombatProbeGroup.Ship, position, catalog.FittingAttributes(hull.TypeId));
            }
        }

        foreach (var drone in world.Filter<WorldDrone>(row => row.SystemId == system))
        {
            var position = Current(drone.ItemId, new(drone.X, drone.Y, drone.Z));
            if (
                inRange(position)
                && world.Set<SavedCapsuleerSuspension>().Find(drone.PilotId) is null
                && world.Set<OwnedItem>().Find(drone.ItemId) is { } item
                && item.LocationId == system
                && catalog.FittingType(item.TypeId) is { } type
                && type.CategoryId is (int)InventoryCategory.Drone or (int)InventoryCategory.Fighter
            )
            {
                var group = type.CategoryId == (int)InventoryCategory.Fighter ? CombatProbeGroup.Fighter : CombatProbeGroup.Drone;
                yield return Contact(drone.ItemId, type, group, position, catalog.FittingAttributes(item.TypeId));
            }
        }

        foreach (var structure in world.Filter<SavedStructure>(row => row.SystemId == system))
        {
            var position = StructureCombatTargets.Position(structure);
            if (
                inRange(position)
                && structure.State is not (StructureState.Unknown or StructureState.Unanchored or StructureState.Destroyed)
                && (structure.UnanchorAt is null || structure.UnanchorAt > now)
                && catalog.FittingType(structure.TypeId) is { CategoryId: (int)InventoryCategory.Structure } type
                && Enum.IsDefined((StructureGroup)type.GroupId)
            )
            {
                yield return Contact(structure.Id, type, CombatProbeGroup.Structure, position, catalog.FittingAttributes(structure.TypeId));
            }
        }

        foreach (var npc in world.Filter<WorldNpc>(row => row.SystemId == system && row.DestroyedAt == null && row.RetiredAt == null))
        {
            // Direct coordinate warps must not skip the acceleration gates or private entry to a pocket.
            if (
                npc.AnchorKind
                    is not (
                        NpcAnchorKind.Belt
                        or NpcAnchorKind.Gate
                        or NpcAnchorKind.Station
                        or NpcAnchorKind.CloneSoldierBelt
                        or NpcAnchorKind.IncursionBelt
                        or NpcAnchorKind.IncursionCamp
                    )
                || npc.Navigation == NpcNavigationState.Warping
                || npc.ExpiresAt is long expiry && expiry <= now
            )
            {
                continue;
            }
            var position = Current(npc.Id, NpcMotion.Position(npc));
            if (inRange(position) && catalog.FittingType(npc.TypeId) is { } type && Enum.IsDefined((NpcGroup)type.GroupId))
            {
                var attributes = PlayerEwarStore.NpcAttributes(world, npc.Id, catalog.FittingAttributes(npc.TypeId));
                yield return Contact(npc.Id, type, CombatProbeGroup.Npc, position, attributes);
            }
        }

        foreach (var deployable in world.Filter<SavedCynoDeployable>(row => row.SystemId == system && row.ExpiresAt > now))
        {
            var position = PilotCapitalTravelStore.MobilePosition(deployable);
            if (
                inRange(position)
                && catalog.FittingType(deployable.TypeId) is { GroupId: CynoInhibitorGroup or DeployableCynoGeneratorGroup } type
            )
            {
                yield return Contact(
                    deployable.Id,
                    type,
                    CombatProbeGroup.Deployable,
                    position,
                    catalog.FittingAttributes(deployable.TypeId)
                );
            }
        }

        foreach (var trace in PilotTravelFilamentStore.ScanTraces(world, catalog, system, now))
        {
            if (inRange(trace.Position) && catalog.FittingType(trace.TypeId) is { } type)
            {
                yield return Contact(
                    trace.Id,
                    type,
                    CombatProbeGroup.FilamentTrace,
                    trace.Position,
                    catalog.FittingAttributes(trace.TypeId)
                );
            }
        }

        SpacePosition Current(long id, SpacePosition saved) =>
            (ownsSystem ? combat?.DirectionalPosition(id) : null) ?? live?.PublishedPosition(system, id) ?? saved;
    }

    private static CatalogItemDefinition? ShipType(CatalogDbContext catalog, int typeId) =>
        catalog.FittingType(typeId) is { CategoryId: (int)InventoryCategory.Ship } type
        && type.GroupId != (int)HullClass.Unclassified
        && Enum.IsDefined((HullClass)type.GroupId)
            ? type
            : null;

    private static CombatProbeContact Contact(
        long itemId,
        CatalogItemDefinition type,
        CombatProbeGroup group,
        SpacePosition position,
        IReadOnlyDictionary<DogmaAttributeId, double> attributes
    )
    {
        double radius = attributes.GetValueOrDefault(DogmaAttributeId.SignatureRadius, type.Radius ?? 1);
        double sensor = Math.Max(
            Math.Max(
                attributes.GetValueOrDefault(DogmaAttributeId.GravimetricStrength),
                attributes.GetValueOrDefault(DogmaAttributeId.LadarStrength)
            ),
            Math.Max(
                attributes.GetValueOrDefault(DogmaAttributeId.MagnetometricStrength),
                attributes.GetValueOrDefault(DogmaAttributeId.RadarStrength)
            )
        );
        return new(itemId, type.Id, type.GroupId, group, position, Math.Max(1, radius), Math.Max(1, sensor));
    }
}
