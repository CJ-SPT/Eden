using System.Globalization;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Skills;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Skills;

internal sealed record AlphaTrainingLimitValues : BlueModel
{
    public override object ToBlue() => new Dictionary<string, object?> { ["limit"] = TrainingRules.MaximumAlphaPoints };
}

internal sealed record TrainedSkillReply(int TypeId, int? TrainedLevel, long? TrainedPoints, double Rank, int? VirtualLevel) : BlueModel
{
    internal TrainedSkillReply(TrainedSkill skill, int? grantedLevel = null)
        : this(skill.TypeId, skill.Level, skill.Points, skill.Rank, grantedLevel > skill.Level ? grantedLevel : null) { }

    internal TrainedSkillReply(ExpertVirtualSkill grant)
        : this(grant.TypeId, null, null, grant.Rank, grant.Level) { }

    public override object ToBlue() =>
        new BlueConstructor(
            "characterskills.common.character_skill_entry.CharacterSkillEntry",
            [TypeId, TrainedLevel, TrainedPoints, Rank, VirtualLevel]
        );
}

internal sealed record SkillQueueRow(int Position, TrainingEntry Entry) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["queuePosition"] = Position,
                ["trainingStartTime"] = Entry.StartTime,
                ["trainingEndTime"] = Entry.EndTime,
                ["trainingTypeID"] = Entry.Target.TypeId,
                ["trainingToLevel"] = Entry.Target.Level,
                ["trainingStartSP"] = Entry.StartPoints,
                ["trainingDestinationSP"] = Entry.EndPoints,
                ["edenTrainingPeriods"] = new BlueList<SkillQueueRatePeriod>(
                    Entry.Periods.Select(period => new SkillQueueRatePeriod(period)).ToArray()
                ),
            }
        );
}

internal sealed record SkillQueueRatePeriod(TrainingProgressPeriod Period) : BlueModel
{
    // Decimal strings preserve the server's fractional SP across booster expiry boundaries.
    public override object ToBlue() =>
        new object?[]
        {
            Period.StartTime,
            Period.StartPoints.ToString(CultureInfo.InvariantCulture),
            Period.PointsPerMinute.ToString(CultureInfo.InvariantCulture),
        };
}

internal sealed record SkillQueueReply(IReadOnlyList<SkillQueueRow> Queue, long FreePoints = 0) : BlueModel
{
    public override object ToBlue() => new object?[] { new BlueList<SkillQueueRow>(Queue), FreePoints };
}

internal sealed record RecentSkillPointChangeReply(RecentSkillPointChange Change) : BlueModel
{
    public override object ToBlue() => new object?[] { Change.TypeId, Change.Points };
}

internal sealed record SkillHistoryRow(TrainingEvent Event) : BlueModel
{
    public override object ToBlue() =>
        new BlueInstance(
            "utillib.KeyVal",
            new Dictionary<string, object?>
            {
                ["logDate"] = Event.Time,
                ["eventTypeID"] = Event.EventId,
                ["skillTypeID"] = Event.TypeId,
                ["absolutePoints"] = Event.Points,
            }
        );
}

internal sealed record ServerSkillsChanged(BlueMap<int, TrainedSkillReply> Skills, long Time) : PilotNotification("OnServerSkillsChanged")
{
    public override object?[] Arguments => [Skills.Entries.ToDictionary(p => (long)p.Key, p => (object?)p.Value.ToBlue()), null, Time];
}

// Extraction uses the native removal event to reset history and queue caches without
// presenting the decrease as a skill-training completion.
internal sealed record ServerSkillsRemoved(BlueMap<int, TrainedSkillReply> Skills, long Time) : PilotNotification("OnServerSkillsRemoved")
{
    public override object?[] Arguments => [Skills.Entries.ToDictionary(p => (long)p.Key, p => (object?)p.Value.ToBlue()), Time];
}

internal sealed record SkillQueueSaved(IReadOnlyList<SkillQueueRow> Queue) : PilotNotification("OnNewSkillQueueSaved")
{
    public override object?[] Arguments => [Queue.Select(row => (object?)row.ToBlue()).ToList()];
}

internal sealed record SkillQueuePaused() : PilotNotification("OnSkillQueuePausedServer")
{
    public override object?[] Arguments => [];
}

internal enum BrainModifier
{
    Item,
    LocationRequiredSkill,
    LocationGroup,
    OwnerRequiredSkill,
    Location,
}

internal sealed record BrainEffect(
    long TargetId,
    BrainModifier Modifier,
    DogmaAttributeId Attribute,
    BrainOperation Operation,
    IReadOnlyList<int> Extras,
    IReadOnlyList<int> Skills,
    double Value
) : BlueModel
{
    public override object ToBlue() =>
        new BlueNewObject(
            BlueNewObject.BrainEffectClass,
            new Dictionary<string, object?>
            {
                ["fromAttrib"] = null,
                ["toItemID"] = TargetId,
                ["modifierType"] = Modifier switch
                {
                    BrainModifier.Item => "M",
                    BrainModifier.LocationRequiredSkill => "LRS",
                    BrainModifier.LocationGroup => "LG",
                    BrainModifier.OwnerRequiredSkill => "ORS",
                    // Pinned effect.py ApplyBrainEffect dispatches L to the
                    // ship's AddLocationModifierWithSource, without extras.
                    BrainModifier.Location => "L",
                    _ => throw new InvalidOperationException("Unknown brain modifier."),
                },
                ["toAttribID"] = (int)Attribute,
                ["operation"] = (int)Operation,
                ["extras"] = Extras.Select(value => (object?)value).ToArray(),
                ["skills"] = new BlueList<int>(Skills),
                ["value"] = Value,
            }
        );
}

internal sealed record PilotBrainState(
    long Version,
    IReadOnlyList<BrainEffect> CharacterEffects,
    IReadOnlyList<BrainEffect> ShipEffects,
    IReadOnlyList<BrainEffect> StructureEffects
) : BlueModel
{
    public override object ToBlue() =>
        new object?[]
        {
            Version,
            new BlueList<BrainEffect>(CharacterEffects),
            new BlueList<BrainEffect>(ShipEffects),
            new BlueList<BrainEffect>(StructureEffects),
        };

    public BrainUpdate Update() =>
        new(
            Version,
            BlueMarshal.Encode(
                new object?[]
                {
                    new BlueList<BrainEffect>(CharacterEffects),
                    new BlueList<BrainEffect>(ShipEffects),
                    new BlueList<BrainEffect>(StructureEffects),
                }
            )
        );
}

internal sealed record BrainUpdate(long Version, byte[] GrayMatter) : BlueModel
{
    public override object ToBlue() => new object?[] { Version, GrayMatter };
}

internal sealed record ServerBrainUpdated(BrainUpdate Brain) : PilotNotification("OnServerBrainUpdated")
{
    public override object?[] Arguments => [Brain.ToBlue()];
}
