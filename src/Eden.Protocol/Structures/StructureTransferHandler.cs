using Eden.Gameplay.Planetary;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Structures;

[Injectable]
internal sealed class StructureTransferHandler(IPilotStructureTransfers transfers, IStructureContacts contacts) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        // The same park method also handles planetary customs offices in their own ID range.
        if (
            (service, method) != ("beyonce", "CmdTransferCorpAssetOwnership")
            || args.FirstOrDefault() is not long structureId
            || structureId < StructureRules.FirstStructureId
            || PlanetaryRules.IsOffice(structureId)
        )
        {
            return PilotCallResult.Unsupported;
        }
        if (
            args is not [long _, long previous, long receiving]
            || previous is <= 0 or > int.MaxValue
            || receiving is <= 0 or > int.MaxValue
            || keywords is { Count: > 0 }
            || !context.Flight.CanTarget
        )
        {
            return new PilotCallResult.Failure("Choose an online structure and valid corporation owners while in space.");
        }
        try
        {
            context.Flight.Checkpoint();
            if (!context.Flight.CanTarget)
            {
                throw new InvalidDataException("Wait for the system transition before transferring the structure.");
            }
            transfers.Transfer(context.Pilot.PilotId, new(structureId, (int)previous, (int)receiving));
            context.Notifications.Add(new StructureCorporationDirectoryChanged());
            context.Flight.RefreshStructures(contacts.Contacts(context.Pilot.SystemId));
            return PilotCallResult.None;
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }
}
