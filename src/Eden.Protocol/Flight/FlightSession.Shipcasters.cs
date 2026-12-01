using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;

namespace Eden.Protocol.Flight;

internal sealed partial class FlightSession
{
    internal void StartShipcaster(IWarzoneShipcasters travel, ShipcasterJump request, ISystemObjects systems)
    {
        Checkpoint();
        if (!CanUseSelfModules || InWarp || PreparingWarp || MicroJumpSpooling || CapitalModuleActive || EntosisActive || Cloaked)
        {
            throw new InvalidDataException("Wait until your active ship can use the shipcaster.");
        }
        var destination = travel.Prepare(Pilot.PilotId, Pilot.ShipId, request);
        var objects = systems.Load(destination.System.Id);
        CancelSelfDestruct();
        CancelGateCloak();
        EndUndockProtection(publish: false);
        PilotNavigationRevision++;
        _travel.BeginGate(
            new(request.LauncherId, destination.LandingPad, destination.System, objects, Shipcaster: new(travel, destination)),
            Stamp,
            clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()
        );
        ReleaseTether();
        missiles?.Cancel(Pilot.PilotId, Pilot.ShipId);
        drones?.Release(Pilot.PilotId, Pilot.ShipId);
        tackle?.Disconnect(Pilot.PilotId, Pilot.ShipId);
        electronicWarfare?.Cancel(Pilot.PilotId, Pilot.ShipId, incoming: true);
        SetAtRest();
        Update(new DestinyCommand.Stop(Pilot.ShipId));
        Update(
            new DestinyCommand.JumpOut(Pilot.ShipId, request.LauncherId, destination.System.Id, JumpDurationTicks * 1000, Shipcaster: true)
        );
        space.Publish(CreateContact());
    }

    private void RefreshShipcaster()
    {
        if (_shipcasters?.Contacts(Pilot.SystemId) is [var contact])
        {
            Scene.RefreshShipcaster(SceneContext, contact);
        }
    }
}
