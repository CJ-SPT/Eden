using System.Globalization;
using Eden.Data.Catalog;
using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Protocol.Agents;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed partial class MissionChainTests
{
    private const int TidingsFirst = 1382;
    private const int TidingsSecond = 1383;
    private const int Reports = 3814;
    private const int MinmatarRepublic = 500002;
    private const int DefaultCompleted = 635087;
    private const int TidingsCompleted = 127963;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TidingsOfConflictKeepsItsInboundRouteAndAdvancesToTheOutboundOfferAfterCheckpoint(bool reopenBeforeAcceptance)
    {
        using var f = CreateTidingsFixture();
        var root = f.Request();
        Assert.Equal(TidingsFirst, root.MissionId);
        Assert.Equal(4, root.Level);
        Assert.Equal(MinmatarRepublic, root.Agent.FactionId);
        Assert.Equal(MissionKind.Courier, root.Kind);
        Assert.False(root.Storyline);
        Assert.Equal(0, root.Dialogue.NextMission);
        var inbound = Assert.IsType<MissionCargo>(root.Cargo);
        Assert.Equal(MissionFixture.StationId, inbound.DestinationStation);
        Assert.NotEqual(inbound.DestinationStation, inbound.PickupStation);
        Assert.Equal(root.Agent.SystemId, root.SystemId);
        Assert.Equal(Reports, inbound.TypeId);
        Assert.Equal(1, inbound.Quantity);
        Assert.Equal(0.1, inbound.Volume);
        Assert.Equal(TidingsFirst, Assert.Single(f.Missions.Journal(MissionFixture.PilotId)).MissionId);
        string service = $"@agent:{root.Agent.Id}";
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "GetMissionKeywords", [(long)TidingsSecond]));
        var inventory = f.Services.GetRequiredService<IPilotInventory>();
        Assert.DoesNotContain(inventory.List(MissionFixture.PilotId, inbound.PickupStation), item => item.TypeId == Reports);
        if (!reopenBeforeAcceptance)
        {
            f.Accept(root);
        }

        await Live(f).FlushAsync();
        f.StopResident();
        using (WorldDbContext world = new(f.Db.Path))
        {
            var saved = world.Set<SavedMission>().Find(root.Id)!;
            Assert.Equal(inbound.PickupStation, saved.PickupStation);
            Assert.Equal(inbound.DestinationStation, saved.DestinationStation);
            Assert.Equal(reopenBeforeAcceptance ? MissionState.Offered : MissionState.Accepted, saved.State);
        }
        using var reopened = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        var missions = reopened.GetRequiredService<IPilotMissions>();
        inventory = reopened.GetRequiredService<IPilotInventory>();
        var restored = missions.Current(MissionFixture.PilotId, root.Agent.Id)!;
        Assert.Equal(root.Id, restored.Id);
        Assert.Equal(root.Cargo, restored.Cargo);
        if (reopenBeforeAcceptance)
        {
            Assert.DoesNotContain(inventory.List(MissionFixture.PilotId, inbound.PickupStation), item => item.TypeId == Reports);
            restored = f.Accept(restored);
        }
        Assert.Equal(MissionState.Accepted, restored.State);
        Assert.Equal(inbound, restored.Cargo);
        Assert.Equal(f.Clock.Now + 7 * TimeSpan.TicksPerDay, restored.ExpiresAt);
        Assert.DoesNotContain(inventory.List(MissionFixture.PilotId, inbound.DestinationStation), item => item.TypeId == Reports);
        Assert.Throws<InvalidDataException>(() => Complete(f, restored));
        AssertTidingsRoute(f, restored, service);

        var packaged = LoadTidingsReports(f, inventory, restored, singleton: false);
        f.Dock(inbound.DestinationStation);
        f.Context.Notifications.Clear();
        FinishTidingsStage(f, service, restored, DefaultCompleted);
        Assert.Equal(new[] { "completed", "offered" }, f.Context.Notifications.OfType<AgentMissionChanged>().Select(n => n.Action));
        var next = Assert.Single(missions.Journal(MissionFixture.PilotId));
        Assert.Equal(TidingsSecond, next.MissionId);
        Assert.Equal(MissionState.Offered, next.State);
        Assert.Equal(root.Agent, next.Agent);
        Assert.Equal(next.Id, f.Request().Id);
        var outbound = Assert.IsType<MissionCargo>(next.Cargo);
        Assert.Equal(inbound.DestinationStation, outbound.PickupStation);
        Assert.NotEqual(outbound.PickupStation, outbound.DestinationStation);
        var accepted = f.Accept(next);
        AssertTidingsRoute(f, accepted, service);
        var single = LoadTidingsReports(f, inventory, accepted, singleton: true);
        Assert.NotEqual(packaged.Id, single.Id);
        f.Dock(outbound.DestinationStation);
        FinishTidingsStage(f, service, accepted, TidingsCompleted);
        Assert.Empty(missions.Journal(MissionFixture.PilotId));

        Live(f)
            .Economy.Inspect(world =>
            {
                Assert.Equal(2, world.Set<SavedMission>().Count(mission => mission.State == MissionState.Completed));
                Assert.Equal(2, world.Set<SavedMarketPayment>().Count(payment => payment.Kind == WalletEntryType.AgentMissionReward));
                Assert.Equal(2, Assert.Single(world.Set<SavedMissionProgress>()).Completed);
                Assert.Empty(world.Set<OwnedItem>().Where(item => item.TypeId == Reports));
                return true;
            });
        f.Dock(MissionFixture.StationId);
        Assert.Equal(TidingsFirst, f.Request().MissionId);
    }

    private static MissionFixture CreateTidingsFixture()
    {
        var fixture = new MissionFixture(
            level: 4,
            live: true,
            configure: catalog =>
            {
                var faction = catalog.Require(CatalogData.Client.Factions, (long)MinmatarRepublic);
                long corporation = faction.CorporationID!.Value;
                string key = MissionFixture.AgentId.ToString(CultureInfo.InvariantCulture);
                catalog.Database.ExecuteSql(
                    $"""
                    UPDATE SourceRecord SET Data=json_set(Data,'$.corporationID',{corporation})
                    WHERE Dataset='client/npccharacters' AND Key={key};
                    DELETE FROM SourceRecord WHERE Dataset='client/missions' AND Key NOT IN ('1382','1383');
                    """
                );
            }
        );
        using var action = Live(fixture).Economy.Begin(new(pilots: [MissionFixture.PilotId]));
        action.Add(
            new SavedNpcStanding
            {
                PilotId = MissionFixture.PilotId,
                SourceId = MissionFixture.AgentId,
                Value = 8,
            }
        );
        action.Commit();
        return fixture;
    }

    private static InventoryItem LoadTidingsReports(MissionFixture f, IPilotInventory inventory, MissionOffer mission, bool singleton)
    {
        var cargo = mission.Cargo!;
        f.Dock(cargo.PickupStation);
        var item = Assert.Single(inventory.List(MissionFixture.PilotId, cargo.PickupStation), item => item.TypeId == Reports);
        Assert.Equal(singleton, item.Singleton);
        Assert.Equal(1, item.Quantity);
        Assert.Equal((int)InventoryFlag.Hangar, item.FlagId);
        long shipId = f.Context.Pilot.ShipId;
        var change = Assert.Single(
            inventory.Move(MissionFixture.PilotId, [item.Id], cargo.PickupStation, shipId, (int)InventoryFlag.Cargo, null)
        );
        Assert.Equal(item.Id, change.Item.Id);
        Assert.Throws<InvalidDataException>(() => Complete(f, mission));
        return item;
    }

    private static void FinishTidingsStage(MissionFixture f, string service, MissionOffer mission, int message)
    {
        long token = mission.Id * MissionRules.ActionStride + (int)MissionAction.Complete;
        var response = BlueRead.Tuple(MissionFixture.Reply(f.Call(service, "DoAction", [token])), 2);
        Assert.Equal(true, BlueRead.Fields(response[1])["missionCompleted"]);
        Assert.Equal(new object?[] { (long)message, (long)mission.MissionId }, BlueRead.Tuple(BlueRead.Tuple(response[0], 2)[0], 2));
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "DoAction", [token]));
    }

    private static void AssertTidingsRoute(MissionFixture f, MissionOffer mission, string service)
    {
        var cargo = mission.Cargo!;
        var keywords = BlueRead.Fields(MissionFixture.Reply(f.Call(service, "GetMissionKeywords", [(long)mission.MissionId])));
        Assert.Equal((long)cargo.PickupStation, keywords["objectivePickupLocationID"]);
        Assert.Equal((long)cargo.PickupStation, keywords["objectiveLocationID"]);
        Assert.Equal((long)cargo.PickupSystemId, keywords["objectiveLocationSystemID"]);
        Assert.Equal((long)cargo.DestinationStation, keywords["objectiveDestinationID"]);
        Assert.Equal((long)mission.SystemId, keywords["objectiveDestinationSystemID"]);

        var objectives = BlueRead.Fields(MissionFixture.Reply(f.Call(service, "GetMissionObjectiveInfo", [])));
        var transport = BlueRead.Tuple(Assert.Single(Assert.IsType<List<object?>>(objectives["objectives"])), 2);
        Assert.Equal("transport", BlueMarshal.Text(transport[0]));
        var route = BlueRead.Tuple(transport[1], 5);
        AssertStop(BlueRead.Fields(route[1]), "objective.source", cargo.PickupStation, cargo.PickupSystemId, "locationID");
        AssertStop(BlueRead.Fields(route[3]), "objective.destination", cargo.DestinationStation, mission.SystemId, "locationID");

        var journal = BlueRead.Tuple(MissionFixture.Reply(f.Call("agentMgr", "GetMyJournalDetails", [])), 2);
        var row = BlueRead.Tuple(Assert.Single(Assert.IsType<List<object?>>(journal[0])), 10);
        Assert.Collection(
            Assert.IsType<List<object?>>(row[6]),
            item => AssertStop(Bookmark(item), "objective.source", cargo.PickupStation, cargo.PickupSystemId, "itemID"),
            item => AssertStop(Bookmark(item), "objective.destination", cargo.DestinationStation, mission.SystemId, "itemID")
        );

        static Dictionary<string, object?> Bookmark(object? value) => BlueRead.Fields(Assert.IsType<BlueInstance>(value).State);

        static void AssertStop(Dictionary<string, object?> fields, string role, int station, int system, string stationKey)
        {
            Assert.Equal(role, BlueMarshal.Text(fields["locationType"]));
            Assert.Equal((long)station, fields[stationKey]);
            Assert.Equal((long)system, fields["solarsystemID"]);
        }
    }
}
