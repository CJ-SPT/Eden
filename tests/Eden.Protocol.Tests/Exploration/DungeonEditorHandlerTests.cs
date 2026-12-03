using Eden.Data.Catalog;
using Eden.Protocol.Exploration;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Catalog;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Exploration;

public sealed class DungeonEditorHandlerTests
{
    [Fact]
    public void NativeEditorMonikerNavigatesOnlyInstalledRoomsForItsOwnContentSession()
    {
        const long account = 1000001;
        const int dungeon = 770001;
        const int entry = 880001;
        const int gallery = 880002;
        const int foreignRoom = 880003;
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock, simulationObjects: false);
        using (CatalogDbContext catalog = new(new WorldDatabase(fixture.Path).CatalogPath, writable: true))
        {
            catalog.Add(
                new SourceRecord
                {
                    Dataset = CatalogData.Client.Dungeons.Name,
                    Key = "770001",
                    Data = """
                    {"dungeonID":770001,"rooms":{
                    "880001":{"roomName":"Survey staging area","x":25,"y":50,"z":75},
                    "880002":{"roomName":"Survey instrument gallery","x":120,"y":240,"z":360}}}
                    """,
                }
            );
            catalog.Add(
                new SourceRecord
                {
                    Dataset = CatalogData.Client.Dungeons.Name,
                    Key = "770002",
                    Data = """{"dungeonID":770002,"rooms":{"880003":{"roomName":"Calibration chamber"}}}""",
                }
            );
            catalog.SaveChanges();
        }

        using var scope = fixture.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var pilot = fixture.Store.FindPilot(account)!;
        using var author = Session(42, PilotRole.Content);
        using var anotherAuthor = Session(43, PilotRole.Content);
        using var player = Session(44, PilotRole.Player);
        object?[] address = [1L, (long)PilotLogin.NodeId, null, null];
        Assert.Same(PilotCallResult.Unsupported, Call(author, "keeper", "GetLevelEditor", []));
        author.Select(pilot);
        anotherAuthor.Select(pilot);
        player.Select(pilot);
        Assert.IsType<PilotCallResult.Failure>(Call(player, "keeper", "GetLevelEditor", []));
        Assert.IsType<PilotCallResult.Failure>(Call(player, "keeper", "MachoBindObject", [account, null]));
        Assert.IsType<PilotCallResult.Failure>(Call(author, "keeper", "MachoResolveObject", [account + 1]));
        Assert.IsType<PilotCallResult.Failure>(Call(author, "keeper", "MachoBindObject", [account + 1, null]));
        Assert.Equal((long)PilotLogin.NodeId, Decode(Call(author, "keeper", "MachoResolveObject", [account])));
        var moniker = Assert.IsType<BlueInstance>(Decode(Call(author, "keeper", "GetLevelEditor", [])));
        Assert.Equal("carbon.common.script.net.moniker.Moniker", moniker.Name);
        var state = Assert.IsType<object?[]>(moniker.State);
        Assert.Equal("keeper", BlueRead.Text(state[0]));
        Assert.Equal((long)PilotLogin.NodeId, state[1]);
        Assert.Equal(account, state[2]);
        Assert.Equal(account, BlueRead.Fields(state[3])["userid"]);

        var edit = new object?[]
        {
            "EditDungeon",
            new object?[] { (long)dungeon },
            new Dictionary<string, object?> { ["roomID"] = (long)entry },
        };
        var initial = Assert.IsType<BoundPilotReply>(
            Assert.IsType<PilotCallResult.Success>(Call(author, "keeper", "MachoBindObject", [account, edit])).Reply
        );
        Assert.Null(initial.Reply.ToBlue());
        Assert.Equal("unknown binding", router.ResolveService(anotherAuthor, address, initial.Reference.Id));
        Assert.Equal("unknown binding", router.ResolveService(author, [8L, DungeonEditorHandler.BoundService, null], null));
        string bound = router.ResolveService(author, address, initial.Reference.Id);
        Assert.Equal(DungeonEditorHandler.BoundService, bound);
        Assert.Equal((long)entry, Decode(Call(author, bound, "GetCurrentlyEditedRoomID", [])));
        Assert.IsType<PilotCallResult.Failure>(Call(author, bound, "GotoRoom", [(long)foreignRoom]));
        Assert.Equal((long)entry, Decode(Call(author, bound, "GetCurrentlyEditedRoomID", [])));
        Assert.Same(PilotCallResult.Unsupported, Call(author, "keeper", "GotoRoom", [(long)gallery]));
        Assert.Same(PilotCallResult.None, Call(author, bound, "GotoRoom", [(long)gallery]));
        Assert.Equal((long)gallery, Decode(Call(author, bound, "GetCurrentlyEditedRoomID", [])));
        Assert.Equal(pilot, author.Pilot);
        var notices = author.Notifications.OfType<DungeonEditorRoomSelected>().ToArray();
        Assert.Equal(2, notices.Length);
        Assert.Equal("OnDungeonEdit", notices[1].Name);
        Assert.Equal(new object?[] { 120d, 240d, 360d }, Assert.IsType<object?[]>(notices[1].Arguments[2]));

        var second = Assert.IsType<BoundPilotReply>(
            Assert.IsType<PilotCallResult.Success>(Call(anotherAuthor, "keeper", "MachoBindObject", [account, null])).Reply
        );
        var secondBound = router.ResolveService(anotherAuthor, address, second.Reference.Id);
        Assert.Same(PilotCallResult.None, Call(anotherAuthor, secondBound, "GetCurrentlyEditedRoomID", []));
        Assert.Same(PilotCallResult.None, Call(author, bound, "Reset", []));
        Assert.Same(PilotCallResult.None, Call(author, bound, "GetCurrentlyEditedRoomID", []));
        Assert.IsType<PilotCallResult.Failure>(Call(author, bound, "GotoRoom", [(long)entry]));
        author.LogOff();
        author.Select(pilot);
        Assert.Equal("unknown binding", router.ResolveService(author, address, initial.Reference.Id));
        Assert.Null(author.DungeonEditor);

        PilotCallContext Session(long session, PilotRole role) =>
            new(account, pilot.Account, [pilot], p => new FlightSession(fixture.Store, p, clock, new(), []), session, SignedSettings.Empty)
            {
                Roles = (long)role,
            };

        PilotCallResult Call(PilotCallContext context, string service, string method, object?[] args) =>
            router.Call(context, service, method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { });

        static object? Decode(PilotCallResult reply) =>
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(reply).Reply));
    }
}
