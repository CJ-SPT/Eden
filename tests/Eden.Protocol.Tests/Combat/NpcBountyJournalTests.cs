using System.Text.Json;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Market;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Combat;

public sealed class NpcBountyJournalTests
{
    private const long Pilot = 90000001;
    private const long Fleetmate = 90000002;
    private const int Jita = 30000142;
    private const int Perimeter = 30000144;
    private const int Rookie = 30380;
    private const int OtherNpcType = 30381;

    [Fact]
    public async Task NativeBountyJournalPreservesVictimCountsAcrossBothCheckpoints()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        long deadline = ActivityRewardTickRules.Deadline(clock.Now, ActivityRewardTickRules.DefaultIntervalSeconds);
        var wallet = fixture.Services.GetRequiredService<IPilotWalletReader>();
        var ticks = fixture.Services.GetRequiredService<IActivityRewardTicks>();
        using (var live = new LiveWorld(new(fixture.Path), clock))
        {
            using (var award = live.Economy.Begin(new(pilots: [Pilot, Fleetmate])))
            {
                var pilot = award.Pilots.Find(Pilot)!;
                var fleetmate = award.Pilots.Find(Fleetmate)!;
                var first = award.Add(Victim(OtherNpcType, Perimeter, clock.Now)).Entity;
                var second = award.Add(Victim(Rookie, Perimeter, clock.Now)).Entity;
                var third = award.Add(Victim(Rookie, Perimeter, clock.Now)).Entity;
                var elsewhere = award.Add(Victim(Rookie, Jita, clock.Now)).Entity;
                ActivityRewardTickStore.RecordBounty(award, pilot, first, 300_000, 0, clock.Now);
                ActivityRewardTickStore.RecordBounty(award, pilot, second, 100_000, 0, clock.Now);
                ActivityRewardTickStore.RecordBounty(award, pilot, third, 150_000, 0, clock.Now);
                ActivityRewardTickStore.RecordBounty(award, pilot, elsewhere, 200_000, 0, clock.Now);
                ActivityRewardTickStore.RecordBounty(award, fleetmate, second, 100_000, 0, clock.Now);
                award.Commit();
            }

            Assert.Empty(wallet.Journal(Pilot).Rewards);
            Assert.Empty(wallet.Journal(Fleetmate).Rewards);
            await live.FlushAsync();
        }

        using (WorldDbContext checkpoint = new(fixture.Path))
        {
            var pending = checkpoint.Set<SavedActivityRewardTick>();
            var pilotTick = pending.Find(Pilot, deadline)!;
            Assert.Equal(2, pilotTick.Bounties.Count);
            Assert.Equal(OtherNpcType, pilotTick.Bounties[Perimeter].FirstNpcTypeId);
            AssertCounts(pilotTick.Bounties[Perimeter].Breakdown, new(Rookie, 2), new(OtherNpcType, 1));
            AssertCounts(pilotTick.Bounties[Jita].Breakdown, new KeyValuePair<int, long>(Rookie, 1));
            AssertCounts(
                Assert.Single(pending.Find(Fleetmate, deadline)!.Bounties).Value.Breakdown,
                new KeyValuePair<int, long>(Rookie, 1)
            );
        }

        using (var live = new LiveWorld(new(fixture.Path), clock))
        {
            clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - clock.Now));
            ticks.Advance();
            ticks.Advance();

            var paid = wallet.Journal(Pilot).Rewards.ToDictionary(reward => reward.SystemId);
            Assert.Equal(2, paid.Count);
            Assert.Equal(550_000, paid[Perimeter].AmountCents);
            var breakdown = Assert.IsType<NpcBountyBreakdown>(paid[Perimeter].Breakdown);
            Assert.Equal(2, breakdown.Counts[Rookie]);
            Assert.Equal(1, breakdown.Counts[OtherNpcType]);
            Assert.False(breakdown.IsIncomplete);
            Assert.Equal(200_000, paid[Jita].AmountCents);
            Assert.Equal(100_000, Assert.Single(wallet.Journal(Fleetmate).Rewards).AmountCents);
            AssertJournal();
            await live.FlushAsync();
        }

        using (var reopened = new LiveWorld(new(fixture.Path), clock))
        {
            ticks.Advance();
            AssertJournal();
        }

        void AssertJournal()
        {
            using CorporationTestClient pilot = new(fixture, 1000001);
            using CorporationTestClient fleetmate = new(fixture, 1000002);
            var pilotJournal = BountyJournal(pilot).ToDictionary(row => row.SystemId);
            Assert.Equal(2, pilotJournal.Count);
            Assert.Equal((5500d, "NBL:\n  30380: 2\n  30381: 1"), (pilotJournal[Perimeter].Isk, pilotJournal[Perimeter].Description));
            Assert.Equal((2000d, "NBL:\n  30380: 1"), (pilotJournal[Jita].Isk, pilotJournal[Jita].Description));
            Assert.Equal((Perimeter, 1000d, "NBL:\n  30380: 1"), Assert.Single(BountyJournal(fleetmate)));
        }
    }

    [Fact]
    public void Version245BountyJournalKeepsUnknownAndPartialBreakdownsDistinct()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        long deadline = ActivityRewardTickRules.Deadline(clock.Now, ActivityRewardTickRules.DefaultIntervalSeconds);
        using (WorldDbContext old = new(fixture.Path))
        {
            var paid = old.Add(Victim(Rookie, Perimeter, clock.Now)).Entity;
            var pending = old.Add(Victim(Rookie, Perimeter, clock.Now)).Entity;
            var untouched = old.Add(Victim(Rookie, Jita, clock.Now)).Entity;
            old.SaveChanges();
            old.Add(new PilotWallet { PilotId = Pilot, Cents = 10_000 });
            old.Add(
                new NpcBounty
                {
                    PilotId = Pilot,
                    NpcId = paid.Id,
                    TypeId = paid.TypeId,
                    SystemId = paid.SystemId,
                    Time = clock.Now,
                    AmountCents = 10_000,
                    BalanceCents = 10_000,
                }
            );
            old.SaveChanges();
            // The old pending JSON never recorded a breakdown key or a count for its first NPC.
            string legacy = JsonSerializer.Serialize(
                new Dictionary<int, object>
                {
                    [Perimeter] = new
                    {
                        FirstNpcId = pending.Id,
                        FirstNpcTypeId = pending.TypeId,
                        AmountCents = 20_000,
                    },
                    [Jita] = new
                    {
                        FirstNpcId = untouched.Id,
                        FirstNpcTypeId = untouched.TypeId,
                        AmountCents = 40_000,
                    },
                }
            );
            old.Database.ExecuteSql($"INSERT INTO WorldActivityRewardTick VALUES ({Pilot}, {deadline}, 0, {legacy})");
            old.Database.ExecuteSqlRaw("ALTER TABLE WorldNpcBounty DROP COLUMN Breakdown; PRAGMA user_version=245;");
        }

        WorldDatabase database = new(fixture.Path);
        WorldInitialization.Initialize(database);
        using var live = new LiveWorld(database, clock);
        var ticks = fixture.Services.GetRequiredService<IActivityRewardTicks>();
        using (var award = live.Economy.Begin(new(pilots: [Pilot])))
        {
            var recent = award.Add(Victim(OtherNpcType, Perimeter, clock.Now)).Entity;
            ActivityRewardTickStore.RecordBounty(award, award.Pilots.Find(Pilot)!, recent, 30_000, 0, clock.Now);
            award.Commit();
        }
        clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - clock.Now));
        ticks.Advance();

        using CorporationTestClient pilot = new(fixture, 1000001);
        var entries = BountyJournal(pilot);
        Assert.Equal(3, entries.Count);
        Assert.Contains((Perimeter, 100d, null), entries);
        Assert.Contains((Jita, 400d, null), entries);
        Assert.Contains((Perimeter, 500d, "NBL:\n  30381: 1\nNBLT: 1"), entries);
    }

    private static WorldNpc Victim(int typeId, int systemId, long time) =>
        new()
        {
            TypeId = typeId,
            SystemId = systemId,
            Role = NpcRole.Pirate,
            UpdatedAt = time,
            DestroyedAt = time,
        };

    private static void AssertCounts(SavedNpcBountyBreakdown? saved, params KeyValuePair<int, long>[] expected)
    {
        var breakdown = Assert.IsType<SavedNpcBountyBreakdown>(saved);
        Assert.False(breakdown.IsIncomplete);
        Assert.Equal(expected, breakdown.Counts.ToArray());
    }

    private static IReadOnlyList<(int SystemId, double Isk, string? Description)> BountyJournal(CorporationTestClient pilot)
    {
        var result = Assert.IsType<PilotCallResult.Success>(pilot.CallService("account", "GetTransactions", [1000L, null, null, false]));
        return Assert
            .IsType<List<object?>>(BlueMarshal.Decode(BlueMarshal.Encode(result.Reply)))
            .Select(row => BlueRead.Fields(Assert.IsType<BlueInstance>(row).State))
            .Where(fields => Assert.IsType<long>(fields["entryTypeID"]) == (long)WalletEntryType.BountyPrizes)
            .Select(fields =>
                (
                    checked((int)Assert.IsType<long>(fields["referenceID"])),
                    Assert.IsType<double>(fields["amount"]),
                    fields["description"] is object description ? BlueRead.Text(description) : null
                )
            )
            .ToArray();
    }
}
