using Eden.Data.World.Drones;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Propulsion;
using Eden.World.Runtime.Economy;

namespace Eden.World.Drones;

internal sealed partial class PilotDroneStore
{
    private const double FighterRecallWarpDistance = 150_000;

    internal static bool IsRecallWarping(WorldDrone row) =>
        row.Activity == DroneActivity.ReturningToBay && ReadWork(row).FighterRecallWarp is not null;

    internal static void ClearFighterRecallOrders(WorldAction world, WorldDrone row)
    {
        CancelWork(world, row);
        CancelFighterMicroJump(row);
    }

    internal static WarpCourse? ReadRecallWarp(WorldDrone row)
    {
        if (row.Activity != DroneActivity.ReturningToBay || ReadWork(row).FighterRecallWarp is not { } warp)
        {
            return null;
        }
        int elapsedSeconds = (int)Math.Max(0, (row.UpdatedAt - warp.StartedAt) / TimeSpan.TicksPerSecond);
        return warp.Course(-elapsedSeconds);
    }

    internal static bool AdvanceRecallWarp(
        WorldAction world,
        WorldDrone row,
        DroneContact contact,
        SpacePosition host,
        float hostRadius,
        long now
    )
    {
        if (row.Activity != DroneActivity.ReturningToBay)
        {
            return false;
        }
        var work = ReadWork(row);
        if (work.FighterRecallWarp is { } warp)
        {
            if (now >= warp.EndsAt)
            {
                SetRecallPosition(row, new(warp.Destination.X, warp.Destination.Y, warp.Destination.Z), SpacePosition.Zero, now);
                WriteWork(row, work with { FighterRecallWarp = null });
            }
            else if (now > row.UpdatedAt)
            {
                double elapsed = (now - warp.StartedAt) / (double)TimeSpan.TicksPerSecond;
                var (position, velocity, _) = warp.Course().SampleElapsed(elapsed, warp.ExitSpeed);
                SetRecallPosition(row, position, velocity, now);
            }
            return true;
        }

        float radii = hostRadius + contact.Profile.Radius;
        if (contact.Position.DistanceTo(host) - radii <= FighterRecallWarpDistance || FighterJumpDisrupted(world, row.ItemId, now))
        {
            return false;
        }
        var origin = contact.Position;
        var landing = WarpCourse.NominalLandingPoint(radii, origin, host, FighterDeckRules.RecoveryRange + DroneRules.LaunchOffset);
        double entrySpeed = contact.Velocity.Length;
        double exitSpeed = Math.Max(1, contact.Profile.MaximumSpeed * .75);
        var course = new WarpCourse(origin, landing, 0, FighterRecallWarp.WarpSpeed, entrySpeed);
        long end = SpatialModuleRules.Deadline(now, course.DurationSeconds(exitSpeed) * 1000);
        WriteWork(
            row,
            work with
            {
                FighterRecallWarp = new(
                    now,
                    end,
                    new(origin.X, origin.Y, origin.Z),
                    new(landing.X, landing.Y, landing.Z),
                    entrySpeed,
                    exitSpeed
                ),
            }
        );
        row.Orbiting = false;
        row.UpdatedAt = now;
        LoseCompanionTargets(world, row.ItemId);
        return true;
    }

    private static void SetRecallPosition(WorldDrone row, SpacePosition position, SpacePosition velocity, long now)
    {
        (row.X, row.Y, row.Z) = (position.X, position.Y, position.Z);
        (row.VelocityX, row.VelocityY, row.VelocityZ) = (velocity.X, velocity.Y, velocity.Z);
        row.UpdatedAt = now;
    }
}
