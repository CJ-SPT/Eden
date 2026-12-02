using Eden.Gameplay.Structures;

namespace Eden.Data.World.Structures;

public sealed class SavedStructure
{
    public long Id { get; set; }
    public int TypeId { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int CorporationId { get; set; }
    public int SystemId { get; set; }
    public int? MoonId { get; set; }
    public int ReinforceWeekday { get; set; }
    public int ReinforceHour { get; set; } = 18;
    public int? NextReinforceWeekday { get; set; }
    public int? NextReinforceHour { get; set; }
    public long? NextReinforceApply { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
    public double Yaw { get; set; }
    public StructureState State { get; set; }
    public long? StateEndsAt { get; set; }
    public long StateStartedAt { get; set; }
    public long? DeployStartedAt { get; set; }
    public long? DeployEndsAt { get; set; }
    public long? UnanchorAt { get; set; }
    public bool HasCore { get; set; }
    public bool PublicAccess { get; set; }
    public long? LowPowerAt { get; set; }
    public long? AbandonAt { get; set; }
    public long DeployedAt { get; set; }
}

internal sealed class SavedStructureEnergy
{
    public long StructureId { get; set; }
    public double Charge { get; set; }
    public long UpdatedAt { get; set; }
}

public sealed class SavedStructureService
{
    public long ItemId { get; set; }
    public long StructureId { get; set; }
    public int Slot { get; set; }
    public bool Online { get; set; }
    public long? NextFuelAt { get; set; }
    public long? OnlineSince { get; set; }
}

public sealed class SavedStructureAccess
{
    public long StructureId { get; set; }
    public long MemberId { get; set; }
    public bool Allowed { get; set; }
}

public sealed class SavedMoonExtraction
{
    public long Id { get; set; }
    public long StructureId { get; set; }
    public int MoonId { get; set; }
    public int SystemId { get; set; }
    public int CorporationId { get; set; }
    public long StartedAt { get; set; }
    public long ReadyAt { get; set; }
    public long AutoFractureAt { get; set; }
    public long? FracturedAt { get; set; }
    public long? FieldExpiresAt { get; set; }
    public long? CalendarEventId { get; set; }
    public bool Ended { get; set; }
    public string Composition { get; set; } = "";
}
