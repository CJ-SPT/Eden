using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

internal static class PilotSessionWire
{
    internal const string PacketNamespace = "carbon.common.script.net.machoNetPacket.";

    internal static long Location(DockedPilot pilot) => pilot.InStructure ? pilot.SystemId : pilot.LocationId;

    private static Dictionary<string, object?> SessionFields(DockedPilot pilot, long? controlledStructureId = null)
    {
        // Build 3662168 walletUtil checks individual Accountant/division bits,
        // without treating Director as an implicit grant. Session roles are effective
        // capabilities; member records retain their explicit assignments.
        var rights = CorporationRoleRules.ForSession(pilot.Identity.CorporationAccess?.Roles ?? new(pilot.Identity.CorporationRoles));
        return new()
        {
            ["fleetid"] = pilot.Identity.Fleet?.FleetId,
            ["wingid"] = pilot.Identity.Fleet is { WingId: > 0 } fleetWing ? fleetWing.WingId : null,
            ["squadid"] = pilot.Identity.Fleet is { SquadId: > 0 } fleetSquad ? fleetSquad.SquadId : null,
            ["fleetrole"] = pilot.Identity.Fleet is { } fleetRole ? (int)fleetRole.Role : null,
            ["fleetbooster"] = null,
            ["charid"] = pilot.PilotId,
            ["corpid"] = pilot.CorpId,
            ["allianceid"] = pilot.Identity.AllianceId,
            ["warfactionid"] = (int?)pilot.Identity.WarFaction,
            ["corprole"] = rights.Has(CorporationRole.Director) ? rights.Roles : pilot.Identity.CorporationRoles,
            ["rolesAtAll"] = rights.Roles,
            ["rolesAtHQ"] = rights.RolesAtHQ,
            ["rolesAtBase"] = rights.RolesAtBase,
            ["rolesAtOther"] = rights.RolesAtOther,
            ["corpAccountKey"] = (long)pilot.Identity.CorporationAccountKey,
            ["shipid"] = controlledStructureId ?? pilot.ShipId,
            ["stationid"] = pilot.Position is null && !pilot.InStructure ? pilot.StationId : null,
            ["structureid"] = controlledStructureId ?? (pilot.InStructure ? pilot.DockedLocationId : null),
            // Upwell inventories and dogma bind in the solar system even while the ship is docked.
            ["solarsystemid"] = pilot.Position is not null || pilot.InStructure ? pilot.SystemId : null,
            ["stationid2"] = pilot.Position is null && !pilot.InStructure ? pilot.StationId : null,
            ["locationid"] = Location(pilot),
            ["solarsystemid2"] = pilot.SystemId,
            ["constellationid"] = pilot.ConstellationId,
            ["regionid"] = pilot.RegionId,
            ["raceID"] = pilot.Profile.RaceId,
            ["bloodlineID"] = pilot.Profile.BloodlineId,
            ["genderID"] = pilot.Profile.GenderId,
        };
    }

    internal static BlueInstance SessionChange(
        long accountId,
        long clientId,
        DockedPilot? pilot,
        DockedPilot? previous = null,
        long? controlledStructureId = null,
        long? previousControlledStructureId = null
    )
    {
        var before = previous is null ? new Dictionary<string, object?>() : SessionFields(previous, previousControlledStructureId);
        var after = pilot is null
            ? before.ToDictionary(
                field => field.Key,
                field => (object?)(field.Key is "rolesAtAll" or "rolesAtHQ" or "rolesAtBase" or "rolesAtOther" ? 0L : null)
            )
            : SessionFields(pilot, controlledStructureId);
        var changes = after
            .Where(field => !Equals(before.GetValueOrDefault(field.Key), field.Value))
            .ToDictionary(field => field.Key, field => (object?)new object?[] { before.GetValueOrDefault(field.Key), field.Value });
        return new(
            PacketNamespace + "SessionChangeNotification",
            new object?[]
            {
                16,
                new MachoAddress.Node(PilotLogin.NodeId).ToBlue(),
                new MachoAddress.Client(clientId).ToBlue(),
                accountId,
                new object?[] { clientId, new object?[] { 0, changes }, new List<object?>() },
                new Dictionary<string, object?>(),
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
            }
        );
    }

    internal static BlueInstance Response(object?[] state, string name, int command, object? body) =>
        new(
            PacketNamespace + name,
            new object?[]
            {
                command,
                state[2],
                state[1],
                state[3],
                body,
                new Dictionary<string, object?>(),
                null,
                null,
                state[8],
                null,
                state[10],
                state[11],
                state[12],
                null,
            }
        );

    internal static BlueInstance InitialState(long accountId, long clientId, long roles, string languageId)
    {
        return new BlueInstance(
            PacketNamespace + "SessionInitialStateNotification",
            new object?[]
            {
                18,
                new MachoAddress.Node(PilotLogin.NodeId).ToBlue(),
                new MachoAddress.Client(clientId).ToBlue(),
                accountId,
                new object?[] { clientId, 5, new AccountSessionState(accountId, roles, languageId) },
                new Dictionary<string, object?>(),
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
            }
        );
    }

    internal static BlueInstance Notification(long accountId, long clientId, PilotNotification notification)
    {
        // Broadcast -> service -> object-call layers each wrap the payload.
        var destination = notification.BroadcastCharacterId is long pilotId
            ? new MachoAddress.Broadcast(notification.Name, pilotId, ByCharacter: true)
            : new MachoAddress.Broadcast(notification.Name, clientId);
        object?[] update = [1, notification.Arguments];
        object?[] payload = [0, BlueMarshal.Encode(new object?[] { 0, update })];
        return new BlueInstance(
            PacketNamespace + "Notification",
            new object?[]
            {
                12,
                new MachoAddress.Node(PilotLogin.NodeId).ToBlue(),
                destination.ToBlue(),
                accountId,
                new object?[] { payload },
                new Dictionary<string, object?>(),
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
            }
        );
    }
}
