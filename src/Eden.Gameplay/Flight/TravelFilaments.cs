using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Flight;

public static class TravelFilamentRules
{
    // Pinned travel key groups, trace types and trace component configuration.
    public const int RandomKeyGroup = 4041;
    public const int TriglavianKeyGroup = 4087;
    public const int NeedlejackTrace = 53451;
    public const int TriglavianTrace = 56693;
    public const int IceStormTrace = 56879;
    public const int TraceGroup = 1991;
    public const double LinkRange = 30_000;
    public const double DeploymentClearance = 1_000_000;
    public const long Lifetime = 900 * TimeSpan.TicksPerSecond;
}

// randomJump.error.RandomJumpError in client build 3662168.
public enum TravelFilamentError
{
    Abyss = 1,
    InvalidKeyType = 2,
    InvalidOwner = 3,
    InvalidShipType = 4,
    ItemNotReachable = 5,
    KeyNotFound = 6,
    ProximityRestriction = 7,
    PvpTimer = 8,
    Safety = 9,
    SessionChange = 10,
    InvalidQuantity = 11,
    Deadspace = 12,
    InWarp = 14,
    Cloaked = 15,
    Docked = 16,
    Invulnerable = 17,
    SelfDestructing = 18,
    Tethered = 19,
    WarpScrambled = 20,
    Unknown = 22,
    NotInFleet = 23,
    TooManyInFleet = 24,
    TriglavianSpaceOnly = 30,
    TriglavianSpaceDisallowed = 31,
    NoStorms = 32,
    WormholeSpaceDisallowed = 34,
    BannedSystem = 35,
    NotActive = 38,
    Interdiction = 39,
    HighSecOnly = 40,
    SkillPointLimit = 41,
    CharacterAgeLimit = 42,
}

public sealed class TravelFilamentException(TravelFilamentError error, params object[] arguments) : Exception(error.ToString())
{
    public TravelFilamentError Error { get; } = error;
    public IReadOnlyList<object> Arguments { get; } = arguments;
}

public sealed record TravelFilamentTrace(long OwnerId, long ReadyAt, bool Ready);

public sealed record TravelFilamentDeployment(InventoryChange Consumed);

public sealed record TravelFilamentArrival(DockedPilot Pilot, InventoryChange ShipChange);

public sealed record TravelFilamentJump(TravelFilamentArrival? Arrival, IReadOnlyDictionary<long, string> LeftBehind);

public interface ITravelFilamentSpace
{
    TravelFilamentError? Blocker(int system, long ship, bool requireOnline);
    void Publish(int origin, TravelFilamentArrival arrival);
}

public interface IPilotTravelFilaments
{
    TravelFilamentDeployment Deploy(long pilotId, long shipId, long itemId);
    TravelFilamentJump Jump(long pilotId, long shipId, long traceId, IReadOnlySet<long>? confirmed);
    IReadOnlyList<StaticSpaceObject> Traces(int systemId);
}
