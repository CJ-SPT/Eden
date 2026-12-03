using Eden.Gameplay.Flight;

namespace Eden.Gameplay.Exploration;

public sealed record AbyssalContentPlan(
    long RunId,
    int SystemId,
    int CurrentRoom,
    int FilamentTypeId,
    int Tier,
    AbyssalWeather Weather,
    AbyssalMode Mode,
    int ContentVersion,
    int Seed,
    IReadOnlyList<AbyssalPlannedRoom> Rooms
);

public sealed record AbyssalPlannedRoom(
    int Room,
    AbyssalScene Scene,
    SpacePosition Center,
    long ConduitId,
    SpacePosition Conduit,
    SpacePosition Cache,
    IReadOnlyList<AbyssalScenery> Scenery,
    IReadOnlyList<AbyssalField> EnvironmentalFields,
    IReadOnlyList<AbyssalPlannedOpponent> Opponents
);

public sealed record AbyssalPlannedOpponent(int TypeId, int FactionId, SpacePosition Position);

public interface IAbyssalContentInspection
{
    AbyssalContentPlan? ReadAtShip(long pilotId, long shipId, int systemId);
}
