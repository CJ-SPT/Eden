using System.Collections.Immutable;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Market;
using Eden.Data.World.Skills;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Market;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Persistence;

public sealed class CharacterDeletionRewardTests
{
    private const long Account = 1000001;
    private const long Pilot = 90000001;
    private const long Fleetmate = 90000002;
    private const int Perimeter = 30000144;
    private const int Rookie = 30380;

    [Fact]
    public async Task BiomassCancelsOnlyUnpaidRewardsAndPreservesSettledHistoryAcrossCheckpoint()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        var deletion = fixture.Services.GetRequiredService<ICharacterDeletion>();
        var ticks = fixture.Services.GetRequiredService<IActivityRewardTicks>();
        var wallet = fixture.Services.GetRequiredService<IPilotWalletReader>();
        long paidId;
        long deadline;
        using (var live = new LiveWorld(new(fixture.Path), clock))
        {
            using (var earned = live.Economy.Begin(new(pilots: [Pilot])))
            {
                var victim = earned.Add(Victim(clock.Now)).Entity;
                ActivityRewardTickStore.RecordBounty(earned, earned.Pilots.Find(Pilot)!, victim, 20_000, 7, clock.Now);
                earned.Commit();
            }
            clock.AdvanceWallTime(TimeSpan.FromSeconds(ActivityRewardTickRules.DefaultIntervalSeconds));
            ticks.Advance();
            paidId = Assert.Single(wallet.Journal(Pilot).Rewards).Id;

            deadline = ActivityRewardTickRules.Deadline(clock.Now, ActivityRewardTickRules.DefaultIntervalSeconds);
            using (var earned = live.Economy.Begin(new(pilots: [Pilot, Fleetmate])))
            {
                var shared = earned.Add(Victim(clock.Now)).Entity;
                ActivityRewardTickStore.RecordBounty(earned, earned.Pilots.Find(Pilot)!, shared, 30_000, 13, clock.Now);
                ActivityRewardTickStore.RecordMining(earned, Pilot, 2, clock.Now);
                ActivityRewardTickStore.RecordBounty(earned, earned.Pilots.Find(Fleetmate)!, shared, 10_000, 3, clock.Now);
                earned.Commit();
            }

            deletion.Prepare(Account, Pilot);
            Assert.Throws<InvalidDataException>(() => deletion.Delete(Account, Pilot));
            deletion.Cancel(Account, Pilot);
            Assert.Equal(15, live.Economy.Inspect(world => world.Set<SavedActivityRewardTick>().Find(Pilot, deadline)!.SkillPoints));
            long ready = deletion.Prepare(Account, Pilot);
            clock.AdvanceWallTime(TimeSpan.FromTicks(ready - clock.Now));
            Assert.True(clock.Now < deadline);
            deletion.Delete(Account, Pilot);

            Assert.Null(fixture.Store.FindPilot(Account, Pilot));
            Assert.True(live.Economy.Inspect(world => world.Set<SavedActivityRewardTick>().Find(Pilot, deadline) is null));
            Assert.Equal(3, live.Economy.Inspect(world => world.Set<SavedActivityRewardTick>().Find(Fleetmate, deadline)!.SkillPoints));
            await live.FlushAsync();
        }

        using (var reopened = new LiveWorld(new(fixture.Path), clock))
        {
            clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - clock.Now));
            ticks.Advance();
            ticks.Advance();
            await reopened.FlushAsync();
        }

        using WorldDbContext saved = new(fixture.Path);
        Assert.NotNull(saved.Pilots.Find(Pilot));
        Assert.Empty(saved.Set<SavedActivityRewardTick>());
        Assert.Equal(20_000, saved.Set<PilotWallet>().Find(Pilot)!.Cents);
        Assert.Equal(7, saved.Set<SavedFreeSkillPoints>().Find(Pilot)!.Points);
        var prior = Assert.Single(saved.Set<NpcBounty>().Where(bounty => bounty.PilotId == Pilot));
        Assert.Equal(paidId, prior.Id);
        Assert.Equal(20_000, prior.AmountCents);
        Assert.Equal(1, prior.Breakdown!.Counts[Rookie]);
        Assert.Equal(10_000, saved.Set<PilotWallet>().Find(Fleetmate)!.Cents);
        Assert.Equal(3, saved.Set<SavedFreeSkillPoints>().Find(Fleetmate)!.Points);
        Assert.Equal(10_000, Assert.Single(saved.Set<NpcBounty>().Where(bounty => bounty.PilotId == Fleetmate)).AmountCents);
    }

    [Fact]
    public async Task OlderPendingRewardsForBiomassedPilotAreDiscardedAndNewAwardsAreIgnored()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        using (WorldDbContext legacy = new(fixture.Path))
        {
            var victim = legacy.Add(Victim(clock.Now)).Entity;
            legacy.SaveChanges();
            legacy.Add(
                new SavedCharacterDeletion
                {
                    PilotId = Pilot,
                    ReadyAt = clock.Now,
                    DeletedAt = clock.Now,
                }
            );
            legacy.Add(
                new SavedActivityRewardTick
                {
                    PilotId = Pilot,
                    DueAt = clock.Now,
                    SkillPoints = 4,
                    Bounties = ImmutableSortedDictionary<int, SavedActivityBounty>.Empty.Add(Perimeter, new(victim.Id, Rookie, 12_000)),
                }
            );
            legacy.SaveChanges();
        }

        var ticks = fixture.Services.GetRequiredService<IActivityRewardTicks>();
        using (var live = new LiveWorld(new(fixture.Path), clock))
        {
            Assert.Null(fixture.Store.FindPilot(Account, Pilot));
            ticks.Advance();
            using (var earned = live.Economy.Begin(new(pilots: [Pilot])))
            {
                var victim = earned.Add(Victim(clock.Now)).Entity;
                ActivityRewardTickStore.RecordMining(earned, Pilot, 9, clock.Now);
                Assert.Null(ActivityRewardTickStore.RecordBounty(earned, earned.Pilots.Find(Pilot)!, victim, 15_000, 5, clock.Now));
                earned.Commit();
            }
            Assert.Empty(live.Economy.Inspect(world => world.Filter<SavedActivityRewardTick>(tick => tick.PilotId == Pilot).ToArray()));
            clock.AdvanceWallTime(TimeSpan.FromSeconds(ActivityRewardTickRules.DefaultIntervalSeconds));
            ticks.Advance();
            await live.FlushAsync();
        }

        using WorldDbContext saved = new(fixture.Path);
        Assert.NotNull(saved.Pilots.Find(Pilot));
        Assert.Empty(saved.Set<SavedActivityRewardTick>());
        Assert.Empty(saved.Set<NpcBounty>());
        Assert.Equal(0, saved.Set<PilotWallet>().Find(Pilot)?.Cents ?? 0);
        Assert.Equal(0, saved.Set<SavedFreeSkillPoints>().Find(Pilot)?.Points ?? 0);
    }

    private static WorldNpc Victim(long time) =>
        new()
        {
            TypeId = Rookie,
            SystemId = Perimeter,
            Role = NpcRole.Pirate,
            UpdatedAt = time,
            DestroyedAt = time,
        };
}
