using Eden.Gameplay.Exploration;

namespace Eden.Data.World.Exploration;

public sealed class SavedResourceWarsExpedition
{
    public int SystemId { get; set; }
    public ResourceWarsRun Run { get; set; } = null!;
}
