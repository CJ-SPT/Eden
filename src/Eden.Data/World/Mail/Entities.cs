using System.Globalization;
using System.Text.Json;
using Eden.Gameplay.Mail;
using Eden.Gameplay.Notifications;
using Microsoft.EntityFrameworkCore;

namespace Eden.Data.World.Mail;

public sealed record SavedServerNotice(Guid RequestId, string PublishedBy, ServerNoticeContent Content, long? OpenedAt);

public sealed class SavedInboxNotification
{
    public long Id { get; set; }
    public InboxNotificationType Type { get; set; }
    public long SenderId { get; set; }
    public long ReceiverId { get; set; }
    public bool Processed { get; set; }
    public bool Deleted { get; set; }
    public long Created { get; set; }
    public double ContactLevel { get; set; }
    public string Message { get; set; } = "";
    public int? AllianceId { get; set; }

    public InboxNotification Snapshot() =>
        new(
            Id,
            Type,
            SenderId,
            ReceiverId,
            Processed,
            Deleted,
            Created,
            new(ContactLevel, Type == InboxNotificationType.ServerNews ? "" : Message),
            AllianceId,
            Type
                is >= InboxNotificationType.MilitiaMemberStandingWarning
                    and <= InboxNotificationType.MilitiaAllianceCeoStandingRemoval
                    or InboxNotificationType.MilitiaCorporationStandingRemoval
                    or InboxNotificationType.MilitiaCorporationStandingWarning
                    or InboxNotificationType.MilitiaAllianceStandingWarning
                    or InboxNotificationType.MilitiaAllianceStandingRemoval
                ? JsonSerializer.Deserialize<MilitiaStandingNotificationContent>(Message)
                : null,
            Type is >= InboxNotificationType.KillRightAvailable and <= InboxNotificationType.KillRightUnavailableOpen
                ? JsonSerializer.Deserialize<KillRightNotificationContent>(Message)
                : null
        )
        {
            AllianceMaintenanceBill =
                Type == InboxNotificationType.AllianceMaintenanceBill && Message.Length > 0
                    ? JsonSerializer.Deserialize<AllianceMaintenanceBillNotificationContent>(Message)
                    : null,
            SovereigntySelfDestruct = Type
                is >= InboxNotificationType.SovereigntySelfDestructRequested
                    and <= InboxNotificationType.SovereigntySelfDestructFinished
                ? JsonSerializer.Deserialize<SovereigntySelfDestructContent>(Message)
                : null,
            StructureDelivery =
                Type == InboxNotificationType.StructureItemsDelivered
                    ? JsonSerializer.Deserialize<StructureDeliveryContent>(Message)
                    : null,
            StarbaseFuelWarning =
                Type == InboxNotificationType.StarbaseFuelWarning ? JsonSerializer.Deserialize<StarbaseFuelWarningContent>(Message) : null,
            StructureOwnershipTransfer =
                Type == InboxNotificationType.StructureOwnershipTransferred
                    ? JsonSerializer.Deserialize<StructureOwnershipTransferContent>(Message)
                    : null,
            StructureReinforcement =
                Type == InboxNotificationType.StructureReinforcementChanged
                    ? JsonSerializer.Deserialize<StructureReinforcementNotice>(Message)
                    : null,
            OrbitalCombat = Type is InboxNotificationType.OrbitalAttacked or InboxNotificationType.OrbitalReinforced
                ? JsonSerializer.Deserialize<OrbitalCombatNotificationContent>(Message)
                : null,
            Skyhook = InboxRules.IsSkyhook(Type) ? JsonSerializer.Deserialize<SkyhookNotificationContent>(Message) : null,
            SkyhookRaid =
                Type == InboxNotificationType.SkyhookLinkStarted
                    ? JsonSerializer.Deserialize<SkyhookRaidNotificationContent>(Message)
                    : null,
            ExpertSystemTypeId = Type == InboxNotificationType.ExpertSystemExpired ? JsonSerializer.Deserialize<int>(Message) : null,
            ServerNotice = ReadServerNotice()?.Content,
            MissionOfferExpiration =
                Type == InboxNotificationType.MissionOfferExpired
                    ? JsonSerializer.Deserialize<MissionOfferExpirationContent>(Message)
                    : null,
            CorporationWar = InboxRules.IsWar(Type) ? JsonSerializer.Deserialize<CorporationWarNotificationContent>(Message) : null,
            MedalAward =
                Type == InboxNotificationType.CorporationMedalAwarded
                    ? JsonSerializer.Deserialize<MedalAwardNotificationContent>(Message)
                    : null,
            CorporationApplication = InboxRules.IsCorporationApplication(Type)
                ? JsonSerializer.Deserialize<CorporationApplicationNotificationContent>(Message)
                : null,
            OfficeRentalBill =
                Type == InboxNotificationType.OfficeRentalBill ? JsonSerializer.Deserialize<OfficeRentalBillNotice>(Message) : null,
            Hypernet = InboxRules.IsHypernet(Type) ? JsonSerializer.Deserialize<HypernetInboxContent>(Message) : null,
        };

    public SavedServerNotice? ReadServerNotice() =>
        Type == InboxNotificationType.ServerNews ? JsonSerializer.Deserialize<SavedServerNotice>(Message) : null;
}

public sealed class SavedMail
{
    public long Id { get; set; }

    // Historical headers may outlive their sender; mailbox ownership has its own FK.
    public long SenderId { get; set; }
    public long SentAt { get; set; }
    public long? ListId { get; set; }
    public long? OrganizationId { get; set; }
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public string RecipientsJson { get; set; } = "[]";

    public MailHeader Header() =>
        new(Id, SenderId, SentAt, JsonSerializer.Deserialize<long[]>(RecipientsJson)!, Subject)
        {
            ListId = ListId,
            OrganizationId = OrganizationId,
        };
}

public sealed class SavedMailChange
{
    public long Id { get; set; }
    public long PilotId { get; set; }
    public long MessageId { get; set; }
    public Guid Origin { get; set; }
    public MailChangeKind Kind { get; set; }
    public MailStatus Status { get; set; }
    public long Labels { get; set; }
    public long LabelId { get; set; }
}

[PrimaryKey(nameof(PilotId), nameof(MessageId))]
public sealed class SavedMailEntry
{
    public long PilotId { get; set; }
    public long MessageId { get; set; }
    public MailStatus Status { get; set; }
    public long Labels { get; set; }
    public bool Deleted { get; set; }

    public MailEntryState Snapshot() => new(MessageId, Status, Labels);
}

[PrimaryKey(nameof(PilotId), nameof(Id))]
public sealed class SavedMailLabel
{
    public long PilotId { get; set; }
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public int? Color { get; set; }

    public MailLabel Snapshot() => new(Id, Name, Color);
}

public sealed class SavedMailingList
{
    public long Id { get; set; }
    public long OwnerId { get; set; }
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public MailingListAccess DefaultAccess { get; set; }
    public MailingListRole DefaultRole { get; set; }
    public long MailCostIsk { get; set; }
    public bool Deleted { get; set; }
    public string? WelcomeTitle { get; set; }
    public string? WelcomeBody { get; set; }

    public MailingListInfo Info(MailingListRole role) => new(Id, new(Key, Name), role);
}

[PrimaryKey(nameof(ListId), nameof(EntityId))]
public sealed class SavedMailingListAccess
{
    public long ListId { get; set; }
    public long EntityId { get; set; }
    public MailingListAccess Access { get; set; }
}

public sealed class SavedMailingListChange
{
    public long Id { get; set; }
    public long PilotId { get; set; }
    public long ListId { get; set; }
    public Guid Origin { get; set; }
    public MailingListChangeKind Kind { get; set; }
    public MailingListRole Role { get; set; }
}

[PrimaryKey(nameof(ListId), nameof(PilotId))]
public sealed class SavedMailingListMember
{
    public long ListId { get; set; }
    public long PilotId { get; set; }
    public MailingListRole Role { get; set; }
}
