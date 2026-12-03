using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Structures;

public sealed record StarbaseOptions(bool Enabled);

// Build 3662168 eve/common/script/mgt/posConst.pyj. The client distinguishes anchoring and
// unanchoring from the completed states by the accompanying native wall time.
public enum StarbasePositionState
{
    Unanchored = 0,
    Anchored = 1,
}

public sealed record StarbaseTowerScene(StarbasePositionState State, long? StartedAt, long DelayMilliseconds, double Mass);

public sealed record StarbaseTowerLocation(int TypeId, long TowerId, int SystemId);

public sealed record StarbaseTowerLaunch(long TowerId, InventoryChange Cargo);

public interface IStarbaseTowers
{
    bool Enabled { get; }
    StarbaseTowerLaunch? TryLaunch(long pilotId, long shipId, long itemId, long corporation, SpacePosition heading);
    bool OwnsId(long id);
    IReadOnlyList<StarbaseTowerLocation> ReadCorporation(long pilotId);
    int ReadMoon(long pilotId, long shipId, long towerId);
    void SetAnchoring(long pilotId, long shipId, long towerId, bool anchor, SpacePosition? requestedPosition = null);
    IReadOnlyList<InventoryChange> Scoop(long pilotId, long shipId, long towerId);
}

public static class StarbaseTowerRules
{
    // Build 3662168 inventorycommon.const and playerOwned.CheckAnchoringPosition.
    public const int TowerGroup = 365;
    public const int MoonGroup = 8;
    public const double InteractionRange = 30_000;
    public const double ScoopRange = 2_500;
    public const double MoonSnapOffset = 100_000;
    public const double MinimumClearance = 2_000;
}
