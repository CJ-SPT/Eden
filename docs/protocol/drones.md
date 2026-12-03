# Combat drones

[Documentation index](../README.md) / [Protocol index](../protocol.md)

Drone motion, observer reads and nonfatal direct combat use shared resident state. See the [performance measurements and checkpoint boundaries](performance.md#resident-drone-flight-and-combat-november-6-2026).

Legal capsule targets now use the shared [capsule destruction and home-station respawn lifecycle](combat.md#capsule-destruction-and-home-station-respawn-november-7-2026). The original pilot-target milestone below records its earlier capsule exclusion.

## Published drone coverage

Build 3662168 has 154 published drone types in catalog category 18. All 154 are admitted by the production coverage exporter. The eight
groups contain 80 combat, 16 mining, three neutralizing, 12 electronic warfare, 18 repair, four web, three salvage and 18
hybrid drones. Fighters use their own capital and structure lifecycle. [Generated inventory](../ship-content-coverage.json) ·
[Capital and fighter records](capital-logistics.md)

| Profile family | Type IDs |
| --- | --- |
| Excavator and Pluto ore and ice | 41030, 43681, 93143, 93145 |
| Light, medium, heavy and sentry mutations | 60478, 60479, 60480, 60481 |
| Subcapital ore, subcapital ice, Excavator ore and Excavator ice mutations | 90614, 90618, 90621, 90622 |

Launch and reconnect require a Rorqual for Excavator, Pluto and their mapped mutation results. Explicit reconnect validates
the selection before changing any controllers. The no-argument compatibility route selects eligible drones first. Released
worker drones preserve carried material through restart and can deliver it once reconnected from a compatible ship.

Bay Dogma priming and in-space attribute updates use each mutated singleton's saved roll and its effective skill and fitting
bonuses. Ordinary drone attribute updates continue to share values by type. Space contact rows carry the catalog group for
mining and other utility drones. [Mutation service](abyssal.md#per-item-mutation-coverage)

Mutated Drone Specialization (60515) applies 2% per trained level to combat damage or mining yield when the result requires
it. The pinned skill uses damage attribute 292 with effect 1730, and mining attribute 434 with effects 12801 and 12802.
[CCP January 8 skill correction](https://www.eveonline.com/news/view/patch-notes-version-23-02)

In build 3662168, `menuSvcExtras/droneFunctions.pyj` sends `entity.CmdReconnectToDrones` the candidate IDs from the
ballpark. `dogma/dynamicItemSvc.pyj` reads mutation info by item ID, and `info/infosvc.pyj` overlays item Dogma attributes
for display. The original `code.ccp` SHA-256 is `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`.
The local unversioned EVE.js reference applies reconnect count and bandwidth in `droneRuntime.js`, SHA-256
`163795E56D651C4B1803488B3F82708583DFA076E751669A3B7A33D7B1DA72FF`. Its `droneDogma.js` uses item identity for
mutation handling, SHA-256 `8334D41D1F95EE7B36ABC46E9C86FDC09889A16423D3631E9D3EEC7897096FF0`.
[EVE University drone mechanics](https://wiki.eveuniversity.org/Drone_mechanics) · [EVE University drones](https://wiki.eveuniversity.org/Drones)

Pinned `types`, `groups`, `typedogma` and `dynamicitemattributes` identify the published profiles, effects and donor mappings.
The pinned catalog contains both Pluto manufacturing recipes. The hosted supply audit records both blueprints without a
renewable source. CCP activated Gallente LP distribution for Pluto in the later 24.02 release.
[Cradle of War notes](https://www.eveonline.com/news/view/cradle-of-war-expansion-notes) ·
[Fractured Skies notes](https://www.eveonline.com/news/view/fractured-skies-expansion-notes) ·
[Hosted supply audit](../tech-two-supply-audit.json)

The feature audit records the pinned export and the focused test runs. [Validation](../feature-audit-3662168.md#published-drone-inventory-closure)

The pinned drone menu gates `entity.CmdUnanchor(droneIDs, targetID)` on group **470**. The mounted Unanchoring Drone,
type **17565**, is unpublished in both `client/types` and `sde/types`. Its targeted Dogma effect **1129** forces structure
unanchoring. The effect is offensive and reads range and duration from attributes **76** and **676**. Type 17565
provides **5,000 m** and **120 seconds**, respectively. The normal published-drone launch policy has no eligible drone.
The command needs a hosted actor, target authorization and timed execution. EVE.js **261130.2** identifies it as unavailable
in `evejsWebGatewayRuntime.js`. [Pinned route inventory](../client-routes/README.md)

## Salvage targets and repair drone safety

An automatic salvage drone keeps its assigned wreck while that wreck remains available and within control range. A replacement
wreck starts a fresh salvage cycle. Both automatic and explicit orders resolve the resident tractor position, so their range and
movement match the wreck contact before the next checkpoint. Repair drones recheck assistance legality when their target is a
different pilot's drone. A safety change that prevents repair leaves the drone idle and the repair unapplied.

Build **3662168** uses `CmdSalvage` and `CmdEngage` in `droneFunctions.pyj`. The pinned utility catalog includes Salvage Drone I
type 32787 with its 10-second cycle and Shield Maintenance Bot I type 23719. EVE.js **261108.1** resolves live wreck coordinates
and retains the assigned target until it becomes unavailable in `droneRuntime.js` (SHA-256 prefix `163795e56d65`). Its repair
tick also rechecks target eligibility. [EVE University salvaging](https://wiki.eveuniversity.org/Salvaging) ·
[CCP Crimewatch assistance](https://www.eveonline.com/news/view/introducing-the-new-and-improved-crimewatch)

## Utility and mining drones, November 15, 2026

Resident worlds now support **58 published static utility profiles**: 18 shield/armor/hull repair bots, three energy neutralizers,
12 EWAR drones, four web drones, three salvage drones and 18 combat/utility hybrids. **Eight subcapital ore/ice mining profiles**
are launchable. Four additional Excavator/Pluto profiles are verified but require the separately deferred Rorqual hull.
Mutated drones, fighters and repair of NPCs/structures remain outside this scope. This catalog has no gas harvesting drones.
Existing drone hulls retain their bay, bandwidth, skill and control-count limits. These roles require the resident world;
no offline gameplay or saved-world SQL implementation was added.

Repair orders use native engage commands against another pilot's locked ship or a locked drone. The source ship and the repair
bot itself are rejected as targets. Shield repair applies at cycle start; armor and hull repair apply at cycle completion.
Assistance safety is checked before accepting an order and again before each repair. Repairs consume matching trained skills,
hull/rig modifiers, target assistance restrictions and repair impedance. Pilot health events publish after commit.
Repair and harvesting flights do not auto-attack. Fleet assist/guard requires weapon-bearing drones.

Offensive utility drones share existing locked-target, safety, aggression, hostility, control and recovery rules. Neutralizers
remove real pilot/NPC capacitor. Dampening, disruption, painting and webs feed existing fitting and NPC simulation consumers,
including stacking rules. ECM uses catalog strengths and target sensors: its **5-second** jam expires independently of its
**20-second** attempt interval, and the jammer drone remains a legal lock target. Hybrids retain independent weapon and utility
deadlines, damage bonuses and destruction settlement. Pure utility drones emit no zero-damage hits. Recall/retasking clears
active effects without resetting paid utility cooldowns.

Native `CmdMine`/`CmdMineRepeatedly(droneIDs, targetID)` and `CmdSalvage(droneIDs, targetID)` route to the drone owner. Mining
orders require a locked compatible ore/ice deposit within control range. Drones fly to it, work a complete cycle, carry material
back and deliver into the appropriate mining hold or ordinary cargo hold. Repeated orders start another trip after delivery.
Return/orbit orders collect proportional ore progress; incomplete ice cycles yield nothing. The shared mining collector owns
residue, depletion, mission/site/moon expiry, ledgers, task progress and silent mining SP rewards. Ship-miner skill bonuses and
critical mining effects absent from drone profiles do not apply.

**Gathering configuration applies to drones.** Ore and ice yield multipliers scale effective yield after drone skills, hull and
rig bonuses. Ice tuning changes blocks per completed cycle. Mining hold capacity uses the existing Gathering multipliers;
mining SP uses existing Progression settings. Settings retain **Save for restart** activation. Effective native attributes
report configured yield. Eden's cargo-preservation policy leaves undelivered material on the physical drone; recall/scoop/relaunch and checkpoints
preserve it without duplication.

Salvage drones can target a locked wreck explicitly or automatically select owner/corporation/fleet wrecks with a None target.
They use catalog access difficulty, salvage drone skills and the wreck's saved salvage pool. The first successful claim retires
that pool atomically; loot stays in a cargo container when present. Salvage travels back on the drone and delivers to ordinary
cargo. Missing/expired targets stop manual work; automatic salvage can wait for a later eligible wreck.

Schema **170** adds nullable `WorldDrone.WorkJson` for typed work, independent deadlines and carried material. Existing identity,
damage and movement survive migration. Startup retains release/reconnect and never advances offline work. Resident commits,
target state, inventory and checkpoint projections share a generation. Warmed harvesting and observers assert zero SQL commands,
connections and fitting calculations. Utility movement/cycles use bounded resident economy transactions; no fleet-scale latency
claim is made.

Reference and protocol evidence:

- [EVE University drones](https://wiki.eveuniversity.org/Drones), [mechanics](https://wiki.eveuniversity.org/Using_Drones) and
  [skills](https://wiki.eveuniversity.org/Skills:Drones), consulted November 15, 2026. Pinned catalog values win over balance
  differences: this build's Ice Harvesting Drone I has a 360-second base cycle.
- Build **3662168** types/dogma, exported with `tools/Export-DroneCatalog.py --utility-only`, include all static/mutated candidate
  types and recursive prerequisites. Unknown effects and mutated profiles remain rejected.
- Inert `code.ccp` inspection (SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**) confirms
  `menuSvcExtras/droneFunctions.pyj` passes drone IDs before target ID to `CmdMineRepeatedly`/`CmdSalvage`. `appConst.pyj` defines
  mining **2**, operating **9**, and salvaging **18**. Named Destiny adapters emit mining, salvage, repair and EWAR effects and
  finite native attributes, including effect stop/replay handling.
- [Carbon Destiny Ballpark at 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)
  remains the follow/orbit reference. Worker types have zero catalog mass/agility and use `orbitRange` (157). Carbon's
  `SetBallMass` rejects non-positive mass, so deployed worker physics use explicit Eden minima of 1 kg mass and 1 agility,
  preserving finite native free-ball inputs and responsive movement without changing shared catalog data.
- Unversioned local EveJS `server/src/services/drone/droneRuntime.js` was cross-checked, SHA-256
  **163795E56D651C4B1803488B3F82708583DFA076E751669A3B7A33D7B1DA72FF**. No implementation was copied.

**Automated validation.** The selected affected run passed **1,134 cases**, zero failed/skipped, in **783.96 seconds**.
After the final worker-physics and resident-only control/scoop changes, **35 focused cases passed**, zero failed/skipped,
in **58.94 seconds**; the final solution build passed with zero warnings/errors in **18.14 seconds**. An additional 240-case drone
run passed in 463.23 seconds after the shield-recharge correction, and 11 worker compatibility cases passed after reconciling
positive native physics inputs. These selections overlap and are not an aggregate test count.

Pinned tool and solution restores, both Python policy suites (**8 catalog + 9 formatting cases**), formatting verification
(**2,337 files**, 140-column limit), whitespace and new documentation links passed. The final Python/format sequence took
**77.46 seconds**. The production-backed inventory is
reproducible, SHA-256 **7AACD08DB4F9D19E7A757032C0AB1199B5694130455A5BB2FD846F1C21F8DD26**. That milestone's export reported
142 complete drone profiles (the previous 76 plus 66 new profiles), four Rorqual-dependent partial profiles and eight deferred
mutated profiles. [Current published coverage](#published-drone-coverage)

The first exact filter was
`FullyQualifiedName=Eden.Protocol.Tests.Combat.UtilityDroneTests.UtilityStrengthAndMiningSkillsHaveSeparateConsumers`.
The final worker filter selected `UtilityDroneIntegrationTests`, `MiningDroneLifecycleTests`, `UtilityDroneSafetyTests`, and
`UtilityDroneTests.MiningDronesUseGatheringYieldDeliverCargoAndCheckpoint`. Coverage includes repairs, EWAR/hybrids, native commands
and effects, configured ore/ice yields and holds after restart, mining SP/ledgers, carried cargo/checkpoints, proportional recall,
rejection rollback, effect expiry, rigs, one recharge step per interval, and warmed resident reads with zero SQL/connection/fit counts.
The broad filter was:

```text
(FullyQualifiedName~Drone|FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteRepairProtocolTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.CapacitorWarfareTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.PlayerEwarTests|FullyQualifiedName~TackleTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.IceMiningTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.GasMiningTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~ShipContentCoverageTests|FullyQualifiedName~HullSupportTests|FullyQualifiedName~PassiveFittingTests|FullyQualifiedName~WorldTuningTests)&FullyQualifiedName!~CapacitorWarfareTests.AdmittedEnergyHullBonusesConsumeTheirEarnedModifiersOnce
```

Earlier expanded attempts were stopped after concrete failures. The Myrmidon Navy Issue utility-durability parser omission and
combat-fixture training of absent utility skill definitions were corrected; later runs cover both corrections. Two independent
old fixture failures were reproduced on untouched base **b0e906f8**: the capacitor-hull bonus theory lacks Small Precursor Weapon
probe support (Kikimora/Damavik), and a mutadaptive-repair test still expects the already-admitted Zarmazd to be rejected.
The broad selection excludes the former theory and uses the directly affected ordinary remote-repair classes. The baseline
capacitor probe run was interrupted after reproducing failures; it is not reported as a completed pass. An overlapping build
failed on assemblies held by the running tests; a later isolated solution build passed. No full .NET suite was run for this task.

**Live acceptance.** Not performed; agent client testing is disabled. Native rendering and input remain unverified.

**Optional maintainer checks.** Observe drone activity/effects; compare ore/ice delivery under configured gathering settings after
restart; verify salvage and repair presentation with another pilot.

## Partial drone stack launches

Selecting an oversized stack now launches the drones that fit the pilot's remaining control slots and ship bandwidth. For example,
a stack of twelve light drones leaves seven in the bay when five slots and enough bandwidth are available. Drones already in flight
consume both limits. The launch evaluates stacks in request order. If the next stack needs more bandwidth than remains, a later
stack can still launch lighter drones. Drones left in the bay keep their original stack ID. The resident transaction validates
ownership, quantities, bay location and skills across the selection before committing the launches and stack changes. It rejects
a request that cannot launch any drone. [EVE University drone mechanics](https://wiki.eveuniversity.org/Using_Drones)

Inert inspection of build **3662168** `code.ccp` (`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`)
confirms `menuSvcExtras.droneFunctions.LaunchDrones` calls `eveMisc.LaunchFromShip` with the selected items. `LaunchFromShip`
sends their requested quantities to `ship.LaunchDrones` and emits `OnItemLaunch` with the returned IDs grouped by source stack.
EveJS **261108.1** also checks the limits per drone in selection order. Its local `droneRuntime.js` has SHA-256
`163795E56D651C4B1803488B3F82708583DFA076E751669A3B7A33D7B1DA72FF`. Eden uses its existing launch reply and bay notifications
for the drones actually launched.

**Automated validation.** The exact `FullStackLaunchUsesOnlyAvailableControlAndBandwidth` filter reproduced the rejection in
all three cases before the fix. Afterward, the two resident launch regression methods and the existing invalid-launch method
passed all 24 cases (10.84 seconds build, 24.56 seconds tests). The resident tests cover twelve-unit stacks, drones already in
flight, a bandwidth-limited hull, mixed selections, the wire reply, bay updates and reopened checkpoints.

The final focused run passed 369 cases in 312.55 seconds. Tool restore (0.14 seconds), solution restore (0.66 seconds),
solution build (1.05 seconds, zero warnings and errors), catalog policy (8 cases, 1.34 seconds), formatting policy (9 cases,
0.17 seconds), and formatting verification (33.17 seconds) passed. The final filter was:

```text
FullyQualifiedName~CombatDroneTests|FullyQualifiedName~ResidentDroneTests|FullyQualifiedName~DroneSynchronizationTests|FullyQualifiedName~DroneHullTests|FullyQualifiedName~DroneRecoveryTests|FullyQualifiedName~DroneDelegationTests|FullyQualifiedName~CapsuleerDefenseTests|FullyQualifiedName~TypedInventoryTests|FullyQualifiedName~PilotBindingsTests
```

**Live acceptance.** Not performed. Agent client testing is disabled.

**Optional maintainer checks.** Launch a stack of twelve light drones with five available slots and sufficient bandwidth.
Verify five drones appear in space and seven stay in the bay.

## Fleet drone assist and guard, November 7, 2026

The final combat-drone checkpoint implements native **CmdAssist(characterID, droneIDs)** and **CmdGuard(characterID, droneIDs)**. The recipient must be another online non-capsule pilot in the same fleet, system and local grid, within the owner's effective drone-control range when assigned. The selection must belong to the owner's current supported ship and retain its earned skills, count and bandwidth. Assist and guard share the pinned **20-drone** recipient limit across all owners. Reassigning the same flight does not consume extra slots; concurrent requests cannot overbook, and invalidated assignments do not retain reservations.

The launching ship remains controller and the original pilot retains ownership, bonuses, damage attribution and legal responsibility. The recipient supplies neither drone skills nor bandwidth. Assigning a flight snapshots the recipient's outgoing or incoming trigger revision, so earlier actions cannot wake newly assigned drones. Assist follows the next paid offensive module action; guard responds to a new incoming attack. These explicit orders operate with passive drone preferences. Drone damage never becomes an offensive-module trigger, preventing assisted flights from recursively activating other flights. New revisions can redirect an already fighting flight. Owner safety, player presence, live target state and effective control range are checked before delegated combat; an inadmissible action is consumed without attacking, and later changing safety or range does not replay it. A fresh offensive action is required.

Idle delegated drones orbit the recipient's ship and return to it after their enemy disappears. Movement retains the existing mass/agility integration and physical travel time. Sentries remain stationary. The owner's existing shutdown distance and physical recall rules still apply. Direct engage, orbit, recall, abandon and reconnect orders clear delegation without clearing paid shot deadlines or repairing drones. Ordinary recovery, destruction and launch paths also clear the saved assignment. Fleet leave/disband, membership replacement, recipient disconnect/warp/docking, ship/system changes and leaving the existing cooperative-fleet grid cancel delegation before another shot. Cancellation advances the command baseline so it cannot resurrect an old automatic-defense action. New fleet membership tokens distinguish leaving/rejoining and connection replacement from ordinary rank or coordinate updates.

Schema **102** adds assignment mode, recipient pilot/ship, fleet membership tokens and consumed reaction revision to each saved drone, with a recipient-ship index. Resident snapshots and SQL fallback share this state, including fatal settlement. Startup releases control and clears assignments, preserving physical position, damage and paid deadlines without offline combat. Neither delegation nor its latest-trigger state grows with shot history. Warmed assist and guard advance through typed resident inputs; observers do not rebuild fits or open connections.

The native activity adapter sends **OnDroneActivityChange(droneID, characterID, "assist"/"guard")**, independently of the seven-field control row. Inert decoding also verifies `Michelle.OnDroneActivityChange(self, droneID, activityID, activity)` forwards those three fields to `Park.OnDroneActivityChange`, which stores `(activity, activityID)` in `activityByDrone` and removes the entry for a falsy activity. The inspection corrected the decoder's unsigned reading of Python marshal's signed long-digit count in memory; no client code was executed or library file changed. It retains the original owner/controller IDs, clears activity on direct orders or cancellation, suppresses unchanged activity events and replays activity after the initial SetState row exists. Pinned inert evidence comes from build **3662168** `menuSvcExtras/droneFunctions.pyj`, `menucheckers/droneCheckers.pyj`, `appConst.pyj`, and the `ui/inflight/drone.pyj` activity callback and tooltip handling. Archive SHA-256 was reverified as **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. The existing [Carbon Destiny 27ee40b](https://github.com/carbonengine/destiny/tree/27ee40b38a563d29054b32f64c3ebc87fabaec1f) `Ballpark::FollowBall` and orbit implementation were consulted again: the follow target is a physical ship ball, while the activity identity is a character. Packet carriers and inertial rules are unchanged. The server-side rules are implemented and automatically tested; native input, cache/display behavior and rendering have not been exercised.

This closes the implemented milestone-3 scope alongside the earlier 76 combat-drone profiles, 149 hulls, static equipment, scripts, combat-rig consumers and recovery guarantees. It does not admit additional hulls or mining/utility drones. Fighter consumers remain milestone 20; mining and utility roles remain milestones 8/17, and per-item mutations remain deferred.

**Automated validation:** On base `9dae8bd`, pinned tool/solution restores and solution build passed with zero warnings/errors in **1.44 seconds**. The final affected run passed **768 cases**, zero failed/skipped, in **228.19 seconds** command time (**3 minutes 46 seconds** reported duration). This includes **77 delegation integration cases + 11 pure-rule cases**. Both Python suites passed (**8 catalog/setup + 9 formatting-policy cases**); formatting verified **1,034 files** and the 140-column limit in **14.37 seconds** including policies. The required restore/build/test/policy/format sequence took **244.00 seconds**. Documentation checks passed **471** local links/anchors and whitespace. A fresh production-backed inventory export is byte-identical to the committed inventory (SHA-256 **E010BA82A6186A9C3AC4321D7F8B57239CCD4E665EDE67E88E884EBC38C5B80D**), retaining all admission counts and the catalog fingerprint. Development began with exact method filter `FullyQualifiedName=Eden.Protocol.Tests.Combat.DroneDelegationRulesTests.AssignmentRequiresCurrentPeerAndCombinedTwentyDroneCapacity` through `tools/Test-Feature.ps1`. The combined delegation/rule/fleet selection passed **111 cases**. Tests cover actual SQL and resident assist/guard, stale trigger baselines, original owner profiles, passive preferences, legality changes, out-of-range events, physical pursuit, stationary sentries, interrupted membership and ship states, direct-order deadlines, native command argument order, control preservation, activity replay/clear, unchanged rejected assignments, cap contention, stale reservations, recursive-assist prevention, fatal settlement, schema-101 migration and reopened checkpoints. Warmed assist includes 12 paid cycles and ten observer reads per cycle; warmed guard includes 12 incoming attack/reaction cycles. Both require zero SQL commands, connections and fitting calculations. No full .NET suite was requested or run.

The final filter was `FullyQualifiedName~DroneDelegationTests|FullyQualifiedName~DroneDelegationRulesTests|FullyQualifiedName~DroneCombatTriggerTests|FullyQualifiedName~CombatDroneTests|FullyQualifiedName~ExpandedCombatDroneTests|FullyQualifiedName~DroneHullTests|FullyQualifiedName~DroneEquipmentTests|FullyQualifiedName~DroneRecoveryTests|FullyQualifiedName~DroneSynchronizationTests|FullyQualifiedName~ResidentDroneTests|FullyQualifiedName~LiveDroneRulesTests|FullyQualifiedName~PilotDroneTests|FullyQualifiedName~FleetRulesTests|FullyQualifiedName~CooperativeFleetTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~ShipContentCoverageTests|FullyQualifiedName~TypedFlightTests|FullyQualifiedName~TypedInventoryTests|FullyQualifiedName~PilotBindingsTests|FullyQualifiedName~LiveCombatObjectTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~NpcAggressionTests|FullyQualifiedName~NpcMissileTests|FullyQualifiedName~PlayerEwarTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, with `--no-build` and `xUnit.MaxParallelThreads=4`. An earlier broad run was interrupted after six ship-storage fixture cases attempted a world operation before closing a writable catalog; moving that operation after disposal restored the cache-generation boundary, and all six exact cases passed. A corrected affected run then passed 766 cases. Final review added non-finite coordinate rejection and two corresponding pure-rule cases; the final 768-case run covers that correction. The interrupted run and pre-correction results are not counted as final passes.

Development corrected fixture-only SQL brace escaping, recipient weapon-skill preparation, item-ID spacing after drone singleton allocation, and expectations that ignored real travel time or let the recipient's gun kill the target before the assisted-shot probe. Earlier failed development runs are not final validation results.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Assign assist/guard between two fleet pilots and observe recipient tooltips/reactions; issue a direct recall and confirm activity clears; compare movement and sentry behavior from owner and observer clients.

## Drone delegation combat triggers, November 7, 2026

This prerequisite checkpoint for milestone 3 records the two different events needed by drone delegation. Assist must observe a fleet member's paid offensive-module action; guard must observe an actual incoming attack. Generic player hostility cannot distinguish these: it also contains drone orders and drone damage. Reusing it for assist would allow drone attacks to recursively trigger other assisted flights.

`DroneCombatTriggers` keeps independent immutable outgoing/incoming revisions and the latest entity/time for each ship. Separate paid actions at the same clock instant receive different revisions; an older timestamp cannot replace newer state. Storage is one row per participating player ship, rather than a shot log or a source/target-pair history. No drone command, ownership, range, safety or target admission changes in this checkpoint.

Paid player turrets, missile launches, EWAR attempts and targeted tackle advance the outgoing trigger. Player targets also receive an incoming trigger. NPC direct fire, missile launches and in-range EWAR attempts advance incoming state, including failed in-range jams. Out-of-range NPC attempts do not. Player drone shots advance incoming state only. Missile impacts do not replay the earlier launch event, rejected/cooldown calls do not create events, and warp-core stabilization is not an offensive action. Repeated paid cycles use their owning activation operations.

SQL updates share the existing payment/effect transaction. Resident nonfatal turret, NPC and drone paths update typed state under the world owner without SQL after warming. Cached absence is invalidated by the actual committed trigger row; a rolled-back action cannot publish either direction. Immutable trigger snapshots join the same combat checkpoint generation as payment and damage. Schema **101** creates `WorldDroneCombatTriggers` with ship ownership/cascade lifetime. Startup clears these connection-era triggers alongside released drone control, so downtime never supplies an old delegated attack.

Pinned evidence: archive **3662168**, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Inert `appConst.pyj` inspection gives **maxDroneAssist = 20**; CCP's [September 9, 2025 balance notes](https://www.eveonline.com/news/view/patch-notes-version-23-01) independently record the reduction from 50. `menuSvcExtras/droneFunctions.pyj` calls **CmdAssist(characterID, droneIDs)** and **CmdGuard(characterID, droneIDs)**. Its target-derived path requires an interactive non-capsule ship piloted by a fleet member. `menucheckers/droneCheckers.pyj::OfferDroneAssist` also checks ownership, active-ship control and fleet membership. `ui/inflight/drone.pyj` retains assist/guard as a separate activity with a character ID, while ordinary drone state still carries ownership/controller/target data. This inspection executes no client code. The [Carbon Destiny reference](https://github.com/carbonengine/destiny/tree/27ee40b38a563d29054b32f64c3ebc87fabaec1f) was checked again; existing navigation and packet formats are unchanged.

At this prerequisite checkpoint, assist/guard RPC admission, assignment limits, fleet/ship lifecycle, delegation reactions and activity notifications remained unfinished. It did not claim working delegation or close milestone 3, and it did not change the generated content inventory's admissions. The [functional checkpoint above](#fleet-drone-assist-and-guard-november-7-2026) completes that later work.

**Automated validation:** On base `42c7df8`, pinned tool/solution restores and build passed with zero warnings/errors in **3.97 seconds**. The corrected affected run passed **397 cases**, zero failed/skipped, in **87.22 seconds** command time (**1 minute 25 seconds** reported duration). Both Python suites passed (**8 catalog/setup + 9 formatting-policy cases**); formatting checked **1,023 files** and the 140-column limit in **15.07 seconds** including policies. The required sequence took **106.26 seconds**. Local documentation checks passed **415** links/anchors and whitespace. No full .NET suite was requested or run. Development started with exact method filter `FullyQualifiedName=Eden.Protocol.Tests.Combat.DroneCombatTriggerTests.OrderedActionsAtTheSameInstantKeepSeparateImmutableRevisions` through `tools/Test-Feature.ps1`. The integrated narrow selection passed **44 cases**, including all new trigger tests, real combat boundaries, failed jams, rejected activations and delayed missile impacts. The warmed resident test performs **12** additional paid outgoing/incoming cycles, asserting both revisions and zero SQL commands, connections and fitting calculations, then verifies the reopened checkpoint. An initial checkpoint test captured after a SQL fallback had already projected its dirty state; it now captures before projection. The initial warm harness also attempted NPC fire before its reaction deadline; the corrected workload advances through that deadline. These development failures are not final passes.

The final affected filter was `FullyQualifiedName~DroneCombatTriggerTests|FullyQualifiedName~PilotCombatTests|FullyQualifiedName~PilotTurretTests|FullyQualifiedName~PilotMissileTests|FullyQualifiedName~MissileCombatTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~NpcMissileTests|FullyQualifiedName~NpcEwarTests|FullyQualifiedName~PlayerEwarTests|FullyQualifiedName~TackleTests|FullyQualifiedName~PilotDroneTests|FullyQualifiedName~ResidentDroneTests|FullyQualifiedName~LiveCombatObjectTests|FullyQualifiedName~ResidentCombatMonitoringTests|FullyQualifiedName~PlayerFrameWorkTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests`, with `--no-build` and `xUnit.MaxParallelThreads=4`. The first expanded run passed 396 cases and failed the resident NPC EWAR restart case because that existing test called startup reconciliation while its world was still running. The corrected test stops the resident owner before startup and also verifies retained trigger state in the checkpoint and its removal after startup; both exact restart cases passed before the corrected affected run. The failed earlier batch is not counted as final validation.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None for this internal prerequisite. Delegation input, display and gameplay acceptance belong to the later functional checkpoint.

## Drone equipment, scripts and combat-rig consumers, November 7, 2026

The third checkpoint of ship-content milestone 3 admits **46 static drone-equipment profiles** across their available T1/named, T2, storyline, faction and officer tiers: eight navigation computers, 11 damage amplifiers, seven link augmentors, ten omnidirectional tracking enhancers and ten active omnidirectional tracking links. Six existing mixed weapon/drone upgrades also become usable: C3-A/C3-X ballistic controls, Argyreos/Khryseos magnetic field stabilizers and Neophyte/Disciple heat sinks. Each part uses its own catalog amount and selector. There are **52 new module admissions**, bringing admitted module/rig profiles to **3,196**; hulls, charges, combat-drone profiles and their admission sets remain unchanged. Passive coverage is now **907 profiles across 37 families**.

Passive drone effects apply while online. Damage, movement, control range, optimal, falloff and tracking reach actual combat-drone profiles and launch/order range checks. Equipment shares the existing strongest-first stacking sequences with applicable rigs; hull and skill exemptions retain their separate ownership. Damage amplifiers do not change drone cycle time. The pinned T2 damage amplifier's amount is **20.5%**, using this build's value rather than another release's balance. Mining/utility drones are not admitted by this change.

Omnidirectional tracking links use default effect **6557 / moduleBonusOmnidirectionalTrackingLink**, their own capacitor requirement and **30-second** cycles. The T1 link pays **4 GJ** for **5% optimal / 10% falloff / 10% tracking**, unscripted. The existing Optimal Range / Tracking Speed scripts **28999/29001** are reusable real charges. Their declared third launcher group **603 / launcherGroup3 = 646** enables link compatibility; charge group, size and launcher checks remain enforced. Optimal scripts double optimal/falloff and suppress tracking; tracking scripts double tracking and suppress optimal/falloff. Script swaps remain blocked while active, even after the paid deadline, and rejected swaps preserve the prior magazine, quantity and deadline.

The existing support controller pays every repeat, keeps one HUD ring and finishes the paid interval on manual stop. Restart/disconnect remove active bonuses while preserving the existing payment, script and cooldown lifecycle; there is no offline replay. Effect 6557 declares an empty graphic GUID, so the server sends HUD/effect state and attribute updates without a fabricated world special effect. Bay stacks and deployed individual drones receive effective attribute updates on fitting/online changes and active link transitions. Control updates include changed link-augmentor range; ordinary observer frames do not rebuild fits.

Owner-required-skill targets now follow the pinned owner-modifiable boundary: loaded charges and explicit drone/fighter profiles are eligible, while fitted modules are excluded. The mixed-upgrade tests exposed the previous overbroad target set: a drone bonus could change the upgrade's own weapon damage source and inflate turret damage. Restricting the target set preserves each weapon bonus and its separate drone bonus. The corrected six mixed-upgrade cases and existing missile fitting checks passed together during development.

All **40 combat-drone rigs** in group 778 now have verified consumers across their four sizes and T1/T2 tiers: control range, durability, optimal range, movement and sentry damage. Sentry damage remains sentry-specific. Six capital combat-rig profiles also declare fighter selectors and retain that unfinished dependency. The eight mining/ice rig profiles remain assigned to milestone **8**, and 16 repair/stasis profiles to milestone **17**. Rig fitting, calibration, skill-reduced drawbacks and destructive removal retain their existing rules. Artificial capital-size probes do not admit a capital hull.

Shared online/active equipment effects **6555/6556/6557/6559** declare both drone and fighter selectors. Known fighter attribute IDs are parsed explicitly, but **45** of the newly admitted equipment profiles retain an incomplete fighter-consumer check for milestone **20**. This checkpoint completes their combat-drone effects, rather than claiming fighter gameplay. Per-item mutations, unknown additional modifiers, overheating and assist/guard remain unavailable or in their owning milestones. Assist/guard is the remaining combat-drone milestone work.

Evidence: installed read-only build **3662168** `client/types`, `client/typedogma`, `client/dogmaeffects` and attribute definitions. The staged `code.ccp` hash was reverified as **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**. Inert bytecode inspection followed `moduleDogmaItem.pyj` through `fittableDogmaItem.pyj` and `baseDogmaItem.pyj` to `slimDogmaItem.IsOwnerModifiable` (false), and checked the explicit charge/drone/fighter overrides. Script secondary launcher groups and effect name/GUID are pinned catalog fields. The existing [Carbon Destiny 27ee40b](https://github.com/carbonengine/destiny/tree/27ee40b38a563d29054b32f64c3ebc87fabaec1f) movement/ball carriers remain unchanged. No game or normal saved world was opened.

**Automated validation:** On base `5459707`, tool/solution restores and solution build passed with zero warnings/errors in **1.98 seconds**. The final affected run passed **615 cases**, zero failed or skipped, in **200.12 seconds** command time (**3 minutes 18 seconds** reported test duration). Development began with exact method filter `DroneEquipmentTests.StaticEquipmentFitsAndUsesItsOwnBonusesOnlyWhileOnlineOrActive` through `tools/Test-Feature.ps1`; all **52** equipment cases passed. The **40** rig cases exercise all four combat-drone kinds against catalog amounts. Other cases cover mixed weapon/drone bonuses, stacking in either fit order, both shared scripts, rejected swaps, restart persistence, all five mutated equipment families, unknown fighter modifiers, paid native repeat/stop and immediate bay/space/control notifications. Warmed resident checks exercise both active and stopped link states for 12 owner/controller/observer frames plus ten shared reads per frame, requiring zero SQL commands, connection opens and fitting calculations.

The final filter was `FullyQualifiedName~CombatDroneTests|FullyQualifiedName~DroneHullTests|FullyQualifiedName~DroneEquipmentTests|FullyQualifiedName~DroneRecoveryTests|FullyQualifiedName~DroneSynchronizationTests|FullyQualifiedName~ResidentDroneTests|FullyQualifiedName~LiveDroneRulesTests|FullyQualifiedName~PilotDroneTests|FullyQualifiedName~ShipRigTests|FullyQualifiedName~ShipContentCoverageTests|FullyQualifiedName~SupportModuleTests|FullyQualifiedName~PassiveTierTests|FullyQualifiedName~PassiveFittingTests|FullyQualifiedName~EquipmentBonusTests|FullyQualifiedName~MissileFittingTests|FullyQualifiedName~FittingSnapshotTests|FullyQualifiedName~PilotFittingTests|FullyQualifiedName~FittingConstraintTests|FullyQualifiedName~CatalogFittingReadTests|FullyQualifiedName~TypedInventoryTests|FullyQualifiedName~ModuleFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, with `--no-build` and `xUnit.MaxParallelThreads=4`.

The inert equipment fixture has **129 types** and re-exports identically (SHA-256 **2E63A225564C1A9204B8B1B46DCE23957EE75F0339B0B1A4615F0C41A7436281**). The production-backed coverage export independently confirms exactly **52** added modules, **40** working combat-rig consumers, **907** passive profiles across **37** families, and **45** newly admitted equipment profiles retaining fighter dependencies. All non-module entries, their admission and the catalog fingerprint remain unchanged. Local documentation checks passed **490** links/anchors and whitespace. Both Python policy suites passed (**8 catalog/setup + 9 formatting cases**); formatting verified **1,017 files** and the 140-column limit in **14.40 seconds** including policies. The required restore/build/test/policy/format sequence took **216.50 seconds**.

An early mixed-upgrade run passed eight cases and failed four turret bonus assertions. Those failures exposed the owner-target bug above; the corrected six mixed cases plus existing missile fitting selection passed **47 cases**. Earlier failures are development evidence, not final validation passes. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled. Native tooltips, HUD timing, drone visuals and input remain unverified.

**Optional maintainer checks:** Compare online/offline drone equipment stats; load both scripts in an omnidirectional link and observe a paid stop; compare rig/equipment behavior from owner and observer clients.

## Combat-drone hull bonuses and control limits, November 7, 2026

The second checkpoint of ship-content milestone 3 enables combat drones on **149 currently admitted Tech I hulls with drone bays**. The overall **235-hull assembly admission** remains unchanged; this includes the existing supported special editions with ordinary catalog traits. Every enabled hull uses its actual bay volume and bandwidth. Additional T2/T3/capital hull cohorts remain in their owning milestones. The shared 76 static combat-drone profiles retain their own operation skills, prerequisites and bandwidth, including heavy, sentry and unusual-bandwidth variants.

Hull owner selectors now affect actual launched profiles without requiring a fitted rig. Damage, shield/armor/structure capacity, tracking, optimal range, velocity and declared damage penalties apply only to matching required operation skills. Vexor/Tristan/Dominix earned racial traits, Worm/Gila/Rattlesnake size-specific roles, Myrmidon velocity and Griffin Navy Issue penalties use their pinned values. Drone work/damage skills still apply once through typed Gameplay rules. Only Drones and the two control-range skills move into the common dogma graph; their catalog effects combine with hull/rig effects in native operator order. A Griffin Navy Issue at both range skills V therefore controls drones to **30 km**, rather than applying its percentage penalty to an empty bonus accumulator.

Launch, reconnect, continued SQL/resident control, dogma primes and live control values now use effective count/range from that graph. Ordinary hulls retain the Drones skill's five-drone maximum. Guardian-Vexor's catalog effect 918 adds one control slot per Gallente Cruiser level, so Drones V/Cruiser III allows eight drones; lowering Cruiser releases excess individuals in stable identity order. Selection and automatic reconnect no longer truncate at a hard-coded five. Drone item primes include effective tracking/falloff, and the absolute pilot control values are not duplicated as brain modifiers. Unsupported hulls still reject combat-drone control. Catalog zero-control restrictions on haulers are evaluated but do not create drone bays or add them to the 149-hull launch set.

Drone fitting caches remain keyed by pilot, actual controller ship and drone type, against the existing committed fit revision. An inactive controller ship's bonuses are evaluated from that ship rather than the newly boarded hull. Released/missing-controller profiles use the existing unbonused recovery path. Rolled-back skill/fitting changes cannot publish a cached profile. Skill, fitting and membership invalidations keep resident profiles/limits coherent; warmed movement and observer reads retain the zero-SQL path. No persistence schema change is needed.

Mining/ice-drone and utility-drone traits now have separate typed coverage roles. Mining yield, repair, salvage, ECM-duration and web-drone modifiers remain deferred to milestones **8/17** instead of being silently enabled with combat bonuses. Unknown drone attributes remain evidence blockers. Drone equipment/scripts, remaining rig consumers and assist/guard are still open in milestone 3.

Evidence: installed read-only build **3662168** catalog `client/types`, `client/typedogma`, `client/dogmaeffects`, skill and hull attributes. Operation selectors are Drones **3436**, Light **24241**, Medium **33699**, Heavy **3441** and Sentry **23594**. Control skills **3436/3437/23566** use catalog effects **315/316/448/504**; Guardian-Vexor effect **918** adds its earned source attribute **658**. The existing pinned-client launch/command/control adapters and [Carbon Destiny 27ee40b](https://github.com/carbonengine/destiny/tree/27ee40b38a563d29054b32f64c3ebc87fabaec1f) free-ball carriers are retained; no serialization or movement format is introduced by this checkpoint.

**Automated validation:** On base `cc0b339`, pinned tool/solution restores and solution build passed with zero warnings/errors in **3.06 seconds**. The final affected run passed **626 cases**, zero failed or skipped, in **311.23 seconds** command time (**5 minutes 9 seconds** reported test duration). Development started with the exact `DroneHullTests.HullBonusesReachDronesWithoutRigsAndRespectOperationSize` filter through `tools/Test-Feature.ps1`; all 15 golden bonus/exclusion/penalty cases passed. The catalog matrix assembles, boards, launches and recalls on every one of the 149 enabled hulls with real capacities. Other cases cover eight-drone orders, rejection without inventory mutation, skill-limit reductions, native automatic reconnect, restart recovery, percentage range, skill invalidation, inactive controller ships and rollback-safe caches. Warmed bonused flight checks 12 owner frames with ten observer reads per frame and zero SQL commands, connections and fitting calculations. The existing generic hull-bonus tests now probe drone targets and character attributes directly as well as modules/charges.

The exact final filter was `FullyQualifiedName~CombatDroneTests|FullyQualifiedName~DroneHullTests|FullyQualifiedName~DroneSynchronizationTests|FullyQualifiedName~DroneRecoveryTests|FullyQualifiedName~ResidentDroneTests|FullyQualifiedName~LiveDroneRulesTests|FullyQualifiedName~PilotDroneTests|FullyQualifiedName~ShipRigTests|FullyQualifiedName~ShipContentCoverageTests|FullyQualifiedName~SmallHullBonusTests|FullyQualifiedName~EverySupportedBonusUsesItsCatalogSelectorAndEarnedAmount|FullyQualifiedName=Eden.Protocol.Tests.Persistence.SmallHullTests.CohortIncludesEverySmallTechOneEntryAndEveryEffectHasAnExplicitOwner|FullyQualifiedName~MissileFittingTests|FullyQualifiedName~CatalogFittingReadTests|FullyQualifiedName~FittingConstraintTests|FullyQualifiedName~PilotBrainTests`, with `--no-build` and `xUnit.MaxParallelThreads=4`.

The hull fixture re-export is byte-identical (**210 types**, SHA-256 **242937A6655FBBF7BF12E2C0DF88A03D0C1AFB8D6357F34C91694368421190C6**); the original combat fixture remains unchanged and reproducible. The regenerated coverage changes **173 hull role records** while preserving every admission, non-hull entry and catalog fingerprint. An independent check against the installed catalog confirms the declared launch set exactly matches all **149** admitted positive drone bays. The Tech I hull report was regenerated with the same role distinctions. Local documentation checks verified **488** links/anchors and whitespace. Both Python policy suites passed (**8 catalog/setup + 9 formatting cases**); formatting verified **1,014 files** and the 140-column limit. Policies/formatting took **14.78 seconds**, bringing the required restore/build/test/policy/format sequence to **329.07 seconds**.

Development harness corrections moved a spare drone into the bay before undocking and docked the matrix ship before moving recalled inventory. Those earlier three failures are not validation passes. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled. Native hull/drone presentation, range displays and input behavior remain unverified.

**Optional maintainer checks:** Launch/recall from a drone-bonused hull; compare Worm/Gila/Rattlesnake size-specific bonuses; check Guardian-Vexor's control count and Griffin Navy Issue's control range.

## Heavy and sentry combat drones, November 7, 2026

The first checkpoint of ship-content milestone 3 expands production admission from **41 to 76 static combat profiles** on **Brutix and Brutix Navy Issue**. Heavy and sentry drones join the existing light/medium profiles; unusual-bandwidth medium drones and the 50 Mbit/s Gecko use their own catalog prerequisites, volume and bandwidth. Both hulls retain their real 50 Mbit/s bandwidth and 75 m³ bays. This checkpoint does not complete milestone 3: broader hull admission/bonuses, remaining drone equipment and rig consumers, and assist/guard remain open. Utility drones, per-item mutations and unknown additional effects are not admitted.

Combat profiles carry an explicit light, medium, heavy or sentry kind. Operation bonuses select the matching operation skill rather than treating every drone above 5 Mbit/s as medium. Existing interfacing, applicable specialization, navigation, durability and optimal-range bonuses remain in effect. The fixture exporter now preserves all 76 ordinary static combat profiles and their required skills, retaining every existing type/record value unchanged.

Sentries retain their launch coordinates and zero velocity through idle, engage, return/orbit and recall. They fire through the existing NPC/pilot damage pipeline. Return-to-bay orders remain pending until the ship is within the existing 2,500 m surface-distance recall boundary; no drone is teleported or duplicated. Mobile heavy drones retain ordinary pursuit and physical recall. Individual IDs, health, inventory ownership, control limits and saved deadlines continue through the existing transaction/checkpoint paths; no schema change is needed.

Sentry ball snapshots use Stop with zero speed fraction and omit Follow/Orbit target trailers. Live owner and observer updates set maximum speed/fraction to zero and Stop while retaining the drone's controller, activity and target rows. Physical stationarity does not release control or remove the panel entry. Existing launch/order/state wire contracts remain unchanged.

Evidence: installed pinned build **3662168** `client/types`, `client/typedogma`, `client/dogmaeffects` and skill attributes. Heavy Drone Operation **3441** and Sentry Drone Interfacing **23594** each declare the operation damage bonus; sentry cruise speed **508** is zero, unlike mobile combat drones. The previously audited pinned-client command/control adapters remain in use (archive SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**). Carbon Destiny **27ee40b38a563d29054b32f64c3ebc87fabaec1f**, [Ballpark.cpp Stop/EvolveStop](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp), was consulted for removing Follow/Orbit motion; Eden's sentry rule preserves a stationary free ball rather than running the mobile integrator with a zero cruise speed.

**Automated validation:** On base `8778036`, pinned tool/solution restores and solution build passed with zero warnings/errors in **3.39 seconds**. The final affected run passed **310 cases**, zero failed or skipped, in **104.86 seconds** command time. It includes all **152** profile/hull launch-and-recall cases. New cases cover correct operation skills, 50 Mbit/s heavy launches, sentry shots/position/recall in file-backed and resident worlds, reopened inventory, exact Stop snapshot boundaries, both observer/control rows, mutation/unknown-effect rejection and warmed stationary flight. The warmed test covers 12 advancing owner frames with ten observer reads per frame and requires zero SQL commands, connection opens and fitting calculations. The fixture re-export is byte-identical (SHA-256 **EE65CD58599685ADE872228C2636211EC711F2AE9C41CF49D11E19701E987217**). Both Python policy suites passed (**8 catalog/setup + 9 formatting cases**); formatting verified **1,013 files** and the 140-column limit. Policies/formatting took **15.18 seconds**. All **488** checked local documentation links/anchors and diff whitespace passed. The regenerated coverage report changes exactly 35 additional drone profiles to admitted; every other entry and the catalog fingerprint remain unchanged.

Early development runs corrected test assumptions: a first sentry may kill the Rookie before its flight-mate fires; startup reconciliation must follow resident shutdown/checkpoint; and post-kill cache hydration belongs outside warmed steady-state measurement. The first combined run passed 306 cases and failed two stale quantity assertions after renaming the heavy-skill rejection case. Its request/unchanged-state assertions now share the actual stack quantity, and missing-heavy/sentry-skill cases require the training rejection message. The corrected exact rejection-method filter passed all 20 cases. Earlier failed runs are not final validation passes. No full .NET suite was requested or run.

The final affected filter is `FullyQualifiedName~CombatDroneTests|FullyQualifiedName~DroneSynchronizationTests|FullyQualifiedName~DroneRecoveryTests|FullyQualifiedName~ResidentDroneTests|FullyQualifiedName~LiveDroneRulesTests|FullyQualifiedName~PilotDroneTests|FullyQualifiedName~ShipRigTests|FullyQualifiedName~ShipContentCoverageTests`, run with `--no-build` and `xUnit.MaxParallelThreads=4`. Development began with the exact `ExpandedCombatDroneTests.SentriesFireWithoutMovingAndCannotRecallUntilTheirShipReturns` method filter through `tools/Test-Feature.ps1` before expanding the affected selection.

**Live acceptance:** Not performed; agent client testing is disabled. Native sentry rendering, panel behavior, weapon effects and recall feel remain unverified.

**Optional maintainer checks:** Launch heavy drones and recall them; leave sentries deployed, move outside recall range, then return and recall; compare stationary sentries and control-panel entries from owner and observer clients.

## Drone combat against pilot ships, November 7, 2026

The existing 41 light/medium combat-drone profiles on Brutix and Brutix Navy Issue now accept locked pilot ships as well as NPCs. Manual engagement checks current ownership/controller, system, authoritative target presence, lock and control range before changing any selected drone. Capsules, destroyed controllers, missing/expired contacts and rejected safety checks leave the entire selection and aggression state unchanged. Ongoing pursuit retains the existing lock/control-range policy, but cancels attacks when the target docks, warps, changes systems, disappears, dies or becomes illegal under current safety/engagement rights. Capsule destruction remains unsupported.

Accepted pilot attack orders begin shared Crimewatch aggression immediately. Each paid drone cycle rechecks legality and extends weapons/PvP, applicable flags, limited engagements and logout presence. Aggressive idle drones can defend against a new actual pilot aggressor within control range; passive mode waits for orders. Focus fire shares the existing stable candidate order with NPC aggressors. Schema **100** adds `WorldPilotHostility.LastAttackAt`, recorded by the shared offensive-action primitive. Existing rows retain expiry and receive timestamp zero, so migration cannot fabricate a new attack after the owner's last explicit drone order.

Drone shots use the target's fitted resistances, capacities, signature and authoritative velocity with the shared tracking/damage rules. Pilot hits publish the existing incoming damage signal and native health updates; outgoing combat text and drone effects retain their existing carriers. Destruction uses the same atomic capsule escape, wreck, insurance and participant-history settlement as pilot turrets/missiles. Several drones or concurrent callbacks cannot duplicate one loss. Pilot kills produce no NPC bounties, pirate standings or NPC security rewards.

Ordinary motion, nonfatal damage, contribution history and aggression updates run on resident immutable state under the world owner. Warmed owner/controller, observer and Crimewatch reads do not need SQL, connection opens or fitting calculations. Pending timers, hostility, engagements, health and drone deadlines are captured with the same detached checkpoint generation. SQL mutation boundaries project them before use; failed lethal settlement and failed detached projection preserve the previous paid state for retry. Restart retains damage/deadlines and releases control without replaying offline combat.

Sources rechecked: stock build **3662168** `eve/client/script/ui/services/menuSvcExtras/droneFunctions.pyj`, archive SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**. `EngageTarget` passes `droneIDs, targetID` to `entity.CmdEngage` and consumes its empty success dictionary through `HandleMultipleCallError`; the same adapter requests the required safety level before issuing offensive orders. Carbon Destiny **27ee40b38a563d29054b32f64c3ebc87fabaec1f**, [Ballpark.cpp EvolveFollow/EvolveOldStyleOrbit](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp), was consulted again for target-relative motion. Existing Follow/Orbit carriers remain in use; no new Destiny encoding is introduced. Automated protocol assertions establish emitted values, not native rendering or gameplay feel.

**Automated validation:** Tool/solution restores and solution build passed with zero warnings/errors. The final combined affected run passed **323 cases**, zero failed or skipped, in **119.99 seconds** command time; restores/build plus that run took **122.66 seconds**. Both Python policy suites passed (**8 catalog/setup + 9 formatting-policy cases**). Final Python policy/formatting verification took **16.29 seconds**; formatting and **472 local documentation links** passed. No full .NET suite was requested or run.

An earlier combined batch passed 319 cases and exposed three existing startup/reopen failures. All three reproduced on unchanged baseline `c31f098`. Their tests now initialize before opening a resident host or stop/flush the owner before restart reconciliation, preserving loss/insurance/history assertions. The exact correction filter passed all four cases, including the previously passing file-backed turret variant, before the final combined run. The final source also keeps target policy caches independent of ordinary coordinate updates and resolves current location from resident motion; the final 323-case result includes that change. Earlier failed runs are development evidence, not final passes.

The 39 pilot-drone cases cover actual fitted damage, lock/range/ownership/safety rejections, capsule exclusion, automatic defense/passive mode, live rights changes, target departure, victim notifications, shared fatal settlement, concurrent callbacks, transaction rollback, schema migration, exact logoff expiry, restart and detached-checkpoint generation/rollback/retry. Warmed owner/observer/Crimewatch loops assert zero SQL commands, connections and fitting calculations. The pure rules check also asserts tracking/velocity application, distance, paid cooldowns and duplicate callbacks.

Combined affected filter:

```text
FullyQualifiedName~Eden.Protocol.Tests.Combat.PilotDroneTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.CombatDroneTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.ResidentDroneTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.LiveDroneRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.DroneRecoveryTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.DroneSynchronizationTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.PilotTurretTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.PilotMissileTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.CrimewatchTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.ResidentCombatMonitoringTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.CombatContributionTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.DetachedCheckpointTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.LiveWorldTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipRigTests
```

Startup correction filter:

```text
FullyQualifiedName=Eden.Protocol.Tests.Persistence.LiveWorldTests.ProductionProviderUsesInitializedWorldInMemoryAndFlushesOnShutdown|FullyQualifiedName=Eden.Protocol.Tests.Combat.PilotTurretTests.FatalShotSettlesOneLossCapsuleWreckInsuranceAndBothHistoriesAcrossReopen|FullyQualifiedName=Eden.Protocol.Tests.Combat.PilotMissileTests.CompetingFatalImpactsSettleOnePersistentLossAndInsurancePayment
```

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** With two pilots, compare Engage/Recall, incoming combat text and drone effects; repeat an allowed fight through hull loss to inspect capsule escape and wreck presentation.

## Space cleanup after drone scoop and recall, November 6, 2026

The maintainer's screenshot shows five Hammerhead II drones in the bay and five stationary overview/model contacts. Attempts to lock those contacts fail because the authoritative objects have already left space. The maintainer also reproduced this after ordinary Return to Drone Bay.

The shared nonexplosive removal adapter sent `RemoveBalls([id], None, False)`. In pinned build 3662168, `michelle.Park.RealFlushState` appends its internally collected explosion map to the server arguments, then calls `Park.RemoveBalls(self, ballIDs, exploders=None, isRelease=False)`. The emitted packet therefore supplied four arguments to a handler allowing three. The native dispatcher caught the TypeError and logged **RemoveBalls failed**, preserving the old ball, slim, overview and model. Earlier serializer assertions expected the same invalid three-argument server shape and did not exercise that dispatch step.

Nonexplosive removal now sends only the ID list. Native dispatch supplies its explosion map and the handler uses its default release flag. This restores `DoBallsRemove` notifications before native ball/component deletion and clears slim, damage and drone activity caches. Scoop-to-bay, scoop-to-cargo and ordinary recall use this corrected shared carrier, as do other nonexplosive contact departures. Terminal destruction keeps its separate explosion call.

Automated callback replay uses the actual pinned `Park.RealFlushState` and `Park.RemoveBalls` code objects from build 3662168 `code.ccp`, SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. UI events, native ball deletion and component dependencies are stubbed. Feeding actual emitted five-drone removal updates into this dispatcher reproduced **RemoveBalls() takes at most 4 arguments (5 given)** before the correction. Corrected updates removed every physical ball, slim, damage/activity entry and emitted all five overview cleanup events for both owner and observer, across scoop-to-bay, scoop-to-cargo and recall. Inventory was separately reopened to verify the same five individuals in the destination hold. The existing [Carbon Destiny reference](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp) remains the underlying free-ball/stream reference. This correction is in the pinned Python dispatcher contract.

**Automated validation:** On base `4beb18d`, tool/solution restores and build passed with zero warnings/errors using `--artifacts-path artifacts/drone-approach-build` to avoid the running server's output files. The final `dotnet test --no-build` filter `FullyQualifiedName~CombatDroneTests|FullyQualifiedName~DroneRecoveryTests|FullyQualifiedName~DroneSynchronizationTests|FullyQualifiedName~TypedFlightTests|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~WreckTests|FullyQualifiedName~AsteroidFieldTests|FullyQualifiedName~PilotBindingsTests|FullyQualifiedName~TargetLockSessionTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~LiveCombatObjectTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` with `xUnit.MaxParallelThreads=4` passed **267 tests**, zero failed/skipped, in **92.51 seconds** command time. Both Python suites passed (3 catalog and 9 formatting-policy tests), and formatting verified 873 files and the 140-column limit in 16.73 seconds. The required sequence took **112.38 seconds**. The six native dispatcher replays passed against final emitted output, as did documentation links/anchors and diff whitespace. The initial regression harness was corrected to decode the marshal string name before checking argument count. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled. The screenshots and maintainer report establish the scoop/recall failures. Corrected in-game model and overview removal remain unverified until a live client runs the update.

**Optional maintainer checks:** Rebuild/restart the updated server and reconnect to clear existing ghost contacts, then launch and recall a flight and repeat with lost-drone scooping.

## Approaching and orbiting drone contacts, November 6, 2026

The maintainer's screenshot shows **Invalid Packet Destination** with **Unsupported local call beyonce.MachoBindObject** when approaching a drone. The embedded first call was a valid navigation request. Drone contacts were admitted to targeting and space rendering, but omitted from the separate navigation target lookup. The resulting Unsupported reply was therefore surfaced as a binding failure.

Visible controlled and lost drones now supply their real item ID, type, group/category, owner, current position and radius to the existing navigation rules. Bound `beyonce.CmdFollowBall` (Approach / Keep at Range) and `CmdOrbit` use the same target validation and ship movement as other contacts. Removing the drone ends the course on the following tick. A pilot can approach another pilot's lost drone until within scoop range, then recover that individual through the existing bound `ship.Scoop` call.

The follow-up screenshots show **Choose a list of drone identities.** from the overview and direct space scoop menus. In the pinned client's `MenuSvc._DroneMenu` lambda, `ScoopToDroneBay` receives a one-element tuple. That tuple survives `MenuSvc.RealScoopToDroneBay` and `droneFunctions.RealScoopToDroneBay` as the single argument to `ship.ScoopDrone`. Eden accepted lists and sets but rejected tuples at its wire boundary. The parser now accepts inert tuples of integral drone IDs too, retaining transactional ownership, distance, capacity, duplicate and malformed-selection checks. A codec-roundtrip regression reproduced the exact message for the tuple while the matching list succeeded. The corrected tests exercise both shapes and reject duplicate, empty, textual and negative selections without inventory changes.

The pinned build-3662168 request adapters and bound-call shapes reuse the preceding drone record. Reference source consulted again was Carbon Destiny **27ee40b38a563d29054b32f64c3ebc87fabaec1f**, [Ballpark.cpp EvolveFollow](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp). It follows the target's current position and includes both physical radii in the stand-off distance. Five automated regressions initially reproduced the rejection. They cover controlled/lost approach and orbit, emitted course commands, multi-tick movement, unknown-target rejection, removal and successful foreign-drone approach/scoop with reopened inventory assertions.

**Automated validation:** On base `cc0dd4b`, tool and solution restore and the isolated solution build passed with zero warnings/errors. The final filter `FullyQualifiedName~DroneRecoveryTests|FullyQualifiedName~DroneSynchronizationTests|FullyQualifiedName~OrbitTests|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~TypedFlightTests|FullyQualifiedName~PilotBindingsTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~LiveSimulationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~CombatDroneTests` with `--no-build`, `--artifacts-path artifacts/drone-approach-build` and `xUnit.MaxParallelThreads=4` passed **249 tests**, zero failed/skipped, in **85.51 seconds** command time. Both Python suites passed (3 catalog and 9 formatting-policy tests), formatting verified 873 files and the 140-column limit, and documentation links/anchors and diff whitespace passed. The initial standard-output build encountered DLL locks from the running server. Validation used a separate output folder. The five approach regressions reproduced Unsupported before the fix. The tuple scoop regression reproduced the reported message while its list control passed. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled. The maintainer screenshots establish the reported failures. Updated native navigation and menu behavior remain unverified in a running client.

**Optional maintainer checks:** Stop the running server, rebuild and restart, then approach a lost drone and use Scoop to Drone Bay from its space or overview menu.

## Drone control after changing ships and lost-drone recovery, November 6, 2026

The maintainer reported stationary drones, unresponsive commands, and drones appearing under the pilot's control after docking, boarding another ship and undocking. Read-only inspection found five saved drones with no controller, no target and zero velocity. Build 3662168 keeps a drone in its panel when the control row identifies either the current character as owner or the current ship as controller. Its reconnect menu searches visible owned drone objects whose IDs are **absent** from that control table. Eden had included released drones in snapshot control rows and continued sending the physical owner in live updates. This explained both stale panel entries and the inability to reconnect. The inspection did not establish a second failure to advance freshly launched drones on the server.

The physical drone remains visible at its saved position with its original item ID and owner. Snapshots omit uncontrolled drones from `droneState`. Live release removes the control row without removing the space object, clears controller fields on the slim, and stops the drone at its saved position. A new ship can explicitly reconnect, subject to skill, drone count and bandwidth. A previously released save needs no migration. In Eden the reconnect grid is the 250 km observer visibility range.

A fresh group launches outside the hull and receives its initial orbit, target, range and speed. The server continues to integrate motion each tick. An unchanged course now runs between updates on the client, while a change of target, follow/orbit mode, distance or speed issues a new order. The owner's contacts include their controlled drones beyond observer range. An attack requires a locked NPC within the ship's control range when issued. Pursuit continues if the lock or that initial range is lost. Recall remains available while controlled. Control ends beyond 500 km from the host ship, or through the existing warp, docking, travel, destruction and disconnect paths. See [EVE University drone behavior](https://wiki.eveuniversity.org/Drones#Control_range) and the [Carbon Destiny 27ee40b free-ball and orbit format](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp).

Build 3662168 uses `entity.CmdAbandonDrone(ids)`, `ship.ScoopDrone(ids)` for the drone bay and `ship.Scoop(id)` for cargo. Abandon releases selected drones in place and frees their bandwidth. Either pilot may scoop an uncontrolled drone within 2,500 m measured between surfaces, with sufficient space in the destination hold. The transaction changes both ownership records and the item's location together, retains individual damage and prevents competing scoops from duplicating it. Scoop is independent of the launch hull and piloting skills. Abandon and scoop-to-bay return the native empty success dictionary. Scoop-to-cargo returns None. See [abandoned drones](https://wiki.eveuniversity.org/Drones#Abandoned_drones).

Pinned inputs were `michelle.pyj`, `dronesUtil.pyj`, `droneFunctions.pyj`, `menucheckers/droneCheckers.pyj` and `menusvc.pyj` in build 3662168. The callback audit verified `code.ccp` SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368` and fed emitted snapshot fields and live arguments into the client's snapshot row builder, live state handler, panel filter, reconnect selector and scoop eligibility predicate. UI and service dependencies were stubbed. With five owned physical drones, the panel and reconnect candidate counts were **5/0** at launch, **0/5** on the replacement ship, **5/0** after reconnect, and **0/5** after abandon.

**Automated validation.** On base `374504f`, the required sequence took 95.24 seconds. Tool restore, solution restore and build passed with zero warnings or errors. The focused .NET run passed **293 tests**, zero failed or skipped, in 76.28 seconds command time. Both Python suites passed (3 catalog and 9 formatting-policy tests). Formatting verified 873 files and the 140-column limit in 12.60 seconds. The pinned callback replay passed against the final test output. Documentation links, anchors and diff whitespace passed. The full .NET suite was not requested.

The exact .NET filter was `FullyQualifiedName~CombatDroneTests|FullyQualifiedName~DroneSynchronizationTests|FullyQualifiedName~DroneRecoveryTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~InventoryOwnershipTests|FullyQualifiedName~InventoryPersistenceTests|FullyQualifiedName~PilotBindingsTests|FullyQualifiedName~TypedFlightTests|FullyQualifiedName~StationUndockTests|FullyQualifiedName~NpcAggressionTests|FullyQualifiedName~LiveCombatObjectTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~DogmaWireTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` with `--no-build` and `xUnit.MaxParallelThreads=4`. Cases cover ordinary undock and bound orders for both hulls, idle owner/observer motion without repeated orbit setters, dock/board/undock, a reopened lost-drone save, range boundaries, retained damage across owners, rejected partial-capacity scoops and competing claims. Early development runs exposed fixture assumptions about integer representations in the binding, hull skill prerequisites and how many ticks a moving ship's drones need to return. The final selection covers those corrected scenarios.

The concurrent capsule-boarding change `28ac6e9` reached main after the initial validation build. On the combined drone and boarding revision `8affeab`, tool/solution restores and build passed with zero warnings or errors. Filter `FullyQualifiedName~DroneRecoveryTests|FullyQualifiedName~DroneSynchronizationTests|FullyQualifiedName~PilotFleetTests|FullyQualifiedName~CorvetteRecoveryTests|FullyQualifiedName~ShipStorageTests` passed **59 tests**, zero failed or skipped, in 39.43 seconds command time. The final native callback replay, both Python suites and formatting passed. The integrated build and check sequence took 59.95 seconds.

**Live acceptance.** Not performed; agent client testing is disabled. Native visual motion, menu input and panel refresh timing remain unverified in a running client.

**Optional maintainer checks.** From an eligible hull on the same grid, reconnect the stranded drones and recall them. Launch a fresh flight and watch it orbit before ordering it to engage or return. Dock with drones outside, switch ships, and check that the old drones are available for explicit recovery.

## Launch inventory and normal-undock synchronization, November 6, 2026

The maintainer reported stationary drones, fewer than five space-panel entries and apparent bay duplication after launching. The screenshot shows **five overview contacts**, **Drones in Space (4/5)** and the original **Hammerhead II (5)** bay stack. Read-only inspection found five saved individual drones in space, rather than five additional saved bay units. Their controller IDs had been released. The original tests checked saved inventory and drone motion with an explicitly saved system ID; they did not establish native cache compatibility or the normal-undock path.

Two defects produced those symptoms. Launching a complete unassembled stack reused its original ID for the final singleton, then emitted an `OnItemChange` containing `ixQuantity` while the new physical DBRow quantity was **-1**. Pinned `invCache.OnItemChange` rejects that combination with **OnItemChange in invCache: negative qty**. The cached bay stack therefore survived. Native `dronesUtil.GetDroneIDsInSpace` excludes IDs still present in the bay cache, hiding the fifth ID from the panel even though its ball existed. Separately, ordinary undocking persists a null `WorldPosition.SystemId`, inheriting the station's system. Launch resolved that correctly, but continuing control and drone/NPC orders compared the nullable field directly against real system IDs. The next owner tick released every drone, leaving zero velocity and rejecting subsequent orders.

Launch now splits unassembled bay contents into new singleton IDs and reduces or removes the original ordinary stack atomically. Full-stack removal uses the existing graveyard notification path, avoiding the invalid assembly/quantity transition. Already assembled individuals retain their identities and damage across repeated launch/recall. `PilotDroneStore.CurrentSystem` resolves explicit travel positions and inherited station systems consistently for launch, ongoing control, attack orders and reconnect. Ownership, skill, count, bandwidth, range and wrong-system rejection remain enforced. `DroneHandler.Advance` also refreshes visible contacts for observers without owned drones, once per second, before deciding whether that connection must advance its own drones; idle observers now discover launches, movement and removals without issuing a request.

An automated audit fed the emitted test notifications into the actual pinned `invCache.OnItemChange`, `invCacheContainer.OnItemChange`, `_ProcessItemChange` and `dronesUtil.GetDroneIDsInSpace` code objects, with DBRow/UI/service dependencies stubbed. Before the correction, a full five-drone launch reproduced **bay 5 / space panel 4** and the negative-quantity exception. Corrected five-drone events produced **bay 0 / space panel 5**, with no exception. The one-drone case produced **0 / 1**, and launching five from seven medium drones produced **2 / 5**. This is automated callback execution, not native gameplay acceptance.

Sources: staged build **3662168** `eve/client/script/environment/invCache.pyj`, `eve/client/script/ui/inflight/drones/dronesUtil.pyj`, `dronesWindow.pyj` and `eve/client/script/remote/michelle.pyj`; archive SHA-256 reverified as **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Existing Orbit/Follow free-ball carriers and Gameplay motion retain the consulted [Carbon Destiny 27ee40b](https://github.com/carbonengine/destiny/tree/27ee40b38a563d29054b32f64c3ebc87fabaec1f) reference below; no new simulation format or save schema is introduced. Existing drones stranded by the released-control bug remain recoverable through **Reconnect to Lost Drones** when within the owner's current system/control range. No normal save, running host or game was changed by the agent.

**Automated validation:** On base `58b1eec`, tool/solution restore and build passed with zero warnings/errors (**4.64 seconds** combined). Filter `FullyQualifiedName~CombatDroneTests|FullyQualifiedName~DroneSynchronizationTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~InventoryStackSplitTests|FullyQualifiedName~InventoryPersistenceTests|FullyQualifiedName~InventoryOwnershipTests|FullyQualifiedName~PilotBindingsTests|FullyQualifiedName~TypedFlightTests|FullyQualifiedName~NpcAggressionTests|FullyQualifiedName~LiveCombatObjectTests|FullyQualifiedName~DogmaWireTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, run with `dotnet test --no-build` and `xUnit.MaxParallelThreads=4`, passed **231 tests**, zero failed/skipped, in **114.30 seconds** command time (**1 minute 52 seconds** reported duration). This includes **135 existing combat-drone cases** and **five new synchronization cases**. New coverage uses a real ordinary undock and idle session ticks for both Brutix hulls, verifies five controlled moving drones and matching observer arrivals/motion/removals across four cycles, wrong-system attack rejection, valid attack/orbit/reconnect orders, repeated recall/relaunch identity, and reopened inventory conservation. Inventory-event cases cover complete one/five launches and partial seven-to-two bay contents. Both Python suites passed (**3 catalog**, **9 formatting**, **0.53 seconds** combined), and formatting verification passed across **786 files** in **22.14 seconds**. The required sequence took **141.60 seconds** combined. The pinned cache/panel callback audit passed against the final emitted notifications; documentation links/anchors/whitespace and `git diff --check` passed. Focused corrected selections passed five synchronization cases in **9 seconds**, and seven synchronization/conservation cases in **10 seconds**, before the final expanded run. Development checks corrected test-only assumptions about bay capacity, station lookup caching and decoding DBRow constructors; those earlier failed harness runs are not counted as validation passes. The full .NET suite was not requested or run.

**Live acceptance:** Not performed; agent client testing is disabled. The screenshot records the original defects; updated model orbit, panel timing and gameplay feel remain unverified.

**Optional maintainer checks:** Rebuild/restart and reconnect, then use Reconnect to Lost Drones for the already launched set if needed; launch/recall five and confirm bay/space counts; watch their orbit and motion from the owner and another pilot.

## Brutix Navy Issue launch compatibility, November 6, 2026

The maintainer's screenshot showed **Initial light and medium combat-drone support requires a Brutix in space**, then the maintainer identified the active hull as **Brutix Navy Issue**. The initial launch/order guard admitted only standard Brutix type **16229**. The continuing-control guard had the same restriction, so changing launch alone would release Navy Issue drones on the next owner update.

`DroneRules.SupportsHull` now admits **Brutix / 16229** and **Brutix Navy Issue / 33151**. Both persistence guards use that rule, and the rejection message names both supported hulls. Existing launch, attack, recall, reconnect, ownership and skill rules remain in force. Read-only inspection of pinned build-3662168 `client/types`, `client/typedogma`, `client/dogmaeffects` and type attributes confirms both hulls have **50 Mbit/s bandwidth** and **75 m³ drone capacity**, with no hull drone damage, durability or motion bonuses omitted by this extension. Navy Issue's distinct effect **5380 / shipHybridTrackingGBC2** modifies hybrid turret tracking, rather than drones. No persistence schema or wire contract changes are required.

The drone-catalog exporter now includes the Navy Issue. The fixture grows from **64 to 65 types** and adds its type/dogma records plus effect 5380; every pre-existing type/record retains identical values. Automated variant cases launch and recall all **41 supported drone profiles on both hulls**. Further cases cover both hulls' real bandwidth and bay capacity, rejection without inventory/control mutation, capacity loss, repeated combat cycles, restart/reconnect and native launch/bound-command/state/observer replies. The launch and sustained-control changes reuse the native contracts and [Carbon Destiny 27ee40b Thunkers.cpp](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp) simulation/ball carriers recorded below and consulted again for this correction; no new Destiny encoding or motion rule is introduced.

**Automated validation:** On base `7ab7791`, pinned tool/solution restores and build passed with zero warnings/errors (**2.16 seconds** combined). Filter `FullyQualifiedName~CombatDroneTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~PilotBindingsTests|FullyQualifiedName~TypedFlightTests|FullyQualifiedName~NpcAggressionTests|FullyQualifiedName~LiveCombatObjectTests|FullyQualifiedName~DogmaWireTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, run with `dotnet test --no-build` and `xUnit.MaxParallelThreads=4`, passed **206 tests**, zero failed/skipped, in **72.01 seconds** command time (**1 minute 10 seconds** reported test duration). This includes **135 drone cases**, with **59 additional Navy Issue cases**. Both Python suites passed (**3 catalog**, **9 formatting**, **0.53 seconds** combined), and formatting verification passed across **783 files** in **12.30 seconds**. The required sequence took **87.00 seconds** combined. Catalog re-export was byte-identical (SHA-256 **DDCBA8FB3C165DE4E30F04754332597B504A05890DF95FAE3C94AE0C9763A6DE**); documentation links/anchors/whitespace and `git diff --check` passed. The initial four-case launch selection reproduced the restriction for both Navy Issue light/medium cases while both standard-Brutix controls passed (**5 seconds** reported duration). After the shared admission correction, eight focused bandwidth/native/restart cases passed in **11 seconds** reported test duration. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled. The screenshot establishes the original restriction, not acceptance of the correction.

**Optional maintainer checks:** Rebuild/restart the server and reconnect, then launch light or medium drones from the Brutix Navy Issue, order an NPC attack and recall them; verify panel/model updates and retained control after several seconds.

## Brutix light and medium combat drones, November 6, 2026

The first drone milestone enables launching, direct NPC attack orders, return-and-orbit, return-to-bay and reconnecting lost drones from the **Brutix / 16229**. It admits **41 published static light/medium combat-drone profiles** in group 100, with 5 or 10 Mbit/s bandwidth use: civilian, Tech I, Tech II, Navy, Integrated and Augmented variants where present. Each retains its catalog damage mixture, damage multiplier, firing interval, optimal/falloff/tracking, signature reference, mass/agility, cruise/chase speeds, volume, bandwidth and defenses. Heavy, sentry, fighter and utility drones, mutations, drone equipment/rigs, assist/guard, explicit abandonment/scooping and PvP damage remain separate work. Other hulls are rejected until their drone roles and bonuses receive their own support; the Brutix has no drone damage/health role to omit.

`DroneRules` owns skill, movement and damage rules in Gameplay. Server owns catalog admission, inventory, saved flight/health state and atomic NPC settlement. Protocol owns native commands, named wire models and observer updates. `IPilotDrones` is the narrow persistence boundary. The checked-in fixture and `tools/Export-DroneCatalog.py` contain only inert pinned-catalog inputs, with build verification; no world/save data or client code is included. The 64 fixture types cover all 41 admitted drones, a heavy-drone rejection control, Brutix and prerequisite skills.

### Native requests and replies

Read-only inspection used **build 3662168**, `code.ccp` SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**. Client bytecode was decoded as data and never imported or executed. The local xdis inspection dependency required a signed marshal-long length correction to inspect negative Python 2 long constants; this affected only an ignored inspection copy, not Eden's codec or client files.

- `menuSvcExtras.droneFunctions.LaunchDrones` calls `eveMisc.LaunchFromShip`, which calls **ship.LaunchDrones([(itemID, quantity), ...], whoseBehalfID, ignoreWarning)**. Successful replies map each original stack ID to a Python **list** of launched individual IDs. Eden permits personal ownership only. A whole request validates before mutation; a rejected selection does not partially launch or alter its stacks.
- `eveMoniker.GetEntityAccess` binds **entity** to `session.solarsystemid2`, with the in-space system session check. Eden applies the same current-system binding and selected-pilot gate as its ballpark service, including an embedded first call.
- **entity.CmdEngage(droneIDs, targetID)**, **CmdReturnHome(droneIDs)** and **CmdReturnBay(droneIDs)** return an empty failure dictionary on success, as consumed by `HandleMultipleCallError`. **CmdReconnectToDrones(droneIDs)** also returns an empty dictionary on success. Invalid ownership, duplicate IDs, wrong locations, unsupported profiles, insufficient skills/resources and malformed shapes fail without changing the selection.
- **dogmaIM.ChangeDroneSettings** now saves the two validated aggression/focus-fire booleans rather than merely acknowledging them. Boolean, integral 0/1 and floating 0.0/1.0 catalog defaults retain their native interpretation. Pilot primes expose the active-drone limit and control range; ship primes/notifications expose bandwidth load and saved preferences.
- `michelle.Park.SetState` expects `droneState` entries with named **droneID, ownerID, controllerID, activityState, typeID, controllerOwnerID, targetID** properties. These are KeyVals. Live **OnDroneStateChange** takes those seven fields positionally. Snapshot and live adapters intentionally use different representations. Removal clears owner/controller in the state update before the ball is removed. Native activity constants are idle **0**, combat **1**, approaching **3**, departing **4** and departing2 **5**; return-and-orbit uses departing, recall uses departing2.
- Drone slims use category 18/group 100 and carry owner, controller and corporation identity. Owned bay drones and visible owned space drones now have native ItemGetInfo replies with skilled HP, damage multiplier, range and speed. Snapshots and additions include real shield/armor/hull fractions; recalled individuals retain their damage in the bay panel's `GetLayerDamageValuesByItems` reply.

### Rules, combat and lifetime

Launch requires real owned bay contents, an in-space living Brutix, the drone's trained prerequisites, enough effective ship bandwidth and at most **min(Drones level, 5)** controlled drones. Selected quantities split into durable singleton identities; the final selected unit may retain its original stack identity. Repeated/concurrent requests cannot duplicate items or exceed limits. Recall returns those same individual IDs rather than creating replacement stacks. Insufficient bay capacity leaves the drone in space. Losing skills or effective bandwidth releases excess drones without moving or deleting them.

Light/Medium Drone Operation supplies 5% damage per level for its size; Drone Interfacing supplies 10%. A racial specialization supplies 2% only when that drone requires it. Drone Sharpshooting modifies optimal, Drone Navigation modifies chase speed and Drone Durability modifies all three HP capacities by their pinned 5%-per-level bonuses. Control range is 20 km plus 5 km per Drone Avionics level and 3 km per Advanced Drone Avionics level. Manual attack requires a locked live NPC and control-range validation; warping NPCs reject new orders and cancel existing drone attacks; accepted drones then maintain their own chase/orbit and firing intervals. Return-and-orbit cancels that attack. Passive drones wait for orders; aggressive drones may defend against NPCs that fire on their controlling ship after the last explicit order. Focus fire chooses a common attacker; disabled focus fire permits distributing drones across attackers. These target-selection policies are Eden's initial behavior, not a claim about Tranquility's private AI.

Drone motion reuses the existing Carbon-derived `OrbitCourse` and the free-ball mass/agility time constant. It distinguishes chase and orbit speeds in both authoritative movement and client orders. Reference: Carbon Destiny **27ee40b38a563d29054b32f64c3ebc87fabaec1f**, [Ballpark.cpp EvolveOldStyleOrbit](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp) and [Thunkers.cpp WriteBallToStream](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp). Free-ball Follow/Orbit snapshots retain follow ID/range and explicit mass, velocity, agility and speed fraction. See the [Carbon license](../carbon-license.md).

Turret-style drone shots use catalog tracking, signature and range with Eden's existing accuracy/quality and layered resistance calculations. Saved per-drone deadlines prevent duplicate cycles. NPC damage, hostility, kill history, faction/security changes, bounty/tax and wreck creation share the existing settlement transaction. Competing drones cannot settle a kill twice. Native combat messages and timed effects reach the owner and observers. NPC turrets can retaliate against attacking drones; an initial 25% target-selection opportunity shares the NPC's existing weapon deadline, with real shield/armor/structure damage and permanent drone loss. NPC missiles still target the controlling ship. The resident NPC fast path falls back to the same transactional route while drones are controlled, preventing it from bypassing retaliation.

Schema **85** adds `WorldDrone`, `WorldDroneSettings` and the last NPC weapon target, without granting drones, skills, ISK or health. Position, individual damage, paid deadlines and preferences persist. Ordinary one-second owner updates advance movement/combat; duplicate callbacks and delayed/offline intervals do not replay missed cycles. Warp initiation, docking, gate/GM travel, ship loss and disconnect release control at the saved drone position. Downtime also releases control, clears targets/velocity and performs no offline combat. Reconnect requires owned supported drones in the current system and control range, with current skills/count/bandwidth checks. No transition teleports drones back into the bay or refunds losses.

### Validation and acceptance

**Automated validation:** On the integrated `d9d2d71` base, pinned tool/solution restores and build passed with zero warnings/errors. **368 focused .NET tests passed**: 366 in the affected gameplay/protocol/persistence/hosting batch, plus two isolated TLS translocation checks. This includes **76 drone cases**, all 41 catalog variants, real Brutix resources, rejection/unchanged-state checks, concurrent launch conservation, skills and native primes, physical recall, retained damage, restart/reconnect, flight transitions, NPC kills/rewards, NPC retaliation/loss and observer/snapshot packets. The final batch also covers NPC mining/EWAR and saved fittings after integration. Both Python suites passed (3 catalog setup and 9 formatting-policy cases); formatting passed across 782 files with the 140-column limit. The complete final sequence took **129.8 seconds**. Catalog re-export was byte-identical (SHA-256 `BA07E6612EC26EA7D877F22996F56F00C009E44C5228BD79ED24DB184CEADAEA`), repository documentation links and diff whitespace checks passed. No full .NET suite was requested or run.

The exact final test selections were:

```powershell
$filter = 'FullyQualifiedName~CombatDroneTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~PilotBindingsTests|FullyQualifiedName~TypedFlightTests|FullyQualifiedName~NpcAggressionTests|FullyQualifiedName~NpcMissileTests|FullyQualifiedName~MissileCombatTests|FullyQualifiedName~LiveCombatObjectTests|FullyQualifiedName~LiveSimulationTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~Hosting|FullyQualifiedName~DockedServicesTests|FullyQualifiedName~TranslocationTests|FullyQualifiedName~DogmaWireTests|FullyQualifiedName~SavedFittingsTests|FullyQualifiedName~NpcMiningTests|FullyQualifiedName~NpcEwarTests'
dotnet test --no-build --filter "($filter)&FullyQualifiedName!~RepeatedNativeTranslocationsKeepChatConnectedUntilActualPilotLogoff"
dotnet test --no-build --filter 'FullyQualifiedName~RepeatedNativeTranslocationsKeepChatConnectedUntilActualPilotLogoff' -- xUnit.MaxParallelThreads=1
```

Review and development checks corrected an extra query in the existing resident NPC fast path, stale NPC weapon targets, missing drone item-info admission and an older saved-fitting migration assertion tied to schema 84. The existing zero-query NPC combat regression passes with startup-warmed drone ownership. The TLS translocation check timed out in earlier parallel batches; the unchanged baseline and the final isolated check passed. The final sequence separates those two TLS cases from the heavier database batch. Earlier failed development runs are not counted as final passes.

**Live acceptance:** Not performed; agent client testing is disabled. Native models, panel refresh timing, weapon effects and flight feel remain unverified. No game, running server or normal save was modified.

**Optional maintainer checks:** launch/engage/recall light and medium drones on a Brutix; compare the owner and a second pilot's drone motion/effects; leave drones behind through warp/reconnect and confirm identity/damage retention. These checks are optional and do not block automated milestone completion.

The November 6 startup compatibility follow-up defers pre-migration drone-cache hydration and reconciles missing drone schema on current saves. See the [startup/save repair evidence](combat.md#mining-and-drone-startup-compatibility-fixes-november-6-2026).


## Drone control on ship destruction — November 17, 2026

Ship destruction releases the lost hull's deployed drones in the transaction that settles the loss. A surviving
observer sees the abandoned drone stop in space even if the controller was a bot and never advances again.
The drone keeps its item identity and owner. Loading a system also releases drones tied to a recorded ship loss in older
checkpoints. The fatal-volley check covers the observer contact and the reopened
drone record. Live acceptance was not performed. [EVE University drone mechanics](https://wiki.eveuniversity.org/Drone_mechanics)
