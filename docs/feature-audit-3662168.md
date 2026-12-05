# Eden emulator feature audit

**December 5, 2026 · Client build 3662168 · Eden revision `d212c292`**

Eden hosts the core sandbox for solo play and small groups. The largest remaining gameplay gaps are the unadmitted
mission catalog, encounter variety, the full AIR progression systems, and legacy starbase combat. The audit covers the
published source for the pinned client and Eden's documented hosting scope. For estimated scores, working workflows
receive full credit, materially limited workflows receive half credit, and missing workflows and compatibility replies
receive zero credit. **100%** means the documented Eden-hosted scope is complete. Catalog admission, modeled supply,
and protocol source candidates use their measured denominators below. The categories have different scopes and no
combined score. [Audited revision](https://github.com/CJ-SPT/Eden/commit/d212c292802164594f81398c447c2b65dd3ee5b1) ·
[Feature notes](feature-notes.md)

## Pilot, ship, and combat

| Category | Completion | Hosted workflows and remaining gaps |
| --- | ---: | --- |
| Accounts and character lifecycle | **100%** | Registration and encrypted login, session and password management, native creation and selection, portraits, resculpts, biomass, language, safe logoff, and PLEX entitlements. [Launcher](launcher.md#account-management-api) · [Character protocol](protocol/characters.md#pinned-character-search-cohort-clone-and-ship-tree-fixes) |
| Skills and clones | **100%** | Training queues and plans, Multiple Character Training, SP transactions and remaps, Expert Systems, accelerators, boosters, 837 physical-slot implants, home stations and jump clones, including Upwell and mobile bays. [Progression and clone evidence](protocol/characters.md) |
| Flight and navigation | **100%** | Manual and assisted movement, warp, autopilot, gate travel and cloak, docking and undocking, shared motion, fixed collision geometry, empire shipcasters and all 33 published general travel filaments. [Navigation](protocol/navigation.md) · [Travel filaments](protocol/travel-filaments.md) |
| Star Map, bookmarks, and Agency | **100%** | Routes, personal and shared locations, system activity and sovereignty overlays, the DED Agents Report and discovery for supported activities. The public Deadspace directory remains empty. [Map and locations](protocol/navigation.md) · [Hosted activities](protocol/agency.md#hosted-public-activities) |
| Inventory, docking, and assets | **100%** | Hangars and ship holds, transfers, assembly and repackaging, audited containers, boarding and wreck custody, corporation and Upwell deliveries, and asset search and recovery. Recent fixes cover native hold filtering and recalled drone repackaging. [Inventory](protocol/inventory.md) |
| Fitting and Dogma | **100%** | Fitting constraints, skills and hull bonuses, rigs, charge and weapon groups, saved fits and Multifit, heat and repairs, strategic subsystems, tactical modes and per-item mutations. [Fitting](protocol/fitting.md) · [Published equipment](ship-content-coverage.json) |
| Combat, ship loss, and Crimewatch | **100%** | Targeting, weapons, drones, repairs, EWAR, interdiction, safety and timers, duels, kill rights, deterministic CONCORD responses, ship and pod loss, insurance, escape bays and kill reports. [Combat](protocol/combat.md) · [Interdiction](protocol/interdiction.md) |
| Capitals and fighters | **100%** | Cynos, bridges and conduits, capital logistics and fitting services, Rorqual services, clone vats, and all 53 ship and 41 Standup fighter profiles in the hosted fighter scope. [Capital logistics](protocol/capital-logistics.md#published-fighter-abilities) |

## Activities, PvE, and production

| Category | Completion | Hosted workflows and remaining gaps |
| --- | ---: | --- |
| Agents and missions | **34.4% of catalog** | 996 of 2,892 definitions admitted, including all 100 career agents and 227 epic-arc stages. Journal, tracker and recovered-cargo fixes improve the native flows. The 1,896 blocked records include non-Data-Center COSMOS, trade lifecycles, unverified rosters and objectives, chain bindings and level-five rules. [Mission guide](missions.md) · [Definition audit](data/mission-support-3662168.csv) · [Agent protocol](protocol/agents.md) |
| Known-space NPCs and combat sites | **75%** | Belt pirates, guards, convoys, mining fleets and Clone Soldiers, bounties and wrecks, 199 ordinary anomalies, 50 DED layouts and two outpost follow-ups, sovereignty Major Threat sites, Dynamic Bounty payouts and opt-in ESS main and reserve banks. Broader expeditions, Homefront, Pochven, Resource Wars and pirate strongholds remain limited or open. [DED evidence](protocol/information.md#ded-catalog-expansion-and-escalations) · [Bounties and ESS](protocol/agency.md#dynamic-bounty-payouts-and-map-output) · [Homefront reference](https://wiki.eveuniversity.org/Homefront_operation) |
| Scanning, hacking, and exploration | **100%** | D-scan, ship and cargo scans, core and combat probe travel, scan-to-warp, moon surveys, six hacking profiles, 20 Ghost Site and 20 rare exploration identities. [Exploration protocol](protocol/information.md#probe-travel-hacking-boards-and-rare-exploration) |
| Wormholes | **100%** | Persistent connections, polarization, 3,805 static slots in 2,604 systems, Thera, C13, Drifter routes, class effects, Sleeper sites, resources and high-class escalations. [Wormhole protocol](protocol/wormholes.md#mapped-statics-and-high-class-escalations) |
| Abyssal Deadspace | **100%** | All 35 PvE filaments, 20 room families, solo and cooperative pockets, extraction loot, renewable survey-database buyers, 441 mutation programs and rotating Proving Grounds. [Abyssal protocol](protocol/abyssal.md#seeded-rooms-acquisition-and-proving-grounds) |
| Sansha Incursions | **85%** | Fifteen site identities, rotating focuses, gates and objectives, participation, ISK and banked LP, mothership rewards and roaming Sansha. Authored rooms, waves, loot and balance approximate retail. Some specialist weapons have narrower coverage. [Incursion campaigns](protocol/incursions.md#security-campaigns-and-system-effects) |
| Empire Faction Warfare | **80%** | Both warzones, enlistment, frontlines, complexes and battlefields, Advantage and conquest, militia missions, ranks, LP and shipcaster travel. Further encounter, reward, upgrade and beacon construction or damage coverage remains open. Playable Pirate Insurgency raid and Ice Heist sites cover a subset of the separate campaign. Corruption, suppression and FOB victory remain open. [Faction Warfare](protocol/faction-warfare.md) · [Hosted sites](protocol/agency.md#hosted-public-activities) |
| Mining, compression, and salvage | **100%** | Renewable ore, ice and gas, Mercoxit, crystals and residue, mining drones and Excavators, ledgers, refinery and fleet compression, moon mining and drilling, Bulwark reserves, tractors and salvage. [Mining and economy](feature-notes.md#mining-industry-and-economy) |
| Industry and reprocessing | **100%** | Personal and corporation jobs, research, copying, invention, all 119 reaction formulas, remote jobs, facility modifiers, usage fees, cost indices, erratic refining and eligible supercapital builds. Recipe admission and input reachability are measured below. [Industry protocol](protocol/industry.md#corporation-jobs-facility-pricing-and-production-inputs) |
| Planetary industry | **100%** | Persistent colonies, 68 schematics, depletion and recovery, templates, launches and player customs offices, including transfer, tax, combat, reinforcement and repair. [Planetary industry](protocol/planetary.md) |

## Economy, organizations, and territory

| Category | Completion | Hosted workflows and remaining gaps |
| --- | ---: | --- |
| Market, wallets, LP, and PLEX | **100%** | Station and Upwell markets, personal and corporation orders and wallets, escrow, Multibuy, PLEX Vault and trading, captured LP offers and HyperNet Relay. Personal transaction history uses the native date window. [Market history](protocol/industry.md#personal-market-transaction-date-bounds) · [Economy protocol](protocol.md#mining-industry-and-markets) |
| Contracts and direct trade | **100%** | Item exchange, auctions, couriers and sealed-package forwarding, organization assignments and settlement, bulk actions, trade in items, ISK and vault PLEX, and corrected blueprint and Upwell search. [Contracts](protocol/contracts.md) · [Inventory and trade](protocol/inventory.md) |
| Chat, mail, and social tools | **100%** | TLS XMPP, player channels, permissions and moderation, authorized bounded chat history, mail and lists, contacts, watchlists, calendars and notepad. [Social protocol](protocol/social.md) |
| Fleets | **100%** | Persistent fleets and Finder adverts, offline invitations, reconnect grace, saved setups, six warp formations, applications, regroup, tags, watchlists, Command Bursts and eligible shared loot and rewards. [Fleet persistence](protocol/fleets.md#fleet-persistence-and-reconnect) · [Finder and invitations](protocol/fleets.md#fleet-finder-invitations-and-application-feedback) |
| Corporations, alliances, and wars | **100%** | Recruitment, roles, votes, wallets and assets, offices and impound, transfer and friendly-fire preferences, alliances and billing, wars and War HQs, allies and reports, corporation goals and freelance deliveries. [Corporations](corporations.md) · [Alliances and wars](protocol/alliances.md) |
| Upwell structures | **100%** | Deployment, combat and reinforcement, cores and fuel, access and fees, transfers, Standup weapons and fighters, tether, economic and clone services, decommissioning, recovery and Asset Safety. [Structure protocol](protocol/structures.md) |
| Legacy starbases (POS) | **67%** | Opt-in low/null tower deployment and recovery, fuel and strontium custody, timed fuel use, force fields and permissions, single-material silo storage and one working battery and ammunition-array recipe. Siege and reinforcement, highsec deployment and broader batteries and service arrays remain open. [Tower workflows](protocol/structures.md#legacy-control-tower-anchoring) · [Assembly array](protocol/industry.md#legacy-ammunition-assembly-array) · [POS warfare reference](https://wiki.eveuniversity.org/POS_Warfare) |
| Nullsec sovereignty | **100%** | Hubs, Entosis, command nodes, ADM, capitals, custody, resource upgrades, navigation infrastructure, Skyhook harvesting and raids, and four Stability Generators. Recharge intervals that span a generator transition use the current fit's curve. [Skyhooks](protocol/sovereignty.md#skyhook-raids-combat-and-transfer) · [Generators](protocol/sovereignty.md#stability-generators) |

## Client features and emulator platform

| Category | Completion | Hosted workflows and remaining gaps |
| --- | ---: | --- |
| Cosmetics and character presentation | **45%** | Timed and permanent ship SKINs, owned-license gateway reads, persistent ship emblems, ship dirt, portraits, appearance edits, medals and corporation palette writes. Custom SKINR creation and sales, structure paintwork and equipped character titles remain open. [Ship cosmetics](protocol/inventory.md#ship-emblem-fitting) · [Paintwork reads](protocol/compatibility.md#structure-paintwork-solar-system-read-november-29-2026) |
| Guided onboarding, rewards, and live events | **65%** | Career agents, 125 recommended operations, opt-in login rewards, hosted Warpath, local Project Discovery exercises and configured tournaments. The AIR tutorial, AIR Career Program tracking and modern achievement claims remain open. Seasonal content and Discovery exercises have limited breadth. [Recommendations](protocol/operations.md) · [Login campaigns](protocol/characters.md#daily-login-campaign) · [Warpath](protocol/agency.md#warpath-security-mission-season) · [Project Discovery](protocol/project-discovery.md) · [Tournaments](protocol/tournaments.md) · [CCP AIR Career Program](https://support.eveonline.com/hc/en-us/articles/5194673685148-AIR-Career-Program) |
| Retail external services | **0%** | Eden hosts launcher and administrator APIs and a native in-game petition system. Retail-compatible ESI and SSO, payment checkout, account transfers and external Zendesk integration remain open. [Launcher](launcher.md#authentication) · [Petition workflows](protocol/compatibility.md#hosted-petitions-player-reports-and-client-diagnostics) |
| Autonomous capsuleers | **90%** | Persistent civilian and combat roles, market-backed fits and ship replacements, regional freight depots, tactical reloads, and expanded industry, career, fleet and organizational tuning. The documented 600-second replay held 6,000 scheduled pilots, settled 55,540 mining collections and missed the one-second tail queue target. It recorded zero freight deliveries, rival contacts and completed paid recoveries. Sustained 10,000-pilot capacity and income-funded recovery pacing remain unverified. World-funded refits default on. [Population guide](capsuleer-population.md) · [Dedicated replay](protocol/performance.md#dedicated-bot-admission-and-paid-work-replay) |
| Catalog and content pipeline | **90%** | Build-pinned provenance, explicit admission, generated schemas for 442 datasets and 4,913,627 records, and repeatable exports. The equipment export still classifies fighter and structure module roles generically, and a current scan finds more source call sites than the checked-in runtime inventory. [Catalog adoption](catalog-adoption.md) · [Runtime inventory](catalog-runtime-audit.json) |
| World simulation and persistence | **90%** | Resident ownership, transactional economy, retryable detached checkpoints, optional disk-backed live SQLite, interrupted scratch recovery, compact storage, concurrent offscreen sampling and profiling. Durability follows the last completed checkpoint on one host. Combined industry, fleet combat and background capacity remains unverified. [Runtime architecture](architecture.md#resident-world-and-background-saves) · [Disk-backed SQLite](protocol/performance.md#disk-backing-for-the-live-sqlite-image) |
| Hosting and administration | **90%** | Windows and Docker setup, remote TLS, authenticated administration, revisioned world and bot settings, diagnostics, catalog browser, world wipe with backup and role-scoped support tools. Live pause and resume, online world restore and multi-node failover remain open. Several settings activate on restart. [Docker](docker.md) · [World configuration](world-configuration.md#world-tuning) |
| Modding and development tools | **85%** | Versioned packages, trusted server plugins, client extensions, persistent mod state, skill authoring, native private dungeon playtests, opted-in graph debugging and Abyssal scene inspection. Tooling supports specific graphs, authorship operations and client builds. [Modding](modding.md) · [Keeper playtests](protocol/catalog.md#keeper-private-navigation-playtest) · [Abyssal authoring](protocol/abyssal.md#qa-abyssal-geometry-authoring) |

The known-space estimate weights 12 workflows. NPC populations and rewards, anomalies, DED and follow-ups,
sovereignty sites, bounty settlement, and each ESS bank receive full credit. Expedition breadth, Homefront, Pochven and
Resource Wars receive half credit. Pirate strongholds receive zero. The starbase score weights nine workflows.
Deployment, fuel, shield access, roles and silo custody receive full credit. Batteries and industry arrays receive half
credit. Siege and reinforcement and wider storage or service arrays receive zero.

## Measured inventories

| Measurement | Count | Coverage |
| --- | ---: | ---: |
| Published ships admitted and marked complete | 426 / 426 | **100%** |
| Published modules marked complete | 3,984 / 3,984 | **100%** |
| Playable published modules marked complete | 3,974 / 3,974 | **100%** |
| Published charges marked complete | 1,017 / 1,017 | **100%** |
| Published drones marked complete | 154 / 154 | **100%** |
| Published subsystems marked complete | 48 / 48 | **100%** |
| Mission definitions admitted | 996 / 2,892 | **34.4%** |
| Manufacturing definitions admitted with published blueprint and product | 4,043 / 4,054 | **99.7%** |
| Tech II products reachable in the hosted supply model | 1,100 / 1,185 | **92.8%** |
| MachoNet pairs with ordinary handler candidates | 1,278 / 1,364 | **93.7%** |
| Statically referenced gateway request types with candidates | 103 / 234 | **44.0%** |
| All packaged gateway request types with candidates | 107 / 295 | **36.3%** |

The ship export covers 424 assembled hulls and two capsule recovery profiles. Module completion includes six retired
Mining Foreman Links with save conversion and four integrated NPC weapons. The export still marks 356 structure modules
as external dependencies and 94 fighters as planned or dependent on other systems. The runtime feature scores use the
separate structure and fighter evidence. The manufacturing denominator requires a published blueprint and a published
product. Eleven such recipes are excluded, and four admitted unpublished career-shuttle recipes belong to a separate
cohort. The Tech II model excludes the three retired Tech II Mining Foreman Links.
[Equipment export](ship-content-coverage.json) · [Manufacturing export](production-catalog.json) ·
[Tech II supply model](tech-two-supply-audit.json)

MachoNet had five compatibility-only pairs, 81 unmatched pairs and 30 unresolved dynamic selectors. The gateway had
131 unmatched referenced types and 188 unmatched packaged types. Both scans use the stock archive and current source.
A candidate can be role-gated, incomplete, or an empty acknowledgement. The checked-in route inventories record the
pinned call sites and their classifications at earlier revisions.
[MachoNet inventory](client-routes/README.md) · [Gateway inventory](client-routes/gateway.md)

## Automated validation

The solution built in **19.13 seconds** with zero warnings or errors. The focused runner passed **10 of 10** cases in
**20.96 seconds** after a **1.23-second** build. Its filter joined the following exact method names with `|`, each with the
prefix `FullyQualifiedName=Eden.Protocol.Tests.`.

- `Combat.EssMainBankTests.ReserveKeyOpensFundedWindowAndPulsesSettleOnlyCurrentLinksAcrossCheckpoint`
- `Structures.StarbaseTowerTests.CorporationTowerLaunchAnchorAndScoopUseNativeCustodyAcrossCheckpoint`
- `Agents.WarpathChallengeTests.EligibleMissionTurnInsAdvanceNativeWarpathAndClaimRewardsOnceAcrossCheckpoint`
- `PilotSessions.DailyLoginCampaignTests.DailyTrackClaimsOncePerDowntimeAcrossCharactersAndCheckpoint`
- `Tournaments.TournamentTravelTests.NativeArenaJourneysOnlyMoveLockedOwnedShipsAndRestoreTheirRecordedStationsAcrossCheckpoint`
- `Capsuleers.CapsuleerAmmunitionSupplyTests.FirstPaidFitFillsLocalGangNeedOnlyWhenItCanBeSupplied`
- `Market.HistoryQueryTests.NativePersonalMarketTransactionsUseAnInclusiveStartDateAndRecentDefault`

The MachoNet and gateway scans took **49.90** and **7.01 seconds**. They scanned 12,789 modules without executing client
code. The route and gateway names matched the embedded inventories. Mission, manufacturing, Tech II and equipment
exports matched the tracked files after newline normalization. The anomaly audit counted 199 ordinary known-space
variants. The catalog runtime scan reproduced the typed coverage totals and classified 4,273 current source sites.
The separate pinned-client audit recorded a maintenance-bay assertion that also fails on its baseline. The full .NET suite and a fresh sustained-load run
were outside this audit. Documentation links, incoming anchors, UTF-8, final newline and Git whitespace checks passed.

[Focused test runner](../tools/Test-Feature.ps1) · [MachoNet scanner](../tools/Audit-ClientRoutes.py) ·
[Gateway scanner](../tools/Audit-ClientGateway.py) ·
[Pinned-client mismatch checks](protocol/compatibility.md#december-5-pinned-client-rea-audit) · [Prior audit with detailed validation filters and source notes](https://github.com/CJ-SPT/Eden/blob/d212c292802164594f81398c447c2b65dd3ee5b1/docs/feature-audit-3662168.md)

### Feature evidence from prior focused runs

| Scope | Evidence |
| --- | --- |
| <a name="skills-and-clones-update-december-1-2026"></a>Skills and clones | 758 of 758 focused cases passed. [Character progression](protocol/characters.md) |
| <a name="inventory-docking-and-assets-update-december-1-2026"></a>Inventory, docking and assets | 515 of 515 focused cases passed. [Inventory and custody](protocol/inventory.md) |
| <a name="abyssal-deadspace-update-december-2-2026"></a>Abyssal Deadspace | Room and NPC dependencies passed 142 cases. The Proving Grounds filter passed four. [Abyssal scope](protocol/abyssal.md#seeded-rooms-acquisition-and-proving-grounds) |
| <a name="mining-compression-and-salvage-update-december-2-2026"></a>Mining, compression and salvage | The combined tree passed 214 of 214 focused cases. [Mining and industry](feature-notes.md#mining-industry-and-economy) |
| <a name="scanning-hacking-and-exploration-update-december-2-2026"></a>Scanning, hacking and exploration | The affected run passed 471 of 471 cases. [Exploration scope](protocol/information.md#probe-travel-hacking-boards-and-rare-exploration) |
| <a name="wormholes-update-december-2-2026"></a>Wormholes | The affected run passed 320 of 320 cases. [Wormhole scope](protocol/wormholes.md#mapped-statics-and-high-class-escalations) |
| <a name="industry-and-reprocessing-update-december-2-2026"></a>Industry and reprocessing | The broad selection passed 811 of 816 cases. Focused reruns passed after fixture and expectation edits. [Industry scope](protocol/industry.md#corporation-jobs-facility-pricing-and-production-inputs) |
| <a name="contracts-and-direct-trade-update-december-2-2026"></a>Contracts and direct trade | 360 of 360 focused cases passed. [Settlement and trade](protocol/contracts.md) |
| <a name="corporations-alliances-and-wars-update-december-2-2026"></a>Corporations, alliances and wars | 469 passed with one opt-in skip, followed by 307 passing cases in the final affected selection. [Organization features](corporations.md) |
| <a name="upwell-structures-update-december-2-2026"></a>Upwell structures | Two affected selections passed 107 and 6 cases. [Structure lifecycle](protocol/structures.md) |
| <a name="ships-marked-complete-update-december-2-2026"></a>Published ships | 365 of 365 focused cases passed. [Hull completion](protocol/fitting.md#published-hull-completion) |
| <a name="modules-marked-complete-update-december-2-2026"></a><a name="published-module-inventory-closure"></a>Published modules | 67 cases passed for playable modules. Coverage, firing, production and saved-world selections passed 185 and 118 cases for the full inventory. [Eligibility and save conversion](protocol/fitting.md#published-module-eligibility) |
| <a name="published-charge-inventory-closure"></a>Published charges | 211 focused cases passed. [Loading and operation](protocol/fitting.md#published-charge-coverage) |
| <a name="published-drone-inventory-closure"></a>Published drones | 546 focused cases passed. [Drone coverage](protocol/drones.md#published-drone-coverage) |

## Live acceptance

Not performed; agent client testing is disabled.

## Optional maintainer checks

- Run a two-client economy loop from mining and manufacture through sale, refit, loss and replacement, then reconnect after a checkpoint.
- Run hosted Warpath and an ESS bank in the pinned client and verify native progress, settlement and reconnect.
- Run a sustained dedicated-host workload with background industry, freight and fleet combat, tracking frame latency, scheduler backlog and checkpoints.
