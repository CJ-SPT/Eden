using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Combat;

public sealed record EncounterSurveillanceOptions(bool Enabled = false);

public sealed record EssSite(int SystemId, StaticSpaceObject Beacon, StaticSpaceObject Gate, StaticSpaceObject Bank, SpacePosition Arrival);

public sealed record EssLink(long Id, long PilotId, long ShipId, long SessionId, long StartedAt, long EndsAt);

public sealed record EssBank(int SystemId, long BeaconId, long BankId, long MainCents, long? AutopayAt, EssLink? Link);

public sealed record EssTheft(long LinkId, long PilotId, long Cents, long Time);

public sealed record EssReserveKey(int TypeId, int Pulses);

public sealed record EssPilot(
    long PilotId,
    long ShipId,
    long SessionId,
    int SystemId,
    int TypeId,
    SpacePosition? Position,
    bool Available,
    float Radius = 0
);

public enum EssUnlinkReason
{
    Manual,
    Proximity,
    ShipChange,
}

public sealed record EssLinkResult(
    EssBank Bank,
    EssLink Link,
    EssUnlinkReason? Unlinked = null,
    EssTheft? Theft = null,
    IReadOnlyList<InventoryChange>? Items = null
);

public interface IEncounterSurveillance
{
    bool Enabled { get; }
    EssSite? Site(int systemId);
    EssBank? Bank(int systemId);
    IReadOnlyList<EssBank> Banks();
    IReadOnlyList<EssTheft> Thefts(int systemId);
    IReadOnlyList<EssReserveKey> ReserveKeys(int systemId);
    SpacePosition Enter(EssPilot pilot, long gateId, float radius);
    EssLinkResult Link(EssPilot pilot);
    EssLinkResult? Unlink(EssPilot pilot);
    EssLinkResult? Advance(EssPilot pilot);
    void AdvanceAutopay();
}

public static class EssRules
{
    public const int BankType = 55914;
    public const int GateType = 17831;
    public const int BeaconType = 10645;
    public const int GateShipList = 372;
    public const int LinkShipList = 231;
    public const int GateRange = 2500;
    public const int LinkRange = 10_000;
    public const int AutopaymentSeconds = 9900;
    public const int LinkSeconds = 360;
    public const double InhibitionRadius = 75_000;
    public const double PocketBoundary = 1_000_000_000;
    public const long AutopaymentInterval = AutopaymentSeconds * TimeSpan.TicksPerSecond;
    public const long LinkDuration = LinkSeconds * TimeSpan.TicksPerSecond;
    public const long GateIdBase = 8_460_000_000_000_000;

    public static bool IsGateId(long id) => id is >= GateIdBase + 30_000_000 and < GateIdBase + 31_000_000;

    public static long MainShare(long grossCents) => (long)(grossCents * 0.4m);

    public static long RobberyShare(long mainCents) => (long)(mainCents * 0.8m);
}
