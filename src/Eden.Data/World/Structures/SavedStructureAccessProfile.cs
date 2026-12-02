using Eden.Gameplay.Structures;

namespace Eden.Data.World.Structures;

internal sealed class SavedStructureAccessProfile
{
    public long Id { get; set; }
    public int CorporationId { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public bool IsDefault { get; set; }
}

internal sealed class SavedStructureProfileAssignment
{
    public long StructureId { get; set; }
    public long ProfileId { get; set; }
}

internal sealed class SavedStructureProfileRule
{
    public long ProfileId { get; set; }
    public StructureSetting Setting { get; set; }
    public long GroupId { get; set; }
    public long Value { get; set; }
}
