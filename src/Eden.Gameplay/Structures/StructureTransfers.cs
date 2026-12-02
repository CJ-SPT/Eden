namespace Eden.Gameplay.Structures;

public readonly record struct StructureOwnershipTransfer(long StructureId, int PreviousCorporationId, int ReceivingCorporationId);

public interface IPilotStructureTransfers
{
    void Transfer(long pilotId, StructureOwnershipTransfer transfer);
}
