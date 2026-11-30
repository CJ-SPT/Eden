using Eden.Gameplay.Characters;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Maps;

[Injectable]
internal sealed class MapAgentStandingsHandler(IPilotInteractionHistory history) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "map" || method != "GetMyExtraMapInfoAgents")
        {
            return PilotCallResult.Unsupported;
        }
        return args.Length == 0 && keywords is not { Count: > 0 }
            ? new MapAgentStandingsReply(history.Standings(context.Pilot.PilotId))
            : new PilotCallResult.Failure("Agent map information does not accept arguments.");
    }
}

internal sealed record MapAgentStandingsReply(IReadOnlyList<NpcStanding> Standings) : BlueModel
{
    public override object ToBlue() =>
        new CompatibilityRowset(["fromID", "rank"], Standings.Select(standing => new MapAgentStandingRow(standing)).ToArray()).ToBlue();
}

internal sealed record MapAgentStandingRow(NpcStanding Standing) : BlueModel
{
    // Build 3662168 multiplies rank by ten before evaluating agent access.
    private const double NativeRankScale = 10;

    public override object ToBlue() => new object?[] { Standing.SourceId, Standing.Value / NativeRankScale };
}
