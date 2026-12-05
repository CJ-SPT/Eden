# Agent missions

[Protocol index](../protocol.md) / [Documentation index](../README.md)

## Approaching mission bookmarks

The **Approach** action on an agent mission bookmark uses the bound `GotoLocation(locationType, locationNumber,
referringAgentID)` call. Eden resolves slot **0** against the selected pilot's current accepted mission from that
agent. The optional referral may be `None` or the bound agent. It supports combat and mining entrances that are
visible without scanning, courier pickup and delivery points, retrieval return locations, and epic arc handoffs.

The ship must be in space, in the same system as the destination, and closer than **10,000,000 m**. Approach steers to
the saved entrance coordinates or follows a live object with zero stand-off. The range check measures to the
point for coordinates and between surfaces for objects, including fixed agents beyond local target tracking range.
The route shares the accepted-mission destination checks with `WarpToLocation` and retains that command's solo and
fleet warp behavior.

Build **3662168** `movementFunctions.py:398–407` (`3f4d5b5d1ed3`) sends the native bound call.
`menucheckers/bookmarkChecker.py:31–46,113–139` (`3b204bcfeafb`) checks range, system, and flight state.
`appConst.py:1473` (`b424150a6925`) supplies the range limit. EVE.js **261108.1** `agentMgrService.js:1445–1468`
(`34544351a7ad`) follows item targets and steers to point targets. [EVE University bookmarks](https://wiki.eveuniversity.org/Bookmarks)

**Automated validation.** The exact method filter passed five cases in 25.51 seconds after a 17.22-second build.
`MissionApproachTests` exercises the bound agent route, the point and follow commands, the exact range limit,
courier endpoints, and rejection of malformed, remote, stale, and foreign requests without moving the ship.
`SpaceFetchReturnBookmarkApproachesAndWarpsToTheIssuingContact` verifies that the fixed agent stays a follow target
from 9,000 km and remains available for warp. The existing mission warp and ordinary bookmark approach filter passed
six cases in 19.18 seconds.

The solution built in 0.88 seconds with zero warnings or errors. The affected filter passed all 169 cases in
272.62 seconds across `MissionApproachTests`, `MissionProtocolTests`, `MiningMissionTests`, `MissionTradeTests`,
`DataCenterMissionTests`, `EpicArcWireTests`, the epic arc handoff, native ordinary bookmark approach, and the
fleet point warp and pending-warp cases. The Python policy suites, client route audit, catalog access policy,
scoped formatting, and local documentation checks passed. The repository-wide `Format.ps1 -Check` flagged six
ignored NuGet XML files.

**Live acceptance.** Not performed; agent client testing is disabled.

## QA mission picker

Build 3662168's `evemissions/client/qa_tools.pyj` calls `agentMgr.GetPlausibleMissionIDs(agentID)` at offset 12 in
`_select_mission`. The picker iterates the integer IDs at offsets 94–107, looks up each mission in its client catalog,
and opens the selection window. Choosing a mission invokes the separate `/agent … offer …` command at offsets 196–219.
The pinned archive hash is recorded in the [client RPC inventory](../client-routes/README.md).

Eden exposes the picker to selected pilots on accounts with the QA role. The reply is a Python list of distinct,
ordered catalog mission IDs. It shares the offer pool for ordinary, fixed-location event, militia, and storyline agents
at the agent's catalog level. Division, faction, eligibility, chain-entry and resident-world filters apply as they do to
ordinary offers. Unknown NPC agents and agents outside these pools have an empty list. The query reads the catalog and
leaves the journal untouched. Special career, epic arc, research, and Paragon flows retain their own selectors. The
separate client slash command remains outside this route.

EVE.js **261108.1** uses an agent-scoped candidate list in `agentMgrService.js` and `missionAuthority.js`
(SHA-256 prefixes `34544351a7ad` and `969438da8440`). [EVE University agent categories](https://wiki.eveuniversity.org/Agents)

## Cargo drops on NPC destruction — November 29, 2026

An authored spawn group can set `lootInContainer` alongside a positive `lootTypeId` and `lootQuantity`. Groups in the
same wave with the same authored loot item share the existing last-survivor rule. The final eligible NPC leaves its
normal wreck and a separate cargo container at the destruction position. Other groups in the wave can stay alive.
The `lootEachMember` option retains per-member drops. The direct-to-pilot cargo mode is mutually exclusive with
container drops.

The kill and its cargo container commit together. The container uses ordinary cargo-container access and transfer
rules, with the issuing mission pilot as the owner. It expires at the earlier of the mission deadline and the
normal two-hour cargo-container lifetime. The resident simulation and SQL fallback share the settlement logic.

### Automated validation

The exact `MissionHealthWaveTests.FinalEligibleKillPlacesOneSeparateCargoContainerAcrossCheckpoint` case passed
in 8.51 seconds after a clean 6.31-second build. It uses a synthetic encounter to test last-eligible-kill behavior,
rollback, checkpoint reload, the separate wreck and container, and cargo transfer. The solution build took 0.72 seconds
with zero warnings or errors. All 64 affected tests passed in 26.63 seconds across `MissionHealthWaveTests`,
`MissionRetrievalTests`, `JettisonTests`, `WreckTests`, and `PublicLootCreationTests`. All 17 Python catalog and
formatting policy cases passed. `tools/Format.ps1 -Check` and `git diff --check` passed.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Smuggler Interception — November 29, 2026

Six additions complete the eight build-3662168 entries in this family. Each mission asks for ten Militants, type
25373, from two transport ships. The level-one and level-three Serpentis encounters supply ten in each transport
wreck, as reported by players. The remaining variants use Eden's shared rule for a single shipment in the final
transport wreck. The level-three Serpentis gates use native ship type list 451.

| Record | Faction and level | Dungeon | Required combat |
| --- | --- | --- | --- |
| 2541 | Serpentis 1 | 969 | Both transports and three destroyers |
| 2543 | Serpentis 3 | 973 | Both transports and six escorts in the final pocket |
| 2544 | Angel 4 | 975 | All 21 first-pocket ships, then both transports and six escorts |
| 2545 | Blood Raider 1 | 968 | Both transports and five escorts |
| 2547 | Guristas 3 | 972 | All 20 first-pocket ships, then the two transports, battlecruiser, and ten reinforcements |
| 2548 | Blood Raider 4 | 974 | All 20 first-pocket ships, then both transports and ten escorts |

Level-one Serpentis spawns two four-frigate groups when a ship approaches either living transport. The source
reports give the arrival trigger and reinforcement positions. Eden uses the native 15 km acquisition value for
the approach threshold. Level-one Blood Raider reinforcements respond to initial shield damage on either of the two
optional patrol destroyers. Damage to identically typed convoy escorts leaves the patrol wave pending. The EVE.js
Blood Raider capture infers a timer and a pickup beside the superstructure from separated log events. Eden uses
the observed destroyer attack and transport wreck rules from the player reports.
[Serpentis revision 231155](https://wiki.eveuniversity.org/Smuggler_Interception_(Serpentis)_(Level_1)) ·
[Blood Raider revision 191940](https://wiki.eveuniversity.org/Smuggler_Interception_(Blood_Raiders)_(Level_1)) ·
[Blood Raider firsthand report](https://eve-survival.org/wikka.php?show_comments=1&wakka=SmugglerInterception1br) ·
[EVE.js pack revisions](#mission-layout-corrections--november-9-2026)

The Guristas level-three sequence follows the detailed 2014 playthrough. In the first pocket, damage the
Mortifier's armor and then the armor of any reinforcement Silencer to bring in the two groups. In the final
pocket, hull damage to the Assaulter brings in ten required enemies. Their destruction brings in an optional
Mortifier and Inferno. At 30% armor, the Inferno can bring in four more optional cruisers. Later reports give
different rosters and completion conditions. Eden uses one documented branch at the pinned room-local anchors.
[Guristas revision 214690](https://wiki.eveuniversity.org/Smuggler_Interception_(Guristas_Pirates)_(Level_3)) ·
[Guristas dated walkthrough](https://eve-survival.org/?wakka=SmugglerInterception3gu)

The level-four Blood Raider roster follows the detailed EVE-Survival report. Both level-four reports agree on
the full first-pocket clear and the final transport group. The level-three Serpentis objective uses the middle
group. Eden uses its shared NPC acquisition and incidental loot behavior for all six additions.
[Serpentis level-three report](https://eve-survival.org/?wakka=SmugglerInterception3se) ·
[Angel level-four report](https://wiki.eveuniversity.org/Smuggler_Interception_(Angel_Cartel)_(Level_4)) ·
[Blood Raider level-four report](https://eve-survival.org/?wakka=SmugglerInterception4br)

The flight session matches pending approach targets against visible NPC contacts. The resident mission store checks
the current positions of the owner and live targets before committing the new groups. Health events can target a
source group by saved NPC slot. Approaches and qualifying damage settle with the spawned wave, and persisted
membership guards against duplicate reinforcements after checkpoint reload.

### Automated validation

The exact feature build took 9.53 seconds with no warnings or errors. All **16 focused cases passed in 22.67 seconds**.
The filters used the following methods in `Eden.Protocol.Tests.Agents`.

- `MissionContentTests.SmugglerInterceptionUsesPinnedGatesAndCompletesAfterItsConvoy`
- `MissionContentTests.SmugglerInterceptionSerpentisPatrolsRespondToLiveTransportProximity`
- `MissionContentTests.SmugglerInterceptionBloodRaidersReinforceOnTheFirstHitToEitherOptionalDestroyer`
- `MissionContentTests.SmugglerInterceptionGuristasReinforcementsTrackHealthAndClearanceAcrossCheckpoint`
- `MissionHealthWaveTests.NpcHealthWaveOnlyTriggersForTheSelectedGroupIncludingOnLethalDamage`
- `MissionContentTests.ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters`
- `MissionContentTests.CargoDeliveryBloodPatrolTriggersOnlyNearTheWarehouse`

The cases verify pickup from both wrecks where authored, ten-unit turn-in, gate passage and clearance, group-only
damage and rollback, and progress across checkpoints. Three identical warmed flight updates outside the transport
boundary used zero SQL commands, database connections, or fitting rebuilds. The 39 Python policy cases passed.
Fresh read-only catalog exports reproduced all three artifacts in 4.46 seconds. The fixture adds 16 types and
75 source records.

The solution build took 0.73 seconds with no warnings or errors. The affected .NET suite passed all **256 cases
in 202.28 seconds**. It covered `MissionGateTests`, `MissionGateAccessTests`, `MissionLayoutTests`,
`MissionSpawnClearanceTests`, `MissionReinforcementTests`, `MissionHealthWaveTests`, `MissionRetrievalTests`,
`MissionEncounterTests`, `MissionStructureTests`, `CombatAnomalyTests`, `IdleAnomalyFrameTests`, and the
Smuggler Interception methods in `MissionContentTests`. The filter also included the Cargo Delivery proximity,
Attack of the Drones checkpoint, expanded catalog, and shared combat objective cases in that class.
`tools/Format.ps1 -Check` and `git diff --check` passed.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Unauthorized Military Presence — November 29, 2026

Ten build-3662168 `BasicKillMission` records bind to their own dungeons, transport hulls, and ten-unit cargo objectives.
The transport wreck carries the native shipment. The mission requires the listed enemies and cargo at the agent.
Native gate objects bind the room order. Angel level four locks its first gate until all seven entrance guards are
destroyed. The Gallente level-one gates use default open access, and both combat pockets count toward completion.

| Record | Faction and level | Dungeon | Required combat | Cargo |
| --- | --- | --- | --- | --- |
| 2389 | Guristas 1 | 943 | Transport after the final-pocket trigger | Militants |
| 2392 | Gallente 1 | 945 | All 25 ships across both combat pockets | Marines |
| 2395 | Ammatar 2 | 940 | Transport and six escorts | Marines |
| 2396 | Angel 2 | 873 | Timed transport and six escorts | Militants |
| 2397 | Blood Raider 2 | 939 | Transport and six escorts | Militants |
| 2399 | Serpentis 3 | 953 | Transport | Militants |
| 2402 | Blood Raider 4 | 902 | Timed transport and ten escorts | Militants |
| 2403 | Angel 4 | 961 | Seven entrance guards, then the transport and eleven escorts | Militants |
| 2404 | Gallente 4 | 960 | Transport and twelve escorts | Marines |
| 2405 | Caldari 4 | 959 | Two transports and thirteen escorts | Marines |

The Guristas level-one roster uses the documented Invader and Saboteur death triggers. The two gates are open.
The second trigger launches the required transport while its escort ships stay optional. The Serpentis level-three
transport alone meets the combat requirement, consistent with the latest blitz report. Its spawn uses the pinned
Solar Harvester anchor, about 90 km from entry, which carries the distinct convoy grouping.
[Guristas dated reports](https://eve-survival.org/wikka.php?show_comments=1&wakka=UnauthorizedMilitaryPresence1gu) ·
[Serpentis revision 231945](https://wiki.eveuniversity.org/Unauthorized_Military_Presence_(Serpentis))

The level-two Angel convoy arrives 20 seconds after entering its pocket. Level-four Blood Raider reports describe a
short delay. Eden models five seconds and keeps the reported optional force together at the Holy Dome. Those reports
give the combined roster for that cluster. The level-four Angel gate follows the April 2026 report. Older pilots
reported an unlocked gate. For Caldari level four, the original overview image separates the far transport cohort
from nearer groups. Eden uses the later requirement to clear the whole cohort and its standard single shipment in
the last transport wreck.
[Level-two Angel revision 231149](https://wiki.eveuniversity.org/Unauthorized_Military_Presence_(Angel_Cartel)_(Level_2)) ·
[Level-four Blood Raider report](https://wiki.eveuniversity.org/Unauthorized_Military_Presence_(Blood_Raiders)_(Level_4)) ·
[Level-four Angel revision 230471](https://wiki.eveuniversity.org/Unauthorized_Military_Presence_(Angel_Cartel)_(Level_4)) ·
[Caldari report](https://eve-survival.org/wikka.php?wakka=UnauthorizedMilitaryPresence4ca) ·
[Caldari entrance overview](https://eve-survival.org/missions/militarypresence4ca-1.jpg) ·
[Caldari transport overview](https://eve-survival.org/missions/militarypresence4ca-2.jpg)

The Ammatar level-two and Gallente level-four cargo follows the pinned Marines objective and briefing. Some
reports call the cargo Militants. The local EVE.js packs mark the family provisional. For example, the Blood
Raider level-four pack chooses a Corpus Apostle carrier. Eden binds the reported Blood Raider Personnel Transport
and uses the pinned encounter geometry. These variants use Eden's shared NPC acquisition and incidental loot rules.
[Mission reports by faction](https://wiki.eveuniversity.org/Unauthorized_Military_Presence) ·
[EVE.js pack revisions](#mission-layout-corrections--november-9-2026)

Six other catalog rows remain unresolved. Mordu level one needs the transport base hull and Sabre damage trigger.
Guristas level three needs its independent group attack and clear triggers. The remaining Amarr, Minmatar, and
Caldari variants need rosters and objective evidence tied to their own dungeons.

### Automated validation

The final exact run matched 14 cases in `Eden.Protocol.Tests.Agents.MissionContentTests`. The feature build took
11.51 seconds with zero warnings or errors. All 14 passed in 21.29 seconds.

- `UnauthorizedMilitaryPresenceUsesPinnedGatesAndTransportWreckForTurnIn`
- `UnauthorizedMilitaryPresenceGuristasReinforcementsStayLocalAndSurviveCheckpoint`
- `UnauthorizedMilitaryPresenceTimedConvoyKeepsItsRoomArrivalDeadlineAcrossCheckpoint`
- `ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters`

The cases exercise the native gate sequence, required guards, wreck inventory and one-time payment for all ten
records. The checkpoint cases verify the two convoy deadlines and room-local kill triggers. All 39 Python policy
tests passed across the mission, catalog, and formatting suites. Re-export from the read-only catalog reproduced
the manifest, audit, and fixture byte for byte in 4.10 seconds. The fixture added 101 types and 337 source records.

The solution built with zero warnings or errors. All **234 affected .NET cases passed in 166.90 seconds**.
The filter matched `MissionGateTests`, `MissionGateAccessTests`, `MissionLayoutTests`, `MissionSpawnClearanceTests`,
`MissionReinforcementTests`, `MissionHealthWaveTests`, `MissionRetrievalTests`, `MissionEncounterTests`, and
`MissionStructureTests`. It also matched the `MissionContentTests.UnauthorizedMilitaryPresence` prefix, the exact
catalog load above, and `EveryNewCombatVariantHasWorkingObjectivesCargoAndExactlyOnceTurnIn`.
`Format.ps1 -Check` and `git diff --check` passed.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Cargo Delivery warehouse ambushes — November 29, 2026

The build-3662168 catalog contains sixteen `BasicKillMission` records in eight exact encounter pairs. Each pair
shares one ungated pocket, a named warehouse 38.89 km from the entry, and a native cargo objective. Acceptance
seeds only the mission-owned warehouse. Retrieve its full shipment and return the required quantity to the agent.
Buying the same commodity leaves the warehouse objective pending. [EVE-Survival blitz report](https://eve-survival.org/?wakka=CargoDeliveryBlitz)

| Encounter | Mission records | Dungeon | Warehouse | Shipment |
| --- | --- | --- | --- | --- |
| Angel, level 1 | 2959, 2960 | 1982 | 576942 | 1 crate of Synthetic Oil (2652) |
| Blood, level 1 | 2961, 2962 | 1983 | 577033 | 1 crate of Synthetic Oil (2652) |
| Angel, level 2 | 2963, 2966 | 1984 | 576851 | 1 crate of Silicate Glass (2732) |
| Blood, level 2 | 2964, 2965 | 1986 | 577215 | 1 crate of Silicate Glass (2732) |
| Blood, level 3 | 2968, 2969 | 1987 | 577397 | 10 Spiced Wine (42) |
| Serpentis, level 3 | 2967, 2970 | 1989 | 577852 | 10 Spiced Wine (42) |
| Blood, level 4 | 2971, 2973 | 1988 | 577488 | 10 Quafe Ultra (12865) |
| Serpentis, level 4 | 2972, 2974 | 1990 | 669019 | 10 Quafe Ultra (12865) |

Eden uses a 15 km surface threshold for the two low-level Blood Raider patrols. The level-one report gives the
distance, and the level-two report confirms an approach trigger in the same warehouse layout. The other six
encounters trigger the warehouse ambush on the first successful transfer, including a partial transfer. Opening the
warehouse leaves the ambush pending. The level-four Serpentis room also has three initial defenders. Its Chief
Infantry casualty can bring in an independent wave before or after pickup.
[Cargo Delivery reports by variant](https://wiki.eveuniversity.org/Cargo_Delivery) ·
[Serpentis level-four player observations](https://eve-survival.org/wikka.php?show_comments=1&wakka=CargoDelivery4se)

For Angel level one, Eden follows the 2026 pickup report. The older report describes an approach trigger. For
Blood level four, the sources identify both Cleric and Friar destroyers, so either authored type can call the
reinforcements. The eight named enemies keep their pinned display names. Eden selects reported base hulls where
identified and compatible hulls for the other names. Blood level two uses the Corpii Diviner frigate for the
reported Corpii Devoter slot. The pinned Devoter is a destroyer. The EVE.js security packs mark these entries
provisional and model cargo from NPCs. The native warehouses and the pickup reports govern the Eden bindings.
[Angel level-one report](https://wiki.eveuniversity.org/Cargo_Delivery_(Angel_Cartel)_(Level_1)) ·
[Blood level-four report](https://wiki.eveuniversity.org/Cargo_Delivery_(Blood_Raiders)_(Level_4)) ·
[EVE.js pack revisions](#mission-layout-corrections--november-9-2026)

The resident transaction commits each trigger with its wave. The same transaction settles cargo, pickup progress, and
the pickup ambush. Saved wave membership makes repeat approach and partial transfers idempotent across checkpoint
reload. The warm mission view exposes pending approach points to the owner’s flight session and refreshes them after
the commit. Combat progress can bring in optional reinforcements while the pilot retrieves cargo or leaves the pocket.

### Automated validation

`Test-Feature.ps1` built the affected project in 6.10 seconds with zero warnings or errors. All 26 focused cases passed
in 30.41 seconds using these exact methods on `Eden.Protocol.Tests.Agents.MissionContentTests`.

- `CargoDeliveryTakesPinnedWarehouseCargoAndTurnsInWithSurvivingGuards`
- `CargoDeliveryBloodPatrolTriggersOnlyNearTheWarehouse`
- `CargoDeliverySerpentisRespondsIndependentlyToPickupAndDefenderClear`
- `CargoDeliveryPurchasedCargoLeavesTheWarehouseObjectivePending`
- `CargoDeliveryAngelReinforcementsRespondToEitherReportedHullClassOnce`
- `ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters`

The cases cover all sixteen warehouse turn-ins, the 15 km flight boundary and cached point refresh, failed and
partial transfers, checkpoints, each of the two level-two Angel trigger classes, and the level-four Serpentis waves
in either order. All 22 mission policy, eight catalog policy, and nine formatting policy cases passed. The exporters
reproduced the manifest, audit, and fixture byte for byte in 3.77 seconds. The fixture adds 34 types and 200 records.

The four Blood Raider cases passed again in 13.78 seconds with an added check for three identical warm flight
updates outside the patrol boundary. Those updates used zero SQL commands, database connections, or fitting rebuilds.

The solution built in 10.81 seconds with zero warnings or errors. All **237 affected .NET cases passed in
180.74 seconds**. The filter matched `MissionRetrievalTests`, `MissionReinforcementTests`, `MissionHealthWaveTests`,
`MissionLayoutTests`, `MissionSpawnClearanceTests`, `MissionEncounterTests`, `MissionStructureTests`,
`EpicArcDeliveryTests`, `EpicArcHackingTests`, `EpicArcProgressionTests`, `CombatAnomalyTests`, and
`IdleAnomalyFrameTests`. It also matched the `MissionContentTests.CargoDelivery` prefix, the exact catalog load above,
`EveryNewCombatVariantHasWorkingObjectivesCargoAndExactlyOnceTurnIn`, and
`AttackOfTheDronesSpawnsOnlyTheDestroyedOpeningShipsWaveAcrossCheckpoint`. `Format.ps1 -Check` and `git diff --check` passed.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Attack of the Drones — November 29, 2026

Level-four mission 3060 uses dungeon 2022, room 14355 and entry 611858. The native `BasicKillMission` has no
cargo objective. The encounter occupies one ungated, normal-space pocket. The client dungeon uses faction 500021.
Its four opening anchors share NPC grouping 30914. Four separate groupings supply the reinforcement anchors.
Every Eden spawn uses the Rogue Drone faction 500025.

Each opening ship brings in its own reinforcement group when destroyed. The current UniWiki report calls for
a full clear, consistent with December 2015 player reports of clearing all four groups to complete the mission.
Earlier accounts describe using the position of an opening ship to select a particular reinforcement. The older
EVE.js level-four security pack ties 3060 to the same dungeon and treats the roster and wave triggers as provisional.
[UniWiki revision 223905](https://wiki.eveuniversity.org/Attack_of_the_Drones) ·
[EVE-Survival report and player comments](https://eve-survival.org/?show_comments=3&wakka=AttackoftheDrones4) ·
[EVE.js pack revisions](#mission-layout-corrections--november-9-2026)

Pinned build-3662168 source record SHA-256 values are `a37c28dde20bd924584c0b1479c571b13e8c23b5b053bd2a328932c79869ce48`
for mission 3060 and `81378ec0e989b94c642877a65638a2a8cd9241c9fb0bbd358b20679073e7bdff` for dungeon 2022.

The pinned anchors carry the same trigger flag and supply no mapping from an opening ship to its reinforcement.
Eden uses the associations below and selects compatible hulls from the reported roster. The four ships appear
on arrival. Player reports describe a short opening delay without a duration. The modeled groups add ten
battleships in total, consistent with the current UniWiki report.

| Opening ship and anchor | Reinforcement anchor | Reinforcements |
| --- | --- | --- |
| Bomber Alvum, 611864 | 611866 | Three elite frigates and two battleships |
| Bomber Alvum, 611879 | 611882 | Three destroyers and two battleships |
| Defeater Alvatis, 611894 | 611899 | Three cruisers and three battleships |
| Defeater Alvatis, 611910 | 611915 | Three battlecruisers and three battleships |

An authored group can bind to a specific mobile anchor in its own room. A death trigger can select the zero-based
spawn slot of one member of an earlier wave in the same room. The slot is part of the saved NPC, so ships with the
same hull can cause different reinforcements in any kill order. The kill and new group commit together through the
resident mission transaction. The saved wave membership guards against repeated spawns after checkpoint reload.

### Automated validation

`Test-Feature.ps1` built the feature in 6.24 seconds with zero warnings or errors. All six cases passed in 11.44
seconds using these exact methods in `Eden.Protocol.Tests.Agents`.

- `MissionContentTests.AttackOfTheDronesSpawnsOnlyTheDestroyedOpeningShipsWaveAcrossCheckpoint`
- `MissionContentTests.ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters`
- `MissionHealthWaveTests.NpcDeathWaveSourceSlotRequiresAnEarlierGuaranteedRoomLocalMember`
- `MissionHealthWaveTests.MissionSpawnGroupAnchorMustReferenceAMobileAnchorInItsRoom`
- `MissionReinforcementTests.CountedNpcDeathsSpawnIndependentWavesAcrossRollbackAndReopen`

The mission test checks the four waves in nonsequential order, rollback, checkpoint reopen, anchor positions, all 26
required kills and one-time payouts. The mission, catalog and formatting policy suites passed 22, eight and nine
cases. Both exporters reproduced the manifest, support audit and fixture in 3.38 seconds against the installed
read-only catalog. The fixture adds ten types and 34 source records.

The solution built with zero warnings or errors. All **200 affected .NET cases passed in 132.29 seconds**.
The filter matched `MissionReinforcementTests`, `MissionHealthWaveTests`, `MissionSpawnRuleTests`,
`MissionSpawnClearanceTests`, `MissionLayoutTests`, `MissionEncounterTests`, `MissionGateTests`, `MissionStructureTests`,
the `MissionContentTests.StopTheThief` method prefix, both exact `MissionContentTests` methods above, and
`MissionContentTests.EveryNewCombatVariantHasWorkingObjectivesCargoAndExactlyOnceTurnIn`. The layout and spawn
clearance tests use the authored anchor bindings when checking each wave. `Format.ps1 -Check` and `git diff --check` passed.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Black Market Hub and Disgruntled Employee — November 29, 2026

*The Black Market Hub* records 1236 and 1579 share level-three dungeon 325. Gate 673100 leads from lobby
15374 to pocket 15376. Gate 673162 opens into pocket 15375 after all ten mercenary ships in the first combat
pocket are destroyed. The four missile batteries and the final pocket's escorts are optional. The reports identify
the Docked Bestower, pinned object 673146 (Stationary Bestower, type 17626), as the objective. Destroying it puts
ten Small Sealed Cargo Containers (type 16044, 100 m³ total) in the mission-owned recovery container. The nearby
Caldari Starbase Control Tower is independently destructible. Eden uses its usual aggression and wreck rules for
incidental combat. The reports describe battery-specific aggro and missile drops with details that remain unverified.
[UniWiki revision 205335](https://wiki.eveuniversity.org/The_Black_Market_Hub) ·
[EVE-Survival report](https://eve-survival.org/wikka.php?wakka=BlackMarketHub3)

*The Disgruntled Employee* records 921 and 2211 share level-one dungeon 229. Gate 96987 leads from lobby
4465 to room 4464. The Ex-Employee (type 11594) is the required target. Two optional Rogue Drones use their own
faction. Eden selects the recorded Infester Alvi and Belphegor Apis pair. Their pinned anchor is 15.54 km from the
combat-room entry, while The Ex-Employee's anchor is 36.78 km away and has a 1 km acquisition range. Destroying
The Ex-Employee is enough to satisfy the encounter objective.
[UniWiki revision 209817](https://wiki.eveuniversity.org/The_Disgruntled_Employee) ·
[EVE-Survival player report](https://eve-survival.org/wikka.php?show_comments=1&wakka=DisgruntledEmployee1)

The pinned `killMission` payload matches in full within each pair. The exporter binds each reviewed encounter to
both records and retains their own native briefing IDs. The provisional EVE.js level-one pack suggests a full clear
for The Disgruntled Employee. Both player reports identify the named frigate as the sole completion target. The
provisional level-three pack assigns Black Market Hub's cargo to a Mercenary Commander. Both published
walkthroughs recover it from the Docked Bestower.
[EVE.js pack revisions](#mission-layout-corrections--november-9-2026)

### Automated validation

`Test-Feature.ps1` matched five cases using exact filters in `Eden.Protocol.Tests.Agents.MissionContentTests`.
The feature build took 13.54 seconds with zero warnings or errors. All five cases passed in 13.43 seconds.

- `BlackMarketHubReleasesItsCargoAfterDestroyingTheBestower`
- `DisgruntledEmployeeRequiresItsNamedTargetBehindTheGateAcrossCheckpoint`
- `ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters`

The cases check locked gate access, optional enemies, rollback, recovery through a checkpoint, and exactly-once
turn-in. The mission, catalog and formatting Python policies passed 22, 8 and 9 cases. Both exporters reproduced the
manifest, support audit and fixture in 3.34 seconds against the installed read-only catalog. The fixture adds 13 types
and 61 source records.

The solution build took 13.78 seconds with zero warnings or errors. All **211 affected .NET cases passed in
142.87 seconds**. The filter matched classes `MissionGateTests`, `MissionGateAccessTests`, `MissionLayoutTests`,
`MissionStructureTests`, `MissionRetrievalTests` and `MissionEncounterTests`, the three exact methods above and
`MissionContentTests.EveryNewCombatVariantHasWorkingObjectivesCargoAndExactlyOnceTurnIn`. The shared cargo
test locates the recovery container from the mission site so it also covers the Bestower as the second destructible
structure. `Format.ps1 -Check` and `git diff --check` passed.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## War Situation — November 29, 2026

The two level-four Minmatar Security stages are 1384 → 1388. The pinned `BasicKillMission` rows name
Amarr dungeons 401 and 404, with seven-day deadlines and no cargo hand-in. The station agent offers the
next stage after successful turn-in. The historical *War Situation* courier records received a separate name
in Incarna and have their own [Tidings of Conflict progression](#tidings-of-conflict--november-29-2026).
[Incarna patch notes](https://www.eveonline.com/news/view/patch-notes-for-incarna-1-1) ·
[EVE-Survival encounter report](https://eve-survival.org/?wakka=WarSituation4am)

Part one lands at acceleration gate 748600, which is also the pinned dungeon entry object. Eden keeps an
entry object visible when it also serves as a gate. That gate leads from room 16956 to 16957. Destroy the eight
Amarr defenders and the Amarr Lookout (object 748605, type 16751). Both requirements apply regardless of kill order.
[Part-one UniWiki report](https://wiki.eveuniversity.org/War_Situation_%281_of_2%29) ·
[Earlier player report](https://eveinfo.com/missions/279/war-situation---part-3)

Part two enters room 16958 and uses gate 748607 to reach room 16959. The nine defenders there lock gate
748610 until cleared. In room 16960, destroy all thirteen ships including General 'Buck' Turgidson (type 20373),
and the General's Quarters. The pinned name 187689 binds to object 748625 among several Occupied Amarr Bunker
objects of the same type. Eden uses the EVE-Survival counts and the earlier player report's Gamma I and II support
frigates. UniWiki lists two Mallers in the first combat pocket, while the selected accounts report three.
[Part-two UniWiki report](https://wiki.eveuniversity.org/War_Situation_%282_of_2%29) ·
[Earlier player roster](https://eveinfo.com/missions/280/war-situation-part-4-finale)

Eden gives the General one `'Buck' Turgidson's Insignia` (type 20374) through the ordinary wreck inventory.
Two player loss records corroborate the named item and quantity. The fixed chance is Eden's policy, since those
records give no drop rate. Other reports pool naval tags, modules, and varying implants, so they provide no
fixed mission-specific bindings for those drops. EVE.js level-four security pack 1.1.9 uses the same native dungeons
as provisional encounters. Its first stage checks the lookout alone, and its second stage checks the ships alone.
Eden applies the combined objectives documented in the player reports.
[August player loss record](https://eve-kill.com/kill/138048008) ·
[September player loss record](https://eve-kill.com/kill/138172624) ·
[EVE.js pack revision](#mission-layout-corrections--november-9-2026)

**Automated validation**

- The exact `WarSituationRequiresBothStructuresAndGuardClearsAcrossCheckpoint` and
  `ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters` filters passed all three cases
  (9.57 s build, 10.18 s tests). They verify both destruction orders, the gate at warp-in, the locked inner
  gate, checkpoint reload, the General's wreck, and the two stage payouts.
- The broader chain, gates, structures, encounters, layout, tracker, wrecks, and combat matrix filters passed
  252 cases in 169.92 s. The layout audit failed on its stale fixed count of 113. The corrected audit checks every
  loaded combat profile, and the catalog aggregate checks the expected count of 118. The exact rerun of the audit,
  chain, and catalog methods passed all four cases in 10.53 s. The final solution built in 0.88 s with zero warnings
  or errors.
- The catalog, formatting policy, and mission content Python suites passed 8, 9, and 22 checks. The manifest,
  audit, and test fixture reproduced byte for byte in 5.54 s. The manifest SHA-256 is
  `0d46545932875f151e1f9f942534792d4c48542450f240d2a053f6fb4b8d8362`. `Format.ps1 -Check`, documentation
  anchors, and `git diff --check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Verify part one's acceleration gate appears at warp-in, and that part two's inner gate opens when its
  last guard is destroyed.

## Tidings of Conflict — November 29, 2026

Level-four Minmatar Distribution agents can offer *Tidings of Conflict*. Part one (1382) places one unit of
stackable Reports (type 3814, 0.1 m³) in the pilot's personal pickup hangar on acceptance. The pilot delivers
it to the issuing station. Turn-in consumes the Reports, settles the stage reward, and opens part two (1383)
with the same agent. That stage creates a new singleton Reports item at the issuing station for outbound
delivery. Each stage uses the pinned seven-day deadline.

The historical EVE Info listing marks the first part as a reverse courier and the second as an ordinary courier.
The pinned second briefing (127962) refers to the reports delivered to the issuer and asks the pilot to take
the information to a nearby agent. CCP's Incarna notes identify this courier series by its earlier *War Situation*
name. UniWiki revision 231079 identifies it as level four and records a same-system destination for part two.
The pinned catalog retains the separate *War Situation* combat records 1384 and 1388.
[First historical report](https://eveinfo.com/missions/277/war-situation---part-1) ·
[Second historical report](https://eveinfo.com/missions/278/war-situation---part-2) ·
[Incarna patch notes](https://www.eveonline.com/news/view/patch-notes-for-incarna-1-1) ·
[Level-four courier report](https://wiki.eveuniversity.org/Making_Money_with_Hauling_-_Level_4_Cargo_Missions)

The pinned mission rows specify cargo, faction, and message IDs. No named endpoint is exposed for either new
route. Eden uses its ordinary nearby-station selection to choose the inbound pickup and outbound destination.
The offered inbound pickup is saved on `WorldMission` and reused in the briefing keywords, transport objectives,
journal bookmarks, and cargo delivery. The additive nullable column leaves legacy outbound rows using their
established pickup lookup. Both catalog rows omit a next-mission message. The existing chain engine opens the
second offer after the first stage's default completion dialogue and uses message 127963 for the last turn-in.
EVE.js `missionAuthority/data.json` corroborates the IDs, item forms, and deadline (SHA-256
`245b39ba32992c280e3d486211b29a6622b078276ffa0324328b396375c6f4f3`).

**Automated validation**

- The exact `TidingsOfConflictKeepsItsInboundRouteAndAdvancesToTheOutboundOfferAfterCheckpoint`,
  `ExistingCourierOfferKeepsIssuerPickupAfterRouteSchemaUpgrade`, and
  `ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters` filters passed all four cases
  (13.30 s build, 10.19 s tests). They cover both checkpoint phases, native route descriptors, station
  checks, both cargo forms, one continuation and payout per stage, and the nullable pickup migration.
- The `MissionChainTests`, `MissionProtocolTests`, `MissionPersistenceTests`, `MissionSingletonTests`,
  `EpicArcCourierTests`, `MissionTrackerTests`, `MissionDeadlineTests`, and the standalone delivery, supplier
  restriction, and catalog aggregate filters passed all 437 cases in 283.84 s. The solution built in 1.16 s
  with zero warnings or errors.
- The catalog, formatting policy, and mission content Python suites passed 8, 9, and 21 checks. The manifest,
  audit, and test fixture reproduced byte for byte in 5.08 s. The manifest SHA-256 is
  `53c44b268dda3fe2f113b48273c98afe3d20e37eacf5e4e1b3c491ad8f95a6cf`. `Format.ps1 -Check`, the added
  documentation anchors, and `git diff --check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Accept part one from a level-four Minmatar Distribution agent. Check that the journal's pickup leads to
  the Reports and that part two appears after delivery back to the issuing agent.

## Like Drones to a Cloud — November 29, 2026

All four level-four mining records require 425 units of Chartreuse Cytoserocin (type 28630) and the clearance
of their required Rogue Drone waves. Build 3662168 binds 4861 and its pirate-agent variant 15603 to dungeon 2475,
room 19552, and records 4860 and 4868 to dungeon 2476, room 19553. Both are ungated pockets with one gas cloud
and the same five ordered trigger groups. Each keeps its native warp-in, cloud position, bunker, and spawn anchor.
The pirate copy uses 4861's existing rotation slot. The catalog supplies no separate supplier restriction for
the two records on dungeon 2476.
[CCP Incarna availability notes](https://www.eveonline.com/news/view/patch-notes-for-incarna-1-1)

Player reports describe five-minute intervals, changing drone compositions, and an optional fifth wave. The
2009-08-23 EVE-Survival run supplies the wave counts of 3, 2, 2, 3, and 2. Eden uses those counts and the reported
hull alternatives, with the first wave due five minutes after arrival. The first offset is inferred from the reported
spacing. The first four waves must spawn and be cleared. The fifth is optional and has its own 25-minute deadline.
The pinned trigger rows supply group IDs and positions. The EVE.js `evejs-mining-missions-1.0.0.json` pack uses a
provisional on-load group for these pockets (SHA-256 `07d6818d37d78fb6ddcb5c77b1746d3aebe5a11ef742774b0eb4db609a176dba`).
[UniWiki report, revision 212301](https://wiki.eveuniversity.org/Like_Drones_to_a_Cloud) ·
[EVE-Survival player observations](https://eve-survival.org/?show_comments=3&wakka=LikeDronestoaCloud4)

CCP's Trinity 1.1 notes record an early-completion fix. Eden checks deposit depletion and required NPC clearance in the
resident action regardless of which happens first. The tracker uses its existing destroy-all objective while the pilot
has the gas and still needs to clear enemies. Turn-in consumes the gas and closes the mission, retiring its NPCs and
removing outstanding timers. The timer's saved due time survives departure and checkpoints.
[CCP Trinity 1.1 notes](https://www.eveonline.com/news/view/patch-notes-for-trinity-1.1-boost-patch-1)

**Automated validation**

- The exact `LikeDronesToACloudRequiresAllMandatoryWavesAndGasAcrossCheckpoint` and
  `ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters` filters passed all five cases
  (13.60 s build, 12.64 s tests). The resident flow verifies due ticks, reopen, both completion orders, tracker
  objectives, live and pending optional waves, and a single cargo hand-in. The test scoop has an increased yield.
- The `MiningMissionTests`, `GasMiningTests`, `MissionReinforcementTests`, `MissionTrackerTests`,
  `MissionProtocolTests`, `MissionPersistenceTests`, `MissionDeadlineTests`, `MissionStructureTests`,
  `CareerMissionTests`, and catalog aggregate filters passed all 173 cases in 99.74 s. The solution built in
  0.96 s with zero warnings or errors.
- The catalog, formatting policy, and mission content Python suites passed 8, 9, and 21 checks. The manifest,
  audit, and test fixture reproduced byte for byte in 3.24 s. The manifest SHA-256 is
  `d1131869498d70e3de1373753f22a34809a0100b88ea10b98918f5737a521bb5`. `Format.ps1 -Check`, the added
  documentation anchors, and `git diff --check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- In a level-four offer, harvest the gas before clearing the last required drones. Check that Opportunities
  shows the combat objective and then the return to agent objective.

## Pirate-agent mining variants — November 29, 2026

CCP's Incarna notes describe four existing mining missions made available across pirate factions. Build 3662168
has four consecutive records with those names and identical objective payloads to their older counterparts. Eden
offers the three standalone variants through the Mining division of the five classic pirate factions. The catalog
leaves supplier faction implicit for these records. The five-faction mapping is Eden's interpretation of the patch notes.
[CCP's Incarna patch notes](https://www.eveonline.com/news/view/patch-notes-for-incarna-1-1)

| Pirate record | Earlier record | Level | Dungeon / room | Objective | Deposits |
| --- | --- | --- | --- | --- | --- |
| 15600, Oh, the Augumene! | 4813 | 1 | 2453 / 19524 | 3,600 Augumene (28618) | 1 |
| 15601, Mercium Belt | 4811 | 2 | 2460 / 19534 | 10,000 Mercium (28619) | 1 |
| 15602, I Don't Ask | 4803 | 2 | 2461 / 19535 | 18,000 Banidine (28617) | 10 |

Each variant uses its own catalog dialogue and explicit seven-day deadline. For pirate agents, the variant occupies
the corresponding earlier record's slot in the offer rotation. Earlier offers and acceptances keep their saved mission
IDs. All three variants reuse the resident private-pocket, harvesting, and turn-in flow. The exporter verifies that
each pair has the same title, full objective, and reward fields and that the pocket's deposit stock matches the hand-in.
[CCP March 2016 mining fix](https://www.eveonline.com/news/view/patch-notes-for-march-2016-release) ·
[Mercium Belt report](https://wiki.eveuniversity.org/Mercium_Belt)

EVE.js `evejs-mining-missions-1.0.0.json`, based on client build 3475087, agrees on the three pockets and quantities
(SHA-256 `07d6818d37d78fb6ddcb5c77b1746d3aebe5a11ef742774b0eb4db609a176dba`). The fourth pair, *Like Drones to a Cloud*
(15603 and 4861), requires scripted drone waves. The pinned pocket has five trigger entities but the timing and roster
needed separate verification. [EVE-Survival encounter report](https://eve-survival.org/?wakka=LikeDronestoaCloud4) ·
[Later encounter implementation](#like-drones-to-a-cloud--november-29-2026)

**Automated validation**

- The exact `NativeMiningVariantsOfferHarvestAndTurnInAtTheirPinnedLevels` and
  `ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters` filters passed all four cases
  (8.49 s build, 11.14 s tests). The resident cases cover pirate and empire offer selection, the acceptance
  deadline, harvesting the full deposit stock, and one-time cargo consumption and LP settlement. The fixture
  extends the test laser's range and yield and the ship's hold to cover the deposits in one trip.
- The `MiningMissionTests`, `MissionCatalogLookupTests`, `MissionDeadlineTests`, `MissionProtocolTests`,
  `MissionPersistenceTests`, `MissionTrackerTests`, and the exact supplier restriction and catalog aggregate
  filters passed all 131 cases in 72.74 s. The solution built in 0.94 s with zero warnings or errors.
- The catalog, formatting policy, and mission content Python suites passed 8, 9, and 20 checks. The manifest,
  audit, and mission fixture reproduced byte for byte in 6.43 s. The manifest SHA-256 is
  `e3194bd70a3b10160ea6101ee0edde94ae88e1e358a0ed558bbb056a6cd79112`. `Format.ps1 -Check`, the added
  documentation anchors, and `git diff --check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Request a level-two Mining offer from an eligible Angel Cartel agent and check the seven-day deadline and
  mining objective in Opportunities.

## Stop the Thief — November 29, 2026

Levels two through four are single-pocket, ungated security encounters. Dungeons 205, 206, and 1970
bind mission IDs 913, 914, and 915 to the pinned rooms and use the native objective of one unit of Reports
(type 3814). The level-two pocket uses the recorded group of five Mercenary Fighters and six Mercenary Elite
Fighters. The level-three pocket has five Mercenary Commanders. Both require The Thief (type 11593).
The level-two pinned NPC anchor is 25 km from the warp-in. The older player report describes a group within 10 km.
[Level-two EVE-Survival report](https://eve-survival.org/missions/stopthief2.html) ·
[Level-two UniWiki report](https://wiki.eveuniversity.org/Stop_the_Thief_%28Level_2%29) ·
[Level-three UniWiki report](https://wiki.eveuniversity.org/index.php?title=Stop_the_Thief_(Level_3)&oldid=197207)

At level four, the opening Mercenary Overlord spawns six optional Grunts, four optional Wingmen, two optional
Goons, and Shadow when destroyed. Shadow and the Goons share the Overlord hull type (12464). The level-four
dungeon's reinforcement anchor 589934 carries localization IDs 118114–118117 for their displayed names and the
escort names. The Reports belong to Shadow's spawn group alone. The other initial guards and reinforcements are optional.
[Level-four UniWiki report](https://wiki.eveuniversity.org/Stop_the_Thief_%28Level_4%29) ·
[Level-four EVE-Survival report](https://eve-survival.org/?wakka=StoptheThief4) ·
[Player blitz report](https://forums.eveonline.com/t/summary-of-blitzable-lv4-missions/277034)

The pinned `client/dungeons` and `client/missions` datasets have SHA-256 digests `d0f9de6837f335593633254273eb17ab30c321ce4a81f5f92dc041759f309307`
and `74f45cc5b752364add1071e756a73a0d5c0508aec3342f1fffa3b219b8d3eaa3`. EVE.js security packs 1.1.9 map the same three
templates to those dungeons and provisionally attach cargo drops to generic kill triggers. Eden follows the reported
target and direct cargo award in each pocket. Cargo goes to the mission owner's active ship within grid visibility
range and with room for the Reports. If it cannot be delivered there, the target's wreck holds the item. The inventory
notification is queued after commit. Optional scenery loot and Veldspar mining are outside this combat milestone.
[EVE.js pack revisions](#mission-layout-corrections--november-9-2026)

**Automated validation**

- The exact `LowerLevelStopTheThiefAwardsReportsForTheNamedTargetAndTurnsInOnce`,
  `LevelFourStopTheThiefOpensReinforcementsOnceAndAwardsReportsOnlyForShadow`, and
  `StopTheThiefWithFullCargoRecoversReportsFromTheNamedTargetWreck` filters passed all four cases.
  The feature build took 10.29 s and the tests took 11.83 s. The cases cover rollback, inventory updates,
  full-hold recovery, checkpoint reload, and one-time turn-in.
- The `MissionContentTests`, `MissionEncounterTests`, `MissionHealthWaveTests`, `MissionTrackerTests`,
  `MissionStructureTests`, `CareerMissionTests`, `EpicArcProgressionTests`, `EpicArcPirateDeclineTests`, and
  `WreckTests` filters passed all 552 cases in 388.65 s. The solution built in 0.91 s with zero warnings or errors.
- The catalog, formatting policy, and mission content Python suites passed 8, 9, and 19 checks. The manifest,
  audit, and mission fixture reproduced byte for byte in 3.11 s. The manifest SHA-256 is
  `30ce7f72e7ec512227bf934bae03286b307f9accc0e8a8afde0ae6f1f363f304`. `Format.ps1 -Check`, the added
  documentation anchors, and `git diff --check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- In level four, destroy the opening Overlord and check the four reinforcement names in the overview. Destroy
  Shadow while the escorts are alive and check the inventory update and objective tracker.

## Remote Epic Arc entry offers — November 29, 2026

Pilots can request an Epic Arc's entry offer from an eligible starting contact before travelling. Entry
standing, branch availability, and replay timing are checked when issuing the offer. A completed run's
replay prompt can also be answered remotely. Repeated requests return the same open offer. Acceptance
still follows the stage's own permissions. When a stage requires a visit, its ordinary **Accept** action
answers with a visit instruction and keeps the offer open. Visit the station or approach the space contact
to accept that offer. The receiver of a Talk to Agent referral still handles its own hand-in.

The archived *Smash and Grab* walkthrough describes a starter conversation showing the offer before an
attempt to accept asks the pilot to visit. Its *Angel Sound* capture shows the replay prompt in the same
conversation flow. CCP's Dominion devblog describes remote acceptance and turn-in as stage permissions.
Eden uses the 15 entry points in the nine admitted pinned graphs for the remote request rule. The direct
archived examples cover the pirate arcs, and talk-to-agent entries in the empire arcs corroborate remote
offer delivery. The two newer training arcs use the same entry rule.
[Archived walkthrough, pages 4–5](https://eve-files.com/media/1109/guristasepicarcguide.pdf#page=4) ·
[CCP Dominion devblog](https://www.eveonline.com/news/view/content-buckshot-imprecise-accuracy) ·
[EVE University A Beacon Beckons](https://wiki.eveuniversity.org/index.php?title=A_Beacon_Beckons&oldid=228275)

Pinned build 3662168 `UI/Agents/DefaultMessages/MissionCanOnlyAcceptInPresence` (236712) is the visit
instruction. Eden pairs the message ID with the exact offered mission's content ID and leaves the normal
offer actions available. `AcceptRemotely` requires an enabled stage in the resident mission action.
EVE.js build 3396210 `agentMissionRuntime.js` separates offer requests and acceptance in `doAgentAction`
(SHA-256 `f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`).

Syndication's *Impetus* (14831), offered by Roineron Aviviere (3019412), allows remote acceptance. Two player
walkthroughs explicitly describe accepting it remotely. The pinned `client/epicarcs` graph identifies it as
arc 52's entry and points to *The Tolle Scar* (14746) at Gian Parele. The exporter records the acceptance
permission and retains the normal Talk to Agent turn-in at the receiver.
[EVE-Survival Syndication walkthrough](https://eve-survival.org/?wakka=Syndication4p1) ·
[EVE University player walkthrough](https://wiki.eveuniversity.org/User:Jeb_hataska#The_Missions)

**Automated validation**

- The exact `LocalEpicArcEntryCanBeOfferedRemotelyAndMustBeAcceptedInPerson`,
  `CompletedAngelSoundReplayAtAnAlternateStarterConsumesTheOriginalRunOnce`,
  `RightToRuleStartsRemotelyButStillRequiresTheReceivingContact`, and
  `SyndicationEntryUsesTheAuthoredRemoteAcceptancePermission` filters passed all 5 cases (13.08 s build,
  12.58 s tests).
- The `EpicArc`, `MissionProtocolTests`, `MissionChainTests`, `MissionStandingTests`, `MissionDeadlineTests`,
  `MissionPersistenceTests`, and `CareerMissionTests` filters passed all 165 cases in 88.74 s. The solution
  built in 1.55 s with zero warnings or errors.
- The 227-stage manifest regenerated byte for byte with SHA-256
  `4d748df91f763029b086d7af8004019c974b566cfb40e1baa8ebbd59299e5fb7`. The catalog, formatting policy, and
  mission content suites passed all 8, 9, and 19 checks, respectively. `Format.ps1 -Check`, the documentation
  anchors, and `git diff --check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Request *A Demonstration* away from Arsten Takalo. Choose **Accept** and check the visit instruction, then accept at his location.
- Request *Impetus* away from Roineron Aviviere. Use **Accept Remotely** and visit Gian Parele to finish the referral.

## Confirming Epic Arc replays — November 29, 2026

After completing an Epic Arc and waiting its replay interval, talk to an eligible starting contact to begin again.
The conversation asks whether to restart the arc. **No** keeps the previous run in the Epic Journal. **Yes**
offers the starting mission for the contact you chose and begins a fresh Epic Journal run. Rewards and standing
transactions are recorded independently of the Epic Journal. The pinned graphs set the wait to 129,600 minutes
(90 days) for all nine admitted arcs. This prompt applies to completed runs. Cancelled runs and recoverable
failures follow their existing restart and retry rules.
[CCP Epic Arc support](https://support.eveonline.com/hc/en-us/articles/360009908300-Epic-Arc) ·
[Angel Sound screenshot, page 4](https://eve-files.com/media/1109/guristasepicarcguide.pdf#page=4) ·
[Blood-Stained Stars restart report](https://forums-archive.eveonline.com/topic/50603/)

The Angel Sound screenshot shows the warning in Arajna Ashia's conversation with **Yes** and **No** in the
action strip. Its source PDF has SHA-256 `c79d7805b1b1b305b03596d7a4eb5ef6a6081c286048183e440e10ba8f1c317b`.
Build 3662168 `UI/Agents/DefaultMessages/MissionConfirmArcRestart` (236718) matches the warning and takes
the `player` keyword. The pinned `appConst` and agent `LABEL_BY_BUTTON_TYPE` identify **Yes** as 18 and
**No** as 19. Their retained disassemblies have SHA-256 values
`482d73606712cbfecb47fc8c71242808fbe5dfe590ba7ce5750cc1b4e822adfa` and
`7ced827d8acc988271d3ca00b5c2016299efd234de1d08f24abfd4e831175322`.

`OldMissionController.update_mission` follows the initial Request action and needs a mission content ID
to render the response. The Request reply pairs 236718 with the chosen entry content ID and returns the
two choices as standard `(actionToken, buttonType)` pairs. A starting contact with no saved copy of that
entry supplies the `player` keyword while the completed replay is eligible. Yes revalidates the saved
completion, deadline, access, location, and entry assignment in the resident transaction before the
offer is created. That offer becomes the new Epic Journal boundary. A second confirmation against the
same completed run fails, including from another starting contact for that arc.

The pinned `client/epicarcs` dataset has SHA-256
`c6bc2c80c330c8cce00ded046e051da1a1ba00db608a07ecebe34dd5ee6d985b`.
EVE.js build 3396210 `missionRuntimeState.js` independently records the completion cooldown
(SHA-256 `832356bec80a8ab79fc1bc9e4a7be115e464ea18f101f471ae6a9001f77822be`). The pinned
labels and historical narrative-arc captures inform Eden's shared completed-run prompt, including the two
newer training arcs.

**Automated validation**

- The exact `BranchSettlementSurvivesCheckpointAndReplaysOnlyAfterNinetyDays` and
  `CompletedAngelSoundReplayAtAnAlternateStarterConsumesTheOriginalRunOnce` filters passed both cases
  (13.15 s build, 10.28 s tests). They cover the deadline boundary, the two conversation choices,
  keywords at an alternate starting agent, standing history, saved rows, and duplicate confirmations.
- The `EpicArc`, `MissionProtocolTests`, `MissionChainTests`, `MissionStandingTests`,
  `MissionDeadlineTests`, and `CareerMissionTests` filters passed all 148 cases in 71.52 s.
- The solution built in 1.28 s with zero warnings and errors. The catalog setup and formatting policy suites
  passed all 8 and 9 checks, respectively. `Format.ps1 -Check`, the documentation anchors, and `git diff --check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Open a completed arc at its starter after the cooldown. Choose **No** and inspect the old Epic Journal run.
- Reopen the conversation, choose **Yes**, and verify the new entry offer and the fresh Epic Journal run.

## Authored mission dialogue — November 29, 2026

Agent conversations use the mission's authored offer, acceptance, in-progress, completion, decline, and quit
lines where the pinned catalog supplies them. A completion that creates a continuation can use the completed
stage's `completed.nextmission` line. Reopening the conversation shows the new offer. Accepting an Epic Arc
branch in the choice turn-in shows the accepted branch's dialogue immediately. An active offer or mission can
fall back to its briefing. Generic terminal replies use the pinned default completion, decline, quit, or failure
message. CCP's Apocrypha notes describe post-mission agent dialogue and separate completed mission journal text.
[CCP Apocrypha patch notes](https://www.eveonline.com/news/view/patchnotes-for-apocrypha-1.0.2-1) ·
[EVE University mission types](https://wiki.eveuniversity.org/Mission#Mission_types)

The audited build-3662168 `client/missions` dataset has SHA-256
`74f45cc5b752364add1071e756a73a0d5c0508aec3342f1fffa3b219b8d3eaa3`. Among the 945 admitted definitions,
466 supply `messages.mission.offered.agentsays`, 407 supply `accepted`, 428 supply `completed`,
198 supply `completed.nextmission`, 291 supply `declined`, and 297 supply `quitted` under the same path.
Another 55 supply `messages.root.missioninprogress.agentsays`. These counts overlap. The native fallback IDs
are `MissionCompleted` 635087, `OfferDeclined` 236693, `MissionQuitted1` 236800, and `MissionFailed` 236695.

The pinned `OldMissionController.update_mission` reads `((message, actions), lastActionInfo)`. Its
`Agents.ProcessMessage` resolves a message pair of numeric localization ID and mission content ID by priming
the corresponding agent and mission keywords. `GetMissionKeywords` looks up the selected pilot's latest saved
instance of the requested content from that issuing agent, so a completed part remains localizable after a
continuation replaces it. Transport keywords expose the pickup station and system as `objectiveLocationID`
and `objectiveLocationSystemID`. The destination keeps its own keys. This covers the pinned `Evacuation`
offers (15312 and 15326), which use the pickup system in the authored line.

EVE.js build 3396210 `agentMissionRuntime.js` provides the offer and accepted conversation key selection and
transport keyword reference (SHA-256 `f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`).
Eden gives the acceptance line priority in the immediate Accept reply and the in-progress line priority when
reopening. It prefers `completed.nextmission` when a continuation exists. These priorities follow the pinned
field names and their text. The retained build-3662168 `Agents` disassembly has SHA-256
`2441c72c6bc5499f2caed4c1080af753dab8d1f6ce18f852fac412c27a3c53fc` and the `OldMissionController` disassembly
has SHA-256 `ca6453c96a1359d62ecceba0bf00a0a278dab684df38726bfc301e4b1514873b`.

**Automated validation**

- The exact `CombatOfferAndAbandonmentUseAuthoredDialogue`,
  `StorylineCourierDialogueDistinguishesAcceptanceReopeningAndCompletion`,
  `NativeCompletionPublishesTheNextOfferAfterCompletionAndRejectsTheOldToken`, and
  `DirectExpiryPreservesTheFailureReplyAndNotifiesOnce` filters passed all 6 cases (6.07 s build, 11.82 s tests).
- The `MissionProtocolTests`, `MissionChainTests`, `MissionDeadlineTests`, `EpicArc`, `MissionStandingTests`,
  `MissionTradeTests`, `ParagonMissionTests`, and `CareerMissionTests` filters passed all 173 cases in 89.77 s.
- The pinned audit verified all 2,142 references for the seven dialogue fields across the 945 admitted definitions.
  The solution built in 3.35 s with zero warnings and errors. The catalog setup and formatting policy suites
  passed all 8 and 9 checks, respectively.
  `Format.ps1 -Check`, the documentation anchors, and `git diff --check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Accept an *Evacuation* offer, reopen the conversation, and verify it uses the current stage's authored line.
- Complete the first part of *Save the Trees* and verify its closing line precedes the next offer.

## Quit confirmation at mission agents — November 29, 2026

Accepted ordinary and storyline missions show **Quit Mission** in the conversation at the issuing agent.
Away from the agent, the action is hidden. A token for the current mission returns the existing conversation. At the agent,
the action asks for confirmation. Only an affirmative Boolean can quit the exact accepted offer. The resident
mission transaction verifies the pilot is still at the issuing agent and settles the quit and its standings
together. The session publishes the resulting mission and standing changes after commit. Internal delivery
retirement uses the shared mission closure path.

Pinned build 3662168 `Agents.YesNo(title, body, agentID, contentID, suppressID)` accepts two localized labels
with keyword dictionaries and returns a Boolean. Eden sends empty dictionaries for both labels, the issuing
agent ID, the offered mission's catalog ID and `AgtQuitMission`. Ordinary offers use the `UI/Agents/StandardMission`
labels `QuitMissionTitle` (235561) and `QuitMissionMessage` (235562). Accepted storyline offers use
`QuitImportantMissionTitle` (235570) and `QuitImportantMissionMessage` (235560). The pinned `CantQuitRemotely`
label (235568) describes the issuer location requirement. The build archive SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

EVE.js build 3396210 shows the ordinary confirmation arguments, suppression preference and location recheck
in `agentMgrService.js` (SHA-256 `34544351a7ad85567ba55a4626aa5db4304cbc10546466b547dbd271b3772c66`).
Eden selects the pinned important labels for storylines and uses the same preference. CCP's Apocrypha notes
also record a message for attempts to quit from space.
[CCP Apocrypha notes](https://www.eveonline.com/news/view/patch-notes-for-apocrypha-1.1-1)

The stock ordinary warning mentions faction standing. Eden applies its existing direct agent and corporation
losses for ordinary offers and its existing faction and derived losses for accepted storylines. EVE.js
`agentMissionRuntime.js` records a separate derived batch for one Gallente ordinary quit
(SHA-256 `f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`). The sample covers that single case.
[CCP standings guidance](https://support.eveonline.com/hc/en-us/articles/203217152-Standings) ·
[EVE University mission standings](https://wiki.eveuniversity.org/Mission#Standing_repercussions)

**Automated validation**

- The exact `AcceptedMissionQuitRequiresConfirmationAtTheIssuingAgent` and
  `AcceptedStorylineFailureSettlesFactionAndFriendlyLossesOnceAcrossCheckpoint` filters passed all 4 cases
  (2.49 s build, 11.41 s tests). They cover the native arguments, both issuer classes for storylines,
  cancellation, departure and stale replies, notification counts, and saved standing history.
- The `MissionStandingTests`, `MissionProtocolTests`, `EpicArc`, `MissionGateTests.RemoteQuit`,
  `MissionDeadlineTests`, and `TypedCallResultTests` filters passed all 135 cases in 68.79 s.
- The solution built in 1.57 s with zero warnings and errors. The catalog setup and formatting policy suites
  passed all 8 and 9 checks, respectively. `Format.ps1 -Check`, the documentation anchors, and `git diff --check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Open an accepted ordinary mission at its agent and choose **No** in the quit dialog. Verify the journal keeps it.
- Check that **Quit Mission** is absent when away, then return to the agent and confirm the quit.

## Repeat Epic Arc entry declines — November 29, 2026

The starting agents for *The Blood-Stained Stars*, *Penumbra*, *Wildfire*, *Right to Rule*, and *Syndication*
can issue the same entry mission again immediately after a decline, subject to normal entry standing checks.
The first decline with that agent is free. Another decline before the four-hour window ends uses Eden's
ordinary direct agent and corporation penalties. At the exact deadline a decline is free and starts a new
window. The standing loss and mission closure commit together without an arc replay cooldown. Pirate and
training arcs use their own decline rules.

CCP's Dominion notes describe the same entry mission being offered again and a standing loss on repeat decline.
CCP's general standing guidance specifies a four-hour interval with the same agent and direct agent and
corporation losses. EVE University describes the countdown in the agent conversation. Eden applies its
[ordinary decline baseline](#standing-settlement) to the five arcs covered by the Dominion notes. The four-hour
interval and loss fractions for these specific arcs are inferred from those general rules and the ordinary
mission observations in EVE.js build 3396210. Its `securityMissionDeclineBaseline.json` contains no decline
sample for these starters. Its SHA-256 is `00a9f29315ea1e9ee855236c0760eb76509f9ac524fcc216f2700c1d33f4f0b1`.
[CCP Dominion patch notes](https://www.eveonline.com/news/view/patch-notes-for-dominion-1) ·
[CCP standings guidance](https://support.eveonline.com/hc/en-us/articles/203217152-Standings) ·
[EVE University mission declines](https://wiki.eveuniversity.org/Mission#Declining_missions)

Pinned build 3662168 `client/epicarcs` supplies the starting missions through the graph roots. Its SHA-256 is
`c6bc2c80c330c8cce00ded046e051da1a1ba00db608a07ecebe34dd5ee6d985b`. The relevant pairs of arc ID and
entry mission ID are 29/14117 (*The Blood-Stained Stars*), 40/14849 (*Penumbra*), 48/14916 (*Right to Rule*),
52/14831 (*Syndication*), and 53/14851 (*Wildfire*). The pinned
`OldMissionController._build_mission_time` in `evemissions/client/missioncontroller.pyj` reads positive
remaining `Decline Time` ticks and renders `UI/Agents/StandardMission/DeclineMessageTimeLeft` (235496).
`AgentDialogueWindow.GetMissionTimeText` also reads the generic `-1` sentinel when a decline is free.

The resident store uses the saved per-pilot, per-agent free-decline timestamp. If an older save predates
tracking for these arcs, its most recent entry decline within four hours supplies the timestamp. Eden records
that timestamp when a new penalized decline closes, so subsequent penalties keep the original deadline.
Prior standings and transaction history are retained.

**Automated validation**

- The exact `ReofferedWildfireEntryDeclinesSettleStandingWithinTheSavedWindow` filter passed both saved-state
  cases (5.52 s build, 9.31 s tests). It covers immediate reoffers, the briefing countdown, standing history
  and notifications, stale action rejection, and the four-hour boundary after reopening the world.
- The `EpicArc`, `MissionStandingTests`, `MissionProtocolTests`, `MissionPersistenceTests`, `MilitiaMissionTests`,
  and `CharacterInteractionHistoryTests` filters passed all 92 cases in 55.72 s.
- The solution built in 1.29 s with zero warnings and errors. The catalog setup and formatting policy suites
  passed all 8 and 9 checks, respectively. `Format.ps1 -Check`, the documentation anchors, and `git diff --check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Decline the Wildfire entry, request it again, and verify the conversation shows a decline countdown.
- Decline the reoffer during the countdown and check the standing history for the issuing agent and corporation.

## Pirate Epic Arc decline and quit — November 29, 2026

Declining an offer or quitting an accepted mission in *Smash and Grab* or *Angel Sound* ends the run.
This includes an unaccepted first offer from any of the starting contacts. All contacts for that arc share
the cooldown. At exactly **129,600 minutes (90 days)** after closure, a starting contact can offer a new run
after the usual access checks. Eden calculates the deadline from the saved mission closure timestamp,
which also applies to previously saved pirate entry declines. Starting offers in other arcs retain their
existing reoffer rules.

The pinned `client/epicarcs` records supply the interval and have no `failMissionID` rewind edges in either
pirate graph. Each graph has four entry stages, including a direct start with the pirate agent who receives
the other three routes. CCP's pirate arc introduction lists all four starting agents per arc.
[CCP Epic Pirates Use Speed Boats](https://www.eveonline.com/news/view/epic-pirates-use-speed-boats)

| Arc | Pinned entry mission IDs and contacts |
| --- | --- |
| Smash and Grab (55) | 15015 Arment Caute, 15017 Yada Vinjivas, 15026 Atma Aulato, 15143 Kori Latamaki |
| Angel Sound (56) | 15030 Arajna Ashia, 15031 Ellar Stin, 15032 Aton Hordner, 15058 Abdiel Verat |

The Dominion content devblog says declining or quitting a pirate arc mission ends the arc and starts the
three-month wait. The general Dominion patch notes say an initial Epic Arc decline can be reoffered and a
repeat decline can cost standing. Later CCP support describes the cooldown for cancelling a mission or
offer during an arc. Eden applies the pirate-specific wording to all offers in those two arcs, including
their entries. This interpretation has no direct retail capture of a pirate first-offer decline.
[CCP Dominion content devblog](https://www.eveonline.com/news/view/content-buckshot-imprecise-accuracy) ·
[CCP Dominion patch notes](https://www.eveonline.com/news/view/patch-notes-for-dominion-1) ·
[CCP Epic Arc support](https://support.eveonline.com/hc/en-us/articles/360009908300-Epic-Arc)

The bound conversation's **Decline** and **Quit Mission** actions and the journal's `RemoveOfferFromJournal`
route send `agents.YesNo(title, body, agentID, contentID, suppressID)`. The title is the localized decline
or quit title. Both actions use `UI/Agents/EpicArcs/QuitMissionTerminateArc` (**235786**), which warns that
the run ends and can restart after three months. The localized title and body are each sent as a label and
keyword dictionary. The call supplies the issuing agent ID, catalog mission ID and `None` for suppression.
The pinned `Agents.YesNo` returns a Boolean. Yes rechecks the exact saved offer and its state before
closing it. No keeps the mission and its progress. The build-3662168 client archive SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

EVE.js build 3396210 also uses `agents.YesNo` for quit in `agentMgrService.js`
(SHA-256 `34544351a7ad85567ba55a4626aa5db4304cbc10546466b547dbd271b3772c66`).
The pinned localization supplies Eden's pirate-specific warning.

**Automated validation**

- Exact method filters `AbandoningPirateArcEntryBlocksAllStartingAgentsUntilExactReplayDeadline` and
  `DecliningWildfireEntryAllowsAnImmediateReoffer` passed all 5 cases (6.05 s build, 12.61 s tests). They cover
  both pirate arcs, every starting agent, conversation and journal confirmation, accepted quit, saved closure,
  stale replies and the exact restart boundary. Wildfire still allows an immediate reoffer at its starting agent.
- The `EpicArc`, `MissionProtocolTests`, `MissionStandingTests`, `MissionGateTests`, `MissionDeadlineTests`
  and `MissionStorylineProgressTests` filters passed all 157 cases in 81.14 s.
- The solution built with zero warnings and errors. The catalog setup and formatting policy suites passed
  all 8 and 9 checks, respectively. `Format.ps1 -Check`, the documentation anchors and `git diff --check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Open a pirate arc entry offer and choose **No** in the decline dialog. Confirm the offer stays in the journal.
- Confirm the decline, then try another starting contact for the same arc and verify it observes the cooldown.

## Storyline progress and completion standings — November 29, 2026

Completing a stage in one of the seven narrative Epic Arcs adds one completion to the same per-pilot,
faction-and-level tally used for ordinary storyline invitations. The stage's issuing agent supplies the faction
and the saved mission supplies the level. Combat, courier, Talk to Agent and branch stages all qualify on
successful settlement. A branch choice credits the interaction stage it completes. The chosen stage earns
its own credit when completed. The owner receives the credit even when sharing the reward with fleetmates.
Credit starts with new settlements. The ORE *Fractured Legacy* and AIR *Visions of Greatness* training arcs
are outside the scope of the cited tally and do not add credit.

At 16 completions, the offer goes to a nearby eligible, unoccupied storyline agent of the same faction. Eden
uses shortest gate distance from the issuing agent's system and agent ID to break ties. A high-security
issuer selects a high-security storyline contact. The counter retains earned completions while all eligible
contacts are busy or unreachable. When an offer can be issued, the mission settlement, credit, offer and native
Agents notification type **73** commit together, consuming 16 completions. The offer retains the completed
missions' level.
[UniWiki Missions, revision 230834](https://wiki.eveuniversity.org/index.php?title=Missions&oldid=230834) ·
[UniWiki Epic arcs, revision 231647](https://wiki.eveuniversity.org/index.php?title=Epic_arcs&oldid=231647) ·
[Native invitation history](#research-and-storyline-invitation-history--november-29-2026)

A fresh-character run records a Sisters of EVE storyline invitation during *The Blood-Stained Stars*. Each pinned
route contains 12 Sisters-issued encounter stages and three courier stages, plus six conversation stages. The
report supports counting conversation stages as part of the arc, although the source omits per-stage counter data.
[Firsthand Blood-Stained Stars run](https://sparkomarcogaming.wordpress.com/2023/08/29/eve-online-the-blood-stained-stars/)

Successful turn-in at a Generic Storyline agent (type **6**) or Storyline agent (type **7**) gives zero personal
standing gain with that agent. The owner receives direct faction standing and applicable derived faction changes.
Corporation standing remains eligible for the same fleet share as other shared rewards. A fixed Event assignment
(type **8**) retains its personal agent standing reward even if marked important. The existing failure and
decline rules govern losses, and prior transactions stay in the pilot's standing history.
[CCP Crucible patch notes](https://www.eveonline.com/news/view/patch-notes-for-crucible-1) ·
[Storyline failure standings](#storyline-failure-standings--november-29-2026)

The pinned `appConst` distinguishes agent types 6, 7 and 8. The `GetStandingGainsForMission` reply omits the
personal gain entry for types 6 and 7. The native `Standing.GetNewAndCurrentStandings` initializes the faction,
corporation and agent values from current standings, applies the supplied deltas, then calculates the skill
bonuses. The absent entry therefore produces zero projected change for the agent. The build-3662168 archive
SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

EVE.js build 3396210 also records storyline progress during settlement, under the issuing faction and level.
Its `missionRuntimeState.js` qualifies Basic and Research agents
(SHA-256 `832356bec80a8ab79fc1bc9e4a7be115e464ea18f101f471ae6a9001f77822be`).
Its `agentMissionRuntime.js` quotes personal agent standing even for important missions
(SHA-256 `f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`).
Eden uses UniWiki's narrative-arc tally and CCP's storyline-agent reward rule.

**Automated validation**

Three exact method filters passed six cases in 14.79 seconds.

- `EpicArcProgressionTests.EpicArcHandoffEarnsTheOwnersStorylineWithoutAdvancingTheFleetmate` checks the owner-only
  threshold, faction and level isolation, native invitation, arc continuation and duplicate reply handling.
- `MissionStandingTests.StorylineDerivedChangesUseTheIncomingRelationshipSizeRatioAndDirectionalCaps` checks both
  storyline agent types, solo and fleet settlements, and standing history across a checkpoint.
- `MissionStandingTests.FixedEventTurnInRetainsPersonalStandingGains` checks that a fixed assignment continues to
  quote and award its Event agent's personal gain.

The focused Epic Arc, standing, storyline, mission protocol, chain, trade, Research, Data Center and militia
mission filter passed 225 cases in 132.42 seconds. The solution build, 8 catalog checks, 9 formatting policy
checks, `Format.ps1 -Check` and documentation links passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Complete fifteen qualifying missions of one faction and level, then turn in a matching narrative Epic Arc stage.
  Check Notification History for the selected storyline agent's invitation.
- Complete a storyline while sharing rewards and check the corporation and faction standing transactions.

## Epic Arc remote actions — November 29, 2026

Open an eligible mission's agent conversation away from the issuing contact to **Accept Remotely** or
**Complete Remotely**. At the issuing station or within interaction range of a space contact, the conversation
uses the ordinary **Accept** and **Complete** labels. Each permission is set independently for the stage.
An eligible starting contact can [issue its entry offer remotely](#remote-epic-arc-entry-offers--november-29-2026)
after the usual standings and replay checks. Right to Rule's *Aiding an Investigator* (14916) can also be
accepted remotely. After accepting it, visit Kandus Sandar to finish the referral.
[UniWiki Right to Rule, revision 211175](https://wiki.eveuniversity.org/index.php?title=Right_to_Rule&oldid=211175) ·
[UniWiki Aiding an Investigator, revision 223072](https://wiki.eveuniversity.org/index.php?title=Aiding_an_Investigator&oldid=223072)

Remote completion still checks that the objective is complete. Required deposits occur at their mission site.
An item required at settlement must be in eligible pilot-owned cargo or at the applicable station where the pilot
is docked. A distant hangar cannot supply it. Station couriers finish at the delivery station, and Talk to Agent
referrals finish at the receiving contact. A remote turn-in can use the existing fleet reward prompt when the
stage is ready and another recipient qualifies. The server checks the current offer, objective and cargo again
when the pilot confirms.

The pinned build-3662168 `appConst` defines **Accept Remotely** as button kind **5** and **Complete Remotely**
as **7**, with local kinds **3** and **6**. `AgentDialogueWindow` and `OldMissionController` both select the
label from the second element of each action pair and send the first element, the offer-scoped action token,
to `DoAction`. The ten-field `GetMyJournalDetails` mission row supplies `remoteOfferable` and
`remoteCompletable` booleans at zero-based indexes **7** and **8**. `JournalWindow.GetMissionIconDataForAgentTab`
uses them for speech-balloon hints about stage permissions. Objective readiness is checked separately at turn-in.
The client archive SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
[CCP Content Buckshot, agent dialogue and journal cues](https://www.eveonline.com/news/view/content-buckshot-imprecise-accuracy)

CCP describes remote acceptance and completion as per-mission authoring options. The 2,892 pinned
`client/missions` records expose neither permission. EVE.js build 3396210 reads an
explicit completion flag and derives acceptance when its flag is absent, generally excluding conversation
objectives and missions that supply an initial gift or transport cargo. Eden records each permission explicitly
from the walkthroughs in the [Epic Arc exporter](../../tools/Export-EpicArcMissions.py). The EVE.js reference is
`agentMissionRuntime.js` (SHA-256 `f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`).
[CCP Apocrypha mission design notes](https://www.eveonline.com/news/view/...should-you-choose-to-accept-it)

| Arc | Remote accept | Remote complete | Distinct stages | Representative actions and UniWiki revisions |
| --- | ---: | ---: | ---: | --- |
| The Blood-Stained Stars | 7 | 8 | 14 | Complete *A Beacon Beckons* (14117), then accept *Agent Inquiry* (14118). Complete *A Matter of Decorum* (14399) after delivering the doll. [A Beacon Beckons 228275](https://wiki.eveuniversity.org/index.php?title=A_Beacon_Beckons&oldid=228275) · [A Breach of Trust 206211](https://wiki.eveuniversity.org/index.php?title=The_Blood-Stained_Stars/Chapter_6_-_A_Breach_of_Trust&oldid=206211) |
| Penumbra | 3 | 6 | 8 | Accept *Their Loss, Our Profit* (14492). Complete *Two Steps Into Hell* (14552) or *Playing It Safer* (14553) after depositing the formula sheet. [Proof of Intent 231664](https://wiki.eveuniversity.org/index.php?title=Penumbra/Chapter_1_-_Proof_of_Intent&oldid=231664) |
| Right to Rule | 7 | 5 | 10 | Accept *Aiding an Investigator* (14916). Accept and complete *Raging Sansha* (14627) and *Razing the Outpost* (14648). [Interference 208175](https://wiki.eveuniversity.org/index.php?title=Right_to_Rule/Chapter_1:_Interference&oldid=208175) · [Spiderweb Politics 231003](https://wiki.eveuniversity.org/index.php?title=Right_to_Rule/Chapter_2:_Spiderweb_Politics&oldid=231003) · [The Old Guard 206556](https://wiki.eveuniversity.org/index.php?title=Right_to_Rule/Chapter_3:_The_Old_Guard&oldid=206556) |
| Syndication | 4 | 4 | 6 | Accept *Impetus* (14831) and *A Different Kind of Director* (14821). Complete *The Tolle Scar* (14746) and *Intaki Chase* (14895). [Remote entry](https://eve-survival.org/?wakka=Syndication4p1) · [Impetus 206461](https://wiki.eveuniversity.org/index.php?title=Syndication/Chapter_1_-_Impetus&oldid=206461) · [Eagle Grip 206477](https://wiki.eveuniversity.org/index.php?title=Syndication/Chapter_2_-_Eagle_Grip&oldid=206477) |
| Wildfire | 5 | 6 | 8 | Accept *My Little Eye* (14932). Accept *Glowing Embers* (14854) and complete it after placing the Khumaak in the storage facility. [The Passage 206412](https://wiki.eveuniversity.org/index.php?title=Wildfire/Chapter_1_-_The_Passage&oldid=206412) · [Revelation 206428](https://wiki.eveuniversity.org/index.php?title=Wildfire/Chapter_3_-_Revelation&oldid=206428) |
| Smash and Grab | 3 | 3 | 6 | Complete *Miscommunication* (15055), then accept *Fuel Gauge* (15056). The Irichi route allows remote *Dread Pirates* (15061) completion and *Rabbit Hole* (15065) acceptance. [For Fun and Profit 206689](https://wiki.eveuniversity.org/index.php?title=Smash_and_Grab/Chapter_2:_For_Fun_and_Profit&oldid=206689) · [Irichi Path 206696](https://wiki.eveuniversity.org/index.php?title=Smash_and_Grab/Chapter_3:_Internal_Security_%28Irichi_Path%29&oldid=206696) · [Kori Path 206702](https://wiki.eveuniversity.org/index.php?title=Smash_and_Grab/Chapter_3:_Internal_Security_%28Kori_Path%29&oldid=206702) |
| Angel Sound | 7 | 7 | 10 | Accept and complete *Ride to the Rescue* (15035) or *Clear the Way* (15036). Complete *Situation Normal* (15046), then accept *Breaking the Lock* (15047). [Heaven 206610](https://wiki.eveuniversity.org/index.php?title=Angel_Sound/Chapter_2_-_Heaven&oldid=206610) · [Utopia 206617](https://wiki.eveuniversity.org/index.php?title=Angel_Sound/Chapter_2_-_Utopia&oldid=206617) · [Paradise 206624](https://wiki.eveuniversity.org/index.php?title=Angel_Sound/Chapter_3_-_Paradise&oldid=206624) |
| **Total** | **36** | **39** | **62** | 13 stages allow both actions. |

*Written by the Victors* (14853) accepts a remote turn-in with the retained objective item aboard. *Making an
Arrest* (14861) and *Rabbit Trap* (15040) allow remote acceptance and require an in-person turn-in.
[Written by the Victors 232910](https://wiki.eveuniversity.org/index.php?oldid=232910) ·
[Making an Arrest 231021](https://wiki.eveuniversity.org/index.php?oldid=231021) ·
[Rabbit Trap 229786](https://wiki.eveuniversity.org/index.php?oldid=229786)

**Automated validation**

The four exact method filters passed in 10.94 seconds.

- `EpicArcRemoteStartTests.RightToRuleStartsRemotelyButStillRequiresTheReceivingContact` covers the standings
  gate, remote request and acceptance, and physical referral completion.
- `EpicArcProgressionTests.RemoteEpicCombatUsesNativeActionsAndRevalidatesFleetTurnIn` checks both journal flags,
  local and remote action pairs, forged and stale replies, and one shared settlement.
- `EpicArcProgressionTests.RemoteEpicRetrievalRequiresLocalCargoAndPreservesTheItem` checks the remote custody
  boundary and retains the original cargo on completion.
- `EpicArcProgressionTests.OrdinaryCourierRejectsRemoteTokensWithTheObjectiveReady` checks a local delivery with
  its objective cargo ready.

The Epic Arc, mission protocol, tracker, chain, persistence, standings, Research, Data Center and militia
mission filter passed 215 cases in 144.16 seconds. The solution build, 19 mission content checks, 8 catalog
checks, 9 formatting policy checks, `Format.ps1 -Check` and documentation links passed. The 227-stage manifest
regenerated byte for byte from the pinned catalog.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Contact Karde Romu remotely with the required standing and accept *Aiding an Investigator*. Finish the referral in person at Kandus Sandar.
- Deliver the formula sheet for *Two Steps Into Hell* and finish the mission remotely after the deposit.

## Epic Arc branch acceptance — November 29, 2026

Confirming an Agent Interaction choice completes the current stage and accepts the chosen mission at the same
contact. The conversation immediately shows the chosen stage's briefing and actions. The acceptance timestamp,
initial gifts and configured objective setup commit with completion and settlement of the source stage. Eligible
fleet shares settle with that stage, and the chosen mission and its supplies belong to the completing pilot.
Cancel leaves the source stage active. A Talk to Agent referral still creates an offered mission at the receiving
contact.

The build-3662168 mission manifest and the `EpicArcAgentInteractionMission` template in `client/missions`
identify 17 Agent Interaction stages. All 38 `nextMissions` links in `client/epicarcs` stay with the issuing
contact. Nine successor missions specify initial gifts. Both successors to Wildfire's *With Great Power*
(14966) give one Book of St. Arzad (32294).

CCP introduced immediate acceptance in Dominion and identified duplicate initial gifts as a problem with the
earlier two-step flow. UniWiki documents the behavior for *Tracking or Scanning* in The Blood-Stained Stars.
[CCP Content Buckshot, “That's the Way”](https://www.eveonline.com/news/view/content-buckshot-imprecise-accuracy) ·
[UniWiki Tracking or Scanning, revision 228262](https://wiki.eveuniversity.org/index.php?title=Tracking_or_Scanning&oldid=228262)

The pinned `evemissions.client.missioncontroller.OldMissionController.update_mission` reads the content ID from
the action reply and keeps the conversation's agent for briefing and objective lookups. It follows an initial
Request or View action only when opening with `DoAction(None)`. An accepted branch reply supplies the new content
ID and its available actions immediately. The controller reads `AcceptTimestamp` from the briefing and uses
`missionCompleted` to mark the displayed mission complete. The build-3662168 client archive SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

The native `jobboard.client.features.agent_missions.provider.AgentMissionsJobProvider` keys its cards by
agent ID, and its acceptance handler updates a cached card in place. Eden sends the `offered` refresh between
the completion and acceptance notifications so the provider evicts the old card. Its asynchronous refresh
reads the successor's committed accepted state from the journal.

EVE.js build 3396210 also returns the successor immediately in `advanceConversationMission` in
`agentMissionRuntime.js` (SHA-256 `f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`).
Its `buildOfferedConversation` returns the successor as offered. Eden uses the accepted state documented by CCP.
[Fleet rewards for Epic Arc turn-ins](#fleet-rewards-for-epic-arc-turn-ins--november-29-2026)

**Automated validation**

The exact method filters passed five cases in 13.85 seconds.

- `EpicArcProgressionTests.BranchSettlementSurvivesCheckpointAndReplaysOnlyAfterNinetyDays` verifies the accepted
  state, gift and timestamp survive a checkpoint and reject stale selection or duplicate acceptance.
- `EpicArcProgressionTests.FleetBranchPromptSettlesOnlyTheSelectedOffer` checks both keep and share, the successor's
  native reply and briefing, and the ordered refresh and acceptance events.
- `EpicArcProgressionTests.BranchGiftAllocationFailureRollsBackFleetTurnInAndAcceptance` verifies a failed
  initial gift allocation leaves the source mission open and both pilots unpaid.
- `EpicArcCourierTests.HomeInPeaceRoutesToTheDeliveryStationForNewAndExistingOffers` verifies immediate courier
  initialization and one pickup stack across retries.

The Epic Arc, mission protocol, tracker, chain, persistence, bonus, mining, trade, career and research filter
passed 165 cases in 99.09 seconds. The solution build, 19 mission content checks, 8 catalog checks,
9 formatting policy checks, `Format.ps1 -Check` and documentation links passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Select an Epic Arc branch and confirm that its briefing and active objectives appear immediately at the issuing contact.
- Choose a branch with an initial gift and confirm that the inventory receives one copy of the gift.

## Fleet rewards for Epic Arc turn-ins — November 29, 2026

Opening the receiving agent's conversation, requesting a mission, or viewing a mission can turn in a pending Epic Arc
referral. Dock at the receiving agent's station or approach within 2,500 m of their hull in the correct system. Branch
selections turn in at the issuing agent's location. Any of these actions offers **Share with fleet** or **Keep rewards**
when the turn-in is ready and another eligible fleet member is available.

The choice dialog identifies the issuing agent and the content ID of the mission being completed. Cancel leaves the
accepted offer, rewards and continuation pending. A cancelled referral returns no actions because the client automatically
follows a lone Request action when opening a conversation. Confirmation checks the same offer, branch and location again
before settlement. A pilot who moves away while the dialog is open must return to the contact to finish. A referral
produces the destination agent's next conversation after settlement.

The existing fleet settlement applies to eligible Epic Arc agents at stations and in space. It commits the reward
shares and their standing transactions with mission closure and the next offer. Item rewards and arc progress belong
to the completing pilot. Research, Heraldry, Career and militia rewards remain personal.
[Fleet reward rules](fleets.md#shared-mission-rewards-bounties-loot-and-watchlist-damage) ·
[CCP Epic Arc reward rules](https://support.eveonline.com/hc/en-us/articles/360009908300-Epic-Arc)

The build-3662168 mission manifest and `client/missions` identify 51 admitted Talk to Agent stages. Each has one
successor at a different contact in `client/epicarcs`. Using `client/agentsinspace` for space contact locations gives
25 station-to-station stages, 10 station-to-space, 13 space-to-station and three space-to-space. *The Minmatar
Commander* (14454) ends at Kitar Ang's ship. *History in the Making* (14960) links two space contacts in Wildfire.
[UniWiki The Minmatar Commander, revision 212801](https://wiki.eveuniversity.org/index.php?title=The_Minmatar_Commander&oldid=212801) ·
[UniWiki History In The Making](https://wiki.eveuniversity.org/History_In_The_Making)

The pinned `agents.pyj` exposes `DoAction(agentID, actionID)` and
`SingleChoiceBox(title, body, choices, agentID, contentID, suppressID)`. The local client archive SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. The opening action loop in
`agentDialogueWindow.pyj` follows a lone Request or View action. EVE.js build 3396210 recognizes referrals from
open, request and view actions and turns branch choices into settlement requests in `agentMissionRuntime.js`
(SHA-256 `f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`). Its `agentMgrService.js`
(SHA-256 `34544351a7ad85567ba55a4626aa5db4304cbc10546466b547dbd271b3772c66`) rechecks the pilot, issuing agent,
offer and successor before accepting a delayed dialog response.
[CCP Dominion patch notes](https://www.eveonline.com/news/view/patch-notes-for-dominion-1)

**Automated validation**

Exact filters on `EpicArcProgressionTests` selected
`ReferralCompletesOnlyAtTheTargetAgentAndCreatesOneOffer`, `FleetReferralPromptSettlesOnceAtTheReceivingAgent`,
`FleetReferralRequiresInteractionRangeAtTheSpaceContact` and `FleetBranchPromptSettlesOnlyTheSelectedOffer`.
All six cases passed in 15.65 seconds. Simulated conversations used synthetic station and space contacts.
They covered solo settlement, all three referral actions, cancellation, keep and share, delayed replies,
duplicate settlement rejection and continuation creation.

The filter for Epic Arc, mission protocol, trade, bonuses, standings, Research, Data Center, Career and fleet
rules passed 232 cases in 121.06 seconds. The solution build, 8 catalog checks, 9 formatting policy checks,
`Format.ps1 -Check` and documentation links passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Open an Epic Arc referral at its receiving contact while in fleet. Cancel the first prompt, then finish and share the reward.
- Choose a branch at its issuing agent and confirm that the next stage appears after the reward choice.

## Fleet shares of mission agent standing — November 29, 2026

Choosing **Share with fleet** on an ordinary mission or an eligible Epic Arc turn-in divides the agent standing
gain among the completer and the same fleetmates who share the other rewards. Eden divides the accepted quote's
standing fraction, which includes the owner's Social bonus, and applies each fraction to that pilot's prior
standing with the issuing agent. The new standing and its completion history commit with the other rewards.
Active recipients receive the new standing through fleet standing updates. On a storyline turn-in the completer
receives direct and derived faction standing changes, and corporation standing is shareable. Each pilot earns
storyline progress for their own qualifying turn-ins.
[Fleet reward rules](fleets.md#shared-mission-rewards-bounties-loot-and-watchlist-damage) ·
[Storyline progress and completion standings](#storyline-progress-and-completion-standings--november-29-2026)

The build-3662168 Agents localization records identify **Share with fleet** as
`UI/Agents/StandardMission/ShareWithFleetYes` (235503), alongside prompt body 235497 and **Keep rewards** 235505.
The pinned `code.ccp` SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

Local EVE.js build 3396210 divides the agent and corporation standing fractions through
`splitMissionRewardSettlementOptions` in `agentMissionRuntime.js`
(SHA-256 `f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`) and
`shareMissionCompletionDirectChanges` in `standingRuntime.js`
(SHA-256 `dabcd86fdfce48b68c7e9848c0f88edf8cc87963b8aa0b53605f00710f943be5`). Pilots report receiving standing
with both the issuing agent and corporation through normal mission sharing. CCP describes the separate faction
standing rules for Storyline and Epic Arc missions.
[Player mission sharing account](https://forums.eveonline.com/t/building-npc-corporation-standings/61026) ·
[CCP Epic Arc reward rules](https://support.eveonline.com/hc/en-us/articles/360009908300-Epic-Arc)

**Automated validation**

`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionProtocolTests.FleetTurnInSplitsResidentRewardsOnceAndPersistsBothShares`
passed both cases in 10.11 s. They verify that a fleetmate in another system receives an agent standing update exactly
once and that both pilots' transactions survive a checkpoint. The surrounding mission protocol, standing, storyline,
bonus, Epic Arc progression and delivery, research agent and fleet rules filter passed 121 cases in 50.87 s.
The solution build, 8 catalog checks, 9 formatting policy checks, `Format.ps1 -Check` and documentation links passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Complete an ordinary mission with a fleetmate and compare both pilots' standing transactions for the issuing agent.

## Mission gate ship restrictions window — November 29, 2026

Mission rooms now supply the dungeon context used by the stock ship restrictions window. Reconnecting pilots read
their current room through `keeper.GetCurrentDungeonForCharacter`. In flight, the server sends room entry before the
gate appears in the ballpark, updates the tracked room on a pocket change, and clears the context when the pilot
leaves or the site closes. Room selection follows mission visibility and Eden's proximity rule for room origins and gates.

Build 3662168 expects the reconnect tuple `(dungeonID, roomID, instanceID, values)` and reads the room origin
from an additional position tuple in `OnEnteringDungeonRoom`. `OnExitingDungeon` carries the catalog dungeon ID.
Switching between instances of the same template sends exit before the next entry so the client adopts the new
instance ID. Simple mission rooms send an empty values dictionary. The original `code.ccp` SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

The gate's slim item carries `dunObjectID`, the catalog connection's `fromObjectID`, alongside its runtime `itemID`.
`DunShipCannotWarp` and `DunBlacklistCannotWarp` let `movementFunctions.RealActivateAccelerationGate` open the
catalog window for the exact gate. A blocked fitting uses `DunGateInterferingModule` with the module's integer
`typeID`. `evedungeons/client/util.pyj` SHA-256
`f882dd35e95dc4fe82a75bd481afca85aefb506529f5884d21c91e9301d8b10f` confirms the local catalog lookup.

The EVE.js `dungeonTrackingRuntime.js` comparison, SHA-256 `c632edb39169c7b9a5e29c1722bd072648ed923e5daa68b482dfe478c1aac155`,
uses the same reconnect, room-entry and exit payloads. CCP and UniWiki describe the restriction prompt.
[CCP locked acceleration gates](https://support.eveonline.com/hc/en-us/articles/203269731-Locked-Acceleration-Gates) ·
[UniWiki ship restrictions](https://wiki.eveuniversity.org/Acceleration_gate#Ship_restrictions)

**Automated validation**

The exact `MissionDungeonTrackingRestoresCurrentRoomAndPublishesLiveTransitions`,
`CatalogGateListsAndRacesRejectProhibitedHullsAndOfflineFittedEquipment`, `NativeGateReportsDefaultShipBlacklistWithoutStartingWarp`,
`CurrentDungeonUsesTheSavedRoomBeforeBallparkBinding`, and `CurrentDungeonRestoresTheGhostTimerOnlyAtThePilotsCurrentSite`
filters passed six cases in 12.27 seconds after a 7.31-second feature build. The cases cover the reconnect tuple,
room transitions, slim gate IDs, hull and fitting denials, and the existing Ghost and Abyssal context routes.

The solution built without warnings or errors. The dependency filter covered `MissionGateTests`, `MissionGateAccessTests`,
`AgencyAgentTests`, `CareerExplorerTests`, `DedAndGhostSiteTests`, `AbyssalTests`, `CombatAnomalyTests`,
`IdleAnomalyFrameTests`, `CombatAnomalyFrameTests`, and `IncursionSiteTests`. All 110 cases passed in 75.41 seconds.
The catalog and formatting policy suites passed 17 cases, and `Format.ps1 -Check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Approach a restricted mission gate in an excluded hull and verify that the popup lists that gate's restrictions.
- Reconnect at a gate, then try the gate with a prohibited fitted module and verify that the message names the module.

## Native key and defender gate denials — November 29, 2026

The `keeper.ActivateAccelerationGate` reply identifies why a pilot cannot use a keyed or defended gate. The key
dialog uses the catalog item type and, for a requirement of several units, the total quantity. A room that still
has required defenders shows the pilot the native instruction to clear the room. These rejections occur before key
payment or warp publication.

Build 3662168 `client/dialogs` maps `DunGateLocked_ZeroKey`, `DunGateLocked_OneKey`, `DunGateLocked_ManyKeys`,
and `DunGateNPCsAround` to body localization IDs `259682`, `259676`, `259678`, and `259507`. Type IDs and quantities
are native integers. The reusable and consumed single-key errors carry `key`; the multiple-key error carries `key`
and `quantity`. The defender error takes an empty dictionary. Eden serializes those values in `exceptions.UserError`.
The pinned `dialogs.static` SHA-256 is `d9d346bf7bfbd3be28e0eeee383295f1250a878a0d8bf09d4f2c2521ce5509fa`.

The local EVE.js `keeperService.js` comparison, SHA-256 `46fe5bc9604ee849fc3cf8cd086d16378a5ff073b41247e0527738ea9fc39102`,
uses the same three key payloads. CCP's support article and UniWiki describe key and room requirements.
[CCP locked acceleration gates](https://support.eveonline.com/hc/en-us/articles/203269731-Locked-Acceleration-Gates) ·
[UniWiki acceleration gates](https://wiki.eveuniversity.org/Acceleration_gate)

**Automated validation**

The exact `NativeGateCallReportsDefendersAndOpensAfterRoomClears`, `MissingGateKeysUseNativeErrorArgumentsWithoutPaying`,
`ScarletDropsOneReusableKeyAndNativeGateRejectsMissingCargoWithoutStartingWarp`, and
`ScarletFleetUnlockLetsKeylessMembersWarpUntilTheExactDeadline` filters passed eight cases in 16.19 seconds after a
5.83-second feature build. The cases compare the outgoing exception envelope, numeric arguments, cargo and warp
state, and confirm that clearing defenders allows activation. The envelope comparison uses the existing Blue
constructor reduction. [Carbon Blue Marshal.cpp](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp#L2024)

The solution built without warnings or errors. The follow-up filter covered `MissionGateAccessTests`, `MissionGateTests`,
`MissionReinforcementTests`, `DedAndGhostSiteTests`, `IncursionSiteTests`, `CareerExplorerTests`, `TargetLockSessionTests`,
and the four `MissionContentTests` methods for the Score, Mordus Headhunters, Rogue Drone Harassment, and guarded sites.
All 83 cases passed in 56.90 seconds. The catalog and formatting policy suites passed 17 cases, and `Format.ps1 -Check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Activate a keyed gate without its key and check that the dialog names the required item.
- Activate a defended gate before clearing the room and check for the defenders instruction.

## Fleet follow windows on keyed mission gates — November 29, 2026

Activating either admitted Scarlet entrance gate with its reusable key opens a ten-second window for the activating
pilot's fleet. Current members of that fleet can activate the same gate without a key until the deadline. The following
pilot's activation leaves the deadline in place. Gate, mission, ship and movement validation precede the key bypass.
The key stays in the keyholder's cargo. The fleet window is published only after the activation transaction commits
and lives with the running world's fleet state.

The EVE-Survival report and firsthand entries dated October 22, 2015, September 16, 2016, and August 11, 2017
describe the retained key and the timed fleet passage. Eden attaches the duration to the reusable key on both
existing manifest variants. Build 3662168 supplies dungeon `4227`, gate object `969329`, and key type `2076`.
Its `movementFunctions.RealActivateAccelerationGate` calls `keeper.ActivateAccelerationGate(itemID)` using the
pinned `code.ccp` SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
[Gate report and firsthand comments](https://eve-survival.org/?show_comments=3&wakka=DreadPirateScarlet4) ·
[UniWiki acceleration gate guide](https://wiki.eveuniversity.org/Acceleration_gate)

The EVE.js `keeperService.js` comparison, SHA-256 `46fe5bc9604ee849fc3cf8cd086d16378a5ff073b41247e0527738ea9fc39102`,
distinguishes public and private activation. The fleet window uses the report's duration. CCP's separately documented
per-character consumed-key unlock uses its existing site and downtime rules.
[CCP Version 22.02 patch notes](https://www.eveonline.com/news/view/patch-notes-version-22-02)

**Automated validation**

The exact `ScarletFleetUnlockLetsKeylessMembersWarpUntilTheExactDeadline`,
`ScarletDropsOneReusableKeyAndNativeGateRejectsMissingCargoWithoutStartingWarp`, and
`ConsumedKeyPaymentIsAtomicAcrossStacksPersistsUnlockAndResetsAtExactDowntime` filters passed six cases in
14.99 seconds after a 4.45-second feature build. Coverage includes both variants, range rejection, pending invites,
fleet departure, exact cutoff, retained reusable cargo and saved personal unlocks. The pinned catalog regenerated
the complete manifest and admission audit with matching content.

The solution built without warnings or errors. `MissionGateAccessTests`, `MissionGateTests`, `MissionProtocolTests`,
`CareerExplorerTests`, `DedAndGhostSiteTests`, `FleetRulesTests`, and `ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters`
passed 116 cases in 60.24 seconds. The catalog, formatting and mission admission policy suites passed 36 cases.
`Format.ps1 -Check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

Activate the entrance gate with the reusable key, then have fleetmates try it inside and after the ten-second window.

## Fleet mission links in Opportunities — November 29, 2026

A fleetmate can open a linked agent offer or accepted mission in Opportunities. The bound agent looks up the owner's
current mission and builds the objective reply from that pilot's cargo, location and progress. Eden checks current
fleet membership on both reads. The shared view is read-only and becomes empty when the mission closes or reaches
its deadline. Deadline settlement stays with the existing mission owner and scheduler.

Build 3662168 `eveagent/client/link.pyj` encodes `fleetmission:<agentID>//<characterID>` and opens the local agent
popup. The mission content ID supplies the link caption. Opportunities requests `GetMissionJournalInfo(charID, None)`
through `Agents.GetMissionInfo`, then calls `GetMissionObjectiveInfo(charID=owner, ignoreLocateCheck=True)`.
`FleetMembersAgentMissionJob` builds a detail card without tracking or action buttons. The original `code.ccp` SHA-256
is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368` and the link member SHA-256 is
`c8945b0615195a6c1bc0516376abdde888d260bb4b71dbbba95b0e0ce8849345`.

CCP's Version 21.05 notes document fleet mission links. The EVE.js comparison `agentMgrService.js`, SHA-256
`34544351a7ad85567ba55a4626aa5db4304cbc10546466b547dbd271b3772c66`, resolves both methods to the selected pilot.
The pinned link carries the two identifiers, and Eden uses current membership as the server-side access check.
[CCP Version 21.05 patch notes](https://www.eveonline.com/news/view/patch-notes-version-21-05) ·
[UniWiki mission fleets](https://wiki.eveuniversity.org/Mission_Fleets)

**Automated validation**

The exact `FleetmateOpportunitiesReadOnlyTheOwnersCurrentActiveMission`, `ForgedBindingActionsCharacterFiltersAndKeywordsAreRejected`,
and `OpportunitiesObjectiveReadsAcceptNativeKeywordsAndPreserveMissionState` filters passed seven cases in 15.74 seconds
after a 6.27-second feature build. They cover native offered and accepted mission replies, owner progress, pending invites,
membership revocation, malformed requests, ownership of mission actions, and read-only expiry at the exact deadline.

The solution built without warnings or errors. The dependency filter covered `MissionProtocolTests`, `MissionTrackerTests`,
`AgencyAgentTests`, `MissionDeadlineTests`, `CooperativeFleetTests`, and `FleetRulesTests`. All 164 cases passed in
64.28 seconds. The catalog and formatting policy suites passed 17 cases, and `Format.ps1 -Check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

Drag an agent mission from Opportunities into fleet chat. Open the link as a current fleetmate, then leave the fleet and reopen it.

## Storyline failure standings — November 29, 2026

Quitting an accepted storyline or reaching its completion deadline records a loss with the issuing faction
and derived losses with factions that view the issuer positively. The faction changes, agent and corporation
penalties, and mission closure commit together. The issuer's transaction uses `AgentMissionFailed` (`74`) with
the mission name ID. Friendly faction transactions use `DerivedModificationNegative` (`83`).

CCP documents the affected factions and the loss formula toward −10. UniWiki distinguishes the completion
deadline from the penalty-free offer deadline. The EVE.js `agentMissionRuntime.js` comparison, SHA-256
`f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`, includes derived losses captured on a normal
mission quit. The pinned build-3662168 mission catalog exposes reward standings without a storyline failure rate.
Eden uses its **0.3505365%** corporation failure baseline for the issuing faction. Friendly losses use the existing
incoming relationship and faction size ratio, with −10 as the lower bound. The loss rate and failure bounds are
Eden policy. The existing directional caps apply to derived changes on successful completion.
[CCP standings guide](https://support.eveonline.com/hc/en-us/articles/203217152-Standings) ·
[UniWiki mission timers, revision 230834](https://wiki.eveuniversity.org/index.php?title=Missions&oldid=230834#Mission_related_timers)

**Automated validation**

The exact `AcceptedStorylineFailureSettlesFactionAndFriendlyLossesOnceAcrossCheckpoint`,
`AcceptedFailureSettlesDirectStandingsOnceAcrossCheckpoint`, `StorylineDerivedChangesUseTheIncomingRelationshipSizeRatioAndDirectionalCaps`,
and `RepeatDeclinePublishesPenaltyAndNativeRemainingTimeUntilExactFreeBoundary` filters passed six cases in 13.55 seconds
after a 6.04-second feature build. They cover native standing and history updates, penalty-free unaccepted expiry,
no duplicate losses after checkpoint recovery, the friendly-faction floor, and ordinary mission and storyline success behavior.

The solution built with zero warnings and errors. The dependency filter covered `MissionStandingTests`,
`MissionDeadlineTests`, `MissionStorylineProgressTests`, `MissionTradeTests`, `CharacterInteractionHistoryTests`,
`MilitiaMissionTests`, `ResearchAgentTests`, `EpicArcCourierTests`, and `DataCenterMissionTests`. All 206 cases passed
in 107.99 seconds. The catalog and formatting policy suites passed 17 cases, and `Format.ps1 -Check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

Let an accepted storyline time out and inspect the issuing faction and friendly faction transactions in the character sheet.

## Research and storyline invitation history — November 29, 2026

New R&D and storyline invitations appear in the Agents group of Notification History. The R&D notice commits with
consumption of the project's scheduled invitation. The storyline notice commits with the new offer, the progress
counter and the qualifying mission's rewards. Connected pilots receive the notice after commit. Offline pilots can
read it after signing in. Existing invitations saved by Eden in EVE Mail are still available there.

CCP's Dominion API record routes server-generated agent messages through notifications and identifies research
availability as type `70` and storyline offers as type `73`. Build 3662168 retains both types in the Agents group.
`notificationUtil.pyj` uses `Notifications/subjResearchMissionAvailable` and
`Notifications/bodyResearchMissionAvailable` for type `70`. For type `73`,
`ParamStoryLineMissionAvailableNotification` resolves the agent from the outer sender ID and formats the station
or space body using the client catalog. Both types use an empty native `data` dictionary. The pinned `code.ccp`
SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
[CCP Dominion API](https://www.eveonline.com/news/view/dominion-api) ·
[CCP mail redesign](https://www.eveonline.com/news/view/new-evemail-in-dominion)

The local EVE.js comparison reads pending storyline offers in `agentMissionRuntime.js`, SHA-256
`f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`, and tracks the research cooldown in
`researchRuntime.js`, SHA-256 `d6e8e398bb3ff9ba1f0711ba86ba1dcca4707cd935d287c9760a8a8bdd0c6ee8`.
UniWiki describes communications from both kinds of agents when an assignment becomes available.
[UniWiki agents, revision 215347](https://wiki.eveuniversity.org/index.php?title=Agent&oldid=215347) ·
[UniWiki research missions, revision 216855](https://wiki.eveuniversity.org/index.php?title=Research_missions&oldid=216855)

**Automated validation**

The exact `ResearchInvitationsReachAgentsHistoryOnceAndSurviveCheckpoint`, `ResearchInvitationsFollowTerminalMissionDeadline`,
`CancelledResearchProjectDoesNotSendItsPendingInvitation`, `ResearchInvitationWaitsForAgentAccessAtTheRetryDeadline`,
and `EarnedStorylineOffersSendOneAgentNotificationAcrossCheckpoint` filters passed six cases in 12.80 seconds after
a 12.35-second feature build. They cover the native live and history payloads, concurrent polls, cooldown, standing
access, and one invitation through checkpoint recovery.

The solution built without warnings or errors. The dependency filter covered `ResearchAgentTests`,
`MissionStorylineProgressTests`, `MissionDeadlineTests`, `AgencyAgentTests`, `InboxServiceTests`, `Persistence.InboxTests`,
`MailServiceTests`, `MailArrivalContractTests`, and `Version242UpgradeBackfillsResearchInvitationWithoutChangingTheProject`.
All 142 cases passed in 79.26 seconds. The catalog and formatting policy suites passed 17 cases, and `Format.ps1 -Check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Finish a qualifying turn-in and check that Notification History names the agent shown on the new storyline offer.
- Leave an R&D invitation pending through logout and check for it in Notification History after signing in.

## Accepted mission timeout history — November 29, 2026

A finite accepted mission that reaches its completion deadline creates an Agents entry in Notification History.
Eden saves the notice with the mission closure and standing penalty, then publishes it to connected pilots after
commit. Offline pilots can read it when they sign in. The trigger is natural deadline settlement, and epic arc
agents are exempt.

Build 3662168 maps `notificationTypeMissionTimeoutMsg = 72` to `Notifications/subjMissionTimeout` and
`Notifications/bodyMissionTimeout` in `notificationUtil.pyj`. The generic formatter takes sender, receiver and
creation time from the notification itself. The subject uses the receiver's name, and an empty `data` dictionary
lets the client display both localized labels. The pinned `code.ccp` SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

The EVE.js `agentMissionRuntime.js` comparison, SHA-256
`f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`, closes accepted missions through the
same deadline path used for unaccepted offers and emits the journal refresh event. EVE University documents the
standing penalty on expiry of the completion timer. CCP's Apocrypha 1.1 notes confirm that epic arc missions have
no expiry.
[EVE University mission timers, revision 230834](https://wiki.eveuniversity.org/index.php?title=Missions&oldid=230834#Completion_timer) ·
[CCP patch notes](https://www.eveonline.com/news/view/patch-notes-for-apocrypha-1.1-1)

**Automated validation**

The exact `BackgroundExpirySettlesOfflineMissionAtTheExactDeadline`, `AmbientExpiryNotifiesOnlyAtTheCommittedDeadline`,
`DirectExpiryPreservesTheFailureReplyAndNotifiesOnce`, `ManualMissionClosureDoesNotPostDeadlineNotice`, and
`FiniteEpicMissionExpiresWithoutAnAgentNotification` filters passed 10 cases in 15.03 seconds after a 12.71-second
feature build. They cover native live and history payloads, exact deadlines, rollback, checkpoint recovery, manual
closure and the epic arc exception.

The solution built with zero warnings and errors. The dependency filter covered `MissionDeadlineTests`,
`MissionProtocolTests`, `EpicArcProgressionTests`, `ResearchAgentTests`, `MissionStorylineProgressTests`,
`InboxServiceTests`, and `Persistence.InboxTests`. All 138 cases passed in 71.91 seconds. The catalog and formatting
policy suites passed 17 cases, and `Format.ps1 -Check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

Let an accepted mission reach its completion deadline while signed out. After signing in, check Notification History
and the agent standing transaction.

## Expired mission offer history — November 29, 2026

An unaccepted finite mission offer now creates one Agents entry in the pilot's Notification History when
its deadline closes it. The closure and notice commit together. Selected sessions receive `OnNotificationReceived`
after commit, and pilots who were offline can read the notice after signing back in. Epic arc agents are exempt.

Build 3662168 defines `notificationTypeMissionOfferExpirationMsg = 71` in `notificationconst.pyj` and formats it
with the `header` and `body` fields in `FormatMissionOfferExpiredNotification`. Eden sends generic Unicode
text through this native payload. The pinned `code.ccp` SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
CCP's Apocrypha 1.1 notes document the epic arc exception. EVE University's mission timers record that an
unaccepted offer expires without a standing penalty and triggers an agent message.
[CCP patch notes](https://www.eveonline.com/news/view/patch-notes-for-apocrypha-1.1-1) ·
[EVE University mission timers, revision 230834](https://wiki.eveuniversity.org/index.php?title=Missions&oldid=230834#Mission_related_timers)

**Automated validation**

The exact `BackgroundExpirySettlesOfflineMissionAtTheExactDeadline`, `AmbientExpiryNotifiesOnlyAtTheCommittedDeadline`,
`DeclinedOfferDoesNotPostExpiryNotice`, `ResearchInvitationsFollowTerminalMissionDeadline`, and
`FiniteEpicOfferExpiresWithoutAnAgentNotification` filters passed eight cases in 41.84 seconds across two runs.
They cover checkpoint recovery, rollback, duplicate prevention, native history and live payloads, the epic arc exception,
and expiry of an R&D bonus offer before its next invitation.

The solution built with zero warnings and errors. The follow-up filter covered `MissionDeadlineTests`,
`EpicArcProgressionTests`, `ResearchAgentTests`, `MissionStorylineProgressTests`, `InboxServiceTests`, and
`Persistence.InboxTests`. All 106 cases passed in 112.49 seconds. The catalog and formatting policy suites passed
17 cases, and `Format.ps1 -Check` passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

Let an ordinary mission offer expire while signed out, then check the Agents group of Notification History.

## Offline mission deadline settlement — November 29, 2026

The resident server checks finite offered and accepted mission deadlines at startup and once per second.
A resident deadline index loads from the saved mission rows. Issuing, accepting, closing or deleting a
mission updates the index as part of the commit. The worker rechecks each candidate under the world owner
and settles only a deadline at or before the current clock. The existing expiry transaction handles standing,
NPC and site cleanup, and selected-session notifications. Its ordinary read and action paths still enforce the
exact deadline between maintenance checks.

The build-3662168 catalog supplies its authored lifetimes and Eden retains its normal fallback deadline and
non-expiring sentinel. EVE.js `agentMissionRuntime.js`, SHA-256
`f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`, calls its common expiry path from an accepted
mission timer. Eden rebuilds its deadline index at startup to settle offers and accepted missions without
waiting for the pilot to select a character or read the journal.
[EVE University mission timers](https://wiki.eveuniversity.org/Missions#Mission_related_timers)

**Automated validation**

The exact `BackgroundExpirySettlesOfflineMissionAtTheExactDeadline`, `BackgroundExpiryLeavesNonExpiringMissionOpen`
and `MissionExpiryMaintenanceRetiresOverdueCombatOnStartup` methods passed all four cases in 21.00 seconds after
a 12.95-second feature build. The tests cover the tick before the deadline, acceptance replacing the offer deadline,
accepted-only standing penalties, duplicate prevention across checkpoint reopen, and startup retirement of overdue
combat NPCs without a selected session.

The solution built with zero warnings and errors. The dependency filter covered `MissionDeadlineTests`,
`MissionGateTests`, `MissionStorylineProgressTests`, `ResearchAgentTests`, `MissionReinforcementTests`,
and the exact Data Center terminal-state and Server session-isolation methods. All 124 cases passed in
100.20 seconds. Catalog and formatting policy suites passed 17 cases.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

Sign out with a mission close to expiry and confirm the journal shows the closed state after signing back in.

## Native mission expiry notifications — November 29, 2026

When a resident read or tick closes an expired mission, the selected pilot receives the native
`OnAgentMissionChange` event with `offer_expired`. A direct mission action at the deadline returns the existing
failure conversation and emits the same native event. Both routes refresh epic arc or research views when
applicable. Ambient notices are published after the transaction commits and delivered by the selected session's
mission monitor.

The build-3662168 client's `appConst` defines `agentMissionOfferExpired = 'offer_expired'` in the pinned
`code.ccp` archive with SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
The local EVE.js `agentMissionRuntime.js` comparison, SHA-256
`f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`, sends that event from its shared
expiry path and separately refreshes the epic journal.
[EVE University mission timers](https://wiki.eveuniversity.org/Missions#Mission_related_timers)

**Automated validation**

The exact `AmbientExpiryNotifiesOnlyAtTheCommittedDeadline`, `DirectExpiryPreservesTheFailureReplyAndNotifiesOnce`
and `ResearchCancellationAtDeadlineDeliversOneExpiryAndResearchRefresh` methods passed all five cases in
18.02 seconds after a 10.11-second feature build. They exercise offered and accepted deadlines, rollback, the
native wire arguments, repeated monitor ticks, and research cancellation at the deadline.

The solution built with zero warnings and errors. The follow-up filter covered `MissionDeadlineTests`,
`MissionTrackerTests`, `MissionProtocolTests`, `MissionStorylineProgressTests`, `ResearchAgentTests`, and the
exact Agency storyline and Server session-isolation methods. All 127 cases passed in 85.80 seconds. Catalog
and formatting policy suites passed 17 cases.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

Keep the journal or Opportunities open through a mission deadline and confirm the expired entry clears.

## Storyline offer inbox mail — November 29, 2026

[Current storyline delivery](#research-and-storyline-invitation-history--november-29-2026) supersedes this record's EVE Mail routing.

When a qualifying turn-in generates a storyline offer, the issuing storyline agent sends the pilot an inbox
message. The offer, progress counter, reward settlement, mail and mail feed entry commit together. An existing
offer generates no new mail. The normal agent and mission tracker refresh notifications are still published
through the mission handler.

UniWiki documents a message from the selected storyline agent when the offer becomes available. The local EVE.js
`agentMissionRuntime.js` comparison, SHA-256
`f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`, reads pending offers by agent.
Eden uses its pinned build-3662168 agent and mission bindings, with original invitation text and native mail fields.
[UniWiki agent reference, revision 215347](https://wiki.eveuniversity.org/index.php?title=Agent&oldid=215347)

**Automated validation**

The exact
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionStorylineProgressTests.EarnedStorylineOffersSendOneInboxInvitationAcrossCheckpoint`
filter reproduced an empty native mail feed after the offer was created. The corrected case passed in 17.86 seconds
after a 22.29-second feature build. It checks the sender, automated unread Inbox state and body, plus duplicate
prevention during a second qualifying turn-in and after checkpoint reopen.

The warning-free solution build and the follow-up filter covered storyline progress, research agents, Agency
storyline cards, checkpointed trade rewards, mail feed commit and rollback, and the native arrival contract.
All 47 cases passed in 57.87 seconds. The catalog and formatting policy suites passed 17 cases.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

Finish the sixteenth qualifying mission and confirm the inbox sender is the agent shown on the new storyline offer.

## NPC destruction reinforcement triggers — November 29, 2026

An authored wave can start after a specified number of NPC deaths in an earlier wave in the same room. A trigger can
count every member of that wave or only members of one type. Validation rejects a count that a permitted roster
cannot reach. NPCs retired without being destroyed never increment the count.

Each reinforcement settles with the triggering kill. Its saved members prevent duplicate spawns across later kills
and checkpoint reopen. Destruction waves leave the room's ordinary progression cursor alone. Required
reinforcements must arrive and be cleared for ordinary room-clear gates and mission objectives.
Optional destruction waves can still spawn while an objective-complete mission remains accepted.

UniWiki describes encounters where individual losses from an initial group trigger reinforcements. The build-3662168
catalog binds that report's mission ID 3060 to dungeon 2022. The EVE.js level-four pack v1.1.9 marks that binding
provisional. Its server `dungeonUniverseSiteService.js`, SHA-256
`9e2e62853ea4a9fb7eb36bb185c8df88ce151ab443cc3eba8004ff19f9ffeba6`, publishes entity destruction before wave
clear and supports a source-wave prerequisite. The regression uses a synthetic encounter to exercise casualty
counting. [Attack of the Drones](#attack-of-the-drones--november-29-2026) now uses the slot-based trigger in the supported catalog.
[Attack of the Drones report, UniWiki revision 223905](https://wiki.eveuniversity.org/index.php?title=Attack_of_the_Drones&oldid=223905)

**Automated validation**

The exact filter selected `MissionReinforcementTests.CountedNpcDeathsSpawnIndependentWavesAcrossRollbackAndReopen`
and `MissionHealthWaveTests.NpcDeathWaveRequiresEarlierRoomLocalGuaranteedRoster`. All three cases passed in
18.59 seconds after a 27.65-second feature build. The resident cases exercise both firing orders, rollback, repeat
delivery after checkpoint, retirement, gate clearance and a late optional wave. The catalog case validates source
ordering, room binding, conflicting fields and guaranteed type counts.
All three cases passed again in 28.92 seconds after the cross-room assertion was tightened to use a real second room.

The solution built with zero warnings and errors. The dependency filter covered `MissionReinforcementTests`,
`MissionHealthWaveTests`, `MissionGateTests`, `MissionEncounterTests`, `MissionStructureTests` and the exact
expanded catalog load method. All 71 cases passed in 84.80 seconds. Catalog, mission content and formatting
policy suites passed 36 cases.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

None.

## Scheduled research mission invitations — November 29, 2026

[Current research delivery](#research-and-storyline-invitation-history--november-29-2026) supersedes this record's EVE Mail routing.

An R&D project can send native inbox mail from its issuing agent when the pilot has a research mission available.
New projects schedule the first invitation after one day and keep the first mission available on request from the start.
Requesting a mission before the mail suppresses that invitation. A mission offer or acceptance moves the pending date
past its expiry. Decline, quit, completion and failure use the same 12–23-hour cooldown as the agent conversation.
Stopping research cancels its pending invitation. During the minute poll, the resident deadline index selects due
projects. The mail and its consumed deadline commit together. Existing projects are checked against their latest
mission after upgrade to save version 243.

UniWiki reports periodic optional communications and daily mission availability. The local EVE.js
`researchRuntime.js` comparison, SHA-256 `d6e8e398bb3ff9ba1f0711ba86ba1dcca4707cd935d287c9760a8a8bdd0c6ee8`,
persisted the project and post-mission cooldown. Eden uses original mail text, a one-day initial delay and a
one-minute polling interval. The pinned build 3662168 catalog binds the supported R&D agents and mission variants.
[Research missions, UniWiki revision 216855](https://wiki.eveuniversity.org/index.php?title=Research_missions&oldid=216855)

**Automated validation**

The exact feature filter selected the three invitation lifecycle methods, the resident deadline reload method, and
the version 242 migration method. All six cases passed in 21.09 seconds after a 9.25-second feature build. The cases
cover concurrent polls, the native inbox feed and agent sender, checkpoint reopen, cancellation, the one-tick
cooldown boundary after decline or expiry, and deadline index reload.

The solution built with zero warnings and errors. The follow-up filter covered `ResearchAgentTests`,
`MailServiceTests`, `MailArrivalContractTests`, and the exact schema upgrade, mail feed contention, and service
composition methods. All 58 cases passed in 60.42 seconds. The catalog and formatting policy suites passed 17 cases.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

Start an R&D project and confirm the invitation appears in the native inbox with the agent as sender.

## Deferred mission retirement before SQL projection — November 29, 2026

If the mission system is busy during a remote quit, it receives the committed NPC retirement on its next owner entry.
The SQL projection path now applies those pending changes under the system owner before it flushes resident state.
This lets the existing retirement observer discard uncommitted NPC repair, damage, and aggression before a database
transaction can save them. Checkpoint capture already applies pending changes at the same boundary.

**Automated validation**

The exact
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionGateTests.RemoteQuitDiscardsDeferredNpcStateBeforeSqlProjection`
regression held the site owner while the remote quit committed. Before the fix, a scoped EF query then projected the
retired NPC's live-only repair deadline into its saved row. The NPC stayed retired throughout.
The baseline reproduced the stale write in 15.28 seconds. The fixed case passed in 15.44 seconds after a
19.97-second feature build with zero warnings or errors.

The solution built with zero warnings and errors. The follow-up filter covered both remote quit methods, incursion
retirement, system isolation, SQL rollback, scoped NPC publication, and NPC repair through checkpoint. All ten cases
passed in 22.00 seconds. Catalog and formatting policy checks passed 17 Python cases.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

None.

## Fetch mission return navigation — November 29, 2026

Accepted fetch objectives publish a journal `objective.destination` bookmark for the issuing station or agent in space.
The bound agent resolves the warp from the pilot's current accepted mission and requires the destination's solar system.
A fetch mission with a dungeon can still publish its separate entrance bookmark when the site does not require scanning.

The build-3662168 client archive has SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
Static inspection of `missionObjectiveData.pyj` and `active_agent_mission.pyj` showed that the tracker uses
`objective.destination` to find the completion location. `movementFunctions.pyj` forwards the bookmark's location
type and number to the issuing agent's `WarpToLocation`. EVE.js 261108.1 `agentMissionRuntime.js` uses a return bookmark
for fetch and mining with the older `objective` role. Eden publishes the destination role selected by this pinned client.
[EVE University mining missions](https://wiki.eveuniversity.org/Mining_missions) ·
[EVE University Data Centers](https://wiki.eveuniversity.org/Data_centers)

**Automated validation**

The station and space regressions both reproduced a missing bookmark before the fix. The exact station and space
methods, trade settlement, mining pocket and courier navigation passed all nine cases in 22.95 seconds after a
13.19-second feature build. The new cases verify acceptance, expiry, solar-system validation, and warp to the actual
station or contact. The mining case checks that the entrance and return bookmarks are both present.

The solution built with zero warnings and errors. The follow-up filter covered trade settlement, courier and combat
bookmarks, Data Center actions and range checks, mining settlement, fetch objectives, Explorer scanning and research
mission actions. All 14 cases passed in 22.40 seconds. Catalog and formatting policy checks passed 17 Python cases.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Collect the required ore or cargo and use the tracker to return to the issuing station.
- Use the tracker to warp to an in-space Data Center agent for tag turn-in.

## Mission site cleanup across systems — November 29, 2026

Eden permits pilots to quit an accepted mission from another solar system. The quit transaction retires its site and NPCs.
Resident scene and combat caches now receive that committed change in the site's saved solar system, even if the pilot's
current system is the transaction's only participant system. This covers gates before the first warp and NPCs after a
pocket spawns. The mission and NPC rows already record the site system.
[EVE University deadspace lifecycle, revision 215615](https://wiki.eveuniversity.org/index.php?title=Deadspace&oldid=215615)

**Automated validation**

Both cases reproduced stale data before the fix. The exact
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionGateTests.RemoteQuitInvalidatesWarmedMissionSiteAndCombat`
filter passed both cases in 20.63 seconds after a 15.65-second feature build. The test keeps a scene and combat
cache warm in the site system, then quits from another system without advancing the clock or checkpointing.

The solution built with zero warnings and errors. `MissionGateTests` plus the exact expired mission NPC, tracker
target retirement, and cross-system incursion retirement methods passed all 28 cases in 47.90 seconds.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

Quit a mission from another system while a fleet member is at its pocket and verify the site clears.

## Courier transport owner sentinels — November 28, 2026

The supplied `RecordNotFound, 0` trace was from opening agent **3014018**. The local catalog identifies this
agent as a Basic Level 1 distribution agent (division 22); its saved offer is Basic Courier mission **2912**
(objective type **16044**, quantity **10**). That routes the failing objective renderer through the `transport`
entry, not combat dungeon metadata.

Static inspection of build **3662168** `agentDialogueUtil.pyj` confirmed `_ProcessObjectiveEntry` unpacks a
transport entry as `(pickupOwnerID, pickupLocation, dropoffOwnerID, dropoffLocation, cargo)` and passes both
owner IDs to `_OwnerWrap`. `_OwnerWrap` treats `None` as an absent owner; `False` falls through to
`cfg.eveowners.Get(False)`, which resolves to missing key **0**. Courier transport objectives now send `None`
for both unavailable endpoint owners. Other objective fields and mission state are unchanged.

The inspected `code.ccp` SHA-256 is **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**.

### Automated validation

`dotnet test tests/Eden.Protocol.Tests/Eden.Protocol.Tests.csproj --no-restore --filter
"FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionProtocolTests.CourierTransportObjectiveUsesNullForMissingEndpointOwners"`
passed **1/1 tests in 11 seconds**.

### Live acceptance

The maintainer manually tested the change; the missing-owner lookup error no longer occurs.

### Optional maintainer checks

None; the reported client check passed.

## Mission lifecycle and tracker audit — November 27, 2026

- Mission actions validate their offer ID before processing expiry. Storyline turn-in publishes the offering agent
  recorded by the committed transaction. Subsequent completions leave existing offers alone.
- Courier routing keeps the usual neighboring-system and local alternatives, with a nearest reachable station fallback.
  This lets remote distribution agents issue missions and lets the sixteenth qualifying turn-in settle and generate a
  storyline offer in the same transaction.
- Accepted courier journal entries supply `objective.source` and `objective.destination` bookmarks. The agent resolves
  each warp against the current mission and selected pilot's solar system. The tracker uses the NPC interaction range
  for space deliveries. *Home in Peace* (14973) uses its saved destination station to resolve the system and coordinates,
  including offers saved with the issuing agent's coordinates.
- The tracker drops destroyed or retired targets when the resident world commits their removal from combat, including
  kills that leave other mission objectives outstanding. Nonfatal weapon hits on Enforcer stage-nine warehouses settle
  their authored reinforcement wave on the first qualifying hit. Ungated deadspace pockets permit direct entry from
  outside and block warps within the same complex.
- Mission NPCs cease accepting or dealing damage at the accepted mission deadline, including NPC rows from older saves.
  A hit after the deadline cannot create a wreck or pay a bounty while the expired pocket awaits cleanup.

The build-3662168 script archive, SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`,
was checked through REA's archive inventory and static Python 2 bytecode inspection.
`missionObjectiveData.pyj` selects pickup and drop-off bookmarks by location type and consumes the current courier
destination as a location ID. `movementFunctions.pyj` passes the bookmark's agent ID, location type and number to
`WarpToLocation`. The pinned mission catalog establishes the authored route and encounter bindings. Local EVE.js 261108.1
`agentMissionRuntime.js`, SHA-256 `f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`, was compared
for courier bookmarks. The pinned tracker reads `isAgentBase` when sorting objective bookmarks, so the
pickup and drop-off carry the reference values 0 and 1 respectively. The EVE University reports describe [mission timers](https://wiki.eveuniversity.org/Missions),
[*Home in Peace*](https://wiki.eveuniversity.org/Home_In_Peace), the
[Enforcer progression](https://wiki.eveuniversity.org/Enforcer_%28Career_Agent%29), and the
[deadspace warp rules](https://wiki.eveuniversity.org/Deadspace).

**Automated validation**

The solution built with zero warnings and errors. The focused filter covered the Agents namespace, militia missions,
NPC combat and missiles, pilot missiles, resident combat and drones, and map navigation. The 1,102-case run took
833.64 seconds and passed 1,091 cases. Nine Spy Stash cases depended on the order of the expanded offer pool, and
two guarded-site cases assumed the structure alone completed the objectives. The fixture corrections passed all
11 previously failing cases in a 15-case retest, which took 18.73 seconds. The retest also verified the epic courier
fixture after a formatting adjustment. The mission content, catalog and formatting Python suites passed 36 checks.
Repository formatting, line width, documentation links and whitespace checks passed.

Integration with the November 29 main revision built with zero warnings and errors. The exact filter covering new
lifecycle, courier navigation, stale action, deadline, gate and tracker cases passed all 13 cases in 27.95 seconds.
The follow-up class filter covered mission protocol, deadlines, gates, tracker, storyline progress, retrieval, epic
couriers, research, health waves, Enforcer, NPC and pilot missiles, and the exact Spy Stash and guarded-site tests.
It passed 243 of 244 cases in 196.04 seconds. The datacore case still expected an overflow that main's inventory
settlement now handles by creating a separate stack. Its resident replacement and the courier bookmark wire case
passed the exact two-method retest in 14.58 seconds. Catalog, mission content, and formatting Python suites passed 36 cases.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Follow an accepted courier mission's pickup and drop-off actions from the tracker.
- Damage the Enforcer stage-nine warehouse and check that its reinforcements arrive once.

## NPC health reinforcement triggers — November 23, 2026

A mission definition can start an independent wave when applied damage reduces a specific earlier NPC's shield, armor,
or hull across an authored remaining-health fraction. The target must be a guaranteed singleton of the declared type in
the declared source wave and room. A fraction of one means first damage to that layer. A fraction of zero means depletion.
One hit can cross several thresholds, including a fatal hit. The authored wave order controls settlement when several
thresholds cross on the same hit.

The resident damage action spawns the reinforcement and records its members before kill settlement. Turrets and drones
use that action for targets with pending health triggers. The members persist through checkpoints and prevent a repaired
NPC from starting the same wave again. Health-triggered waves preserve the
kill-triggered progression cursor and must spawn before they can satisfy a required clear. The mechanic is exercised in
an original synthetic encounter. Player mission reports establish the use of health-based reinforcement in this class of
encounter. [EVE University report](https://wiki.eveuniversity.org/Rogue_Drone_Harassment_(Level_4))

**Automated validation**

Both `MissionHealthWaveTests` cases passed in 12 seconds. The combined filter included `MissionReinforcementTests`,
`MissionStructureTests`, `MissionGateTests`, `LiveCombatObjectTests`, and `ResidentDroneTests`. All 73 cases passed in
64.16 seconds after an 8.19-second warning-free solution build. The mission content, catalog, and formatting Python
suites passed 19, eight, and nine checks. Formatting and whitespace checks passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

None.

## Timed mission reinforcements — November 23, 2026

Mission definitions can schedule a wave after a positive delay from the first arrival in its room. The resident mission
owner records the wall-clock deadline with the initial room state. Revisiting the room keeps that deadline. Each timed
wave settles independently of the room's kill-triggered progression. A required timed wave must arrive and be cleared
before it can satisfy a gate or combat objective. A gate can open with an optional timed wave still pending.

The simulation uses the resident deadline index to settle due waves during combat and on the server's scheduled tick.
Spawned members and removal of the pending deadline commit together and persist through the same checkpoint. An overdue
wave can settle after restart. Optional reinforcements can still arrive while the mission remains accepted. Closing the
mission clears its pending waves. The feature is exercised with original synthetic encounter profiles.

**Automated validation**

Five synthetic cases passed in 14.98 seconds after a 12.05-second feature build. They cover first arrival, restart,
discarded transactions, same-frame observer visibility, expiry, required and optional gate clears, and overlapping timed
and kill-triggered waves.

The affected filter added gate and deadline behavior, warm resident observation, and world initialization. It passed
84 tests in 66.64 seconds after a 1.71-second feature build. The mission content, catalog, and formatting Python suites
passed 19, eight, and nine checks. The solution and formatter passed.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

None.

## Rogue Drone Harassment — November 23, 2026

The level-two definition 1219 uses dungeon 311 and admits twins 1221, 1572, and 1573. Level three definition 1222 uses
dungeon 312 and admits twins 1223, 1574, and 1575. Each level uses the pinned lobby, two gates, and room-local scenery.
The dungeons use generic faction 500021. All spawned actors use the reported Rogue Drone faction 500025 and its pinned
mission NPC types. Declared spawn ranges select anchors from the matching room.

Level two requires all eleven regular guards in the first combat pocket and the lone Wrecker Alvum in the final pocket.
Level three requires all fifteen regular guards, then both of the first two groups in the final pocket. That selects the
stricter objective variant reported by players. The lone Bomber Alvum in the separate third group is optional. The optional
Strain Infester occurrence and its distribution, as well as group-specific aggro, remain open. The EVE.js offer evidence
was consulted for the mission family. The encounter is built from the pinned catalog and the reports below.

- [EVE University level two, revision 191890](https://wiki.eveuniversity.org/index.php?title=Rogue_Drone_Harassment_(Level_2)&oldid=191890) · [EVE-Survival level two, May 22, 2013](https://eve-survival.org/?wakka=RogueDroneHarassment2)
- [EVE University level three, revision 201909](https://wiki.eveuniversity.org/index.php?title=Rogue_Drone_Harassment_(Level_3)&oldid=201909) · [EVE-Survival level three, July 5, 2023](https://eve-survival.org/?wakka=RogueDroneHarassment3)

**Automated validation**

The solution built with zero warnings or errors in 26.67 seconds. The exact resident filter
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.RogueDroneHarassmentClearsTheFirstPocketAndItsReportedFinalTargets`
passed both levels in 16.86 seconds after a 2.15-second feature build.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

Complete level three with the final Bomber Alvum still alive.

## Level-four Mordus Headhunters — November 23, 2026

Reviewed mission 2561 and admitted its catalog twins 2562 and 2564 after matching their full encounter payload. Build 3662168
supplies dungeon 991, faction 500018, lobby room 14936, and combat rooms 14937 and 14938. The two acceleration gates are
649927 and 649979. Both player reports direct pilots to clear the first combat pocket and kill the third group in pocket two.
Eden enforces the first clear at the second gate. All 12 members of the final objective group must be defeated. Its battleship
mix includes one Mordus Mammoth (type 16037) and two Mordus Sequestors, an explicit Eden selection from the reported roster.
[EVE University revision 231829](https://wiki.eveuniversity.org/index.php?title=The_Mordus_Headhunters_(Level_4)&oldid=231829) ·
[EVE-Survival report, October 16, 2017](https://eve-survival.org/wikka.php?wakka=MordusHeadhunters4)

Group ranges select room-local anchors. Spawns use Eden's shared mission aggression and loot rules. Report-specific group
aggro and uncertain loot distributions remain outside this admission. The older-build EVE.js mission packs were checked for
comparison. The room, gate, and actor bindings come from Eden's pinned catalog and the cited player reports. Lower-level
variants remain blocked while their timed waves and variant-dependent objectives are unresolved.

**Automated validation**

The solution built with zero warnings or errors in 29.85 seconds. The exact resident test
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.LevelFourMordusHeadhuntersRequiresTheFirstPocketAndOnlyTheMammothGroupInTheSecond`
passed in 8.97 seconds. The expanded mission content, layout, spawn clearance and encounter checks passed 29 tests in
31.22 seconds. The mission-content, catalog and formatting Python suites passed 19, eight and nine checks.
The combined Blockade and Mordus manifests passed 32 focused tests in 54.96 seconds after a 15.93-second feature build.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

Approach the second gate before clearing pocket one, then complete pocket two by destroying the Mammoth group while the
other groups remain alive.

## Stargate Campers and guarded structures — November 23, 2026

Six mission definitions use the pinned build 3662168 geometry and the encounter requirements in the reports.
The Stargate Campers use the catalog stargate as their arrival anchor. Neither the stargate nor the decorative
sentries are objective targets. The complexes retain an empty entry room and two acceleration gates. The second
gate unlocks when the required ships in its source room are destroyed.

| Mission and dungeon | Layout and requirements | Evidence |
| --- | --- | --- |
| Eliminate the Stargate Campers level 2, 2256/2257, dungeon 785 | Room 6618 enters at object 165480. Kill three DED Soldiers 3rd Class, three DED Special Ops Piranhas and one DED Special Ops Panther. | [EVE University 191678](https://wiki.eveuniversity.org/index.php?title=Eliminate_the_Stargate_Campers_(Level_2)&oldid=191678), [EVE-Survival 2012-07-14](https://eve-survival.org/?wakka=EliminateStargatecampers2ded) |
| Eliminate the Stargate Campers level 3, 2250/2251, dungeon 780 | Room 6713 enters at object 167636. Kill five DED frigates and three DED cruisers. | [EVE University 191679](https://wiki.eveuniversity.org/index.php?title=Eliminate_the_Stargate_Campers_(Level_3)&oldid=191679), [EVE-Survival 2012-07-14](https://eve-survival.org/?wakka=EliminateStargatecampers3ded) |
| The Small Armory level 3, 1256, dungeon 338 | Rooms 3330, 3331 and 3332. Gates 63950 and 63952. Clear the first combat pocket's ships and destroy Small Armory object 63988, type 16215. | [EVE University 203906](https://wiki.eveuniversity.org/index.php?title=The_Small_Armory&oldid=203906), [EVE-Survival 2012-07-14](https://eve-survival.org/?wakka=SmallArmory3) |
| Ritualist Raids level 4, 1398, dungeon 413 | Rooms 19092, 19093 and 19094. Gates 845141 and 845144. Clear the first combat pocket's ships. Destroy Cathedral object 845167, type 16727, and six destroyers and two battleships in its room. | [EVE University 222184](https://wiki.eveuniversity.org/index.php?title=Ritualist_Raids&oldid=222184), [EVE-Survival 2014-10-18 and 2009-03-21 player report](https://eve-survival.org/wikka.php?show_comments=1&wakka=RitualistRaid4) |

The Stargate Campers reports omit range, so Eden uses its 25 km placement hint. The first Armory pocket uses
the reported upper bound of three frigates in group three. Ritualist Raids uses the EVE-Survival count of nine
destroyers in the first combat pocket. Its 2009-03-21 report confirms the cruise batteries can survive the gate
passage. EVE.js Security Missions v1.1.9 uses a provisional kill-all objective for the Armory and the Stargate
Campers. Its Ritualist Raids template identifies the structure objective. Eden binds completion to both the
cathedral and the final required ships. Optional structure loot and per-group aggro timing are outside this batch.

**Automated validation.** Tool and solution restore succeeded. The first two-method feature filter passed all
seven cases in 21.06 seconds, with a 20.85-second build. The affected filter then passed **17 tests in 40.88
seconds** after a warning-free 1.80-second solution build. The cases cover gate eligibility, final completion
in both target orders, optional guards, checkpoints for the four DED offers and catalog combat profiles.

```text
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.StargateCampersRequireEveryReportedDedShip
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.GuardedSiteRequiresFirstPocketAndEveryFinalObjective
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.LevelThreeGuristasScoreRequiresTheGateGuardsAndRadioTelescopeGroup
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionLayoutTests.EveryExistingMissionRetainsNativeSceneryAndRoomLocalSpawnAnchors
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionEncounterTests.EveryAuthoredNpcAlternativeHasACompletePinnedCombatProfile
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionEncounterTests.EachAdmittedCombatLevelSpawnsTheReportRosterAndHasWorkingCatalogProfiles
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionSpawnClearanceTests.EveryCombatWaveAndHullVariantSpawnsOutsideSolidScenery
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionNpcWeaponTests.EveryMissionHullRequiresItsDeclaredMissileEffectBeforeEnablingMissiles
```

The manifest, audit and fixture regenerated byte-for-byte. Eight Python catalog tests, 19 mission admission
tests and nine formatting policy tests passed, along with the format and whitespace checks. The full .NET suite
was excluded.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Reported security mission targets — November 23, 2026

Build 3662168 supplies the mission IDs, levels, room geometry and fixed sentry placements. The reports identify
which groups complete the objective. The four missions use Eden's existing offer, combat, tracker and settlement paths.

| Mission and dungeon | Pinned layout | Required kills | Evidence |
| --- | --- | --- | --- |
| The Blood Raider Spies, level 4, 1065 / 228 | Entrance 3536, gate 70448, fight in 3535 | Three Corpior Clerics or Friars and three Corpatis Exorcists in the third group | [EVE University 208031](https://wiki.eveuniversity.org/index.php?title=The_Blood_Raider_Spies_(Level_4)&oldid=208031), [EVE-Survival 2017-04-15](https://eve-survival.org/?wakka=BloodRaiderSpies4) |
| Attack the Angel Hideout, level 2, 1084 / 240 | Ungated deadspace room 2389 | Three Gistii Outlaws or Thugs, two Gistii Ambushers or Raiders, and one Gistum Predator | [EVE University 191574](https://wiki.eveuniversity.org/index.php?title=Attack_the_Angel_Hideout&oldid=191574), [EVE-Survival 2015-02-04](https://eve-survival.org/?wakka=AttackTheAngelHideout2an), [Japanese mission observations](https://wikiwiki.jp/eveonlinejp/Mission/Lv2) |
| The Seven's Brothel, level 2, 909 / 209 | Normal-space room 13938, Tower Sentry Drone I | Kruul or Sarrah and a Rogue Mercenary Thorn | [EVE University 232779](https://wiki.eveuniversity.org/index.php?title=The_Seven%27s_Brothel&oldid=232779), [EVE-Survival 2017-10-16](https://eve-survival.org/?wakka=SevensBrothel2) |
| The Seven's Prison Facility, level 3, 910 / 210 | Normal-space room 6860, two Angel I sentries and one Angel II | Olufami, Elena Gazky or Schmidt and a Seven Assassin or Thug | [EVE University 205377](https://wiki.eveuniversity.org/index.php?title=The_Seven%27s_Prison_Facility&oldid=205377), [EVE-Survival 2017-10-16](https://eve-survival.org/?wakka=SevensPrisonFacility3) |

The EVE.js security mission packs v1.1.9 for levels 2–4 use provisional kill-all completion for Attack the Angel
Hideout, The Seven's Prison Facility and The Blood Raider Spies. Eden uses the required groups from the cited
reports. Blood Raider Spies levels 1–3 remain blocked because the reports use an unresolved spy alias for the
required hulls. The Brothel uses the directly reported Rogue Mercenary Thorn, since the other escort name
does not resolve in the pinned catalog. Optional structure loot and report-specific aggro timing are outside this
batch. Named Angel ships display their catalog hull names.

**Automated validation.** Tool and solution restore and a warning-free solution build passed. The initial exact
`SecurityMissionRequiresItsReportedTargetsAcrossCheckpoint` filter passed all four cases in 15.68 seconds.
After the ungated deadspace binding was confirmed, the eight-method affected filter passed **23 tests in
30.75 seconds**, with a **5.86-second** feature build. The checks exercised the offer, room membership, optional
guards, objective progress across checkpoint reopen and one-time turn-in. They also covered layout, collision
clearance, catalog combat profiles, and the previous spy objectives.

```text
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.SecurityMissionRequiresItsReportedTargetsAcrossCheckpoint
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.SpyBlitzRequiresEveryReportedTargetAndPreservesOptionalGuardsAcrossCheckpoint
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionLayoutTests.EveryExistingMissionRetainsNativeSceneryAndRoomLocalSpawnAnchors
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionEncounterTests.EveryAuthoredNpcAlternativeHasACompletePinnedCombatProfile
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionEncounterTests.EachAdmittedCombatLevelSpawnsTheReportRosterAndHasWorkingCatalogProfiles
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionSpawnClearanceTests.EveryCombatWaveAndHullVariantSpawnsOutsideSolidScenery
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionNpcWeaponTests.EveryMissionHullRequiresItsDeclaredMissileEffectBeforeEnablingMissiles
```

The manifest, audit CSV and catalog fixture regenerated byte-for-byte. All eight Python catalog tests,
19 mission admission tests and nine formatting policy tests passed, along with the format and whitespace checks.
The full .NET suite was excluded.
The integrated manifest also passed 19 focused tests in 51.94 seconds after a 19.38-second feature build.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Station Event agent availability — November 23, 2026

Build 3662168's station Agents panel puts Event agents through its usual standings check. The selected pilot's
mission journal can also mark an agent available. Neither input conveys whether Eden supports the assigned content.
The reported Perimeter 2 - Moon 1 - Caldari Navy Assembly Plant list showed Furas Vaupero (3018583), Ichoro Hinalairos
(3018667), Mika Etsuya (3018367), and Jali Tanaka (3018372) as available. The pinned catalog identifies all four as
type 8 Event agents at station 60003754. Ichoro has no mission assignment and the other three have unsupported chains.

The signed login adapter wraps `dockedUI.agents.find_available_and_unavailable_agents` and asks
`agentMgr.GetAvailableEventAgents(agentIDs)` once per station-list refresh with Event rows. The selected-pilot route
returns the integer IDs with an unexpired offer or accepted mission, or an eligible new assignment. Eden reads
the resident mission and access state under its owner, using the same standing, supported-content and one-time
lifecycle gates as requests. At exact expiry, availability reads return unavailable without closing the mission.
Conversations hide the request action when an Event agent cannot issue an assignment. The station panel keeps its
native row rendering, sorting and replay countdowns.

Inspected `dockedUI/agents.pyj`, `agents/agents.pyj`, and `userentry.pyj` in the original build-3662168 archive,
SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. The staged station module matches
the original byte-for-byte. EVE.js 261108.1's `agentMissionRuntime.js`, SHA-256
`f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`, documents how replay timers affect
station availability. The [UniWiki agent guide](https://wiki.eveuniversity.org/Agent#COSMOS_agents) describes the
one-time COSMOS lifecycle.

### Automated validation

The exact `DataCenterMissionTests.EventAgentAvailabilityRequiresPlayableContentAndUsesThePilotsOneTimeAssignment`
filter passed after the fix. The regression covers unsupported and standing-gated agents, active offers, exact
expiry without mutation, terminal conversations and per-pilot isolation. The focused run passed **30/30** in
**41.50 seconds** with an **8.50-second** build. It covered Data Center lifecycle, agent info and directory reads,
Agency Storyline offers, login, and the signed station hook against the isolated native classifier in the pinned
Python 2 runtime. Solution build, formatting, documentation and whitespace checks passed. The TRX and exact filters
are saved in `artifacts/event-agent-availability-20261123/`.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

After reconnecting, open the Agents tab at Perimeter 2 - Moon 1 - Caldari Navy Assembly Plant and check that the
four reported Event agents appear under **Not available to you** and offer no mission request in conversation.

## Epic arc chains — November 22, 2026

Build 3662168 contains **227 stages** in the **nine epic arcs** displayed by the native Epic Journal. The arcs use
47 catalog agents, including 22 existing space contacts. The exporter checks all graph edges, assigned agents,
failure targets, and the 129,600-minute replay interval. The twelve deprecated one-minute tutorial graphs are
hidden by the client and remain outside the manifest. The build audit admits **915 of 2,892** mission records.
[Epic arc guide](../missions.md#epic-arcs) · [Catalog audit](../data/mission-support-3662168.csv)

### Catalog and client evidence

The exporter uses the user's installed `client/epicarcs`, `client/missions`, `client/npccharacters`, `client/agentsinspace`
and dungeon datasets. The manifest stores graph and objective bindings, with original Eden encounter rosters.
Native response checks used the original client archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. Consulted EVE.js 261108.1
`epicArcStatusService.js` SHA-256 `d9acab8ddfa7f940af34e4a44386614d3eb873b216d7836eb57ed340881c7cdb`
and `agentMissionRuntime.js` SHA-256 `f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`.
[EVE University arc mechanics, revision 231647](https://wiki.eveuniversity.org/index.php?title=Epic_arcs&oldid=231647)

- `GetMyEpicArcStatus` returns arc and mission integer keys with native KeyVal time fields. Closed attempts have a quit
  time and an empty offer marker. `GetMessagesForEpicArcMissions` serves cached nested localization-ID dictionaries.
- Branch options use offer-scoped actions in `DoAction`. Selection and next-offer creation commit together.
  Agent handoffs finish at the destination contact and queue an Epic Journal invalidation before the ordinary mission
  updates. Replay uses the last terminal timestamp and shows only the current run in the journal.
- Container deliveries, gates, mining, analyzers and ship losses use resident transactions. Timed catalog credits and
  item rewards settle with completion. Faction rewards use the branch's catalog target, without derived faction changes.
  For configured objectives, destruction of required cargo fails the stage if no owned copy survives. A recovery
  step can reopen the earlier acquisition mission.

In the November 22 milestone, acceptance and most turn-ins required a visit to the issuing contact, and the
chosen branch was created as an offer for the pilot to accept. The November 29 milestones add immediate branch
acceptance and remote actions for supported stages. Epic arc pockets use owner-scoped gates. Encounter compositions, some room links, and
objectives whose private scripts are unavailable use Eden implementations. ORE and AIR simplify scripted
environmental and module lessons, and AIR issues fit supplies directly. The audit measures coverage of the authored
mission graphs.
[Epic Arc branch acceptance](#epic-arc-branch-acceptance--november-29-2026) ·
[Epic Arc remote actions](#epic-arc-remote-actions--november-29-2026) ·
[Storyline progress and completion standings](#storyline-progress-and-completion-standings--november-29-2026)

### Automated validation

- A read-only runtime catalog audit loaded **227 mission profiles**, **nine graphs**, **47 agent contacts**
  including **22 in space**, and **67 NPC profiles** from the installed build-3662168 catalog.
- The solution build passed in 29.95 seconds with zero warnings and errors. The epic manifest and mission audit regenerated
  deterministically. All **19** mission content checks passed in 0.75 seconds.
- The exact native delivery and analyzer tests covered one-time cargo deposits, gate or objective progress,
  checkpoint reopen, and a single reinforcement spawn.
- The exact `EpicArcProgressionTests.BranchSettlementSurvivesCheckpointAndReplaysOnlyAfterNinetyDays` case passed
  in 11.14 seconds. The final filtered run covered epic arcs, career agents, the agent directory, mission protocol,
  ordinary chains and gates, hacking, and focused mining and salvage cases. It passed **165/165** in 153.14 seconds
  with no skips. The full filter and TRX are in `artifacts/epic-arc-missions-20261122`.
- Formatting, documentation link checks, and `git diff --check` passed.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Career agent chains — November 22, 2026

Eden admits all **180 career stages** for the **100 active career agents** in build 3662168. The five divisions
each have four empire variants, for **20 authored sequences**. The build's mission audit now admits **688 of 2,892**
records. [Playable objectives](../missions.md#career-agents) · [Complete catalog audit](../data/mission-support-3662168.csv)

### Source evidence

The exporter reads the exact agent assignments from `client/npccharacters.agent.storyLineMissions` and orders them by the
stage in `sde/missions`. It checks the expected cardinality at the agent, sequence and stage levels. The pinned mission,
dungeon and blueprint records supply station contacts, topology, item quantities, rewards and available blueprint recipes.
The original archive used for the client call checks has SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

| Division | Reviewed report |
| --- | --- |
| Enforcer | [Cash Flow for Capsuleers, oldid 215464](https://wiki.eveuniversity.org/index.php?title=Enforcer_(Career_Agent)&oldid=215464) |
| Soldier of Fortune | [Ten training missions, oldid 224310](https://wiki.eveuniversity.org/index.php?title=Soldier_of_Fortune&oldid=224310) |
| Explorer | [Five training missions, oldid 221957](https://wiki.eveuniversity.org/index.php?title=Explorer&oldid=221957) |
| Industrialist (Entrepreneur) | [Balancing the Books, oldid 214335](https://wiki.eveuniversity.org/index.php?title=Industrialist_(Entrepreneur)&oldid=214335) |
| Industrialist (Producer) | [Making Mountains of Molehills, oldid 229156](https://wiki.eveuniversity.org/index.php?title=Industrialist_(Producer)&oldid=229156) |

The older EVE.js 261108.1 comparison includes career content pack 1.4.4, `careerAgentMissions.js` SHA-256
`bf8a9180bc9a9753d9a39f621271900c8ed93edd088e8dd5f1d08c66b6eb042e`, and `careerAgentChains.json` SHA-256
`ceb0fd7e10dd61d67a98a9e3831e5f6577623366c00136d3c54078d1a7efd3d0`. It corroborates encounter roles and progression.
The pinned catalog supplies Eden's bindings.

### Career mission dialog setting

The stock Window Manager sends `machoNet.SetGlobalConfigValue` with keyword `key='new_mission_giver_enabled'` and
`value='0'` or `value='1'`. Eden accepts these exact settings from an authenticated Programmer. `0` switches
eligible agent conversations to `AgentDialogueWindow` and `1` selects `MissionGiver`. Both presentations use the
existing bound mission calls and resident progression. The stock default is `1`. Eden checkpoints overrides,
returns them in the login challenge and `machoNet.GetGlobalConfig`, and sends `OnGlobalConfigUpdated(key, value)`
after a committed change to authenticated sessions. A successful request returns Python `None`.

Pinned `eve/devtools/script/windowManager.pyj` SHA-256 `f45a60c741d6316c5388221179929d17c75ffe6256a7dacc27fe78bbf2505d24`
identifies the two keyword arguments. Pinned `carbon/common/script/net/machoNet.pyj` SHA-256
`9440f1f4827f27fa955f727d3f9d086f6f129f8cbe5e054942ffdc07b18aef6f` supplies the native event and defines the cluster
setter's service and administrator privileges. `agents.pyj` selects the presentation and `evemissions/client/ui/missiongiver.pyj`
uses `OldMissionController` for offers and objectives. EVE.js 261130.2 `machoNetService.js` SHA-256
`6f12949ada730b2798226b1f451b332d7f98dfaad4f30fbd43f9548a57ca1be9` corroborates the notification. [Career Agents](https://wiki.eveuniversity.org/Career_Agents)

**Automated validation.** The exact `MissionDialogStyleTests.ProgrammerChangesCareerDialogPresentationForIdleSessionsAndCheckpoint`
and `MachoNetReadTests.ClusterIdentityTimeAndVersionUseNativeValuesInBothSessionPhases` cases, plus `PilotLoginTests`,
passed **9/9** in isolation. The build took 18.11s and the tests took 28.63s.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

### Resident progression and client calls

- Turn-in applies the objective, item and ISK rewards, standings, and next offer in the same resident transaction.
  Checkpoints retain chain position, site progress and issued gifts. Career completions grant personal rewards, no LP,
  and no ordinary storyline credit. The last stage grants the catalog's direct 1.5% faction increase.
- The client primes `agentMgr.GetCompletedCareerAgentIDs` with a list of IDs and receives an integer-keyed Boolean
  dictionary. Entries become true after completing that agent's terminal stage. Briefing and detail dictionaries use
  None for an indefinite expiry, and journal row tuples use zero. The conversation hides the request action for a
  closed chain.
- The module lessons require the correct owned target and a valid tackle activation or a paid remote repair cycle.
  The approved loss objectives settle through ship-loss persistence. Training ore, salvage and hacking use the native
  mining, salvager and analyzer paths. The civilian shuttle copies use pinned manufacturing recipes.
- The Explorer entry point uses the normal scanner. Data, relic and gas sites require 100% probe resolution. The
  agent tracker supplies the proof and next steps without a warp bookmark that bypasses scanning. The gas pocket
  uses the reusable key; the data and relic proofs require a successful analyzer board.

Eden authors encounters and triggers for these objectives using the reported roles, catalog objects and native modules.
Enforcer uses cleared waves to advance part seven. Its scripted antagonist escape, recurring gate damage,
optional contraband and some NPC reactions are omitted. The warehouse stage requires destruction of the warehouse.
Soldier of Fortune accepts clearing the entire enemy fleet as an alternate completion in the second ship-loss lesson.
Concurrent ship damage can delay an electric-cloud pulse. Explorer uses a short, repeatable training board, grants
sixteen core scanner probes, and omits Rulie's speech and optional gas harvesting. Career ISK payouts use Eden's
mission reward rules. Blueprint copies have the observed ME 5 and TE 2 and their catalog run counts.

### Automated validation

- `dotnet restore --artifacts-path artifacts/feature-tests` and `dotnet build --no-restore --artifacts-path artifacts/feature-tests`
  passed. The solution build took 12.04 seconds with zero warnings and errors.
- `Test-Feature.ps1` passed the exact
  `FullyQualifiedName=Eden.Protocol.Tests.Agents.CareerMissionTests.SoldierRetriesTheFailedStageAfterDowntimeWithItsCompletedPredecessor`
  filter in 12.11 seconds, including rejection before 11:00 UTC and acceptance of the same stage at downtime.
- The final filtered run passed **195/195** in 100.48 seconds with no skips. It covered all four career test classes,
  ordinary mission chains, protocol and structure objectives, agent directory, hacking and probes, and exact ordinary
  mining, salvage, tackle, remote repair and Guristas Score cases. The results and exact filter are under
  `artifacts/career-agent-missions-20261122`.
- Regenerating the career manifest, fixture and audit admitted 180 career definitions and kept the 446-definition
  ordinary manifest byte-identical. The mission content Python suite passed **19/19** in 0.44 seconds.
  `Format.ps1 -Check`, local documentation links and `git diff --check` passed.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Mission gap expansion — November 22, 2026

The build-3662168 audit now admits **508 of 2,892** catalog mission records. This milestone adds **55** playable definitions
and accounts for **16** existing militia encounters previously missing from the admitted total of 437. Nine ordinary security
missions join the manifest. Paragon and research offers have their own catalog admission and stay out of ordinary
agent rotations. The [content guide](../missions.md) describes the playable flows and the [audit](../data/mission-support-3662168.csv)
records the remaining blockers. Career, epic-arc, non-Data-Center COSMOS, Anomic, and level-five combat still need
separate mission content or lifecycles.

### Content and client evidence

| Family | Mission IDs | Source revisions |
| --- | --- | --- |
| The Score | 2391, 2407, 2416, 2449, 2470 | EVE University oldids 192048, 209646, 192046, 192055, 223423 |
| The Roving Rogue Drones and The Drone Infestation | 1237, 1214 | EVE University oldids 203054, 230772 |
| Smuggler Interception | 2542, 2546 | EVE University oldids 231043, 191943 |
| Mineral Acquisition and The Special Delivery | 2792–2795, 2804 | EVE University oldids 213371, 213400 |

The older EVE.js 261108.1 security packs, level one 1.1.10 and levels two and three 1.1.9, provide a second comparison.
Eden uses the report's required groups for The Score and both reported transports for Sansha Smuggler Interception.
The pinned dungeon records supply the layouts, gate and structure IDs. Level-two Drone Infestation still needs a
verified trigger for its optional reinforcement. [The Score level-three report](https://wiki.eveuniversity.org/index.php?title=The_Score_(Guristas_Pirates)_(Level_3)&oldid=223423)

Paragon uses the 41 build-3662168 `HeraldryMission` records for a single packaged hull with no standing reward.
The other 37 Heraldry records request ammunition, a singleton hull, or grant standing rewards. The twelve pinned
IRIS identities use agent type 13 and corporation 1000419. Eden quotes the authored clone-grade amount when the offer
is created, then uses that saved amount at turn-in. Completion atomically consumes the hull, credits personal and
eligible corporate EverMarks, retires other active IRIS offers, and starts a character-wide 23-hour cooldown. The
wallet uses the existing loyalty balance and `OnLPChange` / `OnCorpLPChange`. [CCP Paragon patch notes](https://www.eveonline.com/news/view/patch-notes-version-20-10) ·
[CCP corporation EverMarks](https://www.eveonline.com/news/view/feedback-and-iteration-factional-warfare) ·
[EVE University Paragon report](https://wiki.eveuniversity.org/Paragon)

The original `code.ccp` SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
`evemissions.client.mission` renders type-13 loyalty points as EverMarks. The stock Agent Finder uses the existing
directory type, the journal uses `UI/Agents/MissionTypes/Heraldry`, and `Agents.GetAgentTimers` calls the bound
`GetReplayTimestamp(characterID)`. Eden returns the saved absolute replay deadline there and the remaining ticks
in the conversation's `missionCantReplay` field. `offer_removed` retires the other dialogs and refreshes the journal.
EVE.js `agentMgrService.js` and its EverMarks wallet modules were checked for comparison. The pinned archive owns
the dialogue and replay wire contract.

The same archive's `agentDialogueUtil.GetMissionObjectiveHTML` reads numeric `researchPoints` and rounds only for display.
The stock journal appends research rows on a scoped refresh. Eden follows the scoped mission event with a full research
journal invalidation so the project list and mission tracker both refresh. The five templates run through all 244 pinned
level-one through level-four R&D agents. The courier uses the existing station route with a nearest-reachable-station
fallback where necessary. Podion's two agents use Futzchag, two jumps away. The alternating assignments and deterministic
12–23-hour delay are Eden policy. [Scheduled invitation mail](#scheduled-research-mission-invitations--november-29-2026)
was added later. EVE.js `researchRuntime.js` comparison SHA-256
`d6e8e398bb3ff9ba1f0711ba86ba1dcca4707cd935d287c9760a8a8bdd0c6ee8`.
[Research missions report](https://wiki.eveuniversity.org/index.php?title=Research_missions&oldid=216855)

### Standing settlement

Regular mission quits and accepted expirations apply direct agent and corporation losses once. Declining is free when
four hours have elapsed since that agent's last free decline. A repeat decline within the window applies a smaller loss.
Offered missions can expire without a loss. The pinned `AgentDialogueWindow.GetMissionTimeText` consumes `-1` for the
generic decline warning and positive remaining ticks for the countdown. The ordinary penalty baseline comes from
two recorded Tranquility outcomes in the EVE.js build-3396210 reference. Eden uses **4.08959% agent / 0.35054%
corporation** for quit and accepted expiry, and **1.74096% agent / 0.14922% corporation** for repeat decline, applied
toward −10. These are Eden-wide baselines based on Gone Berserk (2504) and The Disgruntled Employee (921).
Paragon and R&D closures carry no direct penalty. Militia keeps its separate rules.

Standard storyline faction gains also apply capped, single-hop derived changes. Eden uses the incoming relationship
toward the issuing faction, the pinned faction `sizeFactor` ratio, and a cap in the direction of change. The 390
relationship rows came from the factual Tranquility `standingMgr.GetNPCNPCStandings` cache recorded in the EVE.js input dated August 22, 2026.
The local EVE.js input was `tools/DatabaseCreator/staticTables/npcStandingsAuthority/data.json`, SHA-256
`63d9b8146a3fa07f79ed01e721160bcd835b18483f16218f761add0166501b3e`. Eden's pinned `client/factions` SHA-256 is
`43fd274f2f85f8a221dff3f21dcd30dcfc6d8939b2f6124a1a145f68c52f8dfb`. The separate
[storyline failure policy](#storyline-failure-standings--november-29-2026) covers accepted storylines.
The pinned standing history uses event types 74/75 for failure/decline and 82/83 for derived
changes. New direct mission transactions put the mission-name localization ID in `int_1`, as consumed by
`eveFormat.FmtStandingTransaction`. [CCP standing mechanics](https://support.eveonline.com/hc/en-us/articles/203217152-Standings) ·
[EVE University derived standings](https://wiki.eveuniversity.org/NPC_standings#Derived_standings)

### Automated validation

The solution build passed with zero warnings or errors. The catalog setup, formatting policy, and mission admission
suites passed 36 Python checks. CSharpier checked 3,073 files and the 140-character policy passed.

The integrated filter selected the `Eden.Protocol.Tests.Agents` namespace, `MilitiaMissionTests`,
`CorporationLoyaltyTests`, `LoyaltyWalletServiceTests`, and `CharacterInteractionHistoryTests`. It passed 890 of 892
cases in 845.09 seconds. Both failures came from the existing Blockade replay. The suite ran before the replay fixture
and expiry-notification follow-ups, which were validated separately below.

The exact Blockade departure method reproduced both inherited failures on `2ae11e20`. The non-resident variant
called resident-only warp, and the resident fixture lacked its pinned warp capacitor profile. The replay now uses
the resident world and the existing capacitor fixture. Its exact method passed in 11 seconds.

The final expiry follow-up ran 20 cases in 81.02 seconds with
`MissionStandingTests.AcceptedFailureSettlesDirectStandingsOnceAcrossCheckpoint`, `ParagonMissionTests`, `MissionTrackerTests`,
`MilitiaMissionTests.DecliningAndExpiringCountOnlyOncePerMission`, and
`DataCenterMissionTests.EveryTerminalStatePermanentlyClosesTheAssignmentAcrossCheckpoint`. It checks closure through
the existing read paths and verifies that journal-triggered standing losses publish after the resident commit.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Turn in a packaged hull to IRIS and open a second IRIS conversation to check the shared cooldown and EverMarks wallet.
- Start an R&D project and complete Mineral Acquisition. Confirm the journal and project balance refresh together.
- In the level-three Guristas Score, clear the first combat pocket and confirm the gate and radio-telescope objective.

## Level-three Blockade variants — November 23, 2026

Four more Blockade missions now use the five-wave runtime in their build-3662168 pockets. Required kills are
specific reinforcement triggers and the final objective. Other defenders can survive. Tower types and anchors
come from the catalog.

| Mission ID | Faction | Dungeon / room | Fixed tower type | Final objective |
| --- | --- | --- | --- | --- |
| 2933 | Angel Cartel | 1944 / 12174 | 17606 Minmatar | One Gistatis Tribunus |
| 2934 | Guristas | 1946 / 12189 | 17612 Caldari | Five Pithatis Death Dealers or Revolters |
| 2935 | Sansha | 1947 / 12188 | 17609 Amarr | One Centatis Daemon |
| 2937 | Blood Raiders | 1945 / 12179 | 17609 Amarr | Five Corpatis Exorcists or Phantoms |

The [Angel report](https://eve-survival.org/?wakka=Blockade3an) identifies an opening destroyer, a singleton
battlecruiser in each following wave, and the Tribunus as the objective. The roster stays within the ranges in
[University revision 205299](https://wiki.eveuniversity.org/index.php?title=The_Blockade_(Angel_Cartel)_(Level_3)&oldid=205299).
Eden designates one reported destroyer and presents Legionnaire, Praefectus, and Tribunus as the three singleton
battlecruisers. The report's Gistatis Seizer spelling resolves to no catalog type, so the second reinforcement
uses another listed alternative, Praefectus.

The [Guristas report](https://eve-survival.org/?wakka=Blockade3gu) names the first trigger, Pithior Renegade.
The next three are selected by highest pinned bounty among the reported battlecruisers: Pithatis Assassin,
Death Dealer, and Assassin. Both that report and
[University revision 214891](https://wiki.eveuniversity.org/index.php?title=The_Blockade_(Guristas_Pirates)_(Level_3)&oldid=214891)
require five battlecruiser kills in the last wave. The third reinforcement uses the existing 100 km placement
hint for a Blockade wave without a reported distance.

The [Sansha player reports from October 2009 and September 2010](https://eve-survival.org/?show_comments=3&wakka=Blockade3sa)
record Centior Devourer, Centatis Wraith, Centatis Devil, and Centatis Wraith as the triggers. The later pilot
recorded completion with three of four final Centatis Daemons still alive. Eden designates one of those four.
The roster follows the 2009 report, resolving its unqualified Enslaver to the native Centii Enslaver. The
main report gives distances for the room, represented by the midpoint where it lists two different group distances.
The university page title says level three, but its level field says four.

The [Blood Raider report](https://eve-survival.org/?wakka=Blockade3br) names Corpior Devoter, Corpatis Fanatic,
Corpatis Fanatic, and Corpatis Shade as its reinforcement triggers. The first reinforcement follows
[University revision 191981](https://wiki.eveuniversity.org/index.php?title=The_Blockade_(Blood_Raiders)_(Level_3)&oldid=191981),
which lists one Fanatic separate from the other battlecruisers. The University report also identifies the final
battlecruiser group as the completion requirement.

The compared EVE.js security pack targets older builds, recorded in [the earlier layout comparison](#mission-layout-corrections--november-9-2026).
Eden binds the reports to its own catalog. Upper reported counts and deterministic alternatives select one
example per mission. Rare enemies and asteroid traps remain future work. The Serpentis reports leave the final objective and one
reinforcement trigger ambiguous. That variant and the DED twins remain blocked.

**Automated validation:** Tool and solution restore and a warning-free solution build passed (24.62 seconds).
The exact `BlockadeVariantsSpawnEachReinforcementOnceAndFinishOnReportedTargets` filter passed seven tests in 32.23 seconds.
Each case defeats only the four triggers and checked final targets. The first expanded theory exposed a test
assumption about ordinary escort flags in lower-level cases. It now checks the explicit completing leader when
present and the required final group otherwise.

The affected mission matrix passed 23 tests in 41.33 seconds after a 4.73-second build. Its filter combined:

```text
FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionEncounterTests
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.BlockadeVariantsSpawnEachReinforcementOnceAndFinishOnReportedTargets
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionLayoutTests.EveryExistingMissionRetainsNativeSceneryAndRoomLocalSpawnAnchors
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionSpawnClearanceTests.EveryCombatWaveAndHullVariantSpawnsOutsideSolidScenery
```

Nineteen mission compiler, eight catalog setup, and nine formatting policy tests passed. Formatting verification
and byte-for-byte regeneration passed. The audit admits 922 of 2,892 records.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Verify that the level-three Guristas objective completes only when the fifth
battlecruiser in the last wave dies, with earlier defenders still present.

## The Blockade variants — November 23, 2026

Three Security missions now bind reported reinforcements to their single build-3662168 pockets. One designated
ship in each of the first four waves advances the encounter once. The final leader completes the objective even if
the tower and earlier defenders survive. Fixed towers retain their catalog positions. All three are ordinary combat
offers.

| Mission ID | Variant | Dungeon / room | Fixed tower type | Reinforcement triggers in order | Completion target |
| --- | --- | --- | --- | --- | --- |
| 2925 | Guristas level 1 | 1940 / 12183 | 17608 Gallente | Pithi Plunderer or Wrecker, Infiltrator, Despoiler or Saboteur, Saboteur or Despoiler | Pithi Plunderer |
| 2926 | Sansha level 1 | 1941 / 12184 | 17606 Minmatar | Centii Plague, Ravener, Savage, Slavehunter | Centii Plague |
| 2940 | Guristas level 2 | 1956 / 13988 | 17612 Caldari | Pithior Nihilist, Pithum Silencer, Pithum Silencer, Pithum Ascriber | Pithum Eraser |

The selected examples come from dated EVE-Survival reports and their indexed EVE University counterparts. For Guristas L1,
the [2017 report](https://eve-survival.org/?wakka=Blockade1gu) gives named triggers and completion.
[University revision 191985](https://wiki.eveuniversity.org/index.php?title=The_Blockade_(Guristas_Pirates)_(Level_1)&oldid=191985)
shows a smaller third wave, consistent with variation between runs. For Sansha L1,
[University revision 191987](https://wiki.eveuniversity.org/index.php?title=The_Blockade_(Sansha%27s_Nation)_(Level_1)&oldid=191987)
corroborates the five-wave example. The [Survival report and observations](https://eve-survival.org/?show_comments=3&wakka=Blockade1sa)
identify the final Plague and describe the pocket as normal space. For Guristas L2, the
[Survival report](https://eve-survival.org/?wakka=Blockade2gu) names the unique example's triggers.
[University revision 193403](https://wiki.eveuniversity.org/index.php?title=The_Blockade_(Guristas_Pirates)_(Level_2)&oldid=193403)
identifies the objective as the leader, the final example's only cruiser. Native type names correct spelling in both reports.
Eden uses one reported sequence per variant and its existing placement hints where later waves lack distances.

The local EVE.js level-one security pack marks the compared templates as provisional. Its release and fingerprints are
recorded in [the earlier layout comparison](#mission-layout-corrections--november-9-2026). The report and pinned catalog
define these additions. Mission 2924 retains its original Eden Guristas reconstruction in the Angel-tagged dungeon
1938 so outstanding offers keep their original encounter. The native Angel roster for that ID needs a save-compatible
transition. The other blocked Blockade IDs, including the DED twins, remain outside this batch. Mining-triggered
hazards, optional rare spawns, and structure loot still require separate gameplay support.

**Automated validation:** Tool and solution restore and a warning-free solution build passed (24.42 seconds).
The exact `BlockadeVariantsSpawnEachReinforcementOnceAndFinishOnTheLeader` filter passed 3 tests in 13.81 seconds.
The final focused run passed 19 tests in 24.02 seconds after a 7.15-second build, with the following clauses:

```text
FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionEncounterTests
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.BlockadeVariantsSpawnEachReinforcementOnceAndFinishOnTheLeader
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionLayoutTests.EveryExistingMissionRetainsNativeSceneryAndRoomLocalSpawnAnchors
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionSpawnClearanceTests.EveryCombatWaveAndHullVariantSpawnsOutsideSolidScenery
```

The initial expanded run exposed a stale admitted-count assertion in the layout test, corrected in the final run.
Nineteen mission compiler, eight catalog setup, and nine formatting policy tests passed. Formatting verification and
byte-for-byte regeneration of the mission manifest, audit and fixture passed. The audit admits 918 of 2,892 records.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Run one of the new Blockade variants and confirm that killing only the four triggers
and final leader completes the objective while the stasis tower remains active.

## Bounded mission site placement — November 22, 2026

The offer builder multiplied the global mission sequence by 10 billion metres on two axes. At sequence 95,202 the
regression fixture placed the new site about 8,997 AU from its nearest celestial. New dungeons cycle through a fixed
three-dimensional set of slots within 0.1 AU of an anchor in the mission's system. The catalog supplies the first
planet, then the first available celestial or station, with the system origin as a fallback. Militia missions use
their war-zone destination for this lookup. The offer saves its coordinates once for its bookmark, warp and rooms.

EVE.js `server/src/services/agent/agentMissionRuntime.js` (`F9039040331E109B166E9E73D916E11B58C16F13B652D40BA1FA0C4838DAF7FA`)
also derives a bounded offset from a destination-system celestial. Eden's spacing and limit are server policy.
The pinned build 3662168 `WarpToBookmark` disassembly shows the client forwarding the mission location to `WarpToLocation`.
The local catalog audit found celestial anchors in 8,089 systems, with the farthest selected anchor 45.28 AU from its
system origin. EVE University documents the warpable location in the assigned system.
[EVE University security missions](https://wiki.eveuniversity.org/Security_missions)

### Automated validation

`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionProtocolTests.LargeWorldMissionSequenceKeepsNativeBookmarkNearSystemCelestialAcrossCheckpoint`
reproduced the distance on the old code, then passed in 8.46 seconds. It exercises offer creation, acceptance, the native
journal bookmark and the resident checkpoint/reopen path. The militia mission test checks placement beside a planet
in a different system from the agent.

The solution build passed. The targeted filter passed 99 cases in 1 minute 21 seconds across `MissionProtocolTests`,
`MissionGateTests`, `MissionEncounterTests`, `MiningMissionTests`, `MilitiaMissionTests`, `MissionChainTests` and
`MissionPersistenceTests`. The catalog setup and formatting policy suites passed 17 Python checks.
The formatter encountered archived dependency files in the ignored `.artifacts` tree. A rerun with that tree
excluded passed CSharpier and the line-width check.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

Request a new security mission and check its bookmark distance from the surrounding celestials.

## Data Center family and one-time space agents — November 15, 2026

This milestone implements a complete native family through shared capabilities: **50** Keeping Crime In Check
definitions, **57** agent assignments and all **50** required criminal-tag types. The supported pool becomes
**437 admitted / 2,455 blocked**. These add to the existing 387 definitions; no prior admission is removed.

The [University Data Centers guide, revision 224297](https://wiki.eveuniversity.org/index.php?title=Data_centers&oldid=224297)
describes one-time tag exchanges, standing requirements, pirate-tag acquisition and public beacons. Exact agent IDs,
levels, assignments, hulls, systems, tag IDs/quantities and local geometry come from build-3662168
`npccharacters.agent.storyLineMissions`, `agentsinspace`, `missions`, `dungeons` and item types. The compiler admits
the entire 50-definition family together, validates all 57 single-mission Event-agent bindings and all five
ten-grade tag families, and rejects changed scripts, rewards, deadlines, types or ambiguous geometry. Five Copper
definitions require three tags; the other 45 require twenty. Multiple Copper agents share definitions without
sharing a pilot's one-time eligibility. Remaining trade templates retain 405 content/lifecycle blockers plus the
level-five reward-policy blocker.

`FixedAgentIds` is an explicit catalog binding. Fixed offers are excluded from ordinary and sixteen-completion
storyline pools. The Event-agent service selects only its assigned profile and revalidates the native assignment
at mutation boundaries. Request/accept/complete use the resident owner. Saved mission rows themselves establish
the durable one-time lifecycle: completion, decline, quit, offered expiry and accepted expiry all prevent another
offer from that agent, including after checkpoint/reopen. Concurrent requests share one saved offer and concurrent
turn-ins settle once. Foreign-agent profiles and fleet reward sharing are rejected. There is no new world table,
schema migration or SQL gameplay fallback.

Agent information advertises the service and its current availability. Effective standing gates are 0/1/3/5 for
levels one through four under existing skill and clone-grade rules. Offers retain existing Eden ISK/direct-standing
and six-hour bonus policies, with zero LP and no ordinary storyline-counter increment. These are explicit Eden
reward amounts; the native tag records do not supply the hidden payout tables. Derived standing changes and
failure-standing penalties remain unimplemented, as distinct from the permanent one-time closure now enforced.
Other COSMOS, career, epic-arc and specialized agent lifecycles remain blocked.

The directory now uses the supported agent's actual in-space system and no station location. `AgentSpaceLocation`
carries its native hull and room offset. Cached system geometry publishes named agent contacts and deduplicated
public Data Center beacons; agent slim items carry `charID` and `corpID`. Location/header/fetch replies reference
the agent contact rather than its unrelated catalog home station, and the tracker recognizes return to the ship.
Requests, acceptance and turn-in require the same system and at most 2,500 m from the agent hull surface. Exact
local room coordinates are retained relative to each native beacon. The client omits the server's public dungeon
placement; Eden uses the stable origin `(PlacementOffset * dungeonId, PlacementOffset, 0)` shared by all visitors.
No mission dungeon or private bookmark is fabricated for these tag exchanges.

Acceptance supplies no tags. Only personally owned, packaged stacks in the active ship's Cargo Hold qualify.
Remote station hangars, foreign cargo and other ships cannot satisfy an in-space turn-in. Exact quantities are
consumed atomically with rewards and closure, while excess remains. Existing station trade behavior is preserved.

The acquisition path is implemented, rather than requiring administratively spawned objective items. Resident
ordinary pirate wreck settlement adds a deterministic, explicit Eden tag roll: 25% chance of one matching-faction
tag, with two grades per hull class (Copper/Bronze frigates through Platinum/Diamond battleships). All fifty types
resolve directly from native mission objectives and catalog names. Commander and unrelated-faction paths retain
their existing behavior; rogue drones supply no criminal tags. Catalog lookup is shared and cached, and tag
creation participates in the existing fatal-combat/wreck transaction and checkpoint. CCP's private drop weights
are not claimed or copied, and no offline SQL implementation is added.

Compared the local evejs `server/src/services/agent/agentAuthority.js` in-space directory normalization (SHA-256
`b8de1a11f2c33906e80801e3bb660ea8f5181c2aa3bec293ff6c0cab06d961e3`; snapshot has no Git metadata), which also
distinguishes an agent's actual space system from its source home station. Eden uses independently implemented
typed catalog records, static contacts and resident lifecycle rules. Consulted unchanged
[Carbon Blue Marshal.cpp at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp)
for existing instance/dictionary serialization; no codec, transport or Destiny format changed. Native rendering
and interaction remain unverified until maintainer testing.

The generated fixture contains 945 types and 5,619 source records, plus the native Data Center system geography.
The optional typed geography fixture fields leave other feature fixtures unchanged. Tests exercise the real
resident service, protocol boundaries, pirate destruction, wreck looting and reopened checkpoints.

**Automated validation:** Required ordered checks passed in **629.04 seconds**: tool and solution restore,
solution build with zero warnings/errors, **1,017/1,017** affected .NET cases (9 minutes 56 seconds), eight catalog
policy cases, nine formatting policy cases, nineteen mission-content cases and formatting verification across
2,309 files, including the 140-character policy. The exact final .NET filter was:

```text
(FullyQualifiedName~Eden.Protocol.Tests.Agents|FullyQualifiedName~Eden.Protocol.Tests.Loot|FullyQualifiedName~Eden.Protocol.Tests.Combat.RegionalNpcTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.TypedFlightTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.StaticSceneFrameTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.DungeonObjectGeometryTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.AgentDirectory|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.AgentDirectoryServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.IncrementalCheckpointTests)&FullyQualifiedName!~FailedAgentRemovalRollsBackEarlierPlayerContactDeletionInTheSameBatch
```

The initial exact feature filter was
`FullyQualifiedName=Eden.Protocol.Tests.Agents.DataCenterMissionTests.EveryDataCenterMissionUsesItsNativeAssignmentAndPaysOnceAcrossCheckpoint&DisplayName~1752`.
The final matrix covers every definition and all 57 assignments, terminal states and reopen, range/system/cargo
rejections, native headers/objectives/slims, standing boundaries, stale or forged assignments, concurrent requests
and turn-ins, separate Copper agents, all fifty obtainable tag types and real pirate destruction/wreck looting
across all five factions. The fixture now includes native system geography needed for in-space protocol sessions.

An earlier broad selection was interrupted after the old pool expectation included fixed-agent profiles in rotating
storyline pools. Its corrected expected set preserves the cold-load checks and explicitly excludes fixed bindings;
the affected lookup, standing and assignment checks subsequently passed **22/22**. Another broad selection was
interrupted on `AgentDirectoryTests.FailedAgentRemovalRollsBackEarlierPlayerContactDeletionInTheSameBatch`.
The exact method also fails on unchanged main **25cb01f2**: it expects `SqliteException`, while EF returns
`DbUpdateException` wrapping the same forced SQLite failure (zero passed, one failed; build 8.98 seconds, test
invocation 5.57 seconds). Its baseline TRX is
`artifacts/feature-tests/results/bb201d86a97b48499fc776d134a4303e/tests.trx` in the main checkout.
Only that unrelated pre-existing offline test is excluded from the final filter. No result totals are claimed for
the interrupted selections, and no SQLite gameplay implementation or fallback test was added.

Runtime manifest, audit and fixture re-export identically after newline normalization. All prior 387 mission
definitions, 818 type values and 4,860 source-record values remain unchanged; additions are 50 definitions,
127 types, 759 source records and 12 systems. All 2,892 audit IDs remain, with exactly fifty new admissions.
Documentation links, encoding/newlines and `git diff --check` passed. The final TRX is
`artifacts/feature-tests/results/data-center-family/data-center-family.trx`. No full .NET suite was requested or run.

Integration with main **25cb01f2** preserves its site-discovery and identity-query optimizations without source
conflicts. Only the protocol index needed manual resolution; both milestone links remain. Required ordered
integration checks passed in **100.67 seconds**: tool/solution restore, zero-warning/error solution build,
**145/145** .NET cases (1 minute 7 seconds), the same 8/9/19 Python cases and formatting verification across
2,313 files. The filter ORed `FullyQualifiedName~Eden.Protocol.Tests.Agents.<selector>` for `DataCenterMissionTests`,
`FixedAgentRuleTests`, `MissionCatalogLookupTests`, `MissionChainTests` and `MissionTradeTests`, plus
`FullyQualifiedName~Eden.Protocol.Tests.Persistence.<selector>` for `IncrementalCheckpointTests`,
`ResidentIdentityMaximumTests` and `AgentDirectoryPerformanceTests`,
`FullyQualifiedName~Eden.Protocol.Tests.Exploration.SiteHistoryPerformanceTests`, and
`FullyQualifiedName~Eden.Protocol.Tests.Combat.SiteHistoryFrameTests`.
An additional RPC regression completes the exchange through native `DoAction`, verifies inventory, wallet,
standing and mission notifications, and rejects replay without emitting duplicate notifications. Its exact
initial filter was
`FullyQualifiedName=Eden.Protocol.Tests.Agents.DataCenterMissionTests.NativeSpaceAgentActionsPublishCargoWalletAndStandingNotificationsOnlyAfterOneSettlement`
(one case passed, build 23.84 seconds and test invocation 7.31 seconds).
Both final TRX reports are retained in the main checkout under
`artifacts/feature-tests/results/data-center-family/` and `artifacts/feature-tests/results/data-center-integration/`.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Warp to a Data Center beacon and inspect the named agent's header and fetch objective;
loot matching pirate tags and turn them in once, then reopen the conversation.

## Resident trade objectives and item rewards — November 15, 2026

Trade missions are a 460-definition gap: 443 `StorylineTradeMission`, five `GenericStorylineTradeMission`, and four
each of `BasicTradeMission`, `ResearchTradeMission` and `EpicArcTradeMission`. This milestone implements reusable
player-sourced trade objectives and one quoted normal packaged item reward, under the resident owner, then admits
the four level-one through level-four Materials For War Preparation storylines. Other agent lifecycles, scripted
objectives, blueprint copies and timed item rewards are not inferred or admitted by this capability change.

| Mission | Level | Exact native cargo | Quoted implant alternatives |
| --- | --- | --- | --- |
| 15553 | 1 | 1,000 Veldspar, type 1230 | 13283, 13284, 13285, 13287, 13286 |
| 15554 | 2 | 1,500 Scordite, type 1228 | 14295, 14297, 14296, 14298, 14299 |
| 15555 | 3 | 10,000 Omber, type 1227 | 9899, 9941, 9942, 9943, 9956 |
| 15556 | 4 | 8,000 Kernite, type 20 | 10216, 10208, 10212, 10221, 10225 |

Gameplay sources: [Materials For War Preparation, revision 229167](https://wiki.eveuniversity.org/index.php?title=Materials_For_War_Preparation&oldid=229167)
supplies levels, ore quantities and implant grades; [missions](https://wiki.eveuniversity.org/Missions) distinguishes
player-sourced trade from courier cargo and describes the storyline threshold. Five attribute families resolve by
exact name to the pinned group-745 Attribute Enhancers above. The native reward has quantity one but omits its type,
so a uniformly selected member of the sourced grade family is explicit Eden selection policy, not a recovered CCP
weighting table. The exporter verifies each cargo, template, seven-day lifetime, reward shape and absence of extra
scripts before admission. Unrecognized changes fail export.

The normal storyline counter chooses these through the existing level/faction, nearest eligible agent and supplier
rules. A level-one storyline agent inherits the completed mission level. Offer creation selects and saves the item
type and quantity. Existing offer rotation, ISK/direct-standing and six-hour ISK bonus rules apply; these are Eden
policy, beyond the report's item reward. Storyline LP remains zero and derived faction changes remain unimplemented.

Acceptance supplies no objective cargo. Completion requires docking at the agent's station and personally owned,
packaged ore from the active Cargo Hold or that station's personal Hangar. It combines eligible stacks, consumes the
exact quantity, preserves excess and rejects foreign owners/stations, nested items, specialized holds, singleton
lookalikes and other ore types. The resident transaction grants the saved implant to the issuing pilot's station
hangar together with cargo consumption, currency, standing and mission closure. Ordinary stack merging applies;
item rewards belong to the issuing pilot even when currency rewards are shared. Decline, quit and exact expiry
cannot grant an implant. A late turn-in after the ISK bonus window still receives the normal implant and base ISK.
Failed inventory allocation rolls back all settlement, and stale/concurrent actions cannot pay twice.

World version **169** adds `ItemRewardTypeId` and `ItemRewardQuantity` with zero defaults. The resident immutable row,
relational projection and load/capture mappings include both fields. Legacy offers retain no invented item reward,
and migration is idempotent. New trade/item-reward mutation requires the resident world; no SQL gameplay fallback
is added. Positive saved quotes survive offer reads, acceptance and checkpoint/reopen without rerolling.

Inert inspection of build-3662168 original `code.ccp` (SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`) checked
`eve/client/script/ui/station/agents/agentDialogueUtil.pyj`: `_ProcessObjectiveEntry` consumes fetch as
`(dropoffOwnerID, dropoffLocation, cargo)` and `GetMissionObjectiveHTML` consumes normal reward triples
`(typeID, quantity, extra)`. `appConst.pyj` publishes `UI/Agents/MissionTypes/Trade` and `StorylineTrade` labels.
Replies use those existing forms, no acceptance gifts, no dungeon entries/bookmarks and the agent station as the
trade keyword destination. Tracker states use existing `MissionFetch`, `TransportItemsPresent` and
`AllObjectivesComplete` forms; no mining or combat objective is fabricated for trade. No client code was executed
or game launched. Consulted unchanged [Carbon Blue Marshal.cpp at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp)
for tuple/list preservation; no Blue, transport or Destiny codec changes were needed.

The local evejs snapshot has no Git metadata. Compared `agentMissionRuntime.js` (SHA-256
`f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`) for fetch/present/complete state and native
reward display boundaries, and `missionRewardSettlementState.js` (SHA-256
`cea5a6666a554e7faf175b7e494b619cbb8fd96bce078c6f405fb953742045b4`) for complete cargo/reward/owner settlement
inputs and duplicate-operation protection. Eden uses its own existing resident transaction and checkpoint model;
no reference implementation was copied.

The catalog also supplies nonempty `npccharacters.agent.storyLineMissions` assignments for 468 special agents.
Those arrays are not ordered chain graphs: Remy Ouche's native list is `[1760, 1758, 1759]`. They are useful evidence
for a later fixed-agent lifecycle milestone, rather than permission to put COSMOS/career missions in a generic pool.

The pool is **387 admitted / 2,505 blocked**: 74 combat, 194 ordinary deliveries, 92 delivery storylines, four trade
storylines and 23 mining definitions. The remaining trade audit separates **455** definitions requiring verified
trade content or another agent lifecycle, plus **15552**, which requires level-five storyline/reward policy.
The fixture adds 22 types and 74 source records while preserving previous values.

**Automated validation:** Required ordered checks passed in **644.35 seconds**: tool restore, solution restore,
solution build (zero warnings/errors), **772** affected .NET cases (zero failed/skipped), eight catalog policy,
nine formatting policy and 18 mission-content Python cases, and formatting verification across 2,295 files
with the 140-character policy. The .NET run took 9 minutes 45 seconds and used this exact filter:

```text
FullyQualifiedName~Eden.Protocol.Tests.Agents|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.IncrementalCheckpointTests
```

The initial exact development filter was
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionTradeTests.TradeOffersQuoteOneImplantAndConsumePlayerOreOnceAcrossCheckpoint`
(four cases passed). The broader development run initially passed 28 of 29 cases; its migration fixture omitted
normal startup migration. After adding `WorldInitialization.Initialize`, the corrected migration and three added
deadline/station/quote boundary cases passed, followed by the final run above. Coverage includes all four ore/reward
grades, saved quotes, native objectives/journal/rewards, eligible and rejected cargo, concurrency, allocation rollback,
closure/expiry and checkpoint/reopen. The final TRX is
`artifacts/feature-tests/results/mission-trade/mission-trade.trx`.

Re-exported manifest, audit and fixture match committed payloads after newline normalization. All 383 previous
mission definitions, 796 item types and 4,786 fixture source values remain unchanged. Only the four reviewed trade
admissions change audit status. Documentation links, UTF-8/final newline and `git diff --check` passed.
No full .NET regression run was requested or performed.

Integration with main **64fddc16** preserves the later resident NPC population validation and declared-weapon fixes.
Only the protocol index needed manual conflict resolution; all three milestone links remain. Repeated required
ordered checks passed in **220.00 seconds**, including a zero-warning/error solution build, **168/168** focused
.NET cases (2 minutes 44 seconds), the same 8/9/18 Python cases and formatting verification across 2,300 files.
The integration filter ORed `FullyQualifiedName~Eden.Protocol.Tests.Agents.<selector>` for `MissionTradeTests`,
`MissionItemRewardRuleTests`, `MissionNpcWeaponTests`, `MissionEncounterTests`, `MissionLayoutTests`,
`MissionContentTests.EveryNewCombatVariant` and `MissionChainTests`; it also ORed
`FullyQualifiedName~Eden.Protocol.Tests.Persistence.<selector>` for `WorldMigrationTests`, `WorldInitializationTests`,
`IncrementalCheckpointTests` and `NpcPopulationValidationTests`, plus
`FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcPopulationFrameTests`.
Both TRX reports are retained under the main checkout's `artifacts/feature-tests/results/mission-trade/` and
`artifacts/feature-tests/results/mission-trade-integration/` directories. The existing delivery matrix was already
covered by the 772-case run; integration checks target the changed boundaries rather than repeat that matrix.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Inspect a trade fetch objective and quoted implant in the native mission UI;
turn in player-acquired ore and verify the implant appears in the agent-station hangar.

## Mission branch integration — November 15, 2026

Merged the verified combat-content and resident-chain work (`c7a49531`, `a8c66532`, `26036127`, `353bcc70`) with
main's later mission fixes at `495af24e`. The merged agent pool retains level-specific catalog loading, supplier and
enemy-faction checks, root-only chain selection and complete-chain eligibility. Main's collision-cleared NPC spawns,
expired storyline release and eligible-storyline filtering remain in place. All historical records below are preserved.

A new resident regression crosses the changed ownership boundary: an ordinary chain stage reaches the sixteenth
completion with no eligible storyline content. Its cargo consumption and payout commit, the next chain stage is
offered once, and the earned storyline counter remains pending. This prevents a missing storyline pool from rolling
back the chain handoff. No additional definitions or save-schema changes are introduced by the merge.

**Automated validation:** Seven initial integration cases passed (25.11 s build, 18.00 s tests), and the new exact
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionChainTests.StorylineThresholdWithoutEligibleContentCannotRollbackAChainHandoff`
regression passed (8.42 s build, 7.87 s tests). Final ordered merged validation passed in **424.65 seconds**:
tool restore, solution restore/build (4.79 s build, zero warnings/errors), **447 affected mission tests** (6 m 14 s
test duration), both Python policy suites (8 catalog and 9 formatting cases), all 16 mission-admission checks,
formatting verification across 2,290 files and the 140-column check. The final .NET filter was:

```text
FullyQualifiedName~Eden.Protocol.Tests.Agents&FullyQualifiedName!~EveryAdmittedDeliveryCanBeOfferedTransportedReopenedAndPaidExactlyOnce
```

The unchanged 274-case delivery matrix passed in the branch milestone and was not repeated for merge resolution.
The final run includes all admitted combat variants, spawn-clearance/hull variants, storyline and catalog lookup
regressions, resident chain transitions and protocol behavior. Manifest and fixture reproduction was byte-identical;
the audit CSV matched after normalizing Git checkout line endings. Documentation links, UTF-8, whitespace, conflict
marker and diff checks passed. Final TRX: `artifacts/feature-tests/results/mission-merge/mission-merge.trx`.
No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Inspect a chain continuation and a new combat pocket in the native client.

## Mission spawn clearance and storyline settlement — November 15, 2026

The user reported mission NPCs appearing inside a structure and being ejected at high speed; the mission name was unknown.
An automated audit reproduced **477 overlapping placements** across the admitted combat waves and hull variants, including
The Angel Cartel Spies (mission 897). Native entity anchors can be the centers of solid scenery. Eden placed mobile NPCs
at those anchors and applied member offsets without checking either the hull radius or surrounding collision spheres.

Mobile spawn placement now checks solid mission scenery in the room's coordinate frame, fixed batteries and earlier members
of the same wave. A deterministic ray-interval search finds a nearby clear position even within overlapping scenery bounds.
It retains the native anchor when unobstructed, preserves acquisition ranges and leaves individually authored fixed batteries
at their catalog positions. Initial waves, reinforcements and fallback placements share the correction. The resident spawn
transaction saves the corrected current and home positions through the existing checkpoint mechanism. Existing saved NPCs
are not relocated, and no collision response, client packet or save schema changed.

The review also found two storyline progression defects. A sixteenth ordinary completion selected a storyline agent before
checking its eligible content; an empty or supplier-restricted pool threw from offer creation and rolled back the earned payout.
Selection now skips agents without eligible content and retains the completion counter when no candidate is available. Expired
offers are closed before collecting busy agents, so an old storyline does not occupy its agent after the exact saved deadline.

References: [EVE University missions](https://wiki.eveuniversity.org/Missions) and
[warp mechanics](https://wiki.eveuniversity.org/Warp_Mechanics) describe mission rewards and collision envelopes.
Consulted [Carbon Destiny Ballpark.cpp at 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp),
`Potential`, for combined-radius collision and penetration response. Build-3662168 dungeon objects, physical type radii and
the existing mission bindings remain authoritative. The local evejs snapshot has no Git metadata; its
`server/src/services/agent/missionAuthority.js` was reviewed for mission eligibility boundaries, with no source copied
(SHA-256 `969438da844056806b3bd989388881f0522d8a5f4fc69bee51227b12233ae5b1`).

**Automated validation.** Focused development reproduced the placement audit and both storyline failures before correction.
The new tests cover all admitted combat wave/hull variants, overlapping scenery, deterministic placement, fixed/non-solid
objects, no immediate static collision impulse, resident checkpoints/restart, exact storyline expiry and atomic payout when
storyline content is missing or restricted. The exact development filters selected
`Eden.Protocol.Tests.Agents.MissionSpawnClearanceTests.EveryCombatWaveAndHullVariantSpawnsOutsideSolidScenery`,
`Eden.Protocol.Tests.Agents.MissionStorylineProgressTests.MissingEligibleStorylineContentCannotRollbackEarnedMissionRewards`
and `Eden.Protocol.Tests.Agents.MissionStorylineProgressTests.ExpiredStorylineOffersReleaseTheirAgentAtTheExactDeadline`
with `FullyQualifiedName=` through `tools/Test-Feature.ps1`.

Tool and solution restore passed. The solution built with zero warnings/errors in **6.32 seconds**. The final combined filter
`FullyQualifiedName~Eden.Protocol.Tests.Agents|FullyQualifiedName~Eden.Protocol.Tests.Flight.ShipCollisionTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.CollisionIndexTests`
passed **670/670 tests** in **446.65 seconds** wall time. Both Python policy suites passed (**8** catalog-setup cases in
1.49 seconds and **9** formatting-policy cases in 0.02 seconds). `tools/Format.ps1 -Check` passed, including 2,283 CSharpier
files and line-width verification. The full .NET suite was not requested or run; native rendering and gameplay feel remain
unverified.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Observe a newly spawned Angel Cartel Spies group near its structure and confirm natural motion.

## Resident mission-chain progression — November 15, 2026

This milestone targets a shared capability behind **278** blocked ordinary mission definitions. Typed linear-chain
rules validate complete topology, positive identities, consistent level/lifecycle, predecessor links, reachability and
cycle rejection. Explicit root/previous/next metadata applies to any supported mission kind. Chain members after the
root are excluded from normal offer rotation, and the entire chain must have available catalog content and eligible
supplier/enemy factions before its root can be offered. Title similarity never selects a continuation at runtime.

The existing resident action closes the completed stage, consumes cargo, pays ISK/bonus/LP/standing, advances the
ordinary storyline counter and creates the next offer in one commit. Any failure rolls all of these back, including
continuation identity allocation. Accepting a later stage requires the immediate preceding saved row for that pilot
and agent to be its completed predecessor. The ordinary mission rows themselves persist chain progress; no second
progress store, schema migration or gameplay SQL fallback is added. Chain mutation requires the resident owner.

The completion reply retains the finished mission and its completion flag. After the committed settlement the
protocol queues `OnAgentMissionChange("completed", agent)` followed by `("offered", agent)`. The next offer is already
in the journal and current-agent reads; the existing Request/View action opens it with its own acceptance token.
No Blue, transport, Destiny or new client wire format is introduced. Reward sharing still advances only the issuing
pilot's chain. No client was launched or acceptance observed.

Cancellation tests exposed a checkpoint projection ordering defect: dirty mission rows could insert a replacement
active offer before closing the prior row, violating the existing unique active pilot/agent index. Saved-mission
projection now orders closed/deleted rows before active rows across all projection batches. The owner captures the
same immutable generation as before; relational projection and file writing remain outside the world owner.

Four complete level-one Distribution sequences exercise the engine and add **12** ordinary courier definitions:

| Chain | Ordered mission IDs | Evidence |
| --- | --- | --- |
| Save the Trees | 4838, 4839, 4840 | [University revision 215978](https://wiki.eveuniversity.org/index.php?title=Save_the_Trees&oldid=215978) |
| Hauling Fur | 4841, 4842, 4843 | Pinned numbered native records, cargo, faction and continuation-message markers |
| Hunting a Heretic | 4844, 4845, 4846 | [University revision 192145](https://wiki.eveuniversity.org/index.php?title=Hunting_a_Heretic&oldid=192145) |
| For the Troops | 4847, 4849, 4853 | [University revision 231115](https://wiki.eveuniversity.org/index.php?title=For_the_Troops&oldid=231115) |

The [general University chain contract, revision 230834](https://wiki.eveuniversity.org/index.php?title=Missions&oldid=230834)
describes automatic continuation and possible mixed mission types/shared timers. The three dedicated reports supply
ordered level-one courier objectives; Hauling Fur's sequence is reconstructed independently from its unique complete
native numbered family and next-mission messages. The compiler checks every bound mission's exact cargo type,
quantity, singleton state, supplier faction, stage number, lifecycle and nonterminal continuation marker. Missing or
changed fields fail export. No hidden server chain IDs are claimed to have been recovered.

Compared the local evejs reference (no Git metadata):

| Source | SHA-256 |
| --- | --- |
| `server/src/config/securityMissionChains.js` | `836a2aa75f6e9778cd015110ff0d03038f0127fba5f5c16a2da8e234ff1aa630` |
| `server/src/config/securityMissionChains.json` | `550919b0091f901cee4b1ce5dc08430a34b1fbc0aea6e1426b0284a1700b4d3e` |
| `server/src/services/agent/missionAuthority.js` | `969438da844056806b3bd989388881f0522d8a5f4fc69bee51227b12233ae5b1` |
| `server/src/services/agent/agentMissionRuntime.js` | `f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa` |

The reference separates chain-continuation selection from the ordinary pool and stages continuation with reward
settlement. Its baseline explicitly marks title/wiki pairings and closest-ID tie breaks provisional. Eden uses
explicit complete sequences with topology validation and independently binds native build-3662168 records;
none of that implementation or generated chain data was copied.

Existing Eden policy applies per stage: ordinary supplier restrictions, cargo volume level bands (all added stages
are level one), station routes and issuing-station pickup, rewards and six-hour bonus. Each ordinary stage counts
once toward the sixteen-mission storyline threshold. Each stage receives a fresh seven-day offer timer, and acceptance
starts its completion timer. These are explicit reconstruction policies. Decline, quit or expiry ends the current
run without offering another part; normal root rotation resumes. Shared timers, alternate branches, fixed-agent
career/COSMOS lifecycles and unsourced combat parts remain blocked rather than being inferred.

The pool is **383 admitted / 2,509 blocked**: 74 combat, **194 ordinary courier** (182 standalone plus 12 chain stages),
92 delivery storylines and 23 mining definitions. The remaining **266** ordinary chain records are now labeled
`Requires complete mission-chain bindings or additional part mechanics`, distinguishing content/part dependencies
from the implemented linear sequence owner. The separate 1,505 special-lifecycle and 580 roster/script buckets are
not bypassed. The fixture adds 9 types and 200 source records, preserving all previous values.

**Automated validation:** The exact initial development filter
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionChainTests.EveryCourierChainOffersOnlyItsRootAndAdvancesOnceAcrossCheckpoint`
passed all four complete sequences (9.21 s build, 17.60 s test invocation), after correcting two test-fixture compile
errors. The first combined chain/rule run passed 25 cases and failed four cancellation cases, exposing the unique
active-slot checkpoint ordering defect above. The corrected exact cancellation and continuation-allocation filters
passed all five cases (16.38 s build, 18.45 s tests). Those cases explicitly flush and reopen checkpoints.

Final ordered root validation passed in **341.70 seconds**: tool restore, solution restore/build (13.84 s build,
zero warnings/errors), **440 affected .NET tests** (4 m 53 s test duration), both Python policy suites (8 catalog and
9 formatting cases), all **16 mission-admission checks**, formatting verification across 2,246 files and the
140-column check. The final .NET run includes all 274 existing delivery variants and 30 new chain/rule cases.
Filter:

```text
FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionChain|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionPersistenceTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionProtocolTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionBonusTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionDeadlineTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionSingletonTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionContentTests.EveryAdmittedDeliveryCanBeOfferedTransportedReopenedAndPaidExactlyOnce|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionContentTests.ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionContentTests.SupplierRestrictionsFilterOffersAndRejectInvalidSavedAcceptanceWithoutCargo|FullyQualifiedName~Eden.Protocol.Tests.Persistence.IncrementalCheckpointTests
```

Coverage includes complete root-only sequences, saved continuation identities/quotes/deadlines after restart,
immediate predecessor and supplier rejection, incomplete content exclusion, concurrent exactly-once turn-in,
base/bonus payout overflow, continuation identity exhaustion after settlement begins, rollback of cargo/rewards/
closure/storyline progress, native completion/offer notification order and stale tokens. Decline, quit and exact
offer/acceptance expiry return to the root pool and survive checkpoints. Pure rules reject missing, disconnected,
duplicate, cyclic, wrong-level and wrong-lifecycle chains and unfinished/incorrect predecessors.
Manifest/audit/fixture reproduction was byte-identical; existing definitions and serialized fixture records remain
unchanged. Documentation links, UTF-8, whitespace and `git diff --check` passed. Final TRX:
`artifacts/feature-tests/results/mission-chains/mission-chains.trx`.
No full .NET suite was requested or run. Native rendering, input and gameplay feel remain unverified.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Complete one full chain and inspect the automatic next offer in the native journal;
decline a later stage and verify that the agent returns to ordinary offers.

## Verified spy objectives — November 15, 2026

Combat-content milestone three adds five definitions, bringing the pool to **371 admitted / 2,521 blocked**:
**74 combat**, 182 ordinary deliveries, 92 delivery storylines and 23 mining definitions. The broad missing-roster/script
bucket falls from 585 to **580**. Existing resident mission, combat, reward and checkpoint operations own all progress.
No gameplay SQL fallback, schema or Blue/Destiny format changes were introduced.

| Encounter | Mission / dungeon | Combat entry | Required targets | Optional guards |
| --- | --- | --- | --- | --- |
| Guristas Spies level 2 | 888 / 214 | 53018 | Group 2: two frigates and two destroyers | 6 |
| Serpentis Spies level 3 | 898 / 223 | 53182 | Group 3: five frigates and three cruiser spies | 6 |
| Sansha Spies level 2 | 902 / 218 | 53098 | Two Centior Cannibal spies | 9 |
| Sansha Spies level 3 | 901 / 219 | 51807 | Two Centatis Specter spies | 9 |
| Sansha Spies level 4 | 900 / 220 | 70402 | Group 3: three Centatis Devil/Wraith spies and one Centus Dark Lord/Overlord | 15 |

Each pocket retains the catalog's empty entrance, acceleration gate and native room geometry. Required groups follow
the explicit University blitzes, including the level-four Sansha battleship; killing spies alone cannot finish that
variant. No cargo or structure destruction is required. Report counts use the existing upper-bound policy and NPC
alternatives resolve independently against build 3662168. The Serpentis report's `Infanty` typo resolves to
`Corelior Infantry`; its `Serpentis Spy` is actual pinned cruiser type **2379**.

Reviewed University revisions:
[Guristas level 2, 192010](https://wiki.eveuniversity.org/index.php?title=The_Guristas_Spies_(Level_2)&oldid=192010),
[Serpentis level 3, 223606](https://wiki.eveuniversity.org/index.php?title=The_Serpentis_Spies_(Level_3)&oldid=223606),
[Sansha level 2, 192040](https://wiki.eveuniversity.org/index.php?title=The_Sansha_Spies_(Level_2)&oldid=192040),
[Sansha level 3, 192041](https://wiki.eveuniversity.org/index.php?title=The_Sansha_Spies_(Level_3)&oldid=192041), and
[Sansha level 4, 193406](https://wiki.eveuniversity.org/index.php?title=The_Sansha_Spies_(Level_4)&oldid=193406).
The Sansha reports give spy display aliases rather than item types. Independent EVE-Survival reports identify
the underlying hulls explicitly: [level 2, July 3, 2017 10:25 UTC](https://eve-survival.org/?wakka=SanshaSpies2)
names **23989 Centior Cannibal**; [level 3, July 14, 2012 09:22 UTC](https://eve-survival.org/?wakka=SanshaSpies3)
names **24019 Centatis Specter**; [level 4, December 26, 2013 13:06 UTC](https://eve-survival.org/?wakka=SanshaSpies4)
names **24021 Centatis Devil / 24020 Centatis Wraith**. The pinned dungeon's two type-17157 sentries resolve the
level-two `Sansha Sentry I` alias to `Tower Sentry Sansha I`.

The local evejs content packs (no Git metadata) were compared for levels two, three and four:

| Pack | SHA-256 |
| --- | --- |
| `evejs-security-missions-level-2-1.1.9.json` | `04765eddeb4a5825e32d98347babccee1463b5cd5b73a56c6e7af874c4d05df5` |
| `evejs-security-missions-level-3-1.1.9.json` | `f59bcb999336ddd52045af6ab9e82701431fdefaaf2508871aa8f51d0cb42fd1` |
| `evejs-security-missions-level-4-1.1.9.json` | `351fe341993c14c2dc039ce9e4f7549175ad07e9950d8d423425dd16dda56376` |

These use dungeon build 3579973 and target build 3396210. Guristas level two and Serpentis level three choose the
same University reports, but retain provisional kill-all objectives. Sansha levels two/three choose the independently
reviewed Survival aliases, again with provisional kill-all completion. Level four uses selected encounters, but its
parsed alternatives lose `Centatis Wraith` and `Centus Mutant Lord`; Eden binds both directly from the reports.
No evejs code or generated template was copied.

The University level-four Sansha group-3 distance is 80 km, versus Survival's 90–95 km; Eden uses the University
distance with its existing native-anchor selection policy. Level-three Sansha group 1 uses Survival's reported
55 km, absent from University. Fixed sentries use native positions. Custom spy labels, report-specific group aggro,
optional scenery loot and report reward/standing magnitudes are outside this content reconstruction. Existing Eden
rules apply, and Sansha spies display their actual catalog hull names. Other spies, including timed Serpentis 895,
remain blocked pending verified content. The fixture adds 23 types and 91 source records, preserving all prior values.

**Automated validation:** The exact development filter
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.SpyBlitzRequiresEveryReportedTargetAndPreservesOptionalGuardsAcrossCheckpoint`
passed **10 cases** (34.17 s build, 25.58 s test invocation). Both blitz and guard-clear cases check empty entrance
isolation, native objective tracking, early turn-in rejection, every required kill, rolled-back final kills, incomplete
checkpoint/reopen with stable NPC identities, optional survivors and exactly-once turn-in. The existing Seek theory
shares the same assertions and all six of its cases passed in the broader run.

The first ordered root sequence passed tool/solution restore and build, then stopped after **215 passed / 1 failed**
in the **216-case** affected run (3 m 58 s test duration). The failure was the layout test's stale expected combat
count of 69, before its geometry assertions. After correcting it to 74, the exact
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionLayoutTests.EveryExistingMissionRetainsNativeSceneryAndRoomLocalSpawnAnchors`
filter passed (11.99 s build, 12.04 s test invocation), including clearance and scenery checks for all new pockets.
Broader filter:

```text
(FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionContentTests&FullyQualifiedName!~EveryAdmittedDeliveryCanBeOfferedTransportedReopenedAndPaidExactlyOnce)|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionLayoutTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionGateTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionGateAccessTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionTrackerTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionStructureTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionEncounterTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionRulesTests
```

The unchanged 274-case delivery theory was not repeated. Final ordered root validation passed in **60.83 seconds**:
tool restore, solution restore/build (zero warnings/errors), two focused .NET cases, both Python policy suites
(8 catalog and 9 formatting cases), all 13 mission-admission checks, formatting verification across 2,242 files and
the 140-column check. The final .NET filter combines these exact methods with `|`:

```text
FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionLayoutTests.EveryExistingMissionRetainsNativeSceneryAndRoomLocalSpawnAnchors|FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters
```

Manifest/audit/fixture reproduction was byte-identical. Semantic and serialized comparison found no changes to
previous definitions, types or fixture records; the fixture diff consists entirely of additions. Documentation
links, UTF-8, whitespace and `git diff --check` passed. Broader TRX:
`artifacts/feature-tests/results/spy-content/spy-content.trx`; final TRX:
`artifacts/feature-tests/results/spy-content-final/spy-content-final.trx`.
No full .NET suite was requested or run. Native rendering, input and gameplay feel remain unverified.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Inspect native spy hull names and objective progress; complete a level-four Sansha
group-3 blitz with the other groups alive.

## Higher-level Guristas and Serpentis Spies — November 23, 2026

Two previously blocked security missions now use the existing resident encounter and checkpoint paths.
Both retain an empty gate lobby, then populate the combat pocket on arrival. Both use generic encounter aggro and display
the catalog ship names in the overview.

| Mission | Dungeon and room bindings | Completion |
| --- | --- | --- |
| Level-three Guristas Spies, 893 | Dungeon 215, lobby 2715, gate 53039, pocket 2714, entry 53027 | Three Pithatis Enforcers. Three Pithior Anarchists and one Pithatis Assaulter are optional. |
| Level-four Serpentis Spies, 899 | Dungeon 224, lobby 3534, gate 70431, pocket 3533, entry 70406 | Four Corelior destroyers, two Corelatis Captains, one Corelatis Captain Sentry and one Core Port Admiral. All seven fixed towers are optional. |

The [Guristas University report, revision 192011](https://wiki.eveuniversity.org/index.php?title=The_Guristas_Spies_(Level_3)&oldid=192011)
and [EVE-Survival report, July 14, 2012](https://eve-survival.org/wikka.php?wakka=GuristaSpies3) agree that the three
first-group spies are required. [EVE Info's player reports](https://eveinfo.com/missions/125/the-guristas-spies) describe
Ferox variants with 135,000 ISK bounties, matching the pinned Pithatis Enforcer (24014), and identify the second group's
Pithatis Assaulter. The pinned dungeon retains its entry gate even though EVE-Survival describes a direct warp.

The [Serpentis EVE-Survival report, October 16, 2017](https://eve-survival.org/wikka.php?wakka=SerpentisSpies4) places one
ship group about 135–140 km from the beacon. The pinned tower anchor puts that group at about 137 km and the pinned pocket
contains seven sentries matching the report. [EVE Info's player reports](https://eveinfo.com/missions/282/serpentis-spies)
identify the Corelatis Captain (24026) and Captain Sentry (24027) behind the battlecruiser display labels.
The [University report, revision 192060](https://wiki.eveuniversity.org/index.php?title=The_Serpentis_Spies_(Level_4)&oldid=192060)
includes an extra Mordu group and places the Serpentis group at a Minmatar station ruin. Dungeon 224 has one ship anchor and
no such ruin, so the placement and roster follow the single-group EVE-Survival report.

The corresponding local EVE.js level-three and level-four packs agree on the dungeon IDs and leave these custom names
unresolved. The comparison used the local packs and input builds recorded in
[mission layout corrections](#mission-layout-corrections--november-9-2026).
Level-four Guristas and level-one Serpentis stay blocked on timed reinforcements. Level-one Sansha still needs the spy type
and exact completion objective.

### Automated validation

The initial exact spy completion filter passed 14 cases in 30.55 seconds. Tool and solution restore and the full solution
build passed with zero warnings in 17.77 seconds. The expanded focused run passed 23 cases in 51.88 seconds. It covered
each new mission with optional guards untouched and cleared, objective and reward consistency after resident reopen,
complete combat profiles, native scenery and the seven fixed tower positions. The selected methods under
`Eden.Protocol.Tests.Agents` were:

- `MissionContentTests.SpyBlitzRequiresEveryReportedTargetAndPreservesOptionalGuardsAcrossCheckpoint`
- `MissionContentTests.ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters`
- `MissionEncounterTests.EveryAuthoredNpcAlternativeHasACompletePinnedCombatProfile`
- `MissionLayoutTests.FixedBatteriesUseTheirOwnRoomCatalogPositions`
- `MissionLayoutTests.EveryExistingMissionRetainsNativeSceneryAndRoomLocalSpawnAnchors`

The regenerated audit contains 917 admitted records. The first mission admission check still expected both new IDs to be
blocked. After updating those assertions, the catalog setup, formatting policy and mission admission Python suites passed
8, 9 and 19 tests respectively in 2.71, 0.07 and 1.57 seconds. Formatting verification and `git diff --check` passed.
The full .NET test suite was outside this check.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Run the two Eden encounters and verify the mission tracker completes while the optional guards are alive.

## Level-three combat content and Sansha outposts — November 15, 2026

Combat-content milestone two admits six more definitions after the first milestone was verified on the remote branch.
The pool now contains **366 admitted / 2,526 blocked**: **69 combat**, 182 ordinary deliveries, 92 delivery storylines
and 23 mining definitions. The broad missing-roster/script bucket falls from 591 to **585**, ten fewer than the
original 595. These are content additions under the existing resident world/checkpoint owner; no gameplay SQL
fallback, schema, reward rules or wire-format changes were introduced.

| Encounter | Mission IDs | Dungeon / combat entry | Required objective | Optional guards |
| --- | --- | --- | --- | --- |
| Seek and Destroy, Guristas level 3 | 924 | 184 / 758889 | Four frigates and one battlecruiser in group 2 | 6 |
| Seek and Destroy, Angel level 3 | 927 | 193 / 758924 | All 9 initial enemies | 0 |
| Seek and Destroy, Blood level 3 | 930 | 208 / 758998 | Three frigates and one battlecruiser in group 2 | 6 |
| Seek and Destroy, Serpentis level 3 | 936 | 202 / 758984 | All 7 initial enemies | 0 |
| Retribution, Sansha level 3 | 1186, 1189 | 286 / 593785 | Outpost object 593786, type 17381 | 17 |

Each pocket retains its catalog entrance and acceleration gate. The exporter resolves all reported NPC alternatives
to exact pinned types. Report revisions reviewed directly and compared with evejs:
[Guristas Seek 218636](https://wiki.eveuniversity.org/index.php?title=Seek_and_Destroy_(Guristas_Pirates)_(Level_3)&oldid=218636),
[Angel Seek 201875](https://wiki.eveuniversity.org/index.php?title=Seek_and_Destroy_(Angel_Cartel)_(Level_3)&oldid=201875),
[Blood Seek 211495](https://wiki.eveuniversity.org/index.php?title=Seek_and_Destroy_(Blood_Raiders)_(Level_3)&oldid=211495),
[Serpentis Seek 193399](https://wiki.eveuniversity.org/index.php?title=Seek_and_Destroy_(Serpentis)_(Level_3)&oldid=193399), and
[Sansha Retribution 191886](https://wiki.eveuniversity.org/index.php?title=Retribution_(Sansha%27s_Nation)&oldid=191886).
Blood's generic objective header says all enemies, but its explicit blitz identifies group 2; Eden follows that
specific completion description. Serpentis gives no group distance, so its 25 km placement hint is explicit Eden
policy. Its optional Chief Guard after completion has no published timing/count and is not fabricated.

The evejs level-three pack is the same hash and cross-build snapshot recorded in milestone one. Its selected
reports and initial quantities match, but Blood and Sansha Retribution retain provisional kill-all completion.
Eden uses the explicit group-2/outpost blitzes instead. **Correction to milestone one's initial inference:** a wider
pinned catalog search resolves the report's `Sansha Berserker/Demon` aliases to **16568 `Sansha's Berserker`** and
**16567 `Sansha's Demon`**, both elite frigates in group 624. The earlier exact-name lookup missed the possessive
spelling. The new bindings use those types rather than evejs's `Centii Butcher` substitute. No reference implementation
or generated template was copied. Report-specific aggro choreography and optional scenery loot remain excluded.

Seek IDs 933/939 still remain blocked: their catalog dungeon 199 differs from reviewed level-one dungeon 197,
while the level-three Sansha report cannot establish that catalog variant's roster/level binding. Empire Retribution
and the previously identified timed/unknown reinforcement variants also remain blocked.
The fixture adds 26 types and 102 source records over milestone one, with existing values unchanged.

**Automated validation:** The exact development filter is
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.LevelThreeSeekRequiresItsReportedTargetsAndResumesIncompleteCombatAcrossCheckpoint`.
All **6 cases passed** (22.63 s feature build, 16.99 s test invocation). They check entrance isolation, required
versus optional kills, failed turn-in, rolled-back final kills, unfinished checkpoints, stable NPC identities,
completion with optional survivors and exactly-once turn-in. Sansha adds four cases to the outpost theory from
milestone one; the existing all-content combat theory also covers all six added definitions.
Final tool restore, solution restore and build passed (6.87 s build, no warnings/errors). This combined filter
passed **201 tests** in **3 m 24 s**:

```text
(FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionContentTests&FullyQualifiedName!~EveryAdmittedDeliveryCanBeOfferedTransportedReopenedAndPaidExactlyOnce)|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionLayoutTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionGateTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionGateAccessTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionTrackerTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionStructureTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionEncounterTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionRulesTests
```

The unchanged 274-case delivery theory passed in milestone one and was not repeated for these combat additions.
Both Python policy suites passed (8 catalog and 9 formatting tests), as did all 12 mission-admission tests
(1.32 s combined). Formatting verification and the 140-column check passed. Re-exported manifest, audit and fixture
bytes matched exactly; semantic comparison found no modified prior definitions or fixture values. No full .NET
suite was requested or run. Native rendering, input and gameplay feel remain unverified.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Check one group-2 blitz and the Sansha outpost/elite names in the native client.

## Retribution outpost missions — November 15, 2026

Combat-content milestone one admits four formerly roster/script-blocked definitions. All require destruction of
the outpost, with no mission cargo. Clearing guards alone cannot complete them; the outpost can complete them while
guards remain alive. The pinned catalog supplies the empty entrance, one acceleration gate, combat pocket, objective
object identity and localized name. Existing resident combat, tracking, rollback, reward and checkpoint owners apply.
No gameplay SQL path or client/Blue/Destiny changes were added.

| Variant | Mission IDs | Dungeon | Outpost object / type | Guards |
| --- | --- | --- | --- | --- |
| Angel | 1188 | 289 | 60799 / 16859 | 20 |
| Guristas | 1187 | 288 | 60753 / 17382 | 16 |
| Serpentis | 1190, 1191 | 290 | 56336 / 16855 | 21 |

Reviewed University reports: [Angel, oldid 201368](https://wiki.eveuniversity.org/index.php?title=Retribution_(Angel_Cartel)&oldid=201368),
[Guristas, oldid 218717](https://wiki.eveuniversity.org/index.php?title=Retribution_(Guristas_Pirates)&oldid=218717), and
[Serpentis, oldid 207699](https://wiki.eveuniversity.org/index.php?title=Retribution_(Serpentis)&oldid=207699).
Report alternatives resolve independently against build 3662168. The report's `Watchmen` resolves to pinned
`Coreli Watchman`; no similarly named NPC or estimated type substitutes for missing data. Distances use each
reported group's upper bound as an anchor-selection hint under the existing placement policy.

Compared local evejs `evejs-security-missions-level-3-1.1.9.json`, SHA-256
`f59bcb999336ddd52045af6ab9e82701431fdefaaf2508871aa8f51d0cb42fd1` (no Git metadata).
It selects the same report revisions, with dungeon build 3579973 and target build 3396210. Angel and Serpentis
already name the same objective objects; Guristas still has provisional `destroy_all_encounters`, which conflicts
with the University's explicit outpost blitz. Eden independently binds that blitz to its own catalog's object 60753.
No evejs implementation or generated template was copied.

The same comparison found false Angel-report associations for empire-faction Retribution IDs 1192, 1194 and 1196.
Those remain blocked. Sansha IDs 1186/1189 remain blocked because report aliases `Sansha Berserker/Demon` have no
unambiguous pinned type binding; evejs substitutes a non-elite `Centii Butcher` and retains provisional completion.
Optional armory loot and report-specific aggro choreography remain outside the reconstruction, as in earlier content.

The regenerated pool contains **360 admitted / 2,532 blocked**, with **63 combat**, 182 ordinary deliveries,
92 delivery storylines and 23 mining definitions. The broad missing-roster/script bucket falls from **595 to 591**.
The offline fixture adds 22 types and 84 source records, retaining previous values.

**Automated validation:** The exact development filter is
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.RetributionRequiresItsOutpostAndPreservesBlitzOrGuardClearAcrossCheckpoint`.
The first run exposed an incorrect test assumption that structure identities are allocated only on pocket arrival;
sites allocate them earlier. The corrected assertion checks that entrance arrival spawns no guards.
All **8 cases passed** (5.29 s feature build, 17.06 s test invocation). Final tool restore, solution restore and build
passed (0.91 s build, no warnings/errors). The combined filter below passed **416 tests** in **7 m 47 s**:

```text
FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionContentTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionLayoutTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionGateTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionTrackerTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionStructureTests
```

Both Python policy suites passed (8 catalog and 9 formatting tests), as did all 11 mission-admission tests
(2.85 s combined). Formatting verification and the 140-column check passed. Re-exported manifest, audit and fixture
hashes exactly matched the committed files; semantic comparison found no changed prior definitions or fixture values.
No full .NET suite was requested or run. Native rendering, input and gameplay feel remain unverified.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Verify native outpost names/tracker presentation and one outpost blitz in the client.

## Acceleration gate facing — November 15, 2026

The reported gate model pointed away from the ship's warp course. Eden's mission and
DED gates used the bound destination pocket for warp and omitted the model's direction. Their scene contacts now
derive a unit vector from the gate's center to that pocket's entry point. This works for existing sites because
their positions and gate links already determine the direction. [EVE University acceleration gate reference](https://wiki.eveuniversity.org/Acceleration_gate)

Inert inspection of build 3662168 (`code.ccp` SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`)
confirmed that `spaceMgr.GetTypeData` reads `slimItem.dunDirection` and `WarpGate.Assemble` calls
`SetStaticDirection`. `SpaceObject.AlignToDirection` writes the negated input into the
matrix's model Z basis. The pinned `wgs01_fx.black` and `wgl01_fx.black` assets place their activation stream on
model +Z, so Eden sends the opposite of the travel vector as the native three-float tuple. The evejs 261108.1
snapshot also supplies this vector in the static slim item. The existing warp commands still target the destination
pocket. [Carbon Destiny warp reference at 114e89fa](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Ball.cpp)

The automated mission test decodes the gate slim item from the scene addition, checks its axis against the emitted
`WarpTo` course, and advances the flight to the destination room. The DED test compares the scene contact's facing
with its authorized destination. Live client rendering was not exercised.

Focused test classes were `MissionGateTests`, `MissionGateAccessTests`, `MissionLayoutTests`, `DedAndGhostSiteTests`,
`TypedFlightTests`, and `AbyssalTests`.

## Singleton mission cargo — November 14, 2026

The remaining courier inventory blocker affected eight Transaction Data Delivery templates (**2305–2312**) and
Salve for Sis (**4837**). Build-3662168 `courierMission.objectiveSingleton=1` requires an indivisible objective with
quantity one. The compiler and runtime catalog now admit this form while rejecting other singleton flags or quantities.
Normal stack objectives retain their prior behavior.

Acceptance allocates a distinct `OwnedItem` with `Singleton=true` through the resident world action. Existing items of
the same type are not merged or modified. Normal inventory movement preserves the identity; existing stack and
repackaging rules reject these items. The mission's shared cargo query requires the catalog singleton form, a valid
single-item quantity, personal ownership and either active-ship Cargo Hold or personal destination hangar custody.
Packaged lookalikes, foreign owners, other stations, nested containers and specialized holds do not count. Settlement
consumes one eligible item in stable item-ID order through the existing atomic mission reward transaction. It does not
bind turn-in exclusively to the originally issued identity. Failed payment restores the item and accepted mission;
duplicate acceptance and completion cannot issue or pay twice.

The existing inventory checkpoint already stores identity and singleton state, so no schema or alternate persistence
path was added. Native `OnItemChange` uses the existing assembled quantity sentinel and junk-location removal behavior;
creation does not publish an invalid physical quantity change for a singleton. No wire codec changed.

The regenerated audit admits **356** definitions and blocks **2,536**: 59 combat, 182 ordinary deliveries, 92 delivery
storylines and 23 mining missions. The offline fixture contains 716 types and 4,309 source records. All nine new
profiles inherit Eden's volume-based level-one assignment, route selection, reward calculation and bonus policy.
Storylines still use the existing sixteen-completion faction/level progression. This does not implement report-specific
collateral, random implant rewards or reversed pickup routes.

Gameplay evidence: the [University Transaction Data Delivery report](https://wiki.eveuniversity.org/Transaction_Data_Delivery)
describes transporting one set of Transaction And Salary Logs; its other reward/route details are distinguished above.
The [distribution list](https://wiki.eveuniversity.org/Distribution_mission_reports) lists Salve for Sis; its individual
report was inaccessible during this audit. Pinned catalog item identities are **11702** and **26904** respectively.
Read-only secondary inspection used local evejs **261108.1**, `server/src/services/agent/agentMissionRuntime.js`, SHA-256
`f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`. Its `sumItemStackQuantity` and courier consumption
allocation count singleton inventory as one unit. Eden's implementation uses its own typed inventory and resident
transaction owner; no evejs implementation or content was copied.

**Automated validation.** Tool and solution restores passed. The final solution build passed with no warnings or errors
in 0.92 seconds. The final affected-behavior selection passed **95/95 in 111.45 seconds** using:

```text
FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionSingletonTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionBonusTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionPersistenceTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionProtocolTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionRetrievalTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MiningMissionTests|FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters
```

Catalog policy **8/8**, formatting policy **9/9** and mission admission **10/10** passed in **2.00 seconds** combined.
`Format.ps1` was applied; final `Format.ps1 -Check` passed across **2,133 files**, including the 140-column check, in
**31.12 seconds**. The final build/test/policy/format sequence took **145.73 seconds**. Added local documentation links,
UTF-8 and `git diff --check` passed. All 347 pre-existing manifest definitions and all prior fixture records were retained.
No full .NET suite was requested or run.

The starting exact method filter was
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionSingletonTests.EverySingletonDeliveryIssuesDistinctCargoAndSettlesOnceAfterCheckpoint`.
All nine catalog cases passed (build 5.90 seconds; tests 19.99 seconds), after correcting a missing protocol namespace
import. The initial complete singleton class run passed 24/26 (build 5.12 seconds; tests 35.16 seconds); two foreign-owner
fixtures failed validation because their inventory owner was not registered. Registering that owner corrected setup,
and the exact `InvalidSingletonCargoCannotCompleteOrChangeInventoryAndRewards` method passed 12/12 (build 5.27 seconds;
tests 23.17 seconds). The exact `RewardFailureRollsBackSingletonConsumptionAndNativeCompletionRemovesItOnce` method
also passed both destination-hangar cases (build 8.71 seconds; tests 11.21 seconds), with native inventory movement,
payment overflow rollback and singleton removal notifications. New lifecycle and rejection tests use the resident world; SQL is limited to fixture catalog setup
and inspection of completed checkpoints.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Accept Salve for Sis, move its package through ship cargo, and verify it disappears from
the native inventory on successful hand-in.

### Singleton integration with main

Integration with `ff57cb1b` preserved the flight-performance changes and both protocol-index entries. Tool restore,
solution restore and build passed. The following focused selection passed **31/31**:

```text
FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionSingletonTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.StaticCollisionAllocationTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.StaticSceneFrameTests
```

Catalog policy 8/8, formatting policy 9/9, mission admission 10/10 and `Format.ps1 -Check` across 2,136 files also passed.
The complete integration validation took **76.85 seconds**. No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** No additional checks beyond the inventory check above.

## Catalog mission deadlines — November 14, 2026

The catalog audit excluded four otherwise supported courier definitions solely because their `expirationTime` differs
from seven days. Eden now reads that field as minutes for both offer creation and acceptance. Acceptance starts a fresh
completion window. Missing values retain seven days; non-positive and greater-than-seven-day durations remain outside
the admitted ordinary lifecycle. At the exact expiry timestamp, the existing mission closure path prevents cargo issuance
or settlement. The saved `ExpiresAt` is authoritative across checkpoint/reopen; this change adds no database schema,
background scheduler or alternate persistence path. All 334 previously admitted records have either an absent or
10,080-minute duration, so their timing remains unchanged.

| Catalog ID | Definition | Eden level | Duration |
| --- | --- | --- | --- |
| 2723 | A Change in Management | 1 | 120 minutes |
| 2742 | A Change in Management | 4 | 240 minutes |
| 13771 | Medical Delivery | 1 | 480 minutes |
| 13773 | Wee Bug Problem | 2 | 720 minutes |

The regenerated manifest and exhaustive audit contain **338 admitted / 2,554 blocked** records: 50 combat encounters,
181 ordinary deliveries, 84 delivery storylines and 23 mining missions. The fixture contains 696 types and 4,126 source
records. Existing cargo-volume level assignments, route selection, rewards, bonus policy and expiry consequences remain
in force. The separate six-hour bonus window never permits settlement after the mission completion deadline.

Reference evidence: [EVE University mission timers](https://wiki.eveuniversity.org/Missions#Mission_related_timers)
describes separate offer and acceptance-based completion timers; build-3662168 `client/missions` supplies these four
exceptions to the usual duration. Secondary behavior inspection used local evejs **261108.1**,
`server/src/services/agent/agentMissionRuntime.js`, SHA-256
`f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`:
`resolveMissionExpirationDurationMs` interprets catalog minutes, and offer/accept paths reset the deadline.
This was read-only reference inspection; no evejs implementation or content was copied. Native journal `expirationTime`
continues to carry the saved FILETIME through the existing adapter; no wire or Carbon-owned codec behavior changed.

**Automated validation.** Tool restore and solution restore succeeded. The final solution build passed with no warnings
or errors (0.86 seconds). The corrected combined selection passed **103/103** in **149.45 seconds**. It selected
`MissionDeadlineTests`, `MissionBonusTests`, `MissionPersistenceTests`, `MissionProtocolTests`, `MissionRulesTests`,
and the exact content-load method using:

```text
FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionDeadlineTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionBonusTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionPersistenceTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionProtocolTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionRulesTests|FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters
```

Catalog policy **8/8**, formatting policy **9/9** and mission admission **7/7** passed in **2.40 seconds** combined.
`Format.ps1 -Check` passed across **2,129 files**, including style and 140-column checks, in **51.56 seconds**.
The final build/test/policy/format sequence took **204.52 seconds**. `git diff --check`, added documentation links/anchors,
and UTF-8 verification passed. No full .NET suite was requested or run.

Development began with the exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionDeadlineTests.ResidentCatalogDeadlineSurvivesCheckpointsAndGatesTurnIn`:
15/15 cases passed (build 4.58 seconds; tests 30.78 seconds), after fixing a missing test namespace import.
The cases exercise all four new definitions and a seven-day baseline at one tick before, exactly at and one tick after
expiry. They reopen offered and accepted resident checkpoints, assert native journal timestamps, and verify saved cargo,
closure and exactly-once payment. New tests use only the resident world; SQL reads inspect completed checkpoints.
The first combined run passed 100/103 cases in 72.62 seconds; three pure-rule cases failed because xUnit could not bind
`int` InlineData values to a nullable `long`. Correcting those literals to `long` made the exact
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionDeadlineTests.LifetimeUsesCatalogMinutesOrSevenDayDefault`
selection pass 4/4 (build 4.92 seconds; tests 2.78 seconds). The new documentation was normalized to UTF-8 and its local
links and anchors were verified.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open a short-deadline offer and verify its native countdown resets on acceptance.

### Main integration

Merging with `a900407f` retained the nine Avenge a Fallen Comrade definitions alongside the four deadline deliveries.
The combined pool contains **347 admitted / 2,545 blocked** records: 59 combat, 181 ordinary deliveries, 84 delivery
storylines and 23 mining missions. The regenerated fixture contains 714 types and 4,231 records; every definition from
both branches and every previous main fixture record was preserved.

**Automated validation.** The exact content-load method passed 1/1 (build 10.20 seconds; tests 10.23 seconds), then the
following integration filter passed **59/59 in 55.25 seconds**:

```text
FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionDeadlineTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionBonusTests|FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters|FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.HabitatCompletionRequiresTheStructureAndSurvivesResidentRollbackAndCheckpoint|FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.MissionStructuresAdmitDestructibleGroupsAndRejectScenery
```

Tool and solution restores, solution build, catalog policy 8/8, formatting policy 9/9, mission admission 8/8 and
`Format.ps1 -Check` across 2,130 files passed. The build/test/policy/format sequence took **91.26 seconds**.
No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** No additional checks beyond the countdown check above.

## Timed mission bonuses — November 14, 2026

The evejs comparison found timed rewards missing from Eden's otherwise shared mission settlement path.
New combat, delivery, mining and delivery-storyline offers now quote an additional **50% of their base ISK**
for turn-in within **six hours of acceptance**. This is explicit Eden policy, not a recovered CCP reward table.
Existing base ISK, LP and standing bands are unchanged. Negotiation and world reward scaling already applied to
base ISK also affect the bonus quote. The amount and interval are saved when the offer is created; waiting to accept,
reconnecting or restarting cannot reroll the quote. Completion at or after the exact deadline pays only the base reward.
Missing the bonus does not fail the mission or change its seven-day completion deadline.

The resident world owns the quote, acceptance timestamp, inventory consumption, wallet entries and mission closure.
The existing immutable checkpoint captures the bonus fields with the mission generation. Schema 158 adds zero-default
bonus columns; existing offers and accepted missions retain their old quotes without retroactive bonuses.
Fleet turn-in splits base and bonus independently among the same recipients, with each integer remainder going to the owner.
A separate native wallet entry records the bonus. Duplicate turn-in cannot pay again, and failed settlement rolls back
both payments and cargo consumption together.

The reference is local evejs **261108.1**, `server/src/services/agent/agentMissionRuntime.js`, SHA-256
`f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`; the release has no Git metadata.
Its timer and reward presentation identified the gap; no JavaScript or authored reward tables were imported.
[EVE University mission timers](https://wiki.eveuniversity.org/Missions#Bonus_timer) describes an acceptance-based bonus
window of ten minutes to six hours. Eden uses the upper bound for this initial policy.
Static inspection of build **3662168** `eve/client/script/ui/station/agents/agentDialogueUtil.pyj` confirmed
`bonusRewards` entries contain `(remainingTicks, typeID, quantity, extra, originalIntervalMinutes)`.
The original `code.ccp` SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
`appConst.typeCredits` is **29**, and `refAgentMissionTimeBonusReward` is **34**. Bound objective and journal reads
calculate remaining ticks from the current clock, retaining expired entries so the client can display its expired-bonus text.
[Carbon Blue Marshal.cpp, af0d65b](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp)
was consulted for the existing list/tuple representation; the codec is unchanged.

**Automated validation.** Tool and solution restores passed. The solution built with zero warnings/errors in **6.14 seconds**.
The final focused run passed **625/625 tests in 484.06 seconds**, using
`FullyQualifiedName~Eden.Protocol.Tests.Agents|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~WorldTuningTests|FullyQualifiedName~LoyaltyWalletServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`.
The catalog and formatting policy suites passed **8/8** and **9/9** cases; policy plus formatting validation took **28.04 seconds**.
CSharpier checked **2,128 files**; the 140-column check and `git diff --check` passed. No full .NET suite was requested or run.

Development began with the exact method filter
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionBonusTests.ResidentBonusSurvivesCheckpointAndSettlesAtTheExactDeadline`.
Its three boundary cases passed in **18.13 seconds** after correcting the test's Credits type expectation from 1 to 29.
A subsequent combined run passed 34/35 cases: the overflow fixture incorrectly assumed a wallet row already existed.
Creating that row fixed the fixture; its exact method passed in **7.35 seconds**, and the final run above includes the correction.
A missing test namespace import was also corrected during development. Coverage includes offered/native countdowns,
checkpoint/reopen, one tick before/exactly at/after expiry, stale and wrong-station rejection, overflow rollback,
idempotent migration, and fleet confirmation delayed across expiry. New persistence and settlement cases run only with
the resident world active; SQL is used for migration and checkpoint inspection.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Accept a new mission and check the native bonus countdown, then turn it in before the
bonus deadline and inspect the separate wallet journal payment.

## Warping out of The Blockade

On November 13, 2026, build 3662168 on server revision `b56bbca3` disconnected the pilot twice at 09:47:38 and
09:48:35 UTC. Both server logs reported `NPC movement needs a positive catalog maximum and cruise speed`.
The level-one Guristas pocket includes Minmatar Stasis Tower type **17606**, group **383**. The pinned catalog has no
maximum velocity or cruise speed for it. When the pilot entered warp, combat disengagement set the tower to Returning.
Refreshing the grid before the next motion tick tried to publish a return course for the tower.
[EVE University mission report](https://wiki.eveuniversity.org/The_Blockade_%28Guristas_Pirates%29_%28Level_1%29)

Disengagement now leaves stationary sentries and mission structures idle. Contact reads also treat those objects as stationary
if a saved navigation state predates the fix. Mobile NPCs retain their existing return courses. Local evejs **261108.1**
also stops a sentry when releasing its combat controller in `empireSentryRuntime.js`. The client still uses the bound
`beyonce.CmdWarpToStuff` call and the existing Destiny warp updates.
[Carbon Destiny Ballpark.cpp, 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)

**Automated validation.** The exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionLayoutTests.WarpingOutOfTheBlockadeDisengagesTheStationaryTowerAndCompletesWarp`
reproduced the server exception in both world modes before the fix. The corrected replay checks immediate post-disengagement
contacts, a bound warp request, station arrival, the persisted ship position and the unchanged tower position. The final
focused run passed 179 cases in 251.89 seconds. Its filter was
`FullyQualifiedName~MissionLayoutTests|FullyQualifiedName~MissionGateTests|FullyQualifiedName~NpcAggressionTests|FullyQualifiedName~NpcEwarTests|FullyQualifiedName~ResidentNpcEffectTests|FullyQualifiedName~NpcPursuitTests|FullyQualifiedName~NpcMissileTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~CapsuleerHaulerTests|FullyQualifiedName~CapsuleerMinerTests`.
The solution built with zero warnings and errors in 13.13 seconds. Both Python policy suites passed with 17 cases total,
and formatting verification passed for 2,013 files.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Update the Docker deployment, log in and warp from the mission pocket to a station.

## The Blockade stasis tower and railgun falloff — November 13, 2026

An existing client combat log for level-one Guristas **The Blockade** recorded 25 misses and one 3-point graze against the
Minmatar Stasis Tower from a group of 75mm Gatling Rail I turrets. The log has no shot distances or charge type.
Build 3662168 places tower type **17606**, dungeon object **490225** in dungeon **1938**, about **25.3 km** center-to-center
from the entry point. The 75mm Gatling Rail I has **6 km base optimal** and **3 km base falloff**. Antimatter Charge S halves
the base optimal. At **9 km** surface range, an unbonused fit with that charge has at most a **6.25%** chance per gun.
[EVE University mission report](https://wiki.eveuniversity.org/The_Blockade_%28Guristas_Pirates%29_%28Level_1%29) ·
[EVE University turret mechanics](https://wiki.eveuniversity.org/Turret_mechanics)

The automated replay locks the tower from the entry point and spends a round on a miss. It uses the native follow command
with a **2 km** stand-off, then lands a shot inside **2.5 km** and receives a Destiny shield-state update. Local evejs
**261108.1** `server/src/space/combat/laserTurrets.js` also computes separate surface-range and angular penalties.
Carbon Destiny's follow thrust adds both ball radii to the stand-off.
[Carbon Destiny Ballpark.cpp, 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp#L995-L1023)

**Automated validation.** The exact method filter
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionLayoutTests.BlockadeStasisTowerTakesRailgunDamageInsideOptimalRange`
passed both the file-backed and resident cases in 11.71 seconds. `MissionLayoutTests`, `MissionEncounterTests`,
`CombatDamageTests`, and `AmmunitionTests` passed 52 cases in 50.96 seconds. The solution built with zero warnings and
errors in 4.94 seconds. Both Python policy suites and formatting verification passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** In the existing mission, set Keep at Range to **2 km** and check the fitted railgun's optimal
with the loaded charge.

## Mining missions - November 12, 2026

Mining division 23 agents offer 23 reviewed, standalone missions across levels 1–4. The [content inventory](../missions.md#mining-content)
lists the offer pool and the faction-limited level-three ice mission. The pinned catalog provides the objective type and quantity,
entry object, offsets and stock for all 63 deposits. Deposit `dunRadius` gives units, and Eden derives the visible rock radius using
its existing asteroid geometry. Gas uses the catalog type radius. Existing standing and clone-grade gates apply. ISK and LP use
Eden's level bands and world multipliers, including Mining Connections for LP.

Acceptance seeds the private pocket and deposits in one transaction. Only the accepting pilot receives its scene objects and can
mine or survey the deposits. Normal mining cycles settle quantity and cargo together. Objective deposits omit residue and critical
bonus units. The final depletion marks the site objective complete. Station turn-in also checks ownership and quantity, then
consumes the required material and settles wallet, LP, standings and mission closure together. Quit, expiry and successful
turn-in remove the deposit rows. Public belts and mining NPCs use their existing deposit pools. Saved missions and asteroids
use the existing schema and checkpoint owners.

Native agent calls reuse the dungeon bookmark and the fetch objective reply. Build 3662168
`missions/client/ui/missionObjectiveData.pyj` maps `MissionFetchMine` and `MissionFetchMineTrigger` to a type-and-quantity
prompt and `FetchObjectAcquiredDungeonDone` to a type, agent, station and quantity. The original archive SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. The installed EVE.js **261108.1** mission
runtime SHA-256 is `f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`. Consulted Carbon Destiny
revision [27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)
for the existing AddBall and RemoveBall lifecycle and [EVE University mining missions](https://wiki.eveuniversity.org/Mining_missions)
for harvesting and return requirements.

**Automated validation.** The solution built with zero warnings or errors. In-process xUnit passed 233 focused cases:
77 agent cases in 128.38 seconds, 91 mining and Agency cases in 41.82 seconds, and 65 capsuleer and NPC mining
cases in 60.28 seconds. Development used the exact method
`Eden.Protocol.Tests.Agents.MiningMissionTests.PrivateMiningPocketPersistsDepletionAndPaysOnce`. Its SQLite and
resident-world cases cover native warp and tracker replies, observer isolation, warm read counters, partial depletion,
reopening, mining-hold turn-in, wrong-station rejection and duplicate reward prevention. Additional cases cover
catalog quantities, quit and exact expiry. The normal test host timed out at its sandboxed IPC connection.

Two resident belt-renewal SQL-budget assertions saw seven and eight commands against a maximum of six. Both failed
with the same counts on unchanged main `dd6ab78e`. Catalog, formatting and mission Python policies passed 8, 9 and 5
cases respectively. The catalog manifest, audit and fixture reproduced byte-for-byte. CSharpier checked 1,951 files
and the 140-column check passed. The standalone .NET style check could not connect to its build host's named pipe.

**Live acceptance.** Not performed. Agent client testing is disabled.

**Optional maintainer checks.** Accept a Mining division offer and verify the native journal warp, mining tracker and agent turn-in.

## Native mission objective tracker — November 11, 2026

The native `missionTrackerMgr` now reads accepted Eden missions instead of compatibility placeholders.
`GetMissionInfoItems` returns the current objective; `GetAllMissionObjectives` returns the available sequence;
`IsInActiveDungeonID` checks the selected pilot's system and actual mission-room positions, excluding warp.
`UpdateAllMissions` emits `OnMissionsUpdated` for the requested agents, including None for absent missions.
The scoped session monitor publishes changed goals and clears closed/expired missions without repeating unchanged updates.

Courier goals distinguish missing cargo, cargo ready for delivery, and completion at the destination station.
Combat goals cover travel, required enemies/structures, specific completion targets, retrieval cargo, and return to agent.
Typed Gameplay rules consume immutable World snapshots; Protocol owns objective tokens and text/numeric conversion.
The existing authoritative turn-in operation still decides rewards and consumes cargo. Tracking never grants rewards.

Resident snapshots depend on mission, room, structure, member, inventory, pilot, hull and position-membership changes,
with expiry at the earliest accepted mission deadline. Coordinate-only movement uses current resident pilot positions;
unchanged and absent views reuse the cached snapshot. No saved-world migration is required.

References: installed EveJs **261108.1**, `agent/missionTrackerMgrService.js` SHA-256
`667d5da427dd6b44d390ce52711df8b16fc0aab637f3c00f2a52bc047f749af8`, and
`agent/agentMissionRuntime.js` SHA-256 `f9039040331e109b166e9e73d916e11b58c16f13b652d40ba1fa0c4838daf7fa`.
The installation has no Git metadata. Inert inspection of build **3662168**, archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, checked
`missions/client/missionObjectivesTracker.pyj` and `missions/client/ui/missionObjectiveData.pyj`:
current objective arguments are text, objective-history arguments retain numbers, and specific targets have a nullable name ID.
[EVE University missions](https://wiki.eveuniversity.org/Missions) describes the objective and completion indicators;
the pinned client supplies the wire contract. Existing Blue adapters are reused without codec or Destiny changes.

**Automated validation:** Tool/solution restore, solution build (zero warnings/errors), both Python policy suites
(8 catalog and 9 formatting cases), formatting verification (1,687 files, including the 140-column check),
UTF-8/newline/trailing-whitespace checks, new documentation links/anchors and diff checks passed.
Final filter `(FullyQualifiedName~Eden.Protocol.Tests.Agents&FullyQualifiedName!~MissionContentTests)|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~SessionPerformanceTests`,
with `xUnit.MaxParallelThreads=4`, passed **268 cases in 193.24 seconds**; the complete sequence took **218.82 seconds**.
Focused tracker/protocol development coverage passed 33 cases. The initial exact courier filter was
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionTrackerTests.CourierTracksCargoDeliveryClosureAndReopenWithoutDuplicateUpdates`;
its two cases passed after correcting byte-string assertions. Coverage includes disk/resident paths, cargo moves,
active-mission reopen, undocking after delivery, closure, exact deadlines, room boundaries, target/retrieval rules,
encoded notification arguments and refresh deduplication. Empty and populated warmed reads assert zero SQL commands,
connections and fitting calculations. No full .NET suite was requested or run.

The first broader run was stopped after **229 passes and one failure**: the pre-existing diagnostics test expected
two reports although storage also emits `projection.fallback`. The same exact test failed on unchanged main
`a9e0596b`. Its assertion now checks exactly one report for each test-owned scope, retaining the SQL-count,
connection-count, timing and scope-isolation assertions. The corrected exact test passed independently and in the final run.
The interrupted run does not establish completion of its remaining cases.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Observe the native mission panel while picking up cargo and completing a combat objective.

## R&D agents and datacores — November 11, 2026

Station R&D agents now support **Start Research**, **Buy Datacores**, and **Cancel Research** through native
agent conversations. A pilot chooses one of the agent's offered science fields. Each agent has one project per
pilot; capacity starts at one and increases by one per trained Research Project Management level. Starting
requires Omega, Science V, the field skill at the agent's level, and effective standing eligibility. Unlike
ordinary level-one agents, R&D agents retain the negative-standing gate; corporation standing must also reach
two points below the normal level threshold. Starting and redeeming require docking at the agent's station.

Points accrue across offline time and restarts at
`(1 + (20 + 5 * Negotiation + effectiveAgentStanding) / 100) * (fieldSkill + agentLevel)^2` per day.
Fractional points are retained. A project stores its balance, rate, and settlement timestamp; settlement uses
the previous rate through that timestamp, then refreshes the rate for future time. Show Info projects accrued
points without changing the saved balance. Clock rollback cannot mint points. Each datacore costs **100 RP
and 10,000 ISK**, paid from the personal wallet and delivered to personal Item Hangar at that agent's station.
Cancellation requires confirmation and discards every unspent point with that agent.

The owning Gameplay research contracts/rules, Data project model, World transactions, and Protocol adapters
remain separate. Schema **140** adds `WorldResearchProject`, with a unique pilot/agent pair and monotonic project
identities. Redemption commits points, wallet journal entry (native datacore fee type **112**), and inventory
together. Concurrent redemptions serialize under existing ownership. Foreign/stale project identities, wrong
stations, inadequate points or ISK, stack overflow, and missing datacore mappings reject without partial changes.
R&D fields come from pinned `client/npccharacters.skills`; published group **333** datacores map back to fields
through dogma **182**, rather than a handwritten field/output table. Immutable catalog projections are shared.
Fields with no published datacore remain visible but cannot produce invented output.
An installed-catalog read-only audit found **244 R&D agents**, **19 fields**, and **17 fields with published
datacore mappings**; fields **11487** and **11858** have none. No installed world was changed.

Native `agents.SingleChoiceBox`, `GetQuantity`, and `YesNo` are server-to-client calls with correlated node call
IDs. The original `DoAction` response is deferred while other calls proceed; no world owner or SQL transaction
is held across player input. Both direct and `[key, substream]` response wrappers are accepted. Responses are
consumed once, pilot identity is rechecked, and project identity is revalidated when mutating. Embedded agent
binds retain their binding envelope after a dialog. `GetQuantity` receives only supported popup keywords;
`SingleChoiceBox` answers use the native `radioboxOptionNSelected` form. Failed/cancelled dialogs do not mutate.

Both journal routes now include seven-field research rows:
`(agentID, skillTypeID, pointsPerDay, currentPoints, level, quality, stationID)`.
Agent Show Info advertises the `research` service with `(skillID, effectiveSkillLevel)` entries and current
research data. Inventory and wallet notifications follow committed purchases. Research changes invalidate the
whole native journal: the pinned partial updater removes mission rows only before appending research rows,
so agent-specific invalidation would retain duplicate or cancelled projects. Other mission behavior is unchanged.

This implements passive datacore research. Daily bonus research missions, their standings rewards and storyline
progression remain unsupported; ordinary combat/courier missions are not substituted for them.

Gameplay references: [EVE University research missions](https://wiki.eveuniversity.org/Research_missions),
[datacore farming](https://wiki.eveuniversity.org/Datacore_farming), and
[agent eligibility](https://wiki.eveuniversity.org/Agent#R.26D_agents).
Inert inspection used stock build **3662168** `code.ccp`, SHA-256
`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`, including `appConst`, `eveCfg.CanUseAgent`,
station `agents`, `browserResearch`, and `journal`. The installed archive differed; relevant module bytecode
was compared with the stock archive rather than treating its archive hash as stock evidence. All six inspected
modules (`appConst`, `eveCfg`, station `agents`, `browserResearch`, `journal`, and `machoNetAddress`) matched
recursively in bytecode, constants, symbols and argument metadata. No client Python
was executed. Existing tuple/list/substream encoding was checked against
[Carbon Blue Marshal.cpp, revision af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp).
Secondary reference inspection used the local evejs snapshot's `researchRuntime.js` (SHA-256
`D6E8E398BB3FF9BA1F0711BA86BA1DCCA4707CD935D287C9760A8A8BDD0C6EE8`), `researchDialogue.js`
(`85744360855F688656AC6BD698D9BD7E9671E430C210BE178682EC4D00BC7648`), and research-field generator
(`776DF02A7F98CD96D34C4F188C1F931384F648DFD545CC4B7165E1231F0C7927`). That snapshot has no Git metadata;
the implementation uses Eden's own typed rules, SQLite transaction, and session architecture.

**Automated validation:** Final affected checks are recorded below. The initial exact development filter was
`FullyQualifiedName=Eden.Protocol.Tests.Agents.ResearchAgentTests.AccruesOfflineAndPurchasePersistsPointsWalletInventoryAndJournal`.
Tool and solution restores passed; the final solution build passed with zero warnings/errors in **0.93 seconds**.
Both Python policy suites passed (**8 catalog** tests in **2.780 seconds**, **9 formatting** tests in **0.033 seconds**).
Formatting verified **1,674 files** and the 140-character limit. No full .NET suite was requested or run.

The earlier broad development selection on `eb8443b1` plus pre-correction feature changes was deliberately
interrupted after **723.49 seconds** with **855 passed, 3 failed and 3 skipped** results reported; it did not
complete. Its failures were the unsupported stationless-agent advertisement, a rate-test fixture that assumed
Negotiation had rank one, and an existing scene performance test including cold owner/effect reads. The last
failure reproduced on unchanged `eb8443b1` (exact method filter
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionEncounterTests.WarmEmptyAndPopulatedMissionViewsUseNoSqlAndInvalidateAfterCommittedAcceptance`).
The benchmark now warms system effects before measuring empty reads and warms the new generation after NPC
creation; its unchanged zero-SQL/connection/fitting assertions pass. The stationless-agent and rate tests also
passed after correction. Final checks use current main `c4a94903` plus the complete feature and these fixes.
Other development corrections covered the missing fixture wallet, missing-map fixture column name,
floating-point balance arithmetic, and an attempt to decode an outbound-only object reference in a test.

Final feature filter:

```text
FullyQualifiedName~Eden.Protocol.Tests.Agents.ResearchAgentTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.AgentShowInfoTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.AgentInformationRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionEncounterTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionProtocolTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionPersistenceTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.TypedSessionTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.TargetLockSessionTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotBindingsTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.AgentDirectoryTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CharacterDeletionTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.InventoryPersistenceTests|FullyQualifiedName~Eden.Protocol.Tests.Industry.ScienceJobTests
```

The final feature selection passed **183 tests**, with **zero failures or skips**, in **115.86 seconds**
(feature build **1.45 seconds**). Raw baseline, interrupted-development, and final reports are retained under
ignored `artifacts/research-agents-20261111/` in the main checkout.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Open an eligible agent, select a science field, and inspect Industry's Research
tab; redeem datacores and check native wallet/hangar updates; cancel and confirm the journal row disappears.

## Corporation-to-agent Show Info header — November 9, 2026

The maintainer recalled a remaining failure when opening an agent from a corporation's Agents tab. This path
still failed before the earlier `GetInfoServiceDetails` correction could help: the pinned build **3662168**
`CharacterInfoWindow.update_description_caption_and_sub_caption` reads `agent.level` and **`agent.bloodlineID`**
from the local `agents.GetAgentByID` result before constructing the header. `Agents.__GetAllAgents` clones and indexes
the server's `agentMgr.GetAgents` rows without enriching them. `PanelAgents.GetAgentsOfLevel` clones and filters
the same directory by corporation and level. Eden supplied the level but omitted `bloodlineID` from those rows.
The direct `GetAgentByID` RPC added previously does not replace that local cache.

The typed catalog agent projection now retains the NPC's actual nullable bloodline. The native directory row and
both supplementary single-agent replies supply it. The value comes from `client/npccharacters.bloodlineID`,
matching the existing public character profile; no race-specific default is invented for missing data. The
directory remains shared and immutable, with no per-agent database lookup added to serialization. The previous
agent-service/mission availability behavior and character-selection gating remain in effect.

Secondary reference: local **evejs 261108.1**, `server/src/services/agent/agentMgrService.js`, SHA-256
**34544351A7AD85567BA55A4626AA5DB4304CBC10546466B547DBD271B3772C66**. Its `_buildAgentsTable` includes `bloodlineID`.
Primary evidence is inert bytecode inspection of preserved build **3662168** `E:/EdenDev/3662168/.eden-original-code.ccp`, SHA-256
**37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, particularly `characterInfoWindow`,
`station/agents/agents` and `info/panels/panelAgents`. The inspected modules are byte-identical in the staged archive.
Gameplay context follows
[EVE University's corporation → agent Show Info instructions](https://wiki.eveuniversity.org/Datacore_farming).
Existing Rowset/KeyVal/None encoding was checked against
[Carbon Blue Marshal.cpp revision fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp);
no codec or saved-world schema change is needed.

**Automated validation:** The exact regression
`FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.AgentDirectoryServiceTests.CorporationAgentSelectionSuppliesTheCachedBloodlineUsedByTheInfoWindowHeader`
first failed on the absent `bloodlineID` column (build **15.10s**, tests **5.63s**). After the correction, it and
the two courier Show Info regressions passed **3/3** (build **5.82s**, tests **8.35s**). The regression reproduces
corporation/level selection and checks the cached row used by the header against public and supplementary reads.
Catalog cases retain multiple bloodlines and None across service reopen; existing cases cover all 12 agent categories.
Final root validation passed tool/solution restores, solution build with zero warnings/errors, **102 focused .NET
tests in 31s**, both Python policy suites (**8 catalog + 9 formatting**), formatting (**1,554 files**), the 140-column
check and diff/documentation checks. The restore/build/test/policy/format sequence took **101.87s**. No full .NET
suite was requested or run. Focused filter:
`FullyQualifiedName~AgentDirectoryServiceTests|FullyQualifiedName~AgentDirectoryTests|FullyQualifiedName~AgentDirectoryPerformanceTests|FullyQualifiedName~AgentShowInfoTests|FullyQualifiedName~AgentInformationRulesTests|FullyQualifiedName~CorporationShowInfoTests|FullyQualifiedName~CourierServiceTests|FullyQualifiedName~CourierContractTests|FullyQualifiedName~CourierRulesTests|FullyQualifiedName~TypedInventoryTests`.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Restart the server, open an NPC corporation's Agents tab, and use Show Info on
an agent; check the caption, biography and Agent Info tab. Native rendering and tab construction remain unverified.

## Agent Show Info and related UI reads — November 9, 2026

The maintainer reported that agent Show Info does not work. Inert inspection of pinned build **3662168** confirms
`Info.UpdateDataCharacter` calls `UpdateDataAgent`, whose first operation is the agent moniker's zero-argument
`GetInfoServiceDetails()`. This route was missing. `Info.UpdateDataAgent` reads `stationID`, `level`, `services` and
`incompatible`; `Agents.ProcessAgentInfoKeyVal` dispatches on the string `agentServiceType`, and the mission service
consumer reads the boolean `available`. NPC headers skip the player security-status/public-profile parallel calls;
no security-status change is needed for this failure.

The bound handler now returns a named `utillib.KeyVal` with `agentID`, native station/level metadata, a typed mission
service list and a nullable compatibility message. A read-only World projection uses the selected pilot, saved
standings and clone grade, supported mission content, and unexpired offered/accepted missions. Pure Gameplay rules
derive the display state. Availability is false while a mission is active. An earned, unexpired storyline clears
its compatibility warning without advertising repeat offers. Unsupported research, locator, career, epic-arc and
other special services are not fabricated; their agents remain inspectable with an explicit limitation. No station
ID is invented for a space agent. Mission content filtering is shared with offer generation, preserving its existing
ordering and faction/corporation restrictions.

Show Info never calls the mutating journal/current-offer paths: reaching a deadline does not expire, close or replace
an offer, change standings, write contacts or issue notifications. Actual mission operations retain their existing
deadline settlement. Positional or unexpected keyword arguments reject before any offer processing, and the router
still requires character selection. The normal `machoVersion` metadata is accepted.

At the maintainer's request, the local **evejs** implementation was also used as a secondary reference to audit nearby
UI reads. It is an unpacked source tree without Git metadata; `server/package.json` identifies version **261108.1**.
Reviewed `server/src/services/agent/agentMgrService.js` (SHA-256
`34544351A7AD85567BA55A4626AA5DB4304CBC10546466B547DBD271B3772C66`) and
`server/src/services/agent/agentMissionRuntime.js` (SHA-256
`F9039040331E109B166E9E73D916E11B58C16F13B652D40BA1FA0C4838DAF7FA`), particularly the public agent records,
`getInfoServiceDetails`, mission service shape, career-completion cache and epic-arc status projection. Eden uses its
own typed rules and saved state; evejs's locator/research gameplay and client-notification behavior are not copied.

| Route | Implemented response and limits |
| --- | --- |
| Bound `GetInfoServiceDetails()` | New agent info reply, scoped to the selected pilot and bound active NPC agent. Works as an embedded first call during binding or as a later bound call. |
| `agentMgr.GetAgentStaticInfo(agentID)` and `GetAgentByID(agentID)` | New public KeyVal projections from the existing active NPC directory, including corporation, faction, division, level, location, locator metadata and the existing retired-quality baseline. The pinned local `GetAgentByID` still primarily uses `GetAgents`; these aliases also support evejs-compatible clients/tools. No contact/cache notifications are introduced. |
| `agentMgr.GetSolarSystemOfAgent(agentID)` | Ownership moved to the directory handler. Returns the actual catalog system, or None for a known agent without a known system; the previous implementation rejected that valid unknown-location case. |
| `agentMgr.GetCompletedCareerAgentIDs(agentIDs)` | Corrected the prior list to an integer-keyed dictionary with an explicit false entry for each distinct requested active agent. The native client calls dictionary `update` to prime its cache. Career chains are not implemented. Lists are limited to 1,000 IDs; invalid types, inactive/unknown agents, extra arguments and keywords reject. |
| `agentMgr.GetMyEpicArcStatus()` | New empty dictionary for Eden's absent epic-arc progression. The caller cannot supply another pilot ID. |
| `agentMgr.GetMessagesForEpicArcMissions()` | New empty dictionary matching the native controller's nested `get` fallback; Eden has no supported epic-arc message set. Extra arguments and keywords reject. |

Primary client evidence is the preserved original archive `E:/EdenDev/3662168/.eden-original-code.ccp`, SHA-256
**37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**: `infosvc.UpdateDataAgent`,
`characterInfoWindow`, the local agents service, `epicArcSvc.ReconstructController` and
`EpicArcController._GetMissionMessageID`. [EVE University's Agent Info instructions](https://wiki.eveuniversity.org/Datacore_farming)
describe level/location/compatibility inspection. Existing tuple/list/KeyVal/dictionary/None adapters reuse
[Carbon Blue Marshal.cpp revision fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp).
No codec, save schema or mission reward changes are made.

**Automated validation:** development began with
`.\tools\Test-Feature.ps1 -Filter 'FullyQualifiedName=Eden.Protocol.Tests.Agents.AgentShowInfoTests.NativeAgentInfoBindsAndLoadsServiceDetailsWithAdjacentDirectoryReads'`.
The initial test build used a nonexistent clock helper; after switching to the existing `AdvanceWallTime` helper,
both session/bind cases passed (build **6.79s**, tests **15.38s**). Focused regressions cover native fields and binding,
direct typed display rules, current access, active offers, exact deadlines, read-only expiry, storyline privacy,
space/special agents, malformed requests, directory aliases, bounded career caches, empty epic-arc maps and reopening
saved worlds, including a resident world. The first expanded run passed 24 cases and failed one because its new space
agent fixture had not been saved; after saving the fixture, that exact case passed (build **4.55s**, tests **6.34s**).
Final tool/solution restore and solution build passed with zero warnings/errors. The filter below passed **434 tests
in 3m 40s**, including **23 new cases** and the authored combat/delivery catalog, access restrictions, persistence and
protocol dependencies. Both Python policy suites passed (**8 catalog**, **9 formatting**); formatting verified
**1,529 files**, and width, documentation links, pinned-archive hash and diff/whitespace checks passed. The required
sequence took **247.74s**, against main baseline **cea55433** plus this change. Unrelated uncommitted market work in
the main checkout was excluded. No full .NET suite was run.

Focused filter:
`FullyQualifiedName~AgentShowInfoTests|FullyQualifiedName~AgentInformationRulesTests|FullyQualifiedName~AgentDirectoryServiceTests|FullyQualifiedName~AgentDirectoryTests|FullyQualifiedName~MissionProtocolTests|FullyQualifiedName~MissionPersistenceTests|FullyQualifiedName~MissionRulesTests|FullyQualifiedName~MissionContentTests|FullyQualifiedName~PilotServicesTests`.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Restart the server and open Show Info for an ordinary agent, an unavailable higher-level
agent and a special agent. Confirm the Agent Info and Standings tabs, location link and conversation button render.
Native rendering and interaction remain unverified; this read-only compatibility work does not enable deferred agent services.

## Opportunities mission details and three-dot menu — November 9, 2026

The Opportunities mission details page reported **Unexpected mission keyword arguments** because its objective read uses a named argument that the legacy conversation does not send. Inert inspection of the staged build-3662168 `code.ccp` (current staged archive SHA-256 **051a2f027309aa9e806273200c9f5e969cad8675f49ef97313ff57a6b4549bb9**) confirmed `jobboard/client/features/agent_missions/job.pyj`, `AgentMissionJob._get_objective_info`, calls the bound agent's `GetMissionObjectiveInfo(ignoreLocateCheck=True)`. `FleetMembersAgentMissionJob._get_objective_info` also supplies `charID`. Earlier records retain their historical archive hashes.

This milestone added the boolean `ignoreLocateCheck` and optional self `charID` to the bound objective read. The
[fleet mission link follow-up](#fleet-mission-links-in-opportunities--november-29-2026) extends the same read to
current fleetmates. Eden reads its own saved objectives without an agent-location check. Argument validation still
covers malformed values, unknown keywords, positional arguments and keywords supplied to other methods.

The tracked mission's **three-dot menu** separately reported **Invalid or unsupported agent mission request**. The same archive's `AgentMissionJob.get_menu` calls `evemissions/client/qa_tools.pyj`, `get_agent_mission_context_menu` / `_get_agent_context_menu`. For developer roles, building this menu immediately calls `Agents.IsCheatingWithAgent(agentID)` and `Agents.ShouldAlwaysAllowReplay(agentID)`; the local service forwards each as a zero-argument bound-agent RPC. Both now return native boolean **False**, matching the absence of Eden mission cheat/replay overrides. Known-agent validation still applies; arguments and service keywords still reject. No cheat mutation or administrative slash command is added.

The [EVE University mission guide](https://wiki.eveuniversity.org/Missions) describes Opportunities mission details and completion tracking. Consulted [Carbon Blue Marshal.cpp at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) for native boolean/None/dictionary preservation; mission-specific arguments are established by the pinned client above. The supplied screenshot is evidence of the rejection dialog, not post-fix live acceptance.

### Automated validation

The exact regression filter `FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionProtocolTests.OpportunitiesObjectiveReadsAcceptNativeKeywordsAndPreserveMissionState` reproduced the rejection in **4/4 cases** before the fix (build **8.48 seconds**, tests **8.88 seconds**), then passed **4/4** after the fix (build **5.02 seconds**, tests **13.92 seconds**). It covers offered/accepted combat and delivery missions, empty pre-offer reads, native keywords, byte-identical legacy replies and unchanged mission/notification state. Additional rejection coverage checks foreign pilots, malformed values, unknown keywords, invalid agents, positional arguments and other methods.

Before the three-dot-menu follow-up, tool restore, solution restore and solution build passed, with zero warnings/errors and a **4.98-second** build. That focused selection passed **70/70 in 46.76 seconds**:

`FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionProtocolTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionPersistenceTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.AgentDirectoryServiceTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.TypedCallResultTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`

The exact menu regression filter `FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionProtocolTests.OpportunitiesThreeDotMenuReadsDisabledCheatsWithoutChangingMissions` reproduced both missing status calls in **4/4 cases** before the menu fix (build **7.41 seconds**, tests **16.49 seconds**), then passed **4/4** after the fix (build **4.14 seconds**, tests **22.86 seconds**). It checks no-offer, offered and accepted missions, repeated reads, native False replies, malformed arguments, keywords, invalid agents and unchanged mission/notification state.

Final validation of both fixes passed tool restore, solution restore and solution build (**1.78 seconds**, zero warnings/errors). The focused selection above passed **74/74 in 66.89 seconds**. Both Python policy suites passed (**8 catalog and 9 formatting tests**, **1.56 seconds** together). Formatting, line width, documentation links/anchors and `git diff --check` passed. No full .NET suite was requested or run.

### Live acceptance

Not performed; agent client testing is disabled. Native rendering and input remain unverified.

### Optional maintainer checks

- After updating and restarting the server, reopen the tracked mission in Opportunities and confirm its details load without the dialog.
- Open the tracked mission's three-dot menu and confirm it appears without the unsupported-request dialog.

## Supported mission content expansion — November 9, 2026

Expanded the ordinary mission pool from **20 to 311 definitions**: **50 combat encounters, 177 ordinary deliveries and 84 delivery storylines**. The [content guide](../missions.md) lists combat families, reconstruction choices and delivery policy. The reproducible [catalog audit](../data/mission-support-3662168.csv) accounts for every one of the **2,892** pinned mission records. Its **2,581** blocked records distinguish specialized lifecycles, chains, missing roster/trigger research, singleton cargo, differing deadlines and known scripting gaps. Missing content remains a blocker even when the engine could represent the eventual verified encounter; this is not a claim that all historical mechanically feasible encounters have been reconstructed.

Added all remaining Hidden Stash level-one/two faction variants, all ten Duo of Death level-three/four variants, the remaining Pirate Nuisance factions, Serpentis Spies level two, four verified Pirate Campers variants, eight Seek and Destroy variants plus two supplier-specific catalog twins, and the second Scarlet template sharing its reviewed dungeon. NPC names resolve against pinned catalog types; optional/required groups, exact objective cargo and explicit room/gate identities retain the existing gameplay systems. Two old Pirate Nuisance rosters were swapped relative to their dungeon factions; **916 now uses Guristas and 920 Angel**. Scarlet retains the previously documented final-boss reconstruction and early escape/implant exclusions.

Admitted every catalog-complete standalone stack delivery in the ordinary/basic and generic-storyline lifecycles. Cargo volume supplies explicit Eden level bands because the client does not publish level assignments: **≤320 m³ level 1, ≤1,000 level 2, ≤5,000 level 3, larger level 4**. Original eight delivery assignments remain unchanged. Native names and English briefings, exact quantities and supplier faction/corporation metadata are retained. The existing route/reward/deadline policies remain explicit Eden choices. Legacy offers retain priority so expansion does not reorder the original cohort. Faction/corporation restrictions now filter offer generation and saved-offer acceptance, with rejection before cargo/state changes.

The [EVE University distribution reports](https://wiki.eveuniversity.org/Distribution_mission_reports) and [agent guide](https://wiki.eveuniversity.org/Agent) describe the delivery, division and storyline boundaries. Each added encounter records its specific University URL and revision in the embedded manifest; full export inputs and reconciliation notes are linked from the content guide. Corpus generation uses read-only build-3662168 catalog records and has no runtime network dependency. No protocol packets or schema changed: the save version remains **127**. The native client and Carbon source evidence in the preceding implementation records still apply to these reused mechanisms; no new Destiny/Blue behavior is inferred.

### Automated validation

Initial exact filter `FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionEncounterTests.EveryAuthoredNpcAlternativeHasACompletePinnedCombatProfile` passed **1/1 in 9.04 seconds**. The new manifest/faction exact filter passed **1/1 in 6.88 seconds** after correcting test imports and API names. The first combat matrix passed 36/38: its test expected every Scarlet wave to spawn immediately, and the offline fixture lacked the Blood battleship crystal loot dependency. The assertion now counts initial waves per room, and the exporter derives all ordinary loot enum dependencies. The corrected exact combat filter passed **38/38 in 37.01 seconds**.

The exact delivery filter `FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.EveryAdmittedDeliveryCanBeOfferedTransportedReopenedAndPaidExactlyOnce` passed **261/261 in 212.86 seconds**, covering every admitted ordinary delivery and generic storyline, saved cargo hand-in, reopen and duplicate-payment rejection. Storyline cases seed fifteen previous completions, then complete a real courier to cross the sixteen-completion threshold. The exact supplier-restriction filter passed **5/5 in 16.97 seconds**, including unchanged saved-offer state and cargo after rejection. These preliminary results precede integration of traffic change **df0aecc6** and the final validation below.

Integrated **df0aecc6** into the clean task checkout while preserving its traffic changes and these mission edits. Final tool restore, solution restore and solution build passed; the build took **10.53 seconds**, with zero warnings/errors. The affected selection passed **510/510 in 298.54 seconds**, including all **305 new content cases**, the existing mission/gate/container/structure/protocol coverage, NPC combat, wreck settlement and service registration:

`FullyQualifiedName~Eden.Protocol.Tests.Agents|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~Eden.Protocol.Tests.Loot.WreckTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~TypedCallResultTests`

The Python catalog policy, formatting policy and new mission admission suites passed **8/8, 9/9 and 5/5** in **3.11 seconds** for the commands. Formatting verification checked **1,387 files**, and the 140-column check and `git diff --check` passed. Both exporters reproduced the manifest, audit and fixture byte-for-byte: **311 definitions, 2,892 audited records, 553 types and 3,472 fixture source records**. Documentation links, final newlines and historical protocol records were verified. No full .NET suite was requested or run. Automated validation establishes this content milestone; live acceptance remains separate.

### Live acceptance

Not performed; agent client testing is disabled. Native presentation and gameplay feel remain unverified.

### Optional maintainer checks

- Accept an expanded Hidden Stash or Duo of Death offer, recover its objective cargo and turn it in.
- Cycle a distribution agent's offers and inspect an expanded delivery's name, briefing, cargo quantity and destination.

## Destructible mission structures and objectives — November 9, 2026

Authored mission structures are now real combat targets with catalog shield, armor, hull, resistances and signature radius. Their destruction can be required alongside enemy clearance, complete a designated objective directly, and release mission-owned recovery cargo. Added **The Hidden Stash (Angel Cartel), level 1**, mission **1226**, dungeon **314**. The ordinary pool now contains **twelve combat definitions**, four couriers and four delivery storylines. This supersedes earlier exclusions for authored destructible structures and destruction-released objective containers.

### Content and objective rules

The [EVE University report, revision 192015](https://wiki.eveuniversity.org/index.php?title=The_Hidden_Stash_(Angel_Cartel)_(Level_1)&oldid=192015), edited August 27, 2022 at 15:59, identifies a warehouse destruction/retrieval blitz, two groups of eight and four Gistii Hijackers, and **150 m³** of required cargo. The [EVE-Survival report](https://eve-survival.org/wikka.php?wakka=HiddenStash1an) is retained as the content source pointer. Pinned mission **1226** supplies **15 Small Sealed Cargo Containers**, type **16044**, **10 m³** each. Catalog geometry retains an empty gate lobby omitted from the report's single-pocket description: room **3399**, entry **66426**, gate **66425**, then room **3400**, entry **66471**.

Warehouse object **66472**, type **17787 (Starbase Storage Facility)**, is the explicit completion target and releases the required cargo. Objects **66431/66432/66433/66434** are optional destructible Cargo Rig, Pressure Silo, Power Generator and habitation-module structures. Their health comes from the pinned catalog. The warehouse's 600 shield, 500 armor and 700 hull are not substituted with ship health. The gate stays unlocked and defenders are optional for the documented warehouse blitz. NPC placement/alternative selection and shared acquisition behavior retain Eden's existing authored mission policy; exact report-specific group hold/aggro scripting and unspecified trade/ammunition loot are not reconstructed.

Typed objective rules combine enemy clearance with every required structure. Explicit completion targets can finish the combat requirement while optional structures and escorts remain alive. Clearing defenders alone cannot finish an outstanding structure requirement. Retrieval possession remains a separate requirement, recomputed from active Cargo Hold and the agent-station hangar, and turn-in consumes the exact cargo in the existing reward transaction. Killing an optional structure never invents objective cargo.

### Saved state and combat integration

World version **127** adds `WorldMissionStructure` membership, source-object identity, required/completion flags, destruction time and recovery-container emptiness, plus nullable NPC display names. The concurrently merged CONCORD feature keeps saved role **8** and schema version 126; structures use saved role **9** and upgrade saves to 127. Existing missions, inventory, quotes and NPCs retain their state; earlier NPC names remain catalog-derived. Structure targets use ordinary allocated global NPC identities recorded in their membership, avoiding a separate manually assigned NPC identity range. Acceptance creates their actor state and membership in one transaction; a failed acceptance leaves the offer and actor population unchanged.

The shared combat owner handles targeting, turret shots, physical missile impacts, manual drone attacks, health recharge, damage projection and checkpoints. A distinct `MissionStructure` role has no acquisition, retaliation, offensive EWAR, outgoing missiles, pursuit, regional respawn, pirate bounty, skill-point award or NPC-kill task credit. Catalog destruction-related standing/history handling remains with its existing owner. Structure bodies stay fixed in both resident and database-backed motion. The collision resolver preserves fixed input bodies while retaining the historical all-pairs response for moving actors; randomized swept-index comparisons now assert both contracts separately.

Fatal damage, saved destruction, objective progress and cargo creation commit together. Fatal retries, rollback, duplicate impacts, arrivals and reconnects cannot release another copy. Recovery cargo belongs to the mission pilot even when another pilot delivers the fatal shot. Structure actors never create ship wrecks or salvage. The dropped **Cargo Container type 23** uses the existing mission-container identity range and access/hold/capacity checks. It appears only after committed destruction, at the structure's location, and persists with the mission. Partial looting leaves the remainder; full looting saves an empty state and queues a native slim update. Completion, abandonment and exact expiry remove unclaimed cargo and retire surviving mission actors while preserving items already recovered.

Mission-site snapshots invalidate on mission structure membership/destruction/empty changes rather than every NPC coordinate or damage update. Authored mission losses are excluded from the regional population deadline, as anomalies already were, preventing a dead warehouse from forcing repeated population reloads after the ordinary respawn interval. Warm resident shots, observer reads and unchanged site reads have SQL, connection and fitting-calculation assertions.

### Native protocol and references

Inert inspection of build-3662168 `code.ccp`, SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**, covered `spaceObject/LargeCollidableStructure.pyj` (`Assemble`, `LoadModel`), `spaceObject/cargo.pyj`, `invControllers.BaseCelestialContainer.GetName` (ballpark slim names), and the previously recorded agent fetch/targeting routes. The structure renderer sets static rotation; its native entity slim still supplies catalog group/type, localized name, standings and damage state. Existing target-lock, weapon and drone calls own interaction; no new client RPC is introduced. A structure serializes as a local **rigid, massive ball**, without free-ball motion fields. Its health remains in the ballpark damage map, and committed destruction uses the existing exploding `RemoveBall` path. Recovery cans include personal loot rights and saved `isEmpty`; retained static-scene changes now publish `OnSlimItemChange`.

Consulted [Carbon Destiny `Thunkers.cpp`, revision 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Thunkers.cpp) for rigid-mode field omissions and [the same revision's `Ballpark.cpp`](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Ballpark.cpp) for `SetBallRigid`. Existing Carbon-backed collision response math is retained for moving participants. Source inspection and automated wire assertions do not establish native rendering or input acceptance.

Only explicitly bound large-collidable structures (group **319**) are admitted as damageable mission actors. Other scenery remains inert. This milestone does not add proximity/attack/threshold-triggered reinforcements, structure explosion area damage, repair-station support networks, optional randomized trade loot or every historical mission variant. Damsel/repair-station missions with those extra scripts are not silently admitted.

### Automated validation

Exact starting filter: `FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionStructureTests.HiddenStashWarehouseDestructionReleasesPersistentCargoAndCompletesOnlyAfterRetrieval` passed both file-backed and resident cases in **11.41 seconds**. The new turret fixture initially lacked targeting attributes; after supplying its range, scan resolution and lock slots, the exact turret/rollback filter passed **2/2 in 8.71 seconds**. The structure class then passed **19/19 in 30.67 seconds**. After adding acceptance rollback and regional-deadline coverage, the combined structure/collision selection passed **44/44 in 23.73 seconds**. The initial formatting pass identified one long SQL definition; it was split without an exception.

Stable-code tool restore, solution restore and solution build passed; the build took **5.92 seconds**, with zero warnings/errors. The affected selection passed **876/876 in 339.67 seconds**, including **21 new structure cases**, and covered the shared turret, missile, drone, collision, scene, NPC population/AI, migration, wreck, anomaly and registration boundaries:

`FullyQualifiedName~Eden.Protocol.Tests.Agents|FullyQualifiedName~Eden.Protocol.Tests.Flight|FullyQualifiedName~LiveCombatObjectTests|FullyQualifiedName~LiveSimulationTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~NpcPopulationTests|FullyQualifiedName~NpcEwarTests|FullyQualifiedName~NpcMissileTests|FullyQualifiedName~NpcGuardTests|FullyQualifiedName~NpcSceneUpdateTests|FullyQualifiedName~NpcCatalogSharingTests|FullyQualifiedName~NpcSkillPointRewardTests|FullyQualifiedName~MissileCombatTests|FullyQualifiedName~CombatDroneTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Loot.WreckTests|FullyQualifiedName~CombatAnomaly|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~TypedCallResultTests`

Both Python policy suites passed **8/8** and **9/9** in **1.68 seconds** for the policy commands. Formatting verification, the 140-column check and `git diff --check` passed. Both exporters reproduced checked-in data: **20 definitions, 243 types and 961 source records**. Documentation links, UTF-8/final newlines and preservation of historical mission records were verified. No full .NET suite was requested or run. The primary checkout contained unrelated in-progress changes; integration uses the clean task checkout so those files remain intact.

The feature branch result above covers **509af58**, before CONCORD **fb283f1e** reached `main`. Clean-checkout integration resolved the shared role enum and migration owner: published CONCORD role **8** remains unchanged, mission structures use **9**, both schema upgraders remain active, and the combined save version is **127**. The migration test now reopens both version-125 and version-126 saves and asserts the saved role values. Its initial integration build stopped at EF1003 on concatenated test PRAGMA text; a fixed-literal switch removed that issue. The exact migration filter passed **2/2 in 6.85 seconds**.

Post-integration tool/solution restores, solution build (**3.23 seconds**, zero warnings/errors), both Python policies and formatting verification passed. The combined integration selection passed **428/428 in 155.14 seconds**, including **22 structure cases**:

`FullyQualifiedName~Eden.Protocol.Tests.Agents|FullyQualifiedName~ConcordTests|FullyQualifiedName~CrimewatchTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~NpcMissileTests|FullyQualifiedName~NpcEwarTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~PilotTurretTests|FullyQualifiedName~PilotMissileTests|FullyQualifiedName~PilotDroneTests`

### Live acceptance

Not performed; agent client testing is disabled. Native structure graphics, destruction effects, health bars and cargo interaction remain unverified.

### Optional maintainer checks

- Accept The Hidden Stash, use the entrance gate, lock and destroy the warehouse, recover the 150 m³ objective cargo (or make multiple trips), and turn it in at the agent's station.
- Partially damage a structure and reconnect; confirm its health and location, then destroy it and check the recovery can appears once and changes to empty after looting.

## Combat item retrieval and mission containers — November 9, 2026

Combat retrieval now combines saved combat progress with personally owned objective cargo. Added **The Spy Stash (Guristas), level 3**, mission **1770**, dungeon **558**: an empty entrance, two combat pockets, unlocked acceleration gates and a protected Officer's Quarters containing **five Classified Report - Station Defenses**, type **22222**, totaling **0.5 m³**. The ordinary pool now contains **eleven combat definitions**, four couriers and four delivery storylines. This supersedes earlier blanket exclusions for combat retrieval and mission containers; other bespoke mission scripts remain separate work.

### Content and persistence

The [EVE University report, revision 218641](https://wiki.eveuniversity.org/index.php?title=The_Spy_Stash_(Guristas_Pirates)&oldid=218641), edited September 7, 2024, supplies the selected roster and final-pocket blitz. The [EVE-Survival report](https://eve-survival.org/wikka.php?wakka=SpyStash3gu), edited February 22, 2017 at 13:34 UTC, independently identifies the reports and their quantity. The newer University count of three initial elite frigates takes precedence over the older count of four. Initial-pocket enemies and final sentries are optional; the five final ships are required. Random battleships and unspecified drug loot are excluded because their exact selection/probability is unavailable. Fixed placement and alternative selection retain Eden's existing reconstruction policy.

Pinned `client/missions/1770.killMission` supplies objective type **22222**, quantity **5**, and dungeon **558**. The catalog binds rooms **18410/18411/18412**, gates **810928/810930**, and container object **810942**, type **22223**, group **306 (Spawn Container)**, category **11 (Entity)**. The container's localized name is **Guristas Officer's Quarters**. Its entity category is admitted explicitly; other entity anchors are still excluded from scenery.

Acceptance creates container contents atomically in ordinary saved inventory. Container IDs use a dedicated mission-instance range and stable authored container slots, distinct from scenery, NPCs and wrecks. Reads, repeated arrivals and reconnects never seed or refill contents. Partial pickup preserves the source stack and creates a real cargo split; full pickup moves its existing identity. No world-schema migration is needed: saved mission membership and saved inventory already own all required state. Containers persist for the accepted mission rather than receiving wreck expiry or salvage behavior.

Eden explicitly protects the Officer's Quarters until the required combat objective is settled, following the report's final-ship blitz. This is an authored guard requirement, not a recovered general CCP container-lock script. Opening and taking revalidate acceptance, exact expiry, pilot ownership, solar system, saved active-ship position and the **2,500 m surface-distance** boundary. Native requests reject warp and session transitions. Transfers reuse the existing wreck transfer operation for quantity, item identity, destination-hold eligibility, capacity and transactional inventory changes; wreck authorization/lifetime/salvage remain with their existing owner. Empty containers remain openable without regenerating loot. Finishing, quitting or expiring removes unclaimed contents and invalidates old bindings; already recovered cargo remains ordinary owned inventory until turn-in or disposal.

Clearing the guards alone does not complete retrieval. Journal reads recompute possession from the pilot's current active-ship Cargo Hold or personal agent-station hangar. Cargo in another station, another ship, a nested container, specialized hold or another owner's inventory does not count. Losing or moving the reports removes completion eligibility. Turn-in requires docking at the agent's station and consumes exactly five reports across stable item-ID-ordered stacks in the same transaction as ISK, LP, standings and mission closure. Missing cargo, failed payment and repeated completion cannot pay or consume twice; extra reports survive. Shared fleet cargo/reward hand-in and destructible-container objectives remain unsupported.

### Native protocol and references

Inert inspection of build-3662168 `code.ccp`, SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**, confirmed `agentDialogueUtil._ProcessObjectiveEntry` unpacks **fetch** as `(dropoffOwnerID, dropoffLocation, cargo)`, with cargo `typeID`, `quantity`, total `volume` and `hasCargo`. Fetch objectives accompany a separate dungeon entry; courier transport objectives and acceptance gifts remain distinct. Briefing keywords include the objective type, quantity and agent-station destination. Completed combat and current cargo possession are represented separately, while completed mission history retains completion after consumption.

Native `invbroker.GetInventoryFromId` obtains a location-scoped container binding. `GetSelfInvItem`, `List`, and existing ship `Add`/`MultiAdd` paths expose and move the saved items, with normal `OnItemChange` notifications. The container slim carries its localized name and catalog entity-standing thresholds (**-11/11**): pinned `bracketVarious.GetIconColor` classifies this entity as an NPC object and consults its entity-standing component. Supplying these fields avoids the historical missing-threshold overview error path. These are automated protocol assertions, not native presentation acceptance.

Consulted [Carbon Destiny Ball.cpp, revision 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Ball.cpp) for shared ball-state/motion ownership. This work uses the existing local rigid-ball scene writer and inventory wire adapters; Blue and Destiny layouts are unchanged. The mission-specific loot and turn-in rules come from typed Eden operations, the pinned catalog/client and the gameplay reports above.

### Automated validation

Exact starting filter: `FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionRetrievalTests.SpyStashRetrievalUsesNativeContainerInventoryPersistsAndConsumesReportsOnce`. Both file-backed and resident cases passed in **11.17 seconds** after correcting explicit entity admission and test setup for native inventory-row materialization and reconnect scene entry. The initial combined retrieval/protocol/encounter/wreck selection passed 50 cases and exposed a warp test that was still aligning; the test now waits for actual warp with the existing simulated clock. The corrected retrieval class passed **9/9 in 27.71 seconds** before final metadata assertions were added.

The first final combined run passed **530/531**; the new slim-metadata assertion incorrectly treated a native `SlimItem` instance as a bare dictionary. Correcting that test adapter passed the exact `FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionRetrievalTests.ContainerRejectsWrongOwnerShipSystemRangeAndInvalidTransfersWithoutChangingContents` filter **1/1 in 6.46 seconds**. The subsequent final selection passed **531/531 in 147.24 seconds**:

`FullyQualifiedName~Eden.Protocol.Tests.Agents|FullyQualifiedName~Eden.Protocol.Tests.Flight|FullyQualifiedName~Eden.Protocol.Tests.Loot.WreckTests|FullyQualifiedName~Eden.Protocol.Tests.Docking.TypedInventoryTests|FullyQualifiedName~Eden.Protocol.Tests.Docking.DockedServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Information|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~CombatAnomaly|FullyQualifiedName~Eden.Protocol.Tests.Inventory.ItemTrashTests`

This includes **12 retrieval cases**, typed guard/range rules, native fetch and container records, ordinary cargo notifications, partial/full pickup and `Add`/`MultiAdd` routing, ownership/ship/system/quantity/hold/capacity/warp rejections, guard-only completion rejection, moving cargo away, wrong-station hand-in, exact consumption with excess remaining, payout rollback, stale/empty/expired containers, abandonment and file-backed/resident checkpoint reopen. Existing agent, wreck, inventory, flight, information, anomaly and registration boundaries remain covered by the affected selection.

Tool restore, solution restore and final solution build passed; the solution build took **3.73 seconds** with zero warnings/errors. The Python catalog and formatting policy suites passed **8/8** and **9/9**, with **1.39 seconds** for the policy commands. Formatting verification, the 140-column check and `git diff --check` passed. Both exporters reproduced the checked-in output: **19 definitions, 239 types and 943 source records**. Relative documentation links, UTF-8/final newlines and preservation of historical mission records were verified. No full .NET suite was requested or run.

The first push encountered a concurrent portrait update on `main`. The mission commit rebased cleanly onto **a6ee5ec3** with no conflicts. Post-integration tool/solution restores, solution build (**5.95 seconds**, zero warnings/errors), both Python policy suites and formatting verification passed. The post-integration filter `FullyQualifiedName~Agents.MissionRetrievalTests|FullyQualifiedName~Agents.MissionProtocolTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~CharacterPortraitTests` passed **65 tests in 15.16 seconds**, with **one unrelated optional portrait-adapter check skipped** because `EDEN_TEST_CLIENT_ROOT` was unset. The 531-case result above covers the unchanged mission implementation before that rebase; all retrieval and native mission protocol cases were exercised again after integration.

### Live acceptance

Not performed; agent client testing is disabled. Native container presentation, opening interaction and gameplay feel remain unverified.

### Optional maintainer checks

- Accept The Spy Stash, bypass the first combat pocket, defeat the final ships, open the Officer's Quarters and recover the reports; confirm the native fetch display and agent-station turn-in.
- Partially loot the container, reconnect, and confirm only the remaining quantity is available before finishing the mission.

## Keyed acceleration gates and ship restrictions — November 9, 2026

Mission gates now enforce catalog ship lists, race restrictions and prohibited fitted-equipment lists, with authored reusable or consuming cargo keys. Added **Dread Pirate Scarlet**, mission **15237**, dungeon **4227**, as playable reusable-key content. The ordinary pool now contains **ten combat definitions**, four courier definitions and four delivery storylines. This record supersedes the key/ship-list exclusions in the earlier gate milestone while preserving that historical record.

### Gate eligibility and keys

`allowedShipsList` and `disallowedFittedTypesList` resolve through typed `client/typelist` records. Category, group and type inclusions/exclusions use the shared `InventoryTypeList` rule, also used by item trashing: exclusions apply at their own level before the next, more specific inclusion. A specific type inclusion can therefore override a group exclusion; a specific type exclusion still wins. Hull lists and allowed races intersect. Race zero remains admissible under the native client's race check. Explicit hull/race restrictions replace the default blacklist, rather than silently banning explicitly admitted hulls. The default blacklist now also includes build-3662168 **Command Carrier group 5120**. Prohibited equipment checks cover fitted modules, rigs and subsystems, including offline equipment; cargo items do not count as fitted equipment. Rejections produce readable gate errors. This milestone does not add a server-driven native ship-restriction-window notification.

Gate keys are explicit typed bindings in the mission content file because the pinned dungeon connections do not supply a key requirement. The server requires the exact item type and quantity in the activating pilot's active ship Cargo Hold. Other owners, stations, nested containers and specialized holds do not supply keys. Reusable keys remain in cargo. The [fleet window follow-up](#fleet-follow-windows-on-keyed-mission-gates--november-29-2026) covers Scarlet followers. Consuming keys pay across stable item-ID-ordered stacks in the activation transaction and publish native inventory changes before flight updates.

The [EVE University gate guide](https://wiki.eveuniversity.org/Acceleration_gate) describes key and ship restrictions. Its older canceled-warp key wording is reconciled with [CCP's January 16, 2025 PVE patch](https://www.eveonline.com/news/view/patch-notes-version-22-02): a consumed key unlocks that gate for that character for the site, surviving departure and logout until downtime. Eden saves that unlock by mission instance, catalog gate object and pilot. Repeated activations, canceled alignment and reconnect/restart do not consume a second key before the reset deadline. Eden applies the next **11:00 UTC** boundary from the [daily downtime reference](https://wiki.eveuniversity.org/Server_downtime), without shutting down the local server. A new mission, another gate or another character needs its own unlock. The included Scarlet gate is reusable; consuming-key behavior is validated with real saved-world transactions and checkpoint reopen, rather than claiming additional admitted consuming-key encounters.

The flight owner validates navigation and disruption against a copied course before committing gate access. The world operation rechecks mission membership/expiry, active hull, fit, range and room locks inside the key transaction. Only a successful transaction publishes the prepared movement and inventory changes. Missing keys, rejected ships/equipment, failed transactions and invalid navigation do not charge keys or start warp. The same active gate course acknowledges duplicate requests without paying again. Existing deadspace bypass protections remain in force for deadspace missions.

### Dread Pirate Scarlet content

The [EVE-Survival report](https://eve-survival.org/wikka.php?wakka=DreadPirateScarlet4), edited **October 20, 2020 15:52 UTC**, provides the key and roster evidence. Gate **969329** requires reusable **Gate Key type 2076**; its catalog destination beacon is **969330**. Gates **969331** and **969333** lead to beacons **969332** and **969339** without another key requirement. The ordered rooms are **22286, 22287, 22288, 22289**.

The last initial-pocket battleship drops one key into its own wreck. Earlier battleships do not drop it, including after the final objective is already complete. Key loot, NPC destruction, wreck ownership and ordinary loot commit or roll back together. Existing wreck transfer rules deliver the key to cargo. A brought key can bypass the initial guards. Final-pocket **Anire Scarlet type 2072** completes the objective; remaining escorts are optional and completion cannot pay twice. Mixed-faction groups receive their respective catalog faction corporations, and offer selection checks every authored enemy faction against the issuing agent's faction.

Eden chooses one explicit report alternative per room: Serpentis initial guards, Guristas second-pocket escorts, the report's Serpentis/Guristas third-pocket group and mixed final-pocket defenses. This is a documented reconstruction, not recovered random selection. Earlier Scarlet escape/early-kill/implant scripts, optional station loot, exact group aggro and historical respawn variants are excluded. Only the final Scarlet target is spawned. The report explicitly permits direct fleet warps into these **normal-space** pockets, so this mission does not receive the deadspace redirection used by Guristas Spies and The Assault. Local geometry remains catalog-derived with Eden's existing room placement.

World version **125** adds `WorldMissionGateUnlock` and saved member key-loot fields with zero defaults for existing members. The migration is idempotent and preserves existing NPC deaths, waves and reward quotes. It does not retrofit new loot onto previously saved members or change earlier accepted mission identities.

### Native and reference evidence

Inert disassembly of build-3662168 `code.ccp`, SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**, covered `evedungeons/client/util.pyj` (`GetDungeonShipRestrictions`, nested `IsTypeValid`, `GetDungeonShipRestrictionsTypeListID`), `evedungeons/common/constants.pyj`, the ship restrictions window and the unchanged `movementFunctions.RealActivateAccelerationGate` route. It confirms type-list/race intersection, the race-zero exception, replacement of the default blacklist for explicit restrictions, and one-ID `keeper.ActivateAccelerationGate` calls. No game or client code was executed.

Consulted [Carbon Destiny Ball.cpp at 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Ball.cpp), alignment/warp-state methods. Key authorization now precedes publishing the existing aligned course; no Blue or Destiny packet layout changed.

### Automated validation

Exact starting filter: `FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionGateAccessTests.ScarletDropsOneReusableKeyAndNativeGateRejectsMissingCargoWithoutStartingWarp` passed both file-backed and resident cases in **10.86 seconds**. The initial combined gate/encounter/trash checks passed **86/86**. A later combined run passed 132 cases but exposed a nested transaction in the checkpoint test helper's lazy pilot-context setup; the fixture now resolves its context before opening its write transaction. Both corrected consuming-key cases passed, followed by the exact consuming-key/migration selection passing **3/3 in 7.28 seconds**.

Coverage includes key drop rollback and exactly one final-battleship key, drops after objective completion, missing/foreign-owner/remote/specialized-hold keys, reusable retries, consuming payment across multiple stacks, payment rollback, per-character/per-gate isolation, native inventory changes before flight, checkpoint reopen, exact downtime expiry, old-version migration, type-list inclusion precedence, default Command Carrier rejection, race-zero behavior, and online/offline prohibited fits. Final Scarlet death and exactly-once reward completion have real-world coverage. Consuming payment uses real saved-world transactions; the admitted Scarlet gate exercises reusable activation through native routing and the actual flight owner.

Final tool restore, solution restore and solution build passed with zero warnings/errors; incremental solution build took **0.65 seconds**. The affected filter `FullyQualifiedName~Eden.Protocol.Tests.Agents|FullyQualifiedName~Eden.Protocol.Tests.Flight|FullyQualifiedName~Eden.Protocol.Tests.Fleets|FullyQualifiedName~Eden.Protocol.Tests.Bookmarks|FullyQualifiedName~TackleTests|FullyQualifiedName~NpcEwarTests|FullyQualifiedName~CombatAnomaly|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~Eden.Protocol.Tests.Inventory.ItemTrashTests|FullyQualifiedName~Eden.Protocol.Tests.Loot.WreckTests` passed **544/544 tests in 171.62 seconds**. Both exporters reproduced the checked-in files apart from platform newlines: **18 mission definitions, 221 types and 891 source records**. The Python catalog and formatting suites passed **8/8** and **9/9** in **0.779 seconds** combined. Formatting verification, the 140-column check and `git diff --check` passed; policy plus formatting checks took **19.20 seconds**. Documentation links, UTF-8/final newlines and preservation of all earlier protocol records were checked. No full .NET suite was requested or run.

### Live acceptance

Not performed; agent client testing is disabled. Native presentation, gate input and gameplay feel remain unverified.

### Optional maintainer checks

- Accept Dread Pirate Scarlet, verify the initial gate rejects missing cargo, loot the last battleship's Gate Key, and activate the gate; confirm the key remains in cargo after returning.
- With a catalog-restricted gate, compare an allowed hull with a prohibited hull and fitted-equipment variant; verify the rejection message and unchanged ship position.

## Multi-room missions and acceleration gates — November 9, 2026

Added saved, independently advancing mission rooms and native acceleration-gate travel. This supersedes the single-room admission boundary in the original mission record below. The supported pool now contains nine combat definitions, four courier definitions and four delivery storylines. Existing single-room missions retain their saved identities, NPCs, progress and reward quotes.

### Content and gameplay

| Added content | Level | Mission / dungeon | Rooms |
| --- | --- | --- | --- |
| The Guristas Spies | 1 | 875 / 213 | Empty entrance 2711, then combat room 2710 |
| The Assault, Guristas | 4 | 2537 / 888 | Empty lobby 17283, combat rooms 17284 and 17285 |

Geometry, gate types/radii, room entry beacons and NPC combat profiles come from build 3662168. The catalog connections identify only their source objects; `missions-3662168.json` therefore binds each gate explicitly to a destination room and its catalog entry beacon. Room ordering/destinations are authored bindings, not a recovered destination field. Eden places consecutive rooms 50,000 km apart on separate grids, preserving local geometry relative to each entry beacon. This spacing and axis are Eden placement policy; catalog editor coordinates and gate orientation are not presented as exact live topology. Gate objects with NPC anchor metadata remain visible; their encounter roster is spawned separately.

The [Guristas Spies report](https://eve-survival.org/?wakka=GuristaSpies1), edited July 14, 2012, supplies eight frigates in its combat pocket. [The Assault report](https://eve-survival.org/wikka.php?wakka=Assault4gu), edited October 16, 2017, supplies its two combat rosters and reinforcements. The March 1, 2018 04:27 UTC completion clarification on that report supersedes its older group-three blitz advice: Eden requires the final room's initial enemies and its two reinforcement waves. The first combat room is optional. Variable reinforcement quantities use the report's upper bounds; a highest-bounty candidate is fixed as the trigger and the remaining alternatives exclude it. These deterministic choices are Eden reconstruction policy. The first room has 13 initial enemies and eight reinforcements; the final room has 24 initial enemies, eight reinforcements and two final cruisers. Trigger deaths advance only their own room, including when a later room has already started.

The [EVE University acceleration-gate reference](https://wiki.eveuniversity.org/Acceleration_gate) supports the 2,500 m activation range, disruption rejection and ship/kill locks. Eden measures the range between surfaces, using the catalog gate radius and current ship radius. The admitted gates have no key or narrower ship-list requirement; Eden's default admission policy rejects capsules and capital ship groups. A typed room-clear lock exists for future authored bindings. Catalog gates with additional ship/race/fitting restrictions reject admission until implemented. Key consumption, keyed missions, restricted ship lists, branching content and structure-controlled reinforcement suppression remain unsupported. The Assault's optional structure/loot interactions, exact group aggro scripts and native gate orientation are not reconstructed.

The [deadspace reference](https://wiki.eveuniversity.org/Deadspace) supports entry redirection and blocked internal warps. All ordinary point, object, bookmark and fleet warp commands share the flight-owner check: an external target inside an active mission pocket redirects to its entrance, and intra-complex warp attempts reject. Warp-out remains available. Pocket boundaries use the existing 250 km contact radius; this is Eden's finite-grid approximation. Gates use the existing aligned warp course and native warp effects rather than a teleport. Positive disruption also rejects a stabilized ship's gate activation and cancels a gate's alignment. Normal warp-core behavior remains owned by the existing tackle rules.

World version 124 adds `WorldMissionRoom`, keyed by mission and catalog room ID. Arrival starts only that room once; waves and killed members survive reconnects, checkpoints and restart. Legacy single-room progress falls back to its existing `WorldMission.Wave` without recreating NPCs. Completed objectives retain gates, scenery and deadspace access until mission turn-in, quit or expiry; closing the mission removes its scenery and retires remaining mission NPCs through the existing owner. Wrecks keep their normal lifecycle. Mission-site caches depend on both mission and room rows, preserving warm reads without SQL or fitting work.

### Native protocol evidence

Inert disassembly of build-3662168 `code.ccp`, SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**, confirmed `eve/client/script/ui/services/menuSvcExtras/movementFunctions.pyj`, `RealActivateAccelerationGate`, calls `keeper.ActivateAccelerationGate(itemID)`. `violateSafetyTimer=1` belongs to the enclosing local `sessionMgr.PerformSessionChange` call, not the remote method. Valid activation returns Python None and queues existing Destiny `WarpTo` and warp-effect commands. Repeated activation of the same active course acknowledges without restarting it; malformed arguments, keywords, missing/wrong-system/distant gates and unavailable ships reject.

Consulted [Carbon Destiny Ball.cpp at 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Ball.cpp), `IsWarpish`, `IsAligningForWarp`, `IsWarping` and `IsAlignedForWarp`, for alignment/effect-stamp semantics. Gate travel reuses Eden's existing implementation; no Destiny binary layout or Blue codec changed. No client was launched.

### Automated validation

Exact starting filter: `FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionGateTests.GatedMissionKeepsEntranceEmptyAndStartsCombatOnlyInDestinationRoom`. It exposed the NPC-anchored gate exclusion; the corrected exact test passed. Further focused cases cover native scene publication and None/warp replies, repeated activation, wrong-system/distant/closed gates, capsule rejection, disruption before and during alignment with and without stabilization, independently advancing rooms, delayed earlier-room triggers, final-room completion, exactly-once rewards, checkpoint reopen, legacy world upgrade and warm read counters. Boundary tests verify that a stand-off landing inside a pocket redirects even when its requested anchor is outside. Development fixture/system/clock expectations were corrected. One overlapping development rebuild hit the already-running testhost's file lock and ran no tests; the final sequence below ran sequentially.

Final tool restore, solution restore and solution build passed with zero warnings/errors; solution build took **5.10 seconds**. The combined filter `FullyQualifiedName~Eden.Protocol.Tests.Agents|FullyQualifiedName~Eden.Protocol.Tests.Flight|FullyQualifiedName~Eden.Protocol.Tests.Fleets|FullyQualifiedName~Eden.Protocol.Tests.Bookmarks|FullyQualifiedName~TackleTests|FullyQualifiedName~NpcEwarTests|FullyQualifiedName~CombatAnomaly|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~TypedCallResultTests` passed **475/475 tests in 152.79 seconds**, covering the final code. Both mission exporters reproduced their checked-in outputs exactly apart from platform newlines: **17 definitions, 185 types and 767 source records**. The Python catalog and formatting policy suites passed **8/8** and **9/9** cases in **0.757 seconds** combined. Formatting verification, the 140-column check, changed-file UTF-8/final-newline validation, documentation links and `git diff --check` passed. Policy plus formatting verification took **20.39 seconds**. No full .NET suite was requested or run.

### Live acceptance

Not performed; agent client testing is disabled. Native gate presentation, input and camera feel remain unverified.

### Optional maintainer checks

- Restart the updated server, accept The Guristas Spies (level 1), and activate the entrance gate; verify the gate model, warp camera and destination overview.
- In The Assault (level 4), traverse both gates and return after docking/reconnecting; verify completed rooms retain their progress and final-room completion allows one reward payment.

## Mission-tracker refresh compatibility — November 9, 2026

This historical compatibility-only behavior is superseded by the [native tracker implementation](#native-mission-objective-tracker--november-11-2026).

The maintainer supplied an accepted-mission conversation screenshot showing **"Invalid mission tracker request."** The earlier handler recognized only `GetMissionInfoItems(agentID)` while claiming the entire `missionTrackerMgr` service. Inert inspection of the pinned build-3662168 archive (SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**) established four native calls in `missions/client/missionObjectivesTracker.pyj`: `UpdateAllMissions(agentList)` takes one Python list, while `GetMissionInfoItems`, `GetAllMissionObjectives` and `IsInActiveDungeonID` each take one agent ID. The info-panel consumer enumerates all-objective replies, so None is not valid for that collection read.

A dedicated selected-pilot handler now owns those four calls. Valid batch refreshes return None; current legacy info returns None; all legacy objectives return an empty native list; active legacy dungeon membership returns native False. Every supplied ID must identify a catalog agent, and malformed argument shapes, unknown agents and unexpected keywords reject. Empty batch lists and empty keyword maps are accepted. Unknown methods remain unsupported. These calls do not create offers, mutate objectives, issue rewards or emit notifications.

Eden's ordinary mission sites do not register the legacy tracker's event-driven objective sequence or dungeon membership. This correction removes the missing-call errors and supplies the correct empty shapes; it does **not** implement that legacy progression language. Actual mission state, objective progress and combat bookmarks continue through the existing journal, `GetMissionObjectiveInfo` and native mission notifications. The [EVE University mission guide](https://wiki.eveuniversity.org/Missions) distinguishes the tracked completion indicator from the mission details. Consulted [Carbon Blue Marshal.cpp at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) for tuple/list/None/boolean preservation; no codec changed.

### Automated validation

Exact development filter: `FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionProtocolTests.LegacyTrackerRefreshAndReadsUseNativeShapesWithoutChangingMissionState`. Both combat and courier cases first failed against the previous handler on the native batch refresh. After correction, both passed in **8.29 seconds**. Coverage exercises refresh before an offer, repeated refresh/read cycles after acceptance, the empty batch, special-agent IDs without offers, None/list/boolean response types, malformed tuples/lists/agent IDs, unexpected keywords, unknown methods and unchanged saved mission state/notifications. Actual native objective replies remain available after tracker calls.

Final tool restore, solution restore and solution build passed with zero warnings/errors. The affected filter `FullyQualifiedName~Eden.Protocol.Tests.Agents|FullyQualifiedName~AgentDirectory|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **114/114 tests in 15.41 seconds**. Both Python policy suites passed (**8/8** catalog and **9/9** formatting cases in **1.15 seconds** combined). Formatting verification, the 140-column check and `git diff --check` passed; policy plus formatting verification took **25.87 seconds**. No full .NET suite was requested or run.

### Live acceptance

Not performed; agent client testing is disabled. The screenshot records the original tracker dialog, not acceptance of this correction.

### Optional maintainer checks

Restart the server with the updated build, reopen the accepted mission and toggle tracking; verify the tracker-request dialog no longer appears and mission details remain usable. Legacy tracked objective progression remains outside this compatibility correction.

## Blank combat conversation correction — November 9, 2026

The maintainer's follow-up screenshot shows an empty Ogyura Unao conversation with an offer already recorded. The earlier header correction removed a missing remote call but did not establish that the objective HTML could be built. Static inspection of the same pinned build-3662168 archive and an isolated automated invocation of `agentDialogueUtil.GetMissionObjectiveHTML` reproduced **`TypeError: list indices must be integers, not NoneType`** with Eden's combat reply. `_ProcessDungeonData` tests whether `shipRestrictions` is present, then uses its value as an integer list index. A present None is invalid.

Combat dungeon replies now omit unavailable optional `shipRestrictions`, `briefingMessage` and `ownerID` fields. Omitting the briefing override retains the native default objective text. They also omit dungeon `completionStatus` until completion: the native renderer interprets a present zero as a failed site and strikes out its text, whereas an unfinished site requires the field to be absent. The required `objectiveCompleted` remains None while unfinished and becomes one at completion; the top-level mission completion status is unchanged. No mission selection, rewards or persistence rules changed.

References remain the [EVE University mission guide](https://wiki.eveuniversity.org/Missions), the pinned archive SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**, and [Carbon Blue Marshal.cpp at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp). This correction changes the wire adapter, not the Blue codec.

### Automated validation

Exact regression filter: `FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionProtocolTests.CombatObjectiveOmitsUnavailableNativeOptionalFieldsAndOnlyReportsSettledCompletion`. Both incomplete and complete cases failed against the previous reply because `shipRestrictions` was present; both pass after the correction. An isolated renderer probe evaluated actual round-tripped Eden objective replies for levels one through four, combat and courier, unfinished and finished: **16/16 produced HTML**, and unfinished views contained no failed/struck-out site marker. This used extracted renderer functions with stand-in catalog/localization/service lookups; no client module initialization, game startup, UI or interactive acceptance occurred. An initial diagnostic export lacked the standing needed for higher-level offers; adding fixture standing resolved that setup failure. Initial probe failures from incomplete stand-ins and an over-specific text assertion were corrected before the final result.

Final tool restore, solution restore and solution build passed with zero warnings/errors. The combined filter `FullyQualifiedName~Eden.Protocol.Tests.Agents|FullyQualifiedName~AgentDirectory|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **112/112 tests in 16.68 seconds**. The Python catalog and formatting policy suites passed **8/8** and **9/9** cases in **0.96 seconds** combined. Formatting verification, the 140-column check and `git diff --check` passed; policy plus formatting verification took **26.38 seconds**. No full .NET suite was requested or run.

### Live acceptance

Not performed; agent client testing is disabled. The screenshot establishes the remaining failure after the header correction; native rendering remains unverified in a running client.

### Optional maintainer checks

Restart the server with the updated build and reopen Ogyura Unao's offered mission. Verify the briefing, objective and action buttons appear, with the unfinished combat site shown without failed/struck-out text.

## Agent conversation header correction — November 9, 2026

The maintainer supplied an **Ogyura Unao Level 1** conversation screenshot showing "Invalid or unsupported agent mission request." Static inspection of the pinned build-3662168 archive (SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**) confirmed that ordinary agents use `AgentDialogueWindow`; its `GetBriefingHTML` calls `GetAgentHeader`, which calls the bound agent's previously missing zero-argument `GetAgentLocationWrap`. This call occurs before the window renders its briefing. `agentDialogueUtil.LocationWrapper` consumes a dictionary containing `typeID`, `locationID` and `solarsystemID` for a station location. Eden now returns those fields from the existing catalog station directory, independently of any mission offer. Extra arguments and agents without a supported station location reject.

The same window's `GetObjectiveHTML` directly indexes `missionCompleted`, `missionDeclined`, `missionQuit` and `missionCantReplay`. Conversation replies now include all four false defaults and set the applicable terminal event flag. This preserves the objective visibility contract after the header read succeeds. The new regression follows the native embedded binding, greeting, automatic request, location, and objective reads; verifies catalog station identity and no offer created by the header read; and rejects extraneous location arguments. Direct wire cases cover greeting, offer, acceptance, completion, decline and quit flags.

References: [EVE University missions](https://wiki.eveuniversity.org/Missions), reconciled with the pinned client's legacy conversation route; [Carbon Blue Marshal.cpp at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp), consulted for native dictionary/value preservation. No codec or gameplay selection rules changed.

### Automated validation

The exact regression filter is `FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionProtocolTests.OrdinaryAgentConversationProvidesNativeLocationHeaderAndEveryObjectiveStatusFlag`. It first reproduced the missing handler failure. A subsequent run exposed an incorrect expected station type in the test; the expectation was corrected to fixture catalog type **52678**.

Final tool restore, solution restore and solution build passed with zero warnings/errors. The corrected exact regression passed in **14.49 seconds**; the combined filter `FullyQualifiedName~Eden.Protocol.Tests.Agents|FullyQualifiedName~AgentDirectory|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **110/110 tests in 14.56 seconds**. Both Python policy suites passed (**8/8** catalog and **9/9** formatting cases in **1.16 seconds** combined). Formatting verification, the 140-column check and `git diff --check` passed; policy plus formatting verification took **22.19 seconds**. No full .NET suite was requested or run.

### Live acceptance

Not performed; agent client testing is disabled. The supplied screenshot establishes the original failure, not acceptance of the correction.

### Optional maintainer checks

Restart the server with the updated build and reopen Ogyura Unao's conversation; verify the station header, briefing and objectives render.

## Ordinary agent missions — November 9, 2026

Implemented a first playable ordinary-agent cohort: saved offers, acceptance, objectives, completion, expiry, decline/defer/quit, ISK and LP payments, agent/corporation standings, and delivery storylines. This record supersedes the earlier empty mission-journal boundary; the historical [agent-directory record](characters.md#catalog-agent-directory-and-saved-agents) remains evidence for that earlier revision.

### Admitted content and provenance

The build-3662168 catalog contains mission text, cargo definitions and dungeon geometry, but not complete NPC group rosters or the general ordinary-agent offer-selection table. Eden therefore uses a small explicit offer pool. Templates match the agent's level and supported division; an agent does not offer combat against its own faction. Repeated requests retain the same saved offer. Closed offers advance a saved sequence through the pool. This is authored Eden selection policy, not recovered CCP offer selection.

| Content | Levels | Catalog mission IDs |
| --- | --- | --- |
| The Angel Cartel Spies | 1–4 | 896, 897, 890, 892 |
| Eliminate a Pirate Nuisance, Angel and Guristas variants | 1 | 916, 920 |
| The Blockade, Guristas variant | 1 | 2924 |
| Move The Goods | 1–4 | 2912–2915 |
| A Special Delivery, storyline | 1–4 | 2919–2922 |

Combat quantities, alternative NPC identities, reinforcement triggers and completion targets come from the dated [EVE-Survival mission reports](https://eve-survival.org/?wakka=MissionReports). `src/Eden.World/Agents/missions-3662168.json` records each report URL and edit date. `tools/Export-MissionCatalog.py` reproduces those numeric bindings against the pinned catalog; `tools/Export-MissionFixture.py` exports offline test inputs. The courier and storyline level assignments and reward weights are explicit Eden policy. Layouts, cargo types/quantities, names, briefings and NPC statistics remain catalog-derived.

The Angel level-four report's "Tribunis" spelling resolves to pinned **Gistatis Tribunus**. Its stasis tower resolves to the catalog Angel Stasis Tower. The Blockade report's generic Starbase Stasis Tower resolves to the Minmatar Stasis Tower placed in catalog dungeon 1938. Legacy web probabilities of 50/100 on destructible/overseer sentries convert to fractions; ordinary ship probabilities retain their existing representation. This is a catalog compatibility interpretation, covered by direct rule and real-profile tests.

Only single-room combat layouts are admitted. Staging rooms and acceleration gates are not silently skipped. Blood Raider/Guristas Spies and other gated encounters, level-five encounters, mining missions, career chains, research, COSMOS, epic arcs, faction warfare and other special-agent services remain unsupported. Level-five reward/access rules exist for future content; an empty supported pool rejects the request. Optional structure/container loot, report-specific proximity messages, exact spawn distributions and unspecified scripting are not reconstructed. Existing NPC wrecks, salvage, bounties and kill-related standing/security changes retain their normal shared owners.

### Agent access

Ordinary basic agents use pinned `eveCfg.CanUseAgent`: level one is available regardless of negative standings. Levels 2/3/4/5 require **1/3/5/7** effective standing with the agent, corporation or faction, and **each** effective standing must be strictly greater than **−2**. Comparisons use unrounded values. Connections applies to neutral/positive ordinary standings, Criminal Connections to neutral/positive pirate standings, and Diplomacy to negative standings. These bonuses are mutually exclusive and apply to the remaining distance to +10 at 4% per skill level. Pinned factions excluded from social skill bonuses remain excluded. Alpha skill limits come from the pilot race's pinned clone-grade record; level-four and level-five missions require Omega.

The server checks access when requesting and accepting an ordinary offer, including direct or forged native calls. Losing access after acceptance does not prevent returning an already completed mission. Special agents do not receive ordinary-agent access merely because they appear in the directory. Storyline agents require their actual saved invitation; their catalog level one does not replace the invitation's earned mission level.

### Reward policy

These are the user-agreed base completion rewards. A saved template difficulty weight selects a value inside the level band; repeated reads, reconnects and restarts cannot reroll the quote.

| Level | Base ISK | Base LP | Corporation gain | Storyline faction gain |
| --- | --- | --- | --- | --- |
| 1 | 100,000–300,000 | 500–1,500 | 0.05–0.1% | 1.5–2.0% |
| 2 | 400,000–600,000 | 2,000–2,500 | 0.1–0.3% | 3.0–4.0% |
| 3 | 1,200,000–1,800,000 | 3,000–4,000 | 0.2–0.6% | 5.0–6.5% |
| 4 | 4,000,000–6,000,000 | 6,000–11,000 | 0.8–1.5% | 7.5–9.3% |
| 5 | 10,000,000–20,000,000 | 12,000–25,000 | 2.0–3.5% | None |

Negotiation adds 5% ISK per effective skill level; the relevant division Connections skill adds 10% LP per level; Social adds 5% per level to positive standing gains. Quotes include these skills at offer creation and are retained on acceptance. Agent standing uses the same percentage as corporation standing for this initial cohort. A gain of fraction `g` changes raw standing `s` to `s + (10-s)*g`, capped at +10. Native standing reads remain raw; the client applies effective-standing display bonuses. Rewards commit with mission completion, cargo consumption and standing history. Duplicate/stale completion cannot pay again. LP belongs to the offering agent's corporation and can be spent through the existing LP store.

Regular missions do not grant faction standing. After 16 completions of the same level for the same faction, a reachable, unoccupied storyline agent receives a saved delivery offer at that level. Selection uses shortest gate distance, then stable agent ID; a high-security issuing agent selects a high-security storyline destination. Busy/no reachable candidates leave the earned counter pending. This first implementation paid agent, corporation and direct faction standing for storylines with zero LP. It preceded faction relationship propagation and the current storyline standing and tally rules.
[UniWiki mission rules](https://wiki.eveuniversity.org/Missions) ·
[UniWiki standings](https://wiki.eveuniversity.org/NPC_standings) ·
[Storyline progress and completion standings](#storyline-progress-and-completion-standings--november-29-2026)

Bounties, loot and salvage are additional to mission completion ISK. This cohort does not add time bonuses or corporation mission tax. Offers and accepted missions each have a saved seven-day deadline. One free decline per agent is available every four hours; a second decline inside that interval is explicitly rejected instead of inventing an unsourced penalty. Quitting and expiry close the mission without rewards. Negative mission-standing penalties remain unimplemented; the access checks and positive reward rules above are implemented.

### Native protocol and persistence

Inert inspection of build **3662168**, `code.ccp` SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**, covered `eveMoniker.GetAgent`, `Agents`, `OldMissionController`, native objective/reward builders, `agentDialogueUtil`, `ActiveMissionController`, the journal, mission job provider, movement bookmark functions, `standingUtil` and `eveCfg.CanUseAgent`. No client code was executed and no client was launched. Consulted unchanged [Carbon Blue Marshal.cpp at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) for native tuple/list/instance preservation; no codec or Destiny format changed.

Agent monikers bind `agentMgr` with the agent character ID and retain a distinct pilot-lifetime reference per agent. Conversations return `((message, actions), lastActionInfo)`; message pairs use catalog content IDs. Action IDs include the saved offer identity, rejecting stale accept/complete calls. Native objective, briefing, mission journal, standing-preview and keyword replies use named adapters. The journal's first list contains ten-field mission tuples; the second research list remains empty. Combat bookmarks use `WarpToLocation` through ordinary personal/fleet flight operations. Docked, foreign, unaccepted and wrong-system mission warps reject. Native objective cards receive actual progress; the separate legacy tracker event language is not fabricated.

The maintainer supplied a screenshot of an empty station Agents tab during implementation. Inert inspection of `dockedUI/agents.pyj` and `Agents.GetAgentTimers` established that the panel calls each bound agent's `GetReplayTimestamp(characterID)` before rendering any rows. That missing read is now handled with None for the initial cohort, which has no replay lock; foreign-character requests reject. A focused regression exercises the exact embedded bind/timer call for ordinary, career and storyline directory entries without creating offers. The screenshot establishes the original presentation failure, not acceptance of the correction.

World schema **123** adds saved missions, mission NPC membership, per-faction/level completion counters and per-agent decline timestamps. Migration preserves existing pilots, inventory and balances and is idempotent. Acceptance issues real courier cargo at the agent station. Completion requires docking at the delivery station and consuming personally owned cargo from the active ship's cargo hold or personal destination hangar; unrelated owners, containers and contract escrow do not satisfy the objective. Combat arrival spawns once for every observer, and fatal shared NPC settlement records wave/trigger progress atomically. Finished/abandoned missions retire surviving mission NPCs. Typed mission-scene snapshots invalidate on committed mission changes and expire at the exact saved deadline; warmed empty and populated reads perform no SQL or fitting calculation. Checkpoints preserve mission/NPC identity, losses, deadlines and quotes.

### Automated validation

Focused mission development tests cover agreed reward boundaries and skills, ordinary access thresholds and each negative cutoff, Alpha skill admission, rejection/unchanged-state, concurrent request/accept, cargo delivery and exactly-once rewards, forced rollback, expiry/decline boundaries, storylines, native bindings/replies/notifications/warp, all admitted combat levels and NPC alternatives, sentry web compatibility, trigger overlap/final-target completion, resident cache counts, rollback and checkpoint/reopen.

Required root validation passed tool restore, solution restore, solution build with zero warnings/errors and **317 affected .NET tests in 107.18 seconds**, followed by the catalog policy suite **8/8** and formatting policy suite **9/9**. After the station-panel timer correction and NPC-alternative audit, the final restore/build and **103 mission/directory/binding/hosting tests passed in 25.02 seconds**, including **47 mission-specific cases**. The final Python suites passed again in **2.32 seconds**; formatting and 140-column checks and `git diff --check` passed. Both numeric content and offline fixtures reproduced against the installed read-only catalog. No full .NET suite was requested or run.

Broad filter: `FullyQualifiedName~Eden.Protocol.Tests.Agents|FullyQualifiedName~AgentDirectory|FullyQualifiedName~NpcEwar|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~NpcSceneUpdateTests|FullyQualifiedName~CombatAnomaly|FullyQualifiedName~IdleAnomalyFrameTests|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~LoyaltyStoreTests|FullyQualifiedName~LoyaltyWalletServiceTests|FullyQualifiedName~CharacterInteractionHistoryTests|FullyQualifiedName~InteractionHistoryPersistenceTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`.

Final follow-up filter: `FullyQualifiedName~Eden.Protocol.Tests.Agents|FullyQualifiedName~AgentDirectory|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`.

### Live acceptance

Not performed; agent client testing is disabled. Native window rendering, objective refresh and flight presentation remain unverified.

### Optional maintainer checks

1. Restart the server with the updated build. On a developer pilot use `/tr me 60003754` to dock at **Perimeter II - Moon 1 - Caldari Navy Assembly Plant**; open level-one Security agent **Ogyura Unao (3012018)** from the station Agents list. Level-one access has no standing prerequisite.
2. Accept and complete a combat mission; verify the objective location, NPCs, completion, ISK/LP and standing history in native windows.
3. Complete a courier mission through real cargo movement and verify the offer/progress survives reconnecting.

## Mission layout corrections — November 9, 2026

All 50 admitted combat mission definitions have matching templates in the local evejs Security mission
packs. Their separation of native room geometry, entity anchors, fixed batteries and reconstructed
populations identified unused fields in Eden's own build-3662168 catalog. This milestone corrects the
existing mission pool; it does not admit additional mission definitions or import evejs authored
rosters, rewards, gate inference or JavaScript.

The reference packs were compiled from dungeon build 3579973 against server SDE 3396210. Local source
fingerprints, with no Git metadata available in the supplied release:

| Pack | SHA-256 |
| --- | --- |
| `evejs-security-missions-level-1-1.1.10.json` | `aac8b94379e9315aa08d98cc70c3e2c119fd43403c488899a39fd91f0f55ae6f` |
| `evejs-security-missions-level-2-1.1.9.json` | `04765eddeb4a5825e32d98347babccee1463b5cd5b73a56c6e7af874c4d05df5` |
| `evejs-security-missions-level-3-1.1.9.json` | `f59bcb999336ddd52045af6ab9e82701431fdefaaf2508871aa8f51d0cb42fd1` |
| `evejs-security-missions-level-4-1.1.9.json` | `351fe341993c14c2dc039ce9e4f7549175ad07e9950d8d423425dd16dda56376` |

Previously a group's reported distance became its positive-X position, and the global wave slot
became its Y coordinate. Every wave therefore formed a vertical line, ignoring native directions and
battery locations. `MissionCatalog` now retains room-local anchors, initial/reinforcement flags and
per-anchor aggression ranges. Positions are measured from that room's explicitly bound entry object,
then translated by its existing room offset and the saved mission location. This avoids applying a
lobby origin to destination-room coordinates.

Fixed batteries with a matching native type and spawn stage use their individual positions without
formation offsets. Mobile groups select eligible native anchors by proximity to their reported range;
anchors within 1,500 metres of the best range match share groups in stable object-ID order. Members
are spaced in 1,500-metre rings, with shared-anchor counts preventing two groups from occupying the
same starting points. Each room's first authored wave is treated as initial even when its global wave
index is nonzero. Missing stage metadata falls back to the room's mobile anchors; missing or exhausted
battery matches retain the report-distance fallback. These association and spacing rules are explicit
Eden policies, since native `npcGroupingID` records do not disclose their rosters.

Native scenery is no longer dropped merely because an NPC group is attached to it. Existing category
and invisible-beacon filters remain in effect. Mission objects also use the shared
[dungeon collision geometry correction](combat.md#anomaly-warp-in-collision-correction--november-9-2026),
so ore quantities and authored visual bounds do not become giant solid spheres, and non-interactable
decorations remain non-solid. Objective structures, containers and gate ownership/lifecycle retain
their existing explicit bindings.

NPC type selection, member identities, wave/room progress, required/optional groups, triggers, cargo
carriers and reward settlement are unchanged. Saved NPC positions are not relocated or rerolled;
newly started rooms and future waves use the corrected placement. No schema migration or reset is
required. Courier and storyline delivery placement is unaffected.

Independent gameplay references are [Duo of Death (Guristas, level 3)](https://wiki.eveuniversity.org/Duo_of_Death_%28Guristas_Pirates%29_%28Level_3%29)
and [Dread Pirate Scarlet](https://wiki.eveuniversity.org/Dread_Pirate_Scarlet). Catalog positions take
precedence over approximate report distances. Existing wire serialization and movement remain based
on [Carbon Destiny Thunkers.cpp at 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp);
this change does not alter Blue, transport or Destiny formats.

**Automated validation.** The Duo of Death battery-position regression failed before implementation
and passed after correction. Focused coverage checks all 50 existing combat definitions, native
scenery and room transforms, fixed batteries in five mission variants, separated Guristas Spies
groups, initial/reinforcement selection, invalid range rejection, transaction rollback, repeated
arrival and resident checkpoint/reopen without relocation. Every combat-room entry is also checked
against solid geometry with a 500-metre-radius hull. The development filter
`FullyQualifiedName~Eden.Protocol.Tests.Agents` passed **457 cases** (267-second test duration;
269.62-second invocation). It completed before a requested stop took effect, so it was not interrupted.

After adding the entry-clearance and later-room regressions, final root validation passed **154
focused .NET cases** (81-second duration) with this filter:
`(FullyQualifiedName~Eden.Protocol.Tests.Agents&FullyQualifiedName!~Eden.Protocol.Tests.Agents.MissionContentTests)|FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters`.
The delivery/expansion matrix already covered by the broad run was not repeated. Tool restore,
solution restore and build (zero warnings/errors), the catalog policy suite (8 cases, 0.729 seconds),
formatting policy suite (9 cases, 0.015 seconds), mission content suite (5 cases, 0.007 seconds),
formatting verification (1,429 files, maximum 140 characters), source fingerprints, documentation
links/encoding/whitespace and diff checks passed. Ordered final validation took **108.69 seconds**.
No full .NET suite was requested or run. Final TRX:
`artifacts/feature-tests/results/mission-layout-final/mission-layouts.trx`; broad development TRX:
`artifacts/feature-tests/results/6deca9f2204e48e4a7bb107b05540c85/tests.trx`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Inspect Guristas Spies and a Duo of Death destination pocket for
separated groups, native battery positions, scenery and stable arrival.

## Resident mission sites and research agents

Mission scene reloads, pocket arrival, objective tracking, acceleration gates and mission containers
use the resident world during live play. The first room spawns through the same action as later waves.
Consumed gate keys and per-pilot unlocks commit together. Failed cargo moves preserve the container and
its contents. Accepted mission expiry and tracker refresh use the same world action as the affected rows.

Agent information reads observe accrued research. Project start, rate settlement, cancellation and datacore
purchases use resident actions. Research points, wallet debit, delivered inventory and the service journal
commit together. Checkpoints use the existing project and unlock tables.

The pinned catalog supplies mission restrictions, room geometry, and research fields. Gameplay references
are [acceleration gates](https://wiki.eveuniversity.org/Acceleration_gate) and
[R&D agents](https://wiki.eveuniversity.org/Agent#Research_agents). The local EveJS 261108.1 comparison
used `deadspaceWarpPolicy.js` (SHA-256 prefix `BB21382CF4B83932`) and `researchRuntime.js`
(`D6E8E398BB3FF9BA`).

**Live acceptance.** Not performed. Agent client testing is disabled.

**Automated validation.** Build passed with zero warnings or errors. The mission gate, retrieval,
structure, tracker, research, mining and DED/Ghost site filter passed 114 cases in 2 minutes 14 seconds.
The two direct-file and resident research replacement cases passed after the checkpoint ordering
adjustment. Both Python policy suites and formatting checks passed. The earlier broader development
run was stopped after a checkpoint fixture failure. The corrected structure failure case passed in
the focused run.

**Optional maintainer checks.** None.


## Avenge a Fallen Comrade — November 14, 2026

Nine definitions join the ordinary Security offer pool, bringing the total to **343**: 59 combat,
177 ordinary courier, 84 courier storyline and 23 mining definitions. The complete 2,892-row
catalog audit now leaves 2,549 records blocked.

| Catalog missions | Enemy / level | Completion |
| --- | --- | --- |
| 1180, 1181 | Angel / 1 | Destroy Habitat; 14 optional guards |
| 1177 | Guristas / 2 | Destroy Habitat; 19 optional guards |
| 1179, 1199 | Serpentis / 2 | Destroy Habitat; 18 optional guards |
| 1200, 1565 | DED / 1 | Destroy all six DED soldiers |
| 1201, 1566 | DED / 2 | Destroy Habitat; 16 optional guards |

Each definition keeps its native entrance lobby, acceleration gate, room-local geometry and supplier
restrictions. Catalog twins are admitted only by the existing exact `killMission` equivalence rule.
No mission cargo is issued or required. Habitat destruction can complete the objective with guards
remaining; clearing guards alone cannot complete it. The ordinary resident mission owner handles
acceptance, destruction, tracker updates, payout and checkpoints. No new persistence path is added.

The Habitat is catalog type 19715, group 494 (`Deadspace Overseer's Structure`), with positive
shield, armor and hull health. Explicitly authored mission structures now accept this group alongside
319. Decorative objects and clouds remain invalid objectives. The existing rigid mission-structure
role supplies targeting, damage and motion behavior; no Blue or Destiny format changes were needed.

**Comparison and sources.** The local evejs checkout has no Git metadata. Compared content packs:

- `evejs-security-missions-level-1-1.1.10.json`, SHA-256
  `aac8b94379e9315aa08d98cc70c3e2c119fd43403c488899a39fd91f0f55ae6f`.
- `evejs-security-missions-level-2-1.1.9.json`, SHA-256
  `04765eddeb4a5825e32d98347babccee1463b5cd5b73a56c6e7af874c4d05df5`.

Those packs bind these mission IDs to the same reports but label their generic
`destroy_all_encounters` completion provisional. Their source dungeon build is 3579973 and target
build is 3396210; Eden independently binds report facts to its own build-3662168 catalog. No evejs
implementation or generated template is copied. Reviewed EVE University revisions:
[Angel level 1 (209636)](https://wiki.eveuniversity.org/index.php?title=Avenge_a_Fallen_Comrade_(Angel_Cartel)_(Level_1)&oldid=209636),
[Guristas level 2 (203235)](https://wiki.eveuniversity.org/index.php?title=Avenge_a_Fallen_Comrade_(Guristas_Pirates)_(Level_2)&oldid=203235),
[Serpentis level 2 (193385)](https://wiki.eveuniversity.org/index.php?title=Avenge_a_Fallen_Comrade_(Serpentis)_(Level_2)&oldid=193385),
[DED level 1 (191580)](https://wiki.eveuniversity.org/index.php?title=Avenge_a_Fallen_Comrade_(DED)_(Level_1)&oldid=191580), and
[DED level 2 (191581)](https://wiki.eveuniversity.org/index.php?title=Avenge_a_Fallen_Comrade_(DED)_(Level_2)&oldid=191581).

Alternatives and distance ranges follow the existing deterministic selection and upper-bound policy.
The DED level-one group and Serpentis level-two fourth group have no reported range; their 25 km
hints remain explicit Eden reconstruction. Group aggro choreography and exact live standing-loss
magnitudes are not reconstructed; existing Eden combat and standing rules apply. Variants with
uncertain reinforcement or damage-threshold triggers (1178, 1182–1184 and 1198) remain blocked.

**Automated validation.** The exact development filter
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionContentTests.HabitatCompletionRequiresTheStructureAndSurvivesResidentRollbackAndCheckpoint`
passed all seven cases (4.77 s build, 16.87 s tests). Earlier development attempts exposed an incorrect
test lookup in static scenery (Habitat targets are NPC contacts) and a nullable test expression;
both were corrected before the successful run. New assertions cover guard-only rejection, rollback,
native tracker updates, stable identities after resident checkpoint/reopen and duplicate turn-in.
The existing combat-content theory now runs against resident worlds and checks Habitat blitzes as
well as existing retrieval encounters. Generated fixtures add 18 types and 105 source records;
all previous fixture values remain unchanged. The broader development filter passed **391 cases**
(1.36 s build, 455.48 s tests):

```text
FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionContentTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionLayoutTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionStructureTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionGateTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionTrackerTests
```

Final ordered validation passed in **56.82 seconds**: tool restore, solution restore/build (zero
warnings/errors), 13 focused tests, both required Python policy suites (8 catalog and 9 formatting
cases), six mission-admission checks, and formatting verification across 2,127 files. The final
.NET filter selected the exact `MissionContentTests` methods
`HabitatCompletionRequiresTheStructureAndSurvivesResidentRollbackAndCheckpoint`,
`MissionStructuresAdmitDestructibleGroupsAndRejectScenery`, and
`ExpandedContentLoadsEveryDefinitionAndCorrectsNuisanceFactionRosters` using `FullyQualifiedName=`
clauses joined with `|`. Manifest/audit/fixture reproduction, relative documentation links and
`git diff --check` also passed. Final TRX:
`artifacts/feature-tests/results/missions-final/missions-final.trx`.
No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Inspect Habitat targeting and the destroy-objective tracker in one
new pocket; complete a Habitat blitz with guards remaining.

## Returning recovered combat mission cargo

REA 6.10.1 extracted the build **3662168** mission tracker and objective modules from the original client archive
(SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`) as
`ev_9f5c27cf78c99d01ca785a6253d11d0211635800ea276b40458dc311045375c8`.
The pinned `missionObjectiveData.pyj` `CreateFetchObjectAcquiredDungeonDone` (line 954, offsets 0–117)
reads the recovered item type, issuing agent, return location and quantity.
EVE.js 261130.2 `agentMissionRuntime.js` (`58b9e63274c9`) also uses this return objective for dungeon fetches.

Eden had reported `AllObjectivesComplete` as soon as the pilot recovered the mission cargo, even away from the
turn-in location. Once the objective is satisfied, the tracker now sends `FetchObjectAcquiredDungeonDone` until the
pilot reaches the agent. It includes the same payload in the objective list and reports completion at the issuer.
See [EVE University mission objectives](https://wiki.eveuniversity.org/Mission).

**Automated validation.** Exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionTrackerTests.TargetAndRetrievalRulesPreserveCurrentGoalAndNumericHistory`
passed in the five-case character and mission filter, with a 27.70-second build and 13.85-second test run.

**Live acceptance.** Not performed; agent client testing is disabled.
