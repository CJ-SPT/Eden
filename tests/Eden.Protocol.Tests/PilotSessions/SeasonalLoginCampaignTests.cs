using Eden.Data.World.Characters;
using Eden.Gameplay.Redemption;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Redemption;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class SeasonalLoginCampaignTests
{
    private const long AccountId = 1000001;
    private const int FirstAlphaReward = 52520;
    private const int FirstOmegaReward = 63624;
    private const string Service = "seasonalLoginCampaignManager";

    [Fact]
    public async Task NativeBonusWeekendIssuesUniqueAlphaAndRetroactiveOmegaRewardsAcrossCheckpoint()
    {
        var schedule = SeasonalLoginSchedule.Read("2026-12-04");
        TestClock clock = new(new DateTimeOffset(2026, 12, 4, 10, 59, 59, TimeSpan.Zero));
        using TestWorld fixture = new();
        WorldDatabase database = new(fixture.Path);
        SeedCampaign(database);
        using (WorldDbContext prior = new(fixture.Path))
        {
            prior.Database.ExecuteSqlRaw("DROP TABLE WorldSeasonalLoginClaim; PRAGMA user_version=285;");
        }
        WorldInitialization.Initialize(database, clock);
        long pilotId = fixture.Store.FindPilot(AccountId)!.PilotId;
        int firstDay;
        using (var hosted = ServerServices.Build(database, clock, liveWorld: true, seasonalLogin: schedule))
        {
            var live = hosted.GetRequiredService<LiveWorld>();
            using var connection = hosted.CreateScope();
            var services = connection.ServiceProvider;
            var router = services.GetRequiredService<PilotCallRouter>();
            using var caller = Context(fixture, AccountId);
            using var other = Context(fixture, AccountId + 1);
            var redemption = hosted.GetRequiredService<IAccountRedemption>();
            Assert.Equal(new object?[] { null, null, null, 0L }, Active());
            Assert.Equal(false, Reply("claim_reward"));

            clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
            firstDay = SeasonalLoginSchedule.RewardDay(clock.UtcNow);
            var active = Active();
            Assert.Equal(2223L, active[0]);
            Assert.Equal(firstDay + 3L, active[1]);
            Assert.Equal("11:00:00", BlueMarshal.Text(active[2]));
            Assert.Equal(3L, active[3]);
            Assert.Equal(true, Reply("claim_reward"));
            Assert.Equal(false, Reply("claim_reward"));
            Assert.Single(caller.Notifications.OfType<RedeemingQueueUpdated>());
            Assert.Equal(0L, History()[firstDay]);
            var token = Assert.Single(redemption.Read(AccountId));
            Assert.Equal(FirstAlphaReward, token.TypeId);
            Assert.Equal(clock.Now + TimeSpan.FromDays(30).Ticks, token.ExpiresAt);
            Assert.Empty(redemption.Read(AccountId + 1));
            Assert.Empty(
                Assert.IsType<Dictionary<string, object?>>(
                    Decode(router.Call(other, Service, "get_claim_history", Array.Empty<object?>(), _ => { }))
                )
            );

            using (var upgrade = live.Economy.Begin(TransactionParticipants.None))
            {
                upgrade.Set<Account>().Find(AccountId)!.OmegaExpiresAt = clock.Now + TimeSpan.FromDays(2).Ticks;
                upgrade.Commit();
            }
            Assert.Equal(true, Reply("claim_reward"));
            Assert.Equal(false, Reply("claim_reward"));
            Assert.Equal(1L, History()[firstDay]);
            Assert.Equal([FirstAlphaReward, FirstOmegaReward], redemption.Read(AccountId).Select(reward => reward.TypeId));
            Assert.Equal(2L, Active()[3]);
            var applied = redemption.Claim(AccountId, pilotId, [new(token.Id, token.TypeId)], useHomeStation: false);
            Assert.Equal(10_000, applied.SkillPoints);
            Assert.Empty(applied.Errors);

            clock.AdvanceWallTime(TimeSpan.FromDays(1));
            var campaign = hosted.GetRequiredService<IAccountSeasonalLoginCampaign>();
            var raced = await Task.WhenAll(Task.Run(() => campaign.Claim(AccountId)), Task.Run(() => campaign.Claim(AccountId)));
            Assert.Single(raced, success => success);
            Assert.Equal(1L, History()[firstDay + 1]);
            await live.FlushAsync();

            object? Reply(string method) => Decode(router.Call(caller, Service, method, Array.Empty<object?>(), _ => { }));
            object?[] Active() => Assert.IsType<object?[]>(Reply("get_active_campaign"));
            Dictionary<long, object?> History() => Assert.IsType<Dictionary<long, object?>>(Reply("get_claim_history"));
        }

        using var reopened = ServerServices.Build(database, clock, liveWorld: true, seasonalLogin: schedule);
        var restarted = reopened.GetRequiredService<IAccountSeasonalLoginCampaign>();
        var pending = reopened.GetRequiredService<IAccountRedemption>();
        Assert.False(restarted.Claim(AccountId));
        Assert.Equal(2, restarted.History(AccountId).Count);
        Assert.Equal([FirstOmegaReward, 63315, 63330], pending.Read(AccountId).Select(reward => reward.TypeId));
        clock.AdvanceWallTime(TimeSpan.FromDays(1));
        Assert.True(restarted.Claim(AccountId));
        Assert.Equal(0, restarted.Active(AccountId)!.RemainingRewards);
        Assert.Equal(FirstOmegaReward, pending.Read(AccountId).Last().TypeId);
        clock.AdvanceWallTime(TimeSpan.FromDays(1));
        Assert.Null(restarted.Active(AccountId));
        Assert.False(restarted.Claim(AccountId));
    }

    private static PilotCallContext Context(TestWorld world, long accountId) =>
        new(
            accountId,
            world.Store.FindPilot(accountId)!.Account,
            [],
            _ => throw new InvalidOperationException(),
            accountId,
            SignedSettings.Empty
        );

    private static object? Decode(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

    private static void SeedCampaign(WorldDatabase database)
    {
        using CatalogDbContext catalog = new(database.CatalogPath, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR IGNORE INTO ItemCategory VALUES (17,'Commodity');
            INSERT OR IGNORE INTO ItemGroup VALUES (280,'Commodities',17);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES
                (52520,'10,000 Skill Points',280),(63315,'15,000 Skill Points',280),(63624,'20,000 Skill Points',280),
                (63330,'35,000 Skill Points',280),(49809,'50,000 Skill Points',280);
            """
        );
        const string row = """
            {"autoClaim":0,"retroClaim":1,
                "alphaRewards":{
                    "0":{"typeID":52520,"quantity":1,"redeemedExpiryDays":30},
                    "1":{"typeID":63315,"quantity":1,"redeemedExpiryDays":30},
                    "2":{"typeID":63624,"quantity":1,"redeemedExpiryDays":30}},
                "omegaRewards":{
                    "0":{"typeID":63624,"quantity":1,"redeemedExpiryDays":30},
                    "1":{"typeID":63330,"quantity":1,"redeemedExpiryDays":30},
                    "2":{"typeID":49809,"quantity":1,"redeemedExpiryDays":30}}}
            """;
        catalog.Database.ExecuteSql($"INSERT INTO SourceRecord VALUES ('client/seasonalcampaignsloginrewards','2223',{row})");
    }
}
