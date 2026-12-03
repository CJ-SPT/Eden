using Eden.Gameplay.Exploration;

namespace Eden.Data.World.Exploration;

public sealed class SavedVoidSpaceRun
{
    public long PilotId { get; set; }
    public VoidSpaceRun State { get; set; } = null!;
}
