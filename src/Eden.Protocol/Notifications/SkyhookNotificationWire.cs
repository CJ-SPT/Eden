using Eden.Gameplay.Alliances;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Sovereignty;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Notifications;

// Build 3662168 notifications.common.formatters.skyhook.SkyhookLinkStarted.
internal sealed record InboxSkyhookRaidData(SkyhookRaidNotificationContent Content) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["planetID"] = Content.PlanetId,
            ["characterID"] = Content.CharacterId,
            ["linkTime"] = Content.LinkStartedAt,
            ["reminderNumber"] = Content.Reminder,
            ["remainingMinutes"] = Content.RemainingMinutes,
        };
}

// Build 3662168 notifications.common.formatters.skyhook.BaseSkyhookNotificationFormatter and its lifecycle formatters.
internal sealed record InboxSkyhookData(InboxNotificationType Type, SkyhookNotificationContent Content, long CreatedAt) : BlueModel
{
    public override object ToBlue()
    {
        int type = SovereigntyResourceRules.SkyhookTypeId;
        var fields = new Dictionary<string, object?>
        {
            ["itemID"] = Content.SkyhookId,
            ["typeID"] = type,
            ["solarsystemID"] = Content.SystemId,
            ["planetID"] = Content.PlanetId,
            ["skyhookShowInfoData"] = ShowInfo(type, Content.SkyhookId),
            ["planetShowInfoData"] = ShowInfo(Content.PlanetTypeId, Content.PlanetId),
        };
        if (Type == InboxNotificationType.SkyhookUnderAttack && Content.Attack is { } attack)
        {
            fields["shieldPercentage"] = 100 * attack.Health.Shield;
            fields["armorPercentage"] = 100 * attack.Health.Armor;
            fields["hullPercentage"] = 100 * attack.Health.Structure;
            fields["isActive"] = attack.Active;
            fields["charID"] = attack.CharacterId;
            fields["corpName"] = new BlueUnicode(attack.CorporationName);
            fields["corpLinkData"] = ShowInfo(CorporationRules.CorporationType, attack.CorporationId);
            fields["allianceID"] = attack.AllianceId;
            if (attack.AllianceId is int alliance)
            {
                fields["allianceName"] = new BlueUnicode(attack.AllianceName ?? "");
                fields["allianceLinkData"] = ShowInfo(AllianceRules.AllianceTypeId, alliance);
            }
        }
        if (
            Type == InboxNotificationType.SkyhookLostShields
            && Content.ReinforcedUntil is long exit
            && Content.VulnerableDuration is long duration
        )
        {
            fields["timeLeft"] = exit - CreatedAt;
            fields["timestamp"] = exit;
            fields["vulnerableTime"] = duration;
        }
        if (Type == InboxNotificationType.SkyhookDeployed && Content.OwnerCorporationId is int owner && Content.OnlineAt is long online)
        {
            fields["timeLeft"] = online - CreatedAt;
            fields["ownerCorpName"] = new BlueUnicode(Content.OwnerCorporationName ?? "");
            fields["ownerCorpLinkData"] = ShowInfo(CorporationRules.CorporationType, owner);
        }
        return fields;
    }

    private static object?[] ShowInfo(int typeId, long itemId) => ["showinfo", typeId, itemId];
}
