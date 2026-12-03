using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Persistence;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class UniversalSearchTests
{
    [Fact]
    public void NativeLegacyDirectoryLookupsUseCommittedNamesAndPinnedRowShapes()
    {
        using TestWorld db = new(liveWorld: true);
        Prepare(db);
        PlayerCorporationTests.Prepare(db);
        using (CatalogDbContext catalog = new(new WorldDatabase(db.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR REPLACE INTO SourceRecord(Dataset,Key,Data) VALUES
                ('client/npccorporations','1000035','{{"tickerName":"CN","factionID":500001}}');
                """
            );
        }
        var details = PlayerCorporationTests.Details();
        int corporation = db.Services.GetRequiredService<IPlayerCorporations>().Create(90000001, details).Corporation.Id;
        using CourierServiceTests.Client client = new(db, CalendarTestData.Clock(), 1000001);
        Assert.Same(PilotCallResult.Unsupported, Call("LookupCorporations", "Caldari Navy"));
        client.Refresh();

        var npc = Row("LookupCorporations", "Caldari Navy");
        Assert.Equal(1000035L, npc["corporationID"]);
        Assert.Equal("Caldari Navy", npc["corporationName"]);
        Assert.Equal("CN", BlueRead.Text(Assert.IsType<byte[]>(npc["tickerName"])));
        Assert.Equal(500001L, npc["factionID"]);
        Assert.Equal(true, npc["isNPC"]);

        var player = Row("LookupCorporations", new BlueUnicode(details.Name), 3L);
        Assert.Equal((long)corporation, player["corporationID"]);
        Assert.Equal(details.Ticker, BlueRead.Text(Assert.IsType<byte[]>(player["tickerName"])));
        Assert.Equal(false, player["isNPC"]);
        Assert.Equal(500001L, Row("LookupFactions", "Caldari State")["factionID"]);
        Assert.Equal(AgentTestData.NonAgent, Row("LookupOwners", "Public CEO", 3L)["ownerID"]);
        var faction = Row("LookupOwners", "Caldari State", 3L);
        Assert.Equal(500001L, faction["ownerID"]);
        Assert.Equal(19L, faction["groupID"]);
        Assert.Equal(30L, faction["typeID"]);

        var system = Row("LookupLocationsByGroup", 5L, "Jita");
        Assert.Equal(30000142L, system["itemID"]);
        Assert.Equal(30000142L, system["solarSystemID"]);
        Assert.Equal(20000020L, system["constellationID"]);
        Assert.Equal(10000002L, system["regionID"]);
        Assert.Equal("Jita", system["itemName"]);
        Assert.Empty(Assert.IsType<List<object?>>(Reply(Call("LookupFactions", "does not exist"))));
        Assert.Same(PilotCallResult.Unsupported, Call("LookupLocationsByGroup", 9L, "Jita"));
        Assert.IsType<PilotCallResult.Failure>(Call("LookupLocationsByGroup", 5L, "Jita", 4L));
        Assert.IsType<PilotCallResult.Failure>(Call("LookupOwners", " "));
        Assert.Empty(client.Context.Notifications);

        PilotCallResult Call(string method, params object?[] args) => client.Call(method, args, "lookupSvc");
        Dictionary<string, object?> Row(string method, params object?[] args)
        {
            object? value = Assert.Single(Assert.IsType<List<object?>>(Reply(Call(method, args))));
            var row = Assert.IsType<BlueInstance>(value);
            Assert.Equal("utillib.KeyVal", row.Name);
            return BlueRead.Fields(row.State);
        }
    }

    [Fact]
    public void NativeKnownLocationsSearchUsesPinnedCelestialNamesGroupsAndBounds()
    {
        using TestWorld db = new(liveWorld: true);
        string path = db.Services.GetRequiredService<WorldDatabase>().CatalogPath;
        using (CatalogDbContext catalog = new(path, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT INTO ItemGroup(Id,Name,CategoryId) VALUES (6,'Sun',2),(7,'Planet',2),(9,'Asteroid Belt',2);
                INSERT INTO ItemType(Id,Name,GroupId) VALUES (3796,'Sun',6),(2016,'Planet',7),(15,'Asteroid Belt',9);
                INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,X,Y,Z) VALUES
                    (40009076,30000142,3796,6,0,0,0),
                    (40009082,30000142,2016,7,1,2,3),
                    (40009092,30000142,15,9,3,2,1);
                INSERT INTO SourceRecord(Dataset,Key,Data) VALUES
                    ('map/celestials','40009076','{{}}'),
                    ('map/celestials','40009082','{{"celestialIndex":4,"celestialNameID":900010}}'),
                    ('map/celestials','40009087','{{"celestialIndex":4,"orbitIndex":4}}'),
                    ('map/celestials','40009092','{{"celestialIndex":4,"orbitIndex":2}}'),
                    ('client/asteroidcountbytypeidbeltid','40009092','{{}}'),
                    ('map/celestials','50001249','{{"celestialNameID":30000144}}'),
                    ('client/localization_fsd_en-us','900010','{{"text":"Éden Prime"}}');
                WITH RECURSIVE ids(n) AS (VALUES(0) UNION ALL SELECT n+1 FROM ids WHERE n<504)
                INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,X,Y,Z)
                    SELECT 41000000+n,30000142,52673,8,0,0,0 FROM ids;
                WITH RECURSIVE ids(n) AS (VALUES(0) UNION ALL SELECT n+1 FROM ids WHERE n<504)
                INSERT INTO SourceRecord(Dataset,Key,Data)
                    SELECT 'map/celestials',CAST(41000000+n AS TEXT),json_object('celestialNameID',910000+n) FROM ids
                    UNION ALL
                    SELECT 'client/localization_fsd_en-us',CAST(910000+n AS TEXT),json_object('text',printf('Public Moon %03d',n)) FROM ids;
                """
            );
        }

        using CourierServiceTests.Client client = new(db, CalendarTestData.Clock(), 1000001);
        Assert.Same(PilotCallResult.Unsupported, Call(8L, "Jita"));
        client.Refresh();
        var moon = Row(8, "Moon JITA iv 4");
        Assert.Equal(40009087L, moon["itemID"]);
        Assert.Equal("Jita IV - Moon 4", moon["itemName"]);
        Assert.Equal(52673L, moon["typeID"]);
        Assert.Equal(8L, moon["groupID"]);
        Assert.Equal(30000142L, moon["solarSystemID"]);
        Assert.Equal(20000020L, moon["constellationID"]);
        Assert.Equal(10000002L, moon["regionID"]);
        Assert.Equal("Jita - Star", Row(6, "Jita Star")["itemName"]);
        Assert.Equal("Éden Prime", Row(7, "éden pri")["itemName"]);
        Assert.Equal("Jita IV - Asteroid Belt 2", Row(9, "jita belt")["itemName"]);
        Assert.Equal(50001249L, Row(10, "Perimeter")["itemID"]);
        Assert.Empty(Rows(7, "Jita"));
        Assert.Empty(Rows(12, "Jita"));
        Assert.IsType<PilotCallResult.Failure>(Call(long.MaxValue, "Jita"));
        Assert.IsType<PilotCallResult.Failure>(Call(8L, " "));
        Assert.IsType<PilotCallResult.Failure>(Call(8L, "Jita", 0L));
        Assert.IsType<PilotCallResult.Failure>(
            client.Call("LookupKnownLocationsByGroup", [8L, "Jita"], "lookupSvc", new() { ["exact"] = 0L })
        );

        var bounded = Rows(8, "Public Moon");
        Assert.Equal(CharacterSearchRules.MaximumResults, bounded.Count);
        Assert.Equal(41000000L, Fields(bounded[0])["itemID"]);
        Assert.Equal(41000499L, Fields(bounded[^1])["itemID"]);
        using (CatalogDbContext catalog = new(path, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                "UPDATE SourceRecord SET Data=json_object('text','New Celestial Name') "
                    + "WHERE Dataset='client/localization_fsd_en-us' AND Key='900010'"
            );
        }
        Assert.Empty(Rows(7, "Éden"));
        Assert.Equal(40009082L, Row(7, "New Celestial")["itemID"]);

        PilotCallResult Call(params object?[] args) => client.Call("LookupKnownLocationsByGroup", args, "lookupSvc");
        List<object?> Rows(long group, string query) => Assert.IsType<List<object?>>(Reply(Call(group, new BlueUnicode(query))));
        Dictionary<string, object?> Row(long group, string query) => Fields(Assert.Single(Rows(group, query)));
        static Dictionary<string, object?> Fields(object? value)
        {
            var row = Assert.IsType<BlueInstance>(value);
            Assert.Equal("utillib.KeyVal", row.Name);
            return BlueRead.Fields(row.State);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MixedNativeSearchFindsEveryAvailableCategoryAndResolvesOwners(bool liveWorld)
    {
        using TestWorld db = new(liveWorld: liveWorld);
        Prepare(db);
        PlayerCorporationTests.Prepare(db);
        int corporation = db
            .Services.GetRequiredService<IPlayerCorporations>()
            .Create(90000001, PlayerCorporationTests.Details())
            .Corporation.Id;
        using CourierServiceTests.Client client = new(db, CalendarTestData.Clock(), 1000001);
        Assert.Same(PilotCallResult.Unsupported, client.Call("Query", Args("Jita", SearchCategory.SolarSystem), "search"));
        client.Refresh();
        var examples = new (SearchCategory Category, string Query, long Id)[]
        {
            (SearchCategory.Agent, "Agent Étoile", AgentTestData.AgentId),
            (SearchCategory.Character, "Public CEO", AgentTestData.NonAgent),
            (SearchCategory.Character, "Eden Pilot", 90000001),
            (SearchCategory.Corporation, "Caldari Navy", 1000035),
            (SearchCategory.Corporation, "Eden Explorers", corporation),
            (SearchCategory.Faction, "Caldari State", 500001),
            (SearchCategory.Constellation, "Kimotoro", 20000020),
            (SearchCategory.SolarSystem, "Jita", 30000142),
            (SearchCategory.Region, "The Forge", 10000002),
            (SearchCategory.Station, "Jita", 60003760),
            (SearchCategory.ItemType, "Ibis", 601),
        };
        foreach (var (category, query, id) in examples)
        {
            var grouped = Assert.IsType<Dictionary<long, object?>>(Reply(client.Call("Query", Args(query, category), "search")));
            Assert.Contains(id, Ids(grouped[(long)category]));
            Assert.Contains(id, Ids(Reply(client.Call("QuickQuery", Args(query, category), "search"))));
        }
        var mixed = Ids(Reply(client.Call("QuickQuery", Args("Agent", SearchCategory.Agent, SearchCategory.Character), "search")));
        Assert.Equal(new long[] { AgentTestData.AgentId, AgentTestData.OtherAgent }, mixed);
        Assert.DoesNotContain(AgentTestData.DeletedAgent, mixed);
        var owners = BlueRead.Tuple(
            Reply(client.Call("GetMultiOwnersEx", [new List<object?> { 1000035L, 500001L, (long)corporation }], "config")),
            2
        );
        var ownerRows = Assert.IsType<List<object?>>(owners[1]).Select(row => BlueRead.Tuple(row, 5)).ToArray();
        Assert.Contains(ownerRows, row => Equals(row[0], 1000035L) && BlueMarshal.Text(row[1]) == "Caldari Navy" && Equals(row[2], 2L));
        Assert.Contains(ownerRows, row => Equals(row[0], 500001L) && BlueMarshal.Text(row[1]) == "Caldari State" && Equals(row[2], 30L));
        Assert.Contains(ownerRows, row => Equals(row[0], (long)corporation) && BlueMarshal.Text(row[1]) == "Eden Explorers");
        Assert.Empty(client.Context.Notifications);
    }

    [Fact]
    public void NpcOptionsEmptyCategoriesAndAlternateNamesPreserveNativeShapes()
    {
        using TestWorld db = new();
        Prepare(db);
        using CourierServiceTests.Client client = new(db, CalendarTestData.Clock(), 1000001);
        client.Refresh();
        Assert.Empty(
            Ids(
                Reply(
                    client.Call(
                        "QuickQuery",
                        Args("Agent", SearchCategory.Agent, SearchCategory.Character),
                        "search",
                        new() { ["hideNPC"] = true }
                    )
                )
            )
        );
        Assert.Equal(
            new long[] { 90000001 },
            Ids(Reply(client.Call("QuickQuery", Args("Eden Pilot", SearchCategory.Character), "search", new() { ["hideNPC"] = 1L })))
        );
        Assert.Empty(
            Ids(Reply(client.Call("QuickQuery", Args("Caldari", SearchCategory.Corporation), "search", new() { ["hideNPC"] = true })))
        );
        Assert.Empty(
            Ids(Reply(client.Call("QuickQuery", Args("Jita", SearchCategory.SolarSystem), "search", new() { ["onlyAltName"] = true })))
        );
        foreach (
            var category in new[]
            {
                SearchCategory.Alliance,
                SearchCategory.Wormhole,
                SearchCategory.Structure,
                SearchCategory.StructureWithInlinedData,
            }
        )
        {
            Assert.Empty(Ids(Reply(client.Call("QuickQuery", Args("Anything", category), "search"))));
            Assert.Empty(Assert.IsType<Dictionary<string, object?>>(Reply(client.Call("Query", Args("Anything", category), "search"))));
        }
    }

    [Fact]
    public void SavedNamesAreFreshAcrossCreationRenameAndReopen()
    {
        using TestWorld db = new();
        Prepare(db);
        var search = db.Services.GetRequiredService<IUniversalSearch>();
        SearchRequest request = new("New", [SearchCategory.Character, SearchCategory.Corporation]);
        Assert.All(search.Search(request), group => Assert.Empty(group.Ids));
        var creation = db.Services.GetRequiredService<ICharacterCreation>();
        TestCatalog.AddSchool(new WorldDatabase(db.Path).CatalogPath, 19, 1, 1, 30001407, 60015161, 601);
        long pilot = creation.Create(1000001, new("New Search Pilot", 1, 1, 0, 64, [1, 2], [3, 4], 19));
        PlayerCorporationTests.Prepare(db);
        int corporation = db
            .Services.GetRequiredService<IPlayerCorporations>()
            .Create(90000001, PlayerCorporationTests.Details("New Search Corp"))
            .Corporation.Id;
        Assert.Equal(new long[] { pilot }, search.Search(request)[0].Ids);
        Assert.Equal(new long[] { corporation }, search.Search(request)[1].Ids);
        // Names are authoritative saved inputs; no rename UI is added by this milestone.
        using (WorldDbContext saved = new(db.Path))
        {
            saved.Database.ExecuteSql($"UPDATE WorldPilot SET Name='Renamed Search Pilot' WHERE Id={pilot}");
            saved.Database.ExecuteSql(
                $"""
                UPDATE WorldCorporation
                SET Name='Renamed Search Corp', DetailsJson=json_set(DetailsJson,'$.Name','Renamed Search Corp')
                WHERE Id={corporation}
                """
            );
        }
        Assert.All(search.Search(request), group => Assert.Empty(group.Ids));
        var renamed = request with { Query = "Renamed" };
        Assert.Equal(new long[] { pilot }, search.Search(renamed)[0].Ids);
        Assert.Equal(new long[] { corporation }, search.Search(renamed)[1].Ids);
        WorldInitialization.Open(db.Path);
        using var reopened = ServerServices.Build(new WorldDatabase(db.Path), liveWorld: false);
        var after = reopened.GetRequiredService<IUniversalSearch>().Search(renamed);
        Assert.Equal(new long[] { pilot }, after[0].Ids);
        Assert.Equal(new long[] { corporation }, after[1].Ids);
    }

    [Fact]
    public void PublishedCatalogResultsAreBoundedSortedAndInvalidatedAfterCatalogChange()
    {
        using TestWorld db = new();
        Prepare(db);
        var search = db.Services.GetRequiredService<IUniversalSearch>();
        SearchRequest request = new("Search item", [SearchCategory.ItemType]);
        Assert.Empty(search.Search(request)[0].Ids);
        using (CatalogDbContext catalog = new(new WorldDatabase(db.Path).CatalogPath, writable: true))
        {
            for (int index = 0; index < 505; index++)
            {
                int id = 100000 + index;
                string name = $"Search item {index:D3}";
                catalog.Database.ExecuteSql($"INSERT INTO ItemType(Id,Name,GroupId) SELECT {id},{name},GroupId FROM ItemType WHERE Id=601");
                string key = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string data = JsonSerializer.Serialize(new { published = index == 0 ? 0 : 1 });
                catalog.Database.ExecuteSql($"INSERT INTO SourceRecord(Dataset,Key,Data) VALUES ('client/types',{key},{data})");
            }
        }
        var results = search.Search(request)[0].Ids;
        Assert.Equal(CharacterSearchRules.MaximumResults, results.Count);
        Assert.Equal(100001, results[0]);
        Assert.Equal(100500, results[^1]);
        Assert.Equal(results, search.Search(request)[0].Ids);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(14L)]
    [InlineData(long.MaxValue)]
    [InlineData(long.MinValue)]
    public void InvalidCategoryBoundariesFailWithoutChangingState(long category)
    {
        using TestWorld db = new();
        using CourierServiceTests.Client client = new(db, CalendarTestData.Clock(), 1000001);
        client.Refresh();
        var before = db.Store.FindPilot(1000001);
        Assert.IsType<PilotCallResult.Failure>(client.Call("Query", ["Jita", new List<object?> { category }], "search"));
        Assert.Equal(before, db.Store.FindPilot(1000001));
        Assert.Empty(client.Context.Notifications);
    }

    internal static void Prepare(TestWorld db)
    {
        AgentTestData.Prepare(db);
        using CatalogDbContext catalog = new(new WorldDatabase(db.Path).CatalogPath, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR REPLACE INTO SourceRecord(Dataset,Key,Data) VALUES
            ('client/factions','500001','{{"nameID":900001}}'),
            ('client/localization_fsd_en-us','900001','{{"text":"Caldari State","language":"en-us"}}');
            UPDATE SourceRecord SET Data=json_set(Data,'$.published',1) WHERE Dataset='client/types' AND Key='601';
            """
        );
    }

    private static object?[] Args(string query, params SearchCategory[] categories) =>
        [new BlueUnicode(query), categories.Select(category => (object?)(long)category).ToList()];

    private static long[] Ids(object? value) => Assert.IsType<List<object?>>(value).Cast<long>().ToArray();

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
}
