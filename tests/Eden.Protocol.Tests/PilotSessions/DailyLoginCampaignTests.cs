using Eden.Gameplay.Characters;
using Eden.Gameplay.Redemption;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Redemption;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Docking;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class DailyLoginCampaignTests
{
    private const long AccountId = 1000001;
    private const long OtherAccount = 1000002;
    private const string Service = "loginCampaignManager";

    [Fact]
    public async Task DailyTrackClaimsOncePerDowntimeAcrossCharactersAndCheckpoint()
    {
        DailyLoginSchedule schedule = DailyLoginSchedule.Read("2026-12-04");
        DateTimeOffset startsAt = new(2026, 12, 4, 11, 0, 0, TimeSpan.Zero);
        TestClock clock = new(startsAt.AddTicks(-1));
        using TestWorld fixture = new();
        WorldDatabase database = new(fixture.Path);
        SeedReward(database);
        TestCatalog.AddSchool(database.CatalogPath, 18, 1, 1, 30001392, 60015159, 601);
        long alternate = fixture
            .Services.GetRequiredService<ICharacterCreation>()
            .Create(AccountId, new("Other Pilot", 1, 1, 1, 64, [1], [2], 18));
        using (WorldDbContext prior = new(fixture.Path))
        {
            prior.Database.ExecuteSqlRaw("DROP TABLE IF EXISTS WorldDailyLoginProgress; PRAGMA user_version=291;");
        }
        WorldInitialization.Initialize(database, clock);

        using (var hosted = ServerServices.Build(database, clock, liveWorld: true, dailyLogin: schedule))
        {
            var live = hosted.GetRequiredService<LiveWorld>();
            var redemption = hosted.GetRequiredService<IAccountRedemption>();
            var campaign = hosted.GetRequiredService<IAccountDailyLoginCampaign>();
            using var scope = hosted.CreateScope();
            var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            using var caller = Context(scope.ServiceProvider, AccountId);
            using var switched = Context(scope.ServiceProvider, AccountId, alternate);
            using var other = Context(scope.ServiceProvider, OtherAccount);
            Assert.Null(Reply(router, caller, "get_client_campaign_state"));
            Assert.Null(Reply(router, caller, "claim_reward"));
            Assert.IsType<PilotCallResult.Failure>(router.Call(caller, Service, "claim_reward", new object?[] { OtherAccount }, _ => { }));
            clock.AdvanceWallTime(TimeSpan.FromTicks(1));

            var state = Fields(Reply(router, caller, "get_client_campaign_state"));
            var definition = Fields(state["static_data"]);
            Assert.Equal(2187L, definition["campaign_id"]);
            Assert.Equal(15L, definition["campaign_duration"]);
            Assert.Equal(true, definition["is_rookie_campaign"]);
            var rewards = Assert.IsType<Dictionary<long, object?>>(definition["item_rewards_by_day"]);
            Assert.Equal(Enumerable.Range(1, 15).Select(slot => (long)slot), rewards.Keys);
            Assert.All(rewards.Values, reward => Assert.Equal(49810L, Fields(reward)["typeID"]));
            Assert.Equal(4L, Fields(rewards[15])["tier"]);
            AssertProgress(Fields(state["item_progress"]), 0, clock.Now);
            var grant = BlueRead.Tuple(Reply(router, caller, "claim_reward"), 4);
            Assert.Equal(49810L, Fields(grant[0])["typeID"]);
            Assert.Equal(1L, Fields(grant[0])["quantity"]);
            AssertProgress(Fields(grant[1]), 1, clock.Now + TimeSpan.TicksPerDay);
            Assert.Null(grant[2]);
            Assert.Equal(1d / 15, Fields(grant[3])["fill_level"]);
            Assert.Single(caller.Notifications.OfType<RedeemingQueueUpdated>());
            Assert.Null(Reply(router, switched, "claim_reward"));
            AssertProgress(
                Fields(Fields(Reply(router, switched, "get_client_campaign_state"))["item_progress"]),
                1,
                clock.Now + TimeSpan.TicksPerDay
            );
            AssertProgress(Fields(Fields(Reply(router, other, "get_client_campaign_state"))["item_progress"]), 0, clock.Now);
            Assert.Empty(redemption.Read(OtherAccount));
            Assert.NotNull(Reply(router, other, "claim_reward"));

            var token = Assert.Single(redemption.Read(AccountId));
            Assert.Null(token.ExpiresAt);
            var redeemed = redemption.Claim(AccountId, alternate, [new(token.Id, token.TypeId)], useHomeStation: false);
            Assert.Equal(100_000L, redeemed.SkillPoints);
            Assert.Empty(redeemed.Errors);

            clock.AdvanceWallTime(TimeSpan.FromDays(1).Subtract(TimeSpan.FromTicks(1)));
            Assert.Null(Reply(router, switched, "claim_reward"));
            clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            var raced = await Task.WhenAll(Task.Run(() => campaign.Claim(AccountId)), Task.Run(() => campaign.Claim(AccountId)));
            Assert.Equal(2, Assert.Single(raced, attempt => attempt is not null)!.RewardsClaimed);
            Assert.NotNull(campaign.Claim(OtherAccount));
            Assert.Single(redemption.Read(AccountId));
            await live.FlushAsync();
        }

        using (var reopened = ServerServices.Build(database, clock, liveWorld: true, dailyLogin: schedule))
        {
            var campaign = reopened.GetRequiredService<IAccountDailyLoginCampaign>();
            var redemption = reopened.GetRequiredService<IAccountRedemption>();
            Assert.Equal(2, campaign.Active(AccountId)!.RewardsClaimed);
            Assert.Null(campaign.Claim(AccountId));
            Assert.Single(redemption.Read(AccountId));

            // Missing one downtime interval leaves the next reward at the next unclaimed slot.
            clock.AdvanceWallTime(TimeSpan.FromDays(1));
            Assert.Equal(3, campaign.Claim(OtherAccount)!.RewardsClaimed);
            clock.AdvanceWallTime(TimeSpan.FromDays(1));
            for (int completed = 4; completed <= DailyLoginSchedule.CampaignDays; completed++)
            {
                Assert.Equal(completed - 1, campaign.Claim(AccountId)!.RewardsClaimed);
                Assert.Equal(completed, campaign.Claim(OtherAccount)!.RewardsClaimed);
                clock.AdvanceWallTime(TimeSpan.FromDays(1));
            }
            Assert.Null(campaign.Active(AccountId));
            Assert.Null(campaign.Claim(AccountId));
            Assert.Null(campaign.Claim(OtherAccount));
            Assert.Equal(13, redemption.Read(AccountId).Count);
            Assert.Equal(15, redemption.Read(OtherAccount).Count);
        }

        using var disabled = ServerServices.Build(
            database,
            new TestClock(startsAt),
            liveWorld: true,
            dailyLogin: DailyLoginSchedule.Read(null)
        );
        var unavailable = disabled.GetRequiredService<IAccountDailyLoginCampaign>();
        Assert.Null(unavailable.Active(AccountId));
        Assert.Null(unavailable.Claim(AccountId));
    }

    private static void AssertProgress(Dictionary<string, object?> progress, int claimed, long next)
    {
        Assert.Equal((long)claimed, progress["num_claimed_rewards"]);
        Assert.Equal((long)claimed + 1, progress["next_reward_index"]);
        Assert.Equal(next, progress["next_reward_timestamp"]);
    }

    private static PilotCallContext Context(IServiceProvider services, long accountId, long? pilotId = null)
    {
        var world = services.GetRequiredService<SqliteWorld>();
        var roster = world.ListPilots(accountId);
        PilotCallContext context = new(
            accountId,
            roster[0].Account,
            roster,
            services.GetRequiredService<FlightSessionFactory>().Create,
            accountId,
            SignedSettings.Empty
        );
        if (pilotId is long selected)
        {
            context.Select(roster.Single(pilot => pilot.PilotId == selected));
        }
        return context;
    }

    private static Dictionary<string, object?> Fields(object? value)
    {
        var reply = Assert.IsType<BlueInstance>(value);
        Assert.Equal("util.KeyVal", reply.Name);
        return BlueRead.Fields(reply.State);
    }

    private static object? Reply(PilotCallRouter router, PilotCallContext context, string method) =>
        BlueMarshal.Decode(
            BlueMarshal.Encode(
                Assert.IsType<PilotCallResult.Success>(router.Call(context, Service, method, Array.Empty<object?>(), _ => { })).Reply
            )
        );

    private static void SeedReward(WorldDatabase database)
    {
        using CatalogDbContext catalog = new(database.CatalogPath, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR IGNORE INTO ItemCategory VALUES (17,'Commodity');
            INSERT OR IGNORE INTO ItemGroup VALUES (280,'Commodities',17);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (49810,'100,000 Skill Points',280);
            """
        );
    }
}
