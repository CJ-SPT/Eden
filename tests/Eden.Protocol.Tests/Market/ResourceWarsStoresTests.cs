using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Catalog;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.Protocol.Tests.Market;

public sealed class ResourceWarsStoresTests
{
    [Fact]
    public void ResourceWarsStoreDirectoryUsesReachableLoyaltyStationsWithDeterministicTies()
    {
        const int origin = 30000142;
        const int isolated = 30099999;
        const long amarr = 1000283;
        const long caldari = 1000284;
        const long gallente = 1000285;
        using TestWorld world = new(liveWorld: true);
        using (CatalogDbContext catalog = new(new WorldDatabase(world.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT INTO SolarSystem(Id,ConstellationId,Name) VALUES (30099999,20000020,'Isolated system');
                INSERT OR REPLACE INTO SourceRecord VALUES
                    ('client/systems','30000142','{{"securityStatus":0.9,"factionID":500001}}'),
                    ('client/systems','30000144','{{"securityStatus":0.8,"factionID":500003}}'),
                    ('client/systems','30099999','{{"securityStatus":0.9,"factionID":500004}}'),
                    ('client/stationoperations','14','{{"services":[25]}}'),
                    ('client/stationoperations','999','{{"services":[7]}}');
                INSERT INTO Station(Id,TypeId,OwnerId,SolarSystemId,OperationId,OrbitId,X,Y,Z) VALUES
                    (60000001,52678,1000035,30000142,999,40009087,0,0,0),
                    (60003759,52678,1000035,30000142,14,40009087,0,0,0),
                    (60003761,52678,1000035,30000144,14,40009087,0,0,0),
                    (60003762,52678,1000035,30099999,14,40009087,0,0,0);
                """
            );
        }

        using CorporationTestClient client = new(world, 1000001);
        var nearby = Read(client.CallService("RWManager", "get_closest_rw_stations", [origin]));
        Assert.Equal(new Dictionary<long, object?> { [amarr] = 60003761L, [caldari] = 60003759L }, nearby);
        Assert.Equal(
            new Dictionary<long, object?> { [gallente] = 60003762L },
            Read(client.CallService("RWManager", "get_closest_rw_stations", [isolated]))
        );
        Assert.IsType<PilotCallResult.Failure>(client.CallService("RWManager", "get_closest_rw_stations", [1L]));
        Assert.IsType<PilotCallResult.Failure>(client.CallService("RWManager", "get_closest_rw_stations", []));

        static Dictionary<long, object?> Read(PilotCallResult result) =>
            Assert.IsType<Dictionary<long, object?>>(
                BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply))
            );
    }
}
