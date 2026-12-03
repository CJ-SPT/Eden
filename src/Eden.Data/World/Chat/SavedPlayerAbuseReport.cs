namespace Eden.Data.World.Chat;

public sealed class SavedPlayerAbuseReport
{
    public long Id { get; set; }
    public long ReporterAccountId { get; set; }
    public long ReporterPilotId { get; set; }
    public long TargetPilotId { get; set; }
    public int Kind { get; set; }
    public long SubmittedAt { get; set; }
    public string Comments { get; set; } = "";
    public string? ChatChannel { get; set; }
    public string? ChatTime { get; set; }
    public string? ChatContent { get; set; }
}
