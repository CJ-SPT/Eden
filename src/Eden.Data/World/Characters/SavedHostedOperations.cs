using Eden.Gameplay.Characters;

namespace Eden.Data.World.Characters;

public sealed class SavedHostedOperations
{
    public long PilotId { get; set; }
    public HostedOperationState State { get; set; } = HostedOperationState.Empty;
}
