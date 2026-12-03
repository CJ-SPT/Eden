using Eden.Gameplay.Characters;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Characters;

[Injectable]
internal sealed class HostedOperationsHandler(IHostedOperations operations, HostedOperationsMonitor monitor) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if (
            service != "operationsManager"
            || method
                is not (
                    "get_active_category_id"
                    or "get_category_state"
                    or "is_category_complete"
                    or "get_character_progress"
                    or "get_operations_completed_at_least_once"
                    or "activate_operation_in_solar_system"
                    or "can_character_play_the_tutorial"
                    or "process_client_event"
                    or "block_task"
                    or "unblock_task"
                )
        )
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            if (method == "process_client_event")
            {
                return ConfirmBuyOrder(context, HostedBuyOrderReport.Read(args, keywords));
            }
            if (keywords is { Count: > 0 } && (keywords.Count != 1 || !keywords.ContainsKey("machoVersion")))
            {
                throw new InvalidDataException("Choose valid operation arguments.");
            }
            long pilot = context.Pilot.PilotId;
            return (method, args) switch
            {
                ("can_character_play_the_tutorial", [long character]) => character == pilot && operations.Available(),
                ("get_active_category_id", []) => operations.State(pilot).Active.HasValue
                    ? (PilotCallResult)HostedOperationRules.Recommendations
                    : PilotCallResult.None,
                ("get_character_progress", []) => Progress(context),
                ("get_category_state", [long category]) when Id(category) => (int)operations.Category(pilot, (int)category),
                ("is_category_complete", [long category]) when Id(category) => operations.Category(pilot, (int)category)
                    == HostedCategoryStatus.Complete,
                ("get_operations_completed_at_least_once", [long category]) when Id(category) => Completed(pilot, (int)category),
                ("activate_operation_in_solar_system", [long category, long operation]) when Id(category) && Id(operation) => Activate(
                    context,
                    (int)category,
                    (int)operation
                ),
                ("block_task" or "unblock_task", [long category, long operation, long task])
                    when Id(category) && Id(operation) && Id(task) => Block(
                    pilot,
                    (int)category,
                    (int)operation,
                    (int)task,
                    method == "block_task"
                ),
                _ => new PilotCallResult.Failure("Choose valid operation arguments."),
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult ConfirmBuyOrder(PilotCallContext context, HostedBuyOrderReport report)
    {
        if (operations.ConfirmBuyOrder(context.Pilot.PilotId, report.Type))
        {
            monitor.Publish(context);
        }
        return PilotCallResult.None;
    }

    private PilotCallResult Progress(PilotCallContext context)
    {
        long pilot = context.Pilot.PilotId;
        var progress = operations.Progress(pilot);
        monitor.Watch(pilot, progress.State);
        return new HostedOperationsReply(progress.Rows);
    }

    private PilotCallResult Completed(long pilot, int category)
    {
        _ = operations.Category(pilot, category);
        return new BlueList<int>(
            category == HostedOperationRules.Recommendations ? operations.State(pilot).Completed.Order().ToArray() : []
        );
    }

    private PilotCallResult Activate(PilotCallContext context, int category, int operation)
    {
        long pilot = context.Pilot.PilotId;
        monitor.Publish(context);
        if (operations.Activate(pilot, context.Pilot.SystemId, category, operation) is { } selected)
        {
            monitor.Watch(pilot, selected.State);
            context.Notifications.Add(new HostedOperationActivated(selected));
        }
        return true;
    }

    private PilotCallResult Block(long pilot, int category, int operation, int task, bool block)
    {
        operations.Block(pilot, category, operation, task, block);
        return PilotCallResult.None;
    }

    private static bool Id(long id) => id is > 0 and <= int.MaxValue;
}

[Injectable(InjectionType.Scoped)]
internal sealed class HostedOperationsMonitor(IHostedOperations operations, TimeProvider clock)
{
    private long _pilot;
    private long _revision;
    private long _next;
    internal bool Tracking => _pilot != 0;

    internal bool Resume(long pilot, int category, int operation)
    {
        if (operations.Resume(pilot, category, operation) is not { } state)
        {
            return false;
        }
        if (_pilot != pilot)
        {
            Watch(pilot, state);
        }
        return true;
    }

    internal void Watch(long pilot, HostedOperationState state)
    {
        _pilot = state.Active.HasValue ? pilot : 0;
        _revision = state.Revision;
        _next = 0;
    }

    internal void Reset() => _pilot = 0;

    internal void Advance(PilotCallContext context)
    {
        if (!Tracking || clock.GetUtcNow().UtcDateTime.ToFileTimeUtc() < _next)
        {
            return;
        }
        Publish(context);
    }

    internal void Publish(PilotCallContext context)
    {
        if (_pilot == 0 || !context.Selected || _pilot != context.Pilot.PilotId)
        {
            return;
        }
        var state = operations.State(_pilot);
        var updates = state.Updates.Where(update => update.Revision > _revision).ToArray();
        foreach (var update in updates)
        {
            context.Notifications.Add(new HostedOperationTaskCompleted(update.OperationId, update.TaskId));
            if (update.CategoryCompleted)
            {
                context.Notifications.Add(new HostedOperationCategoryCompleted());
            }
        }
        if (updates.Any(update => update.Deactivated) && !state.Active.HasValue)
        {
            context.Notifications.Add(new HostedOperationDeactivated());
        }
        _revision = state.Revision;
        _next = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc() + TimeSpan.TicksPerSecond;
        if (!state.Active.HasValue)
        {
            Reset();
        }
    }
}
