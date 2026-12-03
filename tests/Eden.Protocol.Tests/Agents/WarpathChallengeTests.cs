using System.Globalization;
using System.Text.Json;
using Eden.Data.World.Agents;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Redemption;
using Eden.Protocol.Agents;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed class WarpathChallengeTests
{
    private const long Account = 1000001;
    private const int MissionId = 921;

    [Fact]
    public async Task EligibleMissionTurnInsAdvanceNativeWarpathAndClaimRewardsOnceAcrossCheckpoint()
    {
        WarpathSchedule schedule = new(new DateOnly(2026, 11, 9));
        using MissionFixture fixture = new(division: MissionRules.SecurityDivision, live: true, configure: SeedCatalog, warpath: schedule);
        var seasons = fixture.Services.GetRequiredService<IWarpathChallenges>();
        var monitor = fixture.Handler<WarpathMonitor>();
        long pilot = MissionFixture.PilotId;
        Assert.Same(PilotCallResult.None, Call("get_season_data_for_character"));
        Assert.Same(PilotCallResult.None, Call("get_character_progress_by_character_id"));
        fixture.Clock.AdvanceWallTime(TimeSpan.FromHours(11));
        monitor.Advance(fixture.Context);
        Assert.Single(fixture.Context.Notifications.OfType<WarpathStarted>());
        var season = Wire("get_season_data_for_character");
        Assert.Equal(schedule.Start, season["start_time"]);
        Assert.Equal(schedule.End, season["end_time"]);
        long challengeId = seasons.Read(pilot)!.Challenge!.Id;
        var challenge = Wire("get_challenge", challengeId);
        Assert.Equal(3483L, challenge["challenge_type_id"]);
        Assert.Equal(5L, challenge["max_progress"]);
        Assert.Same(PilotCallResult.None, Call("get_challenge_expiration_date", challengeId));
        Assert.Equal(false, MissionFixture.Reply(Call("challenge_is_dormant", challengeId)));
        Assert.IsType<PilotCallResult.Failure>(Call("get_character_progress_by_character_id", pilot + 1));
        Assert.IsType<PilotCallResult.Failure>(Call("claim_challenge_rewards", challengeId, "agency"));
        Assert.Equal(false, MissionFixture.Reply(Call("claim_goal_reward", 0L)));

        var live = LiveWorld.Find(fixture.Db.Path)!;
        for (int i = 0; i < 5; i++)
        {
            var accepted = fixture.Accept(fixture.Request());
            Assert.Equal(MissionId, accepted.MissionId);
            using (var action = live.Economy.Begin(new(pilots: [pilot])))
            {
                action.Set<SavedMission>().Find(accepted.Id)!.ObjectiveComplete = true;
                action.Commit();
            }
            fixture.Missions.Act(pilot, accepted.Agent.Id, MissionAction.Complete, accepted.Id);
            Assert.Throws<InvalidDataException>(() => fixture.Missions.Act(pilot, accepted.Agent.Id, MissionAction.Complete, accepted.Id));
        }
        fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        monitor.Advance(fixture.Context);
        Assert.Equal(5, Assert.Single(fixture.Context.Notifications.OfType<WarpathTaskAdvanced>()).Progress);
        Assert.Equal(challengeId, Assert.Single(fixture.Context.Notifications.OfType<WarpathTaskReady>()).ChallengeId);
        Assert.Same(PilotCallResult.None, Call("claim_challenge_rewards", challengeId, "agency"));
        var progress = Wire("get_character_progress_by_character_id");
        Assert.Equal(40L, progress["seasonal_points"]);
        Assert.Equal(1000L, progress["max_seasonal_points"]);
        var goals = Assert.IsType<Dictionary<long, object?>>(progress["seasonal_goals"]);
        Assert.Equal(true, BlueRead.Fields(goals[0])["completed"]);
        Assert.Equal(3484, Assert.Single(fixture.Context.Notifications.OfType<WarpathTaskReplaced>()).Next!.Task.TypeId);
        Assert.IsType<PilotCallResult.Failure>(Call("claim_challenge_rewards", challengeId, "agency"));
        Assert.Equal(true, MissionFixture.Reply(Call("claim_goal_reward", 0L)));
        Assert.Equal(false, MissionFixture.Reply(Call("claim_goal_reward", 0L)));

        await live.FlushAsync();
        fixture.StopResident();
        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true, warpath: schedule);
        var reopenedSeason = reopened.GetRequiredService<IWarpathChallenges>();
        Assert.True(reopenedSeason.Read(pilot)!.Goals[0].Claimed);
        Assert.Equal(3484, reopenedSeason.Read(pilot)!.Challenge!.Task.TypeId);
        Assert.Null(reopenedSeason.ClaimChallenge(pilot, challengeId));
        Assert.False(reopenedSeason.ClaimGoal(pilot, 0));
        var redemption = reopened.GetRequiredService<IAccountRedemption>();
        var tokens = redemption.Read(Account);
        Assert.Equal(30, Assert.Single(tokens, token => token.TypeId == WarpathRewardTypes.OperationalIntel).Quantity);
        Assert.Equal(2, Assert.Single(tokens, token => token.TypeId == WarpathRewardTypes.AdvancingLines).Quantity);
        var redeemed = redemption.Claim(
            Account,
            pilot,
            tokens.Select(token => new RedeemSelection(token.Id, token.TypeId)).ToArray(),
            false
        );
        Assert.Empty(redeemed.Errors);
        Assert.Equal(2, redeemed.Items.Count);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(schedule.Start!.Value + TimeSpan.FromDays(26).Ticks - fixture.Clock.Now - 1));
        Assert.Equal(1000, reopenedSeason.Read(pilot)!.Goals[^1].Points);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.Equal(1500, reopenedSeason.Read(pilot)!.Goals[^1].Points);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(schedule.End!.Value - fixture.Clock.Now));
        Assert.Null(reopenedSeason.Read(pilot));

        PilotCallResult Call(string method, params object?[] args) => fixture.Call("seasonManager", method, args);

        Dictionary<string, object?> Wire(string method, params object?[] args)
        {
            var reply = MissionFixture.Reply(Call(method, args));
            return BlueRead.Fields(reply is BlueNewObject challenge ? challenge.State : Assert.IsType<BlueInstance>(reply).State);
        }
    }

    private static void SeedCatalog(CatalogDbContext catalog)
    {
        catalog.Database.ExecuteSqlRaw(
            """
            DELETE FROM SourceRecord WHERE Dataset='client/missions' AND Key != '921';
            INSERT OR IGNORE INTO ItemCategory VALUES (63,'Special Edition Assets'),(2118,'Personalization');
            INSERT OR IGNORE INTO ItemGroup VALUES (1194,'Special Edition Commodities',63),(4726,'Ship SKIN Design Element',2118);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES
                (93592,'Warpath Operational Intel',1194),(93359,'Advancing Lines - Limited',4726);
            INSERT OR REPLACE INTO SourceRecord VALUES ('client/types','93592','{{"volume":0.01,"published":1}}'),
                ('client/types','93359','{{"volume":0.01,"published":1}}');
            """
        );
        var thresholds = new[] { 5, 7, 10, 15, 20, 6 };
        var points = new[] { 40, 60, 90, 130, 180, 30 };
        var intel = new[] { 30, 50, 70, 100, 10, 0 };
        for (int index = 0; index < thresholds.Length; index++)
        {
            int type = 3483 + index;
            string key = type.ToString(CultureInfo.InvariantCulture);
            string data = JsonSerializer.Serialize(
                new
                {
                    achievement_event_type = "agentDungeonMissionCompleted",
                    challenge_category = "PvE",
                    challenge_security = "Any",
                    max_progress = thresholds[index],
                    points_awarded = points[index],
                    event_conditions = new { factionID = new[] { 500001, 500002, 500003, 500004 } },
                    display_name_id = 1042656 + index * 3,
                    progress_text_id = 1042657 + index * 3,
                    message_text_id = 1042658 + index * 3,
                    should_be_active_on_season_start = index == 0 ? 1 : 0,
                    should_only_appear_once_per_season = index < 5 ? 1 : 0,
                    next_challenge = Math.Min(type + 1, 3488),
                    reward = index < 5 ? new { type_id = index < 4 ? 93592 : 44992, amount = intel[index] } : null,
                }
            );
            catalog.Database.ExecuteSql($"INSERT INTO SourceRecord VALUES ('client/challenges',{key},{data})");
        }
    }
}
