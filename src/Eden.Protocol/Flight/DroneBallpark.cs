using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Protocol.Combat;
using Eden.Protocol.Drones;

namespace Eden.Protocol.Flight;

internal static partial class Ballpark
{
    internal static BallparkAddition AddDrones(IEnumerable<DroneContact> drones, int stamp)
    {
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream);
        writer.Write((byte)0);
        writer.Write(stamp);
        var contacts = drones.ToArray();
        var slims = contacts.Select(d => WriteDrone(writer, d, stamp)).ToArray();
        return new(stream.ToArray(), slims, contacts.ToDictionary(d => d.Id, d => d.Health.DamageState()));
    }

    private static SlimItem WriteDrone(BinaryWriter writer, DroneContact drone, int stamp)
    {
        var profile = drone.Profile;
        // Sentries keep their controller/state rows without a Follow/Orbit motion target.
        bool following = drone.ShipId != 0 && drone.TargetId != 0 && profile.Kind != CombatDroneKind.Sentry;
        var point = drone.Movement?.Point;
        var mode =
            drone.RecallWarp is not null ? NavigationMode.Warp
            : point is not null ? NavigationMode.Goto
            : !following ? NavigationMode.Stop
            : drone.NavigationOrbits ? NavigationMode.Orbit
            : NavigationMode.Follow;
        WriteBallHeader(
            writer,
            drone.Id,
            (byte)mode,
            profile.Radius,
            drone.Position,
            (byte)(
                DestinyBallFlags.Free
                | DestinyBallFlags.Interactive
                | (drone.RecallWarp is null ? DestinyBallFlags.Massive : DestinyBallFlags.None)
            )
        );
        writer.Write(profile.Mass);
        writer.Write((byte)0);
        writer.Write(-1L);
        writer.Write(drone.CorporationId);
        writer.Write(-1);
        writer.Write(drone.SpeedLimit);
        WritePosition(writer, drone.Velocity);
        writer.Write(profile.Agility);
        writer.Write(following || point is not null || drone.RecallWarp is not null ? 1f : 0f);
        writer.Write((sbyte)-1);
        if (drone.RecallWarp is { } warp)
        {
            WritePosition(writer, warp.Destination);
            writer.Write(stamp + warp.StartStamp);
            writer.Write(warp.Distance);
            writer.Write(0d);
            writer.Write((long)warp.WireFactor);
        }
        else if (point is not null)
        {
            WritePosition(writer, point.Position());
        }
        else if (following)
        {
            writer.Write(drone.TargetId);
            writer.Write((float)drone.NavigationRange);
        }
        return new DroneSlimItem(drone);
    }
}
