# Eden emulator feature audit

**November 30, 2026 · Client build 3662168 · Eden revision `8b1e1dbb`**

Eden implements the core sandbox for solo play and small groups. Pilots can fit and fly ships, fight and lose them, run
missions and exploration sites, mine and manufacture goods, trade, and organize into fleets, corporations, and alliances.
Focused automated tests exercised several of those loops across checkpoints and restarts. The original audit's largest
gaps were **mission and encounter breadth, corporation-scale industry and trade, and native client service coverage**.

The audit uses the published revision because the local checkout was 18 commits behind. The estimated scores give full
credit to working workflows, half credit to materially limited workflows, and zero credit to missing gameplay or
compatibility-only replies. Catalog and protocol counts use the measured denominators shown. The scope follows the pinned
client and Eden's documented goals for hosting and autonomous players.
[Audited revision](https://github.com/CJ-SPT/Eden/commit/8b1e1dbb86b3fe921a3c8af1a0e0a951b4f23241) ·
[Feature notes](feature-notes.md) ·
[CCP gameplay reference](https://support.eveonline.com/hc/en-us/categories/200527101-Gameplay-Features)

Subsequent updates revise the scores for
[accounts and character lifecycle](#accounts-and-character-lifecycle-update-december-1-2026),
[skills and clones](#skills-and-clones-update-december-1-2026),
[flight and navigation](#flight-and-navigation-update-december-1-2026),
[inventory, docking, and assets](#inventory-docking-and-assets-update-december-1-2026),
[Star Map, bookmarks, and Agency](#star-map-bookmarks-and-agency-update-december-1-2026),
[combat, ship loss, and Crimewatch](#combat-ship-loss-and-crimewatch-update),
[Fitting and Dogma](#fitting-and-dogma-update-december-1-2026),
[Capitals and fighters](#capitals-and-fighters-update-december-1-2026),
[Abyssal Deadspace](#abyssal-deadspace-update-december-2-2026),
[Market, wallets, LP, and PLEX](#market-wallets-lp-and-plex-update-december-2-2026),
[Mining, compression, and salvage](#mining-compression-and-salvage-update-december-2-2026),
[Scanning, hacking, and exploration](#scanning-hacking-and-exploration-update-december-2-2026),
[Wormholes](#wormholes-update-december-2-2026),
[Industry and reprocessing](#industry-and-reprocessing-update-december-2-2026),
[Planetary industry](#planetary-industry-update-december-2-2026),
[Contracts and direct trade](#contracts-and-direct-trade-update-december-2-2026),
[Chat, mail, and social tools](#chat-mail-and-social-tools-update-december-2-2026),
[Fleets](#fleets-update-december-3-2026),
[Corporations, alliances, and wars](#corporations-alliances-and-wars-update-december-2-2026),
[Upwell structures](#upwell-structures-update-december-2-2026),
[Nullsec sovereignty](#nullsec-sovereignty-update-december-4-2026),
[published ships](#ships-marked-complete-update-december-2-2026),
[published modules](#published-module-inventory-closure),
[published charges](#published-charge-inventory-closure), and
[published drones](#published-drone-inventory-closure). The other measured inventories and scores refer to
the original audit revision.

## Pilot, ship, and combat

| Category | Completion | Implemented | Main gaps |
| --- | ---: | --- | --- |
| Accounts and character lifecycle | **100%** | Launcher registration, encrypted login, self-service password and session controls, character creation and selection, portraits and appearance editing, certificate-backed resculpts, biomass, language settings, safe logoff, return to selection, and PLEX-funded account entitlements. | Eden-hosted scope complete. [Account management](launcher.md#account-management-api) · [Appearance](protocol/characters.md#post-creation-character-appearance) · [Entitlements](protocol/characters.md#timed-omega-and-multiple-character-training) |
| Skills and clones | **100%** | Persistent training queues, Multiple Character Training, skill plans, books, remaps, free SP, extraction and injection, Expert Systems, cerebral accelerators, combat boosters with side effects, all 837 published physical-slot implants, home stations, and jump clones including Upwell and mobile bays. | Eden-hosted scope complete. [December 1 validation](#skills-and-clones-update-december-1-2026) · [Character progression](protocol/characters.md) |
| Flight and navigation | **100%** | Manual steering, align, approach, orbit, keep-at-range, warp, autopilot, stargate travel and cloak, docking and protected undocking, shared motion, compound fixed colliders, empire Warzone shipcasters, and all 33 published general travel filaments. | Eden-hosted scope complete. [December 1 validation](#flight-and-navigation-update-december-1-2026) · [Navigation](protocol/navigation.md) |
| Star Map, bookmarks, and Agency | **100%** | Route planning, personal and shared bookmarks, folder access, population, jump and kill history, sovereignty and industry overlays, 165 victory-system markers, the DED Agents Report, and native discovery for agents, sovereignty ore, ice, Faction Warfare, Incursions, and hosted Homefront, Pirate Insurgency, Ice Heist, and Pochven sites. | Eden-hosted discovery scope complete. [December 1 validation and scope](#star-map-bookmarks-and-agency-update-december-1-2026) · [Map records](protocol/navigation.md) · [Agency records](protocol/agency.md) |
| Inventory, docking, and assets | **100%** | Hangars and specialized holds, stack transfers, assembly and confirmed repackaging, audited containers and anchoring, boarding and wreck custody, corporation and Upwell deliveries, asset search and valuation, and asset safety recovery. | Eden-hosted scope complete. [December 1 validation](#inventory-docking-and-assets-update-december-1-2026) · [Inventory protocol](protocol/inventory.md) |
| Fitting and Dogma | **100%** | Fitting budgets, skills and hull bonuses, modifier stacking, rigs, charges and weapon groups, saved fits and Multifit, heat and nanite repair, strategic cruiser subsystems, tactical ship modes, reactive hardeners, specialized weapons, and per-item module and drone mutations. | Eden-hosted scope complete. [December 1 validation and scope](#fitting-and-dogma-update-december-1-2026) · [Fitting](protocol/fitting.md) |
| Combat, ship loss, and Crimewatch | **100%** | Targeting, turrets and missiles, drones, repairs and logistics, EWAR and tackle, launched and anchored interdiction, stasis webification probes, safety and aggression timers, native duels, kill rights, CONCORD squad reuse and sentries, ship and pod loss, insurance, escape bays, and kill reports. | Eden-hosted scope complete. [Validation and scope](#combat-ship-loss-and-crimewatch-update) · [Combat](protocol/combat.md) · [Interdiction](protocol/interdiction.md) |
| Capitals and fighters | **100%** | Cynos, bridges and conduits, jump freighters, Black Ops, dread and FAX roles, carrier and supercarrier fighters, Titan weapons, Rorqual services, fleet hangars, refitting, maintenance bays, clone vats, and the published ship and Standup fighter abilities and lifecycle. | Eden-hosted scope complete. [December 1 validation and scope](#capitals-and-fighters-update-december-1-2026) · [Capital logistics](protocol/capital-logistics.md) |

## Activities, PvE, and production

| Category | Completion | Implemented | Main gaps |
| --- | ---: | --- | --- |
| Agents and missions | **34.4% of catalog** | **996 of 2,892** definitions admitted. Combat, courier, mining, Data Center, Paragon, R&D, and militia missions work, along with all 100 career agents and 227 epic-arc stages. | **1,896** blocked definitions. Major groups require additional lifecycles, verified NPC rosters and objective scripts, trade mechanics, chain bindings, or level-five encounter rules. Non-Data-Center COSMOS remains open. [Missions](missions.md) · [Definition audit](data/mission-support-3662168.csv) |
| Known-space NPCs and combat sites | **65%** | Belt pirates, guards, convoys, mining fleets, Clone Soldiers, NPC weapons and EWAR, bounties and wrecks, **199** ordinary anomalies, and **52** DED layouts. Major Threat sites respond to sovereignty upgrades. | Many unrated and multi-stage expeditions, broader Homefront and Pochven encounter coverage, and pirate strongholds. ESS and Dynamic Bounty System reads are compatibility responses. [Combat sites](protocol/combat.md) · [DED evidence](protocol/information.md) · [CCP Homefront scope](https://support.eveonline.com/hc/en-us/articles/9188830559004-Homefront-Operations) |
| Scanning, hacking, and exploration | **100%** | D-scan, ship and cargo scans, timed core and combat probe travel and recall, scan-to-warp, moon surveys, six hacking profiles, **20** Ghost Site identities, and **20** rare exploration identities. | Eden-hosted scope complete. [Scope and validation](#scanning-hacking-and-exploration-update-december-2-2026) · [Information and exploration](protocol/information.md#probe-travel-hacking-boards-and-rare-exploration) |
| Wormholes | **100%** | Persistent connections and polarization, **3,805** static slots across **2,604** mapped systems, Thera, C13 and Drifter-hive routes, class effects, Sleeper encounters, ore, ice, fullerite, and C5/C6 capital and Drifter escalations. | Eden-hosted scope complete. [Scope and validation](#wormholes-update-december-2-2026) · [Wormhole protocol](protocol/wormholes.md#mapped-statics-and-high-class-escalations) |
| Abyssal Deadspace | **100%** | All **35** PvE filaments, **20** seeded encounter families, solo and cooperative pockets, optional extraction loot, renewable survey-database buyers, **441** published mutation programs, and rotating solo, team, and free-for-all Proving Grounds with persistent results and rewards. | Eden-hosted scope complete. [Validation and scope](#abyssal-deadspace-update-december-2-2026) · [Abyssal Deadspace](protocol/abyssal.md#seeded-rooms-acquisition-and-proving-grounds) |
| Sansha Incursions | **85%** | **15** site identities, rotating high-, low-, and nullsec focuses, objectives and gates, damage and logistics participation, ISK and banked LP, mothership rewards, an LP journal, and roaming Sansha. | Authored rooms, waves, loot and balance approximate retail. Some specialist weapon effects have narrower coverage. [Incursion campaigns](protocol/incursions.md#security-campaigns-and-system-effects) |
| Empire Faction Warfare | **80%** | Both warzones, pilot and organization enlistment, frontline state, complexes, battlefields, Advantage, hub conquest, militia missions, rank and LP, bot patrols, and travel through the four empire shipcasters. | Limited mission and encounter variants, construction and combat damage for shipcaster beacons, and parts of reward and upgrade parity. Pirate Insurgency reads expose a zero-progress baseline. [Faction Warfare](protocol/faction-warfare.md) · [Compatibility records](protocol/compatibility.md) |
| Mining, compression, and salvage | **100%** | Renewable ore, ice and gas sites, Mercoxit, crystals and residue, mining drones and Excavators, ledgers, refinery and fleet compression, manual and automatic moon harvesting, Bulwark reserves, tractors, and module and drone salvage. | Eden-hosted scope complete. [Scope and validation](#mining-compression-and-salvage-update-december-2-2026) · [Mining and economy](feature-notes.md#mining-industry-and-economy) |
| Industry and reprocessing | **100%** | Personal and corporation production, research, copying, invention and reactions, skill-based remote jobs, refinery and engineering rigs, access-list fees, activity-specific indices, all 119 reaction formulas, erratic refining, and supercapital construction at qualifying Sotiyos. | Eden-hosted scope complete. [Scope and validation](#industry-and-reprocessing-update-december-2-2026) · [Industry protocol](protocol/industry.md#corporation-jobs-facility-pricing-and-production-inputs) |
| Planetary industry | **100%** | Persistent colonies, **68** processing schematics, shared resource geography with depletion and recovery, native colony templates, launches, and corporation customs offices with deployment, transfers, taxes, combat, reinforcement and repairs. | Eden-hosted scope complete. [Scope and validation](#planetary-industry-update-december-2-2026) · [Planetary industry](protocol/planetary.md) |

## Economy, organizations, and territory

| Category | Completion | Implemented | Main gaps |
| --- | ---: | --- | --- |
| Market, wallets, LP, and PLEX | **100%** | NPC-station and Upwell markets, personal and corporation resting orders, wallet divisions, escrow, Multibuy, regional PLEX trading and Vault, all captured LP offers, and HyperNet Relay. | Eden-hosted scope complete. [Validation and scope](#market-wallets-lp-and-plex-update-december-2-2026) · [Market protocol](protocol.md#mining-industry-and-markets) |
| Contracts and direct trade | **100%** | Personal and corporate item exchanges, auctions and couriers, organization assignments, NPC station and Upwell settlement, sealed package forwarding, bulk offers and cancellation, and docked trade in items, ISK and vault PLEX. | Eden-hosted scope complete. [Scope and validation](#contracts-and-direct-trade-update-december-2-2026) · [Contracts](protocol/contracts.md) · [Inventory and trade](protocol/inventory.md) |
| Chat, mail, and social tools | **100%** | TLS XMPP Local, organization, private and help channels, persistent player channels with access controls and moderation, authorized chat history, mail including paid list posts, contacts, watchlists, inboxes, calendars, and notepad. | Eden-hosted scope complete. [Scope and validation](#chat-mail-and-social-tools-update-december-2-2026) · [Social services](protocol/social.md) |
| Fleets | **100%** | Persistent fleets and Finder adverts, two-minute reconnect grace, offline invitations, saved setups, all six warp formations, hierarchy and applications, regroup, target tags, watchlists, Command Bursts, and eligible shared loot and rewards. | Eden-hosted scope complete. [Scope and validation](#fleets-update-december-3-2026) · [Fleet workflows](protocol/fleets.md) |
| Corporations, alliances, and wars | **100%** | Recruitment, roles and titles, shares and votes, wallets and assets, offices and impound, friendly-fire scheduling and transfer preferences, alliance governance and billing, wars, War HQs, allies and reports, automatic corporation goals with ISK rewards, and freelance jobs with Capsuleer Deliveries. | Eden-hosted scope complete. [Scope and validation](#corporations-alliances-and-wars-update-december-2-2026) · [Corporations](corporations.md) · [Alliances and wars](protocol/alliances.md) |
| Upwell structures | **100%** | Pinned deployment, combat and reinforcement, cores and fuel, Access List profiles and service pricing, corporation transfers, Standup area weapons and fighters, tether and repair, economic and clone services, decommissioning and public recovery, and Asset Safety. | Eden-hosted scope complete. [Scope and validation](#upwell-structures-update-december-2-2026) · [Structures](protocol/structures.md) |
| Legacy starbases (POS) | Unscored | Legacy control towers are a separate structure family. | Player-operated starbase gameplay remains open. |
| Nullsec sovereignty | **100%** | Hubs, paid Entosis, command-node campaigns, ADM and capital systems, custody and dissolution, resource upgrades, navigation infrastructure, Skyhook harvesting, raids, reinforcement and transfers, and all four Stability Generators. | Eden-hosted scope complete. [Scope and validation](#nullsec-sovereignty-update-december-4-2026) · [Sovereignty](protocol/sovereignty.md) |

## Client features and emulator platform

| Category | Completion | Implemented | Main gaps |
| --- | ---: | --- | --- |
| Cosmetics and character presentation | **35%** | First-party timed and permanent ship SKIN licenses, applying owned SKINs, Paragon emblem entitlements, ship dirt, portraits and post-creation avatar edits, medals, and corporation palette writes. | SKINR creation and sales, equipping ship emblems, structure paintwork, and equipped character titles. [Ship cosmetics](protocol/inventory.md) · [Character and entitlement records](protocol/characters.md) |
| Guided onboarding, rewards, and live events | **15%** | Career agents provide a working introduction. Eden supports account redemption and basic read adapters for some reward windows. | The native AIR tutorial, tracked AIR Career Program goals and rewards, modern achievement claims, seasonal login campaigns, Project Discovery, and tournament administration. [Compatibility handler](../src/Eden.Protocol/Docking/DockedCompatibilityHandler.cs) · [CCP AIR Career Program](https://support.eveonline.com/hc/en-us/articles/5194673685148-AIR-Career-Program) |
| Retail external services | **0%** | Eden provides its own launcher and administrator APIs. | Retail-compatible ESI and SSO, payment checkout, retail account transfers, and a native petition backend. [Eden launcher API](launcher.md#authentication) · [Client service inventory](client-routes/README.md) · [CCP ESI](https://developers.eveonline.com/docs/services/esi/overview/) |
| Autonomous capsuleers | **80%** | Persistent miners, haulers, ratters, explorers, salvagers, industrialists, PvP pilots, and militia patrols. Bots buy, fit and replace ships, move supplies, recruit, form alliances, and contest sovereignty. Eligible work can continue without connected players. | Income-funded replacement pacing needs separate measurement because refit funding is on by default. Broader fit and regional supply variety, unsupported systems, and sustained mixed-load validation remain open. [Population guide](capsuleer-population.md) · [World settings](world-configuration.md#autonomous-population) |
| Catalog and content pipeline | **90%** | Build-pinned import and provenance checks, typed access to **442 datasets**, generated schemas, explicit content admission, and reproducible inventories. | Coverage reporting still misses some implemented fighter and structure roles. Catalog admission, obtainable supply, and runtime behavior need their own evidence. [Catalog adoption](catalog-adoption.md) · [Runtime audit](catalog-runtime-audit.json) |
| World simulation and persistence | **85%** | Authoritative resident world, per-system ownership, transactional economy, migrations, detached checkpoints with retry and recovery, spatial scene filtering, fit caches, and performance diagnostics. | Single-host SQLite persistence. A crash can roll back to the last completed checkpoint. Sustained capacity under combined industry, fleet combat, and background simulation remains unverified. [Runtime architecture](architecture.md#resident-world-and-background-saves) · [Measurement limits](capsuleer-population.md#measurement-limits-and-future-work) |
| Hosting and administration | **80%** | Windows setup, Docker hosting, remote TLS and chat trust, authenticated administration, world tuning and revision history, diagnostics, population and killboard views, catalog browser, and world wipe with backup. | Live pause and resume, online recovery, and multi-node failover. Several settings activate on restart. [Docker hosting](docker.md) · [Administration and tuning](world-configuration.md) |
| Modding and development tools | **75%** | Versioned packages, trusted server plugins, client extensions, persistent mod state, skill authoring, development commands, and working Regional Express and AutoMining examples. | Package activation depends on supported host and client builds. The plugin surface and native-client validation cover a limited set of extension workflows. [Modding](modding.md) |

## Measured inventories

| Measurement | Count | Coverage |
| --- | ---: | ---: |
| Ships admitted by assembly or capsule recovery | 426 / 426 | **100%** |
| Ships marked complete | 426 / 426 | **100%** |
| Modules marked complete | 3,984 / 3,984 | **100%** |
| Playable published modules marked complete | 3,974 / 3,974 | **100%** |
| Charges marked complete | 1,017 / 1,017 | **100%** |
| Drones marked complete | 154 / 154 | **100%** |
| Mission definitions admitted | 996 / 2,892 | **34.4%** |
| Published manufacturing definitions admitted | 4,043 / 4,078 | **99.1%** |
| T2 products reachable in the current supply model | 1,100 / 1,185 | **92.8%** |
| MachoNet pairs with ordinary handler candidates | 912 / 1,364 | **66.9%** |
| Statically referenced gateway request types with candidates | 73 / 234 | **31.2%** |
| All packaged gateway request types with candidates | 77 / 295 | **26.1%** |

The December 2 ship export covers 424 hulls through assembly and both capsule profiles through their native recovery lifecycle.
The original November 30 export admitted 415 and marked 252 complete. Production admission counts recipe definitions.
The current T2 supply graph excludes the three retired Tech II Mining Foreman Links and measures reachability under its modeled inputs.
[Ship coverage export](ship-content-coverage.json) · [Production definitions](production-catalog.json) ·
[T2 supply model](tech-two-supply-audit.json)

The MachoNet scan also found **37** compatibility-only pairs and **415** unmatched pairs, with **30** unresolved dynamic
selectors. The gateway scan found **161** unmatched referenced types and **218** unmatched types across the packaged schemas.
A source candidate can be a stub, a QA route, or a handler with limited argument coverage. These counts reclassify the
checked-in pinned inventories against the audited source. The older totals in the linked inventories are historical.
[MachoNet inventory](client-routes/README.md) · [Gateway inventory](client-routes/gateway.md)

## Automated validation

**36 of 36 focused cases passed** on `8b1e1dbb`. The three builds completed with zero warnings and errors in **39.40 seconds**
combined. Test execution took **52.74 seconds** combined. Each test run used `tools/Test-Feature.ps1 -Filter` with the listed
method selectors combined by OR, using `FullyQualifiedName~` before each selector.

| Run | Passed | Build | Tests | Filter methods |
| --- | ---: | ---: | ---: | --- |
| Core | 11/11 | 36.45 s | 12.35 s | `GatewayTransportTests.LocalDevelopmentGatewayUsesBearerAccountForGoalAccess`, `GateCloakTests.GateArrivalCloaksTheShipUntilMovementOrTheExactDeadline`, `EconomicLifecycleTests.ThreePaidProductionAndTradeCyclesRemainPossibleAfterDepletionRenewalAndReopen`, `PassiveFittingTests.PreviouslyInstalledImplantKeepsSupportedEffectsWhenAnotherTargetIsUnavailable`, `AdministrationTests.AuthenticationProtectsEveryOperationAndRequiresLocalHostAndAntiforgery`, `DockedServicesTests.FittingServiceRequiresTheCurrentStationAndExpiresOnDeparture` |
| World | 10/10 | 1.54 s | 25.77 s | `CareerMissionTests.SoldierOffersTheNextStageOnceAndSettlesTheMissionShipLossAcrossCheckpoint`, `ProbeScanningTests.LaunchScanResolveCombatRewardAndReplacementSurviveRestart`, `IncursionCampaignTests.SitePayoutAndDelayedLoyaltySurviveCheckpointAndSettleOnlyOnVictory`, `MilitiaHubTests.DefendingRepairsTheHubAndOneFinalBlowSchedulesAReopenedOccupationFlip`, `MoonExtractionTests.NativeMoonExtractionSchedulesAndCancelsALinkedCorporationCalendarEventAcrossReopen`, `SovereigntyAdmIntegrationTests.CampaignKeepsSourceAdmAcrossCapitalTransitionNodeLocationAndRestart`, `CapsuleerAllianceTests.FundedRivalsContestAnOwnedHubUnattendedAcrossRestart`, `PlanetaryIndustryTests.ResidentContactsInvalidateOnCommitAndCheckpointRetainsColonyProgress` |
| Multiplayer | 15/15 | 1.41 s | 14.62 s | `CooperativeFleetTests.NativeFleetProxyCreatesEditsListsAndRemovesAdvertWithoutBoundReference`, `PilotLoginTests.RequiresBothLocalTicketAndChallengeProof`, `ContractServiceTests.NativeBulkCancellationReturnsPerContractResultsAndCheckpointsEscrowOnce`, `CapitalTravelTests.ConduitJumpPaysTheHostAndMovesOnlyEligibleConsentingFleetmates`, `XmppChatTests.NativeHelpDirectoryAndRoomsSupportCrossSystemChatOverTls`, `ConcordTests.CriminalAttackSpawnsNativeSquadAndDestroysOnlyTheOffenderOnceWithoutInsurance`, `GatewayRequestsTests.CorporationGoalsCanBeCreatedNotifiedReadAndPersistedWithManualProgress`, `AllianceIntegrationTests.AllianceBookmarkAndStructureGrantsRevokeImmediatelyWithSpecificExceptions` |

The audit also reran both inventory source classifiers, counted admission rows in the mission CSV, and regenerated the
ship and equipment export from the installed pinned catalog in **6.53 seconds**. Full regression, sustained load, and
native-client presentation remain outside the evidence of this audit.
[Focused test runner](../tools/Test-Feature.ps1) ·
[MachoNet classifier](../tools/Audit-ClientRoutes.py) · [Gateway classifier](../tools/Audit-ClientGateway.py)

## Live acceptance

Not performed; agent client testing is disabled.

## Optional maintainer checks

- Run a two-client economy loop from mining and manufacture through sale, refit, ship loss, and replacement, then reconnect after a checkpoint.
- Run a cooperative Abyssal or Incursion site with two native clients and verify entry, objectives, settlement, and reconnect in the client.
- Run a sustained dedicated-host workload with background industry, freight, and fleet combat, and record frame latency, scheduler backlog, and checkpoint time.

## Accounts and character lifecycle update, December 1, 2026

Eden's launcher API lets a signed-in account inspect its profile, change its password, and revoke launcher sessions and
their outstanding tokens and tickets. The default native creator supports docked cosmetic and portrait saves with apparel
and backdrop ownership checks. A redeemed resculpt certificate unlocks full body customization while preserving character
identity. The native New Eden Store buys timed Omega, additional character training certificates and resculpt certificates
with vault PLEX. Timed Omega and additional training persist across checkpoints and use their saved deadlines. When
additional training capacity lapses, the account preserves the highest-SP eligible queues that still fit. Contract escrow
protects held certificates from activation.

Existing permanent Omega accounts retain their saved grade. Account management uses Eden's launcher API and operator
password recovery. The supported creator path uses build 3662168's default settings. CCP web identity, cash checkout and
retail character transfers are covered by the external-services row.
[Launcher API](launcher.md#account-management-api) · [Character appearance](protocol/characters.md#post-creation-character-appearance) ·
[Native store](protocol/characters.md#in-game-new-eden-store-account-offers) ·
[Timed entitlements](protocol/characters.md#timed-omega-and-multiple-character-training)

### Automated validation

The final focused run passed **259 of 259 cases** in **39.31 seconds**, including pinned-client fixture checks. The solution
built in **0.93 seconds** with zero warnings or errors. The final filter combined these selectors using `FullyQualifiedName~`.

| Area | Selectors |
| --- | --- |
| Accounts, hosting and startup | `Eden.Protocol.Tests.Launcher.`, `Eden.Protocol.Tests.Hosting.`, `PilotLoginTests`, `LocalizationServiceTests`, `SafeLogoffTests` |
| Characters and saved worlds | `CharacterAppearanceServiceTests`, `CharacterPortraitTests`, `CharacterCreationTests`, `CharacterDeletionTests`, `WorldMigrationTests` |
| Entitlements and eligibility | `AccountEntitlementTests`, `TrainingCertificateEscrowTests`, `SubscriptionServiceTests`, `GatewayRequestsTests`, `CloneGradeTests`, `PilotTrainingTests`, `RedemptionServiceTests`, `PlexVaultTests`, `CrimewatchTests.WarmCrimewatchSnapshotEnforcesAlphaSafetyAtTheExactOmegaExpiry`, `PlanetaryIndustryTests.ResidentPlanetaryAccessUsesTimedOmegaUntilItsExactDeadline` |

The pinned MachoNet and gateway classifiers completed with zero decode failures. All 16 inspected lifecycle RPCs had handler
candidates. Exact tests exercised the account API, certificate custody, cosmetic and full appearance saves, license notices,
and settlement across expiry and restart. Eight catalog-policy and nine formatting-policy tests passed.
`tools/Format.ps1 -Check` passed in **42.09 seconds** in a clean checkout of the staged changes. The primary workspace's
ignored artifact cache contains third-party XML that the formatter scans. The timed-Omega crimewatch method also passed
after formatting in **9.09 seconds**. Documentation link, anchor and diff checks passed.

An earlier 533-case run exposed a startup fixture that waited on first-run setup. The timeout reproduced on the baseline
`e542fe50`. The updated test exercises the missing-catalog diagnostic for a saved world. The localization packet fixture
now supplies the resident world required when a session tick runs between requests. Both corrected methods passed alone and
in the final filter. The full .NET suite was outside this run.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Save a new portrait, complete a certificate-backed resculpt, then reconnect and compare the character portrait.
- Use the PLEX Vault to buy and activate a training certificate and check the additional queue in Pilot's Services.

## Skills and clones update, December 1, 2026

Eden now consumes combat boosters through the native inventory action, applies their bonuses and rolled side effects,
and persists the result through checkpoints and reconnects. Booster slots reopen at their exact expiry. Biology,
Neurotoxin skills and Alchemist hardwirings affect consumption. Clone transfers and capsule destruction use the pinned
retention flags. Glamourex affects standing rewards at turn-in, and Veilguard extends cloak stabilization against Mobile
Observatory pings. [Combat booster and implant protocol](protocol/characters.md#combat-boosters-and-implant-modifiers) ·
[Mobile Observatory and cloak stabilization](protocol/navigation.md#mobile-observatory-and-cloak-stabilization)

The build 3662168 catalog audit admits all **837** published physical-slot implants and loads all **307** effect-bearing
combat and mixed booster profiles, including **235** Tranquility records. Existing training, fitting, production and
refining calculations use the active clone's effects. The score covers Eden-hosted progression and augmentation
mechanics. The protocol record identifies regional and expired boosters, the Golden Pod cosmetic and the Tactical
Capsuleer Recloner enabler.

### Automated validation

The final solution build took **0.88 seconds** with zero warnings or errors. The focused selection passed
**758 of 758 cases** in **332.89 seconds**. The filter combined the selectors below with `FullyQualifiedName~`.

| Area | Selectors |
| --- | --- |
| Boosters, implants and Brain | `BoosterTests`, `BoosterTimingTests`, `BoosterMutationTests`, `BoosterServiceTests`, `PinnedImplantTests`, `ImplantTests`, `PassiveFittingTests`, `ImplantServiceTests`, `PilotBrainTests` |
| Training, extraction, injection and entitlements | `PilotTrainingTests`, `FreeSkillPointTests`, `SkillInjectorTests`, `SkillInjectorLifecycleTests`, `SkillInjectorServiceTests`, `SkillExtractionTests`, `SkillExtractionLifecycleTests`, `SkillExtractionServiceTests`, `PlanetarySkillExtractionTests`, `CloneGradeTests`, `AccountEntitlementTests` |
| Clone transfer, capsule loss and saved worlds | `JumpCloneTests`, `JumpCloneServiceTests`, `HomeStationTests`, `HomeStationServiceTests`, `CapsuleCombatTests`, `WorldMigrationTests`, `CapitalTravelTests.InstalledRorqualClone`, `CapitalTravelTests.RorqualCloneVat` |
| Production and standing | `IndustryTests`, `ScienceJobTests`, `ReprocessingTests`, `MissionStandingTests`, `MilitiaProgressionTests` |
| Space and resident dependencies | `SpatialModuleTests`, `SpatialModuleProtocolTests`, `SpatialModuleOperationTests`, `GateCloakTests`, `CommandBurstTests`, `CapitalTravelTests.MobileCyno`, `CapitalTravelTests.BlackOpsJumpsToCovertCyno`, `CapitalTravelTests.CovertMobileBeacon`, `CapitalTravelTests.TurretDamagePersistsAndDestructionRetiresFleetDeployable`, `ResidentReadTests.WarmMonitoringAndEmptySceneActivityReadNoSqlAndOpenNoConnections` |

The first combined run found stale full-stack expectations and a duplicate Services group in the extraction fixture.
Exact reproductions on the starting revision `9f0eef89` confirmed the existing failures. The revised cases exercise the
existing separate-stack output behavior and reuse the shared catalog group. All nine corrected cases passed in
**12.23 seconds** before the final combined run.

Both Python policy suites passed, with **8 catalog** and **9 formatting** cases. `tools/Format.ps1 -Check` passed in
**42.83 seconds** on the staged source in an isolated checkout. Catalog fixtures regenerated byte-for-byte.
Documentation link and diff checks passed. Validation used focused .NET selections.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Consume a combat booster and compare the fitting and Augmentations views before and after expiry.
- Swap between clones with different hardwirings and open an Industry preview or reprocessing quote.

## Flight and navigation update, December 1, 2026

Pilots enlisted with any of the four empire militias can use the native Warzone shipcaster controls. Eden supplies
prebuilt landing beacons and rotates the active link. Occupation can disrupt a destination. The fleet travel workflow
consumes one filament, creates a visible and scannable trace, checks links and eligibility at jump time, and commits
eligible arrivals together. Six Needlejacks, seventeen Pochven variants, nine Ice Storm variants, and Exordium account
for all **33 published general travel filaments** in build 3662168.
[Empire shipcasters](protocol/faction-warfare.md#empire-warzone-shipcaster-travel) ·
[Travel filaments](protocol/travel-filaments.md#native-deployment-and-fleet-jump)

Player warp orders sample a bounded landing point. Undocking samples a compatible port and heading, and grants a
30-second lock protection window. Stargate jumps sample a new arrival direction on each transfer. The embedded bake
binds **1,951 static types** to **660 profiles**, including all **32 stargate** and **21 acceleration-gate** types. Server
motion and native Destiny use the same oriented collision primitives for matching gates and fixed scenery.
[Warp and undock variance](protocol/navigation.md#player-warp-and-undock-variance) ·
[Fixed collision geometry](protocol/navigation.md#stargate-and-fixed-scenery-collision-geometry)

The score applies to the hosted travel workflows. Eden uses mesh-derived collision envelopes, a modeled shipcaster
network, and a scheduled Winter Nexus rotation. The collision manifest records 57 fallback types. Beacon construction
and combat damage remain in the Faction Warfare audit. Reward distribution remains in the relevant economy and event
categories. The reference market snapshot has sell orders for 32 published travel filaments. Hosts can issue the
celebration-only Exordium filament through account redemption.
[Collision manifest](protocol/static-collision-3662168.json) · [Account redemption](development-client.md#issuing-account-redeem-rewards)

### Automated validation

The solution build took **14.03 seconds** with zero warnings or errors. The final selection passed **843 cases** with
**one opt-in skip** and zero failures in **551.63 seconds**. The skip was the existing Rhea Standard Market replay,
which requires its catalog and market snapshot setting. The filter joined the selectors below with `FullyQualifiedName~`.

| Area | Selectors |
| --- | --- |
| Flight, docking, and ships | `Eden.Protocol.Tests.Flight`, `Eden.Protocol.Tests.Docking`, `GateActivityProtocolTests`, `CapsuleerTrafficNavigationTests`, `SafeLogoffTests`, `TargetingTests`, `InterdictionTests`, `TackleTests`, `StructureControlTests`, `CovertMobileBeaconSupportsFleetPortalWithHostFuel` |
| Warzone and native protocol | `WarzoneShipcasterTests`, `FactionWarzoneProtocolTests`, `FactionWarzoneFoundationTests`, `BlueMarshalTests`, `ServerServicesTests` |
| Destinations, grids, and storage | `MissionGateTests`, `MissionLayoutTests`, `BookmarkServiceTests`, `ProbeScanningTests`, `DirectionalScanningTests`, `MoonMiningWarpTests`, `DedAndGhostSiteTests`, `IncursionSiteTests`, `WormholeTravelTests`, `WorldMigrationTests` |

Both exact catalog checks passed with the embedded payload, and the payload and provenance manifest regenerated
byte-for-byte. Warmed launcher and filament trace reads used zero SQL commands, database connections, and fitting
rebuilds in the focused tests. Both Python policy suites passed, with **8 catalog** and **9 formatting** cases.
`tools/Format.ps1 -Check` passed in **40.70 seconds** on a clean snapshot of the staged source. The workspace run
included unformatted NuGet XML in an ignored cache. Local documentation links, anchors, and diff checks passed.
Validation used focused .NET selections.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Jump through an active empire shipcaster while a second client observes departure.
- Scan a Needlejack trace, then jump with a linked fleet member after spool-up.
- Undock and approach a stargate to inspect launch protection, placement, and hull contact in the client.

## Inventory, docking, and assets update, December 1, 2026

- Audit-log secure containers save and page their history, enforce password and disposal rules, and support transfers
  through personal inventory and corporation offices. Division rights govern taking contents. The separate Container
  Take role governs withdrawing a complete corporation container. Docked transfers preserve contents and lock state.
  Confirmed rigged-ship repackaging returns eligible cargo and fittings, applies the rig rules and ends insurance.
  [Audited containers](protocol/inventory.md#audited-cargo-containers-and-corporation-custody) ·
  [Confirmed ship repackaging](protocol/inventory.md#confirmed-rigged-ship-repackaging)
- NPC corporation deliveries move Market Deliveries into office divisions and transfer eligible stacks, occupied
  containers and inactive fitted hulls to members. Upwell Deliveries accept authorized corporation sources and retain
  a delivered hull's identity and contents until the recipient claims it. Delivered asset safety wraps appear in the
  native recovery tree, and personal wraps and their contents are searchable. The native View Contents menu can inspect
  owned remote hulls and authorized local corporation hulls.
  [Corporation deliveries](protocol/corporations.md#native-corporation-asset-deliveries) ·
  [Upwell deliveries](protocol/structures.md#upwell-delivery-ownership-transfers) ·
  [Asset safety and previews](protocol/inventory.md#delivered-asset-safety-and-ship-contents-previews)
- Upwell docking denials distinguish loss of access from an oversized hull. NPC repair follows the high-security
  fallback at 754 stations whose catalog operation omits repair. Pochven NPC docking, repair and fitting enforce the
  pinned standing requirements. Other venue-specific services follow their catalog, access and operating state.
  [Upwell docking denials](protocol/structures.md#native-upwell-docking-denials) ·
  [NPC service availability](protocol/structures.md#npc-repair-venue-availability)

The score covers the Eden-hosted workflows in this category for build **3662168**. Assembled-container nesting is
prohibited. Service access applies the station or structure's own rules. Saved schema **260** retains container audit
history and schema **261** updates existing delivered wraps to the native inventory flag.

### Automated validation

The final solution build took **11.80 seconds** with zero warnings or errors. The affected selection passed
**515 of 515 cases** in **281.39 seconds**. The filter combined the following `FullyQualifiedName~Eden.Protocol.Tests.`
suffixes and the two exact flight methods.

| Area | Filter suffixes |
| --- | --- |
| Containers, hangars and repackaging | `Inventory.CargoContainer`, `Inventory.ItemTrashTests`, `Inventory.ItemSpawningTests`, `Persistence.Inventory`, `Persistence.PilotInventoryTests`, `Persistence.InactiveShipInventoryTests`, `Persistence.ShipStorageTests`, `Industry.IndustryContainerTests`, `Industry.ProductionInventoryTests`, `Fittings.ApplyFittingTests` |
| Assets, deliveries and persistence | `Inventory.PersonalAssetRulesTests`, `PilotSessions.PersonalAssetServiceTests`, `PilotSessions.ContractAssetServiceTests`, `PilotSessions.CorporationStorageTests`, `PilotSessions.CorporationDeliveriesTests`, `PilotSessions.CorporationHangarStartupTests`, `Structures.AssetSafetyTests`, `Structures.StructureDeliveryTests`, `Structures.StructureContainerTransferTests`, `Persistence.WorldMigrationTests` |
| Docking, repair and space custody | `Docking.`, `Structures.StructureControlTests`, `Structures.StructureCargoDropoffTests`, `Repair.RepairTests`, `Loot.WreckTests.Deployed`, `Loot.WreckTests.Reusable`, `Loot.JettisonTests`, `Flight.StationUndockTests` |
| Exact flight methods | `Flight.CapitalTravelTests.NativeUpwellDockingDenialsDistinguishRevokedAccessFromOversizeHull`, `Flight.CapitalTravelTests.AvatarBridgesRapierThenJumpsAndDocksAtKeepstar` |

The first integration run exposed a deployed-container change that reassigned the depositor's stack to the container owner.
The correction preserves the depositor's ownership. Two separate-stack assertions also failed on the starting revision
`6b7402f4`. Those tests now verify the existing behavior when the original stack cannot hold the output. The baseline
reproduction took **18.46 seconds**. The final exact integration of the follow-up changes passed **8 of 8 cases** in
**16.81 seconds** after a **19.03-second** build.

The stock MachoNet archive scan decoded **12,789 modules** with zero failures. The catalog, formatting-policy and route
verifier suites passed **8**, **9** and **20** cases. `tools/Format.ps1 -Check` passed in **38.21 seconds**. The documentation
link, anchor and diff checks passed. The protocol records link the pinned call sources and exact tests.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Open a password-protected corporation container, page its audit log, and withdraw a stack through the native prompt.
- Deliver an inactive fitted hull through an Upwell Deliveries hangar and verify its contents after claiming it.
- Open Asset Safety Deliveries at the destination and recover an item from a delivered wrap.

## Star Map, bookmarks, and Agency update, December 1, 2026

- The Star Map shows the catalog-backed DED Agents Report and the **165** pinned Triglavian and EDENCOM victory
  systems the client uses for overlays, route avoidance and warnings. Eden's **52** playable DED layouts use
  probes and escalations. The public DED Deadspace Report returns the native response for an empty directory.
  [Victory systems](protocol/navigation.md#triglavian-and-edencom-victory-systems) ·
  [DED reports](protocol/navigation.md#ded-agents-report)
- The bookmark checks cover personal folders, shared-folder subscriptions and access lists, bookmark creation from
  scanner results, and saved warp coordinates after reopening the world.
  [Navigation and bookmark records](protocol/navigation.md)
- The Agency and scanner share identities for all **21** sovereignty ore prospecting array types. The ore counts
  include available slots, with a five-jump filter from the selected pilot. Four specialist provider routes read
  **six** hosted dungeon profiles across **ten** catalog systems. Heists require both defeating the defenders
  and mining the deposit. Completed sites disappear and their replacement deadlines survive a checkpoint.
  [Sovereignty ore discovery](protocol/agency.md#sovereignty-ore-discovery) ·
  [Hosted public activities](protocol/agency.md#hosted-public-activities)

The score covers the Eden-hosted discovery, map and bookmark workflows for build **3662168**. The hosted encounter
profiles use Eden-authored combat and mining objectives. Broader Homefront and Pochven encounters, pirate FOBs
and campaign dashboard markers, and ESS and Dynamic Bounty gameplay remain open in the corresponding gameplay categories.
The mining update adds [Bulwark reserve generation](protocol/agency.md#bulwark-mining-reserves). The custom Agency feed
has no active custom content.

### Automated validation

The exact hosted provider and Ice Heist filters passed all **3** cases after a warning-free **31.05-second** build
and a **21.21-second** test invocation. The separate map, bookmark, DED and travel selection passed **101** cases
in **81.82 seconds**. Ore and sovereignty lifecycle checks passed **3** cases in **17.69 seconds**.
Warm map and Agency reads issued zero SQL commands, opened zero database connections and ran zero fitting calculations.

The final solution build took **0.86 seconds** with zero warnings or errors. All **298** focused cases passed
without skips in **217.21 seconds**. The selection joined the suffixes below with `FullyQualifiedName~Eden.Protocol.Tests.`.

| Area | Filter suffixes |
| --- | --- |
| Map, bookmarks and travel | `Maps.`, `PilotSessions.BookmarkServiceTests`, `PilotSessions.SharedBookmarkServiceTests`, `Persistence.PilotBookmarksTests`, `Persistence.SharedBookmarksTests`, `Flight.TravelFilamentTests` |
| Agency and scanning | `Exploration.AgencyTests`, `Exploration.AgencyOreTests`, `Agents.AgencyAgentTests`, `Exploration.ProbeScanningTests`, `Mining.IceMiningTests`, `Sovereignty.SovereigntySiteUpgradeTests` |
| Encounters and integration | `Exploration.CombatAnomalyTests`, `Exploration.CombatAnomalyWorldTests`, `Exploration.IdleAnomalyFrameTests`, `Exploration.DedAndGhostSiteTests`, `Exploration.IncursionSiteTests`, `Capsuleers.RattingRulesTests`, `FactionWarfare.FactionWarzoneProtocolTests`, `FactionWarfare.MilitiaComplexTests`, `Hosting.ServerServicesTests` |

The catalog and formatting policy suites passed **8** and **9** cases. Repository formatting passed in
**42.09 seconds**, and the ordered build and validation took **267.08 seconds**. The five updated Markdown
files passed UTF-8, local link, anchor and diff checks.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Open the three victory filters and DED Agents Report in the Star Map.
- Compare a sovereignty ore card with its local scanner and warp target.
- Clear an Ice Heist and check the Agency list and scanner as the site retires.

## Combat, ship loss, and Crimewatch update

- The native Duel menu issues a challenge to a selected pilot. Accepting an eligible, unexpired invitation starts a
  five-minute limited engagement through the same authority that handles ordinary combat, aggression and assistance.
  The engagement survives a checkpoint reopen. [Native duel challenges](protocol/combat.md#native-duel-challenges)
- The nine published mobile warp disruptors can be launched, anchored, attacked, lifted and recovered. The Stasis
  Webification Probe loads in the existing interdictor launcher and applies a single refreshable speed effect. Both
  use the pinned catalog's ranges and deadlines.
  [Mobile deployables and probes](protocol/interdiction.md#mobile-warp-disruptors-and-stasis-webification-probes)
- CONCORD distinguishes fresh squads, nearby idle squads and squads elsewhere in the system. The same saved squad can
  respond at a new location after a loss. Its reservation, response deadlines and enforcement survive checkpoint reopen.
  [CONCORD squad reuse and pulling](protocol/combat.md#concord-squad-reuse-and-pulling)

The score covers Eden-hosted combat and Crimewatch workflows for client build **3662168**. CONCORD uses deterministic
timings derived from public observations. Relocated squads appear at arrival, and idle squads carry across Eden restarts.

### Automated validation

Exact tests cover duel invitations and consent, CONCORD squad reservation and arrival, mobile disruptor anchoring and
recovery through the native routes, probe detonation and expiry, and ship-loss checkpoint retry. The pinned MachoNet
scan decoded **12,789 modules** and **171,678 code objects** with zero failures. Both `crimewatch.StartDuelChallenge` and
`crimewatch.RespondToDuelChallenge` resolved to the Crimewatch handler. The installed catalog export classified the
Stasis Webification Probe as complete through the production charge loader.

The integration build against `dd4ae09b` took **25.92 seconds** with zero warnings or errors. The affected run passed
**757 of 758 cases** in **571.19 seconds**, with zero skips. The projector's warmed expiry test exposed a closure
allocation on idle ticks. Moving the enumeration to the due path corrected it. The exact allocation test passed in
**18.31 seconds** after the correction.

The corrected solution built in **15.98 seconds** with zero warnings or errors. All **98** follow-up cases passed in
**94.97 seconds** with zero skips. The follow-up used `Combat.AreaWeapon`, `Combat.SmartbombTests.`,
`Combat.SessionPerformanceTests.`, `Combat.NpcCapacitorProtocolTests.WarmNpcCapacitorFramesNeedNoSqlConnectionsOrFittingRecalculations`,
`Propulsion.InterdictionTests.`, `Propulsion.InterdictionDeployableTests.`, `Propulsion.MobileDisruptorProtocolTests.`,
`Propulsion.NullifierTests.`, and `Persistence.DetachedCheckpointTests.` under the same test namespace.

The catalog, formatting-policy and route-audit Python suites passed **8**, **9** and **20** cases. The inert pinned-client
suite passed **18** cases. Repository formatting passed in **65.57 seconds**. Documentation links, anchors and the
diff check passed.

The integration filter joined the following suffixes with `FullyQualifiedName~Eden.Protocol.Tests.`.

| Area | Filter suffixes |
| --- | --- |
| Crimewatch and losses | `Combat.CrimewatchTests.`, `Combat.ConcordTests.`, `Combat.NpcSceneUpdateTests.`, `Combat.ShipSafetyTests.`, `Combat.KillRightLifecycleTests.`, `Combat.CapsuleCombatTests.`, `Combat.InsuranceLossTests.`, `Combat.ShipSelfDestructSettlementTests.`, `Alliances.CorporationCombatReportTests.`, `Persistence.InsuranceTests.`, `PilotSessions.ShipSelfDestructTests.` |
| Combat and monitoring | `Combat.PilotCombatTests.`, `Combat.PilotMissileTests.`, `Combat.MissileCombatTests.`, `Combat.PlayerEwarTests.`, `Combat.ResidentCombatMonitoringTests.`, `Combat.LiveSimulationTests.`, `Combat.AreaWeapon`, `Combat.SmartbombTests.` |
| Interdiction and flight | `Propulsion.InterdictionTests.`, `Propulsion.InterdictionDeployableTests.`, `Propulsion.MobileDisruptorProtocolTests.`, `Propulsion.HicInterdictionTests.`, `Propulsion.NullifierTests.`, `Propulsion.TackleTests.`, `Propulsion.ResidentTackleTests.`, `Flight.StaticSceneFrameTests.`, `Flight.TypedFlightTests.`, `Flight.FlightBoundaryTests.` |
| Deployables, inventory, sessions and hosting | `Flight.CapitalTravelTests.TurretDamagePersistsAndDestructionRetiresFleetDeployable`, `Flight.CapitalTravelTests.MobileCynoWarmsForLaunchFleetAndInhibitsModuleIgnition`, `Loot.JettisonTests.`, `Ammunition.AmmunitionTests.`, `Persistence.WorldMigrationTests.`, `Persistence.DetachedCheckpointTests.`, `Persistence.ShipContentCoverageTests.`, `Persistence.ShipStorageTests.`, `PilotSessions.PilotServicesTests.`, `PilotSessions.CharacterLogoffTests.`, `Hosting.`, `Exploration.AgencyTests.` |

The existing `PilotServicesTests.RoutesBoundInventoryAndOrdersFlightNotifications` packet-order failure reproduced on
baseline `90c50f6d`. The affected filter excludes that method.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Accept a duel with full safety and check both clients' limited-engagement timers.
- Anchor and lift a mobile warp disruptor while a second client watches the forcefield.
- Observe a local and a relocated CONCORD response from their destination grids.

## Fitting and Dogma update, December 1, 2026

- The four strategic cruisers use all 48 published subsystems. Fitting, assembly, saved fits, the subsystem bay,
  intact rig removal, board and departure checks, and equipped model updates share the resident subsystem state.
  In-space subsystem exchanges use Eden's existing mobile fitting services.
  [Strategic cruiser subsystems](protocol/fitting.md#strategic-cruiser-subsystems)
- Five tactical destroyers and the Anhinga use all 18 pinned mode programs. Selection changes their fitted attributes
  and publishes the native mode to the pilot and observers. Mode and cooldown persist through checkpoint reopening.
  [Tactical ship modes](protocol/fitting.md#tactical-ship-modes)
- The Reactive Armor Hardener and Xarasier variant adapt to armor damage on paid cycles. The advanced weapon paths
  include disintegrator spool, Vorton arcs, Breacher projectiles and their pending and active HUD status, and
  Festival launchers. High-angle turrets, rapid torpedo launchers and capital disintegrators fit admitted hulls.
  [Reactive armor hardeners](protocol/fitting.md#reactive-armor-hardeners) · [Advanced weapons](protocol/combat.md#advanced-weapons-november-12-2026)
  · [Festival and Display Launchers](protocol/combat.md#festival-and-display-launchers)
- Mutations keep the source-derived rolls for each item through fitting, flight, and checkpoint reopening. The tier 2–6
  final-cache selection includes module and drone mutaplasmids. Capital drive and siege mutations feed the existing
  paid propulsion and siege programs.
  [Per-item mutations](protocol/abyssal.md#per-item-mutation-coverage) · [Capital profiles](protocol/fitting.md#capital-propulsion-and-abyssal-siege)

The score covers hosted fitting operations and Dogma consumers for client build **3662168**. Mobile Depot deployment is
outside the hosted fitting services. Capital and Standup fighter behavior retains its own coverage categories. The
mutaplasmid pool uses Eden's reward policy, and the reactive-hardener allocator follows the documented armor-damage
ordering. The installed-catalog export and test results below supplement the historical inventory totals above.

### Automated validation

The export used the installed build-3662168 catalog fingerprint `45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA`
and verified **6,079** published entries in **6.33 seconds**. The exporter marked the four strategic cruisers,
all 48 subsystems, all six stance hulls, both reactive hardeners, both Festival launchers and all 40 Festival
charges complete. It admitted both sides of all **1,027** published donor-to-result pairs covering **97**
mutation result types. Of those results, **85** were complete and **12** retained separate fighter or NPC
repair-suppression consumer gaps. [Production exporter](../src/Eden.World/Fittings/ShipContentAudit.cs)

The broad affected selection passed **583 of 586** in **373.83 seconds**. The legacy hull-count assertion also failed
on base `34f2bd48`. Its updated check preserves the original 235-hull cohort and verifies the current 273-hull boundary.
The two exporter regressions exercised an unlisted Tech III hull and the legacy static drone fixtures. Explicit Tech III
type lists and subsystem-aware drone admission resolved both. The exact follow-up passed **10 of 10** in **15.29 seconds**.
The focused integration rerun passed **75 of 75** in **34.24 seconds**. The final exporter and spatial-module
rerun passed **55 of 55** in **45.95 seconds** after a **12.37-second** solution build with zero warnings or errors.
All three reruns had zero skips.

The integration rerun joined these suffixes with `FullyQualifiedName~Eden.Protocol.Tests.`.

| Area | Filter suffixes |
| --- | --- |
| Fitting, hulls and Dogma | `Persistence.FittingCapabilityRulesTests.`, `Persistence.ShipContentCoverageTests.`, `Persistence.TacticalStanceTests.`, `Fittings.StrategicCruiserTests.`, `Combat.FittingSnapshotTests.` |
| Weapons, defense and refitting | `Combat.AdvancedWeaponTests.`, `Repair.ReactiveArmorHardenerTests.`, `Flight.CapitalTravelTests.StrategicCruiserSwapsSubsystemAtMobileFittingServiceAndRefreshesSlimItems`, `Flight.CapitalTravelTests.RevelationJumpsAndPaysForSiegeThroughCheckpointReopen` |
| Mutation and hosting | `Exploration.ExpandedMutationTests.`, `Exploration.MutaplasmidTests.`, `Exploration.AbyssalTests.`, `Propulsion.CapitalPropulsionMutationTests.`, `Hosting.ServerServicesTests.` |

The final exporter rerun selected `Persistence.ShipContentCoverageTests.`, `Persistence.TacticalStanceTests.` and
`Propulsion.SpatialModuleOperationTests.` under the same namespace. The catalog and formatting-policy Python suites
passed **8** and **9** cases. `Format.ps1 -Check` passed across **3,606** files in **38.18 seconds** in an isolated
tracked-source snapshot. The local workspace also contains archived package XML under its ignored `.artifacts` directory.
The diff check and all **28** added local documentation links and anchors passed.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Swap strategic cruiser subsystems at a mobile fitting service and inspect the ship from a second client.
- Change tactical modes in flight and compare the HUD cooldown and observer ship model.
- Apply a Breacher pod and compare pending, active, and expired status on both clients.

## Capitals and fighters update, December 1, 2026

This update uses client build **3662168** and Eden baseline `46cef363`. The score covers hosted capital travel,
combat and shipboard services, including the 56 published capital and Black Ops hulls and the ship and Standup
fighter decks. Market, blueprint and encounter supply continue to use the acquisition and production measures above.

- **Specialist hulls.** Force auxiliaries use their drone bays and bandwidth. The Zirnitra pays its smartbomb capacitor
  discount. Marshal and Python fitting bonuses follow committed security status, and the Marshal grants its security
  gain bonus. Carrier racial modifiers apply to support fighter ability and orbit ranges. The installed-catalog exporter
  classifies all 56 scoped hulls as complete. [Specialist hull traits](protocol/capital-logistics.md#specialist-capital-hull-traits)
- **Published fighter abilities.** The pinned catalog has **53 ship** and **41 Standup** fighter profiles. The ability
  check exercises every profile, including Navy support effects, all eight charged salvo variants, and both Shadows'
  True Sacrifice. Standup attack and support effects use the structure's active control lease and locks. Damage and
  squadron changes publish through the resident combat and fighter owners.
  [Published fighter abilities](protocol/capital-logistics.md#published-fighter-abilities) ·
  [Standup fighter combat](protocol/structures.md#standup-fighter-combat)
- **Fighter lifecycle.** Native movement calls cover orbit, follow, stop and point targeting. Abandonment releases the
  tube, and a nearby ship can recover the surviving stack. Long-range recall and refuelling retain their deadlines
  across world reopening. An Upwell gunner can list the corporation's fighter bay from an empty launch tube.
  [Movement, recovery, and refuelling](protocol/capital-logistics.md#fighter-movement-recovery-and-refuelling) ·
  [Fighter bay menu](protocol/capital-logistics.md#ship-fighter-bay-menu)

### Automated validation

The installed catalog fingerprint was `45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA`.
The export admitted and marked complete all **56 of 56** scoped hulls. The expanded capital fixture reproduced
byte-for-byte with SHA-256 `C4CED85DE700173C244C347A6AA58C2A1CE39F6A948AE6303C0FA47426CF8C40`. All ten traced
`fighterMgr` pairs classified as handler candidates. [Hull exporter](../src/Eden.World/Fittings/ShipContentAudit.cs) ·
[Fixture exporter](../tools/Export-CapitalTravelCatalog.py) · [Pinned client inventory](client-routes/README.md)

The four exact movement, abandonment, published profiles and Standup stock checks passed in **13.32 seconds** after a
**15.40-second** build. The three exact long-recall and refuelling checks passed in **15.14 seconds** after a
**15.24-second** build. All **14** Standup cases passed in **30.39 seconds** after a **13.20-second** build.
[Fighter command cases](../tests/Eden.Protocol.Tests/Flight/CapitalTravelTests.FighterCommands.cs) ·
[Recall and scramble case](../tests/Eden.Protocol.Tests/Flight/CapitalTravelTests.FighterRecallWarp.cs) ·
[Refuelling case](../tests/Eden.Protocol.Tests/Flight/CapitalTravelTests.FighterRefuelling.cs) ·
[Standup combat cases](../tests/Eden.Protocol.Tests/Structures/StandupFighterTests.Combat.cs)

The final solution build passed in **14.86 seconds** with zero warnings or errors. The combined affected filter passed
**708 of 708** in **454.28 seconds** after a **1.54-second** feature build. It included the opt-in Standard market Rhea
replay, which passed in **13.03 seconds** with the captured market snapshot. There were zero skips. The filter joined
the following suffixes with `FullyQualifiedName~Eden.Protocol.Tests.`.

| Area | Filter suffixes |
| --- | --- |
| Capital and structure workflows | `Flight.CapitalTravelTests.`, `Structures.StandupFighterTests.`, `Structures.StructureControlTests.`, `Structures.StructureTargetingTests.`, `Structures.StructureAttackTests.`, `Structures.StructureWeapon`, `Structures.StructurePointDefenseTests.`, `Propulsion.CapitalPropulsionMutationTests.` |
| Drone, missile and EWAR dependencies | `Combat.ResidentDroneTests.`, `Combat.PilotDroneTests.`, `Combat.DroneRecoveryTests.`, `Combat.DroneDelegation`, `Combat.DroneSynchronizationTests.`, `Combat.UtilityDrone`, `Combat.PilotMissileTests.`, `Combat.PlayerEwar`, `Combat.AreaWeapon`, `Combat.SmartbombTests.` |
| Fitting and persistence | `Combat.FittingSnapshotTests.`, `Persistence.SecurityStatus`, `Persistence.ShipContentCoverageTests.`, `Persistence.WorldMigrationTests.`, `PilotSessions.SecurityStatusServiceTests.` |

The catalog, formatting-policy and client route Python suites passed **9**, **9** and **20** cases. `Format.ps1 -Check`
passed across **3,622** files in a tracked-source snapshot in **39.06 seconds**. The workspace also contains archived
package XML under `.artifacts`. Documentation links, anchors and `git diff --check` passed.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Recall a distant fighter and inspect its warp, landing and refuelling from the carrier.
- Use Standup attacks from an Upwell structure and compare the gunner's and observer's updates.

## Abyssal Deadspace update, December 2, 2026

This update uses client build **3662168** and Eden baseline `c7d227bd`. The score covers the hosted PvE and
Proving Grounds workflows, including getting the filament, entry, combat, rewards, failure, and restart recovery.

- **PvE rooms and rewards.** All 35 filaments select seeded room geometry and tier-appropriate encounters.
  Twenty encounter families use pinned NPC identities, including Triglavian spool, EDENCOM primary-target
  damage, EWAR and NPC logistics. Extraction nodes, primary cache loot, blueprints, materials, mutaplasmids,
  and standing NPC bids for survey databases make the loop repeatable. Saved runs retain their original layouts.
- **Mutations.** All 441 published mutaplasmid programs admit their supported catalog donors. The installed build
  has 97 distinct results across 35 groups and 1,027 distinct published donors. The native craft call supports hangar
  and cargo placement. Reprocessing a mutated singleton delivers residue and retires the saved roll atomically.
- **Proving Grounds.** The native queue supports solo, fleet and free-for-all events with restrictions from the pinned
  match definition. A completed match records its result and opens the winning team's return window. Exact deadlines,
  checkpointed standings, account-redemption prizes and the nine native service calls cover the hosted event loop.

Eden determines layout placement, reward odds, arena tuning and the local event calendar. Historical event modifiers,
EDENCOM secondary arcs, and dynamic NPC drone launching have narrower coverage.
[Implementation record, sources and scope](protocol/abyssal.md#seeded-rooms-acquisition-and-proving-grounds)

### Automated validation

The isolated room and NPC dependency run passed **142 of 142** cases in **65 seconds**. The loot, data-site supply and
NPC market run passed **21 of 21** in **10.70 seconds** after a **13.97-second** build. Mutation, reprocessing and
fighter runtime checks passed **41 of 41** in **21 seconds** after an **11.25-second** build with the installed catalog
enabled. The Proving Grounds filter passed **4 of 4** in **11.49 seconds** after a **16.09-second** build. The four
cases exercise native calls, cancelling without cost, committing before the next client RPC, saved deadlines and
return points, draw and victory at the cutoff, standings, and retry-safe prize delivery.

The final solution build passed in **13.57 seconds** with zero warnings or errors. The affected run passed **385 of 386**
cases in **233.66 seconds** after a **1.28-second** build, including all five Proving Grounds cases and the installed
catalog checks for the 81 rotating event formats and 441 published mutation programs. The affected filter used the following class selectors with `FullyQualifiedName~` and OR, plus the exact
`Eden.Protocol.Tests.Flight.CapitalTravelTests.RolledFighterSupportBonusesReachTheLaunchedSquadronAcrossCheckpoint` method.

| Area | Selectors |
| --- | --- |
| Abyssal and event workflows | `AbyssalRoomContentTests`, `AbyssalEnvironmentTests`, `AbyssalCooperativeTests`, `AbyssalTests`, `AbyssalProbeRecoveryTests`, `AbyssalLootTests`, `ProvingGroundsTests`, `ProvingGroundsSessionTests` |
| Item supply and mutation | `HackingWorldTests`, `NpcSupplyTests`, `MutaplasmidTests`, `ExpandedMutationTests`, `PinnedMutationCatalogTests`, `ReprocessingTests`, `CapitalPropulsionMutationTests`, `RedemptionServiceTests` |
| Immediate dependencies | `NpcAggressionTests`, `NpcCombatTests`, `NpcRepairTests`, `AdvancedWeaponTests`, `WorldMigrationTests`, `PilotServicesTests`, `PilotCombatTests`, `PilotMissileTests`, `SmartbombTests`, `CooperativeFleetTests` |

The exact `PilotServicesTests.RoutesBoundInventoryAndOrdersFlightNotifications` check reported an extra notification
between call replies in this branch and unchanged `c7d227bd`. The isolated feature and baseline runs reproduced the
same packet-order assertion. The separate Proving Grounds wire test passed and verifies adoption before dispatch,
old binding rejection and the new notifications.

The **267-type, 616-record** Abyssal fixture reproduced byte for byte, SHA-256
`2BF066B94DCDE7B8CACF915B4C0084F4306703F2D2EB85CFF1DCAE26FC027E2A`. The three Python policy suites passed
**9**, **9** and **20** checks. Formatting passed across **3,647** files, and all **13** added local documentation
links and anchors resolved. [Fixture exporter](../tools/Export-AbyssalCatalog.py)

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Run a cooperative Abyssal pocket and verify scene transitions, cache and extraction wreck presentation, and reconnect.
- Enter a Proving Grounds match from two native clients and verify queue, timer, gate, and leaderboard presentation.

## Market, wallets, LP, and PLEX update, December 2, 2026

The **100%** hosted score covers the four workflows pending in the original audit.

- Native corporation buy and sell orders retain the initiating pilot and funding division. Fees, ISK escrow, settlement,
  returned stock and tax persist through partial fills, relisting, cancellation, expiry and reconnect.
  [Corporation resting orders](protocol/corporation-market.md#resting-corporation-orders)
- Online Standup Market Hubs host access-controlled books. Structure owners set broker fees, the SCC surcharge is
  journaled separately, and unanchoring or destruction settles existing orders before asset safety or loot collection.
  [Upwell markets](protocol/upwell-markets.md#orders-and-access)
- The captured LP catalog contains **3,222 distinct offers** across **181 issuers**. Eden covers Analysis Kredit
  spending, Paragon's **830** emblem entitlements, special loyalty outlets and the four militia scanning blueprint
  crates. Archived Analysis Kredit balances can be loaded by the operator. Event earning and fitting ship emblems
  belong to their respective activity and cosmetics features. [Loyalty store coverage](protocol/loyalty-market.md)
- The native HyperNet Relay supports public and private offers, live ticket and offer updates, winner claims and
  expiration refunds. HyperCores are available through the market and the hosted New Eden Store.
  [HyperNet Relay](protocol/hypernet.md#native-offer-and-ticket-workflows)

Build 3662168 defaults to regional PLEX trading. Eden follows that workflow at NPC and online Upwell markets, with
physical PLEX and balances moving through the account Vault. The hosted store spends vault PLEX.
[PLEX Vault and market sale](protocol/industry.md#account-plex-vault-and-market-sale)

### Automated validation

The exact Upwell filter passed **4 of 4** in **15.20 seconds** after a **16.42-second** build. The corporation filter passed
**3 of 3** in **18.41 seconds**, with **100 of 100** in the affected market, corporation and character run in **56.57 seconds**.
The LP store, LP wallets and gateway selection passed **50 of 50** in **45 seconds**. The production admission check
evaluated **31,869 of 31,869** issuer/offer associations against the installed catalog in **8.52 seconds**. The HyperNet and account-session
wire selection passed **4 of 4** in **20.4 seconds**. The follow-up HyperNet, account entitlement, session and character
deletion selection passed **39 of 39** in **17.12 seconds**.

The final exact filter passed **4 of 4** in **21.56 seconds**. It exercised
`ResidentSupplyQuotesUseScopedSnapshotsAndSeePrivateChanges`,
`NativeUpwellOrdersRejectStaleBrokerQuotesBeforeWalletAndInventoryChanges`,
`UnanchoringClosesMarketEscrowBeforeAssetSafetyCollectsTheReturnedItems`, and
`InstalledOrReadyBlueprintDoesNotConsumeHypercoresOrEnterCustody`.

The final solution build passed in **21.29 seconds** with zero warnings or errors. The affected selection passed
**519 of 519** in **316.45 seconds**, with zero failures or skips. It used OR across these fully qualified
name selectors:

| Area | Test selectors |
| --- | --- |
| Orders, LP, PLEX and HyperNet | `Eden.Protocol.Tests.Market.` |
| Wallets, trade, contracts and session replies | `CorporationWallet`, `CorporationLoyalty`, `LoyaltyWalletServiceTests`, `PlayerTradeTests`, `ContractAssetServiceTests`, `TypedSessionTests` |
| Structure service and custody | `UpwellJumpCloneTests`, `UpwellOffice`, `UpwellCorporationOfficeTests`, `AssetSafetyTests`, and the exact `StructureTests.MarketServiceCanConsumeFuelAndAdvertiseAvailability` method |
| Save and account lifecycle | `WorldMigrationTests`, `AccountEntitlementTests`, `CharacterDeletion` |

Catalog setup, formatting policy, and client-route audit passed **9**, **9**, and **20** Python checks respectively.
CSharpier checked **3,672** files with the ignored artifact archive excluded. The 140-column source check, Git diff
check, and **28** local documentation links and anchors passed. Validation covered the affected .NET selection.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- List, reprice and cancel a corporation order after switching wallet divisions. Check the original division's journal.
- Open the Upwell market from authorized and denied pilots, then buy stock and verify the delivery location.
- Buy a native LP emblem and open a private HyperNet link to verify entitlement and offer presentation.

## Mining, compression, and salvage update, December 2, 2026

This update uses client build **3662168** and Eden baseline `29067f26`. The score covers the documented Eden-hosted mining,
compression, and salvage workflows. It closes the four gaps recorded in the November 30 audit.

- **Resource geography.** The catalog supplies 54 public ore, 17 ice and 74 gas layouts across known space, Pochven and
  wormholes. Ore, ice and gas share persistent discovery, depletion and replacement. Nullsec gas sites include hazardous
  clouds and defenders. Wormhole ore and shattered ice use the resident Sleeper encounter lifecycle.
  [Mining site distribution](protocol/industry.md#mining-site-distribution) · [Gas defenders](protocol/industry.md#known-space-gas-defenders)
- **Fleet compression.** All seven pinned Porpoise and Orca compressors join the five Rorqual modules. A paid core,
  an active compatible compressor and current fleet and range eligibility govern compression. Active cycles retain their
  deadlines across restart. [Porpoise and Orca fleet compression](protocol/capital-logistics.md#porpoise-and-orca-fleet-compression)
- **Metenox.** Native deployment, boarding, onlining, deposit and withdrawal cover the automatic moon harvesting workflow.
  Each funded hour commits fuel blocks, Magmatic Gas, output and the next deadline together. Access, cargo capacity,
  reinforcement and starvation govern the material bay and drill. [Metenox moon harvesting](protocol/metenox.md)
- **Bulwark reserves.** All eight pinned layouts rotate across 40 systems. The map reports active or available reserves and
  resumes their replacement deadlines after a checkpoint. The scanner and Agency share the active anomaly IDs.
  [Bulwark mining reserves](protocol/agency.md#bulwark-mining-reserves)

Eden sets the hosted rotation cadence and calibrated gas blast chance and uses faction patrols where the pinned catalog
only supplies NPC grouping IDs. Starter gated layouts, phased fields, rare escalations and campaign-wide scoring belong
to separate encounter and campaign workflows.

### Automated validation

The focused resource distribution methods passed **9** cases in **14.76 seconds** after a **19.38-second** build.
The Bulwark test passed in **7.54 seconds**, and the nullsec gas defender case passed in **14.73 seconds**. The subcapital
compression matrix passed **7** cases in **19.25 seconds**, and the compressor restart case passed in **15.32 seconds**.
The Metenox and adjacent structure filter passed **23** cases in **34.59 seconds**. The final native boarding case passed
separately in **10 seconds**.

The feature branch solution build passed in **1.26 seconds**, and its focused run passed **210 of 210** cases in
**146.92 seconds**. The combined tree with `main` at `9b894457` built in **13.67 seconds** and passed **214 of 214**
cases in **136.50 seconds**, including the four adjacent `UpwellMarketTests`. Both builds had zero warnings or errors.
The catalog and formatting policy suites passed **9** checks each. The feature selection used the following
`FullyQualifiedName~` selectors joined by OR.

| Area | Selectors |
| --- | --- |
| Resource distribution and discovery | `AsteroidFieldTests`, `IceMiningTests`, `GasMiningTests`, `GasNebulaGuardTests`, `MiningPollutionTests`, `ResourceRenewalTests`, `AgencyTests`, `AgencyOreTests`, `SleeperGuardedSiteTests`, `WormholeTravelTests`, `SovereigntySiteUpgradeTests`, `AutoMiningOrePickerListsSpawnableGradesAndTargetsTheSavedType` |
| Compression and moon extraction | `MetenoxTests`, `Structures.StructureTests`, `StructureCompressionTests`, `MoonExtractionTests`, `IndustrialCommandShipsAdvertiseAndCompressTheirCatalogResources`, `CompactCoreDeadlineExpiresItsCompressorAcrossRestartWithoutRevival`, `RorqualAdvertisesPaidFleetCompressionAndRejectsAtTheExactDeadline`, `RorqualPaysForIndustrialCoreAndImprovesExcavatorYield` |
| Tractors and salvage | `InformationTests.SuccessfulSalvage`, `InformationTests.TractorRejectsOthersWrecks`, `InformationBoundaryTests.FullCargoRejectsSalvage`, `InformationBoundaryTests.ForeignWreckSalvage`, `UtilityDroneIntegrationTests.Salvage`, `UtilityDroneIntegrationTests.AutomaticSalvage` |

Repository formatting passed across **3,685** files in the combined tree, and all **29** changed local documentation
links and anchors resolved.
The mining and wormhole exports reproduced byte for byte. A read-only catalog check matched the eight Bulwark layouts,
the 40 system anchors and their 3,600-second entry timers. [Mining exporter](../tools/Export-MiningCatalog.py) ·
[Wormhole exporter](../tools/Export-WormholeCatalog.py)

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Find a Bulwark reserve on the native map, warp to it from the scanner, and reprocess some of its ore.
- Board and fuel a Metenox, then withdraw moon materials from the native output bay.

## Scanning, hacking, and exploration update, December 2, 2026

The audit now assigns **100%** to the Eden-hosted scanner and analyzer workflows for pinned client build **3662168**.
This milestone starts from Eden revision `ce7d7c39`.

- Core and combat probes travel to formation before analysis and can be tracked by directional scan while moving.
  Manual recall grants cargo at arrival. Probe routes, return deadlines and pending scans survive a checkpoint.
  [Probe travel and recall](protocol/information.md#probe-travel-and-recall)
- Six seeded hacking profiles vary board size and contents. Caches draw from the available utilities and defenses,
  and the hardest profile includes the disruptor. Ghost Sites use the client's data board style.
  [Hacking profiles](protocol/information.md#hacking-profiles)
- The **20** new identities comprise three Sleeper Caches, twelve Abandoned Research Complexes, four Chemical Labs,
  and one AEGIS Capital Ship Security Facility. Their controls, hazards, defensive responses, and rewards use the
  existing scanner, analyzer, cargo preview, and inventory flows.
  [Rare exploration sites](protocol/information.md#rare-exploration-sites)

Eden authors the probe travel timing, board distributions, encounter arrangements, and reward weights. Campaign-specific
hacking and follow-on combat escalations use their respective audit categories.

### Automated validation

The solution restored and built with zero warnings or errors in **0.89 seconds**. The final affected run passed
**471 of 471 cases** in **311.49 seconds**. Eight exact rechecks passed in **17.35 seconds**, including the explorer
purchase-to-sale replay, docking during probe scans, and the three native board styles. The shared capsuleer fixture
now advertises the fitting service present in the pinned station operation. The warmed directional scan verified
zero SQL commands, connection opens, and fitting calculations during probe travel and after arrival.

The final filter joined the following `FullyQualifiedName~Eden.Protocol.Tests.` selectors with OR.

| Area | Selectors |
| --- | --- |
| Scanner, hacking, and sites | `Exploration.ProbeScanning`, `Exploration.Hacking`, `Exploration.GhostCargoScanTests`, `Exploration.DedAndGhostSiteTests`, `Exploration.SleeperGuardedSiteTests`, `Exploration.CombatAnomaly`, `Exploration.AgencyTests`, `Exploration.SiteHistoryPerformanceTests`, `Information`, `Sovereignty.SovereigntySiteUpgradeTests` |
| Integration and persistence | `Combat.ServerPerformanceReplayTests.TwoMovingSessionFramesRefreshSitesWithArchivedHistoryWithoutSql`, `Agents.EpicArcHackingTests`, `Agents.CareerExplorerTests`, `Capsuleers.PilotSpaceActivitiesTests`, `Capsuleers.CapsuleerHaulerTests`, `Hosting.ServerServicesTests`, `Persistence.WorldMigrationTests`, `Persistence.DetachedCheckpointTests` |

Both Python policy suites passed **9** checks each. The rare-site export reproduced byte for byte with **20** dungeon
identities, **111** item types, and **300** catalog records. All **40** exported reward blueprints are published and
have manufacturing recipes. Repository formatting, changed documentation links, and the diff whitespace check passed.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Move a probe formation in the native scanner, analyze it, then recall the distant probes and check the cargo hold.
- Use a data analyzer to open a Sleeper Cache and disable its hazard, then loot a depot with a relic analyzer.

## Wormholes update, December 2, 2026

The audit assigns **100%** to the Eden-hosted Wormholes category for build **3662168**, starting from revision `141c57f0`.

- The resident route catalog binds each mapped J-space system to its reported static types. Thera, small-ship shattered
  space, and the five Drifter hives use their native connection classes. The entry and exit retain their own scan identity,
  destination information, and mass, lifetime, polarization, and collapse behavior.
- Ordinary, shattered, C13 and Thera systems use class-appropriate Sleeper encounters and renewable resource layouts.
  Thera includes the nine fullerite reservoir layouts. Dedicated shattered ore and ice slots renew independently of ordinary
  ore. The three pinned mining-escalation dungeons previously mentioned in this row belong to high-, low-, and nullsec.
- C5 and C6 combat sites reveal their native relay after the ordinary Sleeper waves. An eligible capital can bring up the
  beacon and the Avenger wave. Attacking the relay triggers one Recon or Response battleship, with durable pursuit,
  tackle, native wrecks, and blue loot. Guarded data and relic sites have the capital wave.

Eden uses deterministic placement, replacement and roaming schedules. The audit's J-space scope covers the Drifter hives
as destinations and their static network. The Pochven connection program, timed campaigns and their encounters follow
their own audit categories. [Wormhole evidence and implementation](protocol/wormholes.md#mapped-statics-and-high-class-escalations)

### Automated validation

Solution restore succeeded, and the build took **14.48 seconds** with zero warnings or errors. The final affected selection
passed **320 of 320** cases in **237.85 seconds**. It joined the following `FullyQualifiedName~` selectors with OR.

| Area | Selectors |
| --- | --- |
| Sites, routes, and resource discovery | `Wormhole`, `Sleeper`, `CombatAnomaly`, `AnomalySpawn`, `AnomalyWarpIn`, `ProbeScanning`, `AgencyOreTests`, `IceMiningTests`, `GasMiningTests` |
| Combat, hosting, and persistence | `NpcCombatTests`, `ServerServicesTests`, `WorldInitializationTests`, `WorldMigrationTests`, `DetachedCheckpointTests`, `TwoMovingSessionFramesRefreshSitesWithArchivedHistoryWithoutSql` |

The exact version-269 migration replay passed in **9.73 seconds**. The new resource and special-system-site scenarios
passed **3 of 3** cases in **11.65 seconds**. The travel, lifecycle and probe rule selection passed **31 of 31**
cases in **14 seconds**. The Sleeper escalation and ordinary site selection passed **13 of 13** cases in **23.05
seconds**, including the same-tick tackle and warp deadlines, a restart during transit, and warm zero SQL, connection
and fitting counts. The route table and revised catalog exports reproduced byte for byte.
The Python catalog and formatting policy suites passed nine cases each. The default format check picked up a
Git-excluded local NuGet cache under `.artifacts`. With that cache excluded, CSharpier checked **3,696** files successfully.
SDK style, line width, **1,724** local documentation links and anchors, and Git whitespace checks passed.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Probe an Unidentified Wormhole and compare both native warp-in distances before approaching the body.
- Bring a capital into a C5 or C6 site before the second wave and check the beacon, Avengers, and relay response.

## Industry and reprocessing update, December 2, 2026

The audit assigns **100%** to the Eden-hosted Industry and reprocessing category for build **3662168**. This update
starts from `3374ff24` and covers NPC stations and Upwell structures.

- Corporation jobs use the native owner, office and wallet selectors. Hangar Query governs blueprint visibility for
  members with an industry Rent role. Factory Managers can manage jobs across installers. Installation checks activity,
  division and wallet permissions. Job ownership, completion, materials and payments survive a restart.
- Upwell job and reprocessing previews use the fitted hull and rigs, the product or resource family, the system's
  security band, and the applicable access-list rate. Facility fees go to the owning corporation. The Star Map, facility
  gauge and paid installation use the same per-activity system indices. Eden uses the publicly documented 28-day
  calculation with a saved floor and optional fixed system overrides.
- The renewable supply model reaches **119 of 119 reaction formulas** and **1,100 of 1,188 Tech II product paths**.
  Supported inputs include booster copies and formulas, molecular-forged tools, Phased Field Prismaticite at the 10%
  breached yield, and additional exploration and wreck drops. The remaining **88** product rows identify their
  source requirements, including retired or seasonal rewards and acquisitions tracked in other audit categories.

The hosted Phased Field uses existing probe scanning, extraction and renewal. The moving fracture, phase anchors and
their charging mechanic remain part of the broader mining scope. POS facilities remain in the structures scope.
[Industry protocol](protocol/industry.md#corporation-jobs-facility-pricing-and-production-inputs) ·
[Reproducible Tech II source audit](tech-two-supply-audit.json)

### Automated validation

Tool and solution restore passed. The solution built with zero warnings and errors in **13.97 seconds**. The focused run
selected **816 cases**, with **811 passes** and five fixture or expectation failures in **9 minutes 27.14 seconds**. The
focused selection joined the following `FullyQualifiedName~` selectors with OR.

| Area | Selectors |
| --- | --- |
| Industry and economy | `Eden.Protocol.Tests.Industry`, `Eden.Protocol.Tests.Reprocessing`, `IndustryMapTests`, `EconomicLifecycleTests`, `CorporationStorage`, `CorporationWallet`, `CapsuleerIndustry` |
| Structures | `Eden.Protocol.Tests.Structures.StructureTests`, `IndustryFacilityRigTests`, `UpwellOfficeProtocolTests`, `UpwellJumpCloneTests`, `Supercapital` |
| Input acquisition | `Eden.Protocol.Tests.Mining`, `HackingWorldTests`, `SleeperEscalationTests`, `ProbeScanning`, `AnomalySpawn`, `CommanderRewardsAreFactionSpecificAndDeterministicAcrossRetries` |
| Persistence and composition | `WorldMigrationTests`, `WorldInitializationTests`, `Eden.Protocol.Tests.Hosting` |

The gas tests now select gas signatures when a Phased Field is present. The Ghost Site test checks the seeded reward
from the expanded blueprint pool. The auto-hauling test uses the existing warp variance plus ship radius. The outdated
manufacturing fixture reproduced at `3374ff24` and was regenerated to include the four Civilian Shuttle recipes already
in the runtime. The exact four-method rerun passed **8 of 8** cases in **12.59 seconds**. The final IndustryFacilityRig,
IndustryMap and CorporationIndustry selection passed **9 of 9** cases in **12.91 seconds**. The final incremental
build took **6.52 seconds** with zero warnings or errors. The combined filter was exercised once. The exact reruns
cover the later fixture and assertion edits.

The map regression verifies that quotes and installation share the same rate, aborted work leaves it unchanged, and
expiry occurs at the 28-day boundary across reopen. Warmed map reads use zero SQL commands, database connections, or
fitting calculations. The corporation regression covers role and wallet enforcement, native notifications and delivery
by a second manager after restart. Rig and fee tests cover three security bands and settlement to the facility owner.

Seven pinned catalog exports reproduced byte-for-byte. Both Python policy suites passed nine cases each. SDK style, line
width, **1,823** local documentation links and anchors, and Git whitespace checks passed. CSharpier checked **3,714**
source files with the local `.artifacts` NuGet cache excluded after the repository-wide command encountered formatting in
that cache. The full .NET suite was outside this validation scope.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Open the Corporation Industry tab with two members and deliver a job from a second authorized account.
- Change an Upwell profile rate and compare the preview, submitted price, and owner receipt.
- Scan a Phased Field, mine and compress Prismaticite, then refine it or start an Unrefined Mineral reaction.

## Planetary industry update, December 2, 2026

The audit assigns **100%** to the Eden-hosted Planetary industry category for build **3662168**. This update starts
from `77d351c3` and retains the eight ordinary planet profiles and all **68** pinned processing schematics.

- Corporations can launch, anchor, stock and upgrade customs gantries, configure standings, set tax rates, and
  transfer their offices. High-security settlements split corporation revenue and the skill-adjusted CONCORD fee.
  Interbus continues to use the world's configured rate. Combat includes targeted damage, reinforcement, remote
  repair, corporation notifications, and destruction that clears orbital cargo and preserves the surface colony.
  [Deployment and fees](protocol/planetary.md#corporation-customs-offices) ·
  [Combat and repair](protocol/planetary-customs-combat.md#pinned-combat-and-presentation)
- The native template workflow supports file, clipboard, and chat-link exchange. The signed client adapter
  preserves JSON escaping and checks network references before preview. Applying a template uses the same
  atomic colony edit and validation path as manual construction.
  [Native colony templates](protocol/planetary-templates.md#native-colony-templates)
- Seeded resource hotspots reflect security bands and rotating concentrations. Completed extractor cycles build
  local shared pressure that recovers over time. Installed extraction forecasts survive migration and checkpoints,
  and simulated capsuleers use current resource data when choosing new heads.
  [Shared depletion and recovery](protocol/planetary-resources.md#shared-depletion-and-recovery)

Eden uses its own deterministic resource geography and orbital placement. Vacated orbitals stay available for
corporation deployment. Skyhooks fall under [sovereignty](protocol/sovereignty.md).

### Automated validation

Tool and solution restore passed. The final solution build completed in **0.75 seconds** with zero warnings and
errors. The exact gantry, payment and transfer test passed in **9.61 seconds**. The combined focused run passed
**233 of 233** cases with no skips in **119.62 seconds**. It used the following `FullyQualifiedName~` selectors joined
with OR.

| Area | Selectors |
| --- | --- |
| Planetary industry and client | `Eden.Protocol.Tests.Planetary.`, `PlanetaryMarketTests`, `ConcordOverviewTests`, `BotsProduceAndHaulPlanetaryInputsAcrossRestarts`, `CustomsTaxControlAcceptsZeroAndFractionalPercentagesAndReportsRevisionChanges` |
| Deployment and war | `NativeDeploymentTargetingAndEntosisPublishEffectsAndRetainPaidRestrictions`, `MilitiaAdvantageTests`, `Eden.Protocol.Tests.Alliances.CorporationWarTests` |
| Combat and logistics | `Eden.Protocol.Tests.Combat.RemoteRepairTests`, `LaunchPaysBeforeFlightAndOneImpactNotifiesTheVictimWithoutNpcRewards`, `DroneFlightAndCombatAdvanceOncePerIntervalAndSettleOneKill`, `TurretDamagePersistsAndDestructionRetiresFleetDeployable` |

A separate exact-method run covered customs combat and remote repair plus existing Upwell turret, missile and
drone attacks. All **12** cases passed in **16 seconds**. Both Python policy suites passed nine cases each. SDK
style, line width, **1,796** local documentation links and anchors, and Git whitespace checks passed. CSharpier
checked **3,721** source and project files after the repository-wide command reported formatting in an ignored local NuGet cache.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Launch and upgrade a gantry, then compare its displayed tax and both wallet charges in high security.
- Export a routed factory template with quotes in its description and preview it on a second colony.
- Survey the same deposit with two pilots before and after one extraction cycle completes.

## Contracts and direct trade update, December 2, 2026

The audit assigns **100%** to the Eden-hosted Contracts and direct trade category for client build **3662168**. This
milestone starts from `6de50a36`.

- Contract Managers can issue, accept and bid for their corporation. Settlement uses the saved wallet division and
  checks the relevant hangar permissions. Corporation and alliance assignments have matching search, lists and
  notifications. A corporate courier package can be delivered to a member for hauling. World version **274** keeps
  corporate custody, wallet and bid identity across checkpoints and preserves existing personal contracts.
  [Corporation contracts](protocol/contracts.md#corporation-contracts-and-private-assignments)
- Upwell exchanges, auctions and couriers use full location IDs from the asset picker through settlement. Couriers can
  complete from Cargo Deposit. Structure departure resolves auction funds and goods, releases outstanding escrow and
  reroutes affected deliveries where Asset Safety is available.
  [Upwell contracts](protocol/contracts.md#upwell-contract-locations-and-structure-departures)
- Another courier contract, an item exchange or docked direct trade can forward an intact package. The original
  delivery keeps its own deadline, responsible party and collateral. Direct trade settles items, ISK and vault PLEX, and the
  fitted-hull and ISK regression exercises both NPC station and Upwell hangars through checkpoint reopen.
  [Courier package subcontracting](protocol/contracts.md#courier-package-subcontracting) ·
  [Direct trade protocol](protocol/inventory.md#direct-player-trading)

### Automated validation

Tool and solution restore passed. The solution build took **23.05 seconds** with zero warnings and errors. The combined
focused run passed **360 of 360** cases with no skips in **132.27 seconds**. It used these `FullyQualifiedName~` selectors
joined with OR.

| Area | Selectors |
| --- | --- |
| Contract and trade workflows | `Contract`, `Courier`, `Auction`, `PlayerTradeTests` |
| Immediate integrations | `CorporationStorageTests`, `CorporationClosureTests`, `AssetSafetyTests`, `StructureServiceTests`, `UpwellOfficeMigrationTests`, `Eden.Protocol.Tests.Hosting` |

The seven exact cases for bounded contract-search SQL, the version 273 upgrade and native NPC station and Upwell
direct trade passed in **17.76 seconds** after a **17.47-second** build. The file-backed search kept its **four SQL
commands** and resident search used **zero**. The proxy-addressed search packet fixture now uses a controlled clock to
prevent unrelated periodic simulation frames. Both routing cases passed again in **10.65 seconds** after that change.
Separate exact checks passed for Upwell settlement and structure departure, package forwarding and cargo scans, and
corporation closure.

Both Python policy suites passed nine cases each. SDK style, line width, **1,827** local documentation links and
anchors, and Git whitespace checks passed. CSharpier checked **3,731** source and project files after the repository-wide
command found formatting in an ignored local NuGet cache. The test selection covered the category and its dependencies.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Issue a corporate contract with a non-master wallet division, then settle it through another authorized manager.
- Forward an intact courier package, then complete both contracts through the native contract window.
- Complete a courier delivery from Cargo Deposit at an Upwell structure without docking.

## Chat, mail, and social tools update (December 2, 2026)

The pinned client can create, find, configure and destroy durable player channels. Rooms support a saved subject,
password, public and restricted access modes, owner transfer, operators, character and organization access rules, kicks,
bans and mutes. Authorized native requests can replay up to **25** accepted messages per saved room with a **seven-day**
lookback. Private conversations, fleets and delayed Local use live delivery. Moderation and archives cover Eden-hosted chat.
[Player channels and moderation](protocol/social.md#persistent-player-channels-and-moderation) ·
[Native chat history](protocol/social.md#native-chat-history)

Mailing-list fees use the client's existing CSPA approval. A configured fee and any direct-recipient charges are quoted
together, and the wallet and mail records commit together. Schema **275** preserves existing lists as free to post to.
The pinned service accepts a fee on creation or default-access updates. The stock settings panel exposes access and role
controls. [Paid mailing-list posts](protocol/social.md#paid-mailing-list-posts)

### Automated validation

Focused checks cover loopback TLS, native room configuration, active owner checks, access revocation, moderation deadlines,
authorized history and offline sender metadata. Checkpoint and reopen checks cover room settings, moderation, chat history
and mailing-list charges. The mail migration check upgrades an existing schema-274 list and preserves membership.

The first combined run found three failures from an extra subject stanza on ordinary Local joins. Restricting the stanza
to requested history and rooms with a topic restored Local roster and keepalive ordering. The exact rerun of the two
Local methods and native history method passed all four cases in **8.80 seconds** after a **7.39-second** build.

Tool and solution restore and the final solution build passed with zero warnings and errors. The final affected run passed
**376 tests** in **105.34 seconds** after a **1.21-second** feature build, with zero skips. `Test-Feature.ps1` joined these
`FullyQualifiedName~` selectors with OR.

| Area | Selectors |
| --- | --- |
| Social workflows | `Eden.Protocol.Tests.Chat`, `Mail`, `Calendar`, `PilotContacts`, `ContactsService`, `Inbox`, `PersonalSettings`, `PilotNotes`, `ResidentSocial`, `AllianceSocial`, `CorporationCommunication` |
| Immediate integrations | `CharacterDeletion`, `WorldMigration`, `WorldInitialization`, `StreamDeadlineTests`, `Eden.Protocol.Tests.Hosting` |

The catalog and formatting policy suites passed nine cases each. SDK style, line width, 1,806 local links and anchors,
and Git whitespace checks passed. CSharpier passed across 3,757 source and project files. The checkout-wide `Format.ps1 -Check`
reported six formatting differences in an ignored NuGet cache under `.artifacts`. Automated testing used the affected filters.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Rename a password-protected channel with two pilots joined and verify the other pilot's caption refreshes.
- Mute a pilot, verify the native reason, and reconnect after the mute expires to check history.
- Post to a list with a configured fee and inspect the native CSPA approval and wallet journal.

## Corporations, alliances, and wars update (December 2, 2026)

Corporation Projects track eligible activity, including mining, combat and logistics, manufacturing, scanning,
Faction Warfare, salvage, loyalty points, and physical item deliveries. Managers can set an ISK reward per contribution,
review individual progress, and close a project. Members claim earned rewards through Opportunities. Schema **276** preserves
existing goals, restores the selectors on old automatic goals and checkpoints earned rewards and project custody.
[Corporation projects](protocol/corporations.md#corporation-projects-and-freelance-jobs)

Freelance Jobs cover the pinned catalog's **ten published contribution methods**. Corporations can fund work, advertise
it from eligible offices, restrict access, and manage participants. Pilots can find and accept jobs, contribute, resign,
and claim earned rewards. Deliveries enter the corporation's separate Capsuleer Deliveries hangar at NPC stations or
Upwell structures. Identical creation retries from the same authenticated character and client instance reuse the committed
receipt for 30 seconds.
[Freelance evidence](protocol/corporations.md#corporation-projects-and-freelance-jobs) ·
[CCP Capsuleer Deliveries](https://www.eveonline.com/news/view/patch-notes-version-23-01)

The corporation's **24-hour** friendly-fire change is durable and applied by Crimewatch at the deadline. CEOs and directors
can opt in to inbound structure transfers. The existing customs-office transfer checks that preference.
[Administration evidence](protocol/corporations.md#friendly-fire-and-structure-transfer-preferences)

### Automated validation

The published Gateway inventory reproduced from the signed build **3662168** archive matched the tracked request list byte
for byte. It identifies **39** matching goal and freelance request types, each with an Eden handler candidate. Coverage
through gameplay and the native protocol was checked separately with focused tests.

The organization and warmed runtime selection passed **469 of 470** in **148.45 seconds**. The existing opt-in native
title-row test was skipped. The filter covered `Eden.Protocol.Tests.Alliances`, `PilotSessions.Corporation`,
`PilotSessions.PlayerCorporation`, `CrimewatchTests`, `PlayerCustomsOfficeTests` and the four warmed runtime methods below.
The exact delivery, gateway, migration and mining selection passed **11** cases in **7 seconds** of test execution
after a **15.22-second** build.

Tool and solution restore passed. The final solution build took **11.84 seconds** with zero warnings and errors.
The final affected selection passed **307 tests** in **148.56 seconds** after a **1.41-second** feature build, with zero
skips. `Test-Feature.ps1` joined these `FullyQualifiedName~` selectors with OR.

| Area | Selectors |
| --- | --- |
| Gateway and corporation workflows | `Eden.Protocol.Tests.Gateway`, `CorporationStorageTests`, `CorporationClosureTests`, `CorporationAdministrationTests`, `CorporationDeliveriesTests` |
| Activity and inventory integrations | `MiningSkillPointRewardTests`, `UpwellCorporationOfficeTests`, `StructureDeliveryTests`, `AssetSafetyTests`, `MilitiaComplexTests`, `ProbeScanningTests`, `HackingWorldTests`, `CorporationIndustryTests` |
| Warmed runtime | `WarmPilotVolleysKeepPaymentsAndHostilityResidentWithoutSql`, `WarmPilotCombatAndObserversUseNoSqlAndCheckpointDamageWithDeadlines`, `WarmMiningAndObserverReadsUseNoSqlOrFittingCalculations`, `WarmRemoteRepairPaysAndSettlesOnceOnResidentWorld` |

The catalog and formatting policy suites passed nine cases each. SDK style, line width, documentation links and anchors,
and Git whitespace checks passed. CSharpier checked **3,778** source and project files successfully. The checkout-wide
`Format.ps1 -Check` reported six XML formatting differences in an ignored local NuGet cache under `.artifacts`.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Create a funded mining project, contribute on another pilot, and claim its reward in Opportunities.
- Deliver a freelance stack to an Upwell office and withdraw it through Capsuleer Deliveries.
- Schedule a friendly-fire setting change and verify the pending deadline in Corporation Details.

## Upwell structures update (December 2, 2026)

The hosted build **3662168** scope covers player-owned dockable Upwell hulls, engineering complexes, refineries, FLEX
navigation structures, and the Metenox. Deployment enforces system, hull, fixed scenery, fixed warp-in and sovereignty
restrictions. Structures enter the initial hull repair phase before anchoring. Owners can install cores, fuel services,
defend structures, schedule reinforcement changes, decommission a structure, or transfer it to an eligible corporation.
Decommissioning and destruction settle hangar custody, equipment loot and Asset Safety.
[Anchoring and placement](protocol/structures.md#pinned-anchoring-restrictions) ·
[Public recovery](protocol/structures.md#upwell-decommissioning-and-public-recovery) ·
[Reinforcement schedules](protocol/structures.md#reinforcement-schedule-changes) ·
[Ownership transfer](protocol/structures.md#corporation-ownership-transfer)

Structure Browser supports profile creation, duplication, edits, default selection and assignment. Access Lists set
docking, defense, navigation and moon-drill access. Access-list rates apply to market, office, clone, reprocessing and
individual industry services. Standup defense includes point defense, seven Burst Projectors, both Guided Bomb
Launchers, Keepstar Arcing Vorton and the supported Standup fighter abilities. The native fuel moniker jettisons
eligible stacks into protected corporation loot. The Asset Safety window supports both low-GM postponement actions.
[Profiles and access](protocol/structures.md#native-structure-access-profiles) ·
[Standup area weapons](protocol/structures.md#standup-area-weapons-and-fireworks) ·
[Fuel and Asset Safety](protocol/structures.md#fuel-jettison-and-asset-safety-timer-controls)

Schema **277** saves access profiles and assignments. Schema **278** saves pending reinforcement terms.
Schema **279** preserves public departure loot and supports protected fuel containers. The client placement preview
also checks moving scene objects. Eden's server admission checks the fixed scenery and saved-structure positions.
Legacy POS towers have their own audit entry. Skyhook theft and combat remain in the sovereignty category, and
structure paintwork remains in cosmetics.

### Automated validation

The exact management selection passed **4** ownership, reinforcement and migration cases in **13 seconds**.
The notification fanout check passed in **6 seconds**. The defense selection passed **48** cases in **36.12 seconds**
after a **5.53-second** build. The deployment, recovery and Asset Safety selections exercised pinned exclusions,
boundary timestamps, checkpoint reopening, unauthorized actions, and public scoops into cargo, fleet hangar and
infrastructure hold.

The final solution build completed in **17.07 seconds** with zero warnings or errors. The affected run passed all
**107** cases in **59.28 seconds**. The final `StructureGameMasterTests` run passed all **6** cases in **13.75 seconds**
after a **14.66-second** build. The affected filter joined the following `FullyQualifiedName~` selectors.

| Area | Selectors |
| --- | --- |
| Profiles, fees and management | `StructureAccessProfileTests`, `StructureProfileMonitorTests`, `UpwellOfficeProtocolTests`, `IndustryFacilityRigTests`, `StructureOwnershipTransferTests`, `StructureReinforcementScheduleTests` |
| Deployment and custody | `StructureAnchoringTests`, `StructureDecommissionTests`, `StructureFuelJettisonTests`, `AssetSafetyTests`, `StructureBattleTests`, `StructureAttackTests`, `MetenoxTests`, `JumpBridgeTests` |
| Defenses and fitting | `StructureWeaponTests`, `StructureFittingRulesTests`, `StructurePointDefenseTests`, `StructureArcingVortonTests`, `StructureGuidedBombTests`, `StructureBurstProjectorTests`, `AreaWeaponBoundaryTests` |

A broader dependency run selected **767** cases in structures, industry, capital travel, migration, markets, docking
and corporation storage. It passed **765** in **655.16 seconds**, with one opt-in market replay skipped. Its one
failure was the previous expectation that forcing the GM unanchored state retained the installed core. The test now
checks the custody behavior, and the final six-case GM run passed.

The catalog and formatting policy suites passed **9** cases each. SDK style, tracked source formatting, line width,
local documentation anchors and Git whitespace checks passed. The checkout-wide format wrapper still reports six
XML differences in the pre-existing ignored NuGet cache under `.artifacts`.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Edit a profile in one session and check that a second pilot's Structure Browser refreshes its docking access.
- Deploy an eligible hull, confirm the initial repair timer, and preview the pending reinforcement schedule.

## Ships marked complete update, December 2, 2026

The current exporter marks **426 of 426** published ships complete. Before this milestone, the same catalog reported
386 complete hulls, 38 partial hulls, and two unassessed capsule profiles. The remaining specialist mechanics now cover
Sleeper targeting of the Zephyr, Covert Ops moon-survey flight time, interceptor Entosis fitting, tournament-hull booster
and drone traits, and the AU-79 Auroral capsule lifecycle. The exporter recognizes the existing Echelon and Zephyr
equipment, industrial core cycles, crystal and deep-core mining, and shared bays on eligible noncapital hulls.
[Published hull completion](protocol/fitting.md#published-hull-completion) · [Generated inventory](ship-content-coverage.json)

The measurement covers assembly or capsule recovery and the operational roles recorded by the exporter. Market, blueprint,
historical reward availability, and live client presentation are outside this measurement.

### Automated validation

The solution built in **14.62 seconds** with zero warnings or errors. Two exports against the installed catalog took
**5.84** and **7.37 seconds** and matched byte for byte. The ship IDs matched the 426-type baseline, all ship checks passed,
and every other entry matched the current baseline. The probe fixture also reproduced byte for byte.

The first passing focused run covered **8** mining, bay, refitting, and industrial core audit cases with a **7.05-second**
build and **18.44 seconds** of test execution. The separate Entosis and sovereignty protocol run passed **24** cases in
**15.27 seconds** with `FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.Entosis` and
`FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyWarfareProtocolTests` joined by OR.

The integrated selection passed **365 of 365** cases with zero skipped in **208.46 seconds** after a **16.04-second**
feature build. It used `tools/Test-Feature.ps1 -Filter`. Class selectors used `FullyQualifiedName~`. Exact methods used
`FullyQualifiedName=Eden.Protocol.Tests.` with the namespace and method below.

| Area | Selectors |
| --- | --- |
| Hull coverage, capsules and clones | `ShipContentCoverageTests`, `CapsuleHullTests`, `CapsuleCombatTests`, `PinnedImplantTests`, `ImplantServiceTests`, `JumpCloneTests`, `JumpCloneServiceTests`, `HomeStationTests` |
| Exploration and NPC behavior | `ProbeScanningTests`, `HackingWorldTests`, `SleeperGuardedSiteTests`, `NpcAggressionTests` |
| Boosters, fitting, drones and mining | `CombatBoosterTests`, `PilotBrainTests`, `UtilityDroneTests`, `MiningCrystalTests`, `MiningPollutionTests` |
| Exact methods | `Persistence.TechTwoHullTests.InterceptorCannotOnlineAnEntosisLinkBecauseOfItsCatalogCpuPenalty`, `Flight.CapitalTravelTests.SharedFleetHangarRevalidatesAccessAndTransfersOwnershipAcrossCheckpoint`, `Flight.CapitalTravelTests.MobileRefittingRespectsRangeAndWeaponsDeadline`, `Flight.CapitalTravelTests.IndustrialCommandShipsAdvertiseAndCompressTheirCatalogResources` |

Both Python policy suites passed **9** cases each. SDK style, repository source formatting, line width, documentation
links and anchors, and Git whitespace checks passed. The checkout-wide formatter reported six differences in pre-existing
ignored NuGet XML files under `.artifacts`. The full .NET suite was outside the requested validation scope.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Install AU-79, switch between clones, and verify the capsule model after undocking and after capsule loss.
- Launch a survey probe in a Covert Ops ship and compare the displayed flight time with the result notification.

## Modules marked complete update, December 2, 2026

This milestone marked **3,974 of 3,984** published module entries complete, covering all 3,974 modules with direct
capsuleer fitting. The previous export recorded 3,816 complete entries and the original November 30 audit recorded
3,733. The [inventory closure](#published-module-inventory-closure) records the later verification of the six retired
Mining Foreman Links and four integrated Lux weapons from the same published inventory.

Newly verified operation includes paid NPC neutralization and repair suppression, paid scanner and mining rig modifiers,
both survey launchers, all six Entosis Links, fighter equipment and capital tractors. Eden now operates all five Emergency
Hull Energizers, the Citizen Miner, both capital sensor arrays, the Zero-Point Mass Entangler, the Xarasier Capital Micro
Jump Drive and the Tactical Capsuleer Recloner. NPC local repair suppression uses Eden's hosted calculation with the
pinned size multipliers. The recloner's fuel and capsule settlement use the resident world and save the protection deadline.
[Module consumer coverage](protocol/fitting.md#module-consumer-coverage) ·
[Neutralizers and NPC local repair](protocol/fitting.md#neutralizers-and-npc-local-repair) ·
[Capital module protocol](protocol/capital-logistics.md#capital-sensor-arrays-mass-entangler-and-tactical-recloning)

### Automated validation

Two exports against the installed build 3662168 catalog took **11.51** and **10.75 seconds** and matched byte for byte.
A separate SQL query matched the exact **3,984** published module IDs. Every complete entry passed its fitting and operation
checks. The comparison also matched every entry in the other inventory categories to its previous JSON record.

The combined run built the solution in **15.03 seconds** with zero warnings or errors. It ran **542** focused cases in
**423.16 seconds**. It passed **539** cases and exposed two Tech II survey fitting failures and one assertion that still
expected fighter equipment to be incomplete. The survey launcher now routes its flight-time modifier to the paid survey
operation, and the coverage test now requires the implemented fighter consumer.

| Area | Combined selectors using `FullyQualifiedName~` |
| --- | --- |
| Defenses, fitting and catalog | `AssaultDamageControlTests`, `ShipContentCoverageTests`, `PassiveFittingTests`, `DroneEquipmentTests` |
| Mining, scanning and sovereignty | `MiningTierTests`, `MiningCrystalTests`, `ProbeScanningTests`, `InformationBoundaryTests`, `Entosis` |
| Capsules, world and boosters | `CapsuleCombatTests`, `WorldMigrationTests`, `CombatBoosterTests`, `RecloneProtection` |
| Capacitor warfare and NPC repairs | `CapacitorWarfare`, `NpcCapacitor`, `NpcRepairTests` |
| Capital modules | `CapitalTravelTests.CapitalSensorArray`, `CapitalTravelTests.MassEntangler`, `CapitalTravelTests.CapitalMicroJump`, `CapitalTravelTests.TacticalRecloner` |

The combined filter excluded `AdmittedEnergyHullBonusesConsumeTheirEarnedModifiersOnce`. An independent checkout of the
baseline `7c5dc17b` reproduced its six missing Energy Pulse Weapons fixture cases for the same six Triglavian hulls.

The final focused run passed **67 of 67** cases in **62.99 seconds** after a **12.16-second** feature build. It used a
union of the following `FullyQualifiedName~` selectors. These cases covered the corrected survey fitting, the fighter
consumer assertion, Burst ECM, fighter sensor strength, the fleet directory and capsule settlement.

- `AreaWeaponTests`, `CapitalTravelTests.CapitalSensorArray`, `CapitalTravelTests.TacticalRecloner`, `TacticalRecloneProtectionTests`
- `CapsuleCombatTests.TacticalRecloneSpawns`, `DroneEquipmentTests.CoverageIdentifiesImplemented`
- `ProbeScanningTests.CovertOpsShortensThePaidSurveyFlight`, `ProbeScanningTests.NativeSurveyProbeReportsTheFirstHit`,
  `InformationTests.SignalFocusingRigShortensThePaidScannerDeadline`

The final solution build passed in **14.50 seconds** with zero warnings or errors and reproduced the published coverage
inventory. The Windows export SHA-256 is `6FF11028EF37A0E9B5AC8353BEE2265559A4120F2A60352B1DE8333B4202256E`.
The Git blob uses LF line endings and has SHA-256 `98F8DD54FF43EE434D52B0E35FA5FE4FA34F1B70B736E3A60A3758D26FDDD3C5`.
Both Python policy suites passed nine cases each. `tools/Format.ps1 -Check` passed in a clean checkout in **41.69 seconds**.
Documentation links and anchors and Git whitespace checks passed.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Activate an Emergency Hull Energizer and verify the immediate burnout indicator and the paid structure resistance cycle.
- Reclone into a fleet supercarrier and verify the fleet entry, replacement capsule animation and temporary protection.

## Published module inventory closure

All **3,984 of 3,984** published build 3662168 module entries now pass their operational checks. The inventory contains
**3,974** capsuleer-fitted modules, **six** retired Mining Foreman Links with supported save conversion, and **four**
integrated NPC weapons that fire from their pinned Drifter hosts. [Generated inventory](ship-content-coverage.json) ·
[Published module eligibility](protocol/fitting.md#published-module-eligibility)

- **Mining Foreman Links.** Saved Tech I and Tech II assets, blueprints and active jobs convert to the corresponding tier of
  Mining Foreman Burst. The startup transaction settles affected open listings before converting custody and preserves paid
  claims and pending account rewards. Normal production and new listings use the successor types.
  [Conversion and settlement](protocol/fitting.md#mining-foreman-link-conversion) ·
  [Production admission](protocol/industry.md#retired-mining-foreman-production)
- **Lux weapons.** NPC targeting and damage use the pinned host profiles and report the integrated weapon type. Kontos
  and Xiphos fire from existing Abyssal Drifter hosts. Ballistra and Kopis fire from the Strategos Dreadnought and Kobalos
  Frigate in Eden's Azdaja Redoubt encounter. Destroying the escort ends the encounter and the dreadnought withdraws.
  [Pinned weapon bindings and encounter scope](protocol/combat.md#integrated-drifter-weapons)

### Automated validation

The final solution built in **24.01 seconds** with zero warnings and errors. Pinned exports took **6.10** and **5.83 seconds**
and matched byte for byte.
A read-only SQL query matched the exact **3,984** published module IDs to the export. Each has a passing operational check.
Only the ten entries above changed among the **6,079** published records. The Windows export SHA-256 is
`516EEA3161EE52B8D7C4EEE7D8C3CB0EE8BC76E72C1BFC11FB1000875AAF904D`. The Git blob SHA-256 with LF line endings is
`5E8AA2382C8192CE617315E2CC991459687E6842BE5A287CDE51D56A62FF5859`.

| Area | Results | Combined selectors using `FullyQualifiedName~` |
| --- | --- | --- |
| Coverage, firing, sites and production | **185 passed** in **93.76 s** | `ShipContentCoverageTests`, `EnergyTierTests`, `NpcIntegratedWeaponTests`, `NpcCatalogSharingTests`, `NpcCombatTests`, `AgencyTests`, `AbyssalRoomContentTests`, `CombatAnomalyFrameTests`, `SleeperEscalationTests`, `CommandBurstTests`, `ProductionCatalogTests` |
| Saved worlds and escrow | **118 passed** in **58 s** | `RetiredMiningForemanLinkMigrationTests`, `WorldMigrationTests`, `HypernetTests`, `ContractTests` |

Three exact cases covering migration and normal redemption retry and reversal passed in **7 seconds**. The wider migration
and redemption selection passed **32 of 33** cases. The `ShipSkin` case in
`SpecialActivationRewardsCannotBeIssuedAsOrdinaryInventory` failed with the same result on preserved baseline `7c5dc17b`.

Both Python policy suites passed nine cases each in **2.74 seconds** combined. The generated production and Tech II supply
inventories reproduced. `tools/Format.ps1 -Check` passed in a separate checkout in **61.96 seconds**. Documentation anchors
and Git whitespace checks passed. The full .NET suite and sustained load tests were outside this validation.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Open a pre-282 save containing a fitted Mining Foreman Link and check the successor module in the same slot.
- Scan the Azdaja Redoubt encounter and check Ballistra and Kopis in incoming damage messages.

## Published charge inventory closure

All **1,017 of 1,017** published charge types for build 3662168 are marked complete. The original audit recorded 958 and
the previous generated inventory recorded 999. The final 18 entries are Quest, Discovery and Gaze moon survey probes
and 15 Standup charges covering missiles, guided bombs, ECM scripts, the focused scrambling script, large fireworks
and flak. [Generated charge inventory](ship-content-coverage.json) ·
[Charge loading and operation criteria](protocol/fitting.md#published-charge-coverage)

The survey audit uses the flight profile shared by the ammunition loader and paid launch. Standup checks use a loaded
low-security Fortizar fit with one published consumer per charge family. Automated resident-world cases cover the actual
paid activations, including missile and bomb impact, script effects, cosmetic firework impact and a flak pulse.
[Moon survey protocol](protocol/information.md#moon-survey-probe-results) ·
[Standup combat protocol](protocol/structures.md#standup-area-weapons-and-fireworks)

### Automated validation

The solution built in **1.33 seconds** with zero warnings or errors. Two pinned exports took **9.78** and **8.67 seconds**
and matched byte for byte. An independent read-only SQL join matched all **1,017** charge type IDs and group IDs to the
export. All charge entries passed their checks. Exactly **18** entries changed among the **6,079** published records.
The Git blob SHA-256 with LF line endings is `B8C3B80DCFC19E0C487830BCE94A033300C31D38E697DFC522CE854B4ACA1D94`.

The first exact filter passed **5** cases in **13.17 seconds** after a **7.99-second** feature build. It selected
`PublishedStandupChargesPassLoadingAndOperationCoverage`, `PublishedSurveyChargesReachTheirPinnedDeadlines` and
`SurveyChargeWithoutScanRangeFailsAuditAdmission` by `FullyQualifiedName=`.

The combined filter passed **211** cases in **148.72 seconds** after a **1.64-second** feature build. The selection
joined these `FullyQualifiedName~` predicates with `|`.

- `Persistence.ShipContentCoverageTests`, `Exploration.ProbeScanningTests`, `Tests.Ammunition`
- `Structures.StructureAmmunitionTests`, `Structures.StructureWeaponTests`, `Structures.StructureGuidedBombTests`,
  `Structures.StructurePointDefenseTests`, `Structures.StructureEcmTests`, `Structures.StructureWarpDisruptorTests`
- `Structures.StructureAttackTests.StructureMissilesPayAtLaunch`

Both Python policy suites passed nine cases each in **2.45 seconds** combined. `tools/Format.ps1 -Check` passed in an
isolated copy of the source in **43.75 seconds**. Documentation links, anchors and Git whitespace checks passed.
The test runs were limited to the affected features and their dependencies.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Launch each survey probe and compare its unmodified flight deadline in the client.
- Swap Standup ECM scripts and verify the loaded script and racial strength changes on the structure fitting display.

## Published drone inventory closure

All **154 of 154** published drone types for client build 3662168 are marked complete. The generated inventory first
reached 154 with published hull coverage in `0ce7a634`. The November audit's 142 complete entries preceded admission of
four Rorqual mining drones and eight mutated result types. The completion count measures operational profiles and their
required hulls. Acquisition is tracked in the hosted supply audit. [Generated inventory](ship-content-coverage.json) ·
[Published drone coverage](protocol/drones.md#published-drone-coverage) · [Hosted supply audit](tech-two-supply-audit.json)

The Rorqual requirement now applies to both launch and reconnect. Mutated Drone Specialization improves combat damage
and mining yield. Individual rolls feed ship Dogma priming and space attribute updates, and deployed utility drones
carry their catalog group in the space contact.

### Automated validation

The solution built in **18.82 seconds** with zero warnings or errors. Offline production exports before and after the changes
took **5.92** and **5.91 seconds**, matched byte for byte and matched the tracked inventory. A separate read-only SQL join
matched all 154 published drone type and group IDs in **0.19 seconds**. All drone entries were admitted with every check
implemented. The export SHA-256 is `2739E3B6AFC80846B744133FAC83C2D422E32236561259F60895796DA73AD97E`.

The first exact `FullyQualifiedName=` selection passed **5** Rorqual cases in **14.03 seconds** after a 16.19-second build.
It selected `CapitalTravelTests.RorqualDronesCannotReconnectFromASubcapital` and
`CapitalTravelTests.RorqualDronesHarvestDeliverAndRecallAcrossRestart`.

The final exact mutation selection passed **9** cases in **17.50 seconds** after a 15.56-second build. It selected
`ExpandedMutationTests.RolledCombatDronesKeepIndependentStatsInFlightAndAfterCheckpoint`,
`ExpandedMutationTests.RolledCombatResultsUseTheirOwnDamageInResidentFlight` and
`ExpandedMutationTests.RolledMiningResultsCompleteTheirOwnResourceCycle`. An earlier run had one failed ice delivery case.
The final run uses the Covetor's mining hold for the subcapital cases so each can receive a complete ice block.

The broader selection passed **546** cases in **466.16 seconds** with zero failures or skips. It joined these
`FullyQualifiedName~` predicates with `|`. The pinned mutation case used the installed 3662168 catalog via
`EDEN_TEST_MUTATION_CATALOG` and verified all 441 published mutation programs and their published donors.

- `Combat.CombatDroneTests`, `Combat.ExpandedCombatDroneTests`, `Combat.ResidentDroneTests`, `Combat.DroneRecoveryTests`,
  `Combat.DroneSynchronizationTests`, `Combat.DroneEquipmentTests`
- `Combat.MiningDroneLifecycleTests`, `Combat.UtilityDroneTests`, `Combat.UtilityDroneIntegrationTests`,
  `Flight.CapitalTravelTests.Rorqual`
- `Exploration.ExpandedMutationTests`, `Exploration.MutaplasmidTests`, `Exploration.PinnedMutationCatalogTests`,
  `Persistence.ShipContentCoverageTests`, `Structures.StandupFighterTests`

Both Python policy suites passed nine cases each in **2.42 seconds** combined. `tools/Format.ps1 -Check` passed in
**44.57 seconds** in an isolated source copy and checked **3,820** files with CSharpier. Documentation links, anchors,
encoding, final newlines and Git whitespace checks passed. The test selections cover the changed features and their immediate
dependencies.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Compare two same-type mutated drones in the drone bay, then launch them and check that each retains its rolled values.
- Reconnect to a lost Excavator from a Rorqual and check that it delivers carried material before recall.

## Fleets update, December 3, 2026

Schema 283 checkpoints fleet hierarchy, member ranks and opt-outs, MOTD, options, Finder adverts, applications, invitations and
the fleet ID sequence. Character selection restores the fleet session. Active fleets reserve disconnected members' slots for
two minutes, and a fleet without online members can go dormant and reactivate when a member returns. Explicit departure, kick
and disband take effect immediately. [Fleet persistence and reconnect](protocol/fleets.md#fleet-persistence-and-reconnect)

Individual and group invitations reach eligible offline pilots when they select a character before the original deadline.
Paid invitations and wallet journals share a checkpoint, and retrying the same pending invitation charges once. The pinned
client can store a setup in character settings, apply it to a fleet in progress, or create a fleet from it. Setups restore
named groups, MOTD and recruitment options. [Offline invitations](protocol/fleets.md#offline-fleet-invitations) ·
[Saved setups](protocol/fleets.md#saved-fleet-setups)

Point, Sphere, Plane, Wall, Arrow and Relative formations support fleet, wing and squad warp. Fleet Formations and Fleet
Coordination gate the relevant settings. Eden assigns geometric slots deterministically and preserves member offsets for
Relative within 200 km. Existing navigation checks determine whether each ship can warp. [Native formations](protocol/fleets.md#native-fleet-warp-formations)

### Automated validation

Tool and solution restore passed. The solution built in **12.66 seconds** with zero warnings or errors. Exact-method tests covered
the fleet and advert restart, reconnect deadline, offline invitation, settings, formation and portal workflows. The combined
affected selection passed **232/232** in **90.07 seconds** after a **3.80-second** build. It joined these `FullyQualifiedName~`
predicates with `|`.

- `CooperativeFleetTests`, `Eden.Protocol.Tests.Fleets`, `FlightSessionTests`, `WarpCapacitorTests`, `SiteWarpInRuleTests`,
  `FlightBoundaryTests`, `TravelFilamentTests`
- `CharacterSettings`, `WorldMigrationTests`, `DetachedCheckpointTests`, `CheckpointOwnershipTests`, `ServerServicesTests`,
  `PlayerChatRoomTests`, `CorporationAdministrationTests`
- `OnGridFleetSharesBountyAndCanLootWreckUntilMembershipEnds`,
  `FleetTurnInSplitsResidentRewardsOnceAndPersistsBothShares`, `FleetmateOpportunitiesReadOnlyTheOwnersCurrentActiveMission`,
  `ScarletFleetUnlockLetsKeylessMembersWarpUntilTheExactDeadline`, `ConduitJumpPaysTheHostAndMovesOnlyEligibleConsentingFleetmates`,
  `CovertMobileBeaconSupportsFleetPortalWithHostFuel`, `SharedFleetHangarRevalidatesAccessAndTransfersOwnershipAcrossCheckpoint`,
  `DroneDelegationRulesTests`, `NativeBountyNoticeUsesEachFleetShareAndSavedDeadlineBeforeSettlement`

The final selection excluded `Eden.Protocol.Tests.Persistence.CheckpointOwnershipTests.CopyAllowsAnotherPaidShotAndKeepsEachCapturedGenerationCoherent`.
Its five-second paid-shot wait timed out on the candidate and on unchanged baseline `b2f573e3` in the same location. The final
capital portal case checks that reconnect sends the active bridge state. The catalog and formatting policy suites each passed
**9/9** in **4.42 seconds** combined. Formatting verification passed in **52.10 seconds** on a source-only copy after the root
command flagged cached XML under `.artifacts`. Documentation links, anchors, UTF-8, final newlines and Git whitespace passed.
The full .NET suite was outside this validation.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Nullsec sovereignty update, December 4, 2026

The remaining audit items now have resident gameplay and native service routes. Skyhook owners can configure customs
tariffs, secured-bay access and reinforcement timing, and transfer their orbital to an accepting corporation. Raiders
can discover theft windows, attack and link to a reagent silo, and recover the released surplus. A parent Skyhook has
one reinforcement cycle, and destroying it removes its resource contribution and its silo. Gamma, Plasma, Electric and
Exotic Stability Generators apply their catalog effects to ships in the system while the upgrade is powered.

This closes the pinned Eden-hosted sovereignty scope. Existing ship recharge ledgers use the current fit's curve over
a charge interval that spans a generator transition.
[Skyhook behavior and pinned evidence](protocol/sovereignty.md#skyhook-raids-combat-and-transfer) ·
[Stability Generator behavior and pinned evidence](protocol/sovereignty.md#stability-generators)

**Automated validation.** The final sovereignty and dependency filter passed **385/385** after an **11.68-second**
build, with **110.61 seconds** of test runner time. It exercised the resident world through automated fixtures,
including native discovery and raid linking, exact deadlines, alert timing, loot and checkpoint recovery, ownership
changes and reinforcement, customs custody, and generator effects on owner and visiting ships.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Follow a raid from the Star Map into the pinned client's theft panel and check that the
panel shows successful settlement.
