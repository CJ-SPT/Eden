using Eden.Data.World.Characters;
using Eden.Data.World.NodeGraphs;
using Eden.Gameplay.NodeGraphs;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.NodeGraphs;

internal sealed partial class QaNodeGraphRuntime
{
    private MapRun? _map;
    private QaNodeGraphCommand.CompleteMapTask? _lastMapCompletion;

    private QaNodeGraphResult StartMap(QaNodeGraphOwner owner)
    {
        if (_run is not null)
        {
            throw new InvalidDataException("Stop the active QA graph before starting the map lesson.");
        }
        if (_map is { } existing)
        {
            return new([], StartedInstance: existing.Id);
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (!QaMapLessonCatalog.Available(catalog))
        {
            throw new InvalidDataException("The mounted map lesson graph is unavailable.");
        }
        using var world = MapWorld().Economy.Begin(new(pilots: [owner.PilotId]));
        int station = MapStation(world, owner) ?? throw new InvalidDataException("Start the map lesson while docked at an NPC station.");
        if (catalog.Definitions.FindStation(station) is null)
        {
            throw new InvalidDataException("Start the map lesson at a mounted station.");
        }
        var checkpoint =
            world.Set<SavedQaMapCheckpoint>().Find(owner.PilotId)
            ?? world.Add(new SavedQaMapCheckpoint { PilotId = owner.PilotId, Checkpoint = QaMapLessonRules.FirstCheckpoint }).Entity;
        if (checkpoint.Checkpoint == QaMapLessonRules.CompletedCheckpoint)
        {
            throw new InvalidDataException("This pilot has already completed the map lesson.");
        }
        var lesson = new MapRun(station, checkpoint.Checkpoint);
        world.Commit();
        _lastMapCompletion = null;
        _map = lesson;

        lesson.History.AddRange([
            MapLog(lesson, QaNodeGraphEvent.Starting),
            MapLog(lesson, QaNodeGraphEvent.RootInstanceSet),
            MapLog(lesson, QaNodeGraphEvent.Started),
        ]);
        int task = QaMapLessonRules.Task(lesson.Checkpoint);
        return new(
            _subscribed ? lesson.History.ToArray() : [],
            StartedInstance: lesson.Id,
            MapEvents:
            [
                new QaMapLessonEvent.Start(lesson.ClientId, lesson.Id, station, task),
                new QaMapLessonEvent.Activate(lesson.ClientId, task),
            ]
        );
    }

    private QaNodeGraphResult ProcessMap(QaNodeGraphOwner owner, QaNodeGraphCommand.MapMessage message)
    {
        if (message.Equals(_lastMapCompletion))
        {
            return new([]);
        }
        if (_map is not { } lesson || lesson.Id != message.InstanceId)
        {
            throw new InvalidDataException("Choose the active map lesson belonging to this pilot session.");
        }
        switch (message)
        {
            case QaNodeGraphCommand.DisableMap { ClientGraphId: QaMapLessonRules.ClientGraphId }:
                return StopMap(lesson);
            case QaNodeGraphCommand.MapOffPath { ClientGraphId: QaMapLessonRules.ClientGraphId } offPath:
                bool away = MapWorld()
                    .Economy.Inspect(world => MapStation(world, owner) != lesson.LocationId, new(pilots: [owner.PilotId]));
                if (offPath.Away != away)
                {
                    throw new InvalidDataException("The map lesson location has already changed.");
                }
                lesson.Away = away;
                return new([]);
            case QaNodeGraphCommand.CompleteMapTask completion
                when completion.Task is > 0
                    && completion.Task <= QaMapLessonRules.TaskGraphs.Length
                    && completion.ClientGraphId == QaMapLessonRules.TaskGraphs[completion.Task - 1]:
                return CompleteMapTask(owner, lesson, completion);
            default:
                throw new InvalidDataException("That message does not belong to the mounted map lesson.");
        }
    }

    private QaNodeGraphResult CompleteMapTask(QaNodeGraphOwner owner, MapRun lesson, QaNodeGraphCommand.CompleteMapTask completion)
    {
        using var world = MapWorld().Economy.Begin(new(pilots: [owner.PilotId]));
        if (MapStation(world, owner) != lesson.LocationId || lesson.Away)
        {
            throw new InvalidDataException("Return to the lesson's station to continue.");
        }
        if (world.Set<SavedQaMapCheckpoint>().Find(owner.PilotId) is not { } checkpoint || checkpoint.Checkpoint != lesson.Checkpoint)
        {
            throw new InvalidDataException("Restart this map lesson from the pilot's saved checkpoint.");
        }
        if (completion.Task != QaMapLessonRules.Task(checkpoint.Checkpoint))
        {
            throw new InvalidDataException("Complete the current map lesson step first.");
        }
        int next = ++checkpoint.Checkpoint;
        world.Commit();
        lesson.Checkpoint = next;
        var result =
            next == QaMapLessonRules.CompletedCheckpoint
                ? StopMap(lesson)
                : new QaNodeGraphResult([], MapEvents: [new QaMapLessonEvent.Activate(lesson.ClientId, QaMapLessonRules.Task(next))]);
        _lastMapCompletion = completion;
        return result;
    }

    private QaNodeGraphResult StopMap(MapRun lesson)
    {
        _stopped = lesson.Id;
        _map = null;
        _lastMapCompletion = null;
        return new(_subscribed ? [MapLog(lesson, QaNodeGraphEvent.Stopped)] : [], MapEvents: [new QaMapLessonEvent.Stop(lesson.ClientId)]);
    }

    private QaNodeGraphLog MapLog(MapRun lesson, QaNodeGraphEvent entry) =>
        new(lesson.Id, clock.GetUtcNow(), entry, GraphId: QaMapLessonRules.ServerGraphId);

    private LiveWorld MapWorld() =>
        LiveWorld.Find(database.Path) ?? throw new InvalidDataException("The resident map lesson is unavailable.");

    private static int? MapStation(WorldAction world, QaNodeGraphOwner owner) =>
        world.Pilots.Find(owner.PilotId) is { } pilot
        && pilot.AccountId == owner.AccountId
        && world.Set<SavedCharacterDeletion>().Find(owner.PilotId)?.DeletedAt is null
        && pilot.ActiveShip is { Position: null, StructureId: null, StationId: > 0 } ship
        && ship.OwnerId == owner.PilotId
            ? ship.StationId
            : null;

    private sealed class MapRun(int locationId, int checkpoint)
    {
        internal Guid Id { get; } = Guid.NewGuid();
        internal Guid ClientId { get; } = Guid.NewGuid();
        internal int LocationId { get; } = locationId;
        internal int Checkpoint { get; set; } = checkpoint;
        internal bool Away { get; set; }
        internal List<QaNodeGraphLog> History { get; } = [];
    }
}
