using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;

namespace Eden.Gameplay.Fleets;

// Build 3662168 evefleet.const. Boss is a job independent of command rank.
public enum FleetRole
{
    Commander = 1,
    WingCommander = 2,
    SquadCommander = 3,
    Member = 4,
}

public enum FleetBroadcastScope
{
    Down = 1,
    Up = 2,
    All = 3,
}

public enum FleetBroadcastRange
{
    Universe,
    System,
    Bubble,
}

public enum FleetBroadcastKind
{
    Location,
    HoldPosition,
    TravelTo,
    JumpTo,
    AlignTo,
    NeedBackup,
    WarpTo,
    HealCapacitor,
    HealShield,
    HealArmor,
    Target,
    EnemySpotted,
    InPosition,
    HealTarget,
    JumpBeacon,
}

public sealed record FleetPilot(
    long Id,
    int CorporationId,
    long ShipId,
    int ShipTypeId,
    int SystemId,
    SpacePosition? Position,
    bool InTransit = false,
    int? AllianceId = null,
    MilitiaFaction? WarFaction = null,
    long? DockedLocationId = null
);

// Leadership skill type IDs in build 3662168.
public enum FleetLeadershipSkill
{
    Leadership = 3348,
    WingCommand = 11574,
    FleetCommand = 24764,
}

public sealed record FleetLeadershipLevels(int Leadership, int WingCommand, int FleetCommand);

public sealed record FleetCompositionMember(
    long PilotId,
    int SystemId,
    long? DockedLocationId,
    int? ShipTypeId,
    FleetLeadershipLevels? Leadership
);

public sealed record FleetAffiliation(int CorporationId, int? AllianceId, MilitiaFaction? WarFaction = null);

public sealed record FleetPlacement(long WingId, long SquadId, FleetRole Role);

public sealed record FleetIdentity(long FleetId, long WingId, long SquadId, FleetRole Role, int Job);

public sealed record FleetMembership(long FleetId, long Version);

public sealed record FleetMember(
    FleetPilot Pilot,
    FleetPlacement Placement,
    int Job,
    bool TakesFleetWarp = true,
    bool AcceptsConduitJumps = true,
    bool AcceptsFleetRegroups = true
);

public sealed record FleetSquad(long Id, string Name);

public sealed record FleetWing(long Id, string Name, IReadOnlyList<FleetSquad> Squads);

public sealed record FleetOptions(bool FreeMove, bool Registered, long? AutoJoinSquadId);

public sealed record CooperativeFleet(
    long Id,
    IReadOnlyList<FleetMember> Members,
    IReadOnlyList<FleetWing> Wings,
    bool FreeMove,
    string Motd,
    bool Registered = false,
    int MaximumSize = FleetRules.MaximumMembers,
    long? AutoJoinSquadId = null
)
{
    public FleetOptions Options => new(FreeMove, Registered, AutoJoinSquadId);
}

public sealed record FleetTargetTag(long ItemId, int SystemId, string Tag);

public sealed record FleetTagTarget(long ItemId, int SystemId, SpacePosition Position);

public sealed record FleetBroadcast(FleetBroadcastKind Kind, FleetBroadcastScope Scope, FleetPilot Sender, long? ItemId, int? TypeId);

public sealed record FleetWarpOrder(
    long FleetId,
    long SenderId,
    FleetMembership Sender,
    FleetMembership Recipient,
    long ShipId,
    int SystemId,
    long TargetId,
    double Range,
    SpacePosition? Point,
    SpacePosition Origin,
    long ControlVersion,
    long ExpiresAt
)
{
    public double PickupRange { get; init; } = FleetRules.CommandRange;
    public SpacePosition? FormationLanding { get; init; }
    public IReadOnlyList<StaticSpaceObject>? LandingObstacles { get; init; }
}

public sealed record FleetRegroupOrder(
    long CommanderId,
    long CommanderShipId,
    FleetMembership Commander,
    FleetMembership Recipient,
    long ControlVersion,
    long ExpiresAt
);

public abstract record FleetEvent
{
    public sealed record Invitation(long FleetId, long InviterId, bool AutoAccept) : FleetEvent;

    public sealed record InvitationRejected(long PilotId, FleetInvitationRejection? Reason) : FleetEvent;

    public sealed record Joined(FleetMember Member) : FleetEvent;

    public sealed record Left(long PilotId) : FleetEvent;

    public sealed record Disbanded(IReadOnlyList<long> PilotIds) : FleetEvent;

    public sealed record Changed(FleetMember Before, FleetMember After, bool OnlyMember) : FleetEvent;

    public sealed record MembersMoved(IReadOnlyList<Changed> Changes) : FleetEvent;

    public sealed record MoveFailed(long PilotId) : FleetEvent;

    public sealed record Hierarchy(long WingId, long? SquadId, bool Deleted, string? Name = null) : FleetEvent;

    public sealed record Options(FleetOptions Before, FleetOptions After) : FleetEvent;

    public sealed record Registration(bool Before, bool After, bool FreeMove, long? AutoJoinSquadId) : FleetEvent;

    public sealed record AdvertInvalidated : FleetEvent;

    public sealed record JoinRequest(FleetPilot Pilot) : FleetEvent;

    public sealed record JoinRequestRejected(long ReviewerId) : FleetEvent;

    public sealed record JoinRequestsChanged(IReadOnlyList<FleetPilot> Requests) : FleetEvent;

    public sealed record Motd(string Text) : FleetEvent;

    public sealed record Broadcast(FleetBroadcast Value) : FleetEvent;

    public sealed record Warp(FleetWarpOrder Order) : FleetEvent;

    public sealed record Regroup(FleetRegroupOrder Order) : FleetEvent;

    public sealed record StandingChanged(long SourceId, double Value) : FleetEvent;

    public sealed record Resync(FleetMember? Member) : FleetEvent;
}

public sealed record FleetDelivery(long FleetId, FleetEvent Event);

public enum FleetInvitationRejection
{
    // Build 3662168 evefleet.const fleetRejectionReasons keys.
    Timeout = 1,
    AlreadyInFleet = 2,
}

public enum FleetInviteRejection
{
    AlreadyInFleet,
    NotAllowed,
    NoPosition,
    FleetFull,
}

public sealed record FleetInviteBatchResult(IReadOnlyList<long> Invited, IReadOnlyDictionary<long, FleetInviteRejection> Rejected);

public interface ICooperativeFleets
{
    FleetAdvert? MyAdvert(long actor);
    FleetAdvert SetAdvert(long actor, FleetAdvertSettings settings);
    void RemoveAdvert(long actor);
    IReadOnlyList<FleetAdvert> AvailableAdverts(long actor, double security);
    bool ApplyToFleet(long actor, long fleet, double security, bool autoAccept = false);
    IReadOnlyList<FleetPilot> JoinRequests(long actor, long fleet);
    void RejectApplication(long actor, long fleet, long target);
    void Update(Guid session, FleetPilot? pilot);
    FleetIdentity? Identity(long actor);
    IReadOnlySet<long> MembersInFleet(long actor, IReadOnlyList<long> candidates);
    FleetMembership? Membership(long actor);
    FleetMembership? JoinMembership(long actor);
    IReadOnlyList<FleetPilot> Fleetmates(long actor);
    bool CanShareLoot(long actor, long owner, int system);
    IReadOnlyList<FleetDelivery> Drain(long actor);
    void NotifyStandingChanged(long pilotId, long sourceId, double value);
    CooperativeFleet Create(long actor);
    IReadOnlyList<FleetSetupOmission> LoadSetup(long actor, long fleet, string name);
    bool CanBind(long actor, long fleet);
    CooperativeFleet Read(long actor, long fleet);
    IReadOnlyList<FleetCompositionMember> Composition(long actor, long fleet);
    void Invite(long actor, long fleet, long target, FleetPlacement placement);
    void InviteWithContactPolicy(long actor, long fleet, long target, FleetPlacement placement, long approvedCostIsk);
    FleetInviteBatchResult InviteMany(long actor, long fleet, IReadOnlyList<long> targets, FleetPlacement placement, long approvedCostIsk);
    void Accept(long actor, long fleet);
    void Reject(long actor, long fleet, bool alreadyInFleet = false);
    void Leave(long actor, long fleet);
    void LeaveCurrent(long actor);
    void Kick(long actor, long fleet, long target);
    void Disband(long actor, long fleet);
    void Move(long actor, long fleet, long target, FleetPlacement placement);
    IReadOnlyList<long> MoveMany(long actor, long fleet, IReadOnlyList<long> targets, FleetPlacement placement);
    void MakeBoss(long actor, long fleet, long target);
    long CreateWing(long actor, long fleet);
    long CreateSquad(long actor, long fleet, long wing);
    void ChangeGroup(long actor, long fleet, long group, bool squad, string? name);
    void SetFreeMove(long actor, long fleet, bool enabled);
    int SetMaximumSize(long actor, long fleet, int size);
    void SetAutoJoinSquad(long actor, long fleet, long? squad);
    void SetMotd(long actor, long fleet, string text);
    void SetTakesWarp(long actor, long fleet, bool enabled);
    void SetAcceptsConduitJumps(long actor, long fleet, bool enabled);
    void SetAcceptsRegroup(long actor, long fleet, bool enabled);
    void Broadcast(
        long actor,
        long fleet,
        FleetBroadcastKind kind,
        FleetBroadcastScope scope,
        FleetBroadcastRange range,
        long? item,
        int? type
    );
    IReadOnlyList<FleetTargetTag> TargetTags(long actor);
    void TagTarget(long actor, long fleet, FleetTagTarget target, string? tag);
    void ValidateWarpFormation(long actor, FleetFormationSettings settings);
    void Warp(
        long actor,
        long fleet,
        long target,
        double range,
        SpacePosition? point,
        FleetWarpFormation? formation = null,
        IReadOnlyList<StaticSpaceObject>? landingObstacles = null
    );
    bool CanExecuteWarp(long actor, FleetWarpOrder order);
    void Regroup(long actor, long fleet);
    bool CanExecuteRegroup(long actor, FleetRegroupOrder order);
    void CancelMovementOrders(long actor);
}

public static class FleetRules
{
    // Build 3662168 menusvc: numeric tags and the native letter menu.
    public const string TargetTagAlphabet = "0123456789ABCDEFGHIJXYZ";
    public const long NoGroup = -1;
    public const int BossJob = 2;
    public const int MaximumMembers = 256;
    public const int MaximumWings = 25;
    public const int MaximumSquads = 25;
    public const int MaximumAdvertNameLength = 100;
    public const int MaximumAdvertDescriptionLength = 250;
    public const int MaximumAdvertEntities = 1000;
    public const int MaximumNameLength = 10;
    public const int MaximumMotdLength = 4000;
    public const int MaximumPendingEvents = 256;

    // Reuse the current world observer grid for fleet commands and bubble broadcasts.
    public const double CommandRange = NavigationDefinitions.MaximumTargetDistance;
    public const double MaximumWarpRange = 100000;
    public static readonly TimeSpan InvitationLifetime = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan ReconnectGrace = TimeSpan.FromMinutes(2); // Pinned evefleet.RECONNECT_TIMEOUT.
    public static readonly TimeSpan MovementOrderLifetime = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan BroadcastInterval = TimeSpan.FromSeconds(1);

    public static bool Subordinate(FleetMember commander, FleetMember member) =>
        commander.Pilot.Id == member.Pilot.Id
        || commander.Placement.Role == FleetRole.Commander
        || commander.Placement.Role == FleetRole.WingCommander
            && member.Placement.WingId == commander.Placement.WingId
            && member.Placement.Role > FleetRole.WingCommander
        || commander.Placement.Role == FleetRole.SquadCommander
            && member.Placement.SquadId == commander.Placement.SquadId
            && member.Placement.Role == FleetRole.Member;

    public static bool InCommandRange(FleetPilot commander, FleetPilot member) =>
        commander.SystemId == member.SystemId
        && commander.Position is { } from
        && member.Position is { } to
        && from.DistanceTo(to) <= CommandRange;
}
