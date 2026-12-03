using Eden.Gameplay.Combat;

namespace Eden.Data.World.Combat.Npcs;

public sealed class WorldNpcEnergy
{
    public long NpcId { get; set; }
    public double Charge { get; set; }
    public long UpdatedAt { get; set; }
    public double? RepairLevel { get; set; }
    public long RepairLevelAt { get; set; }

    public NpcCapacitorState State() => new(Charge, UpdatedAt);

    public NpcCapacitorState? RepairState() => RepairLevel is double level ? new(level, RepairLevelAt) : null;
}
