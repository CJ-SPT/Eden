using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Structures;

public sealed record StarbaseControlToken(long BatteryId, long PilotId, long ShipId, int SystemId, long SessionId);

public sealed record StarbaseManualCycle(long TargetId, long StartedAt, long EndsAt, long RemainingRepeats);

public sealed record StarbaseManualState(
    StarbaseControlToken Token,
    long ConnectionId,
    StructureTargetLock? Target = null,
    StarbaseManualCycle? Cycle = null
);

public sealed record StarbaseManualAdmission(
    StarbaseManualState State,
    InventoryItem Item,
    IReadOnlyDictionary<DogmaAttributeId, double> Attributes,
    long At
);

public interface IStarbaseManualControl
{
    StarbaseManualAdmission Acquire(StarbaseControlToken token);
    StarbaseManualState AddTarget(StarbaseControlToken token, long targetId);
    StarbaseManualState RemoveTarget(StarbaseControlToken token, long targetId);
    StarbaseManualState Activate(StarbaseControlToken token, long targetId, long repeats);
    StarbaseManualState Deactivate(StarbaseControlToken token);
    StarbaseManualState? Advance(StarbaseControlToken token);
    bool Release(StarbaseControlToken token);
}
