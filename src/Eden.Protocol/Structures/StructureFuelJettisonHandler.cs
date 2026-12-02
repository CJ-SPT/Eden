using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Structures;

[Injectable]
internal sealed class StructureFuelJettisonHandler(IPilotStructures structures) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        if ((service, method) != ("structure", "JettisonStructureFuel"))
        {
            return PilotCallResult.Unsupported;
        }
        try
        {
            if (context.StructureControl is not { Token: var control } || args is not [List<object?> ids] || keywords is { Count: > 0 })
            {
                throw new InvalidDataException("Choose fuel stacks from the structure you control.");
            }
            var changes = structures.JettisonFuel(control, BlueRead.PositiveIds(ids, "fuel item IDs"));
            foreach (var change in changes)
            {
                InventoryChangesWire.NotifyItemChange(context, change);
            }
            if (changes.Count != 0)
            {
                context.Flight.RefreshWrecks();
            }
            return PilotCallResult.None;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}
