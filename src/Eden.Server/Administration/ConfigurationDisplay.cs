using System.Text.Json;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Configuration;

namespace Eden.Server.Administration;

internal sealed record SettingsComparisonRow(string Label, string Original, string Active, string Pending);

internal sealed record RevisionDifference(string Field, string Before, string After);

internal static class ConfigurationDisplay
{
    private static readonly IReadOnlyDictionary<string, string> s_labels = new Dictionary<string, string>
    {
        ["resources.oreYieldMultiplier"] = "Ore mining yield",
        ["resources.iceYieldMultiplier"] = "Ice harvesting yield",
        ["resources.gasYieldMultiplier"] = "Gas harvesting yield",
        ["miningHolds.generalMultiplier"] = "General mining hold capacity",
        ["miningHolds.iceMultiplier"] = "Ice hold capacity",
        ["miningHolds.gasMultiplier"] = "Gas hold capacity",
        ["shipFitting.cpuMultiplier"] = "Ship CPU output",
        ["shipFitting.powerGridMultiplier"] = "Ship power grid output",
        ["shipFitting.calibrationMultiplier"] = "Rig calibration",
        ["shipFitting.droneBandwidthMultiplier"] = "Drone bandwidth",
        ["rewards.bountyMultiplier"] = "NPC bounty ISK",
        ["rewards.bountyTickSeconds"] = "Bounty tick interval (seconds)",
        ["rewards.missionIskMultiplier"] = "Mission ISK",
        ["rewards.missionLpMultiplier"] = "Mission loyalty points",
        ["rewards.missionStandingMultiplier"] = "Positive mission standings",
        ["progression.trainingSpeedMultiplier"] = "Skill training speed",
        ["progression.killSkillPointMultiplier"] = "NPC kill skill points",
        ["progression.miningSkillPointMultiplier"] = "Mining skill points",
        ["progression.killSkillPointPercent"] = "NPC kill base SP rate (%)",
        ["progression.miningIskPerSkillPoint"] = "Mining reference ISK per SP",
        ["industry.manufacturingSpeed"] = "Manufacturing speed",
        ["industry.researchSpeed"] = "Research speed",
        ["industry.copyingSpeed"] = "Copying speed",
        ["industry.inventionSpeed"] = "Invention speed",
        ["industry.reprocessingEfficiency"] = "Reprocessing efficiency",
        ["planetaryIndustry.extractionYieldMultiplier"] = "Planetary extraction yield",
        ["planetaryIndustry.factoryOutputMultiplier"] = "Planetary factory output",
        ["planetaryIndustry.storageCapacityMultiplier"] = "Planetary storage capacity",
        ["planetaryIndustry.factorySpeedMultiplier"] = "Planetary factory speed",
        ["planetaryIndustry.cpuMultiplier"] = "Planetary command center CPU",
        ["planetaryIndustry.powergridMultiplier"] = "Planetary command center powergrid",
        ["planetaryIndustry.customsTaxPercent"] = "Interbus customs tax (%)",
        ["planetaryIndustry.maximumPlanets"] = "Maximum planets (0 = skill-based)",
        ["structures.anchoringSpeed"] = "Structure anchoring speed",
        ["structures.onliningSpeed"] = "Structure core onlining speed",
        ["structures.unanchoringSpeed"] = "Structure decommissioning speed",
        ["structures.minimumCorporationAgeDays"] = "Minimum corporation age for anchoring (days)",
        ["economy.chargeServiceCosts"] = "Service costs",
        ["economy.defaultManufacturingIndex"] = "Default manufacturing index",
        ["developmentSupply.testingMarket"] = "Testing market",
        ["developmentSupply.testingGrants"] = "Initial wallet grants",
        ["developmentSupply.institutionalStock"] = "Institutional stock",
        ["developmentSupply.testingStock"] = "Testing stock",
        ["developmentSupply.testingPriceCents"] = "Testing price (ISK)",
        ["developmentSupply.grantCents"] = "Initial grant (ISK)",
        ["resources.renewBelts"] = "Belt renewal",
        ["resources.renewalHourUtc"] = "Renewal hour (UTC)",
        ["npcPopulation.pirates"] = "New pirates",
        ["npcPopulation.guards"] = "New guards",
        ["npcPopulation.convoys"] = "New convoys",
        ["npcPopulation.mining"] = "New mining populations",
        ["npcPopulation.majorThreatAnomalies"] = "Major Threat anomaly tiers",
        ["exploration.alwaysResolvedSignatures"] = "Always resolve cosmic signatures",
        ["economy.progressiveMarkets"] = "Progressive regional markets",
        ["economy.standardMarket"] = "Mirror live market orders",
        ["economy.empireLpDatacores"] = "Empire LP-store datacores",
        ["economy.simulatedMarketHistory"] = "Simulated market history",
        ["economy.regionalHubSupply"] = "Regional hub supply",
        ["economy.beginnerMarketSupply"] = "Beginner market supply",
        ["progression.grantStartingEquipment"] = "Starting equipment for new pilots",
        ["capsuleers.enabled"] = "Player bots",
        ["capsuleers.activePilotCap"] = "Active bot cap",
        ["capsuleers.prepareUnvisitedSystems"] = "Prepare bots in unvisited systems",
        ["capsuleers.runWithoutPlayers"] = "Run bots without players",
        ["capsuleers.tradeGoodsFreight"] = "Carry trade goods on civilian routes",
        ["capsuleers.defaultRegionAccess"] = "Default region access",
        ["capsuleers.regionAccess"] = "Region overrides",
        ["capsuleers.systemAccess"] = "System overrides",
        ["capsuleers.regionRosterOverrides"] = "Region population overrides",
        ["capsuleers.systemRosterOverrides"] = "System population overrides",
        ["capsuleers.automaticRecruitment"] = "Automatic corporation formation and recruitment",
        ["capsuleers.automaticAlliances"] = "Form and grow bot alliances",
        ["capsuleers.newSovereigntyClaims"] = "Start new sovereignty claims",
        ["capsuleers.militiaPatrols"] = "Faction warfare patrols",
        ["capsuleers.nullsecExpeditions"] = "Independent lowsec and nullsec expeditions",
        ["capsuleers.roamingGangs"] = "Persistent roaming gangs",
        ["capsuleers.roamingGangSize"] = "Roaming gang size",
        ["capsuleers.regionalConflicts"] = "Regional conflicts",
        ["capsuleers.regionalOperationsPerGroup"] = "Regional operations per group",
        ["capsuleers.miners"] = "Simulated miners",
        ["capsuleers.trafficMultiplier"] = "Station traffic density",
        ["capsuleers.freight.variedHulls"] = "Use regional hauler hulls",
        ["capsuleers.freight.ordinaryMinimumIsk"] = "Ordinary freight minimum budget (ISK)",
        ["capsuleers.freight.ordinaryMaximumIsk"] = "Ordinary freight maximum budget (ISK)",
        ["capsuleers.freight.courierMinimumIsk"] = "Courier minimum budget (ISK)",
        ["capsuleers.freight.courierMaximumIsk"] = "Courier maximum budget (ISK)",
        ["capsuleers.freight.courierPercent"] = "Valuable trips among eligible couriers (%)",
        ["capsuleers.freight.emptyReturnPercent"] = "Empty subsequent freight trips (%)",
        ["capsuleers.freight.wreckSurvivalPercent"] = "Freight stacks surviving destruction (%)",
        ["capsuleers.freight.cargoTypeIds"] = "Freight cargo type IDs (comma-separated, blank for standard goods)",
        ["capsuleers.situationalAwareness"] = "React to ships and remember dangerous belts",
        ["capsuleers.beltRatting"] = "Run belt-ratting sorties",
        ["capsuleers.ratDamageReductionPercent"] = "Rat damage reduction (%)",
        ["capsuleers.anomalyRatting"] = "Run ordinary combat anomalies",
        ["capsuleers.exploration"] = "Explore data and relic sites",
        ["capsuleers.wreckSalvage"] = "Salvage NPC wrecks",
        ["capsuleers.industryRoutine.demandManufacturing"] = "Manufacture for market demand",
        ["capsuleers.industryRoutine.ammunitionProduction"] = "Manufacture depot ammunition",
        ["capsuleers.industryRoutine.invention"] = "Copy blueprints and run invention",
        ["capsuleers.industryRoutine.reprocessing"] = "Reprocess owned ore",
        ["capsuleers.industryRoutine.planetaryProduction"] = "Assign planetary production",
        ["capsuleers.industryRoutine.moonRefineries"] = "Establish refinery and extraction supply",
        ["capsuleers.industryRoutine.moonReactions"] = "Run refinery reactions",
        ["capsuleers.industryRoutine.maximumProductionRuns"] = "Demand manufacturing runs per job",
        ["capsuleers.industryRoutine.ammunitionProductionRuns"] = "Ammunition runs per job",
        ["capsuleers.industryRoutine.planetaryRetrySeconds"] = "Planetary production retry (seconds)",
        ["capsuleers.industryRoutine.ammunitionSupply"] = "Collect depot ammunition",
        ["capsuleers.industryRoutine.factoryMaterialSupply"] = "Collect factory materials",
        ["capsuleers.industryRoutine.researchAgents"] = "Source datacores from R&D agents",
        ["capsuleers.industryRoutine.regionalProcurement"] = "Procure regional stock",
        ["capsuleers.industryRoutine.ammunitionSupplierJumps"] = "Ammunition supplier radius (jumps)",
        ["capsuleers.industryRoutine.ammunitionDepotReorderQuantity"] = "Ammunition depot reorder threshold (rounds)",
        ["capsuleers.industryRoutine.ammunitionShipmentQuantity"] = "Ammunition shipment target (rounds)",
        ["capsuleers.industryRoutine.factorySupplyJumps"] = "Factory material search (jumps)",
        ["capsuleers.industryRoutine.researchSupplyJumps"] = "Research agent search (jumps)",
        ["capsuleers.industryRoutine.planetarySupplyJumps"] = "Planetary supply search (jumps)",
        ["capsuleers.industryRoutine.refinerySupplyJumps"] = "Refinery supply search (jumps)",
        ["capsuleers.industryRoutine.regionalSupplierJumps"] = "Regional supplier radius (jumps)",
        ["capsuleers.industryRoutine.regionalBudgetPercent"] = "Regional stock budget (% of corporation balance)",
        ["capsuleers.industryRoutine.personalContributionPercent"] = "Personal factory contribution (% of wallet)",
        ["capsuleers.industryRoutine.regionalReviewSeconds"] = "Regional procurement review (seconds)",
        ["capsuleers.industryRoutine.regionalBidSeconds"] = "Regional purchase bid window (seconds)",
        ["capsuleers.careerRoutine.trainCareerSkills"] = "Train bot career skills",
        ["capsuleers.careerRoutine.preferHuntingOverNewIndustry"] = "Prefer ready hunts over new factory work",
        ["capsuleers.careerRoutine.advanceCareerHulls"] = "Upgrade bot work ships",
        ["capsuleers.careerRoutine.recoverAtTradeHubs"] = "Travel to trade hubs after a loss",
        ["capsuleers.careerRoutine.foundationSkillLevel"] = "Foundation skill target (level)",
        ["capsuleers.careerRoutine.skillbookBudgetPercent"] = "Skillbook budget (% of wallet)",
        ["capsuleers.careerRoutine.personalSpendingReserveIsk"] = "Personal spending reserve (ISK)",
        ["capsuleers.careerRoutine.earnedPvpBudgetPercent"] = "Dedicated PvP fit budget (% of spendable funds)",
        ["capsuleers.careerRoutine.pvpFitReviewSeconds"] = "Dedicated PvP fit review (seconds)",
        ["capsuleers.careerRoutine.pvpSupplierReviewSeconds"] = "Dedicated PvP supplier retry (seconds)",
        ["capsuleers.careerRoutine.pvpShoppingMaximumJumps"] = "PvP fitting market radius (jumps)",
        ["capsuleers.careerRoutine.huntingReserveKits"] = "Hunting reserve kits",
        ["capsuleers.careerRoutine.huntReserveBudgetPercent"] = "Hunting reserve budget (% of wallet)",
        ["capsuleers.careerRoutine.earnedHuntRetrySeconds"] = "Paid hunt review (seconds)",
        ["capsuleers.careerRoutine.regionalReplacementMaximumJumps"] = "Regional replacement radius (jumps)",
        ["capsuleers.careerRoutine.replacementBidWindowSeconds"] = "Ship replacement bid window (seconds)",
        ["capsuleers.careerRoutine.replacementStockRetrySeconds"] = "Ship replacement stock retry (seconds)",
        ["capsuleers.careerRoutine.replacementPriceLimitPercent"] = "Replacement price limit (% of reference)",
        ["capsuleers.careerRoutine.replacementOrderDays"] = "Replacement market order duration",
        ["capsuleers.organizationRoutine.corporationFoundingRoster"] = "Pilots required to found a corporation",
        ["capsuleers.organizationRoutine.corporationAdvertisementTarget"] = "Advertised corporation membership target",
        ["capsuleers.organizationRoutine.corporationBountyTaxPercent"] = "New corporation bounty tax (%)",
        ["capsuleers.organizationRoutine.miningRecruitmentTarget"] = "Target mining members",
        ["capsuleers.organizationRoutine.haulingRecruitmentTarget"] = "Target hauling members",
        ["capsuleers.organizationRoutine.combatRecruitmentTarget"] = "Target combat members",
        ["capsuleers.organizationRoutine.recruitmentJumps"] = "Recruitment search radius (jumps)",
        ["capsuleers.organizationRoutine.relocationJumps"] = "Relocation range (jumps)",
        ["capsuleers.organizationRoutine.recruitmentReviewMinutes"] = "Recruitment review base (minutes)",
        ["capsuleers.organizationRoutine.recruitmentOfferMinutes"] = "Recruitment offer delay (minutes)",
        ["capsuleers.organizationRoutine.recruitmentApplicationMinutes"] = "Bot application lifetime (minutes)",
        ["capsuleers.organizationRoutine.recruitmentAdvertDays"] = "Paid recruitment advert duration (days)",
        ["capsuleers.organizationRoutine.minimumTenureHours"] = "Minimum bot corporation tenure (hours)",
        ["capsuleers.organizationRoutine.sustainedInterestMinutes"] = "Sustained recruitment interest (minutes)",
        ["capsuleers.organizationRoutine.minimumSwitchImprovement"] = "Minimum employer score improvement",
        ["capsuleers.organizationRoutine.allianceMinimumActiveMembers"] = "Active members required per alliance corporation",
        ["capsuleers.organizationRoutine.allianceTargetCorporations"] = "Target bot alliance corporations",
        ["capsuleers.organizationRoutine.alliancePartnerJumps"] = "Alliance partner search (jumps)",
        ["capsuleers.organizationRoutine.allianceReviewSeconds"] = "Alliance review interval (seconds)",
        ["capsuleers.organizationRoutine.sovereigntyDefense"] = "Dispatch sovereignty defenders",
        ["capsuleers.organizationRoutine.sovereigntyUpkeep"] = "Assign sovereignty upkeep",
        ["capsuleers.organizationRoutine.sovereigntyMinimumCorporations"] = "Corporations required for a first claim",
        ["capsuleers.organizationRoutine.sovereigntyClaimMaximumJumps"] = "First sovereignty claim radius (jumps)",
        ["capsuleers.organizationRoutine.sovereigntyDefenseMaximumJumps"] = "Sovereignty defense radius (jumps)",
        ["capsuleers.organizationRoutine.sovereigntySupplyMaximumJumps"] = "Sovereignty supply radius (jumps)",
        ["capsuleers.organizationRoutine.sovereigntyHubBidDays"] = "Sovereignty hub bid duration",
        ["capsuleers.preparationRoutine.prepareHighsec"] = "Prepare unvisited highsec systems",
        ["capsuleers.preparationRoutine.prepareLowsec"] = "Prepare unvisited lowsec systems",
        ["capsuleers.preparationRoutine.prepareNullsec"] = "Prepare unvisited nullsec systems",
        ["capsuleers.preparationRoutine.favorFrontierBorders"] = "Prioritize lowsec and nullsec borders",
        ["capsuleers.preparationRoutine.priority"] = "First security band for background preparation",
        ["capsuleers.patrol.soloPatrolSeconds"] = "Solo patrol time (seconds)",
        ["capsuleers.patrol.soloMaximumGrids"] = "Solo patrol grids",
        ["capsuleers.patrol.soloPursuitMeters"] = "Solo pursuit range (metres)",
        ["capsuleers.patrol.soloSearchConeDegrees"] = "Directional search cone (degrees)",
        ["capsuleers.patrol.soloGridDwellMinimumSeconds"] = "Minimum solo grid dwell (seconds)",
        ["capsuleers.patrol.soloGridDwellMaximumSeconds"] = "Maximum solo grid dwell (seconds)",
        ["capsuleers.patrol.soloLookIntervalPercent"] = "Solo scan interval (%)",
        ["capsuleers.patrol.expeditionRattingPercent"] = "Ratting expedition chance (%)",
        ["capsuleers.patrol.expeditionRoamingPercent"] = "Independent roaming chance (%)",
        ["capsuleers.patrol.expeditionMaximumJumps"] = "Independent expedition radius (jumps)",
        ["capsuleers.patrol.expeditionAdditionalHuntSystems"] = "Extra systems to search",
        ["capsuleers.patrol.expeditionHuntSeconds"] = "Independent hunt time (seconds)",
        ["capsuleers.patrol.campClosedSeconds"] = "Gate camp closed interval (seconds)",
        ["capsuleers.patrol.campWithdrawThreatRatio"] = "Gate camp withdrawal threat ratio",
        ["capsuleers.patrol.militiaPilotsPerFactionPerFrontline"] = "Pilots per faction per Frontline",
        ["capsuleers.patrol.militiaRecruitmentJumps"] = "Militia recruitment search (jumps)",
        ["capsuleers.patrol.militiaSortieJumps"] = "Militia sortie radius (jumps)",
        ["capsuleers.patrol.militiaReviewSeconds"] = "Militia review interval (seconds)",
        ["capsuleers.patrol.militiaPatrolSeconds"] = "Militia patrol duration (seconds)",
        ["capsuleers.combatRoutine.gangFormationPercent"] = "Gang formation chance (%)",
        ["capsuleers.combatRoutine.gangRallyMaximumJumps"] = "Gang rally radius (jumps)",
        ["capsuleers.combatRoutine.gangRallySeconds"] = "Gang rally time (seconds)",
        ["capsuleers.combatRoutine.gangFormationSeconds"] = "Gang formation delay (seconds)",
        ["capsuleers.combatRoutine.gangSortieMaximumJumps"] = "Ordinary gang roam radius (jumps)",
        ["capsuleers.combatRoutine.gangSortieSeconds"] = "Ordinary gang sortie (seconds)",
        ["capsuleers.combatRoutine.gangRecoverySeconds"] = "Gang recovery interval (seconds)",
        ["capsuleers.combatRoutine.scoutLeadSeconds"] = "Gang scout lead (seconds)",
        ["capsuleers.combatRoutine.engagementThreatPercent"] = "Cautious engagement threat (%)",
        ["capsuleers.combatRoutine.gangWithdrawalThreatPercent"] = "Gang withdrawal threat (%)",
        ["capsuleers.combatRoutine.pursuitSeconds"] = "Pursuit estimate horizon (seconds)",
        ["capsuleers.combatRoutine.retreatHealthPercent"] = "Combined health retreat threshold (%)",
        ["capsuleers.combatRoutine.retreatStructurePercent"] = "Structure retreat threshold (%)",
        ["capsuleers.combatRoutine.repairBelowPercent"] = "Start repair below (%)",
        ["capsuleers.combatRoutine.capacitorBoosterBelowPercent"] = "Start capacitor booster below (%)",
        ["capsuleers.combatRoutine.offensiveCapacitorReservePercent"] = "Offensive capacitor reserve (%)",
        ["capsuleers.combatRoutine.propulsionCapacitorReservePercent"] = "Propulsion capacitor reserve (%)",
        ["capsuleers.combatRoutine.emergencyCapacitorPercent"] = "Emergency capacitor threshold (%)",
        ["capsuleers.combatRoutine.emergencyDefenseBelowPercent"] = "Emergency defense health threshold (%)",
        ["capsuleers.combatRoutine.spareMagazines"] = "Additional magazines for resupply",
        ["capsuleers.regionalRoutine.raids"] = "Launch regional raids",
        ["capsuleers.regionalRoutine.interceptions"] = "Launch regional interceptions",
        ["capsuleers.regionalRoutine.escorts"] = "Escort regional freight",
        ["capsuleers.regionalRoutine.defense"] = "Respond to regional threats",
        ["capsuleers.regionalRoutine.sovereigntyScreens"] = "Screen friendly sovereignty operations",
        ["capsuleers.regionalRoutine.operationMaximumJumps"] = "Regional offense and escort radius (jumps)",
        ["capsuleers.regionalRoutine.defenseMaximumJumps"] = "Regional defense radius (jumps)",
        ["capsuleers.regionalRoutine.operationSeconds"] = "Regional operation time (seconds)",
        ["capsuleers.regionalRoutine.launchIntervalSeconds"] = "Regional launch interval (seconds)",
        ["capsuleers.regionalRoutine.lossRecoverySeconds"] = "Regional loss recovery (seconds)",
        ["capsuleers.regionalRoutine.reportLifetimeSeconds"] = "Regional sighting lifetime (seconds)",
        ["capsuleers.regionalRoutine.reportIntervalSeconds"] = "Regional sighting interval (seconds)",
        ["capsuleers.regionalRoutine.offensiveShiftHours"] = "Corporate offensive shift (hours)",
        ["capsuleers.regionalRoutine.attackPressure"] = "Pressure from recorded attacks",
        ["capsuleers.regionalRoutine.lossPressure"] = "Pressure from losses",
        ["capsuleers.regionalRoutine.pressureDecayPerMinute"] = "Regional pressure decay per minute",
        ["capsuleers.regionalRoutine.offensivePressureLimit"] = "Offensive pressure limit",
        ["capsuleers.civilianTravel.busyLocalWeight"] = "Local trips from busy systems",
        ["capsuleers.civilianTravel.busyRegionalWeight"] = "Regional trips from busy systems",
        ["capsuleers.civilianTravel.busyLongDistanceWeight"] = "Long-distance trips from busy systems",
        ["capsuleers.civilianTravel.quietLocalWeight"] = "Local trips from quieter systems",
        ["capsuleers.civilianTravel.quietRegionalWeight"] = "Regional trips from quieter systems",
        ["capsuleers.civilianTravel.quietLongDistanceWeight"] = "Long-distance trips from quieter systems",
        ["capsuleers.civilianTravel.localMaximumJumps"] = "Local trip maximum (jumps)",
        ["capsuleers.civilianTravel.regionalMinimumJumps"] = "Regional trip minimum (jumps)",
        ["capsuleers.civilianTravel.regionalMaximumJumps"] = "Regional trip maximum (jumps)",
        ["capsuleers.civilianTravel.longDistanceMinimumJumps"] = "Long-distance trip minimum (jumps)",
        ["capsuleers.civilianTravel.longDistanceMaximumJumps"] = "Long-distance trip maximum (jumps)",
        ["capsuleers.civilianTravel.gateVisitorMaximumJumps"] = "Gate visitor trip maximum (jumps)",
        ["capsuleers.civilianTravel.localLayoverSeconds"] = "Local layover (seconds)",
        ["capsuleers.civilianTravel.visitorLayoverSeconds"] = "Gate visitor layover (seconds)",
        ["capsuleers.civilianTravel.gateVisitorCadencePercent"] = "Time between gate visitors (%)",
        ["capsuleers.civilianTravel.threatMemorySeconds"] = "Remember traveler threats (seconds)",
        ["capsuleers.civilianTravel.shelterMinimumSeconds"] = "Minimum time in shelter (seconds)",
        ["capsuleers.civilianTravel.shelterMaximumSeconds"] = "Maximum time in shelter (seconds)",
        ["capsuleers.civilianTravel.shipmentMaximumStacks"] = "Cargo stacks per shipment",
        ["capsuleers.miningRoutine.crewSize"] = "Dedicated miners per system",
        ["capsuleers.miningRoutine.largerCrewMinimumBelts"] = "Belts required for a third miner",
        ["capsuleers.miningRoutine.useExhumers"] = "Use exhumers in new mining crews",
        ["capsuleers.miningRoutine.preferCrewBelt"] = "Prefer belts with crew members",
        ["capsuleers.miningRoutine.beltDangerMemorySeconds"] = "Remember dangerous belts (seconds)",
        ["capsuleers.miningRoutine.depletedBeltCooldownSeconds"] = "Avoid depleted belts (seconds)",
        ["capsuleers.miningRoutine.unavailableRetrySeconds"] = "Mining retry (seconds)",
        ["capsuleers.miningRoutine.mineOre"] = "Mine ordinary asteroid belts",
        ["capsuleers.miningRoutine.visitNeighboringBelts"] = "Visit neighboring ore belts",
        ["capsuleers.miningRoutine.mineIce"] = "Mine refinery ice",
        ["capsuleers.miningRoutine.mineMoonOre"] = "Mine moon ore",
        ["capsuleers.miningRoutine.mineMercoxit"] = "Mine Mercoxit",
        ["capsuleers.miningRoutine.mercoxitMaximumJumps"] = "Mercoxit search radius (jumps)",
        ["capsuleers.pve.beltDepartureDivisor"] = "Belt ratting departure interval",
        ["capsuleers.pve.anomalyDepartureDivisor"] = "Anomaly departure interval",
        ["capsuleers.pve.anomalyDepartureInterval"] = "Anomaly sequence interval",
        ["capsuleers.pve.maximumBelts"] = "Belts per sortie",
        ["capsuleers.pve.rattingSortieSeconds"] = "Ratting sortie (seconds)",
        ["capsuleers.pve.maximumClearSeconds"] = "Maximum assessed clear time (seconds)",
        ["capsuleers.pve.supplyBudgetPercent"] = "Exploration and salvage budget (% of wallet)",
        ["capsuleers.pve.supplyShoppingJumps"] = "Ordinary supply search (jumps)",
        ["capsuleers.pve.salvageMaximumCycles"] = "Salvage attempts per wreck",
        ["capsuleers.pve.explorationSlotsPerStation"] = "Explorers per station roster",
        ["capsuleers.pve.explorationSortieSeconds"] = "Exploration sortie (seconds)",
        ["capsuleers.pve.explorationRetrySeconds"] = "Exploration retry (seconds)",
        ["capsuleers.pve.explorationProbeRetrySeconds"] = "Missing probes retry (seconds)",
        ["capsuleers.pve.explorationMaximumScans"] = "Scans per exploration sortie",
        ["capsuleers.pve.explorationMaximumHackTurns"] = "Turns per hack",
        ["capsuleers.pve.explorationSites"] = "Exploration site preference",
        ["capsuleers.earnedPvpShips"] = "Buy dedicated PvP fits from the market",
        ["capsuleers.fundRefits"] = "Fund bot refits",
        ["capsuleers.roamingPvp"] = "Lowsec and nullsec PvP roams",
        ["capsuleers.roamPercent"] = "Roam chance per departure (%)",
        ["capsuleers.generatedCombatPercent"] = "Combat fits for new lowsec and nullsec pilots (%)",
        ["capsuleers.gateCamps"] = "Temporary gate camps",
        ["capsuleers.lowsecGateCamps"] = "Lowsec camps against legal targets",
        ["capsuleers.campBubbles"] = "Launch fitted interdiction probes",
        ["capsuleers.campPercent"] = "Camp chance per departure (%)",
        ["capsuleers.campSeconds"] = "Gate camp shift length (seconds)",
        ["capsuleers.interdictorPercent"] = "Interdictors among generated nullsec combat fits (%)",
        ["capsuleers.gateVisitors"] = "Visitors per watched gate",
        ["capsuleers.globalProvisioning"] = "Legacy global provisioning preference",
        ["progression.grantStartingSkills"] = "Starting skills for new pilots",
        ["simulation.checkpointSeconds"] = "Checkpoint interval (seconds)",
        ["simulation.diskBackedWorld"] = "Disk-backed world",
        ["simulation.marketPollMilliseconds"] = "Market polling (milliseconds)",
        ["simulation.resourceCheckSeconds"] = "Resource checks (seconds)",
        ["navigation.autopilotGateLandingMeters"] = "Autopilot gate landing distance (metres)",
        ["navigation.warpSpeedMultiplier"] = "Warp speed",
        ["navigation.alignSpeedMultiplier"] = "Align speed",
    };

    private static readonly HashSet<string> s_multipliers =
    [
        "capsuleers.trafficMultiplier",
        "navigation.warpSpeedMultiplier",
        "navigation.alignSpeedMultiplier",
        "resources.oreYieldMultiplier",
        "resources.iceYieldMultiplier",
        "resources.gasYieldMultiplier",
        "miningHolds.generalMultiplier",
        "miningHolds.iceMultiplier",
        "miningHolds.gasMultiplier",
        "shipFitting.cpuMultiplier",
        "shipFitting.powerGridMultiplier",
        "shipFitting.calibrationMultiplier",
        "shipFitting.droneBandwidthMultiplier",
        "rewards.bountyMultiplier",
        "rewards.missionIskMultiplier",
        "rewards.missionLpMultiplier",
        "rewards.missionStandingMultiplier",
        "progression.trainingSpeedMultiplier",
        "progression.killSkillPointMultiplier",
        "progression.miningSkillPointMultiplier",
        "industry.manufacturingSpeed",
        "industry.researchSpeed",
        "industry.copyingSpeed",
        "industry.inventionSpeed",
        "industry.reprocessingEfficiency",
        "planetaryIndustry.extractionYieldMultiplier",
        "planetaryIndustry.factoryOutputMultiplier",
        "planetaryIndustry.storageCapacityMultiplier",
        "planetaryIndustry.factorySpeedMultiplier",
        "planetaryIndustry.cpuMultiplier",
        "planetaryIndustry.powergridMultiplier",
        "structures.anchoringSpeed",
        "structures.onliningSpeed",
        "structures.unanchoringSpeed",
    ];

    internal static IReadOnlyList<SettingsComparisonRow> Settings(WorldSettings original, WorldSettings active, WorldSettings? pending)
    {
        var before = Values(original);
        var current = Values(active);
        var next = pending is null ? null : Values(pending);
        return s_labels
            .Select(label => new SettingsComparisonRow(
                label.Value,
                before[label.Key],
                current[label.Key],
                next?.GetValueOrDefault(label.Key) ?? "—"
            ))
            .ToArray();
    }

    internal static IEnumerable<(string Label, string Value)> ActiveBotRoutines(CapsuleerPopulationPolicy policy)
    {
        var values = Values(new() { Capsuleers = policy });
        return s_labels
            .Where(label =>
                label.Key.StartsWith("capsuleers.civilianTravel.", StringComparison.Ordinal)
                || label.Key.StartsWith("capsuleers.miningRoutine.", StringComparison.Ordinal)
                || label.Key.StartsWith("capsuleers.pve.", StringComparison.Ordinal)
                || label.Key.StartsWith("capsuleers.patrol.", StringComparison.Ordinal)
                || label.Key.StartsWith("capsuleers.combatRoutine.", StringComparison.Ordinal)
                || label.Key.StartsWith("capsuleers.regionalRoutine.", StringComparison.Ordinal)
                || label.Key.StartsWith("capsuleers.preparationRoutine.", StringComparison.Ordinal)
                || label.Key.StartsWith("capsuleers.industryRoutine.", StringComparison.Ordinal)
                || label.Key.StartsWith("capsuleers.careerRoutine.", StringComparison.Ordinal)
                || label.Key.StartsWith("capsuleers.organizationRoutine.", StringComparison.Ordinal)
            )
            .Select(label => (label.Value, values[label.Key]));
    }

    internal static IReadOnlyList<RevisionDifference> Compare(WorldConfigurationDraft before, WorldConfigurationDraft after)
    {
        var left = Values(before.Settings);
        var right = Values(after.Settings);
        List<RevisionDifference> rows = s_labels
            .Where(label => left[label.Key] != right[label.Key])
            .Select(label => new RevisionDifference(label.Value, left[label.Key], right[label.Key]))
            .ToList();
        AddOverrides(
            rows,
            "Adjusted price",
            before.AdjustedPrices.ToDictionary(value => value.TypeId, value => value.PriceIsk),
            after.AdjustedPrices.ToDictionary(value => value.TypeId, value => value.PriceIsk)
        );
        AddOverrides(
            rows,
            "Manufacturing index",
            before.ManufacturingIndices.ToDictionary(value => value.SystemId, value => value.Index),
            after.ManufacturingIndices.ToDictionary(value => value.SystemId, value => value.Index)
        );
        return rows;
    }

    private static void AddOverrides(
        List<RevisionDifference> rows,
        string label,
        IReadOnlyDictionary<int, decimal> left,
        IReadOnlyDictionary<int, decimal> right
    )
    {
        foreach (int key in left.Keys.Union(right.Keys).Order())
        {
            string before = left.TryGetValue(key, out decimal a)
                ? a.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : "Original";
            string after = right.TryGetValue(key, out decimal b)
                ? b.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : "Original";
            if (before != after)
            {
                rows.Add(new($"{label} · {key}", before, after));
            }
        }
    }

    private static string DescribeAccess(IReadOnlyDictionary<int, CapsuleerRegionAccess> rules) =>
        rules.Count == 0
            ? "None"
            : string.Join(", ", rules.Select(rule => $"{rule.Key} · {CapsuleerPopulationRules.Describe(rule.Value)}"));

    internal static string DescribeRosterOverride(CapsuleerRosterOverride value) =>
        (value.TrafficMultiplier, value.MiningCrewSize) switch
        {
            (decimal multiplier, int miners) => $"{multiplier:G29}× station traffic · mining crew cap {miners}",
            (decimal multiplier, _) => $"{multiplier:G29}× station traffic",
            (_, int miners) => $"Mining crew cap {miners}",
            _ => "Inherited",
        };

    private static string DescribeRosterOverrides(IReadOnlyDictionary<int, CapsuleerRosterOverride> rules) =>
        rules.Count == 0 ? "None" : string.Join(", ", rules.Select(rule => $"{rule.Key} · {DescribeRosterOverride(rule.Value)}"));

    private static Dictionary<string, string> Values(WorldSettings settings)
    {
        Dictionary<string, string> values = [];
        Add(JsonSerializer.SerializeToElement(settings, JsonSerializerOptions.Web), "");
        if (settings.Simulation.DiskBackedWorld is null)
        {
            values["simulation.diskBackedWorld"] = "Use server default";
        }
        values["capsuleers.activePilotCap"] = settings.Capsuleers.ActivePilotCap == 0 ? "Unlimited" : values["capsuleers.activePilotCap"];
        values["capsuleers.defaultRegionAccess"] = CapsuleerPopulationRules.Describe(settings.Capsuleers.DefaultRegionAccess);
        values["capsuleers.regionAccess"] = DescribeAccess(settings.Capsuleers.RegionAccess);
        values["capsuleers.systemAccess"] = DescribeAccess(settings.Capsuleers.SystemAccess);
        values["capsuleers.regionRosterOverrides"] = DescribeRosterOverrides(settings.Capsuleers.RegionRosterOverrides);
        values["capsuleers.systemRosterOverrides"] = DescribeRosterOverrides(settings.Capsuleers.SystemRosterOverrides);
        values["capsuleers.pve.explorationSites"] = settings.Capsuleers.Pve.ExplorationSites switch
        {
            CapsuleerExplorationSites.DataOnly => "Data sites",
            CapsuleerExplorationSites.RelicOnly => "Relic sites",
            _ => "Data and relic sites",
        };
        if (settings.Capsuleers.Patrol.ExpeditionRoamingPercent == -1)
        {
            values["capsuleers.patrol.expeditionRoamingPercent"] = "Use ordinary roam chance";
        }
        if (settings.Capsuleers.Patrol.CampClosedSeconds == -1)
        {
            values["capsuleers.patrol.campClosedSeconds"] = "Match shift duration";
        }
        if (settings.Capsuleers.CombatRoutine.GangFormationPercent is null)
        {
            values["capsuleers.combatRoutine.gangFormationPercent"] = "Use ordinary roam chance";
        }
        values["capsuleers.preparationRoutine.priority"] = settings.Capsuleers.PreparationRoutine.Priority switch
        {
            CapsuleerPreparationPriority.HighsecFirst => "Highsec first",
            CapsuleerPreparationPriority.LowsecFirst => "Lowsec first",
            _ => "Nullsec first",
        };
        return values;

        void Add(JsonElement group, string prefix)
        {
            foreach (var field in group.EnumerateObject())
            {
                string path = prefix.Length == 0 ? field.Name : prefix + "." + field.Name;
                if (
                    path
                    is "capsuleers.regionAccess"
                        or "capsuleers.systemAccess"
                        or "capsuleers.regionRosterOverrides"
                        or "capsuleers.systemRosterOverrides"
                )
                {
                    continue;
                }
                if (field.Value.ValueKind == JsonValueKind.Object)
                {
                    Add(field.Value, path);
                    continue;
                }
                values[path] = field.Name is "testingPriceCents" or "grantCents"
                    ? (field.Value.GetDecimal() / 100m).ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : field.Value.ValueKind switch
                    {
                        JsonValueKind.True => "On",
                        JsonValueKind.False => "Off",
                        JsonValueKind.String => field.Value.GetString() ?? "",
                        _ when s_multipliers.Contains(path) => field.Value.GetDecimal() + "×",
                        _ => field.Value.GetRawText(),
                    };
            }
        }
    }
}
