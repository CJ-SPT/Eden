using Eden.Gameplay.Market;

namespace Eden.Gameplay.Capsuleers;

public sealed record CapsuleerCareerRoutinePolicy
{
    public static CapsuleerCareerRoutinePolicy Default { get; } = new();

    public bool TrainCareerSkills { get; init; } = true;
    public bool AdvanceCareerHulls { get; init; } = true;
    public bool RecoverAtTradeHubs { get; init; } = true;
    public bool PreferHuntingOverNewIndustry { get; init; }
    public int FoundationSkillLevel { get; init; } = 4;
    public int SkillbookBudgetPercent { get; init; } = 25;
    public int PersonalSpendingReserveIsk { get; init; }
    public int EarnedPvpBudgetPercent { get; init; } = 100;
    public int PvpFitReviewSeconds { get; init; } = 300;
    public int PvpSupplierReviewSeconds { get; init; } = 300;
    public int PvpShoppingMaximumJumps { get; init; } = TrafficJourneyRules.MaximumJumps;
    public int HuntingReserveKits { get; init; } = CapsuleerWorkRules.MinimumHuntingReplacements;
    public int HuntReserveBudgetPercent { get; init; } = 25;
    public int EarnedHuntRetrySeconds { get; init; } = 300;
    public int RegionalReplacementMaximumJumps { get; init; } = 4;
    public int ReplacementBidWindowSeconds { get; init; } = 1800;
    public int ReplacementOrderDays { get; init; } = CapsuleerReplacementRules.OrderDays;
    public int ReplacementStockRetrySeconds { get; init; } = CapsuleerReplacementRules.StockRetrySeconds;
    public int ReplacementPriceLimitPercent { get; init; } = 200;

    public long PersonalBudget(long balanceCents, int percent = 100, long minimumCents = 0)
    {
        long retained = Math.Max(minimumCents, PersonalSpendingReserveIsk * (long)MarketDefinitions.CentsPerIsk);
        return balanceCents <= retained ? 0 : (long)((balanceCents - retained) * (decimal)percent / 100m);
    }

    public void Validate()
    {
        if (
            FoundationSkillLevel is < 0 or > 5
            || SkillbookBudgetPercent is < 0 or > 100
            || PersonalSpendingReserveIsk is < 0 or > 1_000_000_000
            || EarnedPvpBudgetPercent is < 0 or > 100
            || HuntReserveBudgetPercent is < 0 or > 100
            || HuntingReserveKits is < 0 or > 10
        )
        {
            throw new InvalidDataException(
                "Career skill levels, wallet reserves, spending percentages or replacement kits are out of range."
            );
        }
        if (
            PvpFitReviewSeconds is < 1 or > 3_600
            || PvpSupplierReviewSeconds is < 1 or > 3_600
            || EarnedHuntRetrySeconds is < 1 or > 3_600
            || PvpShoppingMaximumJumps is < 0 or > TrafficJourneyRules.MaximumJumps
            || RegionalReplacementMaximumJumps is < 0 or > TrafficJourneyRules.MaximumJumps
        )
        {
            throw new InvalidDataException("Career review or retry timers and shopping route lengths are out of range.");
        }
        if (
            ReplacementBidWindowSeconds is < 30 or > 86_400
            || ReplacementOrderDays is not (1 or 3 or 7 or 14 or 30 or 90)
            || ReplacementStockRetrySeconds is < 10 or > 7_200
            || ReplacementPriceLimitPercent is < 1 or > 1_000
        )
        {
            throw new InvalidDataException("Replacement bid timing, order duration, stock retry or price limit is out of range.");
        }
    }
}
