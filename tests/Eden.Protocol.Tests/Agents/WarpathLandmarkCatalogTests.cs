using Eden.Gameplay.Agents;
using Eden.Gameplay.Flight;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed class WarpathLandmarkCatalogTests
{
    [Fact]
    public void EnabledHostPublishesTheMountedStatueBesideTheAbagawaGate()
    {
        using TestWorld fixture = new();
        WorldDatabase database = new(fixture.Path);
        Prepare(database.CatalogPath);

        using var disabled = ServerServices.Build(database, warpath: new(new DateOnly(2026, 12, 3), ObserveLandmark: false));
        using var enabled = ServerServices.Build(database, warpath: new(new DateOnly(2026, 12, 3), ObserveLandmark: true));
        var contacts = enabled.GetRequiredService<ISystemObjects>();
        Assert.DoesNotContain(disabled.GetRequiredService<ISystemObjects>().Load(WarpathLandmark.SystemId), IsLandmark);
        Assert.DoesNotContain(contacts.Load(30_000_147), IsLandmark);
        var objects = contacts.Load(WarpathLandmark.SystemId);
        var statue = Assert.Single(objects, IsLandmark);
        var gate = Assert.Single(objects, item => item.Id == 50_002_751);
        Assert.Equal(30_000_147, gate.DestinationSystemId);
        Assert.Equal(WarpathLandmark.TypeId, statue.TypeId);
        Assert.Equal("Journey of Katia Sae Memorial", statue.Name);
        Assert.Equal(8_500f, statue.Radius);
        Assert.Equal(new SpacePosition(-15_000, -5_000, -40_000), statue.Position - gate.Position);

        static bool IsLandmark(StaticSpaceObject item) => item.Id == WarpathLandmark.ObjectId;
    }

    internal static void Prepare(string catalogPath)
    {
        const string saisio = """{"securityStatus":0.7}""";
        const string abagawa = """{"securityStatus":0.6}""";
        const string memorial = """
            {"dungeonID":8538,"archetypeID":2,"rooms":{"27079":{"objects":{
                "1066639":{"objectID":1066639,"typeID":52203,"position":{"x":-15000,"y":-5000,"z":-40000}}}}}}
            """;
        using CatalogDbContext catalog = new(catalogPath, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR IGNORE INTO Region VALUES (10000002,'The Forge');
            INSERT OR IGNORE INTO Constellation VALUES (20000021,'Okomon',10000002);
            INSERT OR IGNORE INTO SolarSystem VALUES (30000146,'Saisio',20000021),(30000147,'Abagawa',20000021);
            INSERT OR IGNORE INTO ItemGroup VALUES (226,'Large Collidable Object',2);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Radius) VALUES (52203,'Journey of Katia Sae Memorial',226,8500);
            INSERT OR IGNORE INTO Stargate VALUES (50002751,30000146,50003147),(50003147,30000147,50002751);
            INSERT OR IGNORE INTO Celestial(Id,SolarSystemId,TypeId,GroupId,X,Y,Z) VALUES
                (50002751,30000146,16,10,680142151680,-87662960640,-357513338880),
                (50003147,30000147,16,10,-543090892800,63031910400,2426327654400);
            """
        );
        catalog.Database.ExecuteSql(
            $"""
            INSERT OR IGNORE INTO SourceRecord VALUES
                ('client/systems','30000146',{saisio}),
                ('client/systems','30000147',{abagawa}),
                ('client/dungeons','8538',{memorial});
            """
        );
    }
}
