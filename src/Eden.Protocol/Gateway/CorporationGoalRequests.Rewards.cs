using System.Net;
using Eden.Gameplay.Corporations;
using Eden.Protocol.Gateway.GoalContributions;
using Eden.Protocol.Gateway.Isk;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Corp = Eden.Protocol.Gateway.CorporationGoals;
using Goal = Eden.Protocol.Gateway.Goals;

namespace Eden.Protocol.Gateway;

internal static partial class CorporationGoalRequests
{
    private const int NanosPerCent = 10_000_000;

    private static long RewardPerUnit(Goal.CreateRequest request)
    {
        if (request.Rewards.Count == 0 && request.RewardPools.Count == 0)
        {
            return 0;
        }
        if (
            request.Rewards.Count != 0
            || request.RewardPools.Count != 1
            || request.RewardPools[0] is not { Period: Goal.PaymentPeriod.Contribution, Isk.Amount: { } amount }
            || amount.Units < 0
            || amount.Nanos is < 0 or >= 1_000_000_000
            || amount.Nanos % NanosPerCent != 0
        )
        {
            throw new InvalidDataException("Choose one positive ISK reward per contribution, in whole cents.");
        }
        long cents = checked(amount.Units * 100 + amount.Nanos / NanosPerCent);
        return cents > 0 ? cents : throw new InvalidDataException("Choose a positive ISK reward per contribution.");
    }

    private static Goal.GoalPayment WritePayment(CorporationGoal goal, Goal.OrganizationPayload corporation) =>
        new()
        {
            Asset = WriteId(goal.Id),
            Period = Goal.PaymentPeriod.Contribution,
            Unspecified = true,
            Benefactor = corporation,
            Capacity = new() { Original = goal.RewardCapacity, Remaining = goal.UnallocatedRewardUnits },
            Unit = new()
            {
                Amount = new Currency
                {
                    Units = goal.RewardPerUnitCents / 100,
                    Nanos = (int)(goal.RewardPerUnitCents % 100) * NanosPerCent,
                },
            },
        };

    private static GatewayReply ReadMineWithRewards(ByteString payload, CorporationGoalOwner owner, ICorporationGoals goals)
    {
        var request = Corp.GetMineWithRewardsRequest.Parser.ParseFrom(payload);
        var (items, next) = Slice(goals.MyContributions(owner).Where(summary => summary.UnclaimedUnits > 0).ToArray(), request.Page);
        var response = new Corp.GetMineWithRewardsResponse { NextPage = next is null ? null : new() { Token = next } };
        response.Identifiers.Add(items.Select(summary => WriteId(summary.GoalId)));
        return new(HttpStatusCode.OK, response);
    }

    private static GatewayReply ReadContributors(ByteString payload, CorporationGoalOwner owner, ICorporationGoals goals)
    {
        var request = Corp.GetContributorSummariesForGoalRequest.Parser.ParseFrom(payload);
        var (items, next) = Slice(goals.Contributors(owner, ReadId(request.Goal)), request.Page);
        var response = new Corp.GetContributorSummariesForGoalResponse { NextPage = next is null ? null : new() { Token = next } };
        response.Summaries.Add(items.Select(WriteSummary));
        return new(HttpStatusCode.OK, response);
    }

    private static GatewayReply ReadMyContributor(ByteString payload, CorporationGoalOwner owner, ICorporationGoals goals)
    {
        var request = Corp.GetMyContributorSummaryForGoalRequest.Parser.ParseFrom(payload);
        Guid id = ReadId(request.Goal);
        foreach (var contributor in goals.MyContributions(owner))
        {
            if (contributor.GoalId == id)
            {
                return new(HttpStatusCode.OK, new Corp.GetMyContributorSummaryForGoalResponse { Summary = WriteSummary(contributor) });
            }
        }
        return new(HttpStatusCode.NotFound);
    }

    private static GatewayReply ReadMyContributors(ByteString payload, CorporationGoalOwner owner, ICorporationGoals goals)
    {
        var request = Corp.GetMyContributorSummariesRequest.Parser.ParseFrom(payload);
        IReadOnlyList<CorporationGoalContributor> summaries = goals.MyContributions(owner);
        if (request.ContributedTimespan is { } range)
        {
            if (range.StartTime is null || range.Duration is null || range.Duration.ToTimeSpan() < TimeSpan.Zero)
            {
                throw new InvalidDataException("Choose a valid contribution timespan.");
            }
            long start = TimestampFileTime(range.StartTime);
            long end = checked(start + range.Duration.ToTimeSpan().Ticks);
            summaries = summaries.Where(summary => summary.LastContributionAt >= start && summary.LastContributionAt < end).ToArray();
        }
        var (items, next) = Slice(summaries, request.Page);
        var response = new Corp.GetMyContributorSummariesResponse { NextPage = next is null ? null : new() { Token = next } };
        response.Summaries.Add(items.Select(WriteSummary));
        return new(HttpStatusCode.OK, response);
    }

    private static Goal.ContributorSummary WriteSummary(CorporationGoalContributor contributor)
    {
        var summary = new Goal.ContributorSummary
        {
            Contributor = new() { Sequential = checked((uint)contributor.PilotId) },
            Progress = contributor.Progress,
            Goal = WriteId(contributor.GoalId),
        };
        if (contributor.UnclaimedUnits > 0 || contributor.RedeemedUnits > 0)
        {
            summary.Earnings.Add(
                new Goal.Earning
                {
                    Quantity = new() { Total = contributor.UnclaimedUnits, Redeemed = contributor.RedeemedUnits },
                }
            );
        }
        return summary;
    }

    private static GatewayReply Redeem(
        ByteString payload,
        CorporationGoalOwner owner,
        ICorporationGoals goals,
        TimeProvider clock,
        bool all
    )
    {
        Guid? goalId = null;
        if (all)
        {
            _ = Corp.RedeemAllMyRewardsRequest.Parser.ParseFrom(payload);
        }
        else
        {
            goalId = ReadId(Corp.RedeemMyRewardsRequest.Parser.ParseFrom(payload).GoalId);
        }
        var redeemed = goals.Redeem(owner, goalId);
        return new(
            HttpStatusCode.OK,
            all ? new Corp.RedeemAllMyRewardsResponse() : new Corp.RedeemMyRewardsResponse(),
            redeemed
                .Select(reward =>
                    Notice(owner.PilotId, new Corp.RedeemedNotice { Goal = WriteId(reward.GoalId), Quantity = reward.Units }, clock)
                )
                .ToArray()
        );
    }

    internal static Notice WriteChange(CorporationGoalChange change)
    {
        var goal = WriteId(change.GoalId);
        var timestamp = Timestamp.FromDateTime(DateTime.FromFileTimeUtc(change.Time));
        IMessage payload = change.Kind switch
        {
            CorporationGoalChangeKind.Contributed when change.PilotId == change.ContributorId => new ContributedNotice
            {
                Timestamp = timestamp,
                Contributor = new() { Sequential = checked((ulong)change.ContributorId) },
                Goal = goal,
                PreviousProgress = change.Previous,
                CurrentProgress = change.Current,
            },
            CorporationGoalChangeKind.Contributed => new Goal.ProgressedNotice { Goal = goal, CurrentProgress = change.Current },
            CorporationGoalChangeKind.Completed => new Goal.CompletedNotice { Goal = goal },
            CorporationGoalChangeKind.RewardEarned => new Corp.RewardEarnedNotice { Goal = goal, Quantity = change.Current },
            CorporationGoalChangeKind.Expired => new Corp.ExpiredNotice { Goal = goal },
            _ => throw new ArgumentOutOfRangeException(nameof(change)),
        };
        return Notice(change.PilotId, payload, timestamp);
    }
}
