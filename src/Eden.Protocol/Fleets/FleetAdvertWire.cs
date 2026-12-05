using Eden.Gameplay.Fleets;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Fleets;

internal sealed record FleetAdvertReply(FleetAdvert Advert, bool Listed, double LeaderSecurity) : BlueModel
{
    public override object ToBlue()
    {
        var settings = Advert.Settings;
        object? Entities(IReadOnlyList<long> ids) => Listed ? null : new BlueConstructor("__builtin__.set", [ids.Cast<object?>().ToList()]);
        return new Dictionary<string, object?>
        {
            ["fleetID"] = Advert.FleetId,
            ["leader"] = new FleetApplicantReply(Advert.Leader.Pilot, LeaderSecurity),
            ["solarSystemID"] = Advert.Leader.Pilot.SystemId,
            ["numMembers"] = Advert.Members,
            ["dateCreated"] = Advert.CreatedAt,
            ["advertTime"] = Advert.UpdatedAt,
            ["fleetName"] = new BlueUnicode(settings.Name),
            ["description"] = new BlueUnicode(settings.Description),
            ["inviteScope"] = (int)settings.Scope,
            ["activityValue"] = settings.Activity,
            ["useAdvanceOptions"] = settings.Advanced,
            ["newPlayerFriendly"] = settings.NewPlayerFriendly,
            ["joinNeedsApproval"] = settings.Approval,
            ["hideInfo"] = settings.HideInfo,
            ["updateOnBossChange"] = settings.UpdateOnBossChange,
            ["advertJoinLimit"] = settings.JoinLimit,
            ["public_minStanding"] = settings.Public.MinimumStanding,
            ["public_minSecurity"] = settings.Public.MinimumSecurity,
            ["public_allowedEntities"] = Entities(settings.Public.Allowed),
            ["public_disallowedEntities"] = Entities(settings.Public.Disallowed),
            ["membergroups_minStanding"] = settings.MemberGroups.MinimumStanding,
            ["membergroups_minSecurity"] = settings.MemberGroups.MinimumSecurity,
            ["membergroups_allowedEntities"] = Entities(settings.MemberGroups.Allowed),
            ["membergroups_disallowedEntities"] = Entities(settings.MemberGroups.Disallowed),
        };
    }
}

internal sealed record FleetApplicantReply(FleetPilot Pilot, double? Security = null) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "util.KeyVal",
            new Dictionary<string, object?>
            {
                ["charID"] = Pilot.Id,
                ["corpID"] = Pilot.CorporationId,
                ["allianceID"] = Pilot.AllianceId,
                ["warFactionID"] = (int?)Pilot.WarFaction,
                ["securityStatus"] = Security,
                ["shipTypeID"] = Pilot.ShipTypeId,
                ["solarSystemID"] = Pilot.SystemId,
            }
        );
}

internal sealed record FleetRegistrationNotification(bool Before, bool After, bool FreeMove, long? AutoJoinSquadId)
    : FleetNotification("OnFleetOptionsChanged")
{
    public override object?[] Arguments =>
        [new FleetOptionsReply(new(FreeMove, Before, AutoJoinSquadId)), new FleetOptionsReply(new(FreeMove, After, AutoJoinSquadId))];
}

internal sealed record FleetAdvertInvalidatedNotification() : FleetNotification("OnMemberlessFleetUnregistered")
{
    public override object?[] Arguments => [];
}

internal sealed record FleetJoinRequestNotification(FleetPilot Pilot) : FleetNotification("OnFleetJoinRequest")
{
    public override object?[] Arguments => [new FleetApplicantReply(Pilot)];
}

internal sealed record FleetJoinRequestsReply(IReadOnlyList<FleetPilot> Requests) : BlueModel
{
    public override object ToBlue() =>
        new BlueMap<long, FleetApplicantReply>(Requests.ToDictionary(p => p.Id, p => new FleetApplicantReply(p)));
}

internal sealed record FleetJoinRequestsChangedNotification(IReadOnlyList<FleetPilot> Requests) : FleetNotification("OnJoinRequestUpdate")
{
    public override object?[] Arguments => [new FleetJoinRequestsReply(Requests)];
}

internal sealed record FleetJoinRequestRejectedNotification(long ReviewerId) : FleetNotification("OnFleetJoinRejected")
{
    public override object?[] Arguments => [ReviewerId];
}
