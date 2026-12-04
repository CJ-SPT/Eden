using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Notifications;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Corporations;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Structures;

namespace Eden.Protocol.Notifications;

[Injectable(InjectionType.Scoped)]
internal sealed class InboxHandler(IPilotInbox inbox, IPilotInventory inventory) : ISelectedPilotCallHandler
{
    private long? _pilot;
    private long _cursor;
    private long _revision;
    private bool _more;
    private readonly HashSet<long> _fetched = [];
    public bool IsMonitoring => _pilot.HasValue;

    public void Enter(PilotCallContext context)
    {
        if (_pilot == context.Pilot.PilotId)
        {
            return;
        }
        _revision = inbox.Revision;
        _cursor = inbox.Observe(context.Pilot.PilotId);
        _pilot = context.Pilot.PilotId;
        _more = false;
        _fetched.Clear();
    }

    public void Reset()
    {
        _pilot = null;
        _more = false;
        _fetched.Clear();
    }

    public void Advance(PilotCallContext context)
    {
        if (!context.Selected)
        {
            Reset();
            return;
        }
        Enter(context);
        long revision = inbox.Revision;
        if (!_more && revision == _revision)
        {
            return;
        }
        var batch = inbox.Changes(context.Pilot.PilotId, _cursor);
        var pilot = context.Pilot;
        HashSet<long>? deliveredItems = null;
        bool decorationChanged = false;
        bool billsChanged = false;
        bool corporationStructuresChanged = false;
        foreach (var notification in batch.Items)
        {
            if (notification.KillRight is { Right: var right })
            {
                switch (notification.Type)
                {
                    case InboxNotificationType.KillRightEarned:
                        context.Notifications.Add(new KillRightCreated(right));
                        break;
                    case InboxNotificationType.KillRightUsed:
                        context.Notifications.Add(new KillRightUsed(right));
                        break;
                    case InboxNotificationType.KillRightAvailable:
                    case InboxNotificationType.KillRightAvailableOpen:
                        context.Notifications.Add(new KillRightListed(right.Id));
                        break;
                }
            }
            bool fetched = _fetched.Remove(notification.Id);
            if (notification.ReceiverId == _pilot && notification.MedalAward is not null)
            {
                decorationChanged = true;
            }
            if (notification.ReceiverId == _pilot && notification.OfficeRentalBill is not null && !notification.Deleted)
            {
                billsChanged = true;
            }
            if (
                notification.StructureOwnershipTransfer is { } transfer
                && transfer.ActorId != pilot.PilotId
                && (pilot.CorpId == transfer.PreviousCorporationId || pilot.CorpId == transfer.ReceivingCorporationId)
            )
            {
                corporationStructuresChanged = true;
            }
            // Earned and used events also invalidate the target's client cache. The inbox row belongs to the right owner.
            if (notification.ReceiverId == _pilot && !fetched && !notification.Processed && !notification.Deleted)
            {
                context.Notifications.Add(new InboxNotificationReceived(notification));
            }
            if (
                pilot.InStructure
                && notification.ReceiverId == pilot.PilotId
                && notification.SenderId != pilot.PilotId
                && notification.StructureDelivery is { } delivery
                && delivery.StructureId == pilot.DockedLocationId
            )
            {
                (deliveredItems ??= []).UnionWith(delivery.ItemIds);
            }
        }
        if (decorationChanged)
        {
            context.Notifications.Add(new DecorationIssued());
        }
        if (billsChanged)
        {
            context.Notifications.Add(new CorporationBillsChanged());
        }
        if (corporationStructuresChanged)
        {
            context.Notifications.Add(new StructureCorporationDirectoryChanged());
        }
        if (deliveredItems is { Count: > 0 })
        {
            foreach (var item in inventory.List(pilot.PilotId, pilot.DockedLocationId))
            {
                if (
                    item.OwnerId == pilot.PilotId
                    && item.FlagId == (int)InventoryFlag.StructureDeliveries
                    && deliveredItems.Contains(item.Id)
                )
                {
                    InventoryChangesWire.NotifyItemChange(context, new(item, null), beforeFlight: true);
                }
            }
        }
        _cursor = batch.Cursor;
        _revision = revision;
        _more = batch.More;
    }

    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (
            service != "notificationMgr"
            || method
                is not (
                    "GetAllNotifications"
                    or "GetUnprocessed"
                    or "GetByGroupID"
                    or "MarkAsProcessed"
                    or "MarkAllAsProcessed"
                    or "MarkGroupAsProcessed"
                    or "DeleteNotifications"
                    or "DeleteAllNotifications"
                    or "DeleteGroupNotifications"
                )
        )
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            Enter(context);
            if (
                keywords is { Count: > 0 }
                && (method != "GetAllNotifications" || keywords.Count != 1 || !keywords.ContainsKey("fromID") || args.Length != 0)
            )
            {
                throw new InvalidDataException("Unexpected notification arguments.");
            }
            long pilot = context.Pilot.PilotId;
            switch (method, args)
            {
                case ("GetAllNotifications", [] or [_]):
                    object? cutoff = args.Length == 1 ? args[0] : keywords?.GetValueOrDefault("fromID");
                    long after = cutoff switch
                    {
                        null => 0,
                        long id when id >= 0 => id,
                        _ => throw new InvalidDataException("Choose a valid notification history cutoff."),
                    };
                    return Rows(pilot, new(AfterId: after));
                case ("GetUnprocessed", []):
                    return Rows(pilot, new(UnreadOnly: true));
                case ("GetByGroupID", [long group]):
                    return Rows(pilot, new(Group: Group(group)));
                case ("MarkAsProcessed", [var ids]):
                    inbox.MarkRead(pilot, Ids(ids));
                    return PilotCallResult.None;
                case ("MarkAllAsProcessed", []):
                    inbox.MarkGroupRead(pilot, null);
                    return PilotCallResult.None;
                case ("MarkGroupAsProcessed", [long group]):
                    inbox.MarkGroupRead(pilot, Group(group));
                    return PilotCallResult.None;
                case ("DeleteNotifications", [var ids]):
                    inbox.Delete(pilot, Ids(ids));
                    return PilotCallResult.None;
                case ("DeleteAllNotifications", []):
                    inbox.DeleteGroup(pilot, null);
                    return PilotCallResult.None;
                case ("DeleteGroupNotifications", [long group]):
                    inbox.DeleteGroup(pilot, Group(group));
                    return PilotCallResult.None;
                default:
                    throw new InvalidDataException("Invalid notification request.");
            }
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private BlueList<InboxNotificationReply> Rows(long pilot, InboxQuery query)
    {
        var notifications = inbox.Read(pilot, query);
        // A history/unread fetch can win the race with the periodic push. Do not
        // insert those same IDs into the client's caches a second time.
        foreach (var notification in notifications.Where(n => n.Id > _cursor))
        {
            _fetched.Add(notification.Id);
        }
        return new(notifications.Select(n => new InboxNotificationReply(n)).ToArray());
    }

    private static InboxGroup Group(long value) =>
        value is >= int.MinValue and <= int.MaxValue && Enum.IsDefined((InboxGroup)value)
            ? (InboxGroup)value
            : throw new InvalidDataException("Unknown notification group.");

    private static IReadOnlyList<long> Ids(object? value) =>
        value is List<object?> list && list.Count <= InboxRules.MaximumUpdated && list.All(id => id is long and > 0)
            ? list.Cast<long>().ToArray()
            : throw new InvalidDataException("Select a list of at most one hundred notification IDs.");
}

internal sealed record InboxContactData(ContactNotificationContent Content) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?> { ["level"] = Content.Level, ["message"] = new BlueUnicode(Content.Message) };
}

internal sealed record InboxExpertSystemData(int TypeId) : BlueModel
{
    public override object ToBlue() => new Dictionary<string, object?> { ["typeID"] = TypeId };
}

internal sealed record InboxCorporationWarData(InboxNotificationType Type, CorporationWarNotificationContent Content, long CreatedAt)
    : BlueModel
{
    public override object ToBlue()
    {
        if (Content.Negotiation is { } offer)
        {
            return Negotiation(offer);
        }
        var fields = new Dictionary<string, object?> { ["declaredByID"] = Content.AttackerId, ["againstID"] = Content.DefenderId };
        if (Content.WarId > 0)
        {
            fields["warID"] = Content.WarId;
        }
        if (Type == InboxNotificationType.WarMutualInvitation)
        {
            fields["expireTimeStamp"] = CreatedAt + CorporationWarRules.InvitationLifetime;
        }
        else if (Type == InboxNotificationType.WarMutualAccepted)
        {
            fields["time"] = CreatedAt + CorporationWarRules.Warmup;
        }
        if (Content.StartsAt is long start)
        {
            fields["timeDeclared"] = CreatedAt;
            fields["timeStarted"] = start;
            fields["delayHours"] = (int)((start - CreatedAt) / TimeSpan.TicksPerHour);
            fields["hostileState"] = 0;
            fields["cost"] = Content.HeadquartersId is null ? 0 : CorporationWarRules.WeeklyFeeCents / MarketDefinitions.CentsPerIsk;
        }
        if (Content.HeadquartersId is long headquarters && Content.HeadquartersTypeId is int type)
        {
            fields["warHQ"] = new BlueUnicode(Content.HeadquartersName ?? "");
            fields["warHQ_IdType"] = new object?[] { headquarters, type };
        }
        if (Content.EndsAt is long end)
        {
            fields["endDate"] = end;
        }
        return fields;
    }

    private Dictionary<string, object?> Negotiation(WarNegotiationNotificationContent offer)
    {
        double amount = (double)offer.AmountCents / MarketDefinitions.CentsPerIsk;
        return Type switch
        {
            InboxNotificationType.WarMercenaryOffer or InboxNotificationType.WarMercenaryOfferRetracted => new()
            {
                ["mercID"] = offer.FromOwnerId,
                ["defenderID"] = Content.DefenderId,
                ["aggressorID"] = Content.AttackerId,
                ["iskValue"] = amount,
            },
            InboxNotificationType.WarOfferedToAlly or InboxNotificationType.WarOfferToAllyRetracted => new()
            {
                ["allyID"] = offer.FromOwnerId,
                ["defenderID"] = Content.DefenderId,
                ["enemyID"] = Content.AttackerId,
                ["charID"] = offer.ActorId,
                ["iskValue"] = amount,
            },
            InboxNotificationType.WarAllyOfferDeclined => new()
            {
                ["defenderID"] = Content.DefenderId,
                ["aggressorID"] = Content.AttackerId,
                ["allyID"] = offer.FromOwnerId,
                ["charID"] = offer.ActorId,
            },
            InboxNotificationType.WarAllyAccepted => new()
            {
                ["allyID"] = offer.FromOwnerId,
                ["enemyID"] = Content.AttackerId,
                ["charID"] = offer.ActorId,
                ["iskValue"] = amount,
                ["time"] = CreatedAt,
            },
            InboxNotificationType.WarSurrenderOffer => new()
            {
                ["ownerID1"] = offer.FromOwnerId,
                ["ownerID2"] = offer.ToOwnerId,
                ["iskValue"] = amount,
            },
            InboxNotificationType.WarSurrenderDeclined => new() { ["ownerID"] = offer.ToOwnerId, ["iskValue"] = amount },
            _ => new()
            {
                ["entityID"] = offer.ToOwnerId,
                ["offeringID"] = offer.FromOwnerId,
                ["charID"] = offer.ActorId,
                ["iskValue"] = amount,
                ["endDate"] = Content.EndsAt,
            },
        };
    }
}

internal sealed record InboxNotificationReply(InboxNotification Notification) : BlueModel
{
    internal static BlueModel Data(InboxNotification notification) =>
        notification.ServerNotice is { } news ? new InboxServerNewsData(notification.Id, news)
        : notification.MilitiaStanding is { } militia ? new InboxMilitiaStandingData(notification.Type, militia)
        : notification.SovereigntySelfDestruct is { } selfDestruct ? new InboxSovereigntySelfDestructData(selfDestruct)
        : notification.AllianceId is int alliance ? new InboxAllianceData(alliance, notification.AllianceMaintenanceBill?.DueAt)
        : notification.KillRight is { } killRight ? new InboxKillRightData(notification.Type, notification.SenderId, killRight.Right)
        : notification.StructureDelivery is { } delivery ? new InboxStructureDeliveryData(notification.SenderId, delivery)
        : notification.StarbaseFuelWarning is { } fuel ? new InboxStarbaseFuelWarningData(fuel)
        : notification.StructureOwnershipTransfer is { } transfer ? new InboxStructureOwnershipTransferData(transfer)
        : notification.StructureReinforcement is { } reinforcement ? new InboxStructureReinforcementData(reinforcement)
        : notification.OrbitalCombat is { } orbital ? new InboxOrbitalCombatData(orbital)
        : notification.Skyhook is { } skyhook ? new InboxSkyhookData(notification.Type, skyhook, notification.Created)
        : notification.SkyhookRaid is { } raid ? new InboxSkyhookRaidData(raid)
        : notification.ExpertSystemTypeId is int typeId ? new InboxExpertSystemData(typeId)
        : notification.Hypernet is { } hypernet ? new InboxHypernetData(hypernet)
        : notification.CorporationWar is { } war ? new InboxCorporationWarData(notification.Type, war, notification.Created)
        : notification.OfficeRentalBill is { } officeBill ? new InboxOfficeRentalBillData(officeBill)
        : notification.MedalAward is { } medal ? new InboxMedalAwardData(medal)
        : notification.MissionOfferExpiration is { } expiration ? new InboxMissionOfferExpirationData(expiration)
        : notification.Type
            is InboxNotificationType.ResearchMissionAvailable
                or InboxNotificationType.MissionTimedOut
                or InboxNotificationType.StorylineMissionAvailable
            ? BlueEmpty.Dictionary
        : notification.CorporationApplication is { } application ? new InboxCorporationApplicationData(application)
        : new InboxContactData(notification.Content);

    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["notificationID"] = Notification.Id,
                ["typeID"] = (int)Notification.Type,
                ["senderID"] = Notification.SenderId,
                ["receiverID"] = Notification.ReceiverId,
                ["processed"] = Notification.Processed,
                ["created"] = Notification.Created,
                ["data"] = Data(Notification),
            }
        );
}

internal sealed record InboxStarbaseFuelWarningData(StarbaseFuelWarningContent Content) : BlueModel
{
    // Build 3662168 notificationUtil.FormatTowerResourceAlertNotification and localization IDs 236001 and 236813–236816.
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["typeID"] = Content.TowerTypeId,
            ["solarSystemID"] = Content.SystemId,
            ["moonID"] = Content.MoonId,
            ["corpID"] = Content.CorporationId,
            ["allianceID"] = Content.AllianceId,
            ["wants"] = new BlueList<InboxStarbaseFuelQuantity>(
                Content.FuelNeeded.Select(item => new InboxStarbaseFuelQuantity(item)).ToArray()
            ),
        };
}

internal sealed record InboxStarbaseFuelQuantity(StructureDeliveryQuantity Fuel) : BlueModel
{
    public override object ToBlue() => new Dictionary<string, object?> { ["typeID"] = Fuel.TypeId, ["quantity"] = Fuel.Quantity };
}

internal sealed record InboxSovereigntySelfDestructData(SovereigntySelfDestructContent Countdown) : BlueModel
{
    public override object ToBlue()
    {
        Dictionary<string, object?> fields = new()
        {
            ["structureTypeID"] = Countdown.StructureTypeId,
            ["solarSystemID"] = Countdown.SystemId,
        };
        if (Countdown.CharacterId is long character)
        {
            fields["charID"] = character;
        }
        if (Countdown.Deadline is long deadline)
        {
            fields["corpName"] = Countdown.CorporationName;
            fields["destructTime"] = deadline;
        }
        return fields;
    }
}

internal sealed record InboxHypernetData(HypernetInboxContent Offer) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["type_id"] = Offer.TypeId,
            ["raffle_id"] = Offer.OfferId,
            ["ticket_price"] = Offer.TicketPrice,
            ["ticket_count"] = Offer.TicketCount,
            ["owner_id"] = Offer.OwnerId,
            ["location_id"] = Offer.StationId,
        };
}

internal sealed record InboxOfficeRentalBillData(OfficeRentalBillNotice Bill) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["billTypeID"] = CorporationOfficeBillingRules.BillType,
            ["debtorID"] = Bill.DebtorId,
            ["creditorID"] = Bill.CreditorId,
            ["amount"] = Bill.AmountCents / (double)MarketDefinitions.CentsPerIsk,
            ["externalID"] = CorporationOfficeBillingRules.OfficeRentalType,
            ["externalID2"] = Bill.StructureId,
            ["currentDate"] = Bill.IssuedAt,
            ["dueDate"] = Bill.DueAt,
            ["dueDateTime"] = Bill.DueAt,
        };
}

internal sealed record InboxCorporationApplicationData(CorporationApplicationNotificationContent Content) : BlueModel
{
    public override object ToBlue()
    {
        var fields = new Dictionary<string, object?> { ["charID"] = Content.CharacterId, ["corpID"] = Content.CorporationId };
        if (Content.InvitingCharacterId is long inviter)
        {
            fields["invokingCharID"] = inviter;
        }
        if (Content.ApplicationText is { } text)
        {
            fields["applicationText"] = new BlueUnicode(text);
        }
        if (Content.CustomMessage is { } message)
        {
            fields["customMessage"] = new BlueUnicode(message);
        }
        return fields;
    }
}

internal sealed record InboxMedalAwardData(MedalAwardNotificationContent Content) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["medalID"] = Content.MedalId,
            ["corpID"] = Content.CorporationId,
            ["reason"] = new BlueUnicode(Content.Reason),
        };
}

internal sealed record InboxMissionOfferExpirationData(MissionOfferExpirationContent Content) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?> { ["header"] = new BlueUnicode(Content.Header), ["body"] = new BlueUnicode(Content.Body) };
}

internal sealed record InboxNotificationReceived(InboxNotification Notification) : PilotNotification("OnNotificationReceived")
{
    public override object?[] Arguments =>
        [Notification.Id, (int)Notification.Type, Notification.SenderId, Notification.Created, InboxNotificationReply.Data(Notification)];
}

internal sealed record InboxAllianceData(int AllianceId, long? DueAt) : BlueModel
{
    public override object ToBlue()
    {
        Dictionary<string, object?> fields = new() { ["allianceID"] = AllianceId };
        if (DueAt is long dueAt)
        {
            fields["dueDate"] = dueAt;
        }
        return fields;
    }
}

internal sealed record InboxStructureOwnershipTransferData(StructureOwnershipTransferContent Content) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["structureID"] = Content.StructureId,
            ["structureTypeID"] = Content.StructureTypeId,
            ["solarSystemID"] = Content.SystemId,
            ["newOwnerCorpID"] = Content.ReceivingCorporationId,
            ["oldOwnerCorpID"] = Content.PreviousCorporationId,
            ["charID"] = Content.ActorId,
            ["structureName"] = new BlueUnicode(Content.StructureName),
        };
}

internal sealed record InboxStructureReinforcementData(StructureReinforcementNotice Content) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["numStructures"] = Content.Structures.Length,
            ["allStructureInfo"] = Content
                .Structures.Select(entry => (object?)new object?[] { entry.StructureId, new BlueUnicode(entry.Name), entry.TypeId })
                .ToList(),
            ["weekday"] = Content.Weekday,
            ["hour"] = Content.Hour,
            ["timestamp"] = Content.AppliesAt,
        };
}

internal sealed record InboxOrbitalCombatData(OrbitalCombatNotificationContent Content) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["planetID"] = Content.PlanetId,
            ["planetTypeID"] = Content.PlanetTypeId,
            ["typeID"] = Content.TypeId,
            ["solarSystemID"] = Content.SystemId,
            ["aggressorID"] = Content.AttackerId,
            ["aggressorCorpID"] = Content.AttackerCorporationId,
            ["aggressorAllianceID"] = Content.AttackerAllianceId,
            ["shieldLevel"] = Content.ShieldLevel,
            ["reinforceExitTime"] = Content.ReinforceExitTime,
        };
}

internal sealed record InboxStructureDeliveryData(long SenderId, StructureDeliveryContent Content) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["structureID"] = Content.StructureId,
            ["structureTypeID"] = Content.StructureTypeId,
            ["solarsystemID"] = Content.SystemId,
            ["structureShowInfoData"] = new object?[] { "showinfo", Content.StructureTypeId, Content.StructureId },
            ["charID"] = SenderId,
            ["listOfTypesAndQty"] = Content.Types.Select(entry => (object?)new object?[] { entry.Quantity, entry.TypeId }).ToList(),
        };
}

internal sealed record InboxKillRightData(InboxNotificationType Type, long OtherPilotId, KillRight Right) : BlueModel
{
    public override object ToBlue()
    {
        var fields = new Dictionary<string, object?> { ["charID"] = OtherPilotId };
        if (Type is InboxNotificationType.KillRightAvailable or InboxNotificationType.KillRightAvailableOpen)
        {
            fields["price"] = (double)(Right.PriceCents ?? 0) / MarketDefinitions.CentsPerIsk;
        }
        if (
            Right.RestrictedTo is long target
            && Type is InboxNotificationType.KillRightAvailable or InboxNotificationType.KillRightUnavailable
        )
        {
            fields["toEntityID"] = target;
        }
        return fields;
    }
}

internal sealed record KillRightCreated(KillRight Right) : PilotNotification("OnKillRightCreated")
{
    public override object?[] Arguments => [Right.Id, Right.OwnerId, Right.TargetId, Right.ExpiresAt];
}

internal sealed record KillRightUsed(KillRight Right) : PilotNotification("OnKillRightUsed")
{
    public override object?[] Arguments => [Right.Id, Right.TargetId];
}

internal sealed record KillRightListed(long Id) : PilotNotification("OnKillRightForYouSold")
{
    public override object?[] Arguments => [Id];
}

internal sealed record InboxMilitiaStandingData(InboxNotificationType Type, MilitiaStandingNotificationContent Content) : BlueModel
{
    public override object ToBlue()
    {
        var data = new Dictionary<string, object?> { ["factionID"] = (int)Content.Faction };
        if (Type is >= InboxNotificationType.MilitiaMemberStandingWarning and <= InboxNotificationType.MilitiaAllianceCeoStandingRemoval)
        {
            data["characterID"] = Content.CharacterId;
            data["corporationID"] = Content.CorporationId;
            data["requiredStanding"] = Content.RequiredStanding;
            if (Content.WarningDuration is long duration)
            {
                data["characterStanding"] = Content.Standing;
                data["warningDuration"] = duration;
            }
        }
        else if (Content.AllianceId is null)
        {
            data["corpID"] = Content.CorporationId;
        }
        if (Content.AllianceId is int alliance)
        {
            data["allianceID"] = alliance;
        }
        return data;
    }
}
