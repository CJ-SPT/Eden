using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.World.Catalog;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.Protocol.Tests.Fixtures;

internal static class CapsuleTestData
{
    internal static void Load(TestWorld world)
    {
        string path = new WorldDatabase(world.Path).CatalogPath;
        PassiveCatalogFixture.LoadUtilityHulls(path, new HashSet<int> { FleetDefinitions.CapsuleType });
        PassiveCatalogFixture.LoadImplants(path, new HashSet<int> { ImplantRules.AuroralType });
        using CatalogDbContext catalog = new(path, writable: true);
        const int auroral = FleetDefinitions.AuroralCapsuleType;
        const int standard = FleetDefinitions.CapsuleType;
        const string name = "Capsule - Genolution 'Auroral' 197-variant";
        const string profile = "{\"published\":1,\"techLevel\":1,\"metaGroupID\":4,\"volume\":1000}";
        const string dogma = "{\"dogmaEffects\":[]}";
        // The build-3662168 capsule attributes differ only at 76, 633 and 1692.
        catalog.Database.ExecuteSql(
            $"""
            INSERT INTO ItemType SELECT {auroral},{name},GroupId,Mass,Radius,Capacity FROM ItemType WHERE Id={standard};
            INSERT INTO TypeAttribute SELECT {auroral},AttributeId,Value FROM TypeAttribute WHERE ItemTypeId={standard};
            INSERT OR IGNORE INTO DogmaAttribute VALUES (633,'metaLevel'),(1692,'metaGroupID');
            INSERT OR REPLACE INTO TypeAttribute VALUES ({auroral},76,60000),({auroral},633,9),({auroral},1692,4);
            INSERT INTO SourceRecord VALUES ('client/types',{auroral.ToString()},{profile}),
                ('client/typedogma',{auroral.ToString()},{dogma});
            """
        );
    }
}
