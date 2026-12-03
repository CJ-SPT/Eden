using Eden.Gameplay.Tournaments;

namespace Eden.Data.World.Tournaments;

public sealed class SavedTournamentJourney
{
    public long PilotId { get; set; }
    public long ShipId { get; set; }
    public long? MatchId { get; set; }
    public TournamentSide? Side { get; set; }
    public int ArenaSystemId { get; set; }
    public int OriginStationId { get; set; }
    public long ArrivedAt { get; set; }
}
