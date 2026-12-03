using System.Collections.Immutable;
using System.Globalization;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Redemption;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Redemption;
using Eden.Gameplay.Skills;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Redemption;

[Injectable]
internal sealed class AccountSeasonalLoginCampaignStore(WorldDatabase database, TimeProvider clock, SeasonalLoginSchedule schedule)
    : IAccountSeasonalLoginCampaign
{
    private const string RewardLabel = "Bonus Skill Point Weekend";
    private static readonly CatalogDefinition<CampaignRewards> s_definition = new("bonus-skill-point-weekend-rewards", LoadRewards);

    private sealed record CampaignReward(int TypeId, int Quantity, int ExpiryDays);

    private sealed record CampaignRewards(ImmutableArray<CampaignReward> Alpha, ImmutableArray<CampaignReward> Omega);

    public SeasonalLoginCampaign? Active(long accountId)
    {
        var now = clock.GetUtcNow();
        if (!TryActivation(now, out int start, out _) || LiveWorld.Find(database.Path) is not { } live)
        {
            return null;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var rewards = catalog.GlobalDefinition(s_definition);
        return live.Economy.Inspect(world => new SeasonalLoginCampaign(
            SeasonalLoginSchedule.CampaignId,
            start + SeasonalLoginSchedule.CampaignDays,
            rewards.Alpha.Length - Claims(world, accountId, start).Length
        ));
    }

    public IReadOnlyList<SeasonalLoginClaim> History(long accountId)
    {
        if (!TryActivation(clock.GetUtcNow(), out int start, out _) || LiveWorld.Find(database.Path) is not { } live)
        {
            return [];
        }
        return live.Economy.Inspect(world =>
            Claims(world, accountId, start).Select(row => new SeasonalLoginClaim(row.Day, row.Grade)).ToArray()
        );
    }

    public bool Claim(long accountId)
    {
        if (!TryActivation(clock.GetUtcNow(), out _, out _) || LiveWorld.Find(database.Path) is not { } live)
        {
            return false;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var rewards = catalog.GlobalDefinition(s_definition);
        using var world = live.Economy.Begin(TransactionParticipants.None);
        var now = clock.GetUtcNow();
        if (!TryActivation(now, out int start, out int today))
        {
            return false;
        }
        var claims = Claims(world, accountId, start);
        if (world.Set<Account>().Find(accountId) is not { } account || claims.LastOrDefault()?.Day > today)
        {
            return false;
        }

        long fileTime = now.UtcDateTime.ToFileTimeUtc();
        var grade = account.GradeAt(fileTime);
        bool awarded = false;
        if (grade == AccountCloneGrade.Omega)
        {
            for (int index = 0; index < claims.Length; index++)
            {
                var claim = claims[index];
                if (claim.Grade == AccountCloneGrade.Alpha)
                {
                    Issue(rewards.Omega[index], index, AccountCloneGrade.Omega);
                    claim.Grade = AccountCloneGrade.Omega;
                    awarded = true;
                }
            }
        }
        if (claims.Length < rewards.Alpha.Length && claims.LastOrDefault()?.Day != today)
        {
            Issue(rewards.Alpha[claims.Length], claims.Length, AccountCloneGrade.Alpha);
            if (grade == AccountCloneGrade.Omega)
            {
                Issue(rewards.Omega[claims.Length], claims.Length, AccountCloneGrade.Omega);
            }
            world.Add(
                new SavedSeasonalLoginClaim
                {
                    AccountId = accountId,
                    CampaignStart = start,
                    Day = today,
                    Grade = grade,
                }
            );
            awarded = true;
        }
        if (awarded)
        {
            world.Commit();
        }
        return awarded;

        void Issue(CampaignReward reward, int slot, AccountCloneGrade track) =>
            AccountRedemptionStore.Grant(
                world,
                catalog,
                new RedeemGrant(
                    accountId,
                    FormattableString.Invariant($"seasonal-login:{SeasonalLoginSchedule.CampaignId}:{start}:{slot}:{(int)track}"),
                    reward.TypeId,
                    reward.Quantity,
                    FormattableString.Invariant($"{RewardLabel} Day {slot + 1} ({track})"),
                    ExpiresAt: now.UtcDateTime.AddDays(reward.ExpiryDays).ToFileTimeUtc()
                ),
                fileTime
            );
    }

    private bool TryActivation(DateTimeOffset now, out int start, out int today)
    {
        today = SeasonalLoginSchedule.RewardDay(now);
        start = schedule.StartsOn is { } startDate ? startDate.DayNumber + 1 : 0;
        return start != 0 && today >= start && today < start + SeasonalLoginSchedule.CampaignDays;
    }

    private static SavedSeasonalLoginClaim[] Claims(WorldAction world, long accountId, int start) =>
        world
            .Filter<SavedSeasonalLoginClaim>(row => row.AccountId == accountId && row.CampaignStart == start)
            .OrderBy(row => row.Day)
            .ToArray();

    private static CampaignRewards LoadRewards(CatalogDbContext catalog, int unused)
    {
        var source = catalog.Read(CatalogData.Client.Seasonalcampaignsloginrewards, (long)SeasonalLoginSchedule.CampaignId);
        if (source is not { AutoClaim: 0, RetroClaim: 1, AlphaRewards: { } alpha, OmegaRewards: { } omega })
        {
            throw new InvalidDataException("Bonus Skill Point Weekend is absent from the mounted catalog.");
        }
        return new(ReadTrack(alpha), ReadTrack(omega));
    }

    private static ImmutableArray<CampaignReward> ReadTrack(
        ImmutableDictionary<string, ClientSeasonalcampaignsloginrewardsAlphaRewardsValue> track
    )
    {
        if (track.Count != SeasonalLoginSchedule.CampaignDays)
        {
            throw new InvalidDataException("Invalid Bonus Skill Point Weekend reward track.");
        }
        var rewards = ImmutableArray.CreateBuilder<CampaignReward>(track.Count);
        for (int slot = 0; slot < track.Count; slot++)
        {
            if (
                track.GetValueOrDefault(slot.ToString(CultureInfo.InvariantCulture))
                    is not { TypeID: > 0 and <= int.MaxValue, Quantity: 1, RedeemedExpiryDays: 30, IsAutoInjectedBoosterOrSkin: null } entry
                || SkillPointRewards.Amount((int)entry.TypeID.Value) == 0
            )
            {
                throw new InvalidDataException("Unsupported Bonus Skill Point Weekend reward.");
            }
            rewards.Add(new((int)entry.TypeID.Value, (int)entry.Quantity.Value, (int)entry.RedeemedExpiryDays.Value));
        }
        return rewards.MoveToImmutable();
    }
}
