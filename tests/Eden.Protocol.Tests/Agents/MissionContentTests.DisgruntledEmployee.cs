using Eden.Gameplay.Agents;
using Eden.Server;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed partial class MissionContentTests
{
    [Theory]
    [InlineData(921)]
    [InlineData(2211)]
    public async Task DisgruntledEmployeeRequiresItsNamedTargetBehindTheGateAcrossCheckpoint(int missionId)
    {
        const int exEmployee = 11594;
        const int infesterAlvi = 3750;
        const int belphegorApis = 10995;
        using var fixture = Create(missionId, 1, MissionRules.SecurityDivision, live: true);
        var mission = fixture.Accept(fixture.Request());
        Assert.Equal(missionId, mission.MissionId);
        Assert.Equal(229, mission.DungeonId);
        Assert.Null(mission.Retrieval);
        var missions = fixture.Missions;
        var sites = missions.Sites(mission.SystemId);
        Assert.Equal(2, sites.Count);
        var entrance = sites.Single(site => site.RoomId == 4465);
        var pocket = sites.Single(site => site.RoomId == 4464);
        var gate = AssertContentGate(entrance, pocket, 96987, requiresClear: false);
        missions.Arrive(mission.SystemId, entrance.Position);
        Assert.Empty(GatedMissionWave(fixture, mission.Id, 0));
        PlaceInGatedMission(fixture, mission.SystemId, gate.Position);
        missions.Arrive(mission.SystemId, missions.Gate(MissionFixture.PilotId, gate.Id).Destination);
        var members = GatedMissionWave(fixture, mission.Id, 0);
        Assert.Equal(3, members.Length);
        var target = Assert.Single(members, member => member.Required);
        Assert.Equal(exEmployee, target.TypeId);
        var scout = Assert.Single(members, member => !member.Required && member.TypeId == infesterAlvi);
        var remaining = Assert.Single(members, member => !member.Required && member.TypeId == belphegorApis);
        fixture.Kill(scout.Id);
        Assert.False(Current(fixture).ObjectiveComplete);

        await LiveWorld.Find(fixture.Db.Path)!.FlushAsync();
        fixture.StopResident();
        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true);
        missions = reopened.GetRequiredService<IPilotMissions>();
        missions.Arrive(mission.SystemId, gate.Destination);
        var reopenedWave = GatedMissionWave(fixture, mission.Id, 0);
        Assert.Equal(members.Select(member => member.Id), reopenedWave.Select(member => member.Id));
        Assert.False(Assert.Single(reopenedWave, member => member.Id == scout.Id).Alive);
        Assert.False(missions.Current(MissionFixture.PilotId, mission.Agent.Id)!.ObjectiveComplete);
        fixture.Kill(target.Id);
        Assert.True(missions.Current(MissionFixture.PilotId, mission.Agent.Id)!.ObjectiveComplete);
        Assert.True(Assert.Single(GatedMissionWave(fixture, mission.Id, 0), member => member.Id == remaining.Id).Alive);

        fixture.Dock(MissionFixture.StationId);
        var paid = missions.Act(MissionFixture.PilotId, mission.Agent.Id, MissionAction.Complete, mission.Id);
        Assert.Equal(MissionState.Completed, paid.Offer!.State);
        Assert.Equal(mission.Rewards.LoyaltyPoints, paid.PointsAfter - paid.PointsBefore);
        Assert.Throws<InvalidDataException>(() =>
            missions.Act(MissionFixture.PilotId, mission.Agent.Id, MissionAction.Complete, mission.Id)
        );
        Assert.Empty(missions.Sites(mission.SystemId));
    }
}
