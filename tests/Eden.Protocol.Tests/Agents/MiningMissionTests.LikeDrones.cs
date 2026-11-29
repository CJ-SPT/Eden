using System.Globalization;
using Eden.Data.Catalog;
using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Inventory;
using Eden.Data.World.Skills;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Skills;
using Eden.Protocol.Tests.Fixtures;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed partial class MiningMissionTests
{
    private const int GasScoop = 25266;
    private const int ChartreuseCytoserocin = 28630;
    private const int RequiredGas = 425;

    [Theory]
    [InlineData(4860, 2476, null, true)]
    [InlineData(4861, 2475, null, false)]
    [InlineData(4868, 2476, null, false)]
    [InlineData(15603, 2475, 4861, true)]
    public async Task LikeDronesToACloudRequiresAllMandatoryWavesAndGasAcrossCheckpoint(int id, int dungeon, int? original, bool gasFirst)
    {
        using var f = CloudMissionFixture(id, original);
        long module = FitGasScoop(f);
        var live = f.Services.GetRequiredService<LiveWorld>();
        var missions = f.Missions;
        var scheduler = f.Services.GetRequiredService<IMissionReinforcements>();
        var mining = f.Services.GetRequiredService<IPilotMining>();
        if (original is int empireMission)
        {
            Assert.Equal(empireMission, f.Request(MissionFixture.StorylineId).MissionId);
        }
        var mission = f.Accept(f.Request());
        Assert.Equal(id, mission.MissionId);
        Assert.Equal(dungeon, mission.DungeonId);
        Assert.Equal(MissionKind.Mining, mission.Kind);
        Assert.True(mission.MiningCombatRequired);
        var retrieval = Assert.IsType<MissionRetrieval>(mission.Retrieval);
        Assert.Equal(ChartreuseCytoserocin, retrieval.TypeId);
        Assert.Equal(RequiredGas, retrieval.Quantity);
        Assert.Throws<InvalidDataException>(() => Complete(f, mission));
        var site = Assert.Single(missions.Sites(mission.SystemId));
        Assert.True(site.Private);
        Assert.Empty(site.Gates);
        Assert.False(site.Started);
        var cloud = Assert.Single(site.Objects, item => MissionMiningRules.IsDeposit(item.Id));
        Assert.False(cloud.Solid);
        Assert.Empty(DroneSchedule(live, mission.Id));

        long arrival = f.Clock.Now;
        Move(f, OwnerAccount, mission, cloud.Position);
        missions.Arrive(mission.SystemId, site.Position);
        missions.Arrive(mission.SystemId, site.Position);
        var scheduled = Enumerable
            .Range(0, 5)
            .Select(wave => (Wave: wave, Due: arrival + 5 * (wave + 1) * TimeSpan.TicksPerMinute))
            .ToArray();
        Assert.Equal(scheduled, DroneSchedule(live, mission.Id));
        Assert.Equal(MissionObjectiveKind.Mine, Tracker());
        if (gasFirst)
        {
            Harvest();
            Assert.True(Current().Retrieval!.HasCargo);
            Assert.False(Current().CombatComplete);
            Assert.False(Current().ObjectiveComplete);
            Assert.Equal(MissionObjectiveKind.DestroyAll, Tracker());
        }

        int[] requiredCounts = [3, 2, 2, 3];
        for (int wave = 0; wave < 3; wave++)
        {
            KillRequiredWave(wave);
            Assert.False(Current().ObjectiveComplete);
        }
        await live.FlushAsync();
        f.StopResident();
        using var reopened = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        live = reopened.GetRequiredService<LiveWorld>();
        missions = reopened.GetRequiredService<IPilotMissions>();
        scheduler = reopened.GetRequiredService<IMissionReinforcements>();
        mining = reopened.GetRequiredService<IPilotMining>();
        missions.Arrive(mission.SystemId, site.Position);
        Assert.Equal(scheduled[3..], DroneSchedule(live, mission.Id));
        Assert.Equal(gasFirst, Current().Retrieval!.HasCargo);
        Assert.False(Current().ObjectiveComplete);
        for (int wave = 0; wave < 3; wave++)
        {
            var dead = DroneWave(live, mission.Id, wave);
            Assert.Equal(requiredCounts[wave], dead.Length);
            Assert.All(dead, member => Assert.False(member.Alive));
        }

        KillRequiredWave(3);
        Assert.True(Current().CombatComplete);
        Assert.Equal(gasFirst, Current().ObjectiveComplete);
        Assert.Equal(scheduled[4..], DroneSchedule(live, mission.Id));
        if (!gasFirst)
        {
            Assert.Equal(MissionObjectiveKind.Mine, Tracker());
            Harvest();
        }
        Assert.True(Current().ObjectiveComplete);
        Assert.Equal(MissionObjectiveKind.ReturnMinedCargo, Tracker());
        Assert.Empty(DroneWave(live, mission.Id, 4));
        if (gasFirst)
        {
            AdvanceTo(scheduled[4].Due);
            var optional = DroneWave(live, mission.Id, 4);
            Assert.Equal(2, optional.Length);
            Assert.All(optional, member => Assert.True(member.Alive && !member.Required));
            Assert.True(Current().ObjectiveComplete);
        }

        f.Dock(MissionFixture.StationId);
        var complete = missions.Act(MissionFixture.PilotId, mission.Agent.Id, MissionAction.Complete, mission.Id);
        Assert.Equal(MissionState.Completed, complete.Offer!.State);
        var consumed = Assert.Single(complete.Items);
        Assert.Equal(ChartreuseCytoserocin, consumed.Item.TypeId);
        Assert.Equal(RequiredGas, consumed.Previous!.Quantity);
        Assert.Equal(0, consumed.Item.Quantity);
        Assert.Throws<InvalidDataException>(() =>
            missions.Act(MissionFixture.PilotId, mission.Agent.Id, MissionAction.Complete, mission.Id)
        );
        Assert.Empty(missions.Sites(mission.SystemId));
        Assert.Empty(DroneSchedule(live, mission.Id));

        MissionOffer Current() => missions.Current(MissionFixture.PilotId, mission.Agent.Id)!;

        MissionObjectiveKind Tracker()
        {
            var entry = Assert.Single(missions.Tracking(MissionFixture.PilotId));
            return MissionTrackingRules.Read(entry, mission.SystemId, null, cloud.Position).Current.Kind;
        }

        void AdvanceTo(long deadline)
        {
            f.Clock.UtcNow = DateTimeOffset.FromFileTime(deadline);
            scheduler.Advance();
        }

        void KillRequiredWave(int wave)
        {
            long deadline = scheduled[wave].Due;
            AdvanceTo(deadline - 1);
            Assert.Empty(DroneWave(live, mission.Id, wave));
            AdvanceTo(deadline);
            scheduler.Advance();
            var spawned = DroneWave(live, mission.Id, wave);
            Assert.Equal(requiredCounts[wave], spawned.Length);
            foreach (var member in spawned)
            {
                Assert.True(member.Alive && member.Required);
                f.Kill(member.Id);
            }
        }

        void Harvest()
        {
            var start = mining.Begin(MissionFixture.PilotId, module, cloud.Id, f.Clock.Now, DogmaEffect.MiningClouds);
            Assert.Equal(MiningFamily.Gas, start.Laser.Family);
            f.Clock.Milliseconds += (long)Math.Ceiling(start.Laser.DurationMilliseconds);
            var result = mining.Collect(MissionFixture.PilotId, module, cloud.Id, s_cycle);
            Assert.True(result.Depleted);
            Assert.Equal(RequiredGas, result.Extracted);
            Assert.Equal((int)InventoryFlag.GeneralMiningHold, result.Cargo!.Item.FlagId);
        }
    }

    private static MissionFixture CloudMissionFixture(int id, int? original)
    {
        var fixture = new MissionFixture(
            4,
            MissionRules.MiningDivision,
            live: true,
            configure: catalog =>
            {
                PassiveCatalogFixture.LoadMining(catalog.Database.GetDbConnection().DataSource);
                string key = id.ToString(CultureInfo.InvariantCulture);
                string originalKey = (original ?? id).ToString(CultureInfo.InvariantCulture);
                catalog.Database.ExecuteSql(
                    $"DELETE FROM SourceRecord WHERE Dataset='client/missions' AND Key NOT IN ({key},{originalKey})"
                );
                catalog.Database.ExecuteSql(
                    $"UPDATE TypeAttribute SET Value=5000 WHERE ItemTypeId={GasScoop} AND AttributeId={(int)DogmaAttributeId.MiningAmount}"
                );
                if (original is not null)
                {
                    MissionFixture.Agent(catalog, MissionFixture.StorylineId, AgentType.Basic, 4, MissionRules.MiningDivision);
                    string pirateKey = MissionFixture.AgentId.ToString(CultureInfo.InvariantCulture);
                    catalog.Database.ExecuteSql(
                        $"""
                        UPDATE SourceRecord SET Data=json_set(Data,'$.corporationID',{Archangels})
                        WHERE Dataset='client/npccharacters' AND Key={pirateKey};
                        """
                    );
                }
            }
        );
        using var action = LiveWorld.Find(fixture.Db.Path)!.Economy.Begin(new(pilots: [MissionFixture.PilotId]));
        foreach (long agentId in new[] { MissionFixture.AgentId, MissionFixture.StorylineId })
        {
            action.Add(
                new SavedNpcStanding
                {
                    PilotId = MissionFixture.PilotId,
                    SourceId = agentId,
                    Value = 8,
                }
            );
        }
        action.Commit();
        return fixture;
    }

    private static long FitGasScoop(MissionFixture f)
    {
        long module = Equip(f, OwnerAccount);
        using WorldDbContext world = new(f.Db.Path);
        using CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath);
        world.Set<OwnedItem>().Find(module)!.TypeId = GasScoop;
        foreach (var (skill, level) in new[] { (MiningSkill.GasHarvesting, 1), (MiningSkill.Mining, 4), (MiningSkill.Frigate, 1) })
        {
            int type = (int)skill;
            double rank = catalog.Set<TypeAttribute>().Find(type, (int)DogmaAttributeId.SkillTimeConstant)?.Value ?? 1;
            var saved =
                world.Set<PilotSkill>().Find(MissionFixture.PilotId, type)
                ?? world.Add(new PilotSkill { PilotId = MissionFixture.PilotId, TypeId = type }).Entity;
            saved.Points = TrainedSkill.PointsForLevel(rank, level);
        }
        world.SaveChanges();
        return module;
    }

    private static (int Wave, long Due)[] DroneSchedule(LiveWorld live, long missionId) =>
        live.Economy.Inspect(world =>
            world
                .Filter<SavedMissionReinforcement>(row => row.MissionId == missionId)
                .OrderBy(row => row.Wave)
                .AsEnumerable()
                .Select(row => (row.Wave, row.DueAt))
                .ToArray()
        );

    private static (long Id, bool Required, bool Alive)[] DroneWave(LiveWorld live, long missionId, int wave) =>
        live.Economy.Inspect(world =>
            world
                .Filter<SavedMissionMember>(row => row.MissionId == missionId && row.Wave == wave)
                .OrderBy(row => row.NpcId)
                .AsEnumerable()
                .Select(row => (row.NpcId, row.Required, world.Set<WorldNpc>().Find(row.NpcId)!.DestroyedAt is null))
                .ToArray()
        );
}
