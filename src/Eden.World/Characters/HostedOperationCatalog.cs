using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using Eden.Data.Catalog;
using Eden.Gameplay.Characters;
using Eden.World.Catalog;

namespace Eden.World.Characters;

internal static class HostedOperationCatalog
{
    internal sealed record Task(
        int Id,
        HostedOperationEvent Event,
        long Target,
        ImmutableArray<int> Types,
        ImmutableArray<int> Groups,
        ImmutableArray<int> Categories
    );

    internal sealed record Operation(
        int Id,
        int? Prerequisite,
        bool Replayable,
        ImmutableArray<Task> Tasks,
        ImmutableArray<int> TaskIds,
        bool Supported
    );

    internal sealed record Directory(FrozenDictionary<int, Operation> Operations, FrozenSet<int> Categories, int Supported);

    internal static readonly CatalogDefinition<Directory> Definitions = new(
        "hosted-operation-recommendations",
        (catalog, _) => Load(catalog)
    );

    private static Directory Load(CatalogDbContext catalog)
    {
        var categories = catalog.Definitions.Pin(CatalogData.Client.Operationcategories);
        var trees = catalog.Definitions.Pin(CatalogData.Client.Operationtreestructures);
        var operations = catalog.Definitions.Pin(CatalogData.Client.Operations);
        var tasks = catalog.Definitions.Pin(CatalogData.Client.Operationtasks);
        var published = categories.Keys.Where(ValidId).Select(id => (int)id).ToFrozenSet();
        Dictionary<int, Operation> result = [];
        foreach (long tree in categories.GetValueOrDefault(HostedOperationRules.Recommendations)?.OperationTrees ?? [])
        {
            if (trees.GetValueOrDefault(tree)?.Connections is not { } branches)
            {
                continue;
            }
            var ids = branches
                .Keys.Select(ParseId)
                .Where(id => id > 0)
                .Select(id => (long)id)
                .Concat(branches.Values.SelectMany(row => row));
            foreach (long id in ids.Where(ValidId).Distinct())
            {
                if (!result.ContainsKey((int)id) && operations.GetValueOrDefault(id) is { } source)
                {
                    var taskIds = (source.TasksInOperation ?? []).Where(ValidId).Select(key => (int)key).ToImmutableArray();
                    var supported = taskIds.Select(key => ReadTask(key, tasks.GetValueOrDefault(key))).OfType<Task>().ToImmutableArray();
                    bool enabled =
                        supported.Length > 0
                        && supported.Length == taskIds.Length
                        && source.SiteConnection is null
                        && source.ClientNodeGraph is null
                        && source.IskReward is null or 0
                        && source.OnActivationRewards is null or { IsEmpty: true }
                        && source.OnCompletionRewards is null or { IsEmpty: true }
                        && source.SkillRewards is null or { IsEmpty: true };
                    int? prerequisite = source.OperationPrerequisites is long required && ValidId(required) ? (int)required : null;
                    result.Add((int)id, new((int)id, prerequisite, source.IsReplayable == 1, supported, taskIds, enabled));
                }
            }
        }
        return new(result.ToFrozenDictionary(), published, result.Values.Count(operation => operation.Supported));
    }

    private static Task? ReadTask(int id, ClientOperationtasks? row)
    {
        if (
            row?.TargetValue is not > 0
            || row.AchievementEventType
                is not (
                    (long)HostedOperationEvent.Mine
                    or (long)HostedOperationEvent.Reprocess
                    or (long)HostedOperationEvent.Manufacture
                    or (long)HostedOperationEvent.PlaceBuyOrder
                )
            || row.IsSiteRelevant == 1
            || row.IsOptional == 1
            || row.IsSupreme == 1
            || row.OnCompletionRewards is { Length: > 0 }
            || row.ClientSkipConditions is { Length: > 0 }
            || row.ServerSkipConditions is { Length: > 0 }
        )
        {
            return null;
        }
        var criteria = row.EventConditions;
        if (
            criteria
            is { AgentTypeID: not null }
                or { ContentGroupID: not null }
                or { ContentPieceType: not null }
                or { ContentTypeID: not null }
                or { DungeonID: not null }
                or { DungeonTriggerID: not null }
                or { InventoryController: not null }
                or { OperationSiteID: not null }
                or { ProgressionKey: not null }
                or { TabID: not null }
                or { WindowID: not null }
        )
        {
            return null;
        }
        var types = Parse(criteria?.TypeID);
        var groups = Parse(criteria?.GroupID);
        var categories = Parse(criteria?.CategoryID);
        return types.Contains(0) || groups.Contains(0) || categories.Contains(0)
            ? null
            : new(id, (HostedOperationEvent)row.AchievementEventType.Value, row.TargetValue.Value, types, groups, categories);
    }

    private static ImmutableArray<int> Parse(ImmutableArray<string>? values) => (values ?? []).Select(ParseId).ToImmutableArray();

    private static int ParseId(string value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id > 0 ? id : 0;

    private static bool ValidId(long id) => id is > 0 and <= int.MaxValue;
}
