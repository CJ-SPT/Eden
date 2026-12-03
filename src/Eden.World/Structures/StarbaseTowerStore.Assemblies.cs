using Eden.Data.World.Corporations;
using Eden.Data.World.Industry;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Fittings;
using Eden.World.Flight;
using Eden.World.Industry;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;

namespace Eden.World.Structures;

internal sealed partial class StarbaseTowerStore : IStarbaseAssemblies
{
    private const DogmaAttributeId AssemblyOperationalDistance = (DogmaAttributeId)715;
    private static readonly CatalogDefinition<AssemblyDeployment> s_assembly = new("starbase-assembly-deployment", ReadAssemblyDeployment);

    private sealed record AssemblyDeployment(
        float Radius,
        double Mass,
        double Volume,
        double Capacity,
        double Range,
        long Anchor,
        long Unanchor,
        long Online,
        double Cpu,
        double Power
    );

    public bool OwnsAssembly(long id) =>
        Enabled && WorldActionScope.Inspect(database, world => world.Set<SavedStarbaseAssembly>().Find(id) is { RetiredAt: null });

    public IReadOnlyDictionary<long, StarbaseAssemblyStatus> AssemblyFacilities(long pilotId, int systemId)
    {
        if (!Enabled)
        {
            return new Dictionary<long, StarbaseAssemblyStatus>();
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (catalog.FindSystem(systemId) is not { RegionId: var regionId })
        {
            return new Dictionary<long, StarbaseAssemblyStatus>();
        }
        long now = Now;
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                int corporationId = world.Pilots.Find(pilotId)?.CorporationId ?? 0;
                return world
                    .Filter<SavedStarbaseAssembly>(array => array.CorporationId == corporationId)
                    .AsEnumerable()
                    .Where(array => catalog.RequireSystem(array.SystemId).RegionId == regionId && AssemblyAnchored(array, now))
                    .ToDictionary(array => array.Id, array => new StarbaseAssemblyStatus(array.Tax, AssemblyOnline(world, array, now)));
            }
        );
    }

    public StarbaseAssemblyBay AssemblyBay(long pilotId, long shipId, long id)
    {
        RequireEnabled();
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                var pilot = ActualAttachedPilot(Active(world, catalog, pilotId, shipId));
                var array = AccessibleAssembly(world, catalog, pilot, id, Now);
                var profile = AssemblyProfile(catalog);
                var member = AssemblyMember(world, pilotId, array);
                RequireAssemblyDivision(member, array.Id, take: false);
                return new StarbaseAssemblyBay(
                    new(
                        array.Id,
                        StarbaseAssemblyRules.AmmunitionArray,
                        array.CorporationId,
                        array.SystemId,
                        (int)InventoryFlag.None,
                        1,
                        StarbaseAssemblyRules.Group,
                        (int)InventoryCategory.Starbase,
                        profile.Volume,
                        true
                    ),
                    profile.Capacity,
                    AssemblyContents(world, array).Select(item => PilotInventoryStore.Read(catalog, item)).ToArray()
                );
            }
        );
    }

    public IReadOnlyList<InventoryChange> MoveAssembly(long pilotId, long shipId, long id, long destinationId, InventoryMoveRequest request)
    {
        RequireEnabled();
        int division = CorporationStorageRules.FirstFlag;
        int cargo = (int)InventoryFlag.Cargo;
        bool withdraw = request.SourceId == id && destinationId == shipId && request.FlagId == cargo;
        bool deposit = request.SourceId == shipId && destinationId == id && request.FlagId == division;
        if (
            !withdraw && !deposit
            || request.ItemIds.Count is 0 or > 128
            || request.ItemIds.Distinct().Count() != request.ItemIds.Count
            || request.Quantity.HasValue && request.ItemIds.Count != 1
        )
        {
            throw new InvalidDataException("Move stock between the array's first corporation division and your ship's cargo.");
        }

        using var action = new WorldActionScope(database, new(pilots: [pilotId], ships: [shipId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = ActualAttachedPilot(Active(world, catalog, pilotId, shipId));
        long now = Now;
        var array = AccessibleAssembly(world, catalog, pilot, id, now);
        RequireDeploymentShip(world, catalog, pilot, now);
        RequireAssemblyDivision(AssemblyMember(world, pilotId, array), id, withdraw);
        long sourceOwner = withdraw ? array.CorporationId : pilotId;
        long destinationOwner = withdraw ? pilotId : array.CorporationId;
        int sourceFlag = withdraw ? division : cargo;
        var materials =
            ManufacturingCatalog.Recipes(catalog).GetValueOrDefault(StarbaseAssemblyRules.Blueprint)?.Materials
            ?? throw new InvalidDataException("The mounted ammunition recipe is unavailable.");
        double capacity = withdraw
            ? PilotInventoryStore.HoldCapacity(world, catalog, pilotId, shipId, cargo)
            : AssemblyProfile(catalog).Capacity;
        double used = withdraw
            ? InventoryPersistence.UsedVolume(world, catalog, pilotId, shipId, cargo)
            : AssemblyVolume(world, catalog, array);
        List<InventoryChange> changes = [];
        foreach (long itemId in request.ItemIds)
        {
            if (
                world.Set<OwnedItem>().Find(itemId) is not { Quantity: > 0, Online: false } item
                || item.OwnerId != sourceOwner
                || item.LocationId != request.SourceId
                || item.FlagId != sourceFlag
                || PilotIndustryStore.IsInstalled(world, itemId)
                || (
                    item.TypeId is not (StarbaseAssemblyRules.Blueprint or StarbaseAssemblyRules.Product)
                    && !materials.Any(material => material.TypeId == item.TypeId)
                )
            )
            {
                throw new InvalidDataException("Choose stock from the indicated hold that is not installed in a job.");
            }
            int quantity = request.Quantity ?? item.Quantity;
            if (quantity <= 0 || quantity > item.Quantity || item.Singleton && quantity != item.Quantity)
            {
                throw new InvalidDataException("Choose an available number of units.");
            }
            var before = PilotInventoryStore.Read(catalog, item);
            double volume = SiloVolume(before);
            ItemSpawnRules.CheckCapacity(volume, quantity, used, capacity);
            used += volume * quantity;
            MoveStarbaseStock(world, catalog, item, before, destinationId, request.FlagId, destinationOwner, quantity, changes);
        }
        action.Commit();
        return changes;
    }

    public void SetAssemblyTax(long pilotId, long shipId, long id, int corporationId, int rate)
    {
        RequireEnabled();
        if (rate is < 0 or > StarbaseAssemblyRules.MaximumTax)
        {
            throw new InvalidDataException("Choose a valid corporation industry tax rate.");
        }
        using var action = new WorldActionScope(database, new(pilots: [pilotId], ships: [shipId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = ActualAttachedPilot(Active(world, catalog, pilotId, shipId));
        var array = AccessibleAssembly(world, catalog, pilot, id, Now);
        if (array.CorporationId != corporationId || !AssemblyMember(world, pilotId, array).Member.Roles.Has(CorporationRole.StationManager))
        {
            throw new InvalidDataException("Your corporation must grant you Station Manager access to configure this facility.");
        }
        array.Tax = rate;
        action.Commit();
    }

    private StarbaseTowerLaunch LaunchAssembly(
        WorldAction world,
        CatalogDbContext catalog,
        ActivePilot pilot,
        OwnedItem item,
        SpacePosition heading,
        long now
    )
    {
        pilot = ActualAttachedPilot(pilot);
        var profile = AssemblyProfile(catalog);
        var point = SpaceBoardingRules.LaunchPosition(pilot.Position, pilot.ShipRadius + profile.Radius, heading);
        var tower =
            FindAttachmentTower(world, catalog, pilot, point, now)
            ?? throw new InvalidDataException("Launch the array near an online tower owned by your corporation.");
        if (item.Singleton)
        {
            throw new InvalidDataException("Use a packaged assembly array from your active cargo.");
        }
        var array = new SavedStarbaseAssembly
        {
            Id = world.NextItemId(),
            TowerId = tower.Id,
            CorporationId = tower.CorporationId,
            SystemId = pilot.System,
            X = point.X,
            Y = point.Y,
            Z = point.Z,
            VolumeOverride = item.VolumeOverride,
        };
        world.Add(array);
        return new(array.Id, PilotCapitalTravelStore.SpendFuel(world, catalog, [item], 1).Single());
    }

    private void SetAssemblyAnchoring(
        WorldAction world,
        CatalogDbContext catalog,
        ActivePilot pilot,
        SavedStarbaseAssembly array,
        bool anchor,
        SpacePosition? requested,
        long now
    )
    {
        pilot = ActualAttachedPilot(pilot);
        var profile = AssemblyProfile(catalog);
        var tower = RequireAssemblyTower(world, pilot, array, profile, StarbaseTowerRules.InteractionRange);
        var permissions = AccessPolicy(world, tower.Id);
        RequireTowerOperation(world, pilot, tower, anchor ? permissions.Anchor : permissions.Unanchor);
        RequireDeploymentShip(world, catalog, pilot, now);
        var destination = anchor ? StarbasePositionState.Anchored : StarbasePositionState.Unanchored;
        if (array.State == destination)
        {
            return;
        }
        if (
            array.EndsAt > now
            || array.State is StarbasePositionState.Online or StarbasePositionState.Onlining
            || !anchor && (world.ContainedInventoryIds(array.Id).Count != 0 || AssemblyJobs(world, array.Id).Any())
        )
        {
            throw new InvalidDataException("Take the array offline, finish or cancel its jobs, and empty its hangar before unanchoring.");
        }
        if (anchor)
        {
            PilotSkillReader.CheckRequirements(world, catalog, pilot.Pilot.Id, StarbaseAssemblyRules.AmmunitionArray);
            RequireSystem(catalog, array.SystemId, StarbaseAssemblyRules.AmmunitionArray, StarbaseAssemblyRules.Group);
            if (
                !TowerEnergized(tower, now)
                || requested is not { } point
                || !double.IsFinite(point.Length)
                || point.DistanceTo(pilot.Position) > StarbaseTowerRules.InteractionRange + pilot.ShipRadius + profile.Radius
                || point.DistanceTo(Position(tower)) + profile.Radius > ShieldProfile(catalog, tower.TypeId)
                || point.DistanceTo(Position(tower)) < profile.Radius + (catalog.RequireItem(tower.TypeId).Radius ?? 0)
                || OverlapsAssembly(world, catalog, array.SystemId, array.Id, point, profile.Radius, now)
                || OverlapsSilo(world, catalog, array.SystemId, array.Id, point, profile.Radius, now)
                || OverlapsBattery(world, catalog, array.SystemId, array.Id, point, profile.Radius, now)
            )
            {
                throw new InvalidDataException("Choose a free position inside the online tower's shield within anchoring range.");
            }
            (array.X, array.Y, array.Z) = (point.X, point.Y, point.Z);
        }
        array.State = destination;
        array.StartedAt = now;
        long deadline = checked(now + (anchor ? profile.Anchor : profile.Unanchor));
        array.EndsAt = deadline;
        if (anchor)
        {
            ScheduleAssemblyTransition(world, deadline);
        }
    }

    private InventoryChange ScoopAssembly(
        WorldAction world,
        CatalogDbContext catalog,
        ActivePilot pilot,
        SavedStarbaseAssembly array,
        long now
    )
    {
        pilot = ActualAttachedPilot(pilot);
        var tower = RequireAssemblyTower(world, pilot, array, AssemblyProfile(catalog), StarbaseTowerRules.ScoopRange);
        RequireAuthority(world, pilot.Pilot, tower.CorporationId);
        RequireDeploymentShip(world, catalog, pilot, now);
        if (
            array.State != StarbasePositionState.Unanchored
            || array.EndsAt > now
            || world.ContainedInventoryIds(array.Id).Count != 0
            || AssemblyJobs(world, array.Id).Any()
        )
        {
            throw new InvalidDataException("Empty and fully unanchor the assembly array before scooping it.");
        }
        var cargo = ReturnStarbaseItem(world, catalog, pilot, array.Id, StarbaseAssemblyRules.AmmunitionArray, array.VolumeOverride);
        if (world.Filter<IndustryJob>(job => job.StationId == array.Id).Any())
        {
            array.RetiredAt = now;
            array.StartedAt = array.EndsAt = null;
        }
        else
        {
            world.Remove(array);
        }
        return cargo;
    }

    private static SavedStarbaseAssembly AccessibleAssembly(
        WorldAction world,
        CatalogDbContext catalog,
        ActivePilot pilot,
        long id,
        long now
    )
    {
        if (world.Set<SavedStarbaseAssembly>().Find(id) is not { } array || !AssemblyAnchored(array, now))
        {
            throw new InvalidDataException("Access a fully anchored ammunition assembly array.");
        }
        var profile = AssemblyProfile(catalog);
        var tower = AssemblyTower(world, pilot, array);
        if (Position(tower).DistanceTo(pilot.Position) >= ShieldProfile(catalog, tower.TypeId))
        {
            RequireAssemblyApproach(pilot, array, profile, profile.Range);
        }
        return array;
    }

    internal static bool AssemblyAnchored(SavedStarbaseAssembly array, long now) =>
        array.RetiredAt is null
        && array.State != StarbasePositionState.Unanchored
        && !(array.State == StarbasePositionState.Anchored && array.EndsAt > now);

    internal static void RequireAssemblyIndustry(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        SavedStarbaseAssembly array,
        long now,
        bool requireOnline
    )
    {
        var pilot = world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Choose your pilot in space near the assembly array.");
        var active = Active(world, catalog, pilotId, pilot.ActiveShipId);
        _ = AccessibleAssembly(world, catalog, active, array.Id, now);
        var tower = AssemblyTower(world, active, array);
        if (tower.NextFuelAt <= now)
        {
            throw new InvalidDataException("Control tower fuel settlement is due. Retry the industry operation.");
        }
        if (requireOnline && !AssemblyOnline(world, array, now))
        {
            throw new InvalidDataException("The assembly array and its parent tower must be online to install jobs.");
        }
    }

    private static SavedStarbaseTower RequireAssemblyTower(
        WorldAction world,
        ActivePilot pilot,
        SavedStarbaseAssembly array,
        AssemblyDeployment profile,
        double range
    )
    {
        var tower = AssemblyTower(world, pilot, array);
        RequireAssemblyApproach(pilot, array, profile, range);
        return tower;
    }

    private static SavedStarbaseTower AssemblyTower(WorldAction world, ActivePilot pilot, SavedStarbaseAssembly array) =>
        array.SystemId == pilot.System
        && array.CorporationId == pilot.Pilot.CorporationId
        && world.Set<SavedStarbaseTower>().Find(array.TowerId) is { } tower
        && tower.SystemId == array.SystemId
        && tower.CorporationId == array.CorporationId
            ? tower
            : throw new InvalidDataException("Approach your corporation's attached array in your active ship.");

    private static void RequireAssemblyApproach(ActivePilot pilot, SavedStarbaseAssembly array, AssemblyDeployment profile, double range)
    {
        if (Position(array).DistanceTo(pilot.Position) > range + pilot.ShipRadius + profile.Radius)
        {
            throw new InvalidDataException("Approach the assembly array in your active ship.");
        }
    }

    internal static (SavedCorporation Corporation, CorporationMemberAccess Member) AssemblyMember(
        WorldAction world,
        long pilotId,
        SavedStarbaseAssembly array
    ) =>
        world.Pilots.Find(pilotId)?.CorporationId == array.CorporationId
        && world.Set<SavedCorporation>().Find(array.CorporationId) is { ClosedAt: null } corporation
            ? (corporation, CorporationRoleStore.Effective(world, pilotId, corporation))
            : throw new InvalidDataException("The assembly array belongs to another corporation.");

    internal static void RequireAssemblyDivision((SavedCorporation Corporation, CorporationMemberAccess Member) access, long id, bool take)
    {
        int flag = CorporationStorageRules.FirstFlag;
        bool allowed = take
            ? CorporationStorageRules.CanTake(access.Member, id, access.Corporation.StationId, flag)
            : CorporationStorageRules.CanQuery(access.Member, id, access.Corporation.StationId, flag);
        if (!allowed)
        {
            throw new InvalidDataException("Your corporation hangar division permissions do not allow this operation.");
        }
    }

    private static OwnedItem[] AssemblyContents(WorldAction world, SavedStarbaseAssembly array) =>
        world
            .Filter<OwnedItem>(item =>
                item.LocationId == array.Id && item.OwnerId == array.CorporationId && item.FlagId == CorporationStorageRules.FirstFlag
            )
            .OrderBy(item => item.Id)
            .ToArray();

    internal static double AssemblyVolume(WorldAction world, CatalogDbContext catalog, SavedStarbaseAssembly array) =>
        AssemblyContents(world, array).Sum(item => SiloVolume(PilotInventoryStore.Read(catalog, item)) * item.Quantity);

    internal static double AssemblyCapacity(CatalogDbContext catalog) => AssemblyProfile(catalog).Capacity;

    private static bool OverlapsAssembly(
        WorldAction world,
        CatalogDbContext catalog,
        int system,
        long except,
        SpacePosition point,
        double radius,
        long now
    ) =>
        world
            .Filter<SavedStarbaseAssembly>(row => row.SystemId == system)
            .AsEnumerable()
            .Any(row =>
                row.Id != except
                && row.RetiredAt is null
                && (row.State != StarbasePositionState.Unanchored || row.EndsAt > now)
                && Position(row).DistanceTo(point) < AssemblyProfile(catalog).Radius + radius
            );

    private static AssemblyDeployment AssemblyProfile(CatalogDbContext catalog) =>
        catalog.Definition(s_assembly, StarbaseAssemblyRules.AmmunitionArray);

    private static AssemblyDeployment ReadAssemblyDeployment(CatalogDbContext catalog, int typeId)
    {
        var type = catalog.RequireItem(typeId);
        var definition = catalog.Read(CatalogData.Client.Types, (long)typeId);
        var attributes = PilotFittingStore.ReadAttributes(catalog, typeId);
        var effects = FittingCatalog.Effects(catalog, typeId);
        var installation = catalog.Read(CatalogData.Sde.IndustryInstallationTypes, (long)typeId);
        var line = catalog.Read(CatalogData.Sde.IndustryAssemblyLines, (long)StarbaseAssemblyRules.AssemblyLine);
        if (
            definition is not { Published: 1, Volume: > 0 and double volume }
            || type.Capacity is not (> 0 and double capacity)
            || type.Radius is not (> 0 and double radius)
            || type.Mass is not (> 0 and double mass)
            || !effects.Contains(AnchorDrop)
            || !effects.Contains(AnchorLift)
            || !effects.Contains(TowerOnlineEffect)
            || installation?.AssemblyLines is not [{ AssemblyLineID: StarbaseAssemblyRules.AssemblyLine }]
            || line
                is not {
                    ActivityID: (long)IndustryActivity.Manufacturing,
                    BaseCostMultiplier: 1,
                    BaseMaterialMultiplier: 1,
                    BaseTimeMultiplier: 1
                }
            || line.DetailsPerCategory is not [{ CategoryID: (long)InventoryCategory.Charge, MaterialMultiplier: 1, TimeMultiplier: 1 }]
        )
        {
            throw new InvalidDataException("The mounted ammunition assembly array has no usable deployment data.");
        }
        return new(
            (float)radius,
            mass,
            volume,
            capacity,
            Positive(AssemblyOperationalDistance),
            Delay(DogmaAttributeId.AnchoringDelay),
            Delay(UnanchoringDelay),
            Delay(OnliningDelay),
            Positive(DogmaAttributeId.Cpu),
            Positive(DogmaAttributeId.Power)
        );

        double Positive(DogmaAttributeId id) =>
            attributes.GetValueOrDefault(id) is > 0 and var value && double.IsFinite(value)
                ? value
                : throw new InvalidDataException("The mounted ammunition assembly array has invalid dogma attributes.");
        long Delay(DogmaAttributeId id) => checked((long)Positive(id) * TimeSpan.TicksPerMillisecond);
    }

    private static SpacePosition Position(SavedStarbaseAssembly array) => new(array.X, array.Y, array.Z);
}
