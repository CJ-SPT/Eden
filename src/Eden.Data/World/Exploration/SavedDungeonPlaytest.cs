using Eden.Gameplay.Exploration;

namespace Eden.Data.World.Exploration;

public sealed class SavedDungeonPlaytest
{
    public int Slot { get; set; }
    public required DungeonPlaytestRun Run { get; set; }
}
