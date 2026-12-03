using Eden.Gameplay.Fleets;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Fleets;

internal sealed partial class CooperativeFleetHandler
{
    private PilotCallResult InitializeFleet(PilotCallContext context, long id, object?[] args, Dictionary<string, object?>? keywords)
    {
        var advert = keywords?.GetValueOrDefault("adInfoData");
        if (
            args is not [var ship, var setup]
            || ship is not null && !Equals(ship, (long)context.Pilot.ShipTypeId)
            || keywords?.Keys.Any(key => key != "adInfoData") == true
            || setup is not null && advert is not null
        )
        {
            throw new InvalidDataException("Invalid fleet initialization request.");
        }
        // FleetSvc creates from a setup or creates and registers from Fleet Up.
        if (setup is not null)
        {
            ApplyFleetSetup(context, id, BlueRead.Text(setup));
        }
        return advert is null ? PilotCallResult.None : AdvertReply(fleets.SetAdvert(context.Pilot.PilotId, ReadAdvert(advert)));
    }

    private void ApplyFleetSetup(PilotCallContext context, long id, string name)
    {
        var omitted = fleets.LoadSetup(context.Pilot.PilotId, id, name);
        if (omitted.Count > 0)
        {
            context.Notifications.Add(new FleetSetupOmissionsNotification(omitted));
        }
    }
}

internal sealed record FleetSetupOmissionsNotification(IReadOnlyList<FleetSetupOmission> Omitted) : PilotNotification("OnRemoteMessage")
{
    public override object?[] Arguments
    {
        get
        {
            var groups = Omitted.Select(group =>
                group.SquadName is null ? group.WingName
                : group.SquadName.Length == 0 ? $"{group.WingName} (unnamed squad)"
                : $"{group.WingName} / {group.SquadName}"
            );
            string message = $"These groups did not fit in the fleet: {string.Join(", ", groups)}.";
            return ["CustomNotify", new Dictionary<string, object?> { ["notify"] = message }];
        }
    }
}
