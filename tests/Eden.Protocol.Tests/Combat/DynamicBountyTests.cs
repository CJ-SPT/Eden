using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Combat;

public sealed class DynamicBountyTests
{
    private const long AccountId = 1000001;
    private const long PilotId = 90000001;
    private const long AttackerId = 90000002;
    private const int Jita = 30000142;
    private const int Perimeter = 30000144;
    private const int CostlyHull = 999994;
    private const long AwardCents = 10_000_000_000;

    [Fact]
    public async Task PaidBountiesProjectNativeOutputAcrossCheckpointAndIdlePeriods()
    {
        TestClock clock = new(new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero));
        using TestWorld fixture = new(clock: clock, simulationObjects: false);
        WorldDatabase database = new(fixture.Path);
        using (CatalogDbContext writable = new(database.CatalogPath, writable: true))
        {
            TestCatalog.SetSystemSecurity(writable, Jita, 0.2);
            TestCatalog.SetSystemSecurity(writable, Perimeter, 0.9);
            writable.Database.ExecuteSql(
                $"""
                INSERT INTO ItemGroup(Id,Name,CategoryId) VALUES (25,'Frigate',6);
                INSERT INTO ItemType(Id,Name,GroupId) VALUES ({CostlyHull},'DBS test frigate',25);
                INSERT INTO SourceRecord(Dataset,Key,Data) VALUES
                    ('client/types',CAST({CostlyHull} AS TEXT),json_object('basePrice',100000000));
                """
            );
        }

        var pilot = fixture.Store.FindPilot(AccountId)!;
        using PilotCallContext context = new(
            AccountId,
            pilot.Account,
            [pilot],
            p => new(fixture.Store, p, clock, new(), fixture.Objects),
            42,
            SignedSettings.Empty
        );
        using var scope = fixture.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var bounties = fixture.Services.GetRequiredService<IDynamicBounties>();
        var wallet = fixture.Services.GetRequiredService<IPilotWalletReader>();
        var ticks = fixture.Services.GetRequiredService<IActivityRewardTicks>();
        long start = clock.Now;

        Assert.Same(PilotCallResult.Unsupported, CallCurrent());
        context.Select(pilot);
        Assert.IsType<PilotCallResult.Failure>(CallCurrent([Perimeter]));
        Assert.IsType<PilotCallResult.Failure>(CallCurrent(keywords: new() { ["solarSystemID"] = Perimeter }));

        using (var live = new LiveWorld(database, clock, combatObjects: false, simulationObjects: false))
        {
            AssertOutput(1d);
            Assert.Equal(new DynamicBountyOutput(1m, false), bounties.Read(Perimeter));
            using (var award = live.Economy.Begin(new(pilots: [PilotId])))
            using (CatalogDbContext catalog = new(database.CatalogPath))
            {
                Assert.Equal(1m, DynamicBountyStore.BeginAward(award, catalog, Jita, clock.Now));
                var victim = award
                    .Add(
                        new WorldNpc
                        {
                            TypeId = 30380,
                            SystemId = Jita,
                            Role = NpcRole.Pirate,
                        }
                    )
                    .Entity;
                ActivityRewardTickStore.RecordBounty(award, award.Pilots.Find(PilotId)!, victim, AwardCents, 0, clock.Now);
                award.Commit();
            }

            Assert.Empty(wallet.Journal(PilotId).Rewards);
            clock.AdvanceWallTime(TimeSpan.FromSeconds(ActivityRewardTickRules.DefaultIntervalSeconds));
            ticks.Advance();
            ticks.Advance();
            Assert.Equal(AwardCents, Assert.Single(wallet.Journal(PilotId).Rewards).AmountCents);
            AssertOutput(1d);
            await live.FlushAsync();
        }

        using var reopened = new LiveWorld(database, clock, combatObjects: false, simulationObjects: false);
        clock.AdvanceWallTime(TimeSpan.FromTicks(start + DynamicBountyRules.Interval - clock.Now - 1));
        AssertOutput(1d);
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        AssertOutput(0.98d);
        using (var metrics = SessionPerformance.Begin("Dynamic bounty output and map", _ => { }, force: true)!)
        {
            AssertOutput(0.98d);
            Assert.Equal(0, metrics.Commands);
            Assert.Equal(0, metrics.Connections);
        }
        clock.AdvanceWallTime(TimeSpan.FromDays(1));
        AssertOutput(0.99d);
        clock.AdvanceWallTime(TimeSpan.FromDays(1));
        AssertOutput(1d);

        using (var loss = reopened.Economy.Begin(new(pilots: [PilotId, AttackerId])))
        using (CatalogDbContext catalog = new(database.CatalogPath))
        {
            var residentPilot = loss.Pilots.Find(PilotId)!;
            var finalBlow = new CombatParty(AttackerId, AttackerId, 1000044, null, CostlyHull, null, null, 100);
            DynamicBountyStore.RecordLoss(loss, catalog, residentPilot, new() { TypeId = 601 }, finalBlow, Jita, clock.Now);
            var hull = new Ship { TypeId = CostlyHull };
            DynamicBountyStore.RecordLoss(loss, catalog, residentPilot, hull, finalBlow with { CharacterId = PilotId }, Jita, clock.Now);
            DynamicBountyStore.RecordLoss(loss, catalog, residentPilot, hull, finalBlow, Perimeter, clock.Now);
            DynamicBountyStore.RecordLoss(loss, catalog, residentPilot, hull, finalBlow, Jita, clock.Now);
            loss.Commit();
        }
        clock.AdvanceWallTime(TimeSpan.FromDays(1));
        AssertOutput(1.03d);

        PilotCallResult CallCurrent(object?[]? args = null, Dictionary<string, object?>? keywords = null) =>
            router.Call(context, "dynamicBountyMgr", "GetOutputForClientSolarSystem", args ?? Array.Empty<object?>(), _ => { }, keywords);

        void AssertOutput(double expected)
        {
            var reply = Assert.IsType<PilotCallResult.Success>(CallCurrent(keywords: new() { ["machoVersion"] = 1L }));
            Assert.Equal(new object?[] { expected, true }, Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(reply.Reply))));
            var map = Assert.IsType<PilotCallResult.Success>(
                router.Call(context, "dynamicResourceCacheMgr", "GetDBSMapData", Array.Empty<object?>(), _ => { })
            );
            var values = Assert.IsType<Dictionary<long, object?>>(BlueMarshal.Decode(BlueMarshal.Encode(map.Reply)));
            Assert.Equal(new KeyValuePair<long, object?>(Jita, expected), Assert.Single(values));
        }
    }
}
