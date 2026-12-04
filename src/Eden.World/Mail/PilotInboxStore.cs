using System.Text.Json;
using Eden.Data.World.Alliances;
using Eden.Data.World.Characters;
using Eden.Data.World.Mail;
using Eden.Gameplay.Notifications;
using Eden.Infrastructure.Registration;
using Eden.World.Characters;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Mail;

[Injectable(InjectionType.Singleton)]
internal sealed class InboxChangeSignal
{
    private long _revision;
    public long Revision => Interlocked.Read(ref _revision);

    public void Publish() => Interlocked.Increment(ref _revision);
}

[Injectable]
internal sealed class PilotInboxStore(WorldDatabase database, InboxChangeSignal signal) : IPilotInbox
{
    public long Revision => signal.Revision + (LiveWorld.Find(database.Path)?.InboxRevision ?? 0);

    internal static void PublishResident(WorldAction world)
    {
        if (LiveWorld.Find(world.WorldPath) is { } live)
        {
            world.AfterCommit(live.PublishInbox);
        }
    }

    internal static void AddContact(
        WorldAction world,
        long sender,
        long receiver,
        bool added,
        double level,
        string message,
        long time,
        long approvedContactCostIsk
    )
    {
        InboxRules.CheckMessage(message);
        if (
            world.Set<SavedBlockedContact>().Find(receiver, sender) is not null
            || world.Set<SavedBlockedContact>().Find(sender, receiver) is not null
        )
        {
            throw new InvalidDataException("A blocked pilot cannot receive this contact notification.");
        }
        MailContactPolicyStore.Charge(world, sender, [receiver], approvedContactCostIsk, time);
        world.Add(
            new SavedInboxNotification
            {
                Type = added ? InboxNotificationType.ContactAdded : InboxNotificationType.ContactEdited,
                SenderId = sender,
                ReceiverId = receiver,
                Created = time,
                ContactLevel = level,
                Message = message,
            }
        );
    }

    internal static void AddStructureDelivery(
        WorldAction world,
        long sender,
        long receiver,
        StructureDeliveryContent delivery,
        long time
    ) =>
        world.Add(
            new SavedInboxNotification
            {
                Type = InboxNotificationType.StructureItemsDelivered,
                SenderId = sender,
                ReceiverId = receiver,
                Created = time,
                Message = JsonSerializer.Serialize(delivery),
            }
        );

    internal static void AddExpiredExpertSystem(WorldAction world, long pilotId, int typeId, long expiresAt) =>
        world.Add(
            new SavedInboxNotification
            {
                Type = InboxNotificationType.ExpertSystemExpired,
                ReceiverId = pilotId,
                Created = expiresAt,
                Message = JsonSerializer.Serialize(typeId),
            }
        );

    internal static void AddAgentNotice(WorldAction world, long sender, long receiver, long time, InboxNotificationType type)
    {
        world.Add(
            new SavedInboxNotification
            {
                Type = type,
                SenderId = sender,
                ReceiverId = receiver,
                Created = time,
                Message =
                    type == InboxNotificationType.MissionOfferExpired
                        ? JsonSerializer.Serialize(
                            new MissionOfferExpirationContent("Mission offer expired", "The time to accept my mission offer has passed.")
                        )
                        : "",
            }
        );
        PublishResident(world);
    }

    internal static void AddSkyhookNotice(
        WorldAction world,
        long sender,
        long receiver,
        long time,
        InboxNotificationType type,
        SkyhookNotificationContent content
    ) => AddSkyhookNotification(world, sender, receiver, time, type, JsonSerializer.Serialize(content));

    internal static void AddSkyhookRaidNotice(WorldAction world, long receiver, long time, SkyhookRaidNotificationContent content) =>
        AddSkyhookNotification(
            world,
            content.CharacterId,
            receiver,
            time,
            InboxNotificationType.SkyhookLinkStarted,
            JsonSerializer.Serialize(content)
        );

    private static void AddSkyhookNotification(
        WorldAction world,
        long sender,
        long receiver,
        long time,
        InboxNotificationType type,
        string data
    ) =>
        world.Add(
            new SavedInboxNotification
            {
                Type = type,
                SenderId = sender,
                ReceiverId = receiver,
                Created = time,
                Message = data,
            }
        );

    private static void CheckPilot(WorldAction world, long id)
    {
        if (!world.PilotExists(id))
        {
            throw new InvalidDataException("Unknown notification recipient.");
        }
    }

    private static IQueryable<SavedInboxNotification> Visible(WorldAction world, long pilot, InboxGroup? group = null)
    {
        InboxRules.CheckGroup(group);
        var rows = world.Filter<SavedInboxNotification>(n => n.ReceiverId == pilot && !n.Deleted);
        return group switch
        {
            null => rows,
            InboxGroup.Unread => rows.Where(n => !n.Processed),
            InboxGroup.Agents => rows.Where(n =>
                n.Type >= InboxNotificationType.ResearchMissionAvailable && n.Type <= InboxNotificationType.StorylineMissionAvailable
            ),
            InboxGroup.Contacts => rows.Where(n =>
                n.Type == InboxNotificationType.ContactAdded || n.Type == InboxNotificationType.ContactEdited
            ),
            InboxGroup.Bills => rows.Where(n =>
                n.Type == InboxNotificationType.AllianceMaintenanceBill || n.Type == InboxNotificationType.OfficeRentalBill
            ),
            InboxGroup.Corporation => rows.Where(n =>
                n.Type == InboxNotificationType.CorporationMedalAwarded
                || n.Type >= InboxNotificationType.CorporationApplicationReceived
                    && n.Type <= InboxNotificationType.CorporationApplicationOffered
                || n.Type >= InboxNotificationType.CorporationApplicationJoined
                    && n.Type <= InboxNotificationType.CorporationApplicationWithdrawn
                || n.Type == InboxNotificationType.CorporationApplicationInvited
                || n.Type == InboxNotificationType.CorporationApplicationDeclinedWithMessage
            ),
            InboxGroup.War => rows.Where(n =>
                (n.Type >= InboxNotificationType.WarMutualInvitation && n.Type <= InboxNotificationType.WarDeclared)
                || n.Type == InboxNotificationType.WarMutualRetracted
                || n.Type == InboxNotificationType.WarRetractedByConcord
                || (n.Type >= InboxNotificationType.WarMercenaryOffer && n.Type <= InboxNotificationType.WarSurrenderDeclined)
                || n.Type == InboxNotificationType.WarAllyOfferDeclined
                || n.Type == InboxNotificationType.WarSurrenderAccepted
                || n.Type == InboxNotificationType.WarOfferedToAlly
                || n.Type == InboxNotificationType.WarAllyAccepted
                || n.Type == InboxNotificationType.WarMercenaryOfferRetracted
                || n.Type == InboxNotificationType.WarOfferToAllyRetracted
            ),
            InboxGroup.Structures => rows.Where(n =>
                n.Type == InboxNotificationType.StarbaseFuelWarning
                || n.Type == InboxNotificationType.OrbitalAttacked
                || n.Type == InboxNotificationType.OrbitalReinforced
                || n.Type == InboxNotificationType.StructureOwnershipTransferred
                || n.Type == InboxNotificationType.StructureReinforcementChanged
                || n.Type >= InboxNotificationType.SkyhookOnline && n.Type <= InboxNotificationType.SkyhookDeployed
                || n.Type == InboxNotificationType.SkyhookLinkStarted
                || n.Type == InboxNotificationType.SkyhookTheftVulnerabilityStarted
            ),
            InboxGroup.Sovereignty => rows.Where(n =>
                n.Type >= InboxNotificationType.SovereigntySelfDestructRequested
                && n.Type <= InboxNotificationType.SovereigntySelfDestructFinished
            ),
            InboxGroup.Miscellaneous => rows.Where(n =>
                n.Type == InboxNotificationType.StructureItemsDelivered
                || n.Type == InboxNotificationType.ExpertSystemExpired
                || n.Type >= InboxNotificationType.KillRightAvailable && n.Type <= InboxNotificationType.KillRightUnavailableOpen
            ),
            InboxGroup.FactionWarfare => rows.Where(n =>
                n.Type >= InboxNotificationType.MilitiaMemberStandingWarning
                    && n.Type <= InboxNotificationType.MilitiaAllianceCeoStandingRemoval
                || n.Type == InboxNotificationType.MilitiaCorporationStandingRemoval
                || n.Type == InboxNotificationType.MilitiaCorporationStandingWarning
                || n.Type == InboxNotificationType.MilitiaAllianceStandingWarning
                || n.Type == InboxNotificationType.MilitiaAllianceStandingRemoval
            ),
            InboxGroup.Official => rows.Where(n => n.Type == InboxNotificationType.ServerNews),
            InboxGroup.Raffle => rows.Where(n =>
                n.Type >= InboxNotificationType.HypernetOfferCreated && n.Type <= InboxNotificationType.HypernetOfferFinished
            ),
            // Other notification families have no server producers yet.
            _ => rows.Where(n => false),
        };
    }

    private static IQueryable<SavedInboxNotification> Deliverable(WorldAction world, long pilotId) =>
        world is EconomyTransaction
            ? world.Filter<SavedInboxNotification>(n =>
                n.ReceiverId == pilotId
                || n.SenderId == pilotId
                    && (n.Type == InboxNotificationType.KillRightEarned || n.Type == InboxNotificationType.KillRightUsed)
            )
            : world.Filter<SavedInboxNotification>(n => n.ReceiverId == pilotId);

    private static InboxNotification Snapshot(WorldAction world, SavedInboxNotification row)
    {
        InboxNotification notification = row.Snapshot();
        if (
            notification.Type != InboxNotificationType.AllianceMaintenanceBill
            || notification.AllianceMaintenanceBill is not null
            || notification.AllianceId is not int alliance
        )
        {
            return notification;
        }
        long? dueAt = world
            .Filter<SavedAllianceBill>(bill => bill.AllianceId == alliance && bill.IssuedAt == notification.Created)
            .Select(bill => (long?)bill.DueAt)
            .SingleOrDefault();
        return dueAt is long value
            ? notification with
            {
                AllianceMaintenanceBill = new AllianceMaintenanceBillNotificationContent(value),
            }
            : notification;
    }

    public long Observe(long pilotId)
    {
        return WorldActionScope.Inspect<long>(
            database,
            world =>
            {
                CheckPilot(world, pilotId);
                return Deliverable(world, pilotId).Select(n => (long?)n.Id).Max() ?? 0;
            }
        );
    }

    public InboxChanges Changes(long pilotId, long after)
    {
        if (after < 0)
        {
            throw new InvalidDataException("Invalid notification delivery cursor.");
        }
        return WorldActionScope.Inspect<InboxChanges>(
            database,
            world =>
            {
                CheckPilot(world, pilotId);
                // Include tombstones/read rows in the cursor stream so they cannot be
                // reannounced as new unread notifications after a client mutation.
                var rows = Deliverable(world, pilotId)
                    .Where(n => n.Id > after)
                    .OrderBy(n => n.Id)
                    .Take(InboxRules.DeliveryBatchSize + 1)
                    .AsEnumerable()
                    .Select(n => Snapshot(world, n))
                    .ToArray();
                var batch = rows.Take(InboxRules.DeliveryBatchSize).ToArray();
                return new InboxChanges(batch.LastOrDefault()?.Id ?? after, batch, rows.Length > batch.Length);
            }
        );
    }

    public IReadOnlyList<InboxNotification> Read(long pilotId, InboxQuery query)
    {
        if (query.AfterId < 0)
        {
            throw new InvalidDataException("Invalid notification history cutoff.");
        }
        return WorldActionScope.Inspect<IReadOnlyList<InboxNotification>>(
            database,
            world =>
            {
                CheckPilot(world, pilotId);
                var rows = Visible(world, pilotId, query.Group).Where(n => n.Id > query.AfterId);
                if (query.UnreadOnly)
                {
                    rows = rows.Where(n => !n.Processed);
                }
                return rows.OrderByDescending(n => n.Created)
                    .ThenByDescending(n => n.Id)
                    .AsEnumerable()
                    .Select(n => Snapshot(world, n))
                    .ToArray();
            }
        );
    }

    private void Selected(long pilot, IReadOnlyList<long> ids, bool delete)
    {
        InboxRules.CheckIds(ids);
        using var transaction = new WorldActionScope(database, TransactionParticipants.None);
        var world = transaction.World;
        CheckPilot(world, pilot);
        var rows = world.Filter<SavedInboxNotification>(n => n.ReceiverId == pilot && ids.Contains(n.Id)).ToArray();
        if (rows.Length != ids.Distinct().Count())
        {
            throw new InvalidDataException("Select notifications belonging to your selected pilot.");
        }
        foreach (var row in rows)
        {
            if (delete)
            {
                row.Deleted = true;
            }
            else if (!row.Deleted)
            {
                row.Processed = true;
            }
        }
        world.SaveChanges();
        transaction.Commit();
    }

    public void MarkRead(long pilotId, IReadOnlyList<long> ids) => Selected(pilotId, ids, false);

    public void Delete(long pilotId, IReadOnlyList<long> ids) => Selected(pilotId, ids, true);

    private void Group(long pilot, InboxGroup? group, bool delete)
    {
        using var transaction = new WorldActionScope(database, TransactionParticipants.None);
        var world = transaction.World;
        CheckPilot(world, pilot);
        foreach (var row in Visible(world, pilot, group))
        {
            if (delete)
            {
                row.Deleted = true;
            }
            else
            {
                row.Processed = true;
            }
        }
        transaction.Commit();
    }

    public void MarkGroupRead(long pilotId, InboxGroup? group) => Group(pilotId, group, false);

    public void DeleteGroup(long pilotId, InboxGroup? group) => Group(pilotId, group, true);
}
