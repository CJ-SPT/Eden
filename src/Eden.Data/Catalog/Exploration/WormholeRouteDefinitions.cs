using System.Collections.Immutable;

namespace Eden.Data.Catalog.Exploration;

public sealed record WormholeRouteDefinitions(
    int Build,
    ImmutableDictionary<int, ImmutableArray<int>> Statics,
    ImmutableArray<int> Observatories,
    ImmutableDictionary<int, WormholeDungeonDefinition> Unidentified
);

public sealed record WormholeDungeonDefinition(
    int Id,
    int NameId,
    int FactionId,
    int Difficulty,
    int ArchetypeId,
    WormholeWarpOffset WarpOffset
);

public sealed record WormholeWarpOffset(double X, double Y, double Z);
