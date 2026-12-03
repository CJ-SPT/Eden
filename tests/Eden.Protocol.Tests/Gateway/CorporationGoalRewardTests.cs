using Eden.Gameplay.Corporations;
using Eden.Gameplay.Market;
using Eden.Protocol.Gateway;
using Eden.Protocol.Gateway.GoalContributions;
using Eden.Protocol.Tests.Alliances;
using Eden.Server;
using Eden.World.Corporations;
using Eden.World.Runtime;
using Eden.World.Storage;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Corp = Eden.Protocol.Gateway.CorporationGoals;
using Goal = Eden.Protocol.Gateway.Goals;

namespace Eden.Protocol.Tests.Gateway;

public sealed class CorporationGoalRewardTests
{
    [Fact]
    public void NativeCaptureSelectorMatchesThePreviousOccupier()
    {
        const int defender = 500001;
        const int attacker = 500004;
        var method = new Goal.GoalContributionConfiguration.Types.CaptureFacWarComplex.Types.Method
        {
            PreviousOwner = new() { MatchValue = new() { Sequential = defender } },
            SolarSystem = new() { Any = true },
            Archetype = new() { Any = true },
        };
        var selector = new Goal.GoalContributionConfiguration { FwCapture = new() { ContributionMethods = { method } } };
        var criteria = Assert.IsType<CorporationGoalCriteria>(CorporationGoalSelectors.Read(selector.ToByteString()));
        var capture = new ProjectContribution(
            ProjectContributionKind.CaptureComplex,
            90000001,
            1,
            TargetFactionId: attacker,
            PreviousFactionId: defender
        );
        Assert.True(criteria.Matches(capture));
        Assert.False(criteria.Matches(capture with { TargetFactionId = defender, PreviousFactionId = attacker }));
    }

    [Fact]
    public void NativeContributionAndClaimRoutesPreserveEscrowAtTheExpiryBoundary()
    {
        const long account = 1000001;
        const long pilot = AllianceCreationTests.Ceo;
        const long budget = 100_000;
        TestClock clock = new();
        using TestWorld world = new(liveWorld: true, clock: clock);
        int corporation = AllianceCreationTests.Corporation(world);
        var live = world.Services.GetRequiredService<LiveWorld>();
        var gateway = world.Services.GetRequiredService<GatewayRequests>();
        var wallet = world.Services.GetRequiredService<IPilotWalletReader>();
        var goals = world.Services.GetRequiredService<ICorporationGoals>();
        long before = wallet.Balance(pilot);
        var membership = world.Services.GetRequiredService<ICorporationMembership>();
        var invitation = membership.Invite(pilot, AllianceCreationTests.Other);
        membership.Update(
            AllianceCreationTests.Other,
            new(invitation.Id, AllianceCreationTests.Other, corporation, "", CorporationApplicationStatus.Joined, "", invitation.AppliedAt)
        );
        long CorporateBalance() =>
            live.Economy.Inspect(action => action.Set<Eden.Data.World.Corporations.SavedCorporation>().Find(corporation)!.BalanceCents);

        using (var action = live.Economy.Begin(TransactionParticipants.None))
        {
            action.Set<Eden.Data.World.Corporations.SavedCorporation>().Find(corporation)!.BalanceCents = budget;
            action.Commit();
        }
        Response Request(IMessage message) =>
            gateway.Handle(
                new Request
                {
                    AuthoritativeContext = new() { Identity = new() { Character = new() { Sequential = checked((uint)pilot) } } },
                    Payload = Any.Pack(message),
                },
                account
            );

        var deadline = clock.UtcNow.AddMinutes(20);
        var create = new Goal.CreateRequest
        {
            Name = "Veldspar quota",
            Description = "Pay eligible mining contributions.",
            DesiredProgress = 12,
            ContributionConfiguration = new Goal.GoalContributionConfiguration
            {
                MinedOre = new Goal.GoalSelectorMineOre
                {
                    SolarSystems = new() { All = true },
                    Ores = new()
                    {
                        Sets = new() { Ores = { new Goal.GoalOreSets.Types.Cardinality { OreType = new() { Sequential = 1230 } } } },
                    },
                },
            }.ToByteString(),
            Timestamp = Timestamp.FromDateTimeOffset(deadline),
            Limit = 3,
            ContributionUnlimited = true,
            Default = true,
        };
        create.RewardPools.Add(
            new Goal.GoalRewardPool
            {
                Period = Goal.PaymentPeriod.Contribution,
                Isk = new() { Amount = new() { Units = 1 } },
            }
        );
        var response = Request(create);
        Assert.Equal(200u, response.StatusCode);
        var goal = response.Payload.Unpack<Goal.CreateResponse>().Goal;
        Assert.Equal(budget - 1200, CorporateBalance());

        var overFunded = create.Clone();
        overFunded.RewardPools[0].Isk.Amount.Units = 1000;
        Assert.Equal(400u, Request(overFunded).StatusCode);
        Assert.Equal(budget - 1200, CorporateBalance());

        void Record(int type, decimal quantity)
        {
            using var action = live.Economy.Begin(TransactionParticipants.None);
            ProjectContributions.Record(action, new(ProjectContributionKind.MineOre, pilot, quantity, TypeId: type), clock.Now);
            action.Commit();
        }
        Record(1228, 99);
        Assert.Empty(gateway.CorporationGoalNotices(account));
        Record(1230, .5m);
        Assert.Empty(gateway.CorporationGoalNotices(account));
        Record(1230, 9);
        Assert.Collection(
            gateway.CorporationGoalNotices(account),
            notice => Assert.Equal(3UL, notice.Payload.Unpack<ContributedNotice>().CurrentProgress),
            notice => Assert.Equal(3UL, notice.Payload.Unpack<Corp.RewardEarnedNotice>().Quantity)
        );
        Assert.Equal(3UL, Assert.Single(gateway.CorporationGoalNotices(1000002)).Payload.Unpack<Goal.ProgressedNotice>().CurrentProgress);
        Assert.Equal(
            goal,
            Assert.Single(Request(new Corp.GetMineWithRewardsRequest()).Payload.Unpack<Corp.GetMineWithRewardsResponse>().Identifiers)
        );
        var summary = Request(new Corp.GetMyContributorSummaryForGoalRequest { Goal = goal })
            .Payload.Unpack<Corp.GetMyContributorSummaryForGoalResponse>()
            .Summary;
        Assert.Equal(3UL, Assert.Single(summary.Earnings).Quantity.Total);
        var details = Request(new Goal.GetRequest { Goal = goal }).Payload.Unpack<Goal.GetResponse>().Goal;
        Assert.Equal(9UL, Assert.Single(details.Payment).Capacity.Remaining);

        clock.UtcNow = deadline;
        Record(1230, 1);
        goals.SettleExpired();
        goals.SettleExpired();
        Assert.Equal(goal, Assert.Single(gateway.CorporationGoalNotices(account)).Payload.Unpack<Corp.ExpiredNotice>().Goal);
        Assert.Equal(budget - 300, CorporateBalance());
        Assert.Equal(
            (uint)CorporationGoalState.Expired,
            Request(new Goal.GetRequest { Goal = goal }).Payload.Unpack<Goal.GetResponse>().Goal.State
        );
        Assert.Equal(200u, Request(new Corp.RedeemMyRewardsRequest { GoalId = goal }).StatusCode);
        Assert.Equal(200u, Request(new Corp.RedeemAllMyRewardsRequest()).StatusCode);
        Assert.Equal(before + 300, wallet.Balance(pilot));
        Assert.Empty(Request(new Corp.GetMineWithRewardsRequest()).Payload.Unpack<Corp.GetMineWithRewardsResponse>().Identifiers);
        Assert.Equal(3UL, gateway.DrainPendingNotices(account).Last().Payload.Unpack<Corp.RedeemedNotice>().Quantity);

        var divisions = world.Services.GetRequiredService<ICorporationWallet>();
        const int projectDivision = CorporationWalletRules.MasterKey + 1;
        divisions.Transfer(pilot, new(false, CorporationWalletRules.MasterKey, corporation, projectDivision, 1_200, "Project budget"));
        divisions.SelectDivision(pilot, projectDivision);
        var second = create.Clone();
        second.NoExpiry = true;
        var cancelled = Request(second).Payload.Unpack<Goal.CreateResponse>().Goal;
        Assert.Equal(0, divisions.Balance(pilot, projectDivision));
        Assert.Equal(200u, Request(new Goal.CloseRequest { Goal = cancelled }).StatusCode);
        Assert.Equal(budget - 300 + 1200, CorporateBalance());
    }

    [Fact]
    public async Task ExistingAutomaticProjectsResumeTrackingAfterSchemaUpgrade()
    {
        using TestWorld world = new(liveWorld: true);
        AllianceCreationTests.Corporation(world);
        var owner = new CorporationGoalOwner(1000001, AllianceCreationTests.Ceo);
        var goals = world.Services.GetRequiredService<ICorporationGoals>();
        byte[] selector = [0x1a, 0x04, 0x0a, 0x02, 0x18, 0x01];
        Guid id = goals.Create(owner, new("Hunt NPCs", "Kill hostiles.", 10, 2, [.. selector], 0, null, null, null, null)).Id;
        await world.Services.GetRequiredService<LiveWorld>().FlushAsync();
        world.Services.Dispose();

        using (WorldDbContext db = new(world.Path))
        {
            db.Database.ExecuteSqlRaw(
                """
                DROP TABLE WorldCorporationGoalContributor;
                DROP INDEX IX_WorldCorporationGoal_ContributionKey;
                ALTER TABLE WorldCorporationGoal DROP COLUMN ContributionKey;
                ALTER TABLE WorldCorporationGoal DROP COLUMN HasDeadline;
                PRAGMA user_version=275;
                """
            );
        }
        WorldInitialization.Open(world.Path);
        using var restored = ServerServices.Build(new(world.Path), liveWorld: true);
        var live = restored.GetRequiredService<LiveWorld>();
        var upgraded = restored.GetRequiredService<ICorporationGoals>();
        upgraded.SettleExpired();
        upgraded.SettleExpired();
        using (var transaction = live.Economy.Begin(TransactionParticipants.None))
        {
            ProjectContributions.Record(
                transaction,
                new(ProjectContributionKind.KillNpc, owner.PilotId, 1),
                DateTime.UtcNow.ToFileTimeUtc()
            );
            transaction.Commit();
        }
        var project = upgraded.Read(owner, id);
        Assert.Equal(ProjectContributionKind.KillNpc, project.Criteria?.Kind);
        Assert.Equal(3UL, project.CurrentProgress);
        Assert.Equal(1UL, Assert.Single(upgraded.MyContributions(owner)).Progress);
    }
}
