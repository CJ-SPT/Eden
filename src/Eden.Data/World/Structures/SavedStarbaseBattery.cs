using System.Text.Json.Serialization;
using Eden.Gameplay.Structures;

namespace Eden.Data.World.Structures;

public sealed record SavedStarbaseBattery
{
    public long Id { get; set; }
    public long TowerId { get; set; }
    public int TypeId { get; set; }
    public int SystemId { get; set; }
    public int CorporationId { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
    public StarbasePositionState State { get; set; }
    public long? StartedAt { get; set; }
    public long? EndsAt { get; set; }
    public long? NextEffectAt { get; set; }
    public double? VolumeOverride { get; set; }

    [JsonIgnore]
    public StarbaseManualState? ManualControl { get; set; }

    [JsonIgnore]
    public long? ControllerId => ManualControl?.Token.PilotId;
}
