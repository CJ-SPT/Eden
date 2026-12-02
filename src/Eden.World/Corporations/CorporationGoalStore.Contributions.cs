using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Data.World.Market;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Market;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Corporations;

internal sealed partial class CorporationGoalStore
{
    public IReadOnlyList<CorporationGoalContributor> Contributors(CorporationGoalOwner owner, Guid goalId) =>
        Economy.Inspect(world =>
        {
            var corporation = RequireManager(world, owner);
            var goal = Find(world, corporation.Id, goalId);
            return world
                .Filter<SavedCorporationGoalContributor>(entry => entry.GoalId == goal.Id)
                .AsEnumerable()
                .Select(entry => entry.Snapshot())
                .Where(contributor => contributor.Progress > 0)
                .OrderByDescending(contributor => contributor.Progress)
                .ThenBy(contributor => contributor.PilotId)
                .ToArray();
        });

    public IReadOnlyList<CorporationGoalContributor> MyContributions(CorporationGoalOwner owner) =>
        Economy.Inspect(world =>
        {
            RequirePilot(world, owner);
            return MyRows(world, owner.PilotId)
                .Select(row => row.Snapshot())
                .Where(contributor => contributor.Progress > 0)
                .OrderByDescending(contributor => contributor.LastContributionAt)
                .ThenBy(contributor => contributor.GoalId)
                .ToArray();
        });

    public IReadOnlyList<CorporationGoalRedemption> Redeem(CorporationGoalOwner owner, Guid? goalId)
    {
        using var world = Economy.Begin(TransactionParticipants.None);
        RequirePilot(world, owner);
        long now = Now;
        List<CorporationGoalRedemption> redemptions = [];
        foreach (var entry in MyRows(world, owner.PilotId))
        {
            var contributor = entry.Snapshot();
            if (contributor.UnclaimedUnits == 0 || goalId.HasValue && goalId != contributor.GoalId)
            {
                continue;
            }
            var row =
                world.Set<SavedCorporationGoal>().Find(entry.GoalId)
                ?? throw new InvalidDataException("The corporation project funding record is missing.");
            var goal = row.Snapshot();
            long amount = RewardCents(goal.RewardPerUnitCents, contributor.UnclaimedUnits);
            var wallet = world.Set<PilotWallet>().Find(owner.PilotId) ?? world.Add(new PilotWallet { PilotId = owner.PilotId }).Entity;
            wallet.Cents = checked(wallet.Cents + amount);
            CorporationWalletStore.AddEntry(
                world,
                owner.PilotId,
                CorporationWalletRules.MasterKey,
                now,
                goal.CorporationId,
                amount,
                wallet.Cents,
                WalletEntryType.CorporationProjectPayout,
                row.Id,
                goal.Name
            );
            entry.Write(contributor with { UnclaimedUnits = 0, RedeemedUnits = contributor.RedeemedUnits + contributor.UnclaimedUnits });
            redemptions.Add(new(contributor.GoalId, contributor.UnclaimedUnits));
        }
        if (redemptions.Count > 0)
        {
            world.Commit();
        }
        return redemptions;
    }

    public IReadOnlyList<CorporationGoalChange> DrainNotices(long accountId) =>
        LiveWorld.Find(database.Path)?.CorporationGoalNotices.Drain(accountId) ?? [];

    public void SettleExpired()
    {
        using var world = Economy.Begin(TransactionParticipants.None);
        long now = Now;
        bool changed = UpgradeLegacyCriteria(world);
        foreach (var row in world.Filter<SavedCorporationGoal>(entry => entry.HasDeadline).ToArray())
        {
            var goal = EffectiveState(row.Snapshot(), now);
            if (goal.State != CorporationGoalState.Expired)
            {
                continue;
            }
            row.Write(ReleaseUnallocated(world, row.Id, goal, now));
            Publish(world, goal, new(0, goal.Id, CorporationGoalChangeKind.Expired, now));
            changed = true;
        }
        if (changed)
        {
            world.Commit();
        }
    }

    internal static void Record(WorldAction world, ProjectContribution contribution, long now) =>
        Record(world, contribution, now, requireAllocation: false);

    internal static void RecordDelivery(WorldAction world, ProjectContribution contribution, long now) =>
        Record(world, contribution, now, requireAllocation: true);

    private static void Record(WorldAction world, ProjectContribution contribution, long now, bool requireAllocation)
    {
        if (contribution.Quantity <= 0 || world.Pilots.Find(contribution.CharacterId) is not { AccountId: > 0 } pilot)
        {
            if (requireAllocation)
            {
                throw new InvalidDataException("A corporation member must deliver a positive item quantity.");
            }
            return;
        }
        long key = SavedCorporationGoal.Key(pilot.CorporationId, contribution.Kind);
        decimal remaining = contribution.Quantity;
        var candidates = world.Filter<SavedCorporationGoal>(project => project.ContributionKey == key).ToArray();
        foreach (var row in requireAllocation ? candidates.OrderBy(candidate => candidate.Id).ToArray() : candidates)
        {
            var goal = EffectiveState(row.Snapshot(), now);
            if (
                goal.State != CorporationGoalState.Active
                || goal.Id == contribution.ProjectId
                || goal.Criteria?.Matches(contribution) != true
            )
            {
                continue;
            }
            var entry = world.Set<SavedCorporationGoalContributor>().Find(row.Id, pilot.Id);
            var contributor = entry?.Snapshot() ?? new(goal.Id, pilot.Id, 0, 0, 0, now);
            decimal quantity = requireAllocation
                ? Math.Min(remaining, Math.Min(RemainingContribution(goal, contributor.Progress), goal.ContributionLimit ?? ulong.MaxValue))
                : remaining;
            var (units, fraction) = ContributionUnits(goal, quantity, contributor);
            if (units == 0 && fraction == contributor.FractionalProgress)
            {
                continue;
            }

            if (requireAllocation)
            {
                remaining -= quantity;
            }

            ulong earned = Math.Min(units, goal.UnallocatedRewardUnits);
            entry ??= world.Add(new SavedCorporationGoalContributor { GoalId = row.Id, PilotId = pilot.Id }).Entity;
            entry.Write(
                contributor with
                {
                    Progress = contributor.Progress + units,
                    UnclaimedUnits = contributor.UnclaimedUnits + earned,
                    LastContributionAt = now,
                    FractionalProgress = fraction,
                }
            );
            if (units == 0)
            {
                if (remaining > 0)
                {
                    continue;
                }
                return;
            }
            ulong next = goal.CurrentProgress + units;
            bool completed = next == goal.DesiredProgress;
            row.Write(
                goal with
                {
                    CurrentProgress = next,
                    UnallocatedRewardUnits = goal.UnallocatedRewardUnits - earned,
                    State = completed ? CorporationGoalState.Completed : CorporationGoalState.Active,
                    FinishedAt = completed ? now : null,
                }
            );
            Publish(world, goal, new(0, goal.Id, CorporationGoalChangeKind.Contributed, now, pilot.Id, goal.CurrentProgress, next));
            if (earned > 0)
            {
                Publish(world, goal, new(pilot.Id, goal.Id, CorporationGoalChangeKind.RewardEarned, now, Current: earned));
            }
            if (completed)
            {
                Publish(world, goal, new(0, goal.Id, CorporationGoalChangeKind.Completed, now));
                if (contribution.Kind != ProjectContributionKind.CompleteGoal)
                {
                    ProjectContributions.Record(world, new(ProjectContributionKind.CompleteGoal, pilot.Id, 1, ProjectId: goal.Id), now);
                }
            }
            if (remaining == 0)
            {
                return;
            }
        }
        if (requireAllocation)
        {
            throw new InvalidDataException("No matching corporation project can accept the full delivered quantity at this office.");
        }
    }

    private static ulong RemainingContribution(CorporationGoal goal, ulong contributed)
    {
        ulong limit = goal.ParticipationLimit ?? ulong.MaxValue;
        ulong personalRemaining = limit > contributed ? limit - contributed : 0;
        return Math.Min(goal.DesiredProgress - goal.CurrentProgress, personalRemaining);
    }

    private static (ulong Units, decimal Fraction) ContributionUnits(
        CorporationGoal goal,
        decimal quantity,
        CorporationGoalContributor contributor
    )
    {
        if (goal.Multiplier is double multiplier)
        {
            quantity *= (decimal)multiplier;
        }
        decimal eligible = Math.Min(quantity, goal.ContributionLimit ?? ulong.MaxValue) + contributor.FractionalProgress;
        eligible = Math.Min(eligible, RemainingContribution(goal, contributor.Progress));
        ulong units = (ulong)eligible;
        return (units, eligible - units);
    }

    private static IEnumerable<SavedCorporationGoalContributor> MyRows(WorldAction world, long pilotId) =>
        world.Filter<SavedCorporationGoalContributor>(entry => entry.PilotId == pilotId).AsEnumerable();

    private static long RewardCents(long perUnit, ulong units) => checked(perUnit * (long)units);

    private static CorporationGoal ReleaseUnallocated(WorldAction world, long rowId, CorporationGoal goal, long now)
    {
        if (goal.UnallocatedRewardUnits == 0)
        {
            return goal;
        }
        CorporationWalletStore.Pay(
            world,
            goal.CorporationId,
            goal.CreatorId,
            rowId,
            WalletEntryType.CorporationProjectPayout,
            RewardCents(goal.RewardPerUnitCents, goal.UnallocatedRewardUnits),
            now,
            goal.State == CorporationGoalState.Expired ? goal.RewardWallet : CorporationWalletRules.MasterKey
        );
        return goal with { UnallocatedRewardUnits = 0 };
    }

    private static void Publish(WorldAction world, CorporationGoal goal, CorporationGoalChange change)
    {
        if (LiveWorld.Find(world.WorldPath)?.CorporationGoalNotices is not { } notices)
        {
            return;
        }
        var audience =
            change.PilotId > 0
                ? world.Pilots.Find(change.PilotId) is { AccountId: > 0 } pilot
                    ? [(pilot.AccountId, pilot.Id)]
                    : []
                : world
                    .Filter<Pilot>(member => member.CorporationId == goal.CorporationId && member.AccountId > 0)
                    .Select(member => new { member.AccountId, member.Id })
                    .AsEnumerable()
                    .Select(member => (member.AccountId, member.Id))
                    .ToArray();
        world.AfterCommit(() => notices.Publish(audience, change, static (value, pilot) => value with { PilotId = pilot }));
    }
}

internal static partial class ProjectContributions
{
    static partial void RecordCorporationGoals(WorldAction world, ProjectContribution contribution, long now) =>
        CorporationGoalStore.Record(world, contribution, now);
}
