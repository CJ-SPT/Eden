using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;

namespace Eden.Gameplay.Exploration;

public sealed record DungeonPlaytestOptions(bool Enabled = false);

public sealed record DungeonPlaytestRun(
    long PilotId,
    long ShipId,
    int DungeonId,
    int RoomId,
    int OriginSystemId,
    SpacePosition Origin,
    long EndsAt,
    int Reached = 0
);

public enum DungeonPlaytestProgress
{
    Started,
    Checkpoint,
    Completed,
    Reset,
    Expired,
}

public sealed record DungeonPlaytestTransition(DockedPilot Pilot, DungeonPlaytestProgress Progress);

public interface IDungeonPlaytest
{
    bool Enabled { get; }
    DungeonPlaytestRun? Read(long pilotId);
    DungeonPlaytestTransition? Play(long accountId, long pilotId, long shipId, int dungeonId, int? roomId);
    DungeonPlaytestTransition? Advance(long accountId, long pilotId, long shipId, bool reset = false);
    void ExpireOffline();
    IReadOnlyList<StaticSpaceObject> Objects();
}

public static class DungeonPlaytestRules
{
    // Build 3662168 catalog: GPMS-01 is a hidden system with no gates, stations or celestials.
    public const int SystemId = 36_000_001;
    public const int TestSitesArchetype = 19;
    public const int BeaconType = 10124;
    public const int BeaconGroup = 226;
    public const long FirstBeacon = 6_201_000_000_000;
    public const long LifetimeTicks = 15 * TimeSpan.TicksPerMinute;
    public const double CheckpointRange = 2_000;

    public static SpacePosition Waypoint(int roomId, int index)
    {
        SpacePosition point = index == 0 ? new(12_000, 4_000, -2_500) : new(20_000, -5_000, 8_000);
        var (sine, cosine) = Math.SinCos((roomId % 360) * Math.PI / 180);
        return new(point.X * cosine - point.Z * sine, point.Y, point.X * sine + point.Z * cosine);
    }
}
