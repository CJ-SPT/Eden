using Eden.Data.Catalog;
using Eden.Protocol.Exploration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Persistence;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Catalog;
using Eden.World.Storage;

namespace Eden.Protocol.Tests.Exploration;

public sealed class DungeonEditorCatalogTests
{
    [Fact]
    public void ContentRoleReadsPinnedLayoutAndPaletteWithNativeCollections()
    {
        const string service = "dungeon";
        const long account = 1000001;
        const int dungeonId = 1001;
        const int factionId = 500010;
        const int archetypeId = 21;
        const int roomId = 8869;
        const int nameId = 158681;
        const int shipType = 603;

        var clock = CalendarTestData.Clock();
        using TestWorld world = new(clock: clock, liveWorld: true);
        string path = new WorldDatabase(world.Path).CatalogPath;
        PassiveCatalogFixture.LoadSmallHulls(path, new HashSet<int> { shipType });
        using (CatalogDbContext catalog = new(path, writable: true))
        {
            catalog.Add(
                new SourceRecord
                {
                    Dataset = CatalogData.Client.Dungeons.Name,
                    Key = "1001",
                    Data = """
                    {"dungeonID":1001,"dungeonNameID":158681,"archetypeID":21,"factionID":500010,
                    "rooms":{"8869":{"roomName":"Guristas Guard Post","objects":{}}}}
                    """,
                }
            );
            catalog.SaveChanges();
        }

        var developer = (PilotRole)PilotRoleWire.Advertise((long)PilotRole.Developer);
        Assert.True(developer.HasFlag(PilotRole.Content));
        Assert.False(((PilotRole)PilotRoleWire.Advertise((long)PilotRole.GameMasterLow)).HasFlag(PilotRole.Content));
        using CourierServiceTests.Client author = new(world, clock, account, developer);
        using CourierServiceTests.Client player = new(world, clock, account);
        Assert.Same(PilotCallResult.Unsupported, author.Call("DEGetArchetypes", [], service));
        author.Refresh();
        player.Refresh();
        Assert.IsType<PilotCallResult.Failure>(player.Call("DEGetArchetypes", [], service));
        var archetype = OnlyTuple("DEGetArchetypes");
        Assert.Equal("Agent offers", BlueMarshal.Text(archetype[0]));
        Assert.Equal((long)archetypeId, archetype[1]);
        Assert.Equal((long)factionId, Assert.Single(Assert.IsType<List<object?>>(Reply("DEGetFactions"))));
        var filters = new Dictionary<string, object?> { ["archetypeID"] = (long)archetypeId, ["factionID"] = (long)factionId };
        var site = Assert.IsType<BlueInstance>(Assert.Single(Assert.IsType<List<object?>>(Reply("DEGetDungeons", filters))));
        var fields = BlueRead.Fields(site.State);
        Assert.Equal((long)dungeonId, fields["dungeonID"]);
        Assert.Equal((long)nameId, fields["dungeonNameID"]);
        filters["factionID"] = (long)factionId + 1;
        Assert.Empty(Assert.IsType<List<object?>>(Reply("DEGetDungeons", filters)));
        var room = OnlyTuple("DEGetRooms", new() { ["dungeonID"] = (long)dungeonId });
        Assert.Equal((long)roomId, room[0]);
        Assert.Equal("Guristas Guard Post", BlueMarshal.Text(room[1]));
        Assert.IsType<PilotCallResult.Failure>(author.Call("DEGetRooms", [], service, new() { ["dungeonID"] = -1L }));

        var palette = Assert.IsType<DungeonEditorPaletteReply>(
            Assert.IsType<PilotCallResult.Success>(author.Call("DEGetRoomObjectPaletteData", [], service)).Reply
        );
        var leaf = Assert.Single(palette.Groups.SelectMany(group => group.Types), type => type.Id == shipType);
        Assert.Equal("Merlin", leaf.Name);
        Assert.All(Assert.IsType<BlueDictionary>(palette.ToBlue()).Entries, entry => Assert.IsType<object?[]>(entry.Key));
        Assert.NotEmpty(BlueMarshal.Encode(palette));

        object? Reply(string method, Dictionary<string, object?>? keywords = null) =>
            BlueMarshal.Decode(
                BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(author.Call(method, [], service, keywords)).Reply)
            );

        object?[] OnlyTuple(string method, Dictionary<string, object?>? keywords = null) =>
            Assert.IsType<object?[]>(Assert.Single(Assert.IsType<List<object?>>(Reply(method, keywords))));
    }
}
