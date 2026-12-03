using Eden.Gameplay.Docking;

namespace Eden.Gameplay.Flight;

public sealed record StarterShipcasterRoute(int Origin, StaticSpaceObject Launcher, StaticSpaceObject Landing, FlightSystem Destination);

public interface IStarterShipcasters
{
    bool CanJump(long pilotId);
    StarterShipcasterRoute Prepare(long pilotId, long shipId, long launcherId);
    DockedPilot Transfer(long pilotId, long shipId, StarterShipcasterRoute route);
}
