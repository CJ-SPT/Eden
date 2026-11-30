using System.Globalization;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Market;
using Eden.Data.World.Skills;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Market;
using Eden.Protocol.Flight;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Persistence;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.Protocol.Tests.Combat;

public sealed class NpcBountyOwnerTests
{
    private const int ActualOwner = 1000006;
    private const string MatchingOwner = """{"entityBounty":{"bountyMultipliersByOwner":{"1000006":1.25,"1000127":3}}}""";
    private const string UnlistedOwner = """{"entityBounty":{"bountyMultipliersByOwner":{"0":1,"1000127":3}}}""";

    [Theory]
    [InlineData(false, null, 600000, 15)]
    [InlineData(true, null, 600000, 15)]
    [InlineData(false, MatchingOwner, 750000, 18)]
    [InlineData(true, MatchingOwner, 750000, 18)]
    [InlineData(false, UnlistedOwner, 0, 0)]
    [InlineData(true, UnlistedOwner, 0, 0)]
    public void NativeNpcBountyUsesItsActualOwnerForDisplayAndSettlement(
        bool resident,
        string? components,
        long expectedBountyCents,
        long expectedSkillPoints
    )
    {
        using PilotCombatTests.Fixture fixture = new();
        WorldDatabase database = new(fixture.Db.Path);
        if (components is not null)
        {
            using CatalogDbContext catalog = new(database.CatalogPath, writable: true);
            string typeKey = fixture.Npc.TypeId.ToString(CultureInfo.InvariantCulture);
            catalog.Database.ExecuteSql($"INSERT INTO SourceRecord VALUES ('client/spacecomponentsbytype',{typeKey},{components})");
        }
        using (WorldDbContext world = new(database.Path))
        {
            var npc = world.Set<WorldNpc>().Find(fixture.Npc.Id)!;
            Assert.Equal(NpcEncounterDefinitions.GuristasCorporation, npc.CorporationId);
            npc.CorporationId = ActualOwner;
            world.SaveChanges();
        }
        WorldTuningTests.Activate(fixture.Db, settings => settings with { Rewards = new(2) });
        fixture.AlmostDefeated();
        var pilot = fixture.Db.Store.FindPilot(1000001)!;

        using (var live = resident ? new LiveWorld(database, fixture.Clock) : null)
        {
            using (FlightSession flight = new(fixture.Db.Store, pilot, fixture.Clock, new(), [], encounters: fixture.Encounters))
            {
                flight.Snapshot();
                var state = Assert.IsType<DestinyCommand.SetState>(flight.Updates[0].Command);
                var initial = state.Snapshot.Slims.OfType<NpcSlimItem>().Single(slim => slim.Npc.Id == fixture.Npc.Id);
                AssertSlim(initial);
                AssertSlim(Assert.Single(Ballpark.AddNpcs([initial.Npc], flight.CurrentStamp).Slims));
            }

            var shot = fixture.Fire();
            Assert.True(shot.Destroyed);
            if (live is not null || expectedBountyCents == 0)
            {
                Assert.Null(shot.Reward);
            }
            else
            {
                Assert.Equal(expectedBountyCents, Assert.IsType<CombatReward>(shot.Reward).AmountCents);
            }
            if (live is not null)
            {
                var ticks = live.Economy.Inspect(world =>
                    world.Filter<SavedActivityRewardTick>(tick => tick.PilotId == pilot.PilotId).ToArray()
                );
                if (expectedBountyCents == 0)
                {
                    Assert.Empty(ticks);
                }
                else
                {
                    var tick = Assert.Single(ticks);
                    Assert.Equal(expectedSkillPoints, tick.SkillPoints);
                    Assert.Equal(expectedBountyCents, tick.Bounties[fixture.Npc.SystemId].AmountCents);
                }
                fixture.Clock.Seconds += ActivityRewardTickRules.DefaultIntervalSeconds;
                new ActivityRewardTickStore(database, fixture.Clock).Advance();
            }
        }

        using WorldDbContext saved = new(database.Path);
        Assert.Empty(saved.Set<SavedActivityRewardTick>());
        Assert.Equal(expectedSkillPoints, saved.Set<SavedFreeSkillPoints>().Sum(points => points.Points));
        Assert.Equal(expectedBountyCents, saved.Set<PilotWallet>().Sum(wallet => wallet.Cents));
        var rewards = saved.Set<NpcBounty>().ToArray();
        Assert.Equal(expectedBountyCents > 0 ? 1 : 0, rewards.Length);
        Assert.Equal(expectedBountyCents, rewards.Sum(reward => reward.AmountCents));

        void AssertSlim(SlimItem slim)
        {
            var decoded = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(slim)));
            var fields = BlueRead.Fields(decoded.State);
            Assert.Equal((long)ActualOwner, Assert.IsType<long>(fields["ownerID"]));
            Assert.Equal(expectedBountyCents / (double)MarketDefinitions.CentsPerIsk, Assert.IsType<double>(fields["edenNpcBounty"]));
        }
    }
}
