using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Exploration;

public sealed record VoidSpaceOptions(bool Enabled = false);

public enum VoidSpaceStatus
{
    Active,
    Returned,
    Expired,
}

public sealed record VoidSpaceRun(
    long PilotId,
    long ShipId,
    long FilamentId,
    int OriginSystemId,
    SpacePosition OriginPosition,
    int SystemId,
    long ObjectiveId,
    long EndsAt,
    VoidSpaceStatus Status
)
{
    public long ExitId => VoidSpaceRules.FirstExitId + ObjectiveId;
}

public sealed record VoidSpaceTransition(DockedPilot Pilot, VoidSpaceRun Run, IReadOnlyList<InventoryChange>? Items = null);

public interface IVoidSpace
{
    bool Available { get; }
    VoidSpaceRun? Read(long pilot);
    VoidSpaceRun? Resume(long pilot, long ship, int system);
    VoidSpaceTransition Enter(long pilot, long ship, long item, int type);
    VoidSpaceTransition Exit(long pilot, long ship, long gate);
    IReadOnlyList<StaticSpaceObject> Objects(int system);
    void Advance();
}

public static class VoidSpaceRules
{
    // Build 3662168 inventorycommon.const and client/voidspaceencounters.
    public const int FilamentType = 62448;
    public const int ActiveFilamentGroup = 4743;
    public const int ShipList = 27;
    public const int Nebula = 25126;
    public const int ExitType = 80944;
    public const int FirstSystem = 34_000_000;
    public const int LastSystem = 34_999_999;
    public const int DurationSeconds = 30 * 60;
    public const long FirstExitId = 6_200_000_000_000;

    public static bool IsSystem(int id) => id is >= FirstSystem and <= LastSystem;
}
