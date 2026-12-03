using Eden.Data.Catalog;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Docking;
using Eden.World.Fittings;
using Eden.World.Flight;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;

namespace Eden.World.Structures;

internal sealed partial class StarbaseTowerStore : IStarbaseSilos
{
    // Build 3662168 dogma.const.attributeControlTowerSiloCapacityBonus.
    private const DogmaAttributeId ControlTowerSiloCapacityBonus = (DogmaAttributeId)757;
    private static readonly CatalogDefinition<SiloDeployment> s_silo = new("starbase-silo-deployment", ReadSiloDeployment);

    private sealed record SiloDeployment(float Radius, double Mass, long AnchorTicks, long UnanchorTicks, double Capacity, double Volume);

    public bool OwnsSilo(long id) =>
        Enabled && WorldActionScope.Inspect(database, world => world.Set<SavedStarbaseSilo>().Find(id) is not null);

    public double SiloCapacity(long pilotId, long shipId, long siloId)
    {
        RequireEnabled();
        using CatalogDbContext catalog = new(database.CatalogPath);
        return InspectSilo(
            shipId,
            world =>
            {
                var (_, tower) = AccessibleSilo(world, catalog, ActualAttachedPilot(Active(world, catalog, pilotId, shipId)), siloId, Now);
                return SiloCapacity(catalog, tower);
            }
        );
    }

    public StarbaseSiloBay SiloBay(long pilotId, long shipId, long siloId)
    {
        RequireEnabled();
        using CatalogDbContext catalog = new(database.CatalogPath);
        return InspectSilo(
            shipId,
            world =>
            {
                var (silo, tower) = AccessibleSilo(
                    world,
                    catalog,
                    ActualAttachedPilot(Active(world, catalog, pilotId, shipId)),
                    siloId,
                    Now
                );
                var profile = catalog.Definition(s_silo, StarbaseSiloRules.Type);
                var row = new InventoryItem(
                    silo.Id,
                    StarbaseSiloRules.Type,
                    silo.CorporationId,
                    silo.SystemId,
                    (int)InventoryFlag.None,
                    1,
                    StarbaseSiloRules.Group,
                    (int)InventoryCategory.Starbase,
                    profile.Volume,
                    true
                );
                var items = SiloContents(world, silo).Select(i => PilotInventoryStore.Read(catalog, i)).ToArray();
                return new StarbaseSiloBay(row, SiloCapacity(catalog, tower), items);
            }
        );
    }

    public IReadOnlyList<InventoryChange> MoveSilo(long pilotId, long shipId, long siloId, long destinationId, InventoryMoveRequest request)
    {
        RequireEnabled();
        int cargo = (int)InventoryFlag.Cargo;
        int storage = (int)InventoryFlag.None;
        bool withdraw = destinationId == shipId && request.SourceId == siloId && request.FlagId == cargo;
        bool deposit = destinationId == siloId && request.SourceId == shipId && request.FlagId == storage;
        if (
            !withdraw && !deposit
            || request.ItemIds.Count is 0 or > 128
            || request.ItemIds.Distinct().Count() != request.ItemIds.Count
            || request.Quantity.HasValue && request.ItemIds.Count != 1
        )
        {
            throw new InvalidDataException("Move materials between this silo and your active ship's cargo.");
        }
        using var action = new WorldActionScope(database, new(pilots: [pilotId], ships: [shipId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = ActualAttachedPilot(Active(world, catalog, pilotId, shipId));
        long now = Now;
        var (silo, tower) = AccessibleSilo(world, catalog, pilot, siloId, now);
        RequireDeploymentShip(world, catalog, pilot, now);
        long sourceOwner = deposit ? pilotId : silo.CorporationId;
        long destinationOwner = deposit ? silo.CorporationId : pilotId;
        int sourceFlag = deposit ? cargo : storage;
        var items = request.ItemIds.Select(id => world.Set<OwnedItem>().Find(id)).ToArray();
        if (
            items.Any(item =>
                item is not { Quantity: > 0, Singleton: false, Online: false }
                || item.OwnerId != sourceOwner
                || item.LocationId != request.SourceId
                || item.FlagId != sourceFlag
            )
        )
        {
            throw new InvalidDataException("Choose eligible material stacks from the indicated cargo hold.");
        }
        var contents = SiloContents(world, silo);
        var stacks = items.OfType<OwnedItem>().ToArray();
        if (deposit)
        {
            int selectedType = contents.FirstOrDefault()?.TypeId ?? stacks[0].TypeId;
            if (
                catalog.FittingType(selectedType) is not { GroupId: var group }
                || !StarbaseSiloRules.Stores(group)
                || stacks.Any(row => row.TypeId != selectedType)
                || contents.Any(row => row.TypeId != selectedType)
            )
            {
                throw new InvalidDataException(
                    "A standard silo stores one eligible material type at a time. Empty it before selecting another."
                );
            }
        }
        double capacity = deposit ? SiloCapacity(catalog, tower) : PilotInventoryStore.HoldCapacity(world, catalog, pilotId, shipId, cargo);
        double used = deposit
            ? contents.Sum(item => SiloVolume(PilotInventoryStore.Read(catalog, item)) * item.Quantity)
            : InventoryPersistence.UsedVolume(world, catalog, pilotId, shipId, cargo);
        List<InventoryChange> changes = [];
        foreach (var stack in stacks)
        {
            int quantity = request.Quantity ?? stack.Quantity;
            if (quantity <= 0 || quantity > stack.Quantity)
            {
                throw new InvalidDataException("Choose an available number of units of this material.");
            }
            var before = PilotInventoryStore.Read(catalog, stack);
            double volume = SiloVolume(before);
            ItemSpawnRules.CheckCapacity(volume, quantity, used, capacity);
            used += volume * quantity;
            MoveStarbaseStock(world, catalog, stack, before, destinationId, request.FlagId, destinationOwner, quantity, changes);
        }
        NotifyFuelBayAfterCommit(world, silo.Id);
        action.Commit();
        return changes;
    }

    private StarbaseTowerLaunch LaunchSilo(
        WorldAction world,
        CatalogDbContext catalog,
        ActivePilot pilot,
        OwnedItem item,
        SpacePosition heading,
        long now
    )
    {
        pilot = ActualAttachedPilot(pilot);
        var profile = catalog.Definition(s_silo, StarbaseSiloRules.Type);
        var position = SpaceBoardingRules.LaunchPosition(pilot.Position, pilot.ShipRadius + profile.Radius, heading);
        var tower =
            FindAttachmentTower(world, catalog, pilot, position, now)
            ?? throw new InvalidDataException("Launch the silo near an online tower owned by your corporation.");
        if (item.Singleton)
        {
            throw new InvalidDataException("Use a packaged silo from your active cargo.");
        }
        var silo = new SavedStarbaseSilo
        {
            Id = world.NextItemId(),
            TowerId = tower.Id,
            CorporationId = tower.CorporationId,
            SystemId = pilot.System,
            X = position.X,
            Y = position.Y,
            Z = position.Z,
            VolumeOverride = item.VolumeOverride,
        };
        world.Add(silo);
        return new(silo.Id, PilotCapitalTravelStore.SpendFuel(world, catalog, [item], 1).Single());
    }

    private void SetSiloAnchoring(
        WorldAction world,
        CatalogDbContext catalog,
        ActivePilot pilot,
        SavedStarbaseSilo silo,
        bool anchor,
        SpacePosition? requested,
        long now
    )
    {
        pilot = ActualAttachedPilot(pilot);
        var profile = catalog.Definition(s_silo, StarbaseSiloRules.Type);
        var tower = SiloTower(world, pilot, silo);
        var permissions = AccessPolicy(world, tower.Id);
        RequireTowerOperation(world, pilot, tower, anchor ? permissions.Anchor : permissions.Unanchor);
        RequireSiloApproach(pilot, silo, profile, StarbaseTowerRules.InteractionRange);
        RequireDeploymentShip(world, catalog, pilot, now);
        var destination = anchor ? StarbasePositionState.Anchored : StarbasePositionState.Unanchored;
        if (silo.State == destination)
        {
            return;
        }
        if (silo.EndsAt > now || !anchor && world.ContainedInventoryIds(silo.Id).Count != 0)
        {
            throw new InvalidDataException("Wait for deployment to finish and empty the silo before unanchoring it.");
        }
        if (anchor)
        {
            if (!TowerEnergized(tower, now))
            {
                throw new InvalidDataException("The parent tower must be fully online to anchor the silo.");
            }
            RequireSystem(catalog, silo.SystemId, StarbaseSiloRules.Type, StarbaseSiloRules.Group);
            PilotSkillReader.CheckRequirements(world, catalog, pilot.Pilot.Id, StarbaseSiloRules.Type);
            if (
                requested is not { } position
                || !double.IsFinite(position.Length)
                || position.DistanceTo(pilot.Position) > StarbaseTowerRules.InteractionRange + pilot.ShipRadius + profile.Radius
            )
            {
                throw new InvalidDataException("Choose a finite silo position within your ship's anchoring range.");
            }
            double separation = Position(tower).DistanceTo(position);
            if (
                separation > MaximumBatteryRange(catalog, tower)
                || separation + profile.Radius > ShieldProfile(catalog, tower.TypeId)
                || separation < profile.Radius + (catalog.RequireItem(tower.TypeId).Radius ?? 0)
            )
            {
                throw new InvalidDataException("Place the silo inside the shield radius and clear of the tower.");
            }
            if (
                OverlapsSilo(world, catalog, silo.SystemId, silo.Id, position, profile.Radius, now)
                || OverlapsBattery(world, catalog, silo.SystemId, silo.Id, position, profile.Radius, now)
                || OverlapsAssembly(world, catalog, silo.SystemId, silo.Id, position, profile.Radius, now)
            )
            {
                throw new InvalidDataException("Choose a position clear of other attached starbase structures.");
            }
            silo.X = position.X;
            silo.Y = position.Y;
            silo.Z = position.Z;
        }
        silo.State = destination;
        silo.StartedAt = now;
        silo.EndsAt = checked(now + (anchor ? profile.AnchorTicks : profile.UnanchorTicks));
        NotifyFuelBayAfterCommit(world, silo.Id);
    }

    private InventoryChange ScoopSilo(WorldAction world, CatalogDbContext catalog, ActivePilot pilot, SavedStarbaseSilo silo, long now)
    {
        pilot = ActualAttachedPilot(pilot);
        var tower = SiloTower(world, pilot, silo);
        RequireSiloApproach(pilot, silo, catalog.Definition(s_silo, StarbaseSiloRules.Type), StarbaseTowerRules.ScoopRange);
        if (pilot.Pilot.CorporationId != tower.CorporationId)
        {
            throw new InvalidDataException("Only the owning corporation can recover this silo.");
        }
        RequireAuthority(world, pilot.Pilot, tower.CorporationId);
        RequireDeploymentShip(world, catalog, pilot, now);
        if (silo.State != StarbasePositionState.Unanchored || silo.EndsAt > now || world.ContainedInventoryIds(silo.Id).Count != 0)
        {
            throw new InvalidDataException("Empty and fully unanchor the silo before scooping it.");
        }
        var cargo = ReturnStarbaseItem(world, catalog, pilot, silo.Id, StarbaseSiloRules.Type, silo.VolumeOverride);
        world.Remove(silo);
        return cargo;
    }

    private static (SavedStarbaseSilo Silo, SavedStarbaseTower Tower) AccessibleSilo(
        WorldAction world,
        CatalogDbContext catalog,
        ActivePilot pilot,
        long id,
        long now
    )
    {
        if (world.Set<SavedStarbaseSilo>().Find(id) is not { State: StarbasePositionState.Anchored } silo || silo.EndsAt > now)
        {
            throw new InvalidDataException("The silo must be fully anchored to access its inventory.");
        }
        var tower = SiloTower(world, pilot, silo);
        var profile = catalog.Definition(s_silo, StarbaseSiloRules.Type);
        // BaseCelestialContainer.IsInRange accepts the transfer radius or the attached tower's shield radius.
        if (Position(tower).DistanceTo(pilot.Position) >= ShieldProfile(catalog, tower.TypeId))
        {
            RequireSiloApproach(pilot, silo, profile, StarbaseTowerRules.ScoopRange);
        }
        if (pilot.Pilot.CorporationId != tower.CorporationId)
        {
            throw new InvalidDataException("The silo inventory belongs to the tower's corporation.");
        }
        RequireAuthority(world, pilot.Pilot, tower.CorporationId);
        return (silo, tower);
    }

    private static SavedStarbaseTower SiloTower(WorldAction world, ActivePilot pilot, SavedStarbaseSilo silo)
    {
        if (
            silo.SystemId != pilot.System
            || world.Set<SavedStarbaseTower>().Find(silo.TowerId) is not { } tower
            || tower.SystemId != silo.SystemId
            || tower.CorporationId != silo.CorporationId
        )
        {
            throw new InvalidDataException("Approach the parent tower and silo in your active ship.");
        }
        return tower;
    }

    private static void RequireSiloApproach(ActivePilot pilot, SavedStarbaseSilo silo, SiloDeployment profile, double range)
    {
        if (Position(silo).DistanceTo(pilot.Position) > range + pilot.ShipRadius + profile.Radius)
        {
            throw new InvalidDataException("Approach the silo in your active ship.");
        }
    }

    private ActivePilot ActualAttachedPilot(ActivePilot pilot)
    {
        if (Presence?.FindOnline(pilot.System, pilot.Pilot.ActiveShipId) is not { } ship)
        {
            throw new InvalidDataException("Use your active ship in space to access the attached starbase structure.");
        }
        return pilot with { Position = ship.Position };
    }

    private T InspectSilo<T>(long shipId, Func<WorldAction, T> inspect) =>
        (LiveWorld.Find(database.Path) ?? throw new InvalidDataException("The world is not running.")).Economy.Inspect(
            inspect,
            new(ships: [shipId])
        );

    private static double SiloCapacity(CatalogDbContext catalog, SavedStarbaseTower tower)
    {
        double bonus = PilotFittingStore.ReadAttributes(catalog, tower.TypeId).GetValueOrDefault(ControlTowerSiloCapacityBonus);
        double capacity = catalog.Definition(s_silo, StarbaseSiloRules.Type).Capacity * (1 + bonus / 100);
        return capacity > 0 && double.IsFinite(capacity)
            ? capacity
            : throw new InvalidDataException("The control tower has no usable silo capacity.");
    }

    private static double SiloVolume(InventoryItem item) =>
        item.Volume > 0 && double.IsFinite(item.Volume)
            ? item.Volume
            : throw new InvalidDataException("Choose a material with a valid cargo volume.");

    private static OwnedItem[] SiloContents(WorldAction world, SavedStarbaseSilo silo) =>
        world
            .Filter<OwnedItem>(item =>
                item.LocationId == silo.Id && item.OwnerId == silo.CorporationId && item.FlagId == (int)InventoryFlag.None
            )
            .OrderBy(item => item.Id)
            .ToArray();

    private static bool OverlapsSilo(
        WorldAction world,
        CatalogDbContext catalog,
        int system,
        long except,
        SpacePosition point,
        double radius,
        long now
    ) =>
        world
            .Filter<SavedStarbaseSilo>(row => row.SystemId == system)
            .AsEnumerable()
            .Any(row =>
                row.Id != except
                && (row.State != StarbasePositionState.Unanchored || row.EndsAt > now)
                && Position(row).DistanceTo(point) < catalog.Definition(s_silo, StarbaseSiloRules.Type).Radius + radius
            );

    private static SiloDeployment ReadSiloDeployment(CatalogDbContext catalog, int typeId)
    {
        var type = catalog.RequireItem(typeId);
        var definition = catalog.Read(CatalogData.Client.Types, (long)typeId);
        var effects = FittingCatalog.Effects(catalog, typeId);
        var attributes = PilotFittingStore.ReadAttributes(catalog, typeId);
        double anchor = attributes.GetValueOrDefault(DogmaAttributeId.AnchoringDelay);
        double unanchor = attributes.GetValueOrDefault(UnanchoringDelay);
        if (
            definition is not { Published: 1, Volume: > 0 and double volume }
            || !effects.Contains(AnchorDrop)
            || !effects.Contains(AnchorLift)
            || type.Radius is not > 0
            || type.Capacity is not (> 0 and double capacity)
            || anchor <= 0
            || unanchor <= 0
        )
        {
            throw new InvalidDataException("The mounted standard silo has no usable deployment data.");
        }
        return new(
            (float)type.Radius.Value,
            type.Mass is > 0 and double mass ? mass : 1,
            checked((long)anchor * TimeSpan.TicksPerMillisecond),
            checked((long)unanchor * TimeSpan.TicksPerMillisecond),
            capacity,
            volume
        );
    }

    private static void AddSiloContacts(
        WorldAction world,
        CatalogDbContext catalog,
        int system,
        long now,
        List<StaticSpaceObject> contacts,
        ref long next
    )
    {
        foreach (var silo in world.Filter<SavedStarbaseSilo>(row => row.SystemId == system).OrderBy(row => row.Id))
        {
            var profile = catalog.Definition(s_silo, StarbaseSiloRules.Type);
            bool transitioning = silo.EndsAt > now;
            long delay = 0;
            if (transitioning && silo.StartedAt is long start && silo.EndsAt is long end)
            {
                delay = (end - start) / TimeSpan.TicksPerMillisecond;
                next = Math.Min(next, end);
            }
            contacts.Add(
                new(
                    silo.Id,
                    StarbaseSiloRules.Type,
                    StarbaseSiloRules.Group,
                    (int)InventoryCategory.Starbase,
                    silo.CorporationId,
                    Position(silo),
                    profile.Radius
                )
                {
                    Name = catalog.RequireItem(StarbaseSiloRules.Type).Name,
                    Solid = silo.State == StarbasePositionState.Anchored || transitioning,
                    StarbaseTower = new(
                        silo.State,
                        transitioning ? silo.StartedAt : null,
                        delay,
                        profile.Mass,
                        ControlTowerId: silo.State == StarbasePositionState.Anchored ? silo.TowerId : null
                    ),
                }
            );
        }
    }

    private static SpacePosition Position(SavedStarbaseSilo silo) => new(silo.X, silo.Y, silo.Z);
}
