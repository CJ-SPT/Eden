using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Drones;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime.Economy;

namespace Eden.World.Drones;

internal sealed partial class PilotDroneStore
{
    internal static void RequireFighterMovement(WorldAction world, CatalogDbContext catalog, int system, FighterMovement movement)
    {
        bool valid = movement switch
        {
            { Kind: FighterMovementKind.Stop, TargetId: 0, Point: null } => true,
            { Kind: FighterMovementKind.GoToPoint, TargetId: 0, Point: { } point } => double.IsFinite(point.Position().Length),
            { Kind: FighterMovementKind.Follow or FighterMovementKind.Orbit, TargetId: > 0, Point: null } => double.IsFinite(movement.Range)
                && movement.Range is >= 0 and <= float.MaxValue
                && FindMovementTarget(world, catalog, system, movement.TargetId) is not null,
            _ => false,
        };
        if (!valid)
        {
            throw new InvalidDataException("Choose a valid movement point or a local target and distance.");
        }
    }

    internal static void MoveFighter(WorldAction world, WorldDrone row, FighterMovement movement, long now)
    {
        if (ReadWork(row).FighterRecallWarp is not null)
        {
            throw new InvalidDataException("Wait for the squadron to leave warp before changing its movement order.");
        }
        CancelWork(world, row, preserveTackle: true);
        WriteWork(row, ReadWork(row) with { FighterMovement = movement });
        row.Activity = DroneActivity.Idle;
        row.TargetId = movement.TargetId;
        row.Orbiting = movement.Kind == FighterMovementKind.Orbit;
        row.UpdatedAt = now;
        row.CommandedAt = now;
        if (movement.Kind == FighterMovementKind.Stop)
        {
            (row.VelocityX, row.VelocityY, row.VelocityZ) = (0, 0, 0);
        }
    }

    internal static bool AdvanceFighterMovement(WorldAction world, CatalogDbContext catalog, WorldDrone row, DroneContact contact, long now)
    {
        if (contact.Movement is not { } movement)
        {
            return false;
        }
        if (now <= row.UpdatedAt || movement.Kind == FighterMovementKind.Stop)
        {
            return true;
        }
        (SpacePosition Position, float Radius)? target = movement.Point is { } point
            ? (point.Position(), -contact.Profile.Radius)
            : FindMovementTarget(world, catalog, contact.SystemId, movement.TargetId);
        if (target is not { } destination)
        {
            MoveFighter(world, row, new(FighterMovementKind.Stop), now);
            return true;
        }

        double elapsed = Math.Min(1, (now - row.UpdatedAt) / (double)TimeSpan.TicksPerSecond);
        var moved = DroneRules.Move(
            contact,
            destination.Position,
            destination.Radius,
            movement.Kind == FighterMovementKind.Orbit,
            (int)(now / TimeSpan.TicksPerSecond),
            elapsed,
            movement.Range
        );
        (row.X, row.Y, row.Z) = (moved.Position.X, moved.Position.Y, moved.Position.Z);
        (row.VelocityX, row.VelocityY, row.VelocityZ) = (moved.Velocity.X, moved.Velocity.Y, moved.Velocity.Z);
        row.SpeedLimit = moved.SpeedLimit;
        row.Orbiting = moved.Orbiting;
        row.UpdatedAt = now;
        if (movement.Kind == FighterMovementKind.GoToPoint && moved.Position == destination.Position)
        {
            MoveFighter(world, row, new(FighterMovementKind.Stop), now);
        }
        return true;
    }

    private static (SpacePosition Position, float Radius)? FindMovementTarget(
        WorldAction world,
        CatalogDbContext catalog,
        int system,
        long target
    )
    {
        if (
            world.Ships.Find(target) is { } ship
            && world.Positions.Find(target) is { } position
            && (position.SystemId ?? catalog.RequireStation(ship.StationId).SolarSystemId) == system
        )
        {
            return (new(position.X, position.Y, position.Z), Radius(ship.TypeId));
        }
        if (
            world.Set<WorldNpc>().Find(target) is { DestroyedAt: null, RetiredAt: null } npc
            && npc.SystemId == system
            && npc.Navigation != NpcNavigationState.Warping
        )
        {
            return (NpcMotion.Position(npc), Radius(npc.TypeId));
        }
        if (
            world.Set<SavedStructure>().Find(target) is { } structure
            && structure.SystemId == system
            && structure.State is not (StructureState.Destroyed or StructureState.Unanchored)
        )
        {
            return (new(structure.X, structure.Y, structure.Z), Radius(structure.TypeId));
        }
        if (world.Set<WorldDrone>().Find(target) is { } row && row.SystemId == system && world.Set<OwnedItem>().Find(target) is { } item)
        {
            return (new(row.X, row.Y, row.Z), Radius(item.TypeId));
        }
        if (catalog.FindStation(target) is { } station && station.SolarSystemId == system)
        {
            return (new(station.X, station.Y, station.Z), Radius(station.TypeId));
        }
        if (catalog.FindCelestial(target) is { } body && body.SolarSystemId == system)
        {
            return (new(body.X, body.Y, body.Z), (float)(body.Radius ?? 0));
        }
        return null;

        float Radius(int type) => (float)(catalog.RequireItem(type).Radius ?? 0);
    }
}
