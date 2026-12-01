namespace Eden.Gameplay.Combat;

public sealed record DuelChallengeRequest(long TargetId);

public sealed record DuelChallengeResponse(long SourceId, long Expiry, bool Accept);

public enum DuelRejection
{
    None,
    TargetUnavailable,
    Blocked,
    IncomingOfferOutstanding,
    OutgoingOfferOutstanding,
    AcceptanceFailed,
}

public readonly record struct DuelResult(DuelRejection Rejection, long OtherPilotId = 0, long OutstandingTargetId = 0);

public abstract record DuelEvent
{
    public sealed record Challenged(long SourceId, int CorporationId, int? AllianceId, long Expiry) : DuelEvent;

    public sealed record Declined(long TargetId) : DuelEvent;

    public sealed record AcceptedNearby(long SourceId, long TargetId) : DuelEvent;
}

public interface IPilotDuels
{
    void Connect(long pilotId, Guid session);
    void Disconnect(long pilotId, Guid session);
    void CancelOffers(long pilotId, Guid session);
    DuelResult Challenge(long pilotId, Guid session, DuelChallengeRequest request);
    DuelResult Respond(long pilotId, Guid session, DuelChallengeResponse response);
    IReadOnlyList<DuelEvent> Drain(long pilotId, Guid session);
}

public static class DuelRules
{
    // crimewatch.const in client build 3662168.
    public const string AutoRejectSetting = "autoRejectDuelInvitations";
    public static readonly TimeSpan OfferDuration = TimeSpan.FromSeconds(30);
}
