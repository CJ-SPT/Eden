using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Flight;

internal sealed partial class FlightSession
{
    internal void PublishSelfDestructTime()
    {
        if (InBallpark && !_destroying)
        {
            var contact = CreateContact();
            Update(new DestinyCommand.OnSlimItemChange(Pilot.ShipId, new ShipSlimItem(contact)));
            space.Publish(contact);
        }
    }

    internal void NotifyPeerSelfDestructLoss(long shipId) => Scene.NotifyPeerSelfDestructLoss(SceneContext, shipId);
}

internal enum PeerSelfDestructNotice
{
    Started,
    Aborted,
    Completed,
}

internal sealed record PeerSelfDestructMessage(PeerSelfDestructNotice Notice, long PilotId, int ShipTypeId, long TimeLeft = 0)
    : PilotNotification("OnRemoteMessage")
{
    public override object?[] Arguments =>
        Notice switch
        {
            PeerSelfDestructNotice.Started =>
            [
                "SelfDestructInitiatedOther",
                new Dictionary<string, object?>
                {
                    ["charID"] = PilotId,
                    ["shipTypeID"] = ShipTypeId,
                    ["timeRemaining"] = TimeLeft,
                },
            ],
            PeerSelfDestructNotice.Aborted =>
            [
                "SelfDestructAbortedOther2",
                new Dictionary<string, object?> { ["charID"] = PilotId, ["timeLeft"] = TimeLeft },
            ],
            PeerSelfDestructNotice.Completed =>
            [
                "SelfDestructImmediateOther",
                new Dictionary<string, object?> { ["charID"] = PilotId, ["shipTypeID"] = ShipTypeId },
            ],
            _ => throw new InvalidOperationException("Unknown self-destruct notice."),
        };
}
