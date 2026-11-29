using System.Globalization;
using Eden.Data.Catalog;
using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Market;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Market;
using Eden.Protocol.Agents;
using Eden.Protocol.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed partial class MissionChainTests
{
    private const int WarSituationFirst = 1384;
    private const int WarSituationSecond = 1388;
    private const int AmarrLookoutType = 16751;
    private const int GeneralQuartersType = 16748;
    private const int GeneralTurgidson = 20373;
    private const int GeneralTurgidsonTag = 20374;
    private const int ImperialNavySoldier = 14351;
    private const int ImperialNavyMaller = 15322;
    private const int ImperialNavyApocalypse = 12388;
    private const int WarSituationCompleted = 127971;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WarSituationRequiresBothStructuresAndGuardClearsAcrossCheckpoint(bool structuresFirst)
    {
        using var f = CreateWarSituationFixture();
        var root = f.Accept(f.Request());
        Assert.Equal(WarSituationFirst, root.MissionId);
        Assert.Equal(401, root.DungeonId);
        Assert.Equal(4, root.Level);
        Assert.Equal(MinmatarRepublic, root.Agent.FactionId);
        Assert.Equal(MissionKind.Combat, root.Kind);
        Assert.Null(root.Cargo);
        Assert.Throws<InvalidDataException>(() => Complete(f, root));
        string service = $"@agent:{root.Agent.Id}";
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, "GetMissionKeywords", [(long)WarSituationSecond]));

        var rooms = f.Missions.Sites(root.SystemId);
        Assert.Equal(2, rooms.Count);
        var entrance = rooms.Single(room => room.Position == root.Position);
        var pocket = rooms.Single(room => room.RoomId == 16957);
        var firstGate = AssertWarGate(entrance, pocket, 748600, requiresClear: false);
        Assert.Equal(entrance.Position, firstGate.Position);
        f.Missions.Arrive(root.SystemId, entrance.Position);
        Assert.Empty(WarWave(f, root.Id, 0));
        UseWarGate(f, root, firstGate);
        var lookout = WarStructure(f, root.Id, 748605, AmarrLookoutType, null);
        var firstGuards = WarWave(f, root.Id, 0);
        Assert.Equal(8, firstGuards.Length);
        Assert.Equal(4, firstGuards.Count(npc => npc.TypeId == ImperialNavySoldier));
        Assert.Equal(2, firstGuards.Count(npc => npc.TypeId == ImperialNavyMaller));
        Assert.Equal(2, firstGuards.Count(npc => npc.TypeId == ImperialNavyApocalypse));
        if (structuresFirst)
        {
            f.Kill(lookout);
            Assert.False(f.Missions.Current(MissionFixture.PilotId, root.Agent.Id)!.ObjectiveComplete);
            ClearGuards(f, firstGuards);
        }
        else
        {
            ClearGuards(f, firstGuards);
            Assert.False(f.Missions.Current(MissionFixture.PilotId, root.Agent.Id)!.ObjectiveComplete);
            f.Kill(lookout);
        }
        Assert.True(f.Missions.Current(MissionFixture.PilotId, root.Agent.Id)!.ObjectiveComplete);
        f.Dock(MissionFixture.StationId);
        f.Context.Notifications.Clear();
        FinishChainStage(f, service, root, DefaultCompleted);
        Assert.Equal(new[] { "completed", "offered" }, f.Context.Notifications.OfType<AgentMissionChanged>().Select(n => n.Action));
        Assert.Empty(f.Missions.Sites(root.SystemId));
        var next = Assert.Single(f.Missions.Journal(MissionFixture.PilotId));
        Assert.Equal(WarSituationSecond, next.MissionId);
        Assert.Equal(MissionState.Offered, next.State);
        Assert.Equal(root.Agent, next.Agent);
        Assert.Equal(next.Id, f.Request().Id);
        var finale = f.Accept(next);
        Assert.Equal(404, finale.DungeonId);
        Assert.Throws<InvalidDataException>(() => Complete(f, finale));

        rooms = f.Missions.Sites(finale.SystemId);
        Assert.Equal(3, rooms.Count);
        entrance = rooms.Single(room => room.RoomId == 16958);
        Assert.Equal(finale.Position, entrance.Position);
        var middle = rooms.Single(room => room.RoomId == 16959);
        var last = rooms.Single(room => room.RoomId == 16960);
        var entranceGate = AssertWarGate(entrance, middle, 748607, requiresClear: false);
        var innerGate = AssertWarGate(middle, last, 748610, requiresClear: true);
        Assert.Empty(last.Gates);
        UseWarGate(f, finale, entranceGate);
        MoveWithinWarSituation(f, finale.SystemId, innerGate.Position);
        Assert.Throws<InvalidDataException>(() => f.Missions.Gate(MissionFixture.PilotId, innerGate.Id));
        Assert.Empty(WarWave(f, finale.Id, 1));
        var middleGuards = WarWave(f, finale.Id, 0);
        Assert.Equal(9, middleGuards.Length);
        ClearGuards(f, middleGuards[..^1]);
        Assert.Throws<InvalidDataException>(() => f.Missions.Gate(MissionFixture.PilotId, innerGate.Id));
        f.Kill(middleGuards[^1].Id);
        Assert.False(f.Missions.Current(MissionFixture.PilotId, finale.Agent.Id)!.ObjectiveComplete);
        Assert.Equal(innerGate.Destination, f.Missions.Gate(MissionFixture.PilotId, innerGate.Id).Destination);
        f.Missions.Arrive(finale.SystemId, innerGate.Destination);
        var quarters = WarStructure(f, finale.Id, 748625, GeneralQuartersType, "General's Quarters");
        var finalGuards = WarWave(f, finale.Id, 1);
        Assert.Equal(13, finalGuards.Length);
        var general = Assert.Single(finalGuards, npc => npc.TypeId == GeneralTurgidson);
        if (structuresFirst)
        {
            f.Kill(quarters);
            ClearGuards(f, finalGuards.Where(npc => npc.Id != general.Id));
        }
        else
        {
            ClearGuards(f, finalGuards);
        }
        Assert.False(f.Missions.Current(MissionFixture.PilotId, finale.Agent.Id)!.ObjectiveComplete);

        await Live(f).FlushAsync();
        f.StopResident();
        using var reopened = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        var missions = reopened.GetRequiredService<IPilotMissions>();
        var restored = Assert.Single(missions.Journal(MissionFixture.PilotId));
        Assert.Equal(finale.Id, restored.Id);
        Assert.Equal(MissionState.Accepted, restored.State);
        Assert.False(restored.ObjectiveComplete);
        Assert.Equal(WarSituationSecond, restored.MissionId);
        missions.Arrive(finale.SystemId, last.Position);
        var persisted = WarWave(f, finale.Id, 1);
        Assert.Equal(finalGuards.Select(npc => npc.Id), persisted.Select(npc => npc.Id));
        Assert.Equal(structuresFirst ? new[] { general.Id } : [], persisted.Where(npc => npc.Alive).Select(npc => npc.Id));
        f.Kill(structuresFirst ? general.Id : quarters);
        Assert.True(missions.Current(MissionFixture.PilotId, finale.Agent.Id)!.ObjectiveComplete);
        var wrecks = reopened.GetRequiredService<IWrecks>();
        var generalWreck = Assert.Single(wrecks.List(finale.SystemId, f.Clock.Now), wreck => wreck.SourceId == general.Id);
        MoveWithinWarSituation(f, finale.SystemId, generalWreck.Position);
        var loot = wrecks.Read(MissionFixture.PilotId, generalWreck.Id, f.Clock.Now);
        var tag = Assert.Single(loot.Items, item => item.TypeId == GeneralTurgidsonTag);
        Assert.Equal(1, tag.Quantity);
        f.Dock(MissionFixture.StationId);
        FinishChainStage(f, service, restored, WarSituationCompleted);
        Assert.Empty(missions.Journal(MissionFixture.PilotId));
        Assert.Empty(missions.Sites(finale.SystemId));

        Live(f)
            .Economy.Inspect(world =>
            {
                Assert.Equal(2, world.Set<SavedMission>().Count(mission => mission.State == MissionState.Completed));
                Assert.Equal(2, world.Set<SavedMarketPayment>().Count(payment => payment.Kind == WalletEntryType.AgentMissionReward));
                Assert.Equal(2, Assert.Single(world.Set<SavedMissionProgress>()).Completed);
                return true;
            });
    }

    private static MissionFixture CreateWarSituationFixture()
    {
        var fixture = new MissionFixture(
            4,
            MissionRules.SecurityDivision,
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
                    DELETE FROM SourceRecord WHERE Dataset='client/missions' AND Key NOT IN ('1384','1388');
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

    private static MissionGate AssertWarGate(MissionSite source, MissionSite destination, int objectId, bool requiresClear)
    {
        var gate = Assert.Single(source.Gates);
        Assert.Equal(objectId, gate.DungeonObjectId);
        Assert.Equal(source.RoomId, gate.SourceRoomId);
        Assert.Equal(destination.Position, gate.Destination);
        Assert.Equal(requiresClear, gate.RequiresClear);
        Assert.Null(gate.Access.Key);
        return gate;
    }

    private static void UseWarGate(MissionFixture f, MissionOffer mission, MissionGate gate)
    {
        MoveWithinWarSituation(f, mission.SystemId, gate.Position);
        Assert.Equal(gate.Destination, f.Missions.Gate(MissionFixture.PilotId, gate.Id).Destination);
        f.Missions.Arrive(mission.SystemId, gate.Destination);
    }

    private static void MoveWithinWarSituation(MissionFixture f, int system, SpacePosition position)
    {
        f.Db.Store.SetPosition(f.Context.Pilot.ShipId, position, system);
        // The active flight can overlay its old position on the newly saved coordinates until relocation.
        var pilot = f.Db.Store.FindPilot(1000001)! with
        {
            Position = position,
        };
        f.Context.Flight.Relocate(pilot, f.Services.GetRequiredService<ISystemObjects>().Load(system));
        f.Context.Flight.Snapshot();
    }

    private static (long Id, int TypeId, bool Required, bool Alive)[] WarWave(MissionFixture f, long missionId, int wave) =>
        Live(f)
            .Economy.Inspect(world =>
                world
                    .Filter<SavedMissionMember>(member => member.MissionId == missionId && member.Wave == wave)
                    .OrderBy(member => member.NpcId)
                    .AsEnumerable()
                    .Select(member =>
                    {
                        var npc = world.Set<WorldNpc>().Find(member.NpcId)!;
                        return (member.NpcId, npc.TypeId, member.Required, npc.DestroyedAt is null);
                    })
                    .ToArray()
            );

    private static long WarStructure(MissionFixture f, long missionId, int objectId, int typeId, string? name) =>
        Live(f)
            .Economy.Inspect(world =>
            {
                var member = Assert.Single(world.Filter<SavedMissionStructure>(structure => structure.MissionId == missionId));
                Assert.Equal(objectId, member.ObjectId);
                Assert.True(member.Required);
                Assert.False(member.CompletesMission);
                var structure = world.Set<WorldNpc>().Find(member.NpcId)!;
                Assert.Equal(typeId, structure.TypeId);
                Assert.Equal(name, structure.Name);
                return member.NpcId;
            });

    private static void ClearGuards(MissionFixture f, IEnumerable<(long Id, int TypeId, bool Required, bool Alive)> guards)
    {
        foreach (var guard in guards)
        {
            Assert.True(guard.Required && guard.Alive);
            f.Kill(guard.Id);
        }
    }
}
