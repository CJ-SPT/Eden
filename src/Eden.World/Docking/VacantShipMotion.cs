using Eden.Data.World.Characters;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;
using Eden.World.Catalog;
using Eden.World.Flight;
using Eden.World.Runtime.Economy;

namespace Eden.World.Docking;

internal sealed record VacantShipAnchor(VacantShipContact Contact, long At)
{
    internal VacantShipContact Sample(long now)
    {
        var (position, velocity) = MotionAt(now);
        return Contact with { Position = position, Velocity = velocity };
    }

    internal SpacePosition PositionAt(long now) => MotionAt(now).Position;

    private (SpacePosition Position, SpacePosition Velocity) MotionAt(long now) =>
        SpaceBoardingRules.Drift(Contact.Position, Contact.Velocity, Contact.Flight, TimeSpan.FromTicks(Math.Max(0, now - At)));
}

internal static class VacantShipMotion
{
    private const long ClockSamplingTolerance = TimeSpan.TicksPerMillisecond * 100;

    internal static VacantShipContact CreateVacancy(
        WorldAction world,
        CatalogDbContext catalog,
        Ship ship,
        SpaceShipDeparture departure,
        long now
    )
    {
        SqliteWorld.SetPosition(world, catalog, ship.Id, departure.Position, departure.SystemId, now);
        world.Add(
            new SavedVacantShip
            {
                ShipId = ship.Id,
                SystemId = departure.SystemId,
                DepartedAt = now,
                VelocityX = departure.Velocity.X,
                VelocityY = departure.Velocity.Y,
                VelocityZ = departure.Velocity.Z,
            }
        );
        return CreateContact(world, catalog, ship, departure.Position, departure.Velocity);
    }

    internal static VacantShipAnchor[] ReadSystem(WorldAction world, CatalogDbContext catalog, int system) =>
        world
            .Filter<SavedVacantShip>(row => row.SystemId == system)
            .AsEnumerable()
            .Select(row => ReadAnchor(world, catalog, row))
            .OfType<VacantShipAnchor>()
            .OrderBy(anchor => anchor.Contact.Id)
            .ToArray();

    internal static VacantShipAnchor? ReadAnchor(WorldAction world, CatalogDbContext catalog, SavedVacantShip vacant) =>
        world.Ships.Find(vacant.ShipId) is { Position: { } position, StoredInId: null } ship
        && position.SystemId == vacant.SystemId
        && !world.Filter<Pilot>(pilot => pilot.ActiveShipId == vacant.ShipId).Any()
            ? new(
                CreateContact(
                    world,
                    catalog,
                    ship,
                    new(position.X, position.Y, position.Z),
                    new(vacant.VelocityX, vacant.VelocityY, vacant.VelocityZ)
                ),
                vacant.DepartedAt
            )
            : null;

    private static VacantShipContact CreateContact(
        WorldAction world,
        CatalogDbContext catalog,
        Ship ship,
        SpacePosition position,
        SpacePosition velocity
    )
    {
        var type = catalog.RequireItem(ship.TypeId);
        var attributes = catalog.FittingAttributes(ship.TypeId);
        FlightProperties flight = new(
            0,
            (float)(type.Radius ?? 0),
            type.Mass ?? 0,
            (float)attributes.GetValueOrDefault(DogmaAttributeId.Agility),
            (float)attributes.GetValueOrDefault(DogmaAttributeId.MaxVelocity),
            attributes.GetValueOrDefault(DogmaAttributeId.BaseWarpSpeed)
                * attributes.GetValueOrDefault(DogmaAttributeId.WarpSpeedMultiplier)
        );
        var stance = PilotTacticalStanceStore.Snapshot(world.Set<OwnedItem>(), ship);
        var subsystems =
            type.GroupId == (int)HullClass.StrategicCruiser
                ? world
                    .FittedItems(ship.OwnerId, ship.Id)
                    .Where(item => InventoryDefinitions.IsSubsystemSlot(item.FlagId))
                    .Select(item => new FittedSubsystem(item.Id, item.TypeId, item.FlagId))
                    .ToArray()
                : null;
        return new(
            ship.Id,
            ship.TypeId,
            type.GroupId,
            type.CategoryId,
            ship.Name,
            position,
            velocity,
            flight,
            ship.OwnerId,
            stance,
            subsystems
        );
    }

    internal static CollisionMotion[] Prepare(
        VacantShipAnchor[] anchors,
        long motionAt,
        int stamp,
        IReadOnlyDictionary<long, int> collisionStamps,
        IReadOnlyList<StaticSpaceObject> obstacles,
        out HashSet<long>? staticBumps
    )
    {
        staticBumps = null;
        if (anchors.Length == 0)
        {
            return [];
        }
        List<CollisionMotion> bodies = [];
        long startAt = motionAt - TimeSpan.TicksPerSecond;
        foreach (var anchor in anchors)
        {
            var flight = anchor.Contact.Flight;
            if (!Positive(flight.InertiaTime) || !Positive(flight.Mass) || !Positive(flight.ShipRadius))
            {
                continue;
            }
            // A newly departed body need not have existed at the start of this tick.
            // Retain the previous collision endpoint across minor UTC sampling differences.
            if (
                startAt < anchor.At
                && (
                    anchor.At - startAt > ClockSamplingTolerance
                    || !collisionStamps.TryGetValue(anchor.Contact.Id, out int previous)
                    || stamp - previous != 1
                )
            )
            {
                continue;
            }
            var start = anchor.Sample(startAt);
            var coast = SpaceBoardingRules.Coast(start.Id, start.Flight, start.Position, start.Velocity);
            var resolved = ShipCollisions.ResolveStatic(coast, obstacles);
            if (resolved.Bumped)
            {
                (staticBumps ??= []).Add(start.Id);
                coast = coast with { Position = resolved.Position, Velocity = resolved.Velocity };
            }
            bodies.Add(coast);
        }
        return bodies.ToArray();
    }

    private static bool Positive(double value) => double.IsFinite(value) && value > 0;

    internal static IReadOnlyList<ShipMotion> WithoutVacantShips(IReadOnlyList<ShipMotion> ships, VacantShipAnchor[] anchors)
    {
        if (anchors.Length == 0 || ships.Count == 0)
        {
            return ships;
        }
        var vacantIds = anchors.Select(anchor => anchor.Contact.Id).ToHashSet();
        return ships.Any(ship => vacantIds.Contains(ship.Id)) ? ships.Where(ship => !vacantIds.Contains(ship.Id)).ToArray() : ships;
    }

    internal static CollisionResult[] Bumps(
        IEnumerable<CollisionResult> resolved,
        IReadOnlyList<CollisionMotion> vacant,
        HashSet<long>? staticBumps
    )
    {
        if (vacant.Count == 0)
        {
            return [];
        }
        HashSet<long>? vacantIds = null;
        return resolved
            .Where(body =>
                (body.Bumped || staticBumps?.Contains(body.Id) == true)
                && (vacantIds ??= vacant.Select(vacancy => vacancy.Id).ToHashSet()).Contains(body.Id)
            )
            .ToArray();
    }

    internal static void Reanchor(WorldAction world, int system, long at, IReadOnlyList<CollisionResult> bumps)
    {
        foreach (var bump in bumps)
        {
            if (
                world.Set<SavedVacantShip>().Find(bump.Id) is not { } vacant
                || world.Positions.Find(bump.Id) is not { } position
                || vacant.SystemId != system
                || position.SystemId != system
                || vacant.DepartedAt >= at
            )
            {
                throw new InvalidDataException("The vacant ship's collision state has changed.");
            }
            vacant.DepartedAt = at;
            (vacant.VelocityX, vacant.VelocityY, vacant.VelocityZ) = (bump.Velocity.X, bump.Velocity.Y, bump.Velocity.Z);
            (position.X, position.Y, position.Z) = (bump.Position.X, bump.Position.Y, bump.Position.Z);
        }
    }

    internal static VacantShipAnchor[] UpdateAnchors(VacantShipAnchor[] anchors, long at, IReadOnlyList<CollisionResult> bumps)
    {
        var byId = bumps.ToDictionary(body => body.Id);
        return anchors
            .Select(anchor =>
                byId.TryGetValue(anchor.Contact.Id, out var bump)
                    ? new(anchor.Contact with { Position = bump.Position, Velocity = bump.Velocity }, at)
                    : anchor
            )
            .ToArray();
    }
}
