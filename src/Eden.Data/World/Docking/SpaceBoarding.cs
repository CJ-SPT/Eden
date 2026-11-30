namespace Eden.Data.World.Docking;

public sealed class SavedVacantShip
{
    public long ShipId { get; set; }
    public int SystemId { get; set; }

    // Timestamp of the saved position and velocity, initially set when the pilot departs.
    public long DepartedAt { get; set; }
    public double VelocityX { get; set; }
    public double VelocityY { get; set; }
    public double VelocityZ { get; set; }
}

public sealed class SavedPilotSpaceBoarding
{
    public long PilotId { get; set; }
    public long ReadyAt { get; set; }
}
