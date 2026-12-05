using System.Collections.Immutable;
using System.ComponentModel.DataAnnotations;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Market;
using Eden.Gameplay.Skills;

namespace Eden.Server.Administration;

public sealed partial class SettingsForm
{
    public bool ServiceCosts { get; set; }
    public bool StandardMarket { get; set; }
    private bool _customMarketPreset;
    public MarketPreset MarketPreset
    {
        get =>
            _customMarketPreset ? MarketPreset.Custom
            : StandardMarket && !ProgressiveMarkets && !TestingMarket && !RegionalHubSupply && !BeginnerMarketSupply ? MarketPreset.Standard
            : !StandardMarket && ProgressiveMarkets && !TestingMarket && RegionalHubSupply && BeginnerMarketSupply
                ? MarketPreset.Progressive
            : !StandardMarket && !ProgressiveMarkets && TestingMarket && !RegionalHubSupply && !BeginnerMarketSupply ? MarketPreset.Testing
            : !StandardMarket && !ProgressiveMarkets && !TestingMarket && !RegionalHubSupply && !BeginnerMarketSupply ? MarketPreset.NpcOnly
            : MarketPreset.Custom;
        set
        {
            _customMarketPreset = value == MarketPreset.Custom;
            if (_customMarketPreset)
            {
                return;
            }
            StandardMarket = value == MarketPreset.Standard;
            ProgressiveMarkets = value == MarketPreset.Progressive;
            TestingMarket = value == MarketPreset.Testing;
            RegionalHubSupply = value == MarketPreset.Progressive;
            BeginnerMarketSupply = value == MarketPreset.Progressive;
        }
    }
    public bool ProgressiveMarkets { get; set; }
    public bool EmpireLpDatacores { get; set; }
    public bool SimulatedMarketHistory { get; set; }
    public bool RegionalHubSupply { get; set; }
    public bool BeginnerMarketSupply { get; set; }

    [Range(typeof(decimal), "0", "1", ParseLimitsInInvariantCulture = true)]
    public decimal ManufacturingIndex { get; set; }
    public bool TestingMarket { get; set; }
    public bool TestingGrants { get; set; }

    [Range(1, NpcSupplyRules.MaximumStock)]
    public int InstitutionalStock { get; set; }

    [Range(1, 1_000_000_000)]
    public int TestingStock { get; set; }
    public decimal TestingPriceIsk { get; set; }
    public decimal GrantIsk { get; set; }
    public bool RenewBelts { get; set; }

    [Range(0, 23)]
    public int RenewalHourUtc { get; set; }
    public bool Pirates { get; set; }
    public bool Guards { get; set; }
    public bool Convoys { get; set; }
    public bool Mining { get; set; }
    public bool MajorThreatAnomalies { get; set; }
    public bool AlwaysResolvedSignatures { get; set; }
    public bool StartingSkills { get; set; }
    public bool StartingEquipment { get; set; }
    public bool FreightVariedHulls { get; set; }
    public long FreightOrdinaryMinimumIsk { get; set; }
    public long FreightOrdinaryMaximumIsk { get; set; }
    public long FreightCourierMinimumIsk { get; set; }
    public long FreightCourierMaximumIsk { get; set; }
    public int FreightCourierPercent { get; set; }
    public int FreightEmptyReturnPercent { get; set; }
    public int FreightWreckSurvivalPercent { get; set; }
    public string FreightCargoTypeIds { get; set; } = "";

    public bool SituationalAwareness { get; set; }
    public bool BeltRatting { get; set; }
    public int RatDamageReductionPercent { get; set; }
    public bool AnomalyRatting { get; set; }
    public bool BotExploration { get; set; }
    public bool BotWreckSalvage { get; set; }

    [Range(0, CapsuleerPopulationRules.MaximumActivePilotCap)]
    [Display(Name = "Active bot cap")]
    public int ActivePilotCap { get; set; }
    public bool RunBotsWithoutPlayers { get; set; }
    public bool PrepareUnvisitedSystems { get; set; }

    public bool TradeGoodsFreight { get; set; }
    public CapsuleerRegionAccess DefaultRegionAccess { get; set; }
    public ImmutableSortedDictionary<int, CapsuleerRegionAccess> RegionAccess { get; set; } =
        ImmutableSortedDictionary<int, CapsuleerRegionAccess>.Empty;
    public ImmutableSortedDictionary<int, CapsuleerRegionAccess> SystemAccess { get; set; } =
        ImmutableSortedDictionary<int, CapsuleerRegionAccess>.Empty;
    public ImmutableSortedDictionary<int, CapsuleerRosterOverride> RegionRosterOverrides { get; set; } =
        ImmutableSortedDictionary<int, CapsuleerRosterOverride>.Empty;
    public ImmutableSortedDictionary<int, CapsuleerRosterOverride> SystemRosterOverrides { get; set; } =
        ImmutableSortedDictionary<int, CapsuleerRosterOverride>.Empty;
    public bool AutomaticRecruitment { get; set; }
    public bool AutomaticAlliances { get; set; }
    public bool NewSovereigntyClaims { get; set; }

    public bool EarnedPvpShips { get; set; }
    public bool FundBotRefits { get; set; }
    public bool RoamingPvp { get; set; }
    public bool NullsecExpeditions { get; set; }
    public bool MilitiaPatrols { get; set; }
    public bool RoamingGangs { get; set; }
    public int RoamingGangSize { get; set; }
    public bool RegionalConflicts { get; set; }
    public int RegionalOperationsPerGroup { get; set; }
    public int RoamPercent { get; set; }
    public int GeneratedCombatPercent { get; set; }

    public bool GateCamps { get; set; }
    public bool LowsecGateCamps { get; set; }
    public bool CampBubbles { get; set; }
    public int CampPercent { get; set; }
    public int CampSeconds { get; set; }

    public int InterdictorPercent { get; set; }

    public bool GlobalProvisioning { get; set; }
    public bool SimulatedPilots { get; set; }
    public bool SimulatedMiners { get; set; }

    [Range(typeof(decimal), "0", "10", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Station traffic density")]
    public decimal TrafficMultiplier { get; set; }

    [Range(0, 16)]
    [Display(Name = "Visitors per watched gate")]
    public int GateVisitors { get; set; }

    [Range(1, 300)]
    public int CheckpointSeconds { get; set; }

    public bool? DiskBackedWorld { get; set; }

    [Range(100, 60_000)]
    public int MarketPollMilliseconds { get; set; }

    [Range(1, 3600)]
    public int ResourceCheckSeconds { get; set; }

    [Range(0, (int)NavigationState.MaximumWarpRange)]
    [Display(Name = "Autopilot gate landing distance (metres)")]
    public int AutopilotGateLandingMeters { get; set; } = NavigationDefinitions.AutopilotLandingMeters;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Warp speed")]
    public decimal WarpSpeedMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Align speed")]
    public decimal AlignSpeedMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Ship CPU output")]
    public decimal ShipCpuMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Ship power grid output")]
    public decimal ShipPowerGridMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Rig calibration")]
    public decimal ShipCalibrationMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Drone bandwidth")]
    public decimal ShipDroneBandwidthMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Ore mining yield")]
    public decimal OreYieldMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Ice harvesting yield")]
    public decimal IceYieldMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Gas harvesting yield")]
    public decimal GasYieldMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "General mining hold capacity")]
    public decimal GeneralMiningHoldMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Ice hold capacity")]
    public decimal IceHoldMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Gas hold capacity")]
    public decimal GasHoldMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "NPC bounty ISK")]
    public decimal BountyMultiplier { get; set; } = 1;

    [Range(0, ActivityRewardTickRules.MaximumIntervalSeconds)]
    [Display(Name = "Bounty tick interval (seconds)")]
    public int BountyTickSeconds { get; set; } = ActivityRewardTickRules.DefaultIntervalSeconds;

    [Range(typeof(decimal), "0", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Mission ISK")]
    public decimal MissionIskMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Mission loyalty points")]
    public decimal MissionLpMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Positive mission standings")]
    public decimal MissionStandingMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Skill training speed")]
    public decimal TrainingSpeedMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "NPC kill skill points")]
    public decimal KillSkillPointMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Mining skill points")]
    public decimal MiningSkillPointMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "NPC kill base SP rate")]
    public decimal KillSkillPointPercent { get; set; } = NpcSkillPointRewards.DefaultPercent;

    [Range(typeof(decimal), "0.01", "1000000000", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Mining reference ISK per SP")]
    public decimal MiningIskPerSkillPoint { get; set; } = ActivitySkillPointRewards.IskPerSkillPoint;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Manufacturing speed")]
    public decimal ManufacturingSpeed { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Research speed")]
    public decimal ResearchSpeed { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Copying speed")]
    public decimal CopyingSpeed { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Invention speed")]
    public decimal InventionSpeed { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Reprocessing efficiency")]
    public decimal ReprocessingEfficiency { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    public decimal StructureAnchoringSpeed { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    public decimal StructureOnliningSpeed { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    public decimal StructureUnanchoringSpeed { get; set; } = 1;

    [Range(0, int.MaxValue)]
    [Display(Name = "Minimum corporation age for anchoring (days)")]
    public int StructureMinimumCorporationAgeDays { get; set; } = 7;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Extraction yield")]
    public decimal PlanetaryExtractionYieldMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Factory output")]
    public decimal PlanetaryFactoryOutputMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Planetary storage capacity")]
    public decimal PlanetaryStorageCapacityMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Factory speed")]
    public decimal PlanetaryFactorySpeedMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Command center CPU")]
    public decimal PlanetaryCpuMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0.1", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Command center powergrid")]
    public decimal PlanetaryPowergridMultiplier { get; set; } = 1;

    [Range(typeof(decimal), "0", "100", ParseLimitsInInvariantCulture = true)]
    [Display(Name = "Interbus customs tax (%)")]
    public decimal PlanetaryCustomsTaxPercent { get; set; } = 17;

    [Range(0, Eden.Gameplay.Planetary.PlanetaryRules.MaximumConfiguredPlanets)]
    [Display(Name = "Maximum planets (0 = skill-based)")]
    public int PlanetaryMaximumPlanets { get; set; }

    internal static SettingsForm From(WorldSettings settings) =>
        new()
        {
            OreYieldMultiplier = settings.Resources.OreYieldMultiplier,
            IceYieldMultiplier = settings.Resources.IceYieldMultiplier,
            GasYieldMultiplier = settings.Resources.GasYieldMultiplier,
            GeneralMiningHoldMultiplier = settings.MiningHolds.GeneralMultiplier,
            IceHoldMultiplier = settings.MiningHolds.IceMultiplier,
            GasHoldMultiplier = settings.MiningHolds.GasMultiplier,
            ShipCpuMultiplier = settings.ShipFitting.CpuMultiplier,
            ShipPowerGridMultiplier = settings.ShipFitting.PowerGridMultiplier,
            ShipCalibrationMultiplier = settings.ShipFitting.CalibrationMultiplier,
            ShipDroneBandwidthMultiplier = settings.ShipFitting.DroneBandwidthMultiplier,
            BountyMultiplier = settings.Rewards.BountyMultiplier,
            BountyTickSeconds = settings.Rewards.BountyTickSeconds,
            MissionIskMultiplier = settings.Rewards.MissionIskMultiplier,
            MissionLpMultiplier = settings.Rewards.MissionLpMultiplier,
            MissionStandingMultiplier = settings.Rewards.MissionStandingMultiplier,
            TrainingSpeedMultiplier = settings.Progression.TrainingSpeedMultiplier,
            KillSkillPointMultiplier = settings.Progression.KillSkillPointMultiplier,
            MiningSkillPointMultiplier = settings.Progression.MiningSkillPointMultiplier,
            KillSkillPointPercent = settings.Progression.KillSkillPointPercent,
            MiningIskPerSkillPoint = settings.Progression.MiningIskPerSkillPoint,
            ManufacturingSpeed = settings.Industry.ManufacturingSpeed,
            ResearchSpeed = settings.Industry.ResearchSpeed,
            CopyingSpeed = settings.Industry.CopyingSpeed,
            InventionSpeed = settings.Industry.InventionSpeed,
            ReprocessingEfficiency = settings.Industry.ReprocessingEfficiency,
            PlanetaryExtractionYieldMultiplier = settings.PlanetaryIndustry.ExtractionYieldMultiplier,
            PlanetaryFactoryOutputMultiplier = settings.PlanetaryIndustry.FactoryOutputMultiplier,
            PlanetaryStorageCapacityMultiplier = settings.PlanetaryIndustry.StorageCapacityMultiplier,
            PlanetaryFactorySpeedMultiplier = settings.PlanetaryIndustry.FactorySpeedMultiplier,
            PlanetaryCpuMultiplier = settings.PlanetaryIndustry.CpuMultiplier,
            PlanetaryPowergridMultiplier = settings.PlanetaryIndustry.PowergridMultiplier,
            PlanetaryMaximumPlanets = settings.PlanetaryIndustry.MaximumPlanets,
            PlanetaryCustomsTaxPercent = settings.PlanetaryIndustry.CustomsTaxPercent,
            StructureAnchoringSpeed = settings.Structures.AnchoringSpeed,
            StructureOnliningSpeed = settings.Structures.OnliningSpeed,
            StructureUnanchoringSpeed = settings.Structures.UnanchoringSpeed,
            StructureMinimumCorporationAgeDays = settings.Structures.MinimumCorporationAgeDays,
            EmpireLpDatacores = settings.Economy.EmpireLpDatacores,
            SimulatedMarketHistory = settings.Economy.SimulatedMarketHistory,
            RegionalHubSupply = settings.Economy.RegionalHubSupply,
            BeginnerMarketSupply = settings.Economy.BeginnerMarketSupply,
            ServiceCosts = settings.Economy.ChargeServiceCosts,
            StandardMarket = settings.Economy.StandardMarket,
            ProgressiveMarkets = settings.Economy.ProgressiveMarkets ?? !settings.DevelopmentSupply.TestingMarket,
            ManufacturingIndex = settings.Economy.DefaultManufacturingIndex,
            TestingMarket = settings.DevelopmentSupply.TestingMarket,
            TestingGrants = settings.DevelopmentSupply.TestingGrants,
            InstitutionalStock = settings.DevelopmentSupply.InstitutionalStock,
            TestingStock = settings.DevelopmentSupply.TestingStock,
            TestingPriceIsk = settings.DevelopmentSupply.TestingPriceCents / 100m,
            GrantIsk = settings.DevelopmentSupply.GrantCents / 100m,
            RenewBelts = settings.Resources.RenewBelts,
            RenewalHourUtc = settings.Resources.RenewalHourUtc,
            Pirates = settings.NpcPopulation.Pirates,
            Guards = settings.NpcPopulation.Guards,
            Convoys = settings.NpcPopulation.Convoys,
            Mining = settings.NpcPopulation.Mining,
            MajorThreatAnomalies = settings.NpcPopulation.MajorThreatAnomalies,
            AlwaysResolvedSignatures = settings.Exploration.AlwaysResolvedSignatures,
            StartingSkills = settings.Progression.GrantStartingSkills,
            StartingEquipment = settings.Progression.GrantStartingEquipment,
            GlobalProvisioning = settings.Capsuleers.GlobalProvisioning,
            SimulatedPilots = settings.Capsuleers.Enabled,
            SimulatedMiners = settings.Capsuleers.Miners,
            TrafficMultiplier = settings.Capsuleers.TrafficMultiplier,
            FreightVariedHulls = settings.Capsuleers.Freight.VariedHulls,
            FreightOrdinaryMinimumIsk = settings.Capsuleers.Freight.OrdinaryMinimumIsk,
            FreightOrdinaryMaximumIsk = settings.Capsuleers.Freight.OrdinaryMaximumIsk,
            FreightCourierMinimumIsk = settings.Capsuleers.Freight.CourierMinimumIsk,
            FreightCourierMaximumIsk = settings.Capsuleers.Freight.CourierMaximumIsk,
            FreightCourierPercent = settings.Capsuleers.Freight.CourierPercent,
            FreightEmptyReturnPercent = settings.Capsuleers.Freight.EmptyReturnPercent,
            FreightWreckSurvivalPercent = settings.Capsuleers.Freight.WreckSurvivalPercent,
            FreightCargoTypeIds = settings.Capsuleers.Freight.CargoTypeIds,
            CivilianTravel = settings.Capsuleers.CivilianTravel,
            MiningRoutine = settings.Capsuleers.MiningRoutine,
            Pve = settings.Capsuleers.Pve,
            Patrol = settings.Capsuleers.Patrol,
            CombatRoutine = settings.Capsuleers.CombatRoutine,
            RegionalRoutine = settings.Capsuleers.RegionalRoutine,
            PreparationRoutine = settings.Capsuleers.PreparationRoutine,
            IndustryRoutine = settings.Capsuleers.IndustryRoutine,
            CareerRoutine = settings.Capsuleers.CareerRoutine,
            OrganizationRoutine = settings.Capsuleers.OrganizationRoutine,
            SituationalAwareness = settings.Capsuleers.SituationalAwareness,
            BeltRatting = settings.Capsuleers.BeltRatting,
            RatDamageReductionPercent = settings.Capsuleers.RatDamageReductionPercent,
            AnomalyRatting = settings.Capsuleers.AnomalyRatting,
            BotExploration = settings.Capsuleers.Exploration,
            BotWreckSalvage = settings.Capsuleers.WreckSalvage,
            ActivePilotCap = settings.Capsuleers.ActivePilotCap,
            RunBotsWithoutPlayers = settings.Capsuleers.RunWithoutPlayers,
            PrepareUnvisitedSystems = settings.Capsuleers.PrepareUnvisitedSystems,
            TradeGoodsFreight = settings.Capsuleers.TradeGoodsFreight,
            DefaultRegionAccess = settings.Capsuleers.DefaultRegionAccess,
            RegionAccess = settings.Capsuleers.RegionAccess,
            SystemAccess = settings.Capsuleers.SystemAccess,
            RegionRosterOverrides = settings.Capsuleers.RegionRosterOverrides,
            SystemRosterOverrides = settings.Capsuleers.SystemRosterOverrides,
            AutomaticRecruitment = settings.Capsuleers.AutomaticRecruitment,
            AutomaticAlliances = settings.Capsuleers.AutomaticAlliances,
            NewSovereigntyClaims = settings.Capsuleers.NewSovereigntyClaims,
            EarnedPvpShips = settings.Capsuleers.EarnedPvpShips,
            FundBotRefits = settings.Capsuleers.FundRefits,
            RoamingPvp = settings.Capsuleers.RoamingPvp,
            NullsecExpeditions = settings.Capsuleers.NullsecExpeditions,
            MilitiaPatrols = settings.Capsuleers.MilitiaPatrols,
            RoamingGangs = settings.Capsuleers.RoamingGangs,
            RoamingGangSize = settings.Capsuleers.RoamingGangSize,
            RegionalConflicts = settings.Capsuleers.RegionalConflicts,
            RegionalOperationsPerGroup = settings.Capsuleers.RegionalOperationsPerGroup,
            RoamPercent = settings.Capsuleers.RoamPercent,
            GeneratedCombatPercent = settings.Capsuleers.GeneratedCombatPercent,
            GateCamps = settings.Capsuleers.GateCamps,
            LowsecGateCamps = settings.Capsuleers.LowsecGateCamps,
            CampBubbles = settings.Capsuleers.CampBubbles,
            CampPercent = settings.Capsuleers.CampPercent,
            CampSeconds = settings.Capsuleers.CampSeconds,
            InterdictorPercent = settings.Capsuleers.InterdictorPercent,
            GateVisitors = settings.Capsuleers.GateVisitors,
            CheckpointSeconds = settings.Simulation.CheckpointSeconds,
            DiskBackedWorld = settings.Simulation.DiskBackedWorld,
            MarketPollMilliseconds = settings.Simulation.MarketPollMilliseconds,
            ResourceCheckSeconds = settings.Simulation.ResourceCheckSeconds,
            AutopilotGateLandingMeters = settings.Navigation.AutopilotGateLandingMeters,
            WarpSpeedMultiplier = settings.Navigation.WarpSpeedMultiplier,
            AlignSpeedMultiplier = settings.Navigation.AlignSpeedMultiplier,
        };

    internal WorldSettings Build() =>
        new()
        {
            Economy = new(
                ServiceCosts,
                ManufacturingIndex,
                ProgressiveMarkets,
                EmpireLpDatacores,
                SimulatedMarketHistory,
                RegionalHubSupply,
                BeginnerMarketSupply,
                StandardMarket
            ),
            DevelopmentSupply = new(
                TestingMarket,
                TestingGrants,
                InstitutionalStock,
                TestingStock,
                Cents(TestingPriceIsk),
                Cents(GrantIsk)
            ),
            Resources = new(RenewBelts, RenewalHourUtc, OreYieldMultiplier, IceYieldMultiplier, GasYieldMultiplier),
            MiningHolds = new(GeneralMiningHoldMultiplier, IceHoldMultiplier, GasHoldMultiplier),
            ShipFitting = new(ShipCpuMultiplier, ShipPowerGridMultiplier, ShipCalibrationMultiplier, ShipDroneBandwidthMultiplier),
            Rewards = new(BountyMultiplier, MissionIskMultiplier, MissionLpMultiplier, MissionStandingMultiplier, BountyTickSeconds),
            Industry = new(ManufacturingSpeed, ResearchSpeed, CopyingSpeed, InventionSpeed, ReprocessingEfficiency),
            PlanetaryIndustry = new(
                PlanetaryExtractionYieldMultiplier,
                PlanetaryFactoryOutputMultiplier,
                PlanetaryCpuMultiplier,
                PlanetaryPowergridMultiplier,
                PlanetaryMaximumPlanets,
                PlanetaryStorageCapacityMultiplier,
                PlanetaryFactorySpeedMultiplier,
                PlanetaryCustomsTaxPercent
            ),
            Structures = new(
                StructureAnchoringSpeed,
                StructureOnliningSpeed,
                StructureUnanchoringSpeed,
                StructureMinimumCorporationAgeDays
            ),
            NpcPopulation = new(Pirates, Guards, Convoys, Mining, MajorThreatAnomalies),
            Progression = new(
                StartingSkills,
                KillSkillPointMultiplier,
                MiningSkillPointMultiplier,
                KillSkillPointPercent,
                MiningIskPerSkillPoint,
                StartingEquipment,
                TrainingSpeedMultiplier
            ),
            Capsuleers = new(GlobalProvisioning, SimulatedPilots, SimulatedMiners, TrafficMultiplier, GateVisitors)
            {
                SituationalAwareness = SituationalAwareness,
                BeltRatting = BeltRatting,
                RatDamageReductionPercent = RatDamageReductionPercent,
                AnomalyRatting = AnomalyRatting,
                Exploration = BotExploration,
                WreckSalvage = BotWreckSalvage,
                ActivePilotCap = ActivePilotCap,
                RunWithoutPlayers = RunBotsWithoutPlayers,
                PrepareUnvisitedSystems = PrepareUnvisitedSystems,
                TradeGoodsFreight = TradeGoodsFreight,
                DefaultRegionAccess = DefaultRegionAccess,
                RegionAccess = RegionAccess,
                SystemAccess = SystemAccess,
                RegionRosterOverrides = RegionRosterOverrides,
                SystemRosterOverrides = SystemRosterOverrides,
                AutomaticRecruitment = AutomaticRecruitment,
                AutomaticAlliances = AutomaticAlliances,
                NewSovereigntyClaims = NewSovereigntyClaims,
                EarnedPvpShips = EarnedPvpShips,
                FundRefits = FundBotRefits,
                RoamingPvp = RoamingPvp,
                NullsecExpeditions = NullsecExpeditions,
                MilitiaPatrols = MilitiaPatrols,
                RoamingGangs = RoamingGangs,
                RoamingGangSize = RoamingGangSize,
                RegionalConflicts = RegionalConflicts,
                RegionalOperationsPerGroup = RegionalOperationsPerGroup,
                RoamPercent = RoamPercent,
                GeneratedCombatPercent = GeneratedCombatPercent,
                GateCamps = GateCamps,
                LowsecGateCamps = LowsecGateCamps,
                CampBubbles = CampBubbles,
                CampPercent = CampPercent,
                CampSeconds = CampSeconds,
                InterdictorPercent = InterdictorPercent,
                CivilianTravel = CivilianTravel,
                MiningRoutine = MiningRoutine,
                Pve = Pve,
                Patrol = Patrol,
                CombatRoutine = CombatRoutine,
                RegionalRoutine = RegionalRoutine,
                PreparationRoutine = PreparationRoutine,
                IndustryRoutine = IndustryRoutine,
                CareerRoutine = CareerRoutine,
                OrganizationRoutine = OrganizationRoutine,
                Freight = new(
                    FreightVariedHulls,
                    FreightOrdinaryMinimumIsk,
                    FreightOrdinaryMaximumIsk,
                    FreightCourierMinimumIsk,
                    FreightCourierMaximumIsk,
                    FreightCourierPercent,
                    FreightEmptyReturnPercent,
                    FreightWreckSurvivalPercent,
                    FreightCargoTypeIds
                ),
            },
            Simulation = new(CheckpointSeconds, MarketPollMilliseconds, ResourceCheckSeconds) { DiskBackedWorld = DiskBackedWorld },
            Navigation = new(AutopilotGateLandingMeters, WarpSpeedMultiplier, AlignSpeedMultiplier),
            Exploration = new(AlwaysResolvedSignatures),
        };

    private static long Cents(decimal isk)
    {
        decimal cents = isk * MarketDefinitions.CentsPerIsk;
        if (cents != decimal.Truncate(cents) || cents < 0 || cents > long.MaxValue)
        {
            throw new InvalidDataException("ISK amounts require at most two decimal places and a supported positive value.");
        }
        return (long)cents;
    }
}
