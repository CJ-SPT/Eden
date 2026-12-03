using Eden.Gameplay.Market;

namespace Eden.Gameplay.Combat;

public sealed record PlayerBountyOptions(bool Enabled = false);

public enum PlayerBountyOwnerKind
{
    Character,
    Corporation,
    Alliance,
}

public sealed record PlayerBountyOwner(long Id, PlayerBountyOwnerKind Kind, int? CorporationId = null, int? AllianceId = null);

public sealed record PlayerBountyPool(PlayerBountyOwner Owner, long Cents);

public sealed record PlayerBountyPlacement(long Id, PlayerBountyOwner Target, long Cents);

public sealed record PlayerBountyHunter(int Rank, PlayerBountyOwner Owner, long ClaimedCents, int Kills);

public sealed record PlayerBountyRank(int Rank, PlayerBountyPool Pool);

public interface IPlayerBounties
{
    bool Enabled { get; }
    PlayerBountyPool Place(long actorId, long targetId, long cents);
    IReadOnlyList<PlayerBountyPlacement> Placed(long actorId);
    IReadOnlyList<PlayerBountyPool> Read(IReadOnlyCollection<long> targetIds);
    void ClearPoolCache();
    void ReimburseRetiredTargets();
    IReadOnlyList<PlayerBountyPool> Top(PlayerBountyOwnerKind kind, int page);
    IReadOnlyList<PlayerBountyHunter> Hunters(PlayerBountyOwnerKind kind, int page);
    PlayerBountyRank? Search(PlayerBountyOwnerKind kind, long targetId);
}

public static class PlayerBountyRules
{
    public const int PageSize = 10;
    public const int MaximumOwners = 2048;
    public const int MaximumPage = 100_000;

    // CCP's Retribution bounty thresholds and maximum 20% of kill-report loss.
    public static long Minimum(PlayerBountyOwnerKind kind) =>
        kind switch
        {
            PlayerBountyOwnerKind.Character => 100_000L * MarketDefinitions.CentsPerIsk,
            PlayerBountyOwnerKind.Corporation => 20_000_000L * MarketDefinitions.CentsPerIsk,
            PlayerBountyOwnerKind.Alliance => 100_000_000L * MarketDefinitions.CentsPerIsk,
            _ => throw new InvalidDataException("Choose a valid bounty owner."),
        };

    public static long LossCap(decimal lossIsk)
    {
        const decimal centsPerIskOfLoss = MarketDefinitions.CentsPerIsk / 5m;
        return lossIsk >= long.MaxValue / centsPerIskOfLoss ? long.MaxValue : (long)decimal.Floor(Math.Max(0, lossIsk) * centsPerIskOfLoss);
    }
}
