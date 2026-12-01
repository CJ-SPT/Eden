using Eden.Gameplay.Propulsion;

namespace Eden.Data.World.Propulsion;

public sealed class SavedWebification
{
    public long TargetId { get; set; }
    public TackleTargetKind TargetKind { get; set; }
    public long ProbeId { get; set; }
    public long PilotId { get; set; }
    public long SourceShipId { get; set; }
    public int SystemId { get; set; }
    public double SpeedFactor { get; set; }
    public double Radius { get; set; }
    public long StartedAt { get; set; }
    public long ExpiresAt { get; set; }
}
