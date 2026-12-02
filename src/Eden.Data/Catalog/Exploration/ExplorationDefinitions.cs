using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;

namespace Eden.Data.Catalog.Exploration;

public sealed record ExplorationContainerDefinition(int TypeId, int Difficulty, SpacePosition Position)
{
    public ExplorationKind? AnalyzerKind { get; init; }
    public bool Optional { get; init; }
    public ExplorationControl Control { get; init; }
    public int? UnlockAfter { get; init; }
}

public sealed record ExplorationDefinition(
    int DungeonId,
    int NameId,
    string Name,
    int FactionId,
    ExplorationKind Kind,
    int Band,
    int Difficulty,
    IReadOnlyList<ExplorationContainerDefinition> Containers
)
{
    public int RoomId { get; init; }
    public IReadOnlyList<StaticSpaceObject> Scenery { get; init; } = [];
    public int WormholeClass { get; init; }
    public RareExplorationKind? RareKind { get; init; }
}

public sealed record ExplorationDefinitions(int Build, IReadOnlyList<ExplorationDefinition> Sites);
