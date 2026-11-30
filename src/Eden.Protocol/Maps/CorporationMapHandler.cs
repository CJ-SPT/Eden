using Eden.Gameplay.Maps;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Maps;

[Injectable]
internal sealed class CorporationMapHandler(IMapStatistics statistics) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) != ("map", "GetMyExtraMapInfo"))
        {
            return PilotCallResult.Unsupported;
        }
        return args.Length == 0 && keywords is not { Count: > 0 }
            ? new CorporationMapReply(statistics.CorporationMembers(context.Pilot.PilotId))
            : new PilotCallResult.Failure("Corporation map information does not accept arguments.");
    }
}

internal sealed record CorporationMapReply(IReadOnlyList<MapCorporationMember> Members) : BlueModel
{
    // Pinned build 3662168 MapFilterMyCorpMembers iterates rows grouped by the solar system locationID.
    public override object ToBlue() =>
        new CompatibilityRowset(["characterID", "locationID"], Members.Select(member => new CorporationMapRow(member)).ToArray()).ToBlue();
}

internal sealed record CorporationMapRow(MapCorporationMember Member) : BlueModel
{
    public override object ToBlue() => new object?[] { Member.PilotId, Member.SystemId };
}
