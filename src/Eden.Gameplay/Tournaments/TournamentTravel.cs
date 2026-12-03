using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Tournaments;

public sealed record TournamentTravelSession(long PilotId, long ShipId, long ConnectionId, int SystemId, long LocationId, bool Ready);

public sealed record TournamentArrival(int OriginSystem, long OriginLocation, long ConnectionId, DockedPilot Pilot, InventoryChange Ship);

public interface ITournamentTravelPresence
{
    TournamentTravelSession? Session(long pilotId);
    void Deliver(TournamentArrival arrival);
}
