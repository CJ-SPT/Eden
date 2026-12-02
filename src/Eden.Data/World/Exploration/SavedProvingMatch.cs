namespace Eden.Data.World.Exploration;

public sealed class SavedProvingMatch
{
    public long Id { get; set; }
    public int SystemId { get; set; }
    public int ScheduleId { get; set; }
    public int MatchType { get; set; }
    public long EventClosesAt { get; set; }
    public bool NeedsPrizes { get; set; }
    public long Deadline { get; set; }
    public long? ReturnedBy { get; set; }
    public int? Winner { get; set; }
    public bool Active { get; set; }
    public string Participants { get; set; } = "[]";
}
