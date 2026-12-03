using Eden.Data.World.Characters;
using Eden.Data.World.Redemption;
using Eden.Gameplay.Redemption;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Redemption;

[Injectable]
internal sealed class AccountDailyLoginCampaignStore(WorldDatabase database, TimeProvider clock, DailyLoginSchedule schedule)
    : IAccountDailyLoginCampaign
{
    private const string RewardLabel = "Daily Login Reward";

    public DailyLoginCampaign? Active(long accountId)
    {
        if (!schedule.TryActivate(clock.GetUtcNow(), out int start, out int today) || LiveWorld.Find(database.Path) is not { } live)
        {
            return null;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (catalog.FittingType(DailyLoginSchedule.RewardType) is null)
        {
            return null;
        }
        return live.Economy.Inspect(world =>
            world.Set<Account>().Find(accountId) is not null
                ? State(world.Set<SavedDailyLoginProgress>().Find(accountId, start), start, today)
                : null
        );
    }

    public DailyLoginCampaign? Claim(long accountId)
    {
        if (!schedule.TryActivate(clock.GetUtcNow(), out _, out _) || LiveWorld.Find(database.Path) is not { } live)
        {
            return null;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (catalog.FittingType(DailyLoginSchedule.RewardType) is null)
        {
            return null;
        }
        using var world = live.Economy.Begin(TransactionParticipants.None);
        var now = clock.GetUtcNow();
        if (!schedule.TryActivate(now, out int start, out int today) || world.Set<Account>().Find(accountId) is null)
        {
            return null;
        }
        var row = world.Set<SavedDailyLoginProgress>().Find(accountId, start);
        if (row is { RewardsClaimed: >= DailyLoginSchedule.CampaignDays } || row?.LastClaimDay >= today)
        {
            return null;
        }
        row ??= world.Add(new SavedDailyLoginProgress { AccountId = accountId, StartsOn = start }).Entity;
        int slot = row.RewardsClaimed + 1;
        AccountRedemptionStore.Grant(
            world,
            catalog,
            new(
                accountId,
                FormattableString.Invariant($"daily-login:{DailyLoginSchedule.CampaignId}:{start}:{slot}"),
                DailyLoginSchedule.RewardType,
                DailyLoginSchedule.RewardQuantity,
                RewardLabel
            ),
            now.UtcDateTime.ToFileTimeUtc()
        );
        row.LastClaimDay = today;
        row.RewardsClaimed = slot;
        world.Commit();
        return State(row, start, today);
    }

    private static DailyLoginCampaign State(SavedDailyLoginProgress? row, int start, int today)
    {
        int claimed = row?.RewardsClaimed ?? 0;
        int end = start + DailyLoginSchedule.CampaignDays;
        int next = claimed == DailyLoginSchedule.CampaignDays ? end : Math.Min(end, Math.Max(today, (row?.LastClaimDay ?? 0) + 1));
        return new(claimed, DailyLoginSchedule.TurnoverAt(next));
    }
}
