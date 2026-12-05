using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Data.World.Skills;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Skills;
using Eden.World.Characters;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Skills;

internal sealed partial class PilotTrainingStore
{
    internal const string RecentSkillPointsKey = "eden.skillTree.recentPoints";

    private const string RecentSkillPointsVersion = "1:";

    private static Dictionary<int, long> ReadRecentChanges(WorldAction world, long pilot)
    {
        if (
            PilotCharacterSettingsStore.Read(world, pilot, RecentSkillPointsKey)?.Value is not CharacterSettingValue.Text saved
            || !saved.Value.StartsWith(RecentSkillPointsVersion, StringComparison.Ordinal)
        )
        {
            return [];
        }
        try
        {
            var entries = JsonSerializer.Deserialize<Dictionary<int, long>>(saved.Value.AsSpan(RecentSkillPointsVersion.Length));
            return entries is not null && entries.All(entry => entry is { Key: > 0, Value: >= 0 }) ? entries : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static void RememberSkillPointGain(WorldAction world, long pilot, int skill, long before, long after)
    {
        if (after <= before)
        {
            return;
        }
        var baseline = ReadRecentChanges(world, pilot);
        if (baseline.TryAdd(skill, before))
        {
            string snapshot = RecentSkillPointsVersion + JsonSerializer.Serialize(baseline);
            PilotCharacterSettingsStore.Save(world, pilot, new(RecentSkillPointsKey, new CharacterSettingValue.Text(snapshot)));
        }
    }

    public IReadOnlyList<RecentSkillPointChange> ConsumeRecentPointChanges(long pilotId)
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Skill highlights require the resident world.");
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        var changes = ReadRecentChanges(world, pilotId);
        if (changes.Count == 0)
        {
            return [];
        }
        var recent = changes
            .OrderBy(change => change.Key)
            .Select(change => new RecentSkillPointChange(
                change.Key,
                (world.Set<PilotSkill>().Find(pilotId, change.Key)?.Points ?? 0) - change.Value
            ))
            .Where(change => change.Points > 0)
            .ToArray();
        if (world.Set<SavedCharacterSetting>().Find(pilotId, RecentSkillPointsKey) is { } saved)
        {
            world.Remove(saved);
        }
        world.Commit();
        return recent;
    }
}
