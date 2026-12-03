namespace Eden.Gameplay.Information;

// Build 3662168 cluster/__init__.pyj address service IDs.
public enum ClusterLocationService
{
    SolarSystem = 2,
    Station = 3,
}

public interface IClusterLocationRoutes
{
    bool Hosts(ClusterLocationService service, int address);
}
