using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Alliances;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Fittings;
using Eden.World.Flight;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;

namespace Eden.World.Structures;

[Injectable(InjectionType.Singleton)]
internal sealed partial class StarbaseTowerStore(
    WorldDatabase database,
    TimeProvider clock,
    StarbaseOptions options,
    IAllianceMembership alliances,
    IPilotEntosis entosis,
    ICapacitorEvents capacitorEvents
) : IStarbaseTowers, IStarbaseShields
{
    // Build 3662168 dogma/const.pyj and the installed tower dogma effects.
    private const DogmaEffect AnchorDrop = (DogmaEffect)1022;
    private const DogmaEffect AnchorLift = (DogmaEffect)1023;
    private const DogmaAttributeId UnanchoringDelay = (DogmaAttributeId)676;
    private const DogmaAttributeId MoonAnchorDistance = (DogmaAttributeId)711;
    private const DogmaAttributeId MaximumSecurity = (DogmaAttributeId)1032;
    private const DogmaAttributeId MinimumSecurity = (DogmaAttributeId)1946;
    private const DogmaAttributeId RequiredSovereigntyLevel = (DogmaAttributeId)1185;
    private const DogmaAttributeId RequiredHubUpgrade = (DogmaAttributeId)1595;

    private sealed record TowerProfile(float Radius, long AnchorDelay, long UnanchorDelay, double MoonRange);

    private readonly record struct ActivePilot(Pilot Pilot, int System, SpacePosition Position, double ShipRadius);

    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public bool Enabled => options.Enabled && LiveWorld.Find(database.Path) is not null;

    public bool OwnsId(long id, bool includeAttached = false) =>
        Enabled
        && WorldActionScope.Inspect(
            database,
            world =>
                world.Set<SavedStarbaseTower>().Find(id) is not null
                || includeAttached
                    && (
                        world.Set<SavedStarbaseBattery>().Find(id) is not null
                        || world.Set<SavedStarbaseSilo>().Find(id) is not null
                        || world.Set<SavedStarbaseAssembly>().Find(id) is { RetiredAt: null }
                    )
        );

    public IReadOnlyList<StarbaseTowerLocation> ReadCorporation(long pilotId) =>
        Enabled
            ? WorldActionScope.Inspect<IReadOnlyList<StarbaseTowerLocation>>(
                database,
                world =>
                {
                    int corporation = world.Pilots.Find(pilotId)?.CorporationId ?? 0;
                    long now = Now;
                    return world
                        .Filter<SavedStarbaseTower>(tower =>
                            tower.CorporationId == corporation && (tower.State != StarbasePositionState.Unanchored || tower.EndsAt > now)
                        )
                        .OrderBy(tower => tower.Id)
                        .Select(tower => new StarbaseTowerLocation(tower.TypeId, tower.Id, tower.SystemId))
                        .ToArray();
                }
            )
            : [];

    public StarbaseTowerLaunch? TryLaunch(long pilotId, long shipId, long itemId, long corporation, SpacePosition heading)
    {
        if (!Enabled)
        {
            return null;
        }
        AdvanceFuel();
        using var action = new WorldActionScope(database, new(pilots: [pilotId], ships: [shipId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var item = world.Set<OwnedItem>().Find(itemId);
        if (
            item is null
            || item.OwnerId != pilotId
            || item.LocationId != shipId
            || catalog.FittingType(item.TypeId) is not { CategoryId: (int)InventoryCategory.Starbase, GroupId: var group }
            || group != StarbaseTowerRules.TowerGroup
                && (group, item.TypeId)
                    is not (

                        (StarbaseBatteryRules.Group, StarbaseBatteryRules.Type)
                        or
                        (StarbaseSiloRules.Group, StarbaseSiloRules.Type)
                        or
                        (StarbaseAssemblyRules.Group, StarbaseAssemblyRules.AmmunitionArray)
                    )
        )
        {
            return null;
        }
        var pilot = Active(world, catalog, pilotId, shipId);
        if (
            corporation != pilot.Pilot.CorporationId
            || item is not { Quantity: > 0, Online: false }
            || !StructureRules.IsDeploymentHold(item.FlagId)
            || !double.IsFinite(heading.Length)
        )
        {
            throw new InvalidDataException("Launch the starbase structure for your corporation from your active ship's cargo.");
        }
        RequireAuthority(world, pilot.Pilot, (int)corporation);
        RequireSystem(catalog, pilot.System, item.TypeId, group);
        PilotSkillReader.CheckRequirements(world, catalog, pilotId, item.TypeId);
        long now = Now;
        RequireDeploymentShip(world, catalog, pilot, now);
        if (group == StarbaseBatteryRules.Group)
        {
            var deployed = LaunchBattery(world, catalog, pilot, item, heading, now);
            action.Commit();
            return deployed;
        }
        if (group == StarbaseSiloRules.Group)
        {
            var deployed = LaunchSilo(world, catalog, pilot, item, heading, now);
            action.Commit();
            return deployed;
        }
        if (group == StarbaseAssemblyRules.Group)
        {
            var deployed = LaunchAssembly(world, catalog, pilot, item, heading, now);
            action.Commit();
            return deployed;
        }
        var profile = Profile(catalog, item.TypeId);
        var position = SpaceBoardingRules.LaunchPosition(pilot.Position, pilot.ShipRadius + profile.Radius, heading);
        var tower = new SavedStarbaseTower
        {
            Id = world.NextItemId(),
            TypeId = item.TypeId,
            CorporationId = (int)corporation,
            SystemId = pilot.System,
            X = position.X,
            Y = position.Y,
            Z = position.Z,
        };
        world.Add(tower);
        var cargo = PilotCapitalTravelStore.SpendFuel(world, catalog, [item], 1).Single();
        action.Commit();
        return new(tower.Id, cargo);
    }

    public int ReadMoon(long pilotId, long shipId, long towerId)
    {
        RequireEnabled();
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                var tower = NearbyTower(
                    world,
                    catalog,
                    Active(world, catalog, pilotId, shipId),
                    towerId,
                    StarbaseTowerRules.InteractionRange
                );
                return tower.MoonId is int moon && (tower.State != StarbasePositionState.Unanchored || tower.EndsAt > Now)
                    ? moon
                    : throw new InvalidDataException("Anchor this control tower at a moon before viewing it.");
            }
        );
    }

    public void SetAnchoring(long pilotId, long shipId, long towerId, bool anchor, SpacePosition? requestedPosition = null)
    {
        RequireEnabled();
        if (anchor)
        {
            AdvanceFuel();
        }
        using var action = new WorldActionScope(database, new(pilots: [pilotId], ships: [shipId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = Active(world, catalog, pilotId, shipId);
        long now = Now;
        if (world.Set<SavedStarbaseBattery>().Find(towerId) is { } battery)
        {
            SetBatteryAnchoring(world, catalog, pilot, battery, anchor, requestedPosition, now);
            action.Commit();
            return;
        }
        if (world.Set<SavedStarbaseSilo>().Find(towerId) is { } silo)
        {
            SetSiloAnchoring(world, catalog, pilot, silo, anchor, requestedPosition, now);
            action.Commit();
            return;
        }
        if (world.Set<SavedStarbaseAssembly>().Find(towerId) is { RetiredAt: null } array)
        {
            SetAssemblyAnchoring(world, catalog, pilot, array, anchor, requestedPosition, now);
            action.Commit();
            return;
        }
        var tower = NearbyTower(world, catalog, pilot, towerId, StarbaseTowerRules.InteractionRange, requireCorporation: false);
        var permissions = AccessPolicy(world, tower.Id);
        RequireTowerOperation(world, pilot, tower, anchor ? permissions.Anchor : permissions.Unanchor);
        if (tower.State is StarbasePositionState.Onlining or StarbasePositionState.Online)
        {
            throw new InvalidDataException("Take the tower offline before changing its anchoring state.");
        }
        var destination = anchor ? StarbasePositionState.Anchored : StarbasePositionState.Unanchored;
        if (tower.State == destination)
        {
            return;
        }
        if (tower.EndsAt > now)
        {
            throw new InvalidDataException("Wait for the current control tower transition to finish.");
        }
        if (!anchor && world.ContainedInventoryIds(towerId).Count > 0)
        {
            throw new InvalidDataException("Empty both tower fuel bays before unanchoring.");
        }
        if (!anchor && world.Filter<SavedStarbaseBattery>(row => row.TowerId == towerId).Any())
        {
            throw new InvalidDataException("Recover the control tower's batteries before unanchoring it.");
        }
        if (!anchor && world.Filter<SavedStarbaseSilo>(row => row.TowerId == towerId).Any())
        {
            throw new InvalidDataException("Recover the control tower's silos before unanchoring it.");
        }
        if (!anchor && world.Filter<SavedStarbaseAssembly>(row => row.TowerId == towerId && row.RetiredAt == null).Any())
        {
            throw new InvalidDataException("Recover the control tower's assembly arrays before unanchoring it.");
        }
        if (PilotSkillReader.OperationalLevel(world, catalog, pilotId, CargoContainerAnchorRules.AnchoringSkill) < 1)
        {
            throw new InvalidDataException("Control tower anchoring requires Anchoring level I.");
        }
        var profile = Profile(catalog, tower.TypeId);
        if (anchor)
        {
            if (requestedPosition is not { } requested || !double.IsFinite(requested.Length))
            {
                throw new InvalidDataException("Choose a finite position for anchoring.");
            }
            RequireSystem(catalog, tower.SystemId, tower.TypeId);
            PilotSkillReader.CheckRequirements(world, catalog, pilotId, tower.TypeId);
            Anchor(world, catalog, tower, profile, now);
        }
        tower.State = destination;
        tower.StartedAt = now;
        tower.EndsAt = checked(now + (anchor ? profile.AnchorDelay : profile.UnanchorDelay));
        action.Commit();
    }

    public IReadOnlyList<InventoryChange> Scoop(long pilotId, long shipId, long towerId)
    {
        RequireEnabled();
        using var action = new WorldActionScope(database, new(pilots: [pilotId], ships: [shipId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = Active(world, catalog, pilotId, shipId);
        long now = Now;
        if (world.Set<SavedStarbaseBattery>().Find(towerId) is { } battery)
        {
            var cargo = ScoopBattery(world, catalog, pilot, battery, now);
            action.Commit();
            return [cargo];
        }
        if (world.Set<SavedStarbaseSilo>().Find(towerId) is { } silo)
        {
            var cargo = ScoopSilo(world, catalog, pilot, silo, now);
            action.Commit();
            return [cargo];
        }
        if (world.Set<SavedStarbaseAssembly>().Find(towerId) is { RetiredAt: null } array)
        {
            var cargo = ScoopAssembly(world, catalog, pilot, array, now);
            action.Commit();
            return [cargo];
        }
        var tower = NearbyTower(world, catalog, pilot, towerId, StarbaseTowerRules.ScoopRange);
        RequireAuthority(world, pilot.Pilot, tower.CorporationId);
        if (tower.State != StarbasePositionState.Unanchored || tower.EndsAt > now)
        {
            throw new InvalidDataException("Wait until the tower is fully unanchored before scooping it.");
        }
        var inventory = ReturnStarbaseItem(world, catalog, pilot, towerId, tower.TypeId);
        if (world.Set<SavedStarbaseForceField>().Find(tower.Id) is { } field)
        {
            world.Remove(field);
        }
        if (world.Set<SavedStarbasePermissions>().Find(tower.Id) is { } permissions)
        {
            world.Remove(permissions);
        }
        if (world.Set<SavedStarbaseSentrySettings>().Find(tower.Id) is { } sentries)
        {
            world.Remove(sentries);
        }
        world.Remove(tower);
        action.Commit();
        return [inventory];
    }

    private static InventoryChange ReturnStarbaseItem(
        WorldAction world,
        CatalogDbContext catalog,
        ActivePilot pilot,
        long id,
        int typeId,
        double? volumeOverride = null
    )
    {
        int flag = (int)InventoryFlag.Cargo;
        long pilotId = pilot.Pilot.Id;
        long shipId = pilot.Pilot.ActiveShip.Id;
        var packaged = new OwnedItem
        {
            Id = id,
            OwnerId = pilotId,
            TypeId = typeId,
            LocationId = shipId,
            FlagId = flag,
            Quantity = 1,
            VolumeOverride = volumeOverride,
        };
        var inventory = PilotInventoryStore.Read(catalog, packaged);
        double capacity = PilotInventoryStore.HoldCapacity(world, catalog, pilotId, shipId, flag);
        double used = InventoryPersistence.UsedVolume(world, catalog, pilotId, shipId, flag);
        ItemSpawnRules.CheckCapacity(inventory.Volume, 1, used, capacity);
        world.Add(packaged);
        return new(inventory, null);
    }

    internal static (StaticSpaceObject[] Towers, long Deadline) Contacts(WorldAction world, CatalogDbContext catalog, int system, long now)
    {
        var rows = world.Filter<SavedStarbaseTower>(tower => tower.SystemId == system).OrderBy(tower => tower.Id).ToArray();
        List<StaticSpaceObject> contacts = new(rows.Length);
        foreach (var tower in rows)
        {
            var type = catalog.RequireItem(tower.TypeId);
            var field = ForceField(world, catalog, tower);
            bool transitioning = tower.EndsAt > now;
            bool anchored = tower.State != StarbasePositionState.Unanchored;
            long delay =
                transitioning && tower.StartedAt is long started && tower.EndsAt is long end
                    ? (end - started) / TimeSpan.TicksPerMillisecond
                    : 0;
            contacts.Add(
                new(
                    tower.Id,
                    tower.TypeId,
                    StarbaseTowerRules.TowerGroup,
                    (int)InventoryCategory.Starbase,
                    tower.CorporationId,
                    Position(tower),
                    (float)(type.Radius ?? 0)
                )
                {
                    Name = type.Name,
                    Solid = anchored || transitioning,
                    StarbaseTower = new(
                        tower.State,
                        transitioning ? tower.StartedAt : null,
                        delay,
                        type.Mass is > 0 and double mass ? mass : 1,
                        field?.Id
                    ),
                }
            );
            if (field is not null)
            {
                contacts.Add(field);
            }
        }
        long next = rows.Select(tower => tower.EndsAt).OfType<long>().Where(end => end > now).DefaultIfEmpty(long.MaxValue).Min();
        AddBatteryContacts(world, catalog, system, now, contacts, ref next);
        AddSiloContacts(world, catalog, system, now, contacts, ref next);
        AddAssemblyContacts(world, catalog, system, now, contacts, ref next);
        return (contacts.ToArray(), next);
    }

    private static ActivePilot Active(WorldAction world, CatalogDbContext catalog, long pilotId, long shipId)
    {
        if (
            world.Pilots.Find(pilotId) is not { } pilot
            || pilot.ActiveShip.Id != shipId
            || pilot.ActiveShip.OwnerId != pilotId
            || pilot.ActiveShip.StoredInId is not null
            || pilot.ActiveShip.Position is not { } position
        )
        {
            throw new InvalidDataException("Use your active ship in space for starbase operations.");
        }
        world.RequireUncloaked(shipId);
        return new(
            pilot,
            CrimewatchPersistence.System(catalog, pilot.ActiveShip),
            new(position.X, position.Y, position.Z),
            catalog.RequireItem(pilot.ActiveShip.TypeId).Radius ?? 0
        );
    }

    private static SavedStarbaseTower NearbyTower(
        WorldAction world,
        CatalogDbContext catalog,
        ActivePilot pilot,
        long id,
        double range,
        bool requireCorporation = true
    )
    {
        if (
            world.Set<SavedStarbaseTower>().Find(id) is not { } tower
            || tower.SystemId != pilot.System
            || requireCorporation && tower.CorporationId != pilot.Pilot.CorporationId
            || Position(tower).DistanceTo(pilot.Position) > range + pilot.ShipRadius + (catalog.RequireItem(tower.TypeId).Radius ?? 0)
        )
        {
            throw new InvalidDataException(
                requireCorporation ? "Approach a control tower owned by your corporation." : "Approach the control tower."
            );
        }
        return tower;
    }

    private static void RequireAuthority(WorldAction world, Pilot pilot, int corporation)
    {
        if (
            world.Set<SavedCorporation>().Find(corporation) is not { } owner
            || !CorporationRoleStore.Effective(world, pilot.Id, owner).Roles.Has(CorporationRole.StarbaseConfig)
        )
        {
            throw new InvalidDataException("Your corporation must grant you starbase configuration access.");
        }
    }

    private void RequireEnabled()
    {
        if (!Enabled)
        {
            throw new InvalidDataException("Legacy control tower operations are disabled on this host.");
        }
    }

    private static void RequireSystem(CatalogDbContext catalog, int system, int type, int group = StarbaseTowerRules.TowerGroup)
    {
        var content = catalog.Read(CatalogData.Client.Solarsystemcontent, (long)system);
        var attributes = PilotFittingStore.ReadAttributes(catalog, type);
        if (
            AbyssalRules.IsSystem(system)
            || catalog.FindSystem(system)?.RegionId == HomeStationRules.PochvenRegion
            || catalog.SystemPolitics(system).Security is not double security
            || security >= CrimewatchRules.HighSecurity
            || security > attributes.GetValueOrDefault(MaximumSecurity, 1)
            || security < attributes.GetValueOrDefault(MinimumSecurity, -1)
            || attributes.GetValueOrDefault(RequiredSovereigntyLevel) > 0
            || attributes.GetValueOrDefault(RequiredHubUpgrade) > 0
            || content?.DisallowedAnchorCategories?.Contains((int)InventoryCategory.Starbase) == true
            || content?.DisallowedAnchorGroups?.Contains(group) == true
        )
        {
            throw new InvalidDataException("This control tower can only be deployed in an eligible low- or null-security system.");
        }
    }

    private static TowerProfile Profile(CatalogDbContext catalog, int id)
    {
        var type = catalog.RequireItem(id);
        var effects = FittingCatalog.Effects(catalog, id);
        var attributes = PilotFittingStore.ReadAttributes(catalog, id);
        double anchor = attributes.GetValueOrDefault(DogmaAttributeId.AnchoringDelay);
        double unanchor = attributes.GetValueOrDefault(UnanchoringDelay);
        double range = attributes.GetValueOrDefault(MoonAnchorDistance);
        if (
            catalog.Read(CatalogData.Client.Types, (long)id)?.Published != 1
            || !effects.Contains(AnchorDrop)
            || !effects.Contains(AnchorLift)
            || type.Radius is not > 0
            || anchor <= 0
            || unanchor <= 0
            || range <= 0
        )
        {
            throw new InvalidDataException("Choose a published control tower with catalog anchoring data.");
        }
        return new(
            (float)type.Radius.Value,
            checked((long)anchor * TimeSpan.TicksPerMillisecond),
            checked((long)unanchor * TimeSpan.TicksPerMillisecond),
            range
        );
    }

    private static SpacePosition Position(SavedStarbaseTower tower) => new(tower.X, tower.Y, tower.Z);

    private static void Anchor(WorldAction world, CatalogDbContext catalog, SavedStarbaseTower tower, TowerProfile profile, long now)
    {
        var position = Position(tower);
        var moon = SystemObjects
            .Geometry(catalog, tower.SystemId)
            .Where(body => body.GroupId == StarbaseTowerRules.MoonGroup)
            .Select(body => (Body: body, WarpIn: CelestialWarpPoint.Resolve(body, position)))
            .OrderBy(contact => contact.WarpIn.DistanceTo(position))
            .ThenBy(contact => contact.Body.Id)
            .FirstOrDefault();
        if (moon.Body is null || moon.WarpIn.DistanceTo(position) > profile.MoonRange)
        {
            throw new InvalidDataException("Launch the control tower near a moon's warp-in point.");
        }
        int moonId = checked((int)moon.Body.Id);
        if (
            world
                .Filter<SavedStarbaseTower>(row => row.SystemId == tower.SystemId && row.MoonId == moonId)
                .Any(row => row.Id != tower.Id && (row.State != StarbasePositionState.Unanchored || row.EndsAt > now))
        )
        {
            throw new InvalidDataException("A control tower already occupies this moon.");
        }
        var radial = (moon.WarpIn - moon.Body.Position).Unit;
        double distance = Math.Max(
            moon.WarpIn.DistanceTo(moon.Body.Position) - StarbaseTowerRules.MoonSnapOffset,
            moon.Body.Radius + profile.Radius + StarbaseTowerRules.MinimumClearance
        );
        var center = moon.Body.Position + radial * distance;
        tower.MoonId = moonId;
        tower.X = center.X;
        tower.Y = center.Y;
        tower.Z = center.Z;
    }
}
