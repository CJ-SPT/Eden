using Eden.Gameplay.Flight;

namespace Eden.Gameplay.Agents;

public enum MissionBookmarkRole
{
    Dungeon,
    Objective,
    Pickup,
    Destination,
}

public sealed record MissionBookmarkDestination(long TargetId, SpacePosition? Point = null);

public static class MissionBookmarkRules
{
    public static MissionBookmarkDestination? Resolve(MissionOffer? offer, MissionBookmarkRole role, int systemId)
    {
        if (offer is not { State: MissionState.Accepted })
        {
            return null;
        }

        return offer switch
        {
            { Kind: MissionKind.Combat or MissionKind.Mining, RequiresScanner: false }
                when role == MissionBookmarkRole.Dungeon && offer.SystemId == systemId => new(
                MissionRules.FirstSiteId + offer.Id,
                offer.Position
            ),
            { Kind: MissionKind.AgentHandoff, EpicArcTargetAgentId: long destination }
                when role is MissionBookmarkRole.Objective or MissionBookmarkRole.Destination && offer.EpicArcTargetSystem == systemId =>
                new(offer.EpicArcTargetStation is int station ? station : destination),
            { Cargo: { } cargo } when role == MissionBookmarkRole.Pickup && cargo.PickupSystemId == systemId => new(cargo.PickupStation),
            { Cargo: { } cargo } when role == MissionBookmarkRole.Destination && offer.SystemId == systemId => new(
                cargo.DestinationStation
            ),
            { Retrieval: not null, Agent: { MissionLocationId: int issuerLocation, SystemId: int issuerSystem } }
                when role == MissionBookmarkRole.Destination && issuerSystem == systemId => new(issuerLocation),
            _ => null,
        };
    }
}
