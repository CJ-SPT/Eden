using Eden.Gameplay.Characters;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Characters;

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
