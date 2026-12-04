using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;

namespace Eden.Protocol.Flight;

internal sealed partial class FlightSession
{
    internal void StartShipcaster(IWarzoneShipcasters travel, ShipcasterJump request, ISystemObjects systems)
    {
        StartShipcaster(() =>
        {
            var transit = travel.Prepare(Pilot.PilotId, Pilot.ShipId, request);
            return new(
                request.LauncherId,
                transit.LandingPad,
                transit.System,
                systems.Load(transit.System.Id),
                Shipcaster: (pilotId, shipId) => travel.Transfer(pilotId, shipId, transit)
            );
        });
    }

    internal void StartStarterShipcaster(IStarterShipcasters travel, long launcher, ISystemObjects systems)
    {
        StartShipcaster(() =>
        {
            var route = travel.Prepare(Pilot.PilotId, Pilot.ShipId, launcher);
            return new(
                launcher,
                route.Landing,
                route.Destination,
                systems.Load(route.Destination.Id),
                Shipcaster: (pilotId, shipId) => travel.Transfer(pilotId, shipId, route)
            );
        });
    }

    internal bool CanStartSystemTravel =>
        CanUseSelfModules
        && !InWarp
        && !PreparingWarp
        && !MicroJumpSpooling
        && !CapitalModuleActive
        && !EntosisActive
        && !SkyhookRaidLinkActive
        && !Cloaked;

    private void StartShipcaster(Func<GateDestination> prepare)
    {
        Checkpoint();
        if (!CanStartSystemTravel)
        {
            throw new InvalidDataException("Wait until your active ship can use the shipcaster.");
        }
        var destination = prepare();
        CancelSelfDestruct();
        CancelGateCloak();
        EndUndockProtection(publish: false);
        PilotNavigationRevision++;
        _travel.BeginGate(destination, Stamp, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        ReleaseTether();
        missiles?.Cancel(Pilot.PilotId, Pilot.ShipId);
        drones?.Release(Pilot.PilotId, Pilot.ShipId);
        tackle?.Disconnect(Pilot.PilotId, Pilot.ShipId);
        electronicWarfare?.Cancel(Pilot.PilotId, Pilot.ShipId, incoming: true);
        SetAtRest();
        Update(new DestinyCommand.Stop(Pilot.ShipId));
        Update(
            new DestinyCommand.JumpOut(
                Pilot.ShipId,
                destination.SourceId,
                destination.System.Id,
                JumpDurationTicks * 1000,
                Shipcaster: true
            )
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
