namespace Eden.Data.World.Combat.Npcs;

public sealed class SavedDynamicBounty
{
    public int SystemId { get; set; }
    public long PeriodStartedAt { get; set; }
    public int OutputMillionths { get; set; }
    public long PaidCents { get; set; }
    public long LossCents { get; set; }
}
