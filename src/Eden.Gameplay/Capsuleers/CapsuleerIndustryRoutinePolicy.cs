namespace Eden.Gameplay.Capsuleers;

public sealed record CapsuleerIndustryRoutinePolicy
{
    public static CapsuleerIndustryRoutinePolicy Default { get; } = new();

    public bool DemandManufacturing { get; init; } = true;
    public bool AmmunitionProduction { get; init; } = true;
    public bool AmmunitionSupply { get; init; } = true;
    public bool FactoryMaterialSupply { get; init; } = true;
    public bool ResearchAgents { get; init; } = true;
    public bool Invention { get; init; } = true;
    public bool Reprocessing { get; init; } = true;
    public bool PlanetaryProduction { get; init; } = true;
    public bool MoonRefineries { get; init; } = true;
    public bool MoonReactions { get; init; } = true;
    public bool RegionalProcurement { get; init; } = true;
    public int MaximumProductionRuns { get; init; } = CapsuleerIndustryRules.DefaultDemandRuns;
    public int AmmunitionProductionRuns { get; init; } = CapsuleerAmmunitionSupplyRules.ProductionRuns;
    public int AmmunitionSupplierJumps { get; init; } = CapsuleerAmmunitionSupplyRules.MaximumSupplierJumps;
    public int AmmunitionDepotReorderQuantity { get; init; } = CapsuleerAmmunitionSupplyRules.DepotReorderQuantity;
    public int AmmunitionShipmentQuantity { get; init; } = CapsuleerAmmunitionSupplyRules.ShipmentQuantity;
    public int FactorySupplyJumps { get; init; } = CapsuleerIndustryRules.MaximumFactorySupplyJumps;
    public int ResearchSupplyJumps { get; init; } = CapsuleerIndustryRules.MaximumResearchSupplyJumps;
    public int PlanetarySupplyJumps { get; init; } = CapsuleerIndustryRules.MaximumPlanetarySupplyJumps;
    public int RefinerySupplyJumps { get; init; } = CapsuleerIndustryRules.MaximumRefinerySupplyJumps;
    public int RegionalSupplierJumps { get; init; } = CapsuleerRegionalStockRules.MaximumJumps;
    public int RegionalBudgetPercent { get; init; } = 100 / CapsuleerRegionalStockRules.BudgetDivisor;
    public int PersonalContributionPercent { get; init; } = 100 / RattingRules.BudgetDivisor;
    public int RegionalReviewSeconds { get; init; } = (int)CapsuleerRegionalStockRules.ReviewInterval.TotalSeconds;
    public int RegionalBidSeconds { get; init; } = (int)CapsuleerRegionalStockRules.BidWindow.TotalSeconds;
    public int PlanetaryRetrySeconds { get; init; } = 300;

    public void Validate()
    {
        Range(MaximumProductionRuns, 1, 25, "Maximum corporation production runs");
        Range(AmmunitionProductionRuns, 1, 25, "Ammunition production runs");
        Range(AmmunitionSupplierJumps, 0, 12, "Ammunition supplier jump count");
        Range(AmmunitionDepotReorderQuantity, 0, 100_000, "Ammunition depot reorder quantity");
        Range(AmmunitionShipmentQuantity, 1, 10_000, "Ammunition shipment quantity");
        Range(FactorySupplyJumps, 0, 12, "Factory supplier jump count");
        Range(ResearchSupplyJumps, 0, 20, "Research supplier jump count");
        Range(PlanetarySupplyJumps, 0, 20, "Planetary supply jump count");
        Range(RefinerySupplyJumps, 0, 20, "Refinery supply jump count");
        Range(RegionalSupplierJumps, 0, 12, "Regional supplier jump count");
        Range(RegionalBudgetPercent, 0, 100, "Regional supply budget percent");
        Range(PersonalContributionPercent, 0, 100, "Personal corporation contribution percent");
        Range(RegionalReviewSeconds, 30, 86_400, "Regional supplier review in seconds");
        Range(RegionalBidSeconds, 60, 604_800, "Regional bid hold in seconds");
        Range(PlanetaryRetrySeconds, 15, 3600, "Planetary work retry in seconds");
    }

    public long RegionalBudget(long balance) => (long)((decimal)Math.Max(0, balance) * RegionalBudgetPercent / 100);

    public long PersonalBudget(long balance) => (long)((decimal)Math.Max(0, balance) * PersonalContributionPercent / 100);

    private static void Range(int value, int minimum, int maximum, string name)
    {
        if (value < minimum || value > maximum)
        {
            throw new InvalidDataException($"{name} must be between {minimum} and {maximum}.");
        }
    }
}
