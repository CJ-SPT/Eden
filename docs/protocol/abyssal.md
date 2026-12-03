# Abyssal Deadspace

## QA Abyssal geometry authoring

With `EDEN_QA_ABYSSAL_PLAYTEST=1`, a pilot with the QA account role can open the stock Abyssal Content Tool and select
**Go to Abyssal Space**. The button issues `/tr me 32000001`. Eden reserves that empty catalog system, AD001, for one private
geometry preview while the option is enabled. A rewarded run already using AD001 can finish normally. Admission saves the current
pilot, hull, session and exact origin. It requires an undocked, travel-eligible ship in known space.

Once inside, select **Tier 0**, keep the other selectors at their defaults, and choose **Create Encounter**. Eden builds an original
room with a visible entry beacon, crystal landmarks and a return beacon. The native reply contains a text `content_id`, the
serialized `plan` and an integer `entry_item_ids_by_location_id` map. The stock **Go to room** button moves the active hull to that
generation's actual entry beacon. The room exercises spatial layout and arrival. It has no combat, loot or progression rewards.

**Load from grid** returns the current preview. **Save to file** exports its plan and **Create content** recreates the same geometry
with a new entry marker. The host retains the eight most recent issued plans across checkpoints. A plan must match an issued plan
from the same account exactly. Changes to the plan or a marker from a replaced generation fail before changing the preview or moving
the ship. Approach either QA return beacon to leave. A ten-minute deadline, character logoff, connection loss or host recovery also
restores the original ship position. The option defaults to disabled.

In pinned build **3662168**, `abyssal_content_tool.pyj` sends the one-argument `GenerateContentFromExistingPlan` at bytecode offset
**51** and the six-argument `GenerateAbyssEncounterContent` at **167**. The room button sends `/tr me` with the returned entry item
ID at offset **22** in `get_tr_func.tr_me`. The original archive SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. `abyssal_content_constants.pyj` supplies tier **0** and
Python `None` for the five defaults. `svc_slash.pyj` first discovers commands with `/` and forwards the numeric `/tr` arguments.
The mounted Beacon **10124** and Small Crystal Environment 3 **47938** supply the appearance of the scene objects. Eden authors
their coordinates. EVE.js **261130.2** limits its client-callable content manager to the spawn report.
[EVE University Abyssal Deadspace](https://wiki.eveuniversity.org/Abyssal_Deadspace)

### Automated validation

The exact `AbyssalPlaytestTests.NativeAbyssalToolMovesToGeneratedRoomAndReplaysOnlyOwnedPlans` case passed after a **13.32-second**
build and **11.10-second** test run. The native fixture covers slash discovery, binding and reply encoding, marker publication and
movement, marker replacement, account-scoped replay after reopening the world, return beacons, logoff and disconnect. It checks
cargo and wallet balances and verifies zero rewarded runs, participants, wrecks and jump task awards.
The report is `artifacts/abyssal-native-playtest/results/7a9680975a144f56a088ebfeba2ba4ef/tests.trx`.

The combined **21-case** filter passed after a **13.46-second** build and **30.32-second** test run. It selected
`AbyssalPlaytestTests`, `AbyssalPlaytestAllocationTests`, `AbyssalContentInspectionTests`, `AbyssalSpawnReportTests`,
`DungeonPlaytestTests`, `AbyssalTests`, `CharacterLogoffTests` and `PilotCallRouterTests`. It includes exact expiry,
cold recovery and selection reconciliation, and the existing paid run already occupying AD001. The report is
`artifacts/abyssal-native-playtest/results/0f867d5570314938adb376492fdc2cb0/tests.trx`. Changed-file CSharpier and nine catalog
setup checks passed. The full .NET suite was outside the selected filters.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

Open the QA tool, enter AD001, create a preview, visit its room, save and reload the plan, then approach the return beacon.

## QA Abyssal content inspection

The stock Abyssal Content Tool binds `abyssal_content_manager` to the caller's current `session.solarsystemid2`.
Eden resolves and binds that moniker for selected pilots with the QA account role. The reference expires on a
location change. The bound `GetContentDetailsForShipLocation()` takes zero arguments and requires the selected hull
to be an entered participant in the current, unexpired Abyssal run. The request returns Python `None` outside a run.

The reply carries the stable `content_id`, a text `plan`, and `entry_item_ids_by_location_id`. The client displays
the plan and saves it as text without parsing it. Eden exports JSON with the saved run seed, filament, weather, tier,
mode, current room and content version. Each room includes the planned scenery, environmental fields, conduit,
cache, and opponent placements from the same resident rules used during materialization. Eden arrivals use
coordinates, so the entry-item dictionary is empty. Conduit IDs in the text identify exits. The export is read-only
and uses the saved generation so the legacy content version retains its original choices.
[EVE University Abyssal layout](https://wiki.eveuniversity.org/Abyssal_Deadspace)

Static build **3662168** evidence comes from the original archive, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
`AbyssalContentToolWindow.load_plan_from_grid` constructs the moniker at offset 12 and makes the read at 21.
`insider.QAMenu` exposes the tool under `ROLE_QA`. The generation calls are available through the separate
[QA geometry preview](#qa-abyssal-geometry-authoring) for plans issued by that preview. The
[QA NPC spawn report](#qa-npc-spawn-report) samples Eden's hosted formations.

| Evidence file | SHA-256 |
| --- | --- |
| `eve/devtools/script/abyssal_content_tool.pyj` | `1db9408b5bbd949f745337dfb7c41fef751337a979686aaad1afad098874dbde` |
| `eve/devtools/script/abyssal_npc_spawn_tool.pyj` | `a945a962529d08756a49e32cbcad07c06fe19ff1e291d61d91b859316ea3cace` |
| `eve/devtools/script/insider.pyj` | `84fedbddb897d79285519c9051526986ff7f7e8d7abb9b1d70182751f49442ea` |
| EVE.js `server/src/abyssal/transport/abyssalContentManagerService.js` | `2cce4d6ece762135c8a5356b10ec47999c414fa9ab81363aec27a1280439f01a` |

**Automated validation.** The exact `QaExportsTheCurrentRunAndItsSpawnPlanThroughTheNativeBinding` and
`EveryFilamentProducesReproducibleDistinctRoomsWithPinnedHostiles` filters passed on `1857751e` plus the Abyssal
changes. `tools/Test-Feature.ps1` built in 88.31 seconds with zero warnings or errors and ran both cases in
17.99 seconds. Coverage includes role and location checks, binding expiry on travel, the native reply, the saved
run deadline, actual room spawn identities and positions, and seeded planning across all supported filaments.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## QA NPC spawn report

The stock Abyssal NPC Spawn Tool calls the unbound
`abyssal_content_manager.generate_abyss_npc_spawn_report(difficultyTier, spawnTableID, repetitions)`.
It displays the aggregate and each sampled fleet, and uses the same reply for both CSV exports. Eden requires a
selected QA pilot and accepts tiers 0–6 and 1–50 repetitions. The read is available outside Abyssal space.

The mounted table selectors with hosted formations are 83, 86, 88, 89, 90, 91, 93, 97, 366, 369, 370, 371 and
375. Tables without a corresponding formation and tiers below a selected formation's minimum return an error.
For a supported table, Eden samples successive seeds from its room planner with Electrical weather and the first
room's seed inputs. Identical requests reproduce identical reports. The response uses pinned catalog hull IDs and
groups repeated hulls by type. Eden spends one spawn slot per hostile and weights eligible hulls equally within
a slot. The group and hull behavior fields use the hosted Pirate role. The fleet fields describe the hosted
family, including Triglavian Logistics for selector 370 and CONCORD and EDENCOM for 371. Fleet IDs identify Eden's families.
Tag lists are empty because the hosted rules use no tags. These are Eden's own planning values. A report makes
no changes to live encounters, ships or rewards.

Build **3662168** client evidence is `AbyssalNpcSpawnToolWindow`'s remote request, formatted output and CSV
methods in `eve/devtools/script/abyssal_npc_spawn_tool.pyj` (hash above). The selector constants come from
`eve/devtools/script/abyssal_content_constants.pyj` (SHA-256
`6488106c4f56da4d0278302f93b1db38a3bf1965db018ac7000b0a49d549cdd1`). EVE.js **261130.2** corroborates the
report structure through its transport and `abyssalContentReportModel.js`. The original client and mounted
catalog expose no retail spawn budgets for these tables. [Hosted room planner](../../src/Eden.Gameplay/Exploration/AbyssalEncounters.cs) ·
[EVE University encounter reference](https://wiki.eveuniversity.org/Possible_rooms_in_Abyssal_Deadspace)

**Automated validation.** The exact
`AbyssalSpawnReportTests.NativeQaReportSamplesHostedFormationsAndDoesNotCreateAnEncounter` filter passed after a
30.01-second build and a 13.01-second run. It checks selected QA access, all 13 supported selectors, invalid inputs,
native report fields, equal planner samples at matching seeds, deterministic repeats and unchanged encounter state.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Generate a report from the stock QA tool and export the two CSV files.

## Hosted QA Void Space

`EDEN_QA_VOID_SPACE=1` allows a selected QA pilot to activate the mounted QA Void Filament `62448` from the active ship's
cargo. Eden validates the player's ship against the mounted type list `27` and checks that the ship can travel. For eligible
QA sessions, the cargo reply reports this one type in the active Void filament group `4743` so the stock inventory menu
and confirmation window accept it. The identity remains `62448`, which retains its stock label and type data. The mounted
retail filaments are in their expired group and have separate encounter requirements.
Hosts can deliver the QA key as a commodity through [local administrator redemption](../development-client.md#issuing-account-redeem-rewards).

`VoidSpacePlayerJump(itemID, typeID)` consumes one filament and moves the selected ship into a reserved Void system. If the
stack has more units, Eden returns the remainder to the same cargo bay with its own inventory identity. Retrying the
original item ID while the run is active resumes the existing run without charging again. `ClientIsReady()` replays the
current run and original expiry after a reconnect.

The original Eden QA pocket contains one fixed navigation target and an Origin Conduit. Destroy the target and approach
within 2.5 km of the conduit to use `VoidSpaceEndGateActivation(gateID)`. The target yields no payout. The same resident
transaction retires the target and restores the ship to the recorded departure point. The QA deadline is 30 minutes.
Expiry returns the ship and retires the pocket even while the pilot is offline. The run, deadline and departure position
survive a checkpoint and reopen.

Build `3662168` supplies the admission row and the Void system range `34000000–34999999`. In `menucheckers/itemCheckers.pyj`
and `voidspace/client/client_validator.pyj`, both the stock inventory menu and the activation validator use the inventory
row's `groupID`. `voidspace/client/void_space_service.pyj` reads the entry and relog dictionaries and absolute deadline.
`movementFunctions.pyj` invokes the return method for Origin Conduit type `80944`. EVE.js `261130.2`
`voidSpaceMgrService.js` and `voidReplayRuntime.js` corroborate the three routes and the entry, relog and completion notices.
Eden uses the stock wire shape with its own QA admission and return policy. [EVE University Abyssal Battlefield](https://wiki.eveuniversity.org/Abyssal_Battlefield)

**Automated validation**

`VoidSpaceTests.QaFilamentUsesNativeInventoryAndReturnsItsShipOnceAcrossCheckpointAndDeadline` passed with a 26.44-second build
and a 20.63-second test invocation. It tests the role and key restrictions, the native cargo and replacement rows, one charge
under retry, reconnect, the combat objective and conduit, and an expired reconnect at the exact saved deadline.

The same test and the immediate dependency filters below passed all 15 cases with a 17.50-second build and an 18.40-second
test invocation. The pinned audit passed 21 cases, catalog setup passed nine, and CSharpier and the line-width check passed.

- `AbyssalTests.NativeDeploymentAndReadyPublishRoomAndAbsoluteDeadlineWithoutWarmSql`
- `AbyssalTests.ThreeRoomsRequireKillsAndReturnWithCheckpointedRewards`
- `InventoryStackMergeTests.NativeMultiMergeRetainsChosenTargetAndPublishesPersistentQuantities`

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

None.

## Seeded rooms, acquisition and Proving Grounds

Build 3662168 supports all 35 Abyssal filaments, tiers 0–6 and the cruiser, frigate and destroyer admission paths.
New runs save a room content version. The saved seed, weather, tier and room determine the layout and encounter.
Three Eden-authored layouts have four orientations, with pinned scenery, dungeon and room identities. The 20
encounter families use pinned Rogue Drone, Triglavian, Sleeper, Drifter, Sansha, Angel and CONCORD or EDENCOM types.
Abyssal hostiles use resident damage, EWAR and repairs. Triglavian attacks spool across consecutive cycles and
EDENCOM weapons use their pinned damage application. Runs saved before the change retain their geometry and object
identities, including when they advance after reopening. [Room content](../../src/Eden.Gameplay/Exploration/AbyssalRoomLayout.cs) ·
[Encounter families](../../src/Eden.Gameplay/Exploration/AbyssalEncounters.cs)

Opening-tier filaments come from data sites. Primary caches issue seeded tier-dependent rewards, including durable
blueprint copies, materials, skillbooks, mutaplasmids, and PvE and Proving filaments. Frigate and destroyer filament
costs scale the primary cache. Tier 1–6 extraction nodes and subnodes use their own tier-scaled distribution.
Destroying and looting them is optional and follows the native wreck and cargo loop. CONCORD, the SCC and DED
renew purchase orders for Triglavian Survey Databases at 100,000 ISK each in Eden's institutional economy.
[Cache and node rules](../../src/Eden.Gameplay/Exploration/AbyssalLootRules.cs)

The installed catalog admits all 441 published mutaplasmid programs, covering 97 distinct results and 1,027
distinct published donor types. Tests include fighter support on an actual launched squadron after checkpoint
reopen. The native crafting call uses an owned item in the personal hangar or active ship's cargo and places
the result at the mutaplasmid's location. Cargo capacity is checked before consumption. Reprocessing an owned
mutated singleton yields its pinned materials and residue. Consumption, mutation metadata removal and outputs
commit together. [CCP mutaplasmid guide](https://support.eveonline.com/hc/en-us/articles/360000848365-Mutaplasmids) ·
[CCP Revenant notes](https://www.eveonline.com/news/view/revenant-expansion-notes)

Eden rotates the 81 match formats from the pinned non-QA CCP schedule over four-day weekly events beginning
Monday at 11:00 UTC. Historical dates remain visible. Pilots enter solo, in fleets, or in free-for-all formats.
The queue revalidates the item, ship, fitting, implants, fleet, safety and travel state before collecting one
filament per team and moving all participants in one resident transaction. Cancelling a queued entry costs
nothing. The saved match owns the participants' distinct return points, 15-minute cutoff and final result.
The boundary deals increasing damage outside safe space. The arena weakens resistances at eight minutes.
A surviving team opens the native Proving Conduit and receives loot. An unresolved match collapses with ship
and capsule loss and a draw for every participant. The leaderboard ranks wins per event, and qualifying top-100
prizes go through account redemption once. [Proving Grounds design](https://www.eveonline.com/news/view/proving-of-kybernauts-for-glorification-in-the-flow-unfolds) ·
[Proving Grounds schedule and rules](../../src/Eden.World/Exploration/ProvingCatalog.cs)

The original client archive fingerprint appears below. Build 3662168's `pvpFilamentSvc.py`,
`activation_window/pvpFilamentController.py`, `pvpFilaments/error.py` and `movementFunctions.py` establish the
nine service calls, event dictionaries keyed by match and schedule, Python dates, typed join errors and
queue notifications. `crimewatchTimers.py` uses timer type 14. Type 49563 uses the PvP exit call.
The build contains 86 match definitions and 118 schedules across all regions. CCP removed the old
PvE-to-PvP conduit in version 18.07 and placed the standalone retail events on hiatus in 2024.
Eden serves a local calendar based on the pinned competitive formats. [CCP removal notes](https://www.eveonline.com/news/view/patch-notes-for-version-18-07) ·
[CCP hiatus announcement](https://forums.eveonline.com/t/proving-grounds-what-is-the-status-of-them/453277/13)

The local EVE.js encounter and reward registries were checked for encounter families and obtainable loot.
Fingerprints for `qsnaAbyssalSpawnTables.generated.json`, `abyssalRewardTables.generated.json` and
`pvpEventCatalog.js` are `5503ef663d4bf36ed8e104b0536000f9f5a2193490df4b6d81f882d927ebdd69`,
`a7e0843d04d3ce479d0077ec2924f78a02d9a693448dabd2d211e3c252fdac13` and
`dfbc8a69f8172f806133925ff38949fd251169067d9c802c7f9f4617f8b05c21`.
Eden authors the geometry, reward odds, arena placement and vulnerability strength. Specialty historical
event modifiers and some alternate NPC abilities, including EDENCOM secondary arcs and dynamic NPC drone
launching, have narrower coverage. [Abyssal Deadspace reference](https://wiki.eveuniversity.org/Abyssal_Deadspace) ·
[Encounter reference](https://wiki.eveuniversity.org/Possible_rooms_in_Abyssal_Deadspace) ·
[Automated validation](../feature-audit-3662168.md#abyssal-deadspace-update-december-2-2026)

## Per-item mutation coverage

The mutation service accepts mapped combat, sentry, mining, ice-harvesting, and Excavator drone programs
alongside supported fitted modules. A roll uses the selected source item's base for each rolled attribute. Static
result attributes still supply the pinned requirements. Generic result types can serve multiple donors, including
regular and specialist weapon upgrades with different original effect sets. Source, mapping, and result validation
run before the resident transaction consumes either input.

The same drone identity and rolls feed drone fitting, launching, combat and mining work, hull condition, recall,
and subsequent checkpoint reopening. Two rolls of the same result type have separate fitting-cache keys. The
result's launch restrictions still apply. Build 3662168 publishes combat and mining drone mutation mappings
and a mutaplasmid for fighter support modules. The published drone results cover combat and resource drones.

The final cache of a tier 2–6 run adds a seeded selection from published mutaplasmids with at least one admitted
source and result. The pool and selection are Eden reward policy. The catalog sets the valid sources and attribute
bounds. The existing webifier options also remain available. The original build archive and EVE.js
`dynamicItemService.js` comparison are recorded in the persistent mutation milestone below.
[CCP Into the Abyss patch notes](https://www.eveonline.com/ko/news/view/patch-notes-for-eve-online-into-the-abyss) ·
[EVE University Abyssal modules](https://wiki.eveuniversity.org/Abyssal_modules)

## Cooperative admission and exact trace expiry

When a fleetmate starts the pocket first, the trace owner's admission remains attached to the original run while
the entrance is open. Redeployment rejects before consuming another stack or changing that admission. Once a saved
run reaches its deadline, the origin trace and active-run response stop publishing it, even if the maintenance
transaction has yet to settle the ship loss. The resident regressions cover both orderings and the exact deadline.

Build 3662168 `abyssal_service.pyj` uses separate deployment, entrance activation and readiness calls. The local EVE.js
`abyssalAdmissionValidation.js` (`97f37c76ad56`) checks active-run conflicts before deployment, and its timeout lifecycle
uses the saved deadline. CCP describes the shared cooperative trace and twenty-minute timer in the
[Abyssal Deadspace guide](https://support.eveonline.com/hc/en-us/articles/360000852629-Abyssal-Deadspace).

## Sources and implementation boundaries

The gameplay references are [EVE University](https://wiki.eveuniversity.org/Abyssal_Deadspace)
and [CCP's Abyssal Deadspace guide](https://support.eveonline.com/hc/en-us/articles/360000852629-Abyssal-Deadspace).
They establish the three rooms, shared twenty-minute deadline, ship and capsule loss,
filament admission, restricted hulls and cache-based rewards. Current descriptions are
reconciled with Eden's build-3662168 catalog and original client archive.

Pinned client inspection used `E:\EdenDev\3662168\.eden-original-code.ccp`, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
Inert bytecode inspection covered `abyss/client/abyssal_service.pyj`,
`abyss/game_mode.pyj`, `abyss/const.pyj` and `movementFunctions.pyj`.
`AbyssalEntranceDeployment` takes item and game-mode IDs; modes are 1 cruiser,
2 frigates and 3 destroyers, distinct from content IDs. `ClientIsReady` has no arguments.
Gate methods take the gate item ID. These methods ignore a successful None reply.
`OnAbyssalLocationEntered` receives a dictionary with content ID, one-based location ID,
difficulty tier, nebula graphic and room count. The expiry notification receives an
absolute filetime; completion receives content ID and normal PvE timer type 11.

The local evejs reference was inspected for admission, room progression, timeout,
gate presentation, notifications and the reconstructed T0 Dark encounter catalog.
It has no Git metadata. Fingerprints of the inspected source are:

- `server/src/abyssal/runtime/abyssalRoomProgression.js`:
  `55e211db9384d35e585668c4f810205dc5a3aac2728674742b4952640664b1db`.
- `server/src/abyssal/runtime/abyssalTimeoutLifecycle.js`:
  `4ab1af317acabf1468adc1d7a1a25ee0f6676e0ba0a8a1c0f1e93d7add3cb43b`.

No reference implementation code is copied. The implementation uses Eden's existing
resident transaction, NPC combat, loot, ship-loss, flight and checkpoint infrastructure.
Carbon Destiny's [Ballpark.cpp at 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)
was consulted for ballpark lifecycle context; no new Blue or Destiny codec is introduced.

`tools/Export-AbyssalCatalog.py` exports the relevant pinned catalog records into the
automated fixture. The catalog is authoritative for hulls, NPC dogma and graphics;
encounter compositions and reward quantities are explicit Eden policies, not a claim
to reproduce CCP's private encounter or drop distributions.

## Directional scanning in Abyssal Deadspace

The World directional scanner checks the pilot's saved ship location and rejects
directional scans inside Abyssal pockets. A rejected scan does not start the cooldown.
Scanning resumes through the existing build-3662168
[ConeScan binding](information.md#directional-scanning-completion-november-8-2026) on return to ordinary space.

[EVE University](https://wiki.eveuniversity.org/Abyssals) describes the pocket restriction. EVE.js 261108.1
also checks for it in `server/src/services/exploration/scanMgrService.js` (SHA-256
`a565e0c5064a31153ca0febdf70f4486d8babeb74c4d93bfe5deedf420ea02ee`).

**Automated validation.** `DirectionalScannerRejectsAbyssalSpaceAndResumesAfterReturn`
uses the native scanner binding and a resident three-room run. The exact-method test
reproduced the successful pocket scan before the fix and passed after it. The return
scan succeeds without advancing the clock after rejection. The focused Information
and Abyssal classes passed 130 cases.

**Live acceptance.** Not performed; agent client testing is disabled.

## Milestone 1: resident solo foundation — November 14, 2026

Tranquil Dark filament 56132 admits a solo cruiser in open space. Admission validates
ownership, cargo, hull, cloak and travel state, plus 1,000 km clearance from gates,
stations and active traces. It consumes the filament atomically with saved run,
participant, encounter and position creation. It allocates a real catalog Abyssal
system and keeps its return position, room and original twenty-minute deadline.

Each of three rooms contains a pinned rogue-drone hostile and a bioadaptive cache.
The conduit requires all hostiles dead and the ship within 2,500 m; a cache is optional.
NPC deaths give no normal wreck, bounty or standing rewards. Destroying and looting
the cache uses the existing inventory/wreck path. The initial per-room reward policy
is one survey database, two condensates and one replacement filament. Leaving a room
expires abandoned loot before the pocket can be reused.

Run and participant rows are resident-authoritative, captured by normal checkpoints.
Reopening preserves the deadline. Disconnect retains the ship through that deadline;
maintenance advances offline combat and settles expiration even without a session.
Timeout invokes existing hull and capsule settlement in one transaction, including
implant loss and home-clone replacement. Repeated maintenance cannot settle twice.
Normal ship loss also ends the participant's run and destroys the remaining capsule.

Native service calls publish room, timer and completion notifications. Room transfers
refresh static contacts without changing the deadline. Known-space traces persist while
the run is active. Warp and cloak are rejected inside the pocket.

Environmental effects, broader encounters and filament tiers, co-op and mutaplasmids
belong to subsequent milestones. Native rendering and gameplay feel remain unverified.

### Automated validation

Foundation tests cover three-room kills, locked and stale gates, real cache looting,
return position, checkpointed rewards, rejected admission without consumption,
disconnect persistence and idempotent timeout settlement after checkpoint reopening.
A simulated native session verifies room/timer notifications and warm observer reads
with zero SQL commands, connections and fitting calculations.

Passed tool restore, solution restore and build (6.71 s, zero warnings/errors),
93 focused tests (37.34 s), both Python policy suites (8 catalog and 9 formatting tests),
and `tools/Format.ps1 -Check`. The final focused filter was
`FullyQualifiedName~AbyssalTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~InsuranceLossTests|FullyQualifiedName~CrimewatchTests|FullyQualifiedName~WorldMigrationTests`.
The initial exact disconnect regression passed in 6.21 s. Full .NET regression was not
requested or run. An attempted `-NoBuild` argument was rejected by the feature-test
wrapper before tests ran; the documented supported invocation produced the results above.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Check native entry, timer, conduit activation and return rendering with a Tranquil Dark filament.
- Confirm reconnect shows the original timer and room.

## Milestone 2: environmental combat — November 15, 2026

Resident combat now applies all five weather rule sets, with seeded penalty strength
and one or two rogue-drone hostiles selected per room. T0 Dark remains the admitted
filament at this milestone. Clouds rotate between filament, bioluminescence and tachyon
layouts. Tracking pylons and suppressors are destructible optional targets; destroying
a pylon invalidates the affected fits and NPC profiles without blocking the conduit.

Weather and cloud modifiers feed actual ship/module dogma, NPC movement and weapons,
and deployed combat-drone profiles. Same-field movement retains the fit cache; field
crossings publish a new fit revision under the resident owner. Shared catalog profiles
are never mutated. Short/medium suppressors use pinned ranges, damage and target classes,
including the excluded drone types. Their pulses damage NPC drones and player drones,
and accumulate damage on missile payloads until the projectile expires. Cache structures
and player hulls are excluded. Saved pulse timestamps prevent duplicate callbacks.

The visible 75 km boundary applies resistance-independent depth damage on a one-second
cadence. Continuous exposure ends in ship/capsule settlement after fifteen seconds;
exposure state and pulse state survive checkpoints. The depth curve, terminal exposure,
layout selection and encounter probabilities are explicit Eden policies informed by the
evejs boundary profile, not authenticated CCP formulas. Long server gaps do not replay an
unbounded backlog of environmental damage; the saved exposure deadline still settles.

The pinned catalog supplies weather types 47378–47392, clouds 47440/47472, suppressors
47437/47438, tracking pylons 47469/47470 and boundary object 47465. Tachyon cloud 80876
has no dogma program in this catalog; its x4 speed/x0.5 agility gameplay rule follows the
public gameplay reference and is explicitly authored. The catalog-export fixture includes
the actual room/dungeon and graphic records. Original-client inspection also verified
`EnvironmentService.OnEnteringDungeonRoom(dungeonID, roomID, position, instanceID, values)`:
room entry sends the matched 6204/24754, 6207/24753 or 6205/24751 identity, coordinate tuple
and None for the two optional arguments. Exit clears that environment template.

### Automated validation

Focused tests exercise typed weather values, inclusive cloud/boundary edges, real resident
fit invalidation with zero warm SQL/connections/fitting calculations, cumulative suppressor
damage and exclusions, native environment notifications, checkpointed terminal exposure
and the complete three-room foundation. Tool and solution restore passed; the final
solution build passed in 3.03 s with zero warnings/errors. The final focused run passed
78 tests in 42.27 s (build 5.62 s). Both Python policy suites passed (8 catalog and
9 formatting tests), and formatting verification passed across 2,158 files.

The focused filter was
`(FullyQualifiedName~AbyssalTests|FullyQualifiedName~AbyssalEnvironmentTests|FullyQualifiedName~FittingSnapshotTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~NpcOrbitTests|FullyQualifiedName~LiveDroneRulesTests|FullyQualifiedName~ResidentDroneTests|FullyQualifiedName~SmartbombTests|FullyQualifiedName~ResidentMissileLaunchTests|FullyQualifiedName~WorldMigrationTests)&FullyQualifiedName!~ModuleAndBrainReadsShareTheCommittedGraphAndReturnIndependentAttributes`.
The initial combined run passed 78 and failed one existing offline fitting SQL-budget
assertion (10 commands versus a maximum of 9). An isolated checkout of unchanged
`8ad33204` reproduced that exact failure; its evidence is retained locally at
`artifacts/abyssal/milestone2-baseline-fitting.trx`. No SQL fallback was added or changed
to satisfy that assertion. Full .NET regression was not requested or run.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Inspect room backdrop, cloud/boundary rendering and conduit transitions in the native client.
- Check displayed module attributes when crossing clouds and destroying a tracking pylon.

## Milestone 3: tiers, supply and cooperative recovery — November 15, 2026

All 35 pinned filaments (tiers 0–6, five weathers) now admit ships through client type
lists 57, 92 and 233. These include T2/faction cruisers and permitted advanced frigates
and destroyers, and exclude strategic cruisers. Original `abyss/game_mode.pyj` confirms
mode IDs 1/2/3, costs and capacities 1/3/2, and deferred entry for cooperative modes.
Cooperative deployment consumes the matching stack and creates trace 48964; its first
activation starts the shared twenty-minute deadline. Unused traces expire after thirty
minutes without destroying ships or refunding consumed filaments. The fleet roster at
deployment supplies saved admission rights, which survive restart. Capacity is enforced
under the resident owner, and entry closes when the first pilot advances beyond room one.

Each participant stores entry state and current room. Conduits move only their activator;
cleared rooms remain for teammates to loot, then retire when their last participant leaves.
Room-local pylons, suppressors, boundary exposure and gate locks remain independent.
Abandoned deployed drones are removed when their room retires. Death/timeout settles each
entered pilot independently, and unused invitations never cause ship destruction.

Ordinary successful data hacks can supply Tranquil filaments. Cache rewards increase with
tier and cooperative capacity, include next-tier filaments in the last room, and supply
stasis-webifier mutaplasmids for the next milestone. Higher tiers add their pinned Overmind
and more rogue drones. These encounter/reward distributions are explicit Eden policies,
not a claim to reproduce CCP's private spawn/drop tables. Other retail encounter families,
side-cache distributions and exhaustive scenery layouts are not represented. Weather-specific
nebula IDs are pinned; the three existing dungeon geometry templates remain shared.

Admission checks capsuleer combat timers, security/suspect restrictions and safety settings,
station/gate/structure clearance, and nearby active mission/anomaly sites. Public gameplay
reference: [EVE University Abyssal Deadspace](https://wiki.eveuniversity.org/Abyssal_Deadspace).
The local evejs filament/admission/environment catalogs were compared read-only; its T0
restriction is older than the pinned client and is not copied as the supported tier limit.

### Automated validation

Focused development checks passed 26 tests in 18.91 s, including both cooperative modes,
independent room travel across checkpoint reopening, exact pinned filament mappings,
higher-tier encounter admission, unchanged inventory on rejection and actual data-hack
filament rewards. Final tool/solution restore and build passed (7.03 s, zero warnings/errors).
The focused run passed all 108 tests in 49.85 s using
`FullyQualifiedName~AbyssalTests|FullyQualifiedName~AbyssalEnvironmentTests|FullyQualifiedName~AbyssalCooperativeTests|FullyQualifiedName~HackingWorldTests|FullyQualifiedName~CooperativeFleetTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~WorldMigrationTests`.
Both Python policy suites passed (8 catalog and 9 formatting tests), and formatting
verification passed across 2,172 files. Full .NET regression was not requested or run.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Exercise two native clients entering one trace and crossing conduits at different times.
- Inspect weather backdrops and cooperative cache rendering.

## Milestone 4: persistent mutaplasmids — November 15, 2026

The native `dynamicItemService.CreateDynamicItem(mutatorID, sourceID)` consumes one
mutaplasmid and one compatible owned module atomically in the resident world, creates a
unique singleton Abyssal module, and saves its source identities, creator, timestamp,
normalized rolls and complete resulting attributes in the same checkpoint generation.
Inputs must be in the current docked personal hangar. Wrong ownership/location, incompatible
mappings, already-mutated items and unsupported module families reject without consumption.

Build 3662168 `dynamicItemSvc.pyj`, crafting UI and dynamic-item tooltip bytecode confirm
the two-argument create call, returned item ID, and `GetDynamicItemInfo(itemID)` KeyVal
fields. Attribute and modifier dictionaries use numeric dogma keys. Published client
`dynamicitemattributes` mappings supply allowed source types, result types and per-attribute
bounds. The calculation is source value multiplied by the interpolated bound, including
negative-valued bonuses. Client module requirements override source requirements.

Abyssal result types contain partial dogma records. Catalog validation now resolves an
ordinary source with matching group and effect program; saved per-item attributes supply
actual fitting nodes. Two modules with the same Abyssal type retain independent rolls.
Fits, activation and module condition use these values, while shared type profiles remain
immutable. Items retain identity and attributes through inventory moves, player trading
and checkpoint reopening. Repackaging is rejected, and ordinary market singleton rejection
continues to apply. The public mutation read supports native item links and inspection.

The service admits module mappings whose source/result fitting programs are supported;
it does not introduce mutated drones, fighters or new unsupported effect programs. Current
Abyssal cache supply includes the three webifier mutaplasmid qualities; exhaustive retail
mutaplasmid loot distributions remain outside the authored encounter/reward policy.

References: [EVE University Abyssal modules](https://wiki.eveuniversity.org/Abyssal_modules),
the original client archive/revision recorded above, and read-only local evejs
`server/src/services/dogma/dynamicItemService.js` (SHA-256
`a5cba6f04661ebdeef0f53e00277464f4bdb264f120c3fbd3d8c483efbd4a3ac`).
No AGPL implementation source was copied. Eden uses a single resident transaction for
both consumption and result creation, with no offline SQL gameplay implementation.
The final lifecycle review also moved high-tier suspect application to successful return:
admission checks safety, while the saved run determines the full return-time flag. The
local evejs participant-return/final-exit owners corroborate this ordering.

### Automated validation

The first 15 focused tests passed in 14.98 s. They cover the native create/read payload,
rejection with unchanged inputs, published bounds for all three qualities of webifiers
and afterburners, actual mutated web activation, fitting cost, warm zero-SQL/zero-fit
reads, repackaging rejection, trade preservation and checkpoint reopening.

Tool restore, solution restore and solution build passed (6.92 s, zero warnings/errors).
The combined affected-dependency run passed 341 tests and failed one new test assertion
in 129.34 s: it rounded total CPU instead of summing individually rounded module CPU.
After correcting only that assertion, its exact-method run passed (9.51 s), followed by
all 16 `FullyQualifiedName~MutaplasmidTests` cases (11.58 s). No production correction
was needed. Both Python policy suites passed (8 catalog and 9 formatting tests), and
`tools/Format.ps1 -Check` passed across 2,188 files after formatting.

The combined filter was
`(FullyQualifiedName~MutaplasmidTests|FullyQualifiedName~AbyssalTests|FullyQualifiedName~AbyssalEnvironmentTests|FullyQualifiedName~AbyssalCooperativeTests|FullyQualifiedName~FittingSnapshotTests|FullyQualifiedName~PassiveFittingTests|FullyQualifiedName~TackleTests|FullyQualifiedName~PropulsionTests|FullyQualifiedName~Overload|FullyQualifiedName~PlayerTradeTests|FullyQualifiedName~ContractAssetTests|FullyQualifiedName~ShipContentCoverageTests|FullyQualifiedName~WorldMigrationTests)&FullyQualifiedName!~ModuleAndBrainReadsShareTheCommittedGraphAndReturnIndependentAttributes`.
The excluded offline fitting SQL-budget failure was independently reproduced on unchanged
baseline code during milestone 2, as recorded above. Full .NET regression was not requested
or run. Native rendering, input and gameplay feel remain unverified.

After merging remote corporation-leadership and loyalty-store changes, all 59 integration
tests passed in 22.81 s (build 10.73 s, zero warnings/errors). The filter was
`FullyQualifiedName~MutaplasmidTests|FullyQualifiedName~CorporationLeadershipTests|FullyQualifiedName~LoyaltyStoreTests|FullyQualifiedName~WorldMigrationTests`.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Open the native mutation window and inspect the resulting module tooltip.
- Fit and trade a rolled module between two clients, then reconnect and inspect its values.
