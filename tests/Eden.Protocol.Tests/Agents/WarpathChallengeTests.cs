using System.Globalization;
using System.Text.Json;
using Eden.Data.World.Agents;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Redemption;
using Eden.Protocol.Agents;
using Eden.Protocol.Flight;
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
    public async Task NativeCameraReportCompletesOnlyAnEnrolledPhysicalLandmarkVisitAcrossCheckpoint()
    {
        WarpathSchedule schedule = new(new DateOnly(2026, 11, 9), RequireEnrollment: true, ObserveLandmark: true);
        using MissionFixture fixture = new(division: MissionRules.SecurityDivision, live: true, configure: Prepare, warpath: schedule);
        var seasons = fixture.Services.GetRequiredService<IWarpathChallenges>();
        var objects = fixture.Services.GetRequiredService<ISystemObjects>().Load(WarpathLandmark.SystemId);
        var landmark = Assert.Single(objects, item => item.Id == WarpathLandmark.ObjectId);
        var gate = Assert.Single(objects, item => item.Id == 50_002_751);
        var atGate = gate.Position + new SpacePosition(20_000, 0, 0);
        var far = landmark.Position + new SpacePosition(1_000_000, 0, 0);
        const long pilot = MissionFixture.PilotId;
        fixture.Clock.AdvanceWallTime(TimeSpan.FromHours(11));

        var offers = Assert.IsType<List<object?>>(MissionFixture.Reply(Call("get_season_data_for_character")));
        var offer = BlueRead.Fields(Assert.IsType<BlueInstance>(Assert.Single(offers)).State);
        var eventTypes = Assert.IsType<List<object?>>(offer["tracked_event_types"]);
        Assert.Equal(WarpathLandmark.EventType, BlueRead.Text(Assert.Single(eventTypes)));
        fixture.Relocate(WarpathLandmark.SystemId, atGate);
        Assert.Same(PilotCallResult.None, Report());
        Assert.Null(seasons.Read(pilot));
        Assert.Same(PilotCallResult.None, Call("select_season", (long)WarpathSchedule.SeasonId));

        var previous = seasons.Read(pilot)!;
        var observation = Assert.IsType<WarpathChallenge>(previous.Observation);
        Assert.Equal(2L, MissionFixture.Reply(Call("get_max_active_challenges")));
        var challenges = Assert.IsType<Dictionary<long, object?>>(
            MissionFixture.Reply(Call("fill_up_and_return_challenges_for_character"))
        );
        Assert.Equal(2, challenges.Count);
        var card = BlueRead.Fields(Assert.IsType<BlueNewObject>(challenges[observation.Id]).State);
        Assert.Equal(WarpathLandmark.EventType, BlueRead.Text(card["event_type"]));
        Assert.Equal(0L, card["points_awarded"]);
        Assert.Equal(0L, card["isk_awarded"]);
        Assert.Null(card["reward_type"]);
        Assert.Equal(false, MissionFixture.Reply(Call("challenge_is_dormant", observation.Id)));
        Assert.IsType<PilotCallResult.Failure>(Report(amount: 2));
        Assert.IsType<PilotCallResult.Failure>(Report(suppliedItem: landmark.Id));
        Assert.Same(PilotCallResult.None, Report(type: WarpathLandmark.TypeId + 1));
        Assert.IsType<PilotCallResult.Failure>(Call("claim_challenge_rewards", observation.Id, "agency"));

        fixture.Relocate(WarpathLandmark.SystemId, far);
        Assert.Same(PilotCallResult.None, Report());
        Assert.Null(seasons.RecordObservation(new(pilot, fixture.Context.Flight.Pilot.ShipId)));
        Assert.Null(seasons.Read(pilot)!.Observation!.CompletedAt);
        fixture.Relocate(WarpathLandmark.SystemId, atGate);
        Assert.IsType<PilotCallResult.Success>(fixture.Context.Flight.Execute(new FlightCommand.WarpToPoint(-1, far, 0)));
        Assert.Same(PilotCallResult.None, Report());
        Assert.Null(seasons.Read(pilot)!.Observation!.CompletedAt);
        fixture.Relocate(WarpathLandmark.SystemId, atGate);

        Assert.Same(PilotCallResult.None, Report());
        var completed = seasons.Read(pilot)!;
        Assert.Equal(previous.Challenge, completed.Challenge);
        Assert.Equal(previous.Points, completed.Points);
        Assert.Equal(fixture.Clock.Now, completed.Observation!.CompletedAt);
        Assert.Equal(1, completed.Observation.Progress);
        Assert.Equal(true, MissionFixture.Reply(Call("challenge_is_dormant", observation.Id)));
        var finished = BlueRead.Fields(Assert.IsType<BlueNewObject>(MissionFixture.Reply(Call("get_challenge", observation.Id))).State);
        Assert.Equal(completed.Observation.CompletedAt, finished["finish_date"]);
        Assert.Empty(fixture.Context.Notifications.OfType<WarpathTaskReady>());
        Assert.Empty(fixture.Context.Notifications.OfType<WarpathPointsUpdated>());
        Assert.Equal(observation.Id, Assert.Single(fixture.Context.Notifications.OfType<WarpathTaskAdvanced>()).ChallengeId);
        Assert.Equal(observation.Id, Assert.Single(fixture.Context.Notifications.OfType<WarpathTaskCompleted>()).ChallengeId);
        Assert.Same(PilotCallResult.None, Report());
        Assert.Single(fixture.Context.Notifications.OfType<WarpathTaskCompleted>());
        Assert.IsType<PilotCallResult.Failure>(Call("claim_challenge_rewards", observation.Id, "agency"));
        Assert.Empty(fixture.Services.GetRequiredService<IAccountRedemption>().Read(Account));

        await LiveWorld.Find(fixture.Db.Path)!.FlushAsync();
        long ship = fixture.Context.Flight.Pilot.ShipId;
        fixture.StopResident();
        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true, warpath: schedule);
        var restored = reopened.GetRequiredService<IWarpathChallenges>();
        Assert.Equal(completed.Observation, restored.Read(pilot)!.Observation);
        Assert.Null(restored.RecordObservation(new(pilot, ship)));

        PilotCallResult Call(string method, params object?[] args) => fixture.Call("seasonManager", method, args);

        PilotCallResult Report(long type = WarpathLandmark.TypeId, long amount = 1, long? suppliedItem = null)
        {
            Dictionary<string, object?> extra = new() { ["typeID"] = type };
            if (suppliedItem is long item)
            {
                extra.Add("itemID", item);
            }
            Dictionary<string, object?> options = new() { ["extra_data"] = extra, ["amount"] = amount };
            var keywords = BlueRead.Fields(BlueMarshal.Decode(BlueMarshal.Encode(options)));
            return fixture.Call("seasonManager", "process_client_event", [WarpathLandmark.EventType], keywords);
        }

        static void Prepare(CatalogDbContext catalog)
        {
            SeedCatalog(catalog);
            WarpathLandmarkCatalogTests.Prepare(catalog.Database.GetDbConnection().DataSource);
        }
    }

    [Fact]
    public async Task NativeSeasonSelectionEnrollsInHostedWarpathAndPreservesEarnedProgress()
    {
        WarpathSchedule schedule = new(new DateOnly(2026, 11, 9), RequireEnrollment: true);
        using MissionFixture fixture = new(division: MissionRules.SecurityDivision, live: true, configure: SeedCatalog, warpath: schedule);
        long pilot = MissionFixture.PilotId;
        var seasons = fixture.Services.GetRequiredService<IWarpathChallenges>();
        var monitor = fixture.Handler<WarpathMonitor>();
        Assert.Same(PilotCallResult.None, Call("get_season_data_for_character"));
        Assert.Equal(false, MissionFixture.Reply(Call("select_season", (long)WarpathSchedule.SeasonId)));
        monitor.Advance(fixture.Context);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromHours(11));
        monitor.Advance(fixture.Context);
        Assert.Single(fixture.Context.Notifications.OfType<WarpathStarted>());
        var offers = Assert.IsType<List<object?>>(MissionFixture.Reply(Call("get_season_data_for_character")));
        var card = Fields(Assert.Single(offers));
        Assert.Equal((long)WarpathSchedule.SeasonId, card["season_id"]);
        Assert.Equal(schedule.End, MissionFixture.Reply(Call("get_season_end_time")));
        Assert.Same(PilotCallResult.None, Call("get_character_progress_by_character_id"));
        Assert.Equal(false, MissionFixture.Reply(Call("select_season", 1L)));

        var live = LiveWorld.Find(fixture.Db.Path)!;
        CompleteMission();
        Assert.Null(seasons.Read(pilot));
        fixture.Clock.AdvanceWallTime(TimeSpan.FromMinutes(1));
        Assert.Same(PilotCallResult.None, Call("select_season", (long)WarpathSchedule.SeasonId));
        var notice = Assert.Single(fixture.Context.Notifications.OfType<WarpathSelected>());
        Assert.Equal("OnSeasonSelected", notice.Name);
        Assert.Equal(pilot, notice.BroadcastCharacterId);
        var noticeArgs = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(notice.Arguments)), 3);
        Assert.Equal(pilot, noticeArgs[0]);
        Assert.Equal(card["season_id"], Fields(noticeArgs[1])["season_id"]);
        Assert.Equal(pilot, Fields(noticeArgs[2])["character_id"]);
        Assert.Equal(0, seasons.Read(pilot)!.Challenge!.Progress);
        Assert.Equal(fixture.Clock.Now, seasons.Read(pilot)!.Challenge!.StartedAt);
        Assert.Equal(card["season_id"], Fields(MissionFixture.Reply(Call("get_season_data_for_character")))["season_id"]);

        CompleteMission();
        var earned = seasons.Read(pilot)!.Challenge!;
        Assert.Equal(1, earned.Progress);
        Assert.Same(PilotCallResult.None, Call("select_season", (long)WarpathSchedule.SeasonId));
        Assert.Single(fixture.Context.Notifications.OfType<WarpathSelected>());
        monitor.Advance(fixture.Context);
        Assert.Single(fixture.Context.Notifications.OfType<WarpathStarted>());
        await live.FlushAsync();
        fixture.StopResident();

        using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true, warpath: schedule);
        var restored = reopened.GetRequiredService<IWarpathChallenges>();
        var restoredChallenge = restored.Read(pilot)!.Challenge!;
        Assert.Equal(
            (earned.Id, earned.Progress, earned.StartedAt),
            (restoredChallenge.Id, restoredChallenge.Progress, restoredChallenge.StartedAt)
        );
        Assert.False(restored.SelectSeason(pilot, WarpathSchedule.SeasonId)!.Joined);
        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(schedule.End!.Value);
        Assert.Null(restored.ReadSeason(pilot));
        Assert.Null(restored.SelectSeason(pilot, WarpathSchedule.SeasonId));

        PilotCallResult Call(string method, params object?[] args) => fixture.Call("seasonManager", method, args);

        void CompleteMission()
        {
            var mission = fixture.Accept(fixture.Request());
            Assert.Equal(MissionId, mission.MissionId);
            using (var action = live.Economy.Begin(new(pilots: [pilot])))
            {
                action.Set<SavedMission>().Find(mission.Id)!.ObjectiveComplete = true;
                action.Commit();
            }
            fixture.Missions.Act(pilot, mission.Agent.Id, MissionAction.Complete, mission.Id);
        }

        static Dictionary<string, object?> Fields(object? wire) => BlueRead.Fields(Assert.IsType<BlueInstance>(wire).State);
    }

    [Fact]
    public async Task ProgrammerReloadsOnlyHostedWarpathPresentationAndPreservesProgressAcrossCheckpoint()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "[]");
            WarpathSchedule schedule = new(new DateOnly(2026, 11, 9), path);
            using MissionFixture fixture = new(
                division: MissionRules.SecurityDivision,
                live: true,
                configure: SeedCatalog,
                warpath: schedule
            );
            fixture.Clock.AdvanceWallTime(TimeSpan.FromHours(11));
            long pilotId = MissionFixture.PilotId;
            var live = LiveWorld.Find(fixture.Db.Path)!;
            var mission = fixture.Accept(fixture.Request());
            using (var action = live.Economy.Begin(new(pilots: [pilotId])))
            {
                action.Set<SavedMission>().Find(mission.Id)!.ObjectiveComplete = true;
                action.Commit();
            }
            fixture.Missions.Act(pilotId, mission.Agent.Id, MissionAction.Complete, mission.Id);
            _ = fixture.Call("seasonManager", "get_character_progress_by_character_id", []);
            var seasons = fixture.Services.GetRequiredService<IWarpathChallenges>();
            var before = seasons.Read(pilotId)!;
            var challenge = before.Challenge!;
            Assert.Equal(1, challenge.Progress);

            File.WriteAllText(path, """[{"typeId":3483,"nameId":1042659}]""");
            Assert.IsType<PilotCallResult.Failure>(fixture.Call("seasonManager", "reload_fsd_data", []));
            Assert.Equal(before.PresentationRevision, seasons.Read(pilotId)!.PresentationRevision);

            using (var scope = fixture.Services.CreateScope())
            using (var programmer = StaffContext())
            {
                var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
                Assert.Same(PilotCallResult.Unsupported, Reload([]));
                programmer.Select(fixture.Context.Pilot);
                Assert.IsType<PilotCallResult.Failure>(Reload(["ignored.json"]));
                Assert.IsType<PilotCallResult.Failure>(Reload([], new() { ["path"] = path }));
                Assert.Same(PilotCallResult.None, Reload([]));

                var edited = seasons.Read(pilotId)!;
                Assert.Equal(before.PresentationRevision + 1, edited.PresentationRevision);
                Assert.Equal(challenge with { Task = challenge.Task with { NameId = 1042659 } }, edited.Challenge);
                var reply = MissionFixture.Reply(fixture.Call("seasonManager", "get_challenge", [challenge.Id]));
                var row = BlueRead.Fields(Assert.IsType<BlueNewObject>(reply).State);
                Assert.Equal(1042659L, row["name"]);
                Assert.Equal(5L, row["max_progress"]);

                var monitor = fixture.Handler<WarpathMonitor>();
                monitor.Advance(fixture.Context);
                var notice = Assert.Single(fixture.Context.Notifications.OfType<WarpathTrackChanged>());
                Assert.Equal("OnSeasonsFsdDataChanged", notice.Name);
                Assert.Empty(notice.Arguments);
                Assert.Same(PilotCallResult.None, Reload([]));

                string[] invalid =
                [
                    "[{",
                    """[{"typeId":3483,"nameId":1042656,"points":1500}]""",
                    """[{"typeId":3483,"nameId":1042656},{"typeId":3483,"nameId":1042657}]""",
                    """[{"typeId":1,"nameId":1042656}]""",
                    new(' ', 4097),
                ];
                foreach (string malformed in invalid)
                {
                    File.WriteAllText(path, malformed);
                    Assert.IsType<PilotCallResult.Failure>(Reload([]));
                    Assert.Equal(edited.PresentationRevision, seasons.Read(pilotId)!.PresentationRevision);
                    Assert.Equal(edited.Challenge, seasons.Read(pilotId)!.Challenge);
                }

                fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
                monitor.Advance(fixture.Context);
                Assert.Single(fixture.Context.Notifications.OfType<WarpathTrackChanged>());

                File.WriteAllText(path, "[]");
                Assert.Same(PilotCallResult.None, Reload([]));
                Assert.Equal(challenge, seasons.Read(pilotId)!.Challenge);

                PilotCallResult Reload(object?[] args, Dictionary<string, object?>? keywords = null) =>
                    router.Call(programmer, "seasonManager", "reload_fsd_data", args, _ => { }, keywords);
            }

            File.WriteAllText(path, """[{"typeId":3483,"nameId":1042659}]""");
            await live.FlushAsync();
            fixture.StopResident();
            using var reopened = ServerServices.Build(new(fixture.Db.Path), fixture.Clock, liveWorld: true, warpath: schedule);
            var restored = reopened.GetRequiredService<IWarpathChallenges>().Read(pilotId)!;
            Assert.Equal(before.Points, restored.Points);
            Assert.Equal(challenge.Id, restored.Challenge!.Id);
            Assert.Equal(challenge.Progress, restored.Challenge.Progress);
            Assert.Equal(1042659, restored.Challenge.Task.NameId);

            PilotCallContext StaffContext()
            {
                var pilot = fixture.Context.Pilot;
                return new(
                    Account,
                    pilot.Account,
                    [pilot],
                    p => new FlightSession(fixture.Db.Store, p, fixture.Clock, new(), []),
                    62,
                    SignedSettings.Empty
                )
                {
                    Roles = (long)PilotRole.Programmer,
                };
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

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
