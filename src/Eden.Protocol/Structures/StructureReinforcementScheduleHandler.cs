using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Structures;

[Injectable]
internal sealed class StructureReinforcementScheduleHandler(IStructureReinforcementSchedules schedules) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) != ("structureVulnerability", "UpdateReinforceTimesFromClient"))
        {
            return PilotCallResult.Unsupported;
        }
        if (
            args is not [List<object?> structures, long weekday, long hour]
            || keywords is { Count: > 0 }
            || weekday is not (>= 0 and <= 6 or StructureRules.NoReinforcementWeekday)
            || hour is < 0 or > 23
        )
        {
            return new PilotCallResult.Failure("Select structures and a valid reinforcement day and UTC hour.");
        }
        try
        {
            var targets = structures
                .Select(row =>
                    BlueRead.Tuple(row, 3) is [long structure, long system, long type]
                    && structure >= StructureRules.FirstStructureId
                    && system is > 0 and <= int.MaxValue
                    && type is > 0 and <= int.MaxValue
                        ? new StructureReinforcementTarget(structure, (int)system, (int)type)
                        : throw new InvalidDataException("Select valid structure directory entries.")
                )
                .ToArray();
            schedules.Update(context.Pilot.PilotId, targets, (int)weekday, (int)hour);
            context.Notifications.Add(new StructureCorporationDirectoryChanged());
            return PilotCallResult.None;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}
