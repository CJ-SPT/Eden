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
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;

namespace Eden.World.Structures;

internal sealed partial class StarbaseTowerStore
{
    // Build 3662168 attached battery and control tower dogma attributes.
    private const DogmaAttributeId TowerStructureRange = (DogmaAttributeId)650;
    private const DogmaAttributeId BatteryShieldClearance = (DogmaAttributeId)1165;
    private static readonly CatalogDefinition<BatteryDeployment> s_battery = new("starbase-battery-deployment", ReadBatteryDeployment);

    private sealed record BatteryDeployment(
        float Radius,
        long AnchorTicks,
        long UnanchorTicks,
        long OnlineTicks,
        double Clearance,
        double Cpu,
        double Power
    );

    public bool OwnsBattery(long id) =>
        Enabled && WorldActionScope.Inspect(database, world => world.Set<SavedStarbaseBattery>().Find(id) is not null);

    private static StarbaseTowerLaunch LaunchBattery(
        WorldAction world,
        CatalogDbContext catalog,
        ActivePilot pilot,
        OwnedItem item,
        SpacePosition heading,
        long now
    )
    {
        var profile = catalog.Definition(s_battery, item.TypeId);
        var position = SpaceBoardingRules.LaunchPosition(pilot.Position, pilot.ShipRadius + profile.Radius, heading);
        var tower =
            FindAttachmentTower(world, catalog, pilot, position, now)
            ?? throw new InvalidDataException("Launch this battery within attachment range of your corporation's online control tower.");
        if (item.Singleton)
        {
            throw new InvalidDataException("Use a packaged energy battery from your active cargo.");
        }
        var battery = new SavedStarbaseBattery
        {
            Id = world.NextItemId(),
            TowerId = tower.Id,
            TypeId = item.TypeId,
            CorporationId = tower.CorporationId,
            SystemId = pilot.System,
            X = position.X,
            Y = position.Y,
            Z = position.Z,
            VolumeOverride = item.VolumeOverride,
        };
        world.Add(battery);
        var cargo = PilotCapitalTravelStore.SpendFuel(world, catalog, [item], 1).Single();
        return new(battery.Id, cargo);
    }

    private static SavedStarbaseTower? FindAttachmentTower(
        WorldAction world,
        CatalogDbContext catalog,
        ActivePilot pilot,
        SpacePosition position,
        long now
    ) =>
        world
            .Filter<SavedStarbaseTower>(row => row.SystemId == pilot.System && row.CorporationId == pilot.Pilot.CorporationId)
            .AsEnumerable()
            .Where(row => TowerEnergized(row, now))
            .Select(row => (Tower: row, Distance: Position(row).DistanceTo(position)))
            .Where(match => match.Distance <= MaximumBatteryRange(catalog, match.Tower))
            .OrderBy(match => match.Distance)
            .ThenBy(match => match.Tower.Id)
            .Select(match => match.Tower)
            .FirstOrDefault();

    private static void SetBatteryAnchoring(
        WorldAction world,
        CatalogDbContext catalog,
        ActivePilot pilot,
        SavedStarbaseBattery battery,
        bool anchor,
        SpacePosition? requested,
        long now
    )
    {
        var profile = catalog.Definition(s_battery, battery.TypeId);
        var tower = BatteryAccess(world, pilot, battery, profile.Radius, StarbaseTowerRules.InteractionRange);
        var permissions = AccessPolicy(world, tower.Id);
        RequireTowerOperation(world, pilot, tower, anchor ? permissions.Anchor : permissions.Unanchor);
        RequireDeploymentShip(world, catalog, pilot, now);
        var destination = anchor ? StarbasePositionState.Anchored : StarbasePositionState.Unanchored;
        if (battery.State == destination)
        {
            return;
        }
        if (battery.State is not (StarbasePositionState.Unanchored or StarbasePositionState.Anchored) || battery.EndsAt > now)
        {
            throw new InvalidDataException("Take the battery offline and wait for its deployment transition to finish.");
        }
        PilotSkillReader.CheckRequirements(world, catalog, pilot.Pilot.Id, battery.TypeId);
        if (anchor)
        {
            if (!TowerEnergized(tower, now))
            {
                throw new InvalidDataException("The parent control tower must be fully online to anchor this battery.");
            }
            RequireSystem(catalog, battery.SystemId, battery.TypeId, StarbaseBatteryRules.Group);
            MoveBatteryIntoPlace(world, catalog, pilot, tower, battery, profile, requested, now);
        }
        battery.State = destination;
        battery.StartedAt = now;
        battery.EndsAt = checked(now + (anchor ? profile.AnchorTicks : profile.UnanchorTicks));
    }

    private static void MoveBatteryIntoPlace(
        WorldAction world,
        CatalogDbContext catalog,
        ActivePilot pilot,
        SavedStarbaseTower tower,
        SavedStarbaseBattery battery,
        BatteryDeployment profile,
        SpacePosition? requested,
        long now
    )
    {
        if (
            requested is not { } point
            || !double.IsFinite(point.Length)
            || point.DistanceTo(pilot.Position) > StarbaseTowerRules.InteractionRange + pilot.ShipRadius + profile.Radius
        )
        {
            throw new InvalidDataException("Choose a finite battery position within anchoring range of your active ship.");
        }
        double separation = point.DistanceTo(Position(tower));
        if (separation < ShieldProfile(catalog, tower.TypeId) + profile.Clearance || separation > MaximumBatteryRange(catalog, tower))
        {
            throw new InvalidDataException("Place the battery outside the force field and within the control tower's attachment range.");
        }
        if (
            OverlapsBattery(world, catalog, battery.SystemId, battery.Id, point, profile.Radius, now)
            || OverlapsSilo(world, catalog, battery.SystemId, battery.Id, point, profile.Radius, now)
        )
        {
            throw new InvalidDataException("Choose a position clear of other attached starbase structures.");
        }
        battery.X = point.X;
        battery.Y = point.Y;
        battery.Z = point.Z;
    }

    private static bool OverlapsBattery(
        WorldAction world,
        CatalogDbContext catalog,
        int system,
        long except,
        SpacePosition point,
        double radius,
        long now
    ) =>
        world
            .Filter<SavedStarbaseBattery>(row => row.SystemId == system)
            .AsEnumerable()
            .Any(row =>
                row.Id != except
                && (row.State != StarbasePositionState.Unanchored || row.EndsAt > now)
                && Position(row).DistanceTo(point) < catalog.Definition(s_battery, row.TypeId).Radius + radius
            );

    private static void SetBatteryOnline(
        WorldAction world,
        CatalogDbContext catalog,
        ActivePilot pilot,
        SavedStarbaseBattery battery,
        bool online,
        long now
    )
    {
        var profile = catalog.Definition(s_battery, battery.TypeId);
        var tower = BatteryAccess(world, pilot, battery, profile.Radius, StarbaseTowerRules.InteractionRange);
        var permissions = AccessPolicy(world, tower.Id);
        RequireTowerOperation(world, pilot, tower, online ? permissions.Online : permissions.Offline);
        RequireDeploymentShip(world, catalog, pilot, now);
        if (battery.State == StarbasePositionState.Unanchored || battery.State == StarbasePositionState.Anchored && battery.EndsAt > now)
        {
            throw new InvalidDataException("Finish anchoring the battery before changing its online state.");
        }
        if (!online)
        {
            BatteryOffline(world, battery);
            return;
        }
        if (!TowerEnergized(tower, now))
        {
            throw new InvalidDataException("The parent control tower must be fully online to power its battery.");
        }
        if (battery.State is StarbasePositionState.Online or StarbasePositionState.Onlining)
        {
            return;
        }
        var reserved = world
            .Filter<SavedStarbaseBattery>(row => row.TowerId == tower.Id)
            .AsEnumerable()
            .Where(row => row.State is StarbasePositionState.Online or StarbasePositionState.Onlining)
            .Select(row => catalog.Definition(s_battery, row.TypeId))
            .ToArray();
        var output = PilotFittingStore.ReadAttributes(catalog, tower.TypeId);
        if (
            reserved.Sum(row => row.Cpu) + profile.Cpu > output.GetValueOrDefault(DogmaAttributeId.CpuOutput)
            || reserved.Sum(row => row.Power) + profile.Power > output.GetValueOrDefault(DogmaAttributeId.PowerOutput)
        )
        {
            throw new InvalidDataException("The control tower has insufficient CPU or power grid to online this battery.");
        }
        PilotSkillReader.CheckRequirements(world, catalog, pilot.Pilot.Id, battery.TypeId);
        battery.State = StarbasePositionState.Onlining;
        battery.StartedAt = now;
        battery.EndsAt = battery.NextEffectAt = checked(now + profile.OnlineTicks);
    }

    private static void BatteryOffline(WorldAction world, SavedStarbaseBattery battery)
    {
        battery.State = StarbasePositionState.Anchored;
        battery.StartedAt = battery.EndsAt = battery.NextEffectAt = null;
        SetManualState(world, battery, null);
    }

    private static SavedStarbaseTower BatteryAccess(
        WorldAction world,
        ActivePilot pilot,
        SavedStarbaseBattery battery,
        double radius,
        double range
    )
    {
        if (
            battery.SystemId != pilot.System
            || Position(battery).DistanceTo(pilot.Position) > range + pilot.ShipRadius + radius
            || world.Set<SavedStarbaseTower>().Find(battery.TowerId) is not { } tower
            || tower.SystemId != battery.SystemId
            || tower.CorporationId != battery.CorporationId
        )
        {
            throw new InvalidDataException("Approach an attached energy battery in your active ship.");
        }
        return tower;
    }

    private static InventoryChange ScoopBattery(
        WorldAction world,
        CatalogDbContext catalog,
        ActivePilot pilot,
        SavedStarbaseBattery battery,
        long now
    )
    {
        var profile = catalog.Definition(s_battery, battery.TypeId);
        var tower = BatteryAccess(world, pilot, battery, profile.Radius, StarbaseTowerRules.ScoopRange);
        if (pilot.Pilot.CorporationId != tower.CorporationId)
        {
            throw new InvalidDataException("Only the owning corporation can recover this battery.");
        }
        RequireAuthority(world, pilot.Pilot, tower.CorporationId);
        RequireDeploymentShip(world, catalog, pilot, now);
        if (battery.State != StarbasePositionState.Unanchored || battery.EndsAt > now)
        {
            throw new InvalidDataException("Wait until the battery is fully unanchored before scooping it.");
        }
        var returned = ReturnStarbaseItem(world, catalog, pilot, battery.Id, battery.TypeId, battery.VolumeOverride);
        world.Remove(battery);
        return returned;
    }

    private static void RequireDeploymentShip(WorldAction world, CatalogDbContext catalog, ActivePilot pilot, long now)
    {
        PilotCapitalTravelStore.RequirePostJumpReady(world, pilot.Pilot.ActiveShip.Id, now);
        PilotCapitalTravelStore.RequireLiving(world, pilot.Pilot, PilotFittingStore.ShipAttributes(world, catalog, pilot.Pilot), now);
    }

    private static BatteryDeployment ReadBatteryDeployment(CatalogDbContext catalog, int typeId)
    {
        var type = catalog.RequireItem(typeId);
        var effects = FittingCatalog.Effects(catalog, typeId);
        var attributes = PilotFittingStore.ReadAttributes(catalog, typeId);
        long anchor = Delay(DogmaAttributeId.AnchoringDelay);
        long unanchor = Delay(UnanchoringDelay);
        long online = Delay(OnliningDelay);
        double clearance = attributes.GetValueOrDefault(BatteryShieldClearance);
        double cpu = attributes.GetValueOrDefault(DogmaAttributeId.Cpu);
        double power = attributes.GetValueOrDefault(DogmaAttributeId.Power);
        if (
            typeId != StarbaseBatteryRules.Type
            || catalog.Read(CatalogData.Client.Types, (long)typeId)?.Published != 1
            || !effects.Contains(AnchorDrop)
            || !effects.Contains(AnchorLift)
            || !effects.Contains(TowerOnlineEffect)
            || !effects.Contains(StarbaseBatteryRules.NeutralizerEffect)
            || type.Radius is not > 0
            || anchor <= 0
            || unanchor <= 0
            || online <= 0
            || clearance <= 0
            || cpu <= 0
            || power <= 0
        )
        {
            throw new InvalidDataException("Choose the published energy battery with its mounted deployment and fitting data.");
        }
        return new((float)type.Radius.Value, anchor, unanchor, online, clearance, cpu, power);

        long Delay(DogmaAttributeId attribute) => checked((long)attributes.GetValueOrDefault(attribute) * TimeSpan.TicksPerMillisecond);
    }

    private static double MaximumBatteryRange(CatalogDbContext catalog, SavedStarbaseTower tower) =>
        PilotFittingStore.ReadAttributes(catalog, tower.TypeId).GetValueOrDefault(TowerStructureRange);

    private static bool TowerEnergized(SavedStarbaseTower tower, long now) =>
        tower.State == StarbasePositionState.Online && tower.NextFuelAt > now;

    private static bool BatteryOnline(SavedStarbaseBattery battery, long now) =>
        battery.State == StarbasePositionState.Online || battery.State == StarbasePositionState.Onlining && battery.EndsAt <= now;

    private static void AddBatteryContacts(
        WorldAction world,
        CatalogDbContext catalog,
        int system,
        long now,
        List<StaticSpaceObject> contacts,
        ref long next
    )
    {
        foreach (var row in world.Filter<SavedStarbaseBattery>(battery => battery.SystemId == system).OrderBy(battery => battery.Id))
        {
            var type = catalog.RequireItem(row.TypeId);
            var state = BatteryOnline(row, now) ? StarbasePositionState.Online : row.State;
            bool transitioning = row.EndsAt > now;
            long delay =
                transitioning && row.StartedAt is long start && row.EndsAt is long end ? (end - start) / TimeSpan.TicksPerMillisecond : 0;
            if (row.EndsAt is long due && transitioning)
            {
                next = Math.Min(next, due);
            }
            contacts.Add(
                new(
                    row.Id,
                    row.TypeId,
                    StarbaseBatteryRules.Group,
                    (int)InventoryCategory.Starbase,
                    row.CorporationId,
                    Position(row),
                    (float)(type.Radius ?? 0)
                )
                {
                    Name = type.Name,
                    Solid = state != StarbasePositionState.Unanchored || transitioning,
                    StarbaseTower = new(
                        state,
                        transitioning ? row.StartedAt : null,
                        delay,
                        type.Mass is > 0 and double mass ? mass : 1,
                        ControlTowerId: state != StarbasePositionState.Unanchored ? row.TowerId : null,
                        ControllerId: row.ControllerId
                    ),
                }
            );
        }
    }

    private static SpacePosition Position(SavedStarbaseBattery battery) => new(battery.X, battery.Y, battery.Z);
}
