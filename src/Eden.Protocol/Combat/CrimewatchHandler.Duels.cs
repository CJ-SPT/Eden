using Eden.Gameplay.Combat;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Combat;

internal sealed partial class CrimewatchHandler
{
    private readonly Guid _duelSession = Guid.NewGuid();
    private long? _duelPilot;
    private long _duelLocation;

    private void TrackDuelLocation(PilotCallContext context)
    {
        var pilot = context.Pilot;
        if (_duelPilot != pilot.PilotId)
        {
            if (_duelPilot is long previous)
            {
                duels.Disconnect(previous, _duelSession);
            }
            duels.Connect(pilot.PilotId, _duelSession);
            _duelPilot = pilot.PilotId;
        }
        else if (_duelLocation != pilot.LocationId)
        {
            duels.CancelOffers(pilot.PilotId, _duelSession);
        }
        _duelLocation = pilot.LocationId;
    }

    private void AdvanceDuels(PilotCallContext context)
    {
        long pilotId = context.Pilot.PilotId;
        TrackDuelLocation(context);
        foreach (var entry in duels.Drain(pilotId, _duelSession))
        {
            switch (entry)
            {
                case DuelEvent.Challenged challenged:
                    context.Notifications.Add(new DuelChallenged(challenged, pilotId));
                    break;
                case DuelEvent.Declined declined:
                    context.Notifications.Add(new DuelDeclined(declined.TargetId));
                    break;
                case DuelEvent.AcceptedNearby accepted:
                    context.Notifications.Add(new DuelAcceptedNearby(accepted.SourceId, accepted.TargetId));
                    break;
            }
        }
    }

    private PilotCallResult CallDuel(PilotCallContext context, string method, object?[] args, Dictionary<string, object?>? keywords)
    {
        if (keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Duel challenges take positional arguments.");
        }
        TrackDuelLocation(context);
        long pilotId = context.Pilot.PilotId;
        DuelResult result;
        try
        {
            if (method == "StartDuelChallenge")
            {
                var fields = BlueRead.Tuple(args, 1);
                result = duels.Challenge(pilotId, _duelSession, new(BlueRead.PositiveInteger(fields[0])));
            }
            else
            {
                var fields = BlueRead.Tuple(args, 3);
                DuelChallengeResponse response = new(
                    BlueRead.PositiveInteger(fields[0]),
                    BlueRead.PositiveInteger(fields[1]),
                    BlueRead.Boolean(fields[2])
                );
                result = duels.Respond(pilotId, _duelSession, response);
            }
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
        return result.Rejection switch
        {
            DuelRejection.TargetUnavailable => Error("DuelChallengeFailNoSesssionForTarget", "targetCharID", result),
            DuelRejection.Blocked => Error("DuelChallengeFailBlockedByTarget", "targetCharID", result),
            DuelRejection.IncomingOfferOutstanding => Error("DuelChallengeFailTooManyIncomingRequests", "targetCharID", result),
            DuelRejection.OutgoingOfferOutstanding => Error("DuelChallengeFailTooManyOutgoingRequests", "newTargetCharID", result),
            DuelRejection.AcceptanceFailed => Error("DuelChallengeAcceptFail", "sourceCharID", result),
            _ => PilotCallResult.None,
        };

        static PilotCallResult Error(string name, string field, DuelResult result) =>
            new PilotCallResult.NamedFailure(name, new DuelErrorValues(field, result.OtherPilotId, result.OutstandingTargetId));
    }
}

internal sealed record DuelChallenged(DuelEvent.Challenged Challenge, long TargetId) : PilotNotification("OnDuelChallenge", TargetId)
{
    public override object?[] Arguments => [Challenge.SourceId, Challenge.CorporationId, Challenge.AllianceId, Challenge.Expiry];
}

internal sealed record DuelDeclined(long TargetId) : PilotNotification("OnRemoteMessage")
{
    public override object?[] Arguments => ["DuelChallengeDeclined", new DuelMessageValues(TargetId)];
}

internal sealed record DuelAcceptedNearby(long SourceId, long TargetId) : PilotNotification("OnRemoteMessage")
{
    public override object?[] Arguments => ["DuelChallengeAcceptedParkNotify", new DuelMessageValues(TargetId, SourceId)];
}

internal sealed record DuelMessageValues(long TargetId, long? SourceId = null) : BlueModel
{
    public override object ToBlue()
    {
        Dictionary<string, object?> values = new() { ["targetCharID"] = TargetId };
        if (SourceId is long source)
        {
            values.Add("sourceCharID", source);
        }
        return values;
    }
}

internal sealed record DuelErrorValues(string Field, long PilotId, long OutstandingTargetId) : BlueModel
{
    // eveexceptions.const UE_OWNERID in build 3662168. These messages use untyped text placeholders.
    private const int OwnerId = 2;

    public override object ToBlue()
    {
        Dictionary<string, object?> values = new() { [Field] = new object?[] { OwnerId, PilotId } };
        if (OutstandingTargetId > 0)
        {
            values.Add("outstandingTargetCharID", new object?[] { OwnerId, OutstandingTargetId });
        }
        return values;
    }
}
