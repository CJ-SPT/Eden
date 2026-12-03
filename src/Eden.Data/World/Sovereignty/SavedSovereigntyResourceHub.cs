namespace Eden.Data.World.Sovereignty;

public sealed class SavedSovereigntyResourceHub
{
    public long HubId { get; set; }
    public int SystemId { get; set; }
    public long UpdatedAt { get; set; }
    public long Power { get; set; }
    public long Workforce { get; set; }
    public long? FuelAccessGroupId { get; set; }
}
