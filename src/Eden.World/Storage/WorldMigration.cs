using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Combat.Npcs;
using Eden.World.Configuration;
using Eden.World.Contracts;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Drones;
using Eden.World.Exploration;
using Eden.World.Fittings;
using Eden.World.Industry;
using Eden.World.Inventory;
using Eden.World.Loot;
using Eden.World.Market;
using Eden.World.Mining;
using Eden.World.Repair;
using Eden.World.Sovereignty;
using Eden.World.Storage.Migrations;
using Eden.World.Structures;
using Eden.World.Thermal;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Storage;

internal static class WorldMigration
{
    internal const int CurrentVersion = 321;

    public static void Open(
        WorldDbContext world,
        CatalogDbContext catalog,
        TimeProvider clock,
        Eden.Gameplay.Market.WorldEconomySettings? economy = null,
        Eden.Gameplay.Economy.EconomicConfiguration? economics = null,
        WorldSetupApproval? setup = null
    )
    {
        CatalogSources.CheckBuild(catalog);
        using var transaction = world.Database.BeginTransaction();
        int version = world.Database.SqlQueryRaw<int>("PRAGMA user_version").AsEnumerable().Single();
        if (version is < 0 or > CurrentVersion)
        {
            throw new InvalidDataException($"Unsupported Eden world version {version}.");
        }
        if (setup is { NewWorld: true })
        {
            var settings = setup.Draft.Settings;
            var supply = settings.DevelopmentSupply;
            economy = new(supply.TestingMarket, supply.TestingGrants, supply.InstitutionalStock);
        }
        // Every step receives the original version, even after historical PRAGMA writes.
        LegacyWorldMigration.Initialize(world, version);
        // Historical inventory queries use the model's current escrow filter.
        if (version is >= 6 and < HypernetSchema.Version)
        {
            HypernetSchema.Upgrade(world);
        }
        if (version < AccountEntitlementSchema.Version)
        {
            AccountEntitlementSchema.UpgradeAccounts(world);
        }
        // An approved setup can resume after the first migration transaction has already committed.
        InitialEconomyMigration.Initialize(world, version, setup is { NewWorld: true } && version != 0 ? null : economy, economics);
        if (version < PersonalMarketSchema.CorporationWalletDivisionVersion)
        {
            PersonalMarketSchema.UpgradeCorporationWalletDivision(world);
        }
        Eden.World.Market.StandardMarketSchema.Upgrade(world);
        WorldVersions06To20.Apply(world, catalog, version);
        CharacterAppearanceStore.Upgrade(world);
        if (version < AccountEntitlementSchema.Version)
        {
            AccountEntitlementSchema.UpgradeQueue(world);
        }
        if (version is >= 6 and < ScienceSchema.Version)
        {
            ScienceSchema.UpgradeInventory(world);
        }
        WorldVersions21To34.Apply(world, clock, version);
        if (version is >= 6 and < ScienceSchema.Version)
        {
            ScienceSchema.UpgradeJobs(world);
        }
        IndustryContainerSchema.Upgrade(world);
        TimedModuleSchema.Upgrade(world);
        ModuleConditionSchema.Upgrade(world);
        ShipHeatSchema.Upgrade(world);
        NaniteRepairSchema.Upgrade(world);
        if (version < ContractPersistence.OrganizationVersion)
        {
            WorldVersions35To49.Apply(world, version);
            WorldVersions50To68.Apply(world, version);
            ContractPersistence.UpgradeOrganizations(world);
        }
        if (version < CombatBoosterSchema.Version)
        {
            CombatBoosterSchema.Upgrade(world);
        }
        if (version < HomeStationSchema.RemoteOfficeVersion)
        {
            HomeStationSchema.UpgradeRemoteOffice(world);
        }
        if (version < HomeStationSchema.StructureVersion)
        {
            HomeStationSchema.UpgradeStructureHomes(world);
        }
        if (version < PlexVaultSchema.BalanceVersion)
        {
            PlexVaultSchema.UpgradeBalance(world);
        }
        if (version < PlexVaultSchema.HistoryVersion)
        {
            PlexVaultSchema.UpgradeHistory(world);
        }
        if (version < PlexVaultSchema.DirectTradeVersion)
        {
            PlexVaultSchema.UpgradeDirectTrade(world);
        }
        if (version < CorporationMarketSchema.Version)
        {
            CorporationMarketSchema.Upgrade(world);
        }
        Eden.World.Characters.ShipCloneSchema.Upgrade(world);
        if (version is >= 6 and < ScienceSchema.Version)
        {
            ScienceSchema.UpgradeContracts(world);
        }
        // NPC columns must exist before the history backfills materialize current entities.
        NpcSchemaReconciliation.Apply(world, version);
        if (version < NpcBountyJournalSchema.Version)
        {
            NpcBountyJournalSchema.Upgrade(world);
        }
        if (version < SpaceBoardingSchema.Version)
        {
            SpaceBoardingSchema.Upgrade(world);
        }
        if (version < DeployedCargoContainerSchema.Version)
        {
            DeployedCargoContainerSchema.Upgrade(world);
        }
        if (version < DeployedCargoContainerSchema.AnchorVersion)
        {
            DeployedCargoContainerSchema.UpgradeAnchoring(world);
        }
        Eden.World.Exploration.CombatAnomalySchema.Upgrade(world);
        InventoryLookupSchema.Upgrade(world);
        Eden.World.Structures.StructureSchema.Upgrade(world);
        Eden.World.Structures.StarbaseTowerSchema.Upgrade(world);
        Eden.World.Structures.StarbaseBatterySchema.Upgrade(world);
        Eden.World.Structures.StarbaseSiloSchema.Upgrade(world);
        Eden.World.Structures.StarbaseAssemblySchema.Upgrade(world);
        if (version < StructureSchema.MoonCalendarVersion)
        {
            StructureSchema.UpgradeMoonCalendar(world);
        }
        if (version < StructureCloneFeeSchema.Version)
        {
            StructureCloneFeeSchema.Upgrade(world);
        }
        if (version < StructureOfficeFeeSchema.Version)
        {
            StructureOfficeFeeSchema.Upgrade(world);
        }
        if (version < StructureMarketFeeSchema.Version)
        {
            StructureMarketFeeSchema.Upgrade(world);
        }
        if (version < StructureIndustryFeeSchema.Version)
        {
            StructureIndustryFeeSchema.Upgrade(world);
        }
        Eden.World.Propulsion.StructureTackleSchema.Upgrade(world);
        SavedWorldValidation.ReconcileAndCheck(world, catalog);
        WorldVersions69To84.Apply(world, version);
        transaction.Commit();
        transaction.Dispose();
        if (version < 78)
        {
            InventoryOwnershipSchema.Upgrade(world);
        }
        using var history = world.Database.BeginTransaction();
        WorldVersions86To92.Apply(world, catalog, clock, version, economy, economics);
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldCharacterDeletion(
                PilotId INTEGER PRIMARY KEY REFERENCES WorldPilot(Id) ON DELETE CASCADE,
                ReadyAt INTEGER NOT NULL, DeletedAt INTEGER);
            PRAGMA user_version=93;
            """
        );
        WorldVersion94.Apply(world, version);
        if (version < 95)
        {
            RigFittingSchema.Upgrade(world);
        }
        // Saves that advanced beyond the old EWAR migration can still have the original single-column key.
        PlayerEwarSchema.Upgrade(world);
        CorporationStorageSchema.Upgrade(world);
        CorporationCalendarSchema.Upgrade(world);
        CorporationGoalSchema.Upgrade(world);
        FreelanceProjectSchema.Upgrade(world);
        RemoteRepairSchema.Upgrade(world);
        WorldConfigurationSchema.Upgrade(world);
        Eden.World.Modding.ModStateSchema.Upgrade(world);
        WorldConfigurationStore.Seed(world, catalog, clock);
        if (
            !world
                .Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldPilotHostility')")
                .Contains("LastAttackAt")
        )
        {
            // Existing hostility retains its expiry without inventing a recent attack.
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldPilotHostility ADD COLUMN LastAttackAt INTEGER NOT NULL DEFAULT 0");
        }
        if (version < 219)
        {
            // Market and lowsec builds both wrote version 218. Reconcile the columns for either predecessor.
            CrimewatchSchema.UpgradeSecurityPenalties(world);
            CrimewatchSchema.UpgradeMilitiaFriendlyFire(world);
        }
        DroneCombatPersistence.Upgrade(world);
        DroneDelegationPersistence.Upgrade(world);
        NpcEnergySchema.Upgrade(world, version);
        RemoteAssistanceSchema.Upgrade(world);
        JetcanSchema.Upgrade(world);
        SpaceLootRights.Upgrade(world);
        Eden.World.Information.SalvagePersistence.Upgrade(world, catalog);
        NaniteRepairPersistence.Reconcile(world, catalog, clock);
        ModuleConditionPersistence.Reconcile(world, catalog, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        ShipHeatPersistence.ValidateSaved(world);
        Eden.World.Capsuleers.CapsuleerCommunityStore.Initialize(world);
        Eden.World.Capsuleers.CapsuleerProvisioningSchema.Upgrade(world);
        Eden.World.Capsuleers.RegionalConflictSchema.Upgrade(world);

        Eden.World.Capsuleers.CapsuleerPopulationStore.Initialize(world);
        Eden.World.Information.InformationSchema.Upgrade(world);
        Eden.World.Capsuleers.CapsuleerPopulationStore.Reconcile(world, catalog);
        Eden.World.Capsuleers.CapsuleerPopulationStore.ScheduleFounders(world);
        Eden.World.Capsuleers.TrafficSchema.Upgrade(world);
        if (version < 120)
        {
            Eden.World.Capsuleers.CapsuleerNameMigration.Apply(world);
        }
        Eden.World.Market.RegionalMarketSchema.Upgrade(world);
        if (version < ContractPersistence.OrganizationVersion)
        {
            Eden.World.Market.MarketProgressionStore.RetirePlayerSuppliedInputs(world, catalog);
        }
        if (version < 122)
        {
            Eden.World.Market.MarketProgressionStore.Upgrade(world, catalog);
        }
        Eden.World.Agents.MissionSchema.Upgrade(world);
        ConcordSchema.Upgrade(world);
        ProbeScanningSchema.Upgrade(world);
        if (version < ProbeScanningSchema.TransitVersion)
        {
            ProbeScanningSchema.UpgradeTransit(world);
        }
        if (version < ProbeScanningSchema.ActivityVersion)
        {
            ProbeScanningSchema.UpgradeActivity(world);
        }
        if (version < ContractPersistence.OrganizationVersion)
        {
            Eden.World.Economy.EconomicStore.ReconcileIndustryPrices(world, catalog);
        }
        Eden.World.Exploration.HackingSchema.Upgrade(world);
        Eden.World.Exploration.WormholeTravelSchema.Upgrade(world);
        Eden.World.Flight.TravelFilamentSchema.Upgrade(world);
        Eden.World.Exploration.SleeperSiteSchema.Upgrade(world);
        if (version < SleeperSiteSchema.EscalationVersion)
        {
            SleeperSiteSchema.UpgradeEscalations(world);
        }
        Eden.World.Exploration.IncursionSchema.Upgrade(world, version);
        CorporationWarSchema.Upgrade(world);
        WarReportSchema.Upgrade(world);
        CorporationMedalSchema.Upgrade(world);
        Eden.World.Mail.MailContactPolicySchema.Upgrade(world);
        Eden.World.Mail.MailingListCostSchema.Upgrade(world);
        MiningPollutionSchema.Upgrade(world);
        Eden.World.Inventory.MutationSchema.Upgrade(world);
        Eden.World.Inventory.CargoContainerSchema.Upgrade(world);
        if (version < CargoContainerSchema.AuditLogVersion)
        {
            CargoContainerSchema.UpgradeAuditLog(world);
        }
        if (version < StructureSchema.SafetyDeliveryFlagVersion)
        {
            StructureSchema.UpgradeSafetyDeliveryFlag(world);
        }
        Eden.World.Exploration.AbyssalSchema.Upgrade(world);
        Eden.World.Exploration.VoidSpaceSchema.Upgrade(world);
        Eden.World.Exploration.DungeonPlaytestSchema.Upgrade(world);
        Eden.World.Exploration.AbyssalPlaytestSchema.Upgrade(world);
        Eden.World.NodeGraphs.QaMapCheckpointSchema.Upgrade(world);
        ProvingSchema.Upgrade(world);
        Eden.World.Mining.MiningSiteSchema.Upgrade(world);
        Eden.World.Propulsion.SpatialNavigationSchema.Upgrade(world);
        ShipSharingSchema.Upgrade(world);
        Eden.World.Flight.CapitalTravelSchema.Upgrade(world);
        if (version < Eden.World.Propulsion.CloakStabilizationSchema.Version)
        {
            Eden.World.Propulsion.CloakStabilizationSchema.Upgrade(world);
        }
        InventoryLookupSchema.Upgrade(world);
        if (version < 138)
        {
            world.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO WorldCapsuleerAdmission(PilotId)
                SELECT PilotId FROM WorldCapsuleerHauler
                WHERE json_valid(Progress) AND json_type(Progress,'$.TrafficLane')='object';
                """
            );
        }
        Eden.World.Planetary.PlanetarySchema.Upgrade(world, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        if (version < 141)
        {
            ResidentFitSchema.UpgradeShipChanges(world);
        }
        SavedFittingSchema.Upgrade(world);
        Eden.World.Mining.MiningLedgerSchema.Upgrade(world);
        CorporationContactSchema.Upgrade(world);
        CorporationRecruitmentSchema.Upgrade(world);
        CorporationVotingSchema.Upgrade(world);
        CorporationRemovalSchema.Upgrade(world);
        if (version < StructureReinforcementDefaultsSchema.Version)
        {
            StructureReinforcementDefaultsSchema.Upgrade(world);
        }
        if (version < StructureAccessProfileSchema.Version)
        {
            StructureAccessProfileSchema.Upgrade(world);
        }
        if (version < StructureSchema.ReinforcementScheduleVersion)
        {
            StructureSchema.UpgradeReinforcementSchedule(world);
        }
        if (version < StructureSchema.ProtectedLootVersion)
        {
            StructureSchema.UpgradeProtectedLoot(world);
        }
        Eden.World.Alliances.AllianceSchema.Upgrade(world);
        Eden.World.Alliances.AllianceMembershipSchema.Upgrade(world);
        Eden.World.Alliances.AllianceBillingSchema.Upgrade(world);
        if (version < UpwellOfficeBillingSchema.Version)
        {
            UpwellOfficeBillingSchema.Upgrade(world, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        }
        if (version < UpwellOfficeBillingSchema.NpcOfficeVersion)
        {
            UpwellOfficeBillingSchema.UpgradeNpcOffices(world, catalog, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        }
        if (version < Eden.World.Alliances.AllianceSchema.GovernanceAndBillingVersion)
        {
            Eden.World.Alliances.AllianceSchema.UpgradeGovernanceAndBilling(world);
        }
        Eden.World.Alliances.AllianceSocialSchema.Upgrade(world);
        Eden.World.Sovereignty.SovereigntySchema.Upgrade(world);
        SovereigntyOwnershipHistorySchema.Upgrade(world);
        if (version < Eden.World.Structures.StarbaseTowerSchema.FuelVersion)
        {
            Eden.World.Structures.StarbaseTowerSchema.BackfillFuelAuthorityHistory(world);
        }
        Eden.World.Sovereignty.SovereigntySchema.UpgradeCapture(world, version);
        Eden.World.Sovereignty.SovereigntySchema.UpgradeHubSelfDestruct(world);
        Eden.World.Sovereignty.SovereigntyWarfareSchema.Upgrade(world);
        Eden.World.Sovereignty.SovereigntyActivitySchema.Upgrade(world, version);
        Eden.World.Sovereignty.SovereigntyResourceSchema.Upgrade(world);
        Eden.World.FactionWarfare.FactionWarzoneSchema.Upgrade(world);
        Eden.World.Characters.ContactOwnerSchema.Upgrade(world);
        Eden.World.Characters.PilotActivitySchema.Upgrade(world);
        Eden.World.Bookmarks.SharedBookmarkSchema.Upgrade(world, catalog);
        if (
            !world
                .Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldDrone')")
                .AsEnumerable()
                .Contains("WorkJson")
        )
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldDrone ADD COLUMN WorkJson TEXT");
        }
        JetcanStore.Expire(world, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        Eden.World.Fleets.CommandBurstSchema.Upgrade(world);
        Eden.World.Propulsion.InterdictionSchema.Upgrade(world);
        Eden.World.Combat.AreaWeaponSchema.Upgrade(world);
        KillRightSchema.Upgrade(world);
        LauncherSchema.Upgrade(world);
        Eden.World.Characters.PersonalSettingsSchema.Upgrade(world);
        Eden.World.Chat.PlayerChatRoomSchema.Upgrade(world);
        Eden.World.Chat.ChatModerationSchema.Upgrade(world);
        MissionDialogStyleSchema.Upgrade(world);
        Eden.World.Chat.PlayerAbuseReportSchema.Upgrade(world);
        AccountFeedbackSchema.Upgrade(world);
        Eden.World.Support.PetitionSchema.Upgrade(world);
        Eden.World.Redemption.SeasonalLoginSchema.Upgrade(world);
        Eden.World.Redemption.QaRedeemTokenSchema.Upgrade(world);
        Eden.World.Redemption.DailyLoginSchema.Upgrade(world);
        Eden.World.Redemption.LoginMilestoneSchema.Upgrade(world);
        DynamicBountySchema.Upgrade(world);
        Eden.World.Combat.EssBankSchema.Upgrade(world);
        Eden.World.Combat.EssReserveSchema.Upgrade(world);
        Eden.World.Tournaments.TournamentSchema.Upgrade(world);
        Eden.World.Combat.ShipKillMarksSchema.Upgrade(world);
        Eden.World.Chat.ChatHistorySchema.Upgrade(world);
        Eden.World.Skills.PersonalSkillPlanSchema.Upgrade(world);
        Eden.World.Skills.ExpertSystemSchema.Upgrade(world);
        Eden.World.Docking.ShipSkinLicenseSchema.Upgrade(world);
        Eden.World.Market.LoyaltyStoreSchema.Upgrade(world);
        Eden.World.Docking.AppliedShipSkinSchema.Upgrade(world);
        Eden.World.Docking.ShipEmblemFittingSchema.Upgrade(world);
        Eden.World.Agents.WarpathSchema.Upgrade(world);
        Eden.World.Characters.HostedOperationSchema.Upgrade(world);
        Eden.World.Exploration.DiscoverySchema.Upgrade(world);
        Eden.World.Exploration.ResourceWarsSchema.Upgrade(world);
        Eden.World.Exploration.AnalysisBeaconSchema.Upgrade(world);
        Eden.World.Combat.PlayerBountySchema.Upgrade(world);
        if (version < 155)
        {
            world.Database.ExecuteSqlRaw(
                """
                DROP INDEX IF EXISTS IX_WorldNpcBounty_NpcId;
                CREATE UNIQUE INDEX IF NOT EXISTS IX_WorldNpcBounty_NpcId_PilotId ON WorldNpcBounty(NpcId,PilotId);
                """
            );
        }
        if (version < 188)
        {
            world.Database.ExecuteSqlRaw(
                """
                UPDATE WorldCorporation
                SET DetailsJson = json_set(DetailsJson, '$.ApplicationsEnabled', json('true'))
                WHERE CapsuleerFoundingSystemId IS NOT NULL AND ClosedAt IS NULL
                    AND EXISTS (SELECT 1 FROM WorldCapsuleerAgent WHERE PilotId = WorldCorporation.CeoId);
                """
            );
        }
        if (version < CapsuleerCheckpointMigration.Version)
        {
            CapsuleerCheckpointMigration.RemoveEmbeddedCollision(world);
        }
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldMapStatistics(Id INTEGER PRIMARY KEY CHECK (Id=1), Payload TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS WorldMapActivity(Id INTEGER PRIMARY KEY, Payload BLOB NOT NULL);
            CREATE TABLE IF NOT EXISTS WorldFleetState(Id INTEGER PRIMARY KEY CHECK (Id=1), Payload TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS WorldStarterShipcasterUse(
                PilotId INTEGER PRIMARY KEY REFERENCES WorldPilot(Id) ON DELETE CASCADE, UsedAt INTEGER NOT NULL);
            """
        );
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldActivityRewardTick(
                PilotId INTEGER NOT NULL REFERENCES WorldPilot(Id) ON DELETE CASCADE,
                DueAt INTEGER NOT NULL, SkillPoints INTEGER NOT NULL CHECK (SkillPoints >= 0),
                Bounties TEXT NOT NULL, PRIMARY KEY (PilotId,DueAt));
            """
        );
        if (version < DevelopmentMarketOrderMigration.Version)
        {
            DevelopmentMarketOrderMigration.RemoveUnusedAsks(world);
        }
        if (version < RetiredMiningForemanLinkMigration.Version)
        {
            RetiredMiningForemanLinkMigration.Convert(world, catalog, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        }
        if (version < RetiredNpcTrafficMigration.Version)
        {
            RetiredNpcTrafficMigration.RemoveCompletedTraffic(world, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
            // Commit the schema and sanitized rows first. A restart retries reclamation if interrupted.
            world.Database.ExecuteSqlRaw($"PRAGMA user_version={RetiredNpcTrafficMigration.Version - 1}");
            history.Commit();
            history.Dispose();
            // The next startup step copies the file into RAM, including freelist pages.
            if (world.Database.SqlQueryRaw<int>("PRAGMA freelist_count").AsEnumerable().Single() > 0)
            {
                world.Database.ExecuteSqlRaw("PRAGMA temp_store=FILE; VACUUM;");
            }
            world.Database.ExecuteSqlRaw($"PRAGMA user_version={CurrentVersion}");
            return;
        }
        world.Database.ExecuteSqlRaw($"PRAGMA user_version={CurrentVersion}");
        history.Commit();
    }
}
