# Client RPC route inventory

Client build: **3662168**. Eden comparison base: `4054598f3087ea5f7a4384d09eadaa5d7171efc6`.

Archive SHA-256: `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

Scanned **12,789 modules** / **171,678 code objects** without executing client code.

| Classification | Unique service/method pairs |
| --- | ---: |
| compatibility-review | 36 |
| handler-candidate | 902 |
| no-handler-found | 426 |

Unresolved dynamic selectors: **30**. Decode/analysis failures: **0**.

## Interpretation

- **no-handler-found**: a statically traced client RPC has no matching Eden source candidate. Prioritize for review.
- **compatibility-review**: only compatibility dispatch candidates were found. Some replies are valid; others conceal missing features.
- **handler-candidate**: a dispatch source candidate exists. This is not proof of supported arguments, persistence or gameplay.
- `@skills` and `@inventory` identify returned bound objects; inventory candidates include Eden's container aliases.
- `routes.json` retains every detected call site; `routes.csv` is the sortable inventory; `unresolved.csv` preserves dynamic selectors.

This is a static lower bound, not an exhaustive list of everything the client or server can do. Dynamic service/method names,
cross-module wrappers, HTTP/gateway APIs, native binary calls and data-driven dispatch can escape this scan. Branches are inspected
linearly; dead, developer-only, deprecated and feature-flagged calls are included and need triage. The scanner follows literal
remote selectors, module string constants, moniker factories, simple local aliases, self attributes and four rounds of
remote-return wrapper summaries. It records explicit Carbon remote calls and the automatic MachoBindObject/MachoResolveObject
routes at literal Moniker factory sites. Shared engine modules include proxy and server branch references.
Local service GUIDs connect return summaries across modules. Explicit pinned-client bridges cover Michelle's remote park and
invCache's dynamic manager/container wrappers. Inventory methods can be local cache operations and require per-call review.
Remote method references are included, covering callbacks passed to thread/session helpers; reachability is not established.
The pinned CSPAChargedAction string dispatcher is traced explicitly, including mail sending.
Server candidates match paired dispatch tuple patterns, dispatch guards and verified indirect aliases.
Exact tuple matches are preferred in the evidence column.
A source candidate may represent a different guard branch. Argument/location/role restrictions and partial implementations need review.

The Capitals and fighters update resolves the two historical `fighterMgr` gaps below. The movement, abandonment and
recovery calls have focused gameplay validation. [Fighter lifecycle](../protocol/capital-logistics.md#fighter-movement-recovery-and-refuelling)

The corporation administration update resolves the historical `RegisterNewAcceptStructureSettings` and
`RegisterNewAggressionSettings` gaps. [Corporation administration preferences](../protocol/corporations.md#friendly-fire-and-structure-transfer-preferences)

The Fleets update resolves the historical `LoadFleetSetup` gap on the bound fleet object.
[Saved fleet setup calls](../protocol/fleets.md#saved-fleet-setups)

## No handler found, grouped by service

| Service | Count | Methods |
| --- | ---: | --- |
| `tourneyMgr` | 40 | `AbortCountdown`, `AddPlayer`, `BanShip`, `BanShipType`, `CleanupGrid`, `CompletePregameChecks`, `CreateMatch`, `ExecuteMemberChange`, `FinalizeBans`, `GetActiveMatchForCamera`, `GetFancyDetails`, `GetMatchSystem`, `GetPotentialMatches`, `GetTeamMembers`, `GetTourneySetup`, `IsOtherMatchInProgress`, `LockMemberList`, `MachoBindObject`, `MachoResolveObject`, `MatchCompleted`, `OverrideDroneRestrict`, `OverrideError`, `OverrideFleetBossID`, `OverrideLockRestrict`, `OverrideMoveRestrict`, `OverrideWarpRestrict`, `QueryShipList`, `RemovePlayer`, `RemoveSelfFromReferees`, `ResetMatch`, `ReturnAllPlayers`, `ReturnTeamPlayers`, `StartAutobanning`, `StartCountdown`, `TeleportPlayers`, `TeleportRefHome`, `TeleportToArena`, `TeleportToStation`, `UnlockMemberList`, `UpdateFleetDetails` |
| `petitioner` | 31 | `AddPetitionRating`, `CancelPetition`, `ClaimPetition`, `ClosePetition`, `CreatePetition`, `DeletePetition`, `EscalatePetition`, `GetCategories`, `GetCategoryHierarchicalInfo`, `GetCategoryProperties`, `GetClaimedPetitions`, `GetClientPickerInfo`, `GetLog`, `GetMyPetitionsEx`, `GetPetitionMessages`, `GetPetitionQueue`, `GetQueues`, `GetUnreadMessages`, `GetUserCatalogCountry`, `GetZendeskJwtLink`, `HasOpenTickets`, `IsSerenity`, `IsZendeskEnabled`, `IsZendeskSwapEnabled`, `MarkAsRead`, `MayPetition`, `PetitioneeChat`, `PetitionerChat`, `PropertyPopulationInfo`, `UnClaimPetition`, `UpdatePetitionRating` |
| `posMgr` | 23 | `AnchorOrbital`, `AnchorStructure`, `AssumeStructureControl`, `ChangeStructureProvisionType`, `GetConsumptionFactor`, `GetControlTowers`, `GetMoonForTower`, `GetMoonProcessInfoForTower`, `GetSiloCapacityByItemID`, `GetStarbasePermissions`, `GetTowerNotificationSettings`, `GetTowerSentrySettings`, `LinkResourceForTower`, `MachoBindObject`, `MachoResolveObject`, `OnlineOrbital`, `RelinquishStructureControl`, `RunMoonProcessCycleforTower`, `SetStarbasePermissions`, `SetTowerNotifications`, `SetTowerPassword`, `SetTowerSentrySettings`, `UnanchorOrbital` |
| `ProjectDiscovery` | 18 | `fix_task_id`, `get_is_player_entitled_to_tutorial_reward`, `get_maximum_bonus_samples`, `get_new_task`, `get_player_state`, `get_player_statistics`, `get_project_id`, `get_remaining_bonus_samples`, `get_total_needed_xp`, `get_tutorial_completion_status`, `get_tutorial_level`, `get_tutorial_xp_reward`, `give_tutorial_rewards`, `increase_tutorial_level`, `new_training_task`, `post_classification`, `reset_tutorial`, `skip_tutorial` |
| `operationsManager` | 16 | `activate_operation_in_solar_system`, `block_task`, `complete_category_for_character`, `get_active_category_id`, `get_category_state`, `get_character_progress`, `get_mission_avoidance_systems`, `get_operations_completed_at_least_once`, `get_tutorial_state`, `has_skipped_tutorial`, `is_category_complete`, `is_main_tutorial_finished`, `process_client_event`, `skip_task`, `start_site`, `unblock_task` |
| `bountyProxy` | 13 | `AddToBounty`, `GMClearBountyCache`, `GMReimburseBounties`, `GetMyBounties`, `GetTopAllianceBounties`, `GetTopAllianceBountyHunters`, `GetTopCorpBounties`, `GetTopCorporationBountyHunters`, `GetTopPilotBounties`, `GetTopPilotBountyHunters`, `SearchAllianceBounties`, `SearchCharBounties`, `SearchCorpBounties` |
| `seasonManager` | 13 | `challenge_is_dormant`, `claim_challenge_rewards`, `claim_goal_reward`, `fill_up_and_return_challenges_for_character`, `get_challenge`, `get_challenge_expiration_date`, `get_character_progress_by_character_id`, `get_loot_table_by_typeID`, `get_max_active_challenges`, `get_season_end_time`, `process_client_event`, `reload_fsd_data`, `select_season` |
| `userSvc` | 12 | `ActivateCharacterReSculpt`, `ActivateMultiTraining`, `ActivateSoulboundMultiTraining`, `CastDownvote`, `CastUpvote`, `CreateRedeemTokenQA`, `GetUpdatedMultiCharacterTraining`, `GetUserToken`, `InvalidateMultiCharacterTrainingCache`, `ProcessEVESessionCreated`, `ReportBot`, `ReportISKSpammer` |
| `machoNet` | 11 | `CheckACL`, `ForwardCharacterNotification`, `GetConnectedClusterMode`, `GetConnectedClusterName`, `GetConnectionProperties`, `GetGlobalConfig`, `GetNodeFromAddress`, `GetPolarisExternalTunnelingAddress`, `NoBlock`, `ReloadClientCodeHash`, `SetGlobalConfigValue` |
| `beyonce` | 9 | `AdminGetBubbleID`, `CmdAbortSelfDestructStructure`, `CmdSelfDestructStructure`, `CmdTransferCorpAssetOwnership`, `CmdTurboDock`, `GetCapacityOfSiphon`, `GetContainerExpiryDate`, `GetOperationSpawnpointPosition`, `GetRelativity` |
| `kiringMgr` | 9 | `ActivateRedeemingCode`, `GetAntiAddictionCode`, `GetEveGuardServerAddress`, `GetKiringConfiguration`, `GetSAuthAid`, `IsMonochromeStyleEnabled`, `PerformKiringServerSideAuthenticationFromCode`, `PlaceKiringOrder`, `ShouldKickCheater` |
| `pvpFilamentMgr` | 9 | `AbyssalPVPEndGateActivation`, `GetActiveEvents`, `GetAllEvents`, `GetCharacterStatistics`, `GetLeaderboard`, `GetMostRecentEvent`, `GetNextEventDate`, `JoinPVPQueue`, `LeavePVPQueue` |
| `essMgr` | 8 | `AttemptLinkToMainBank`, `AttemptLinkToReserveBank`, `GetMainBankTheftsForClientSolarSystem`, `GetReserveBankTheftsForClientSolarSystem`, `IsClientLinkedToReserveBank`, `RequestMainBankUnlink`, `RequestReserveBankUnlink`, `RequestUnlockReserveBank` |
| `ingamereport` | 8 | `report_exploit_abuse`, `report_gambling`, `report_inappropriate_character_name`, `report_inappropriate_language`, `report_macro_use`, `report_offensive_mail`, `report_other`, `report_questionable_transaction` |
| `node_graph` | 8 | `process_client_blackboard_request`, `process_client_graph_message`, `qa_start_node`, `qa_stop_active_nodes`, `qa_stop_node`, `qa_stop_node_graph`, `qa_subscribe`, `qa_unsubscribe` |
| `crateService` | 7 | `ClaimFitting`, `ClaimLoot`, `ClaimLootFromCrateStack`, `ClaimSkillBundle`, `GetCrateLocation`, `OpenCrate`, `PeekInsideFixedCrate` |
| `keeper` | 7 | `GetLevelEditor`, `GetOperationSpawnpointSolarSystem`, `GotoRoom`, `IsOperationSite`, `MachoBindObject`, `MachoResolveObject`, `PlayDungeon` |
| `structureProfiles` | 7 | `ChangeProfiles`, `CreateProfile`, `DeleteProfile`, `DuplicateProfile`, `SaveProfileSettings`, `SetDefaultProfile`, `UpdateProfile` |
| `warRegistry` | 7 | `GMActivateDefender`, `GMDeactivateDefender`, `GMExtendAllyContract`, `GMJoinDefender`, `GMSetDeclareTime`, `GMSetWarFinishTime`, `UnBind` |
| `abyssal_content_manager` | 6 | `GenerateAbyssEncounterContent`, `GenerateContentFromExistingPlan`, `GetContentDetailsForShipLocation`, `MachoBindObject`, `MachoResolveObject`, `generate_abyss_npc_spawn_report` |
| `contextualOfferMgr` | 6 | `TrackOfferBuyPress`, `TrackOfferClosed`, `TrackOfferDelivered`, `TrackOfferPurchased`, `TrackOfferPurchasedSeen`, `TrackOfferSeen` |
| `alert` | 5 | `BeanDelivery`, `GetLogModeForError`, `GroupBeanDelivery`, `SendClientStackTraceAlert`, `SendProxyStackTraceAlert` |
| `authentication` | 5 | `AccruedTime`, `AmUnderage`, `Login`, `Logout`, `SetLanguageID` |
| `dungeon` | 5 | `DEGetArchetypes`, `DEGetDungeons`, `DEGetFactions`, `DEGetRoomObjectPaletteData`, `DEGetRooms` |
| `planetMgr` | 5 | `GMAddCommodity`, `GMConvertCommandCenter`, `GMForceInstallProgram`, `GMGetLocalDistributionReport`, `GMRunDepletionSim` |
| `XmppChatMgr` | 4 | `EnsureResourceWarsChannelExists`, `GMMute`, `GMUnmute`, `GrantChannelOwnership` |
| `activityMgr` | 4 | `ActivitySeen`, `GetActivitiesPopState`, `GetActivityBadgeStatuses`, `SetActivitiesPopState` |
| `charUnboundMgr` | 4 | `GetCharacterInfo`, `ToggleValidation`, `UpdateCharacterBloodline`, `UpdateCharacterGender` |
| `i2` | 4 | `GetItem`, `IsPrimed`, `MachoBindObject`, `MachoResolveObject` |
| `@inventory` | 3 | `ClearCharges`, `QALockItem`, `QAUnlockItem` |
| `@systemScan` | 3 | `QAOverrideProbeExpiry`, `QAScanSites`, `SetActivityState` |
| `bannedwords` | 3 | `check_search_words_allowed`, `check_words_allowed`, `fetch_regexes` |
| `corpRegistry` | 3 | `RegisterNewAcceptStructureSettings`, `RegisterNewAggressionSettings`, `UnBind` |
| `dogmaIM` | 3 | `AddTargetOBO`, `FullyDescribeAttribute`, `RemoveTargetOBO` |
| `map` | 3 | `GetDeadspaceAgentsMap`, `GetDeadspaceComplexMap`, `GetRecentSovActivity` |
| `planetOrbitalRegistryBroker` | 3 | `GetSettingsInfo`, `RevertOrbitalsToInterBus`, `UpdateSettings` |
| `serviceGatewayMgr` | 3 | `qa_disable_hijack_mode`, `qa_enable_hijack_mode`, `qa_is_hijack_mode_enabled` |
| `shipCosmeticsMgr` | 3 | `GMExpireSkinLicense`, `GiveSkin`, `RemoveSkin` |
| `sovMgr` | 3 | `AcquireSkyhooks`, `DestroySkyhooks`, `SetSovHubFuelAccessGroup` |
| `structure` | 3 | `JettisonStructureFuel`, `MachoBindObject`, `MachoResolveObject` |
| `survey` | 3 | `ClaimSurveyRewards`, `GetActiveSurveyID`, `PerformSurveyChecks` |
| `trademgr` | 3 | `GetCapacity`, `MultiMerge`, `StackAll` |
| `voidSpaceMgr` | 3 | `ClientIsReady`, `VoidSpaceEndGateActivation`, `VoidSpacePlayerJump` |
| `@skills` | 2 | `CharStartTrainingSkill`, `GetSkillBundleInfo` |
| `FastCheckoutService` | 2 | `BuyOffer`, `GetOffersForUser` |
| `browserLockdownSvc` | 2 | `GetDefaultHomePage`, `IsBrowserInLockdown` |
| `cache` | 2 | `Rowset`, `Setting` |
| `charMgr` | 2 | `GetCohortsForCharacter`, `LogSettings` |
| `communityTrackMgr` | 2 | `change_qa_mode`, `get_instance_attributes_public` |
| `crimewatch` | 2 | `RespondToDuelChallenge`, `StartDuelChallenge` |
| `dynamicResourceCacheMgr` | 2 | `GetESSReserveBankKeys`, `GetESSSystemDetails` |
| `entity` | 2 | `CmdUnanchor`, `GetDebugSpawnPoolFleetEnemyClusters` |
| `eveguard_report` | 2 | `heartbeat_started`, `heartbeat_stopped` |
| `fighterMgr` | 2 | `CmdAbandonFighter`, `CmdScoopAbandonedFighterFromSpace` |
| `infoGatheringMgr` | 2 | `GetStateAndConfig`, `LogInfoEventsFromClient` |
| `jumpCloneSvc` | 2 | `GetNumClonesInPilotsStructure`, `InstallCloneInStructure` |
| `loadService` | 2 | `GetTotalStats`, `SetConfig` |
| `localizationServer` | 2 | `GetAllTextChanges`, `ReloadFSDPickle` |
| `missionMgr` | 2 | `MachoBindObject`, `MachoResolveObject` |
| `nes_intro` | 2 | `get_nes_intro_state`, `skip_nes_intro` |
| `paperDollServer` | 2 | `UpdateExistingCharacterFull`, `UpdateExistingCharacterLimited` |
| `planetBaseBroker` | 2 | `MachoBindObject`, `MachoResolveObject` |
| `seasonalLoginCampaignManager` | 2 | `claim_reward`, `get_claim_history` |
| `ship` | 2 | `GetShipFittingInfo`, `SetShipPassword` |
| `starterShipcasterTravelMgr` | 2 | `CanCharacterJump`, `CmdJumpThroughStarterShipcaster` |
| `storeManager` | 2 | `buy_offer`, `can_purchase_offer` |
| `taleMgr` | 2 | `GetGlobalWorldEventTales`, `get_active_tales_by_template` |
| `DB2` | 1 | `CallProc` |
| `RWManager` | 1 | `get_closest_rw_stations` |
| `air_npe` | 1 | `skip_air_npe` |
| `allianceRegistry` | 1 | `GMForceAcceptApplication` |
| `billMgr` | 1 | `CharPayBill` |
| `characterEnergyMgr` | 1 | `GetMyEnergyState` |
| `contractProxy` | 1 | `GM_ExpireContract` |
| `debug` | 1 | `Exec` |
| `eject` | 1 | `LaunchShipOrContainerFromWreckOrContainer` |
| `encodedItems` | 1 | `DecodeItem` |
| `eventLog` | 1 | `LogClientEvent` |
| `externalQueueMgr` | 1 | `PublishProxyEvent` |
| `facilityManager` | 1 | `SetFacilityTaxes` |
| `fleetObjectHandler` | 1 | `LoadFleetSetup` |
| `loginCampaignManager` | 1 | `claim_reward` |
| `lookupSvc` | 1 | `LookupKnownLocationsByGroup` |
| `mailMgr` | 1 | `PokePlayerAboutChatMsgGm` |
| `milestoneMgr` | 1 | `ClaimRewards` |
| `notificationMgr` | 1 | `LogNotificationInteraction` |
| `officeManager` | 1 | `TrashImpoundedOffice` |
| `performanceMetricsService` | 1 | `get_performance_metrics` |
| `populationCap` | 1 | `MoveCharacterToNewSystem` |
| `raffleMgr` | 1 | `QA_SeedRaffles` |
| `randomJumpMgr` | 1 | `ActivateRandomJumpFilament` |
| `sessionMgr` | 1 | `RemoveSessionsFromServer` |
| `shipStanceMgr` | 1 | `SetShipStance` |
| `shipcasterTravelMgr` | 1 | `CmdJumpThroughShipcaster` |
| `standingMgr` | 1 | `GetStandingCompositions` |
| `structureAssetSafety` | 1 | `MoveEjectTimeGM` |
| `structureVulnerability` | 1 | `UpdateReinforceTimesFromClient` |
| `tcpRawProxyService` | 1 | `GetESPTunnelingAddressByNodeID` |
| `warpVectorMgr` | 1 | `UseVector` |

## Compatibility candidates

| Route | Eden source |
| --- | --- |
| `ProjectDiscovery.get_player_analysis_kredits` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `RWManager.solarsystem_contains_rw_instances` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `air_npe.get_air_npe_state` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `air_npe.is_air_npe_enabled` | `src/Eden.Protocol/PilotSessions/AccountCompatibilityHandler.cs` |
| `alert.BeanCount` | `src/Eden.Protocol/PilotSessions/AccountCompatibilityHandler.cs` |
| `beyonce.GetFormations` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `cache.GetServerVersionAndBuild` | `src/Eden.Protocol/PilotSessions/AccountCompatibilityHandler.cs` |
| `charMgr.GetSettingsInfo` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `charMgr.SetActivityStatus` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `clientStatLogger.LogString` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `dynamicBountyMgr.GetOutputForClientSolarSystem` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `essMgr.GetDataForClientSolarSystem` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `eventLog.LogClientStats` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `eventLog.LogPlayerRequestedDisconnect` | `src/Eden.Protocol/PilotSessions/AccountCompatibilityHandler.cs` |
| `insurgencySolarsystem.GetAllVisibleCampaigns` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `insurgencySolarsystem.GetLocalCampaignClientSnapshot` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `loginCampaignManager.get_client_campaign_state` | `src/Eden.Protocol/PilotSessions/AccountCompatibilityHandler.cs` |
| `machoNet.GetTime` | `src/Eden.Protocol/PilotSessions/AccountCompatibilityHandler.cs` |
| `map.GetEdencomFortressSystems` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `map.GetEdencomMinorVictorySystems` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `map.GetSecurityModifiedSystems` | `src/Eden.Protocol/PilotSessions/AccountCompatibilityHandler.cs` |
| `map.GetTriglavianMinorVictorySystems` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `milestoneMgr.ProcessCharacterLogon` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `multiLoginBlocker.Login` | `src/Eden.Protocol/PilotSessions/AccountCompatibilityHandler.cs` |
| `pingService.Ping` | `src/Eden.Protocol/PilotSessions/AccountCompatibilityHandler.cs` |
| `seasonManager.get_season_data_for_character` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `seasonalLoginCampaignManager.get_active_campaign` | `src/Eden.Protocol/PilotSessions/AccountCompatibilityHandler.cs` |
| `securityMgr.get_modified_systems` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `shipCosmeticsMgr.GetEnabledCosmetics` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs`, `src/Eden.Protocol/PilotSessions/AccountCompatibilityHandler.cs` |
| `shipKillCounter.GetItemKillCountPlayer` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `standingMgr.GetNPCNPCStandings` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `stationSvc.GetStationItemBits` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `subscriptionMgr.GetCloneGrade` | `src/Eden.Protocol/PilotSessions/AccountCompatibilityHandler.cs` |
| `userSvc.GetCreateDate` | `src/Eden.Protocol/PilotSessions/AccountCompatibilityHandler.cs` |
| `userSvc.GetMultiCharactersTrainingSlots` | `src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs` |
| `userSvc.GetUserName` | `src/Eden.Protocol/PilotSessions/AccountCompatibilityHandler.cs` |
