using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Gameplay.Agents;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Agents;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.Protocol.Tests.Agents;

public sealed class EpicArcRemoteStartTests
{
    private const int RightToRule = 48;
    private const int AidingAnInvestigator = 14916;
    private const int Impetus = 14831;
    private const int LateReports = 14623;
    private const long KardeRomu = 3019415;
    private const long KandusSandar = 3019406;
    private const long Pilot = MissionFixture.PilotId;

    [Fact]
    public void SyndicationEntryUsesTheAuthoredRemoteAcceptancePermission()
    {
        using MissionFixture fixture = new(
            live: true,
            configure: catalog =>
            {
                const string content = """{"contentTemplate":"agent.missionTemplatizedContent_EpicArcTalkToAgentMission","nameID":57501}""";
                string key = Impetus.ToString(System.Globalization.CultureInfo.InvariantCulture);
                catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ('client/missions',{key},{content})");
            }
        );
        using CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath);
        var entry = MissionCatalog.Find(catalog, Impetus);
        Assert.Equal(MissionKind.AgentHandoff, entry.Kind);
        Assert.True(entry.RemoteAccept);
        Assert.False(entry.RemoteComplete);
    }

    [Fact]
    public void RightToRuleStartsRemotelyButStillRequiresTheReceivingContact()
    {
        using MissionFixture fixture = new(live: true, configure: Configure);
        var live = LiveWorld.Find(fixture.Db.Path)!;

        Assert.IsType<PilotCallResult.Failure>(Act(KardeRomu, (long)MissionAction.Request));
        Assert.Empty(fixture.Missions.Journal(Pilot));
        using (var world = live.Economy.Begin(new(pilots: [Pilot])))
        {
            world.Add(
                new SavedNpcStanding
                {
                    PilotId = Pilot,
                    SourceId = KardeRomu,
                    Value = 5,
                }
            );
            world.Commit();
        }

        var reply = BlueRead.Tuple(MissionFixture.Reply(Act(KardeRomu, (long)MissionAction.Request)), 2);
        var dialogue = BlueRead.Tuple(reply[0], 2);
        var offer = Assert.Single(fixture.Missions.Journal(Pilot));
        Assert.Equal((AidingAnInvestigator, MissionState.Offered), (offer.MissionId, offer.State));
        Assert.Equal((long)AidingAnInvestigator, BlueRead.Tuple(dialogue[0], 2)[1]);
        Assert.NotNull(offer.Agent.Space);
        Assert.False(offer.AtAgentLocation);
        long actionBase = offer.Id * MissionRules.ActionStride;
        var accept = Assert
            .IsType<List<object?>>(dialogue[1])
            .Select(action => BlueRead.Tuple(action, 2))
            .Single(action => Equals(action[1], (long)MissionAction.AcceptRemotely));
        Assert.Equal(actionBase + (long)MissionAction.AcceptRemotely, accept[0]);

        Assert.IsType<PilotCallResult.Failure>(Act(KardeRomu, actionBase + (long)MissionAction.Accept));
        Assert.IsType<PilotCallResult.Success>(Act(KardeRomu, Assert.IsType<long>(accept[0])));
        Assert.Equal(MissionState.Accepted, Assert.Single(fixture.Missions.Journal(Pilot)).State);
        Assert.IsType<PilotCallResult.Failure>(Act(KardeRomu, actionBase + (long)MissionAction.CompleteRemotely));
        Assert.IsType<PilotCallResult.Success>(Act(KandusSandar, null));
        Assert.Equal(offer.Id, Assert.Single(fixture.Missions.Journal(Pilot)).Id);

        using (var world = live.Economy.Begin(new(pilots: [Pilot])))
        {
            world.Pilots.Find(Pilot)!.ActiveShip.StationId = MissionFixture.DestinationId;
            world.Commit();
        }
        fixture.Context.ChangeShip(fixture.Db.Store.FindPilot(1000001)!);
        var handoff = Act(KandusSandar, null);
        Assert.True(handoff is PilotCallResult.Success, handoff.ToString());
        Assert.Equal(MissionState.Completed, fixture.Missions.Current(Pilot, KardeRomu)!.State);
        var next = Assert.Single(fixture.Missions.Journal(Pilot));
        Assert.Equal((LateReports, KandusSandar, MissionState.Offered), (next.MissionId, next.Agent.Id, next.State));

        PilotCallResult Act(long agent, long? action) => fixture.Call($"@agent:{agent}", "DoAction", [action]);
    }

    private static void Configure(CatalogDbContext catalog)
    {
        MissionFixture.Agent(catalog, KardeRomu, AgentType.EpicArc, 4, MissionRules.SecurityDivision);
        MissionFixture.Agent(catalog, KandusSandar, AgentType.EpicArc, 4, MissionRules.SecurityDivision);
        catalog.Database.ExecuteSql(
            $"""
            UPDATE SourceRecord SET Data=json_set(Data,'$.stationID',{MissionFixture.DestinationId})
            WHERE Dataset='client/npccharacters' AND Key=CAST({KandusSandar} AS TEXT)
            """
        );

        // Keep the pinned graph and stage identities while using fixture space and station locations.
        var stages = new (int Mission, long Agent, int[] Next)[]
        {
            (AidingAnInvestigator, KardeRomu, [LateReports]),
            (LateReports, KandusSandar, [14624]),
            (14624, KandusSandar, [14627]),
            (14627, KandusSandar, [14628]),
            (14628, KandusSandar, [14633]),
            (14633, KandusSandar, [14645]),
            (14645, 3019407, [14646]),
            (14646, 3019407, [14647]),
            (14647, 3019407, [14648]),
            (14648, 3019407, [14838]),
            (14838, 3019407, [14839]),
            (14839, 3019407, [14860]),
            (14860, 3019407, [14906, 14843]),
            (14843, 3019407, [14842]),
            (14842, 3019407, [14861]),
            (14861, 3019407, [14862]),
            (14862, 3019407, [14863]),
            (14863, 3019402, [14864]),
            (14864, 3019402, []),
            (14906, 3019407, [14912]),
            (14912, 3019408, [14913]),
            (14913, 3019408, [14914]),
            (14914, 3019408, [14915]),
            (14915, 3019408, []),
        };
        var nodes = stages.ToDictionary(stage => stage.Mission, stage => new { agentID = stage.Agent, nextMissions = stage.Next });
        string graph = JsonSerializer.Serialize(new { arcRestartInterval = 129600, missions = nodes });
        catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ('client/epicarcs',{RightToRule},{graph})");
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Radius) VALUES
              (29158,'Test mission container',12,4),(3814,'Test mission item',12,1);
            INSERT OR REPLACE INTO SourceRecord VALUES
              ('client/missions','14916','{{"contentTemplate":"agent.missionTemplatizedContent_EpicArcTalkToAgentMission",
                  "nameID":57507}}'),
              ('client/missions','14623','{{"contentTemplate":"agent.missionTemplatizedContent_EpicArcKillMission","nameID":57320,
                  "killMission":{{"dungeonID":3840}}}}'),
              ('client/agentsinspace','3019415','{{"solarSystemID":30000144,"dungeonID":9901,"typeID":601}}'),
              ('client/localization_fsd_en-us','4019415','{{"text":"Karde Romu"}}'),
              ('client/localization_fsd_en-us','9009901','{{"text":"Epic Arc meeting point"}}'),
              ('client/dungeons','9901','{{"entryObjectID":1,"dungeonNameID":9009901,"rooms":{{"1":{{"objects":{{
                "1":{{"objectID":1,"typeID":10124,"position":{{"x":0,"y":0,"z":0}}}},
                "2":{{"objectID":2,"typeID":601,"position":{{"x":0,"y":7000,"z":0}}}}
              }}}}}}}}'),
              ('client/dungeons','3840','{{"entryObjectID":950980,"rooms":{{"21665":{{"objects":{{
                "950980":{{"objectID":950980,"typeID":10124,"position":{{"x":0,"y":0,"z":0}}}},
                "951224":{{"objectID":951224,"typeID":29158,"position":{{"x":0,"y":7000,"z":0}}}}
              }}}}}}}}');
            """
        );
    }
}
