using Eden.Gameplay.Characters;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Characters;

internal readonly record struct HostedBuyOrderReport(int Type)
{
    internal static HostedBuyOrderReport Read(object?[] args, Dictionary<string, object?>? keywords)
    {
        if (
            args is not [var name]
            || BlueRead.Text(name) != HostedOperationRules.BuyOrderPlaced
            || keywords is null
            || keywords.Count != (keywords.ContainsKey("machoVersion") ? 3 : 2)
            || keywords.GetValueOrDefault("amount") is not 1L
        )
        {
            throw new InvalidDataException("Choose a single buy-order event.");
        }
        var fields = BlueRead.Fields(keywords.GetValueOrDefault("extra_data"));
        long type = BlueRead.PositiveInteger(fields.GetValueOrDefault("typeID"));
        if (fields.Count != 1 || type > int.MaxValue)
        {
            throw new InvalidDataException("Choose a market item type.");
        }
        return new((int)type);
    }
}

internal sealed record HostedOperationsReply(IReadOnlyList<HostedOperationProgress> Rows) : BlueModel
{
    public override object ToBlue()
    {
        Dictionary<long, object?> categories = [];
        if (Rows.Count > 0)
        {
            categories.Add(
                HostedOperationRules.Recommendations,
                new BlueList<object?[]>(
                    Rows.Select(row =>
                            new object?[]
                            {
                                row.Id,
                                (int)row.Status,
                                new BlueList<object?[]>(
                                    row.Tasks.Select(task => new object?[] { task.Id, (int)task.Status, task.Progress }).ToArray()
                                ),
                            }
                        )
                        .ToArray()
                )
            );
        }
        return categories;
    }
}

internal sealed record HostedOperationActivated(HostedOperationSelection Selection) : PilotNotification("OnOperationsProgressReset")
{
    public override object?[] Arguments =>
        [
            new Dictionary<long, object?>
            {
                [HostedOperationRules.Recommendations] = new Dictionary<string, object?>
                {
                    ["operations"] = new BlueList<int>(
                        Selection
                            .Changed.Where(operation =>
                                operation.Id == Selection.Previous
                                && operation.Id != Selection.OperationId
                                && operation.Status != HostedOperationStatus.Complete
                            )
                            .Select(operation => operation.Id)
                            .ToArray()
                    ),
                    ["tasks"] = new BlueList<object?[]>(
                        Selection
                            .Changed.Where(operation => operation.Status != HostedOperationStatus.Complete)
                            .SelectMany(operation =>
                                operation.Tasks.Select(task =>
                                    new object?[] { HostedOperationRules.Recommendations, operation.Id, task.Id }
                                )
                            )
                            .ToArray()
                    ),
                },
            },
            new Dictionary<long, object?>(),
            new object?[] { HostedOperationRules.Recommendations, Selection.OperationId, Selection.TaskId },
        ];
}

internal sealed record HostedOperationTaskCompleted(int Operation, int Task) : PilotNotification("OnOperationTaskCompleted")
{
    public override object?[] Arguments => [HostedOperationRules.Recommendations, Operation, Task];
}

internal sealed record HostedOperationCategoryCompleted() : PilotNotification("OnOperationCategoryCompleted")
{
    public override object?[] Arguments => [HostedOperationRules.Recommendations];
}

internal sealed record HostedOperationDeactivated() : PilotNotification("OnOperationDeactivated")
{
    public override object?[] Arguments => [];
}
