using Eden.Gameplay.Information;
using Eden.Infrastructure.Registration;
using Eden.World.Storage;

namespace Eden.World.Information;

[Injectable(InjectionType.Singleton)]
internal sealed class ClusterLocationDirectory(WorldDatabase database) : IClusterLocationRoutes
{
    public bool Hosts(ClusterLocationService service, int address) =>
        service switch
        {
            ClusterLocationService.SolarSystem => database.Catalog.Systems.ContainsKey(address),
            ClusterLocationService.Station => database.Catalog.Stations.ContainsKey(address),
            _ => false,
        };
}
