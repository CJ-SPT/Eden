using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;

namespace Eden.Protocol.Flight;

internal sealed partial class FlightSession
{
    internal bool IsVacantShip(long id) => Scene.VisiblePeers.Any(peer => peer.Vacant && peer.Pilot.ShipId == id);

    internal bool CanChangeShipInSpace =>
        CanTarget
        && !PreparingWarp
        && !_disconnecting
        && !MicroJumpSpooling
        && !SubcapitalFieldSpooling
        && !CapitalModuleActive
        && !EntosisActive
        && !SkyhookRaidLinkActive;

    internal void ApplySpaceBoarding(SpaceBoardingResult result, IReadOnlyList<InventoryItem> replacementItems)
    {
        using var system = space.UseSystem(Pilot.SystemId);
        long departed = Pilot.ShipId;
        Scene.StopNpcWeapons(departed);
        LeaveSpace(keepBallpark: true);
        PilotNavigationRevision++;
        _travel.Reset();
        Pilot = result.Pilot;
        ModuleEffects.AdoptHull(Pilot.Flight, replacementItems);
        _compressionFacilities = [];
        _navigation.AdoptHull();
        _navigation.SetVelocity(result.Velocity ?? SpacePosition.Zero);
        _simulatedStamp = Stamp;
        PublishMotion();
        var arrival = CreateContact();
        Scene.ApplySpaceBoarding(SceneContext, result, departed, arrival);
        space.Publish(arrival);
    }
}
