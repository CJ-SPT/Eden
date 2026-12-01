using Eden.Data.World.Characters;
using Eden.Data.World.Drones;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Propulsion;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Runtime.Economy;

namespace Eden.World.Drones;

internal sealed partial class PilotDroneStore
{
    private static void SetFighterSacrifice(
        WorldAction world,
        WorldDrone row,
        DroneContact contact,
        DroneWork work,
        FighterSacrifice ability,
        FighterAbilityTarget? target,
        SpacePosition? point,
        long now
    )
    {
        if (point is not null)
        {
            throw new InvalidDataException("True Sacrifice requires a locked target.");
        }
        if (target is null)
        {
            if (work.FighterSacrifice is null)
            {
                throw new InvalidDataException("True Sacrifice is no longer active.");
            }
            StopFighterSacrifice(row, work);
            return;
        }
        if (
            row.Activity == DroneActivity.ReturningToBay
            || work.FighterSacrifice is not null
            || !PlayerEwarRules.CanTarget(PlayerEwarStore.Active(world, row.ItemId), target.Id)
        )
        {
            throw new InvalidDataException("That squadron cannot start True Sacrifice.");
        }
        CancelWork(world, row, preserveTackle: true);
        var cycle = new FighterSacrificeCycle(target.Id);
        if (WithinSacrificeRange(contact, target, ability))
        {
            cycle = cycle with { StartedAt = now, EndsAt = SpatialModuleRules.Deadline(now, ability.DurationMilliseconds) };
        }
        WriteWork(row, ReadWork(row) with { FighterSacrifice = cycle });
        row.Activity = DroneActivity.Approaching;
        row.TargetId = target.Id;
        row.CommandedAt = now;
        row.Orbiting = false;
    }

    private bool AdvanceFighterSacrifice(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        WorldDrone row,
        DroneContact contact,
        long now,
        int stamp,
        SavedStructure? source,
        IReadOnlySet<long>? structureLocks,
        bool protection
    )
    {
        var work = ReadWork(row);
        if (work.FighterSacrifice is not { } cycle || contact.Profile.Sacrifice is not { } ability)
        {
            return false;
        }
        FighterAbilityTarget target;
        try
        {
            if (
                protection
                || (source is not null && structureLocks?.Contains(cycle.TargetId) != true)
                || !PlayerEwarRules.CanTarget(PlayerEwarStore.Active(world, row.ItemId), cycle.TargetId)
            )
            {
                throw new InvalidDataException("True Sacrifice has lost its target lock.");
            }
            target = ResolveFighterAbilityTarget(world, catalog, pilot, cycle.TargetId, contact.SystemId, now, source);
        }
        catch (InvalidDataException)
        {
            StopFighterSacrifice(row, work);
            return false;
        }
        double elapsed = Math.Min(1, (now - row.UpdatedAt) / (double)TimeSpan.TicksPerSecond);
        var moved = DroneRules.Move(contact, target.Position, (float)target.Radius, false, stamp, elapsed, ability.Range);
        (row.X, row.Y, row.Z) = (moved.Position.X, moved.Position.Y, moved.Position.Z);
        (row.VelocityX, row.VelocityY, row.VelocityZ) = (moved.Velocity.X, moved.Velocity.Y, moved.Velocity.Z);
        row.SpeedLimit = moved.SpeedLimit;
        row.Orbiting = moved.Orbiting;
        row.UpdatedAt = now;
        if (!WithinSacrificeRange(moved, target, ability))
        {
            return true;
        }
        if (cycle.StartedAt == 0)
        {
            cycle = cycle with { StartedAt = now, EndsAt = SpatialModuleRules.Deadline(now, ability.DurationMilliseconds) };
            WriteWork(row, work with { FighterSacrifice = cycle });
            return true;
        }
        if (cycle.EndsAt > now)
        {
            return true;
        }

        double factor = target.Attributes.GetValueOrDefault(ability.Resistance);
        var damage = ability.Damage.Scale(contact.SquadronSize * factor);
        if (
            ApplyFighterAbilityDamage(
                world,
                catalog,
                pilot,
                row,
                contact,
                ability.Damage,
                damage,
                target,
                contact.SystemId,
                now,
                now,
                source
            )
        )
        {
            world.AfterCommit(security.Publish);
        }
        CancelWork(world, row);
        const double lethalDamage = double.MaxValue / 8;
        _ = SmartbombStore.DamageDrone(world, row, contact, new(lethalDamage, lethalDamage, lethalDamage, lethalDamage), now);
        return true;
    }

    private static bool WithinSacrificeRange(DroneContact contact, FighterAbilityTarget target, FighterSacrifice ability) =>
        contact.Position.DistanceTo(target.Position) - target.Radius - contact.Profile.Radius <= ability.Range;

    private static void StopFighterSacrifice(WorldDrone row, DroneWork work)
    {
        WriteWork(row, work with { FighterSacrifice = null });
        row.Activity = DroneActivity.Idle;
        row.TargetId = row.ControllerShipId;
    }
}
