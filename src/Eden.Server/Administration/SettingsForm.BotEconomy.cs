using Eden.Gameplay.Capsuleers;

namespace Eden.Server.Administration;

public sealed partial class SettingsForm
{
    internal CapsuleerIndustryRoutinePolicy IndustryRoutine { get; set; } = new();

    public bool BotIndustryDemandManufacturing
    {
        get => IndustryRoutine.DemandManufacturing;
        set => IndustryRoutine = IndustryRoutine with { DemandManufacturing = value };
    }

    public bool BotIndustryAmmunitionProduction
    {
        get => IndustryRoutine.AmmunitionProduction;
        set => IndustryRoutine = IndustryRoutine with { AmmunitionProduction = value };
    }

    public bool BotIndustryInvention
    {
        get => IndustryRoutine.Invention;
        set => IndustryRoutine = IndustryRoutine with { Invention = value };
    }

    public bool BotIndustryReprocessing
    {
        get => IndustryRoutine.Reprocessing;
        set => IndustryRoutine = IndustryRoutine with { Reprocessing = value };
    }

    public bool BotIndustryPlanetaryProduction
    {
        get => IndustryRoutine.PlanetaryProduction;
        set => IndustryRoutine = IndustryRoutine with { PlanetaryProduction = value };
    }

    public bool BotIndustryMoonRefineries
    {
        get => IndustryRoutine.MoonRefineries;
        set => IndustryRoutine = IndustryRoutine with { MoonRefineries = value };
    }

    public bool BotIndustryMoonReactions
    {
        get => IndustryRoutine.MoonReactions;
        set => IndustryRoutine = IndustryRoutine with { MoonReactions = value };
    }

    public int BotIndustryMaximumProductionRuns
    {
        get => IndustryRoutine.MaximumProductionRuns;
        set => IndustryRoutine = IndustryRoutine with { MaximumProductionRuns = value };
    }

    public int BotIndustryAmmunitionProductionRuns
    {
        get => IndustryRoutine.AmmunitionProductionRuns;
        set => IndustryRoutine = IndustryRoutine with { AmmunitionProductionRuns = value };
    }

    public int BotIndustryPlanetaryRetrySeconds
    {
        get => IndustryRoutine.PlanetaryRetrySeconds;
        set => IndustryRoutine = IndustryRoutine with { PlanetaryRetrySeconds = value };
    }

    public bool BotIndustryAmmunitionSupply
    {
        get => IndustryRoutine.AmmunitionSupply;
        set => IndustryRoutine = IndustryRoutine with { AmmunitionSupply = value };
    }

    public bool BotIndustryFactoryMaterialSupply
    {
        get => IndustryRoutine.FactoryMaterialSupply;
        set => IndustryRoutine = IndustryRoutine with { FactoryMaterialSupply = value };
    }

    public bool BotIndustryResearchAgents
    {
        get => IndustryRoutine.ResearchAgents;
        set => IndustryRoutine = IndustryRoutine with { ResearchAgents = value };
    }

    public bool BotIndustryRegionalProcurement
    {
        get => IndustryRoutine.RegionalProcurement;
        set => IndustryRoutine = IndustryRoutine with { RegionalProcurement = value };
    }

    public int BotIndustryAmmunitionSupplierJumps
    {
        get => IndustryRoutine.AmmunitionSupplierJumps;
        set => IndustryRoutine = IndustryRoutine with { AmmunitionSupplierJumps = value };
    }

    public int BotIndustryAmmunitionDepotReorderQuantity
    {
        get => IndustryRoutine.AmmunitionDepotReorderQuantity;
        set => IndustryRoutine = IndustryRoutine with { AmmunitionDepotReorderQuantity = value };
    }

    public int BotIndustryAmmunitionShipmentQuantity
    {
        get => IndustryRoutine.AmmunitionShipmentQuantity;
        set => IndustryRoutine = IndustryRoutine with { AmmunitionShipmentQuantity = value };
    }

    public int BotIndustryFactorySupplyJumps
    {
        get => IndustryRoutine.FactorySupplyJumps;
        set => IndustryRoutine = IndustryRoutine with { FactorySupplyJumps = value };
    }

    public int BotIndustryResearchSupplyJumps
    {
        get => IndustryRoutine.ResearchSupplyJumps;
        set => IndustryRoutine = IndustryRoutine with { ResearchSupplyJumps = value };
    }

    public int BotIndustryPlanetarySupplyJumps
    {
        get => IndustryRoutine.PlanetarySupplyJumps;
        set => IndustryRoutine = IndustryRoutine with { PlanetarySupplyJumps = value };
    }

    public int BotIndustryRefinerySupplyJumps
    {
        get => IndustryRoutine.RefinerySupplyJumps;
        set => IndustryRoutine = IndustryRoutine with { RefinerySupplyJumps = value };
    }

    public int BotIndustryRegionalSupplierJumps
    {
        get => IndustryRoutine.RegionalSupplierJumps;
        set => IndustryRoutine = IndustryRoutine with { RegionalSupplierJumps = value };
    }

    public int BotIndustryRegionalBudgetPercent
    {
        get => IndustryRoutine.RegionalBudgetPercent;
        set => IndustryRoutine = IndustryRoutine with { RegionalBudgetPercent = value };
    }

    public int BotIndustryPersonalContributionPercent
    {
        get => IndustryRoutine.PersonalContributionPercent;
        set => IndustryRoutine = IndustryRoutine with { PersonalContributionPercent = value };
    }

    public int BotIndustryRegionalReviewSeconds
    {
        get => IndustryRoutine.RegionalReviewSeconds;
        set => IndustryRoutine = IndustryRoutine with { RegionalReviewSeconds = value };
    }

    public int BotIndustryRegionalBidSeconds
    {
        get => IndustryRoutine.RegionalBidSeconds;
        set => IndustryRoutine = IndustryRoutine with { RegionalBidSeconds = value };
    }

    internal CapsuleerCareerRoutinePolicy CareerRoutine { get; set; } = new();

    public bool BotCareerPreferHuntingOverNewIndustry
    {
        get => CareerRoutine.PreferHuntingOverNewIndustry;
        set => CareerRoutine = CareerRoutine with { PreferHuntingOverNewIndustry = value };
    }

    public bool BotCareerTrainCareerSkills
    {
        get => CareerRoutine.TrainCareerSkills;
        set => CareerRoutine = CareerRoutine with { TrainCareerSkills = value };
    }

    public bool BotCareerAdvanceCareerHulls
    {
        get => CareerRoutine.AdvanceCareerHulls;
        set => CareerRoutine = CareerRoutine with { AdvanceCareerHulls = value };
    }

    public bool BotCareerRecoverAtTradeHubs
    {
        get => CareerRoutine.RecoverAtTradeHubs;
        set => CareerRoutine = CareerRoutine with { RecoverAtTradeHubs = value };
    }

    public int BotCareerFoundationSkillLevel
    {
        get => CareerRoutine.FoundationSkillLevel;
        set => CareerRoutine = CareerRoutine with { FoundationSkillLevel = value };
    }

    public int BotCareerSkillbookBudgetPercent
    {
        get => CareerRoutine.SkillbookBudgetPercent;
        set => CareerRoutine = CareerRoutine with { SkillbookBudgetPercent = value };
    }

    public int BotCareerPersonalSpendingReserveIsk
    {
        get => CareerRoutine.PersonalSpendingReserveIsk;
        set => CareerRoutine = CareerRoutine with { PersonalSpendingReserveIsk = value };
    }

    public int BotCareerEarnedPvpBudgetPercent
    {
        get => CareerRoutine.EarnedPvpBudgetPercent;
        set => CareerRoutine = CareerRoutine with { EarnedPvpBudgetPercent = value };
    }

    public int BotCareerPvpFitReviewSeconds
    {
        get => CareerRoutine.PvpFitReviewSeconds;
        set => CareerRoutine = CareerRoutine with { PvpFitReviewSeconds = value };
    }

    public int BotCareerPvpSupplierReviewSeconds
    {
        get => CareerRoutine.PvpSupplierReviewSeconds;
        set => CareerRoutine = CareerRoutine with { PvpSupplierReviewSeconds = value };
    }

    public int BotCareerPvpShoppingMaximumJumps
    {
        get => CareerRoutine.PvpShoppingMaximumJumps;
        set => CareerRoutine = CareerRoutine with { PvpShoppingMaximumJumps = value };
    }

    public int BotCareerHuntingReserveKits
    {
        get => CareerRoutine.HuntingReserveKits;
        set => CareerRoutine = CareerRoutine with { HuntingReserveKits = value };
    }

    public int BotCareerHuntReserveBudgetPercent
    {
        get => CareerRoutine.HuntReserveBudgetPercent;
        set => CareerRoutine = CareerRoutine with { HuntReserveBudgetPercent = value };
    }

    public int BotCareerEarnedHuntRetrySeconds
    {
        get => CareerRoutine.EarnedHuntRetrySeconds;
        set => CareerRoutine = CareerRoutine with { EarnedHuntRetrySeconds = value };
    }

    public int BotCareerRegionalReplacementMaximumJumps
    {
        get => CareerRoutine.RegionalReplacementMaximumJumps;
        set => CareerRoutine = CareerRoutine with { RegionalReplacementMaximumJumps = value };
    }

    public int BotCareerReplacementBidWindowSeconds
    {
        get => CareerRoutine.ReplacementBidWindowSeconds;
        set => CareerRoutine = CareerRoutine with { ReplacementBidWindowSeconds = value };
    }

    public int BotCareerReplacementStockRetrySeconds
    {
        get => CareerRoutine.ReplacementStockRetrySeconds;
        set => CareerRoutine = CareerRoutine with { ReplacementStockRetrySeconds = value };
    }

    public int BotCareerReplacementPriceLimitPercent
    {
        get => CareerRoutine.ReplacementPriceLimitPercent;
        set => CareerRoutine = CareerRoutine with { ReplacementPriceLimitPercent = value };
    }

    public int BotCareerReplacementOrderDays
    {
        get => CareerRoutine.ReplacementOrderDays;
        set => CareerRoutine = CareerRoutine with { ReplacementOrderDays = value };
    }

    internal CapsuleerOrganizationPolicy OrganizationRoutine { get; set; } = new();

    public int BotOrganizationCorporationFoundingRoster
    {
        get => OrganizationRoutine.CorporationFoundingRoster;
        set => OrganizationRoutine = OrganizationRoutine with { CorporationFoundingRoster = value };
    }

    public int BotOrganizationCorporationAdvertisementTarget
    {
        get => OrganizationRoutine.CorporationAdvertisementTarget;
        set => OrganizationRoutine = OrganizationRoutine with { CorporationAdvertisementTarget = value };
    }

    public int BotOrganizationCorporationBountyTaxPercent
    {
        get => OrganizationRoutine.CorporationBountyTaxPercent;
        set => OrganizationRoutine = OrganizationRoutine with { CorporationBountyTaxPercent = value };
    }

    public int BotOrganizationMiningRecruitmentTarget
    {
        get => OrganizationRoutine.MiningRecruitmentTarget;
        set => OrganizationRoutine = OrganizationRoutine with { MiningRecruitmentTarget = value };
    }

    public int BotOrganizationHaulingRecruitmentTarget
    {
        get => OrganizationRoutine.HaulingRecruitmentTarget;
        set => OrganizationRoutine = OrganizationRoutine with { HaulingRecruitmentTarget = value };
    }

    public int BotOrganizationCombatRecruitmentTarget
    {
        get => OrganizationRoutine.CombatRecruitmentTarget;
        set => OrganizationRoutine = OrganizationRoutine with { CombatRecruitmentTarget = value };
    }

    public int BotOrganizationRecruitmentJumps
    {
        get => OrganizationRoutine.RecruitmentJumps;
        set => OrganizationRoutine = OrganizationRoutine with { RecruitmentJumps = value };
    }

    public int BotOrganizationRelocationJumps
    {
        get => OrganizationRoutine.RelocationJumps;
        set => OrganizationRoutine = OrganizationRoutine with { RelocationJumps = value };
    }

    public int BotOrganizationRecruitmentReviewMinutes
    {
        get => OrganizationRoutine.RecruitmentReviewMinutes;
        set => OrganizationRoutine = OrganizationRoutine with { RecruitmentReviewMinutes = value };
    }

    public int BotOrganizationRecruitmentOfferMinutes
    {
        get => OrganizationRoutine.RecruitmentOfferMinutes;
        set => OrganizationRoutine = OrganizationRoutine with { RecruitmentOfferMinutes = value };
    }

    public int BotOrganizationRecruitmentApplicationMinutes
    {
        get => OrganizationRoutine.RecruitmentApplicationMinutes;
        set => OrganizationRoutine = OrganizationRoutine with { RecruitmentApplicationMinutes = value };
    }

    public int BotOrganizationRecruitmentAdvertDays
    {
        get => OrganizationRoutine.RecruitmentAdvertDays;
        set => OrganizationRoutine = OrganizationRoutine with { RecruitmentAdvertDays = value };
    }

    public int BotOrganizationMinimumTenureHours
    {
        get => OrganizationRoutine.MinimumTenureHours;
        set => OrganizationRoutine = OrganizationRoutine with { MinimumTenureHours = value };
    }

    public int BotOrganizationSustainedInterestMinutes
    {
        get => OrganizationRoutine.SustainedInterestMinutes;
        set => OrganizationRoutine = OrganizationRoutine with { SustainedInterestMinutes = value };
    }

    public int BotOrganizationMinimumSwitchImprovement
    {
        get => OrganizationRoutine.MinimumSwitchImprovement;
        set => OrganizationRoutine = OrganizationRoutine with { MinimumSwitchImprovement = value };
    }

    public int BotOrganizationAllianceMinimumActiveMembers
    {
        get => OrganizationRoutine.AllianceMinimumActiveMembers;
        set => OrganizationRoutine = OrganizationRoutine with { AllianceMinimumActiveMembers = value };
    }

    public int BotOrganizationAllianceTargetCorporations
    {
        get => OrganizationRoutine.AllianceTargetCorporations;
        set => OrganizationRoutine = OrganizationRoutine with { AllianceTargetCorporations = value };
    }

    public int BotOrganizationAlliancePartnerJumps
    {
        get => OrganizationRoutine.AlliancePartnerJumps;
        set => OrganizationRoutine = OrganizationRoutine with { AlliancePartnerJumps = value };
    }

    public int BotOrganizationAllianceReviewSeconds
    {
        get => OrganizationRoutine.AllianceReviewSeconds;
        set => OrganizationRoutine = OrganizationRoutine with { AllianceReviewSeconds = value };
    }

    public bool BotOrganizationSovereigntyDefense
    {
        get => OrganizationRoutine.SovereigntyDefense;
        set => OrganizationRoutine = OrganizationRoutine with { SovereigntyDefense = value };
    }

    public bool BotOrganizationSovereigntyUpkeep
    {
        get => OrganizationRoutine.SovereigntyUpkeep;
        set => OrganizationRoutine = OrganizationRoutine with { SovereigntyUpkeep = value };
    }

    public int BotOrganizationSovereigntyMinimumCorporations
    {
        get => OrganizationRoutine.SovereigntyMinimumCorporations;
        set => OrganizationRoutine = OrganizationRoutine with { SovereigntyMinimumCorporations = value };
    }

    public int BotOrganizationSovereigntyClaimMaximumJumps
    {
        get => OrganizationRoutine.SovereigntyClaimMaximumJumps;
        set => OrganizationRoutine = OrganizationRoutine with { SovereigntyClaimMaximumJumps = value };
    }

    public int BotOrganizationSovereigntyDefenseMaximumJumps
    {
        get => OrganizationRoutine.SovereigntyDefenseMaximumJumps;
        set => OrganizationRoutine = OrganizationRoutine with { SovereigntyDefenseMaximumJumps = value };
    }

    public int BotOrganizationSovereigntySupplyMaximumJumps
    {
        get => OrganizationRoutine.SovereigntySupplyMaximumJumps;
        set => OrganizationRoutine = OrganizationRoutine with { SovereigntySupplyMaximumJumps = value };
    }

    public int BotOrganizationSovereigntyHubBidDays
    {
        get => OrganizationRoutine.SovereigntyHubBidDays;
        set => OrganizationRoutine = OrganizationRoutine with { SovereigntyHubBidDays = value };
    }
}
