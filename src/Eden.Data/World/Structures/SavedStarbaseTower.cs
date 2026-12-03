using Eden.Gameplay.Structures;

namespace Eden.Data.World.Structures;

public sealed class SavedStarbaseTower
{
    public long Id { get; set; }
    public int TypeId { get; set; }
    public int CorporationId { get; set; }
    public int SystemId { get; set; }
    public int? MoonId { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
    public StarbasePositionState State { get; set; }
    public long? StartedAt { get; set; }
    public long? EndsAt { get; set; }
    public long? NextFuelAt { get; set; }
    public bool ShowFuelInCalendar { get; set; }
    public bool SendFuelNotifications { get; set; }
    public long? FuelCalendarEventId { get; set; }
    public bool FuelAlertSent { get; set; }
}
