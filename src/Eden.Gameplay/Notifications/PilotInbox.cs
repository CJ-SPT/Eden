using Eden.Gameplay.Combat;
using Eden.Gameplay.FactionWarfare;

namespace Eden.Gameplay.Notifications;

public enum InboxNotificationType
{
    // Build 3662168 notifications.common.notificationconst.notificationTypeCharMedalMsg.
    CorporationMedalAwarded = 3,
    AllianceMaintenanceBill = 4,
    OfficeRentalBill = 10,

    // Build 3662168 eve.common.script.util.notificationconst.
    CorporationApplicationReceived = 16,
    CorporationApplicationDeclined = 17,
    CorporationApplicationOffered = 18,
    MilitiaCorporationStandingRemoval = 60,
    MilitiaCorporationStandingWarning = 62,

    // Build 3662168 notificationconst Agents communications.
    ResearchMissionAvailable = 70,
    MissionOfferExpired = 71,
    MissionTimedOut = 72,
    StorylineMissionAvailable = 73,
    StarbaseFuelWarning = 76,
    ContactAdded = 89,
    ContactEdited = 90,
    OrbitalAttacked = 93,
    OrbitalReinforced = 94,
    StructureOwnershipTransferred = 95,
    MilitiaAllianceStandingWarning = 96,
    MilitiaAllianceStandingRemoval = 97,
    WarMercenaryOffer = 102,
    WarSurrenderOffer = 103,
    WarSurrenderDeclined = 104,
    WarAllyOfferDeclined = 110,
    KillRightAvailable = 115,
    KillRightAvailableOpen = 116,
    KillRightEarned = 117,
    KillRightUsed = 118,
    KillRightUnavailable = 119,
    KillRightUnavailableOpen = 120,
    WarSurrenderAccepted = 123,
    WarOfferedToAlly = 126,
    WarAllyAccepted = 127,
    CorporationApplicationJoined = 128,
    CorporationApplicationOfferDeclined = 129,
    CorporationApplicationWithdrawn = 130,
    CorporationApplicationInvited = 139,
    CorporationApplicationDeclinedWithMessage = 142,
    SovereigntySelfDestructRequested = 167,
    SovereigntySelfDestructCancelled = 168,
    SovereigntySelfDestructFinished = 169,
    ServerNews = 171,

    // Build 3662168 eve.common.script.util.notificationconst.
    StructureItemsDelivered = 199,
    StructureReinforcementChanged = 209,
    WarMutualInvitation = 229,
    WarMutualRejected = 230,
    WarMutualAccepted = 231,
    WarDeclared = 232,
    WarMutualRetracted = 238,
    WarRetractedByConcord = 239,
    WarMercenaryOfferRetracted = 241,
    WarOfferToAllyRetracted = 242,
    HypernetOfferCreated = 243,
    HypernetOfferExpired = 244,
    HypernetOfferFinished = 245,
    ExpertSystemExpired = 253,

    // Build 3662168 notifications.common.notificationconst.
    SkyhookOnline = 281,
    SkyhookLostShields = 282,
    SkyhookUnderAttack = 283,
    SkyhookDestroyed = 284,
    SkyhookDeployed = 285,
    MilitiaMemberStandingWarning = 298,
    MilitiaCorporationCeoStandingWarning = 299,
    MilitiaAllianceCeoStandingWarning = 300,
    MilitiaMemberStandingRemoval = 301,
    MilitiaCorporationCeoStandingRemoval = 302,
    MilitiaAllianceCeoStandingRemoval = 303,
    SkyhookLinkStarted = 6030,
    SkyhookTheftVulnerabilityStarted = 6031,
}

// Build 3662168 notificationconst group IDs; group 13 is not assigned.
public enum InboxGroup
{
    Unread = 0,
    Agents = 1,
    Bills = 2,
    Corporation = 3,
    Miscellaneous = 4,
    Old = 5,
    Sovereignty = 6,
    Structures = 7,
    War = 8,
    Contacts = 9,
    Bounties = 10,
    Insurance = 11,
    Skills = 12,
    Official = 14,
    Raffle = 15,
    Insurgencies = 16,
    FactionWarfare = 17,
}

public sealed record ContactNotificationContent(double Level, string Message);

public sealed record MissionOfferExpirationContent(string Header, string Body);

public sealed record HypernetInboxContent(int TypeId, string OfferId, long TicketPrice, int TicketCount, long OwnerId, int StationId);

public sealed record KillRightNotificationContent(KillRight Right);

public sealed record MedalAwardNotificationContent(long MedalId, int CorporationId, string Reason);

public sealed record OfficeRentalBillNotice(int DebtorId, int CreditorId, long StructureId, long IssuedAt, long DueAt, long AmountCents);

public sealed record AllianceMaintenanceBillNotificationContent(long DueAt);

public sealed record SovereigntySelfDestructContent(
    int StructureTypeId,
    int SystemId,
    long? CharacterId = null,
    string? CorporationName = null,
    long? Deadline = null
);

public sealed record CorporationApplicationNotificationContent(
    long CharacterId,
    int CorporationId,
    string? ApplicationText,
    string? CustomMessage,
    long? InvitingCharacterId
);

public sealed record WarNegotiationNotificationContent(int FromOwnerId, int ToOwnerId, long ActorId, long AmountCents);

public sealed record CorporationWarNotificationContent(
    long WarId,
    int AttackerId,
    int DefenderId,
    long? StartsAt,
    long? EndsAt,
    long? HeadquartersId = null,
    int? HeadquartersTypeId = null,
    string? HeadquartersName = null
)
{
    public WarNegotiationNotificationContent? Negotiation { get; init; }
}

public sealed record StructureDeliveryQuantity(int TypeId, long Quantity);

public sealed record StarbaseFuelWarningContent(
    int TowerTypeId,
    int SystemId,
    int MoonId,
    int CorporationId,
    int? AllianceId,
    IReadOnlyList<StructureDeliveryQuantity> FuelNeeded
);

public sealed record StructureOwnershipTransferContent(
    long StructureId,
    int StructureTypeId,
    int SystemId,
    int ReceivingCorporationId,
    int PreviousCorporationId,
    long ActorId,
    string StructureName
);

public sealed record OrbitalCombatNotificationContent(
    int PlanetId,
    int PlanetTypeId,
    int TypeId,
    int SystemId,
    long AttackerId,
    int AttackerCorporationId,
    int? AttackerAllianceId,
    double ShieldLevel,
    long? ReinforceExitTime
);

public sealed record SkyhookRaidNotificationContent(
    long PlanetId,
    long CharacterId,
    long LinkStartedAt,
    int Reminder,
    int RemainingMinutes
);

public sealed record SkyhookAttackerNotificationContent(
    long CharacterId,
    int CorporationId,
    string CorporationName,
    int? AllianceId,
    string? AllianceName,
    HullDamage Health,
    bool Active
);

public sealed record SkyhookNotificationContent(long SkyhookId, int SystemId, long PlanetId, int PlanetTypeId)
{
    public SkyhookAttackerNotificationContent? Attack { get; init; }
    public long? ReinforcedUntil { get; init; }
    public long? VulnerableDuration { get; init; }
    public int? OwnerCorporationId { get; init; }
    public string? OwnerCorporationName { get; init; }
    public long? OnlineAt { get; init; }
}

public sealed record StructureReinforcementNoticeEntry(long StructureId, string Name, int TypeId);

public sealed record StructureReinforcementNotice(StructureReinforcementNoticeEntry[] Structures, int Weekday, int Hour, long AppliesAt);

public sealed record StructureDeliveryContent(
    long StructureId,
    int StructureTypeId,
    int SystemId,
    StructureDeliveryQuantity[] Types,
    long[] ItemIds
);

public sealed record MilitiaStandingNotificationContent(
    long CharacterId,
    int CorporationId,
    int? AllianceId,
    MilitiaFaction Faction,
    double RequiredStanding,
    double Standing,
    long? WarningDuration
);

public sealed record InboxNotification(
    long Id,
    InboxNotificationType Type,
    long SenderId,
    long ReceiverId,
    bool Processed,
    bool Deleted,
    long Created,
    ContactNotificationContent Content,
    int? AllianceId = null,
    MilitiaStandingNotificationContent? MilitiaStanding = null,
    KillRightNotificationContent? KillRight = null
)
{
    public StructureDeliveryContent? StructureDelivery { get; init; }
    public StarbaseFuelWarningContent? StarbaseFuelWarning { get; init; }
    public StructureOwnershipTransferContent? StructureOwnershipTransfer { get; init; }
    public StructureReinforcementNotice? StructureReinforcement { get; init; }
    public OrbitalCombatNotificationContent? OrbitalCombat { get; init; }
    public SkyhookNotificationContent? Skyhook { get; init; }
    public SkyhookRaidNotificationContent? SkyhookRaid { get; init; }
    public AllianceMaintenanceBillNotificationContent? AllianceMaintenanceBill { get; init; }
    public SovereigntySelfDestructContent? SovereigntySelfDestruct { get; init; }
    public int? ExpertSystemTypeId { get; init; }
    public ServerNoticeContent? ServerNotice { get; init; }
    public CorporationWarNotificationContent? CorporationWar { get; init; }
    public MedalAwardNotificationContent? MedalAward { get; init; }
    public MissionOfferExpirationContent? MissionOfferExpiration { get; init; }
    public CorporationApplicationNotificationContent? CorporationApplication { get; init; }
    public OfficeRentalBillNotice? OfficeRentalBill { get; init; }
    public HypernetInboxContent? Hypernet { get; init; }
}

public sealed record InboxQuery(long AfterId = 0, InboxGroup? Group = null, bool UnreadOnly = false);

public sealed record InboxChanges(long Cursor, IReadOnlyList<InboxNotification> Items, bool More);

public interface IPilotInbox
{
    long Revision { get; }
    long Observe(long pilotId);
    InboxChanges Changes(long pilotId, long after);
    IReadOnlyList<InboxNotification> Read(long pilotId, InboxQuery query);
    void MarkRead(long pilotId, IReadOnlyList<long> ids);
    void MarkGroupRead(long pilotId, InboxGroup? group);
    void Delete(long pilotId, IReadOnlyList<long> ids);
    void DeleteGroup(long pilotId, InboxGroup? group);
}

public static class InboxRules
{
    public static bool IsSkyhook(InboxNotificationType type) =>
        type
            is >= InboxNotificationType.SkyhookOnline
                and <= InboxNotificationType.SkyhookDeployed
                or InboxNotificationType.SkyhookTheftVulnerabilityStarted;

    // Native appConst.notificationsMaxUpdated and contactManagementWindow's edit.
    public const int MaximumUpdated = 100;
    public const int MaximumMessageLength = 120;
    public const int DeliveryBatchSize = 256;

    public static bool IsHypernet(InboxNotificationType type) =>
        type is >= InboxNotificationType.HypernetOfferCreated and <= InboxNotificationType.HypernetOfferFinished;

    public static bool IsCorporationApplication(InboxNotificationType type) =>
        type
            is >= InboxNotificationType.CorporationApplicationReceived
                and <= InboxNotificationType.CorporationApplicationOffered
                or >= InboxNotificationType.CorporationApplicationJoined
                and <= InboxNotificationType.CorporationApplicationWithdrawn
                or InboxNotificationType.CorporationApplicationInvited
                or InboxNotificationType.CorporationApplicationDeclinedWithMessage;

    public static bool IsWar(InboxNotificationType type) =>
        type
            is >= InboxNotificationType.WarMutualInvitation
                and <= InboxNotificationType.WarDeclared
                or InboxNotificationType.WarMutualRetracted
                or InboxNotificationType.WarRetractedByConcord
                or (>= InboxNotificationType.WarMercenaryOffer and <= InboxNotificationType.WarSurrenderDeclined)
                or InboxNotificationType.WarAllyOfferDeclined
                or InboxNotificationType.WarSurrenderAccepted
                or InboxNotificationType.WarOfferedToAlly
                or InboxNotificationType.WarAllyAccepted
                or InboxNotificationType.WarMercenaryOfferRetracted
                or InboxNotificationType.WarOfferToAllyRetracted;

    public static void CheckMessage(string message)
    {
        if (message.Length > MaximumMessageLength || message.Any(char.IsControl))
        {
            throw new InvalidDataException("Contact notification messages may contain up to 120 characters without control characters.");
        }
    }

    public static void CheckIds(IReadOnlyList<long> ids)
    {
        if (ids.Count > MaximumUpdated || ids.Any(id => id <= 0))
        {
            throw new InvalidDataException("Select at most one hundred valid notification IDs.");
        }
    }

    public static void CheckGroup(InboxGroup? group)
    {
        if (group.HasValue && !Enum.IsDefined(group.Value))
        {
            throw new InvalidDataException("Unknown notification group.");
        }
    }
}
