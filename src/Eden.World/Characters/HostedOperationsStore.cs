using System.Collections.Immutable;
using Eden.Data.World.Characters;
using Eden.Gameplay.Characters;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Characters;

[Injectable(InjectionType.Singleton)]
internal sealed class HostedOperationsStore(WorldDatabase database) : IHostedOperations
{
    private const int MaximumUpdates = 64;
    private const int MaximumPendingBuyOrders = 25;

    private CatalogDbContext Catalog() => new(database.CatalogPath);

    public bool Available()
    {
        using var catalog = Catalog();
        return LiveWorld.Find(database.Path) is not null && Definitions(catalog).Supported > 0;
    }

    public HostedOperationState State(long pilot) =>
        LiveWorld.Find(database.Path)?.Economy.Inspect(world => world.Set<SavedHostedOperations>().Find(pilot)?.State)
        ?? HostedOperationState.Empty;

    public HostedOperationsView Progress(long pilot)
    {
        using var catalog = Catalog();
        var directory = Definitions(catalog);
        var state = State(pilot);
        var rows =
            directory.Supported == 0
                ? []
                : directory.Operations.Values.OrderBy(operation => operation.Id).Select(operation => Progress(state, operation)).ToArray();
        return new(state, rows);
    }

    public HostedCategoryStatus Category(long pilot, int category)
    {
        using var catalog = Catalog();
        var directory = Definitions(catalog);
        if (!directory.Categories.Contains(category))
        {
            throw new InvalidDataException("Choose a published operation category.");
        }
        return category == HostedOperationRules.Recommendations && directory.Supported > 0
            ? Category(State(pilot), directory)
            : HostedCategoryStatus.Locked;
    }

    public HostedOperationState? Resume(long pilot, int category, int operation)
    {
        var state = State(pilot);
        if (category != HostedOperationRules.Recommendations || state.Active != operation)
        {
            return null;
        }
        using var catalog = Catalog();
        return Definitions(catalog).Operations.GetValueOrDefault(operation)?.Supported == true ? state : null;
    }

    public HostedOperationSelection? Activate(long pilot, int system, int category, int operation)
    {
        using var catalog = Catalog();
        var directory = Definitions(catalog);
        if (
            category != HostedOperationRules.Recommendations
            || !directory.Operations.TryGetValue(operation, out var definition)
            || !definition.Supported
            || system is < 30_000_000 or >= 31_000_000
            || catalog.FindSystem(system) is null
        )
        {
            throw new InvalidDataException("Choose an available operation in a known solar system.");
        }
        using var world = Resident().Economy.Begin(new(pilots: [pilot], systems: [system]));
        if (!world.PilotExists(pilot))
        {
            throw new InvalidDataException("Select a pilot before activating operations.");
        }
        var row = world.Set<SavedHostedOperations>().Find(pilot) ?? world.Add(new SavedHostedOperations { PilotId = pilot }).Entity;
        var state = row.State;
        if (state.Active == operation)
        {
            return null;
        }
        if (
            definition.Prerequisite is int required && !state.Completed.Contains(required)
            || state.Completed.Contains(operation) && !definition.Replayable
        )
        {
            throw new InvalidDataException("Finish the prerequisite before selecting this operation, or choose a replayable operation.");
        }
        row.State = state with
        {
            Active = operation,
            Tasks = ImmutableDictionary<int, long>.Empty,
            PendingBuyOrders = ImmutableDictionary<int, int>.Empty,
            Blocked = false,
            Revision = state.Revision + 1,
        };
        var changed = new[] { state.Active ?? operation, operation }
            .Distinct()
            .Select(directory.Operations.GetValueOrDefault)
            .OfType<HostedOperationCatalog.Operation>()
            .Select(choice => Progress(row.State, choice))
            .ToArray();
        world.Commit();
        return new(operation, definition.Tasks[0].Id, state.Active, row.State, changed);
    }

    public void Block(long pilot, int category, int operation, int task, bool blocked)
    {
        using var catalog = Catalog();
        var directory = Definitions(catalog);
        using var world = Resident().Economy.Begin(new(pilots: [pilot]));
        if (
            category != HostedOperationRules.Recommendations
            || world.Set<SavedHostedOperations>().Find(pilot) is not { } row
            || row.State.Active != operation
            || !directory.Operations.TryGetValue(operation, out var definition)
            || ActiveTask(row.State, definition)?.Id != task
        )
        {
            throw new InvalidDataException("Choose the current task of your active operation.");
        }
        if (row.State.Blocked != blocked)
        {
            row.State = row.State with { Blocked = blocked, Revision = row.State.Revision + 1 };
            world.Commit();
        }
    }

    internal static void RecordBuyOrder(WorldAction world, CatalogDbContext catalog, long pilot, int type)
    {
        if (world.Set<SavedHostedOperations>().Find(pilot) is not { State.Active: int id, State.Blocked: false } row)
        {
            return;
        }
        var directory = Definitions(catalog);
        var state = row.State;
        if (
            !directory.Operations.TryGetValue(id, out var operation)
            || ActiveTask(state, operation) is not { Event: HostedOperationEvent.PlaceBuyOrder } task
            || !Matches(task, catalog, type)
            || state.PendingBuyOrders.Values.Sum()
                >= Math.Min(MaximumPendingBuyOrders, task.Target - state.Tasks.GetValueOrDefault(task.Id))
        )
        {
            return;
        }
        row.State = state with
        {
            PendingBuyOrders = state.PendingBuyOrders.SetItem(type, state.PendingBuyOrders.GetValueOrDefault(type) + 1),
        };
    }

    public bool ConfirmBuyOrder(long pilot, int type)
    {
        using var world = Resident().Economy.Begin(new(pilots: [pilot]));
        if (world.Set<SavedHostedOperations>().Find(pilot) is not { State.Active: int id, State.Blocked: false } row)
        {
            return false;
        }
        var state = row.State;
        if (!state.PendingBuyOrders.TryGetValue(type, out int count))
        {
            return false;
        }
        using var catalog = Catalog();
        var directory = Definitions(catalog);
        if (
            !directory.Operations.TryGetValue(id, out var operation)
            || ActiveTask(state, operation) is not { Event: HostedOperationEvent.PlaceBuyOrder } task
            || !Matches(task, catalog, type)
        )
        {
            return false;
        }
        var remaining = count == 1 ? state.PendingBuyOrders.Remove(type) : state.PendingBuyOrders.SetItem(type, count - 1);
        row.State = Advance(state with { PendingBuyOrders = remaining }, directory, operation, task, 1);
        world.Commit();
        return true;
    }

    internal static void Record(
        WorldAction world,
        CatalogDbContext catalog,
        long pilot,
        HostedOperationEvent kind,
        int typeId,
        long quantity
    )
    {
        if (quantity <= 0 || world.Set<SavedHostedOperations>().Find(pilot) is not { State.Active: int id, State.Blocked: false } row)
        {
            return;
        }
        var directory = Definitions(catalog);
        var state = row.State;
        if (
            !directory.Operations.TryGetValue(id, out var operation)
            || ActiveTask(state, operation) is not { } task
            || task.Event != kind
            || !Matches(task, catalog, typeId)
        )
        {
            return;
        }
        row.State = Advance(state, directory, operation, task, quantity);
    }

    private static HostedOperationState Advance(
        HostedOperationState state,
        HostedOperationCatalog.Directory directory,
        HostedOperationCatalog.Operation operation,
        HostedOperationCatalog.Task task,
        long quantity
    )
    {
        long previous = state.Tasks.GetValueOrDefault(task.Id);
        long progress = previous + Math.Min(quantity, task.Target - previous);
        var next = state with { Tasks = state.Tasks.SetItem(task.Id, progress), Revision = state.Revision + 1 };
        if (progress == task.Target)
        {
            if (ActiveTask(next, operation) is null)
            {
                next = next with { Active = null, Completed = next.Completed.Add(operation.Id) };
            }
            var update = new HostedOperationUpdate(
                next.Revision,
                operation.Id,
                task.Id,
                !next.Active.HasValue,
                !state.Completed.Contains(operation.Id) && Category(next, directory) == HostedCategoryStatus.Complete
            );
            var updates = next.Updates.Length >= MaximumUpdates ? next.Updates.RemoveAt(0) : next.Updates;
            next = next with { Updates = updates.Add(update) };
        }
        return next;
    }

    private static bool Matches(HostedOperationCatalog.Task task, CatalogDbContext catalog, int type) =>
        catalog.FittingType(type) is { } item
        && Match(task.Types, type)
        && Match(task.Groups, item.GroupId)
        && Match(task.Categories, item.CategoryId);

    private static bool Match(ImmutableArray<int> choices, int id) => choices.IsEmpty || choices.Contains(id);

    private static HostedOperationCatalog.Task? ActiveTask(HostedOperationState state, HostedOperationCatalog.Operation operation) =>
        operation.Supported ? operation.Tasks.FirstOrDefault(task => state.Tasks.GetValueOrDefault(task.Id) < task.Target) : null;

    private static HostedOperationProgress Progress(HostedOperationState state, HostedOperationCatalog.Operation operation)
    {
        bool completed = state.Completed.Contains(operation.Id);
        bool active = state.Active == operation.Id;
        bool available = operation.Supported && (operation.Prerequisite is not int prerequisite || state.Completed.Contains(prerequisite));
        var status = active
            ? completed
                ? HostedOperationStatus.Reactivated
                : HostedOperationStatus.Active
            : completed
                ? HostedOperationStatus.Complete
                : available
                    ? HostedOperationStatus.Available
                    : HostedOperationStatus.Locked;
        if (!operation.Supported || !active && !completed)
        {
            return new(
                operation.Id,
                status,
                operation.TaskIds.Select(id => new HostedTaskProgress(id, HostedTaskStatus.Locked, 0)).ToArray()
            );
        }
        int? current = active ? ActiveTask(state, operation)?.Id : null;
        return new(
            operation.Id,
            status,
            operation
                .Tasks.Select(task =>
                {
                    long progress = active ? state.Tasks.GetValueOrDefault(task.Id) : task.Target;
                    var step =
                        progress >= task.Target ? HostedTaskStatus.Complete
                        : current == task.Id
                            ? state.Blocked ? HostedTaskStatus.Blocked
                                : HostedTaskStatus.Active
                        : HostedTaskStatus.Locked;
                    return new HostedTaskProgress(task.Id, step, progress);
                })
                .ToArray()
        );
    }

    private static HostedCategoryStatus Category(HostedOperationState state, HostedOperationCatalog.Directory directory) =>
        directory.Operations.Values.Where(operation => operation.Supported).All(operation => state.Completed.Contains(operation.Id))
            ? HostedCategoryStatus.Complete
            : HostedCategoryStatus.Active;

    private static HostedOperationCatalog.Directory Definitions(CatalogDbContext catalog) =>
        catalog.Definition(HostedOperationCatalog.Definitions, HostedOperationRules.Recommendations);

    private LiveWorld Resident() =>
        LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Hosted operations require the resident world.");
}
