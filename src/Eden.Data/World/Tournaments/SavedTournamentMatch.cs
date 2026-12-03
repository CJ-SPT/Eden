using Eden.Gameplay.Tournaments;

namespace Eden.Data.World.Tournaments;

public sealed class SavedTournamentMatch
{
    public long Id { get; set; }
    public int TournamentId { get; set; }
    public int SeriesId { get; set; }
    public int SystemId { get; set; }
    public TournamentMatchState State { get; set; } = null!;
}
