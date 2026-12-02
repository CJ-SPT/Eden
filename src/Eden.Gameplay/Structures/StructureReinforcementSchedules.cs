namespace Eden.Gameplay.Structures;

public readonly record struct StructureReinforcementTarget(long StructureId, int SystemId, int TypeId);

public sealed record StructureReinforcementSchedule(int Weekday, int Hour, long AppliesAt);

public interface IStructureReinforcementSchedules
{
    void Update(long pilotId, IReadOnlyList<StructureReinforcementTarget> targets, int weekday, int hour);
}
