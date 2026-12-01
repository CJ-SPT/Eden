using Eden.Gameplay.Flight;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Fighters;

internal sealed partial class FighterDeckHandler
{
    private FighterTube[] _refuelling = [];
    private long _refuellingHost;

    private void UpdateRefuelling(PilotCallContext context, long host, IReadOnlyList<FighterTube> tubes, bool replay = false)
    {
        var previous = _refuellingHost == host ? _refuelling : [];
        foreach (var tube in tubes)
        {
            var old = previous.FirstOrDefault(candidate => candidate.Flag == tube.Flag && candidate.SquadronId == tube.SquadronId);
            if (tube.Refuelling is { } cycle && (replay || old?.Refuelling != cycle))
            {
                context.NotificationsBeforeFlight.Add(new FighterTubeStatus(tube.Flag, "REFUELLING", cycle));
            }
            else if (tube.Refuelling is null && old is not null && !replay)
            {
                context.NotificationsBeforeFlight.Add(new FighterTubeStatus(tube.Flag, "READY"));
            }
        }
        _refuellingHost = host;
        _refuelling = tubes.Where(tube => tube.Refuelling is not null).ToArray();
    }
}
