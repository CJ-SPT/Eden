using Eden.Gameplay.Corporations;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Characters;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Corporations;

[Injectable]
internal sealed class CorporationNpcStandingHandler(ICorporationNpcStandings standings, TimeProvider clock) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (service != "standingMgr" || method is not ("GetCorpStandings" or "GetStandingCompositions"))
        {
            return PilotCallResult.Unsupported;
        }
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Unexpected corporation standings arguments.");
        }

        long pilot = context.Pilot.PilotId;
        try
        {
            switch (method, args)
            {
                case ("GetCorpStandings", []):
                    var snapshot = standings.Read(pilot);
                    return new NpcStandingsReply(snapshot.CorporationId, snapshot.Values);
                case ("GetStandingCompositions", [long and > 0 and var source, long and > 0 and <= int.MaxValue and var corporation]):
                    return new CorporationStandingCompositionReply(
                        standings.Composition(pilot, source, (int)corporation),
                        clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()
                    );
                default:
                    return new PilotCallResult.Failure("Invalid corporation standings request.");
            }
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}

internal sealed record CorporationStandingCompositionReply(IReadOnlyList<CorporationStandingContribution> Members, long ObservedAt)
    : BlueModel
{
    private static readonly (string Name, BlueColumnType Type)[] s_columns =
    [
        ("standing", BlueColumnType.Float64),
        ("ownerID", BlueColumnType.Int32),
    ];

    public override object ToBlue()
    {
        byte[] payload = BlueMarshal.Encode(Rows());
        return new BlueInstance(
            "carbon.common.script.net.objectCaching.CachedMethodCallResult",
            new object?[]
            {
                new Dictionary<string, object?> { ["versionCheck"] = "5 minutes", ["sessionInfo"] = "corpid" },
                payload,
                new object?[] { ObservedAt, CachedMethodPayload.Checksum(payload) },
            }
        );
    }

    internal BlueConstructor Rows()
    {
        var descriptor = BlueRows.Descriptor(s_columns);
        var rows = Members
            .Select(member =>
                (object?)new BlueConstructor("blue.DBRow", [descriptor, new object?[] { member.Value, checked((int)member.MemberId) }])
            )
            .ToList();
        return new("carbon.common.script.sys.crowset.CRowset", [descriptor, rows]);
    }
}
