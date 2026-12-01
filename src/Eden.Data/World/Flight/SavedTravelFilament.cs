namespace Eden.Data.World.Flight;

public sealed class SavedTravelFilament
{
    public long Id { get; set; }
    public long OwnerId { get; set; }
    public int SystemId { get; set; }
    public int DestinationId { get; set; }
    public int TraceTypeId { get; set; }
    public long ReadyAt { get; set; }
    public long ExpiresAt { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
    public string Links { get; set; } = "";
}
