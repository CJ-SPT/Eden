namespace Eden.Gameplay.Maps;

public enum MapVictoryKind
{
    TriglavianMinorVictory,
    EdencomFortress,
    EdencomMinorVictory,
}

public interface IMapVictorySystems
{
    IReadOnlyList<int> Systems(MapVictoryKind kind);
}
