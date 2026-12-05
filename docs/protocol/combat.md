# Combat and NPC populations

[Documentation](../README.md) / [Protocol index](../protocol.md)

Targeting, health, weapons, NPC populations and behavior, losses, wrecks and repairs.

## Cluster Visualizer spawn pool evidence

The initial protocol review established the client contract below. The [resident mining fleet](#resident-mining-fleet-clusters)
now supplies the tool with a local response fleet.

Build 3662168 exposes Cluster Visualizer in the Insider QA menu. The tool calls
`entity.GetDebugSpawnPoolFleetEnemyClusters(poolID)` through `eveMoniker.GetEntityAccess()`, which binds to the selected pilot's
current solar system and requires flight. The pool selector accepts integers **1–999**. The tool sorts a Python list of cluster
dictionaries by the length of `item_ids` and the numeric `threat`. It colors only item IDs with a current bracket, then polls
again after ten simulation seconds.

The pool ID belongs to a runtime spawn-point pool. Pinned `RegisterSpawnPool` allocates it through the location's spawn pool
manager and saves it on the behavior blackboard. `InitializeSpawnPoolFleetAwareness` registers this ID with the same location's
awareness manager. Ship behaviors add their actual item IDs to the fleet. `InitializeEnemyClusterGeneration` starts a generator
using Dogma, the damage tracker and the cluster output channel. Its default update interval is twenty seconds. The target
selection code filters missing or cloaked balls, recomputes the cluster center and radius, and sums per-ship threat. The pinned
threat helper measures recent damage to NPCs plus healing by each ship and discounts abandoned ships. The generator itself is
absent from the shipped archive, and the mounted catalog supplies no pool instances.

EVE.js 261130.2 `npcData.js` defines named NPC profile pools, and its `entityService.js` supplies bound drone commands.
The published mining gameplay includes NPC miners that leave the belt and call a physical response fleet when threatened.
[CCP mining operations announcement](https://forums-archive.eveonline.com/message/6686600)
[EVE University NPC mining operations](https://wiki.eveuniversity.org/NPC_Mining_Operations)

| Extracted build 3662168 bytecode | SHA-256 |
| --- | --- |
| `eve/devtools/script/behaviortools/cluster_debugger.pyj` | `43b3f02749f72c43fab26c2e8cc901b6d177123c20f29a368744e1384a7ab830` |
| `eve/common/script/net/eveMoniker.pyj` | `be14810d589bdb33997db3e06c61bf1b3fa07fe49620efc497ff0524a0fb949f` |
| `behaviors/actions/entityspawning.pyj` | `959401e84cef98f35ac55df0e9dff56a584b752bcf985966cab4934ac95819b5` |
| `behaviors/actions/awareness.pyj` | `487a1501ef5373cccf41bc0789ec4608ef15584174c8ab1e4c58668c1d66af7d` |
| `behaviors/utility/threat.pyj` | `7837152bbbd9cd1961667cd9d17b1815cfd8567a411ebb3318914d37077d2b5d` |

**Automated validation.** The original evidence pass inspected the pinned archive and queried its mounted catalog read-only.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Resident mining fleet clusters

`EDEN_NPC_MINING_FLEETS=1` enables Eden's mining fleet awareness on a resident host. A mining operation registers its own first
free pool ID in the current solar system. The first operation uses pool **1**, the stock Cluster Visualizer default. The pool
registration and the response ship IDs survive checkpoints. The existing mining alarm, reinforcement warp, logistics and
retirement drive those physical ships.

The mining operation attributes attacks to their actual active hulls. It groups attributed hostile ships within the operation's
grid using Eden's 20 km maximum separation between cluster members. Defender aggression uses those groups to distribute targets.
The observer excludes departed, stored and cloaked hulls. Threat adds actual damage the fleet suffered in the previous ten
seconds, capped at 128 timestamps per hostile ship. A hostile ship can have zero recent damage. The fleet keeps up to 24
hostile hulls and clears combat attribution when the response expires. Repeated visualizer calls read current state without
advancing the encounter.

In space, QA can open **Insider → QA → Cluster Visualizer**, enter the local pool ID and start polling. The bound
`entity.GetDebugSpawnPoolFleetEnemyClusters` call returns Python list rows with `item_ids` and `threat`. An empty active pool,
an unknown local pool or an expired response yields an empty list. The client colors only ships with a current bracket.

### Automated validation

The exact `NpcMiningTests.NativeClusterVisualizerReadsLiveResponseTargetsAndRecentAppliedDamageAcrossCheckpoint` filter passed
one case on the Phase 21 baseline with the fleet changes. The build took 23.27 seconds and the test run took 17.70 seconds.
It covers actual applied damage, defender target assignments, two clusters after separation, checkpoint and reopen, the gate
cloak and threat deadlines, retirement, and the QA, system and host-option checks.

The affected filter selected `Mining.NpcMiningTests`, `Combat.NpcCombatTests`, `Combat.NpcEwarTests`,
`Persistence.NpcPopulationValidationTests` and `Persistence.WorldMigrationTests`. Its 187 cases passed after a 1.22-second build
and 120.66-second test run. This run preceded the final persisted alarm-identity check covered by the exact run above.
The final build also passed all 56 `Mining.NpcMiningTests` cases in 57.09 seconds. Selected CSharpier checks and the repository
line-width check passed.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## CONCORD Rogue Analysis Beacon

`EDEN_CRAB=1` enables the standard CONCORD Rogue Analysis Beacon on a resident host. The stock cargo launch consumes
one beacon in eligible known low-security or null-security space, places a system-wide warpable contact, and uses
the mounted activation and decay deadlines. The stock Link action validates the active hull against the mounted
ship type list, checks proximity and travel state, and starts a four-minute link. The World owner commits the ship
and link state, the 33 Complex Encryption Qubits (CEQs), and 550 points of local signal interference together.
The link prevents travel, cloaking, tethering and safe logoff until the post-link restriction expires.

`characterEnergyMgr.GetMyEnergyState()` returns the selected character's current CEQs as a native
`CharacterEnergyState`. It uses the wall clock across restarts and recharges a maximum 100 CEQs at 4.4 per hour.
The map shows current signal interference through `solarsystemInterferenceMgr.GetLocalInterferenceState` and
`GetAllInterferenceBands`. A committed link refreshes the initiating client's energy and local interference gauges.

The local encounter uses one mounted Alvus Queen and a crate of Rogue Drone Infestation Data. The creature's death
starts the saved ten-minute scan. The resulting container is reserved to the linking pilot in the same hull for two
minutes, then its remaining cargo is public. Maintenance settles a completed scan using the saved deadline, even if
the host reopens after the beacon's original expiry. An interrupted scan forfeits its reward if the beacon expires or
is destroyed first. Eden authored this encounter and payout. The carrier-specific beacon, temporary resistance bonus,
and additional hostile waves remain pending.

Build **3662168** `characterenergy/characterEnergyState.pyj` and `characterenergy/const.pyj` define the constructor
fields and recovery rate. `spacecomponents/client/components/linkWithShip.pyj` reads the native link tuple and sends
`beyonce.CallComponentFromClient(beaconID, 'linkWithShip', 'InitiateLink')`. The mounted `client/spacecomponentsbytype`
row for type **60244** specifies the costs, timers, and `client/typelist` **300**. EVE.js **261130.2**
`characterEnergyMgrService.js`, `solarsystemInterferenceMgrService.js`, and `mobileAnalysisBeaconRuntime.js` corroborate
the wire reductions, resource lifetimes, and native notification and slim-item fields. [Pinned call inventory](../client-routes/routes.json) ·
[CCP Rogue Analysis Beacon](https://support.eveonline.com/hc/en-us/articles/4408566646162-CONCORD-Rogue-Analysis-Beacon-CRAB) ·
[EVE University mobile structures](https://wiki.eveuniversity.org/Mobile_structures#CONCORD_Rogue_Analysis_Beacon)

**Automated validation**

`Test-Feature.ps1` exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Exploration.AnalysisBeaconTests.NativeBeaconLinkConsumesQubitsRunsAnalysisAndReopensDurableState`
passed both cases in 25.40 seconds after a 23.68-second isolated build. The fixture covers the stock launch and link packets,
owner-specific wire balances, safe-logoff denial, exact activation and scan deadlines, reserved-cargo access from both an
unrelated pilot and a replacement hull, and public recovery after checkpoint reopen. The route inventory classifier tests
passed 21/21 in 0.835 seconds and the catalog runtime access policy passed.

The focused dependency run passed 145/145 in 48.32 seconds after a 1.28-second build. It included `AnalysisBeaconTests`,
`MapStartupTests`, `SafeLogoffTests`, `BlueMarshalTests`, `JettisonTests`, `WreckTests`, `StructureTetherTests`, and
`CapitalTravelTests.MobileCynoWarmsForLaunchFleetAndInhibitsModuleIgnition` and
`CapitalTravelTests.TurretDamagePersistsAndDestructionRetiresFleetDeployable`. CSharpier checked all 28 affected C# files.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

None.

## Native duel challenges

The bound `crimewatch` service sends `OnDuelChallenge(sourceID, corporationID, allianceID, expiryTime)` after
`StartDuelChallenge(targetID)`. `RespondToDuelChallenge(sourceID, expiryTime, accepted)` echoes the advertised Blue
FILETIME and carries a native boolean. The 30-second offer belongs to both selected sessions. Each pilot can have one
outgoing and one incoming offer, and a replacement offer has a distinct expiry value on the wire. Auto-reject and
blocked contacts gate new invitations. Departure, disconnect and the deadline clear pending invitations.

Acceptance in an eligible shared system or docking venue opens the existing five-minute limited engagement. Both
pilots gain normal Crimewatch rights against each other, including under full safety. Combat extends the engagement
through the existing aggression owner. The accepted engagement survives reconnect and checkpoint reopen. Declines and
nearby acceptance use the client's native `OnRemoteMessage` dialog keys.

Pinned build **3662168**, stock `code.ccp` SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, supplies the route and event shapes in
`crimewatchSvc.pyj` (`StartDuel` offset 46 and `OnDuelChallenge` offset 216). `CharacterChecker.OfferDuelMenuEntry`,
`eveMoniker.CharGetCrimewatchLocation`, `crimewatch/const.pyj` and `client/dialogs` IDs 3916–3920 and 3923–3924
establish the menu eligibility, binding, persisted setting and dialogs.
Local EVE.js 261108.1 `services/security/crimewatchService.js` (`2e3562a6e209`) corroborates the offer lifecycle.
[CCP duel rules](https://support.eveonline.com/hc/en-us/articles/203268611-Duels-Limited-Engagements) ·
[EVE University timer reference](https://wiki.eveuniversity.org/Timers) ·
[Carbon Blue marshal source](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp)

## CONCORD squad reuse and pulling

A response squad stays in its solar system after the ship loss settles. The next criminal ship reserves the nearest
available squad. If a member is within 150 km, the squad responds from its existing position. A squad elsewhere in the
system relocates to the new response scene at the saved deadline and keeps its three NPC identities. When the system
has no available squad, a fresh squad dispatches. A ship lost before arrival releases its reservation. World schema 262
stores the reserved Commander ID, so at most one pending response owns a squad after checkpoint reopen or offline settlement.

| Displayed security | Fresh | Local | Elsewhere in system |
| --- | ---: | ---: | ---: |
| 0.5 | 19 s | 9 s | 24 s |
| 0.6 | 14 s | 8 s | 19 s |
| 0.7 | 10 s | 7 s | 15 s |
| 0.8 | 7 s | 5 s | 12 s |
| 0.9 | 6 s | 4 s | 11 s |
| 1.0 | 6 s | 2 s | 11 s |

These deterministic deadlines use documented first-action estimates. Eden fills in the unreported bands and applies
the same five-second relocation adjustment across them. The Commander settles an outstanding hull loss 15 seconds
after the saved response deadline. Relocation moves the squad in a single position change at arrival. Observers receive
existing NPC scene additions, removals and position updates. Eden keeps idle squads across restarts and through
Tranquility's daily downtime boundary.
Local EVE.js 261108.1 `services/security/crimewatchState.js` (`46cf97d25ba2`) supplies the comparison for the 150 km
threshold and responder reuse. The pinned Captain and Commander records remain the source of their effects.
[EVE University response times](https://wiki.eveuniversity.org/CONCORD#Response_times) ·
[CCP discussion of CONCORD pulling](https://forums.eveonline.com/t/pulling-concord-is-now-a-permaban-offense/334480/54) ·
[Archived downtime observations](https://forums-archive.eveonline.com/message/5382526/) ·
[Carbon Destiny position setter](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp#L621)

**Automated validation.** The exact reuse test passed all four resident and disk-backed cases in 42.67 seconds.
The `Combat.ConcordTests` and `Combat.NpcSceneUpdateTests` filter passed 48 cases in 34.74 seconds with zero skips.
It covers competing claims, early loss, persisted reservations, migration from schema 261 and observer position corrections.

## Target cancellation, assistance and encounter damage accounting

- Cancelling a shared pending target scan prevents it from becoming a lock later, even if the target remains visible.
- High-security assistance to a suspect or outlaw applies the criminal timer required by its safety decision. The
  resident transaction schedules CONCORD when that timer is active.
- Assistance checks active limited engagements against each opponent. A pilot who shares every active engagement
  with the recipient can help without a third-party engagement penalty.
- Abyssal and simulated mission kills clear the destroyed NPC's damage ledger when that encounter settles it.
  Completion and reward state remain durable across checkpoint reopen.

Build 3662168 `TargetMgr._LockTarget` handles `TargetingAttemptCancelled` at offset 126. `OnTarget` handles the
`lost` event at offsets 56–74. `CrimewatchService.GetSafetyLevelRestrictionForAidingTarget` is a client preflight.
The server resolves the actual engagements and commits the timer. EVE.js 261108.1 `targeting.js`
(`94ca06738818`) validates pending scans before completion, and `killmailTracker.js` (`97cbfc3c26c5`) bounds
its damage ledger. [CCP criminal timer](https://support.eveonline.com/hc/en-us/articles/203268591-Criminal-Timer) ·
[CCP limited engagements](https://support.eveonline.com/hc/en-us/articles/203268611-Duels-Limited-Engagements)

## Missile contact after undocking and disconnecting

Undocking from an NPC station can leave the saved ship position's system implicit. The missile service now keeps its validated
logoff contact in that system until the saved timer expires. The resident regression launches a missile while the target is online,
disconnects the target, and verifies one impact against the same hull while the PvP logoff timer runs.

The existing build 3662168 missile activation and damage wires apply. EVE.js 261108.1 preserves ship position and logoff state in
its socket lifecycle (`network/tcp/index.js`, SHA-256 prefix `bfdc20ce759d`). CCP documents attackable ships during the capsuleer
logoff timer. [CCP logoff timers](https://support.eveonline.com/hc/en-us/articles/203208932-Weapon-and-Logoff-Timers)

## NPC identities for encounter waves

On `9776f92e`, a timed reinforcement after checkpoint reopen reproduced the reported session rejection
`Duplicate resident WorldNpc identity`. Ordinary NPC spawns use the same sequence that advances when an
encounter assigns an NPC ID from its site and wave. An ordinary spawn can therefore claim an ID before a later
wave needs it.

Anomalies, DED rooms, mission waves, and career salvage wrecks now use the authored NPC ID when it is free and
allocate through the existing sequence when it is occupied. Encounter membership and wreck references use the
selected ID. Career salvage cleanup follows its wreck's source reference, keeping the NPC that held the preferred
ID. This lets saved encounters advance with existing NPC identities intact. EVE.js
`server/src/space/npc/nativeNpcStore.js` also uses a persistent counter to allocate NPC entities.

Automatically allocated NPCs also skip occupied IDs if an interrupted resident publication left rows ahead of
the sequence. A retry preserves those rows and advances the sequence with the successful allocation. The
checkpoint regression covers rollback, retry and reopen with an intentionally stale resident sequence.

**Automated validation**

`TimedWaveSpawnsWhenAnotherNpcAlreadyOwnsItsFirstIdentity` reproduced the disconnect exception before the fix
and verified that a saved wave advances once while the original NPC survives. The occupied-source case of
`CivilianSalvagerRecoversOneBlackBoxFromTheGuardedCareerWreck` reproduced the same exception on the career
mission path added in `3cdda38f` and verified that completion and checkpoint reopen preserve the unrelated NPC.

The solution built without warnings or errors. The combined class filter for `CombatAnomalyWorldTests`,
`CombatAnomalyFrameTests`, `DedAndGhostSiteTests`, `SleeperGuardedSiteTests`, `MissionEncounterTests`,
`CareerIndustryTests`, `EnforcerCareerTests`, and `NpcEncounterTests` passed 97 cases in 53.51 seconds.
All 17 Python policy cases and the repository formatting check passed.

**Live acceptance**

Not performed; agent client testing is disabled.

## Lowsec unlawful aggression penalties

A paid unlawful offensive action against a ship or capsule applies a security-status loss in the resident Crimewatch
action. Repeating attacks from the same ship against the same target within the active hostility window continue the
engagement with one security loss. A different target ship or a new engagement can incur another loss. The saved
hostility marker and security history survive checkpoints. The history exposes pinned build 3662168
`appLogConst.eventSecStatusIllegalAggression` (379) and identifies the victim, solar system, and signed modification.
The pinned archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

Eden applies 2.5% for ships and 25% for pods, scaled by system security and the difference in pilot security status,
with security status clamped to the character range. CCP documents the first-action settlement and scaling. The
coefficients follow EVE University. The older EVE.js `crimewatchState.js` also settles at aggression, with a different
formula for computing the resulting security value. [CCP Crimewatch](https://www.eveonline.com/news/view/introducing-the-new-and-improved-crimewatch)
· [EVE University security status](https://wiki.eveuniversity.org/Security_status#Losing_security_status)

Lowsec NPC gates and stations with empire guard perimeters receive two stationary sentries, using build 3662168
Sentry Gun group 99 types 1194, 3740, 3742 and 3743. Eden uses its local NPC grid range and places the guns clear
of the anchor and exit lanes. A committed illegal attack can draw local guns immediately. War targets and prior
suspect flags on arriving ships do not trigger them. A sentry relinquishes the attack when the ship warps away or
leaves range. CONCORD remains a high-security response. [CCP sentry rules](https://www.eveonline.com/news/view/patch-notes-for-retribution-1)

**Automated validation.** The focused faction warfare, Crimewatch, CONCORD, turret, drone, security status, tether,
guard and NPC motion filter passed 228 of 229 cases in 2 minutes 52 seconds. The legacy hostility fixture needed to
remove the new column to represent schema 99 accurately. After correction, the exact legacy migration, security
penalty checkpoint and lowsec sentry regressions passed 3 of 3 in 16.09 seconds. The integrated solution built
without warnings in 17.96 seconds. Both Python policy suites and formatting and line-width checks passed.

## Ship kill marks

The final-blow hull earns one mark when it destroys another corporation's piloted capsuleer ship. Capsules, shuttles,
and corvettes are excluded. The assembled hull retains up to **999** marks through owner transfers and checkpoints.
Destruction and repackaging remove its mark row, including repackaging that retains the item ID for later assembly.
Schema **285** stores the marks associated with each assembled hull. The ship-loss owner commits the award with the loss
and combat report, so a failed or repeated loss does not award a second mark. Old worlds begin with no inferred marks.

Build **3662168** `menusvc.pyj` (`403dc5ee4f22`) calls `shipKillCounter.GetItemKillCountPlayer(itemID)` in
`GetGMTypeMenu` at offsets 1371–1392. Eden exposes the count to the low-GM diagnostic as a cached integer scoped to
`charid`. EVE.js **261130.2** `services/ship/shipKillCounterService.js` (`b8542dab25ab`) corroborates the cache scope.
[CCP killmark rules](https://support.eveonline.com/hc/en-us/articles/206403789-Killmarks) ·
[EVE University killmarks](https://wiki.eveuniversity.org/Killmarks)

## Bounty and activity SP ticks

The first bounty share or whole activity SP award opens a pilot's payout window. The default is
20 minutes. Later awards before the deadline join that window. The first award at or after
that deadline opens a new window even if the previous payout is still due. Mining can open
and settle a window by itself. Ore, ice and gas collection still deliver cargo as the cycle settles.
The existing per-kill and per-harvest SP calculations determine how many whole points enter the window.

Fleet bounty shares are fixed at kill time. Settlement combines ISK by pilot and solar system, then
applies the recipient's current corporation tax rules to each system's total. The wallet journal
uses CONCORD as payer and the solar system as the reference for entry type 85. The pinned 3662168
accounting catalog confirms entry types 85 (Bounty Prizes) and 92 (Bounty Prize Corporation Tax),
and the native wallet formatter resolves the system reference. The existing wallet monitor publishes
changes after settlement, and activity SP remains a silent credit to the unallocated pool.
[Wallet formatter evidence](#civilian-weapon-firing-npc-destruction-and-bounties-november-2-2026)

EVE University describes the 20-minute bounty window and on-grid fleet sharing. The local EVE.js 261108.1 reference
in `server/src/services/bounty/bountyRuntime.js` groups per-system awards on a shared character deadline
and starts a new deadline when the character has no open window. Eden extends this window to activity SP.
[Ratting guide, revision 230418](https://wiki.eveuniversity.org/index.php?title=Ratting&oldid=230418#Bounties)

The resident economy records the pending tick atomically with the kill or harvest. Server maintenance
checks for due ticks on startup and once per second, including for offline pilots. Wallet balances,
journal records, taxes, SP and removal of the pending tick commit together and are saved by normal
world checkpoints. A restored outstanding tick keeps its saved deadline and amounts. The administration
page configures the interval under **Rewards**. Changes take effect after restart, and 0 pays new
awards immediately. See [world settings](../world-configuration.md#world-tuning).

### Automated validation

The affected filter passed 174 cases in 75.22 seconds. It covered `NpcSkillPointRewardTests`,
`MiningSkillPointRewardTests`, `WorldTuningTests`, `WorldMigrationTests`, and the focused wallet,
weapons, mining and administration cases listed in the TRX report. A second filter ran
`FreshCouriersAndRatsEarnTheirShipsAndPayToReplaceBothAfterLoss` and
`FreshPaidMinerRunsCorporateProduction` against the installed build 3662168 catalog.
Both passed in 45.73 seconds. The solution build, catalog and formatting policy tests and
`Format.ps1 -Check` passed. The full .NET suite was outside the requested scope.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

### Native bounty combat-log notices

Each eligible pilot receives an `OnBountyAddedToPayout` combat-log notice when the kill or fleet share commits.
The notice carries that recipient's share and their saved payout deadline. Immediate payouts use the award time.
Selected sessions drain their own notices. The wallet updates when the award pays, and earned activity SP credits
the unallocated pool silently.

Build **3662168** `notifications/client/bountyNotificationAdapter.py` lines 9–22 reads `amount`, `payoutTime`,
`enemyTypeID` and `isModified`. `eve/client/script/ui/shared/uilog.py` lines 265–276 honors the combat bounty display
setting and uses the modified-bounty text when a rate changes the gross award. The character-addressed native notice
uses a `util.KeyVal` with whole ISK, a 64-bit FILETIME, NPC type and modification flag. EVE.js **261108.1**
`bountyRuntime.js` lines 545–564 and 1137–1143 corroborates that form and queues each fleet member's share separately
(SHA-256 prefix `978bb72212f5`). The stock `code.ccp` SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. [EVE University bounty payouts](https://wiki.eveuniversity.org/Ratting#Bounties)

The resident schema audit now covers the existing activity reward tick table, its pilot and deadline key, and the
system-keyed bounty JSON. The same audit covers the existing corporation medal and medal award tables. These
mappings use the current schema version.

**Automated validation.** `NativeBountyNoticeUsesEachFleetShareAndSavedDeadlineBeforeSettlement`,
`MiningOpensTheSharedTickAndLateSettlementKeepsPilotDeadlinesSeparate`, and
`RegisteredResidentRowsCoverEveryScalarColumnOfTheirSavedModels` passed in 17.97 seconds. The build retained
the default arguments for existing direct callers. The native-session fixture needed empty asteroid-count records
for its belt metadata. The final native case checks distinct fleet shares and deadlines, no early wallet or SP
credit, and exactly-once settlement. The checkpoint case reads both saved tick shapes through EF before reopening.

The affected filter passed **213 cases** in **222.12 seconds**, with zero failures or skips. It selected
`NpcSkillPointRewardTests`, `MiningSkillPointRewardTests`, `PilotCombatTests`, `MissileCombatTests`, `SmartbombTests`,
`PilotDroneTests`, `IncursionSystemEffectsTests`, `CorporationMedalTests`, `WorldMigrationTests`, and the exact resident
schema audit. The solution built in 0.99 seconds without warnings or errors. Both Python policy suites (8 catalog and
9 formatting tests), catalog runtime policy, .NET style, scoped CSharpier, line width, and documentation links passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** With combat bounty messages enabled, defeat a bounty NPC while a fleetmate is
on grid. Compare the two combat-log shares and confirm that each wallet updates at its payout time.

### Bounty wallet kill breakdown

The wallet journal for an NPC bounty payout now shows the number of kills of each NPC type. Counts accrue in the
recipient's payout window, separately for each solar system. Each eligible fleet recipient gets one count per kill
that contributes to their own payout. An immediate payout records the single victim. The journal retains its existing
CONCORD payer, system reference, gross bounty, and separate corporation tax entry.

Schema **246** adds the nullable `WorldNpcBounty.Breakdown` column. Pending ticks and settled payouts carry the same
type counts through checkpoints. Existing rows without counts remain readable. If an older pending bucket receives
new kills, the journal shows the known counts with the native incomplete-list marker.

Build **3662168** `transactionsUtil.py` lines 113–154 loads the wallet description as YAML and resolves integer keys
in `NBL` as NPC type IDs. The presence of `NBLT` displays the incomplete-list hint. `appConst.py` lines 961–962 names
both fields. EVE.js **261108.1** `bountyRuntime.js` lines 688–695, 826–837, and 1188–1206 records counts per type,
persists them, and emits numeric YAML keys (SHA-256 prefix `978bb72212f5`). The stock `code.ccp` SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. [EVE University bounty payouts](https://wiki.eveuniversity.org/Ratting#Bounties)

**Automated validation.** `NativeBountyJournalPreservesVictimCountsAcrossBothCheckpoints`,
`Version245BountyJournalKeepsUnknownAndPartialBreakdownsDistinct`, `KillAddsToTheSavedPoolWithoutSkillPointNotifications`,
and `RegisteredResidentRowsCoverEveryScalarColumnOfTheirSavedModels` passed all six cases in 41.70 seconds.
They cover NPC type ordering, multiple kills, separate system and fleet payouts, native journal replies, old and
partially known entries, immediate settlement, and duplicate-payment prevention across checkpoints.

The affected filter passed **97 cases** in **55.46 seconds**, with zero failures or skips. It selected the bounty
journal and reward tests, pilot combat, corporation wallets, typed service models, and world migrations, along with
the exact fleet bounty, autonomous ratting, and resident column-audit cases. The solution built in 0.72 seconds without
warnings or errors. Both Python policy suites (8 catalog and 9 formatting tests), catalog runtime policy, .NET style,
scoped CSharpier, line width, and documentation links passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Kill two different bounty NPC types in one system and inspect the wallet journal
tooltip for the resulting payout.

### NPC bounty eligibility by owner

NPC display and settlement read the same owner-specific base bounty. On a type with an `entityBounty` component,
the base attribute 481 is multiplied by the NPC's listed owner rate. An owner absent from that component yields zero.
Types without the component keep their usual role-based bounty. The configured world and Incursion rates continue
to apply to the resolved base before payout, fleet splitting, and activity SP calculations.

The pinned catalog lists a 50,000 ISK type bounty for the mining Venture (type 42533). Its bounty owner map
omits the empire mining corporations Eden seeds. Their mining hulls have no bounty and yield their usual wreck and
standing consequences. The owner-multiplier lookup adds no saved world fields.

Build **3662168** `npcs/client/components/entity_bounty.py` lines 26–35 reads the actual slim-item `ownerID`
and the typed catalog component (SHA-256 prefix `9e7a380e4c42`). Eden's slim row uses the NPC's corporation ID.
EVE.js **261108.1** `npcPresentation.js` lines 199–224 reads the authored amount or dogma fallback (prefix
`2330911cf930`). The pinned component supplies the owner rule. [EVE University NPC mining operations](https://wiki.eveuniversity.org/NPC_Mining_Operations)

**Automated validation.** The exact filter for `NativeNpcBountyUsesItsActualOwnerForDisplayAndSettlement`,
`KillsTransferHarvestedOreToWreckAndLoseOnlyCorporationStanding`, and `KillRewardsUseRoleAndActualCorporation`
passed all 13 cases in 15.81 seconds. They cover component absence, a fractional owner rate, an unlisted owner,
AddBalls and SetState slim rows, deferred and immediate ISK and skill points, and empire mining wreck cargo and standing.

The affected filter passed 192 cases in 113.15 seconds with zero failures or skips. It covered NPC population, mining,
bounty and skill-point rewards, encounters, scene reads, catalog sharing, Incursion effects, world tuning, and the
exact warmed contact and fleet bounty cases. The solution built without warnings or errors in 0.70 seconds.
The Python catalog and formatting suites (8 and 9 cases), catalog runtime policy, .NET style, scoped CSharpier,
line width, and documentation links passed. The repository-wide formatter reported six ignored NuGet XML files under
`.artifacts`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Compare the Selected Item bounty for an empire mining NPC and an eligible pirate.

## Aggression box indicators — November 15, 2026

The maintainer reported intermittent aggression boxes while mission NPCs were firing. Two outbound paths omitted the offensive
event used by the native client: integrated NPC guns with catalog turret type zero, and physical missile flights. Incoming damage
and target-lock events alone do not establish the red indicator. EVE University's
[mission guide](https://wiki.eveuniversity.org/New_Players_Guide_to_L4_Mission_Fleets#During_combat) distinguishes yellow targeting
from red offensive activity.

Integrated guns now publish a named, nonvisual `OnSpecialFX` start/stop while retaining their existing shot/contact lifetime.
Physical missiles publish the same indicator after their ball addition, replay it in snapshots, and stop it before removal,
when orphaned or when the session forgets its missile scene. Each missile uses its projectile identity as the indicator module,
so one impact cannot clear another missile's attack. Existing turret visuals and target-lock notifications retain their owners.
The change reads existing resident contacts and adds no gameplay persistence or database queries.

Evidence: isolated inspection of build **3662168** `tactical.pyj` `TacticalSvc.OnSpecialFX` (line 414), `fxSequencer.pyj`
`FxSequencer.OnSpecialFX` (line 441), and `michelle.pyj` `OnSpecialFX` (line 2087). The ballpark forwards the event unchanged.
Tactical tracks offensive events aimed at the current ship independently of graphics;
its stop signature compares module, graphic, start time and duration. An empty graphic returns from the sequencer without a
render activation. The pinned original `code.ccp` SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. The headless check exercises only isolated handlers with
stub services; no module body, UI or game session starts. Carbon's
[Destiny source at 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp)
was consulted for the unchanged ball delivery boundary. The local evejs reference also identifies the missing offensive event
for missile boxes in `server/src/space/destiny/presentation/specialFxPayloads.js`, SHA-256
`ee7b9b8f6a6efeafea142985239cd04692cfd07f9aafe3aa4bd5ff86e5a8500b`. No reference implementation was copied.

**Automated validation:** Tool and solution restores passed. The initial stable solution build passed with zero warnings/errors in
**9.88 seconds**. The affected selection passed **231/231 cases, zero skips, in 1 minute 40 seconds**. It OR-joined
`FullyQualifiedName~.<class>.` for `NpcCombatTests`, `NpcSceneUpdateTests`, `NpcSceneReadTests`, `NpcMissileTests`,
`PilotMissileTests`, `MissileCombatTests`, `MissileBallparkTests`, `TargetLockSessionTests`, `TargetingTests`, `FlightSessionTests`,
`FlightBoundaryTests`, `InsuranceLossTests`, plus `FullyQualifiedName~.Hosting.`. Both Python policy suites passed
(**8 catalog checks in 1.836 seconds**, **9 formatting-policy checks in 0.035 seconds**), and formatting/140-character verification
passed across **2,327 files**. The pinned-handler check passed offensive/ignored starts, overlapping attacks, exact stop signatures,
duplicate replay and nonvisual FX handling. Full .NET regression was not requested or run.

After integrating utility-drone main revision `4e442eb2`, solution restore and build passed with zero warnings/errors in
**1 minute 12.99 seconds**. The final expanded selection passed **663/663 cases, zero skips, in 8 minutes 10 seconds**.
It used the preceding filter plus `CombatDroneTests`, `DroneEquipmentTests`, `MiningDroneLifecycleTests`, `UtilityDroneTests`,
`UtilityDroneIntegrationTests` and `UtilityDroneSafetyTests`, each using the same fully qualified class pattern.
Both Python policy suites passed again (**8 catalog checks in 1.519 seconds**, **9 formatting checks in 0.022 seconds**),
and formatting/140-character verification passed across **2,337 files**. The extended pinned-handler check also passed actual
ballpark dispatch through both Tactical and FxSequencer. Documentation anchors, source fingerprints and diff whitespace passed.

The exact initial `Test-Feature.ps1` filter joined the methods
`NpcSceneUpdateTests.IntegratedWeaponIndicatorsFollowShotsRetargetingReplayExpiryAndDeparture`,
`MissileBallparkTests.MissileIndicatorsTrackEachProjectileAcrossSnapshotsOrphaningAndRemoval` and
`MissileBallparkTests.AttackIndicatorUsesNativeOffensiveEventsWithoutInventingAWeaponGraphic` under
`Eden.Protocol.Tests.Combat` / `Eden.Protocol.Tests.Flight`; all five cases passed in **19.11 seconds**, with an **18.58-second** build.
The repeatable pinned-handler command is
`python tests/Eden.Protocol.Tests/Combat/attack_indicator_client_test.py E:/EdenDev/3662168`.

**Live acceptance:** Not performed; agent client testing is disabled. Native rendering and gameplay feel remain unverified.

**Optional maintainer checks:** After deploying and restarting the server, compare yellow/red boxes during a mission with
integrated guns and missile NPCs, including recalling drones and warping away/back.

## Missile impact timing and damage application

Missiles begin at the launch timestamp. Paid flight snapshots carry the target motion at launch and at the last resolved boundary.
Resident Destiny frames retain intervening turns while the target has incoming missiles. The collision solver uses each frame's velocity
during its own interval and supplies the contact speed to the warhead. When a frame is missing, the flight continues with the last
known motion until a new sample covers the interval. Older snapshots start from the first available observation.
Overlapping due flights settle in contact-time order, with projectile identity breaking ties.

A stationary pilot's unaimed launch uses the rear of the ship's retained heading. NPC warheads keep the charge's damage reduction
exponent. Build 3662168 attribute 860 is `missileEntityAoeFalloffMultiplier`. The evejs comparison used
`server/src/space/combat/missiles/missileSolver.js` (SHA-256 `7c93f96dd80e175ff8e8627b37aac6231b628db23385b3be115ccfb7e2cd0c03`).
[Carbon launch orientation](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Thunkers.cpp)
and [EVE University missile mechanics](https://wiki.eveuniversity.org/Missile_damage) describe the launch and application references.

Drone guns and NPC retaliation measure range between hull surfaces. Vorton arcs use the catalog signature default and the drone's
Bioluminescence modifier when applicable. Breacher Pods use the NPC's effective shield and armor capacities for both the percentage
cap and the resulting health, including Gamma and Firestorm weather. [Abyssal Deadspace](https://wiki.eveuniversity.org/Abyssal_Deadspace)

Hull attribute 484 supplies shield uniformity. Tactical Shield Manipulation adds five percentage points per level. For a hull with
0.75 base uniformity, armor becomes eligible for penetration below 25% shields at level 0 and below 5% at level IV. Level V prevents it
on that hull. Hulls with different catalog values retain their own thresholds, including shuttles with 0.50 base uniformity.
The references establish the thresholds. Eden models the probability and the raw fraction diverted to armor as the difference between
the threshold and the current shield fraction. The target, hit timestamp, shield charge and incoming damage give a repeatable draw
for speculative combat and settlement. Each layer applies its own resistances. [Tactical Shield Manipulation](https://wiki.eveuniversity.org/Skills:Shields#Tactical_Shield_Manipulation)

Automated validation passed 516 affected tests in 223 seconds. The filter joined
`FullyQualifiedName~.<class>.` with OR for the following classes.

- `NpcMissileTests`, `PilotMissileTests`, `MissileCombatTests`, `MissileFlightTests`, `MissileRulesTests`, `WeaponBankTests`
- `AdvancedWeaponTests`, `SmartbombTests`, `CombatDamageTests`, `AbyssalEnvironmentTests`, `NpcCombatTests`, `PilotHealthTests`
- `DroneDamageRangeTests`, `LiveDroneRulesTests`, `CombatDroneTests`, `PilotDroneTests`, `ResidentDroneTests`, `DroneCombatTriggerTests`, `ExpandedCombatDroneTests`

The same NPC missile dealt 10 raw damage to a target stationary at contact and 1.3 to a target moving at 1,000 m/s.
Polling a second late gave the same damage and contact timestamp in both cases, including after the moving target stopped.
Live acceptance was not performed. Agent client testing is disabled.

## NPC weapon capability correction — November 15, 2026

The user reported that unidentified mission NPCs seemed to inflict excessive damage. The catalog audit found **19 of 198**
distinct mission hulls with a missile type and a **1 ms** launch duration but no `missileLaunchingForEntity` effect (**569**).
Those hulls occur in **16 admitted level 2–4 missions**. Affected NPCs include Pithum Ascriber, Pithum Silencer, Gistum Defeater,
Gistum Predator, Centus Tyrant, Centus Dark Lord, Centus Overlord and Corpus Pope. Attribute-only weapon admission incorrectly
gave them extra missiles every eligible session frame. This establishes a concrete defect consistent with the report;
it does not identify which NPC the user encountered.

The direct-weapon audit found the same attribute-only defect on Spider Drone I (16210), which retains 6.25 raw EM damage
per turret cycle but declares only webifying/support effects. It now remains a support NPC. This matches
[CCP's Trinity correction](https://www.eveonline.com/news/view/eve-trinity-changes-and-fixes-1), which states that Spider Drone I
only webifies while Spider Drone II also deals damage, and the pinned catalog's absence of attack effect 10.

NPC combat profiles now suppress the inert missile type unless effect 569 is declared. Resident combat, population and guard
profiles use that same catalog boundary, preventing phantom missile range from affecting detection, pursuit or bot estimates.
Direct turret cycles also require the declared turret attack effect (10); an optional turret graphic is still unnecessary.
Launch authorization independently requires the effect, and incoming flights from a hull without it expire without applying
damage, including projectiles saved before the correction. Declared missile launchers retain their catalog damage, application,
flight and cycle values. Declared turret damage and cycles retain their catalog values. No saved schema or Blue/Destiny format changed.
The existing resident owner and checkpoint transaction remain authoritative.

The [EVE University damage guide](https://wiki.eveuniversity.org/NPC_damage_types) distinguishes faction damage profiles, and
[missile mechanics](https://wiki.eveuniversity.org/Missile_damage) describes size/speed application. Eligibility comes from the
build-3662168 catalog's declared effects, not a guessed minimum cycle or faction-wide damage cap. Inert inspection of the installed
`eve/client/script/environment/spaceObject/entityShip.pyj`, `DetermineLauncherTypeFromMissileID`, found the explicit
`effectMissileLaunchingForEntity` check before resolving a launcher. The inspected installed `code.ccp` SHA-256 is
`2dbc29987d01515f4f40c319f89f0276f05ac3d175d79776a03f1f8e2bab5c6a`; it differs from the original pinned archive hash retained in
historical records. No client code was executed. The local evejs snapshot also requires the effect in
`server/src/space/npc/npcEquipment.js`, `getNpcEntityMissileWeaponSource` (SHA-256
`b14a2917f109c1dc0edf3c221f902d2028fe4d5d9f566dc60402c2d8308f16db`; no Git metadata). No reference implementation code was copied.

**Automated validation.** The exact initial feature filter
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionNpcWeaponTests.EveryMissionHullRequiresItsDeclaredMissileEffectBeforeEnablingMissiles`
failed with all 19 incorrect hulls before correction and passed afterward. The exact
`FullyQualifiedName=Eden.Protocol.Tests.Agents.MissionNpcWeaponTests.SupportOnlySpiderDroneCannotFireAPlaceholderTurret`
filter independently reproduced the support drone's unintended turret before correction. Focused development then passed 25 cases covering
the catalog audit, actual mission turrets and missile-only ships, duplicate/early fire, checkpointed cooldowns, invalid saved
projectile expiry, ordinary launch/impact, loss handling and existing SQL-free resident missile checks. The synthetic missile
fixtures now explicitly declare attack effects 10/569 rather than depending on the production bug.

The first broader run was interrupted after the two `resident: False` cases of
`NpcCombatTests.SessionSendsTheFatalMessageAndCapsuleBallBeforeChangingShipId` failed with
`Abyssal runs require the resident world`; it is not a passing validation run. Running that exact method on unchanged
main **82753a2c** reproduced the same failure (**3 passed, 1 failed**, 20.52 seconds including test startup).
The changed branch's two `resident: True` cases passed separately in 16.81 seconds. The final combined selection excludes only
the obsolete offline cases using
`(FullyQualifiedName!~SessionSendsTheFatalMessageAndCapsuleBallBeforeChangingShipId|DisplayName~resident: True)`.
No offline gameplay fallback was added, and those old test cases remain unchanged.

The subsequent combined run was stopped without claiming a result when the support-drone audit required the direct-weapon
correction. A development build briefly overlapped that test host and reported MSB3026 output-file retries; after stopping the
host, focused validation completed. Final checks use serial builds and tests.

Tool/solution restore passed, and the final solution build completed in **1.20 seconds** with zero warnings/errors.
The final selection passed **315/315 cases** in **231.25 seconds** wall time. It ORed
`FullyQualifiedName~Eden.Protocol.Tests.Combat.<class>` for `NpcCombatTests`, `NpcMissileTests`, `NpcEncounterTests`,
`NpcPopulationTests`, `NpcCatalogSharingTests`, `NpcGuardTests`, `NpcPursuitTests`, `NpcOrbitTests`, `NpcEwarTests`,
`NpcAggressionTests`, `NpcCapacitorTests`, `NpcRepairTests` and `PlayerEwarNpcTests`, plus
`FullyQualifiedName~Eden.Protocol.Tests.Agents.<selector>` for `MissionNpcWeaponTests`, `MissionEncounterTests`,
`MissionLayoutTests` and `MissionContentTests.EveryNewCombatVariant`, then ANDed the exclusion clause above.
The two obsolete offline session cases are the only excluded cases from those selectors. The full .NET suite was not requested
or run. Both Python policy suites passed (**8** catalog-setup cases in 0.987 seconds and **9** formatting-policy cases in
0.018 seconds). `tools/Format.ps1 -Check` passed, including **2,295** CSharpier files and line-width verification.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Revisit an affected mission after updating the server and compare incoming turret/missile messages.

These records preserve milestone evidence and historical observations. Dates, schema versions, test results and live acceptance apply to the recorded change; they do not establish acceptance of later changes.

## Multiplied bounty SP — November 15, 2026

NPC kill SP now uses the multiplied gross bounty in cents, before corporation tax or fleet sharing:
`floor(multiplied bounty ISK × base SP percent × kill-SP multiplier / 100)`. Bounty multiplication and cents rounding
happen once, before whole-SP rounding. At the default 0.25% base rate, 10× bounty and 20× kill SP, a 1,000,000 ISK
base bounty pays 10,000,000 ISK gross and
grants 500,000 SP. Zero bounty or zero kill-SP multipliers grant no points. Reduced bounty rates reduce points too.
This supersedes the original-bounty SP policy in earlier world-configuration records.

Credits remain silent and belong to the final-blow pilot. Existing destruction, wallet, tax, wreck and SP settlement stays
atomic, and repeated fatal commands cannot replay the reward. Resident checkpoints retain the scaled SP balance.
There is no retroactive adjustment to previous kills and no client package or save-schema change.

`ProgressionPolicy` now persists `KillSkillPointPercent` (0–100%, default 0.25%) and `MiningIskPerSkillPoint`
(0.01–1,000,000,000, default 400). Mining uses `floor(delivered reference ISK × mining-SP multiplier / reference ISK per SP)`.
Omitted fields in existing format-version-1 documents receive the original defaults. Server validation, revision import,
export and restore, the administration form and revision comparisons include both fields. Invalid rates cannot be staged.
The existing resident checkpoint saves rewards and active configuration; no SQLite gameplay fallback is introduced.

The Progression panel now groups combat and mining controls with base-rate resets, SP presets (Off, 1×, 10×, 20×, 100×),
editable sample values, active-versus-draft SP readouts, effective conversions and combined multipliers. Mining previews
select ore, ice or gas and describe hold/deposit limits. Links open the related bounty/yield controls without losing edits.
Previews call typed Gameplay reward rules; calculator inputs are not persisted. Settings still activate on restart.

The [UniWiki ratting reference](https://wiki.eveuniversity.org/Ratting#Bounties) distinguishes catalog bounties, payout
modifiers and fleet sharing. SP conversion and these world multipliers are explicit Eden policy. The local EveJS
261108.1 bounty/skills source search found no corresponding bounty-to-SP policy; no reference code was imported.
No Blue, transport or Destiny behavior changes.

**Automated validation:** Tool restore, solution restore and solution build passed (zero warnings/errors, 4.74-second build).
The final affected filter passed **562 tests, zero failures/skips, in 3 minutes 14 seconds**; both Python policy suites
passed (8 catalog and 9 formatting cases), as did format/width verification. That validation sequence took 223.17 seconds.
The exact combined filter and results are saved under `artifacts/feature-tests/results/progression-rates-final/`.
It covers WorldTuningTests, WorldConfigurationTests, NpcSkillPointRewardTests, MiningSkillPointRewardTests,
CorporationWalletTests, FreeSkillPointTests, SkillPointRewardTests, FreeSkillPointServiceTests, PilotCombatTests,
MissileCombatTests, CombatDroneTests, Hosting, WorldSettingsPageTests, AdministrationComponentTests, AdministrationTests
and the exact on-grid fleet bounty-sharing case. The opt-in Firefox/Chromium browser test was excluded; no full .NET
regression was requested or run. Server-side rendering and Blazor event dispatch are covered; visual browser layout is unverified.

The initial exact resident checkpoint regression
`FullyQualifiedName=Eden.Protocol.Tests.Persistence.WorldTuningTests.FatalShotsScaleIskAndMultipliedBountySpOnceAndSurviveReopen`
passed four cases (8.89-second build, 8.05-second test invocation).
After adding the configurable bases and controls, the exact interaction regression
`FullyQualifiedName=Eden.Protocol.Tests.Administration.AdministrationTests.ProgressionBaseRatesAndPresetsUpdatePreviewsValidateAndSaveForRestart`
passed (8.66-second build, 6.22-second test invocation). A focused follow-up passed 29 cases in 11.64 seconds with a
1.15-second build, covering custom combat/mining rates, resident reopen, rejection, legacy defaults, form rendering and API export.
The first wider run stopped at a stale assertion for the fixed 400 ISK description. Updating it to assert the new base
controls and active readout passed the exact page case (6.49-second build, 7.47-second test invocation), before the final
562-case run. Final review added a bounded display fallback for valid tiny multipliers whose inverse exceeds decimal range,
and preserved fractional-rate precision. The final UI-only follow-up passed **14 cases** (5.09-second build, 6.34-second tests):

```text
FullyQualifiedName~Eden.Protocol.Tests.Administration.WorldSettingsPageTests|FullyQualifiedName=Eden.Protocol.Tests.Administration.AdministrationTests.ProgressionBaseRatesAndPresetsUpdatePreviewsValidateAndSaveForRestart|FullyQualifiedName=Eden.Protocol.Tests.Administration.AdministrationTests.WorldSettingsPageRendersAllActivityTabsAndTheSharedRestartSaveBar
```

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** After deployment, inspect the Progression panel at a narrow browser width.

## Resident NPC spawn-slot replacement

On November 13, 2026, a server log showed SQLite rejecting a duplicate `WorldNpc(EncounterId, SpawnSlot)` during the
resident flush at Crimewatch disconnect. Resident validation sees the final population, while SQLite checks its partial
unique index as each row is written. A projection could write a replacement before the previous occupant's retirement,
destruction or deletion, even when the resident population had exactly one active occupant.

NPC projection now applies deletions and writes rows outside the active-slot index before writing active occupants.
The order applies across all batches inside the existing transaction, including detached checkpoints and the flush
before a SQL transaction. Retirement and destruction retain the previous NPC and its dependent records.
The fix uses the existing save schema.

**Automated validation.** Both cases of
`FullyQualifiedName=Eden.Protocol.Tests.Persistence.DetachedCheckpointTests.NpcSlotReplacementsSurviveCheckpointAndDisconnect`
reproduced SQLite error 19 on the original projection. The regression covers retirement, destruction and deletion
within and across 128-row batches, detached snapshot projection, the Crimewatch disconnect transaction and reopening
the durable checkpoint. The final cases also check that the retired NPC's capacitor row survives.

The focused filter was `FullyQualifiedName~DetachedCheckpointTests|FullyQualifiedName~ResidentEconomyTests|
FullyQualifiedName~CrimewatchTests|FullyQualifiedName~ConcordTests|FullyQualifiedName~NpcEncounterTests|
FullyQualifiedName~NpcGuardTests|FullyQualifiedName~NpcConvoyTests|FullyQualifiedName~NpcMiningTests|
FullyQualifiedName~RegionalNpcTests`, joined without whitespace. All 229 cases passed in 125.85 seconds.
Pinned tool and solution restores passed, the solution build passed in 6.33 seconds with zero warnings or errors,
and the Python catalog and formatting policy suites passed 8 and 9 cases. Formatting verification and
`git diff --check` passed. Validation used fixture worlds.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Advanced weapons, November 12, 2026

Disintegrators use strict optimal range and standard turret hit resolution. The first paid cycle uses base damage. Each
uninterrupted paid cycle on the same target with the same charge raises the multiplier to the catalog cap. Restarting the
activation or changing ammunition resets the multiplier. The catalog has 21 profiles, including three capital weapons.

Vorton Projectors use missile-style damage application for the locked target and each selected secondary. Secondaries are
chosen around the primary target within the fitted arc range. The primary counts toward the catalog target limit. Eden
checks safety for secondary pilot ships and drone owners before applying damage. Each activation consumes one condenser.
All 15 projector profiles, both families of passive damage upgrades and their matching charges use the fitted dogma graph.
Vorton primary targets use Eden's ship and NPC targeting paths. Secondaries also include drones. Structures remain outside
the arc target set.

Breacher launchers accept size-matched pods and use single activations. A pod travels as a projectile, then attaches to an
eligible target. Attached pods share a per-target one-second damage cadence. Only the strongest application contributes to
each tick, and its capped damage bypasses the target's ordinary resistances. Breach Control costs capacitor, expends the
module's condition on use and reduces Breacher damage by 90% during its paid 120-second interval. The server applies and
reports damage through the combat paths. The native HUD shows pending and applying pods.

Five rapid torpedo launchers and 22 high-angle turret variants reuse the missile and turret paths with catalog hardpoint,
ammunition and hull restrictions. These profiles and the three capital disintegrators depend on capital hull admission.

Build 3662168 catalog rows identify the ammunition, fitting restrictions, weapon effects and attributes. Inert inspection of
the available `code.ccp` found `triglavianBeam.pyj` consuming `mulitplierBonusPerCycle` and `multiplierBonusMax`,
`turrets.pyj` reading `graphicInfo['targets']` for `ChainWeaponEffect`, and `breacherPodDamageControl.pyj` marking its
module damaged after applying the timed buff. The archive SHA-256 is
`051a2f027309aa9e806273200c9f5e969cad8675f49ef97313ff57a6b4549bb9`, which differs from the archived baseline.
The Vorton size-specific graphics follow EveJS 261108.1. Its advanced weapon runtime provided a behavior reference.
The pinned Breacher projection skill uses a 10% distance bonus per level.

References include [EVE University Turrets](https://wiki.eveuniversity.org/Turrets),
[Vorton Projectors](https://wiki.eveuniversity.org/Vorton_Projectors), [Breacher Pods](https://wiki.eveuniversity.org/Breacher_Pods)
and [Carbon Destiny GetSurfaceDist](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Thunkers.cpp#L1798).

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Observe the disintegrator spool and Vorton arc graphics from a second client. Check the
Breacher impact and Breach Control HUD presentation on the defending client.

### High-angle turret coverage

The pinned build 3662168 fixtures and the admissions from `18891ea0` distinguish unrestricted turrets from
the high-angle profiles. The energy, hybrid and projectile tests verify each restricted type ID and the
Dreadnought and Lancer Dreadnought group restrictions. The four Lux energy weapons remain unavailable.

| Turret family | Unrestricted | High-angle | Ammunition profiles |
| --- | ---: | ---: | ---: |
| Energy | 204 | 8 | 200 |
| Hybrid | 216 | 7 | 224 |
| Projectile | 160 | 7 | 144 |

**Automated validation.** The three updated tier methods passed their exact filters. The energy, hybrid,
projectile and advanced weapon classes passed 120 cases.

### Breacher application status

Build 3662168 `michelle.OnDotVictimUpdated` passes the target ID and a Python set of
`dotWeapons.common.dotAppInfo.DotApplicationInfo` instances to `IncomingDotTracker`. The records carry the attacker,
launcher, target, expiration, damage cap, normalized hitpoint ratio, and activity value. The pinned
`dotWeapons/common/dotConst.pyj` gives pending applications value 1 and the current winner value 2.

Eden projects committed attachments into the attacker's and victim's Destiny updates. Prime and later frames show
the same paid application, switch the status when the winning pod changes, and clear the entry when it expires.
The status reuses the missile owner and its per-system resident snapshot. The staged original client archive
SHA-256 is `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. EVE.js 261108.1
`breacherPods.js` (SHA-256 prefix `1ADC5B076D2B`) corroborates persistent impact and expiration ordering.
[CCP Revenant expansion notes](https://www.eveonline.com/ja/news/view/revenant-expansion-notes)

## Smartbombs, November 12, 2026

All 125 published static group-72 modules fit high slots without consuming hardpoints. Each paid pulse uses the fitted range,
damage, capacitor cost and duration. It applies damage immediately without a lock or tracking roll. Energy Pulse Weapons
effect **590** reduces duration by 5% per level. Native overload effect **3002** further reduces duration by 15% and registers
the paid high-rack interval. Repeats check the current fit, safety, capacitor and contacts. Manual deactivation finishes the paid
interval. Warp, ship loss, cloak and session transitions stop repetition. The saved cooldown prevents an extra pulse on reconnect.

The pulse measures distance between ball surfaces and uses the existing damage and destruction paths for pilot ships and NPCs.
Deployed drones, including the activating pilot's drones, take damage and can be destroyed. A pulse intercepts each in-flight
projectile whose catalog HP it exceeds. Weaker pulses leave that projectile intact. Eden already represents bank members as
individual projectiles. Wrecks and static scenery receive no damage. In high security red safety is required, and the existing
Crimewatch and CONCORD paths handle unlawful hits. Each paid pulse starts a weapons timer, including in an empty grid.
Stations, stargates and acceleration gates block activation within the greater of 5,000 m or module range. The exact server-side
geometry is an Eden policy based on the reference and existing surface-distance rules.

The catalog declares effect **38**, `empWave`, as untargeted, offensive, repeatable and not warp-safe. Inert inspection of the
available client archive found `godma.Activate` forwarding module, effect, target and repeat, and `EMPWave.pyj` loading attribute
**99** for its effect radius. The inspected archive has SHA-256
`051a2f027309aa9e806273200c9f5e969cad8675f49ef97313ff57a6b4549bb9`, which differs from the archived pinned baseline.
The build-3662168 catalog independently establishes the effect name, graphic, range, duration and capacitor bindings.
Eden uses the existing timed `OnSpecialFX` and `OnGodmaShipEffect` adapters with a None target. References include
[EVE University Smartbombs](https://wiki.eveuniversity.org/Smartbombs),
[CCP Weapons and Logoff Timers](https://support.eveonline.com/hc/en-us/articles/203208932-Weapon-and-Logoff-Timers),
[CCP Weapon Grouping](https://www.eveonline.com/news/view/weapon-grouping), and
[Carbon Destiny GetSurfaceDist at 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Thunkers.cpp#L1798).

**Automated validation.** Solution build passed in 30 seconds. The focused xUnit run covered `SmartbombTests`,
`ConcordTests`, `MissileCombatTests`, `MissileHeatTests`, `OverloadControlTests` and `ShipContentCoverageTests`.
All 105 cases passed in 57 seconds. The existing in-process xUnit runner replaced VSTest after testhost could not connect.
Both Python policy suites, CSharpier and the line-width check passed. The Roslyn style check could not connect to its
build host. Restore used cached packages with NuGet audit disabled for that invocation because the feed was unreachable.
The offline production export matched the committed coverage entries.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Observe a smartbomb pulse from a second client and check the fitted module's HUD cycle.

## CONCORD overview color during attacks — November 9, 2026

The maintainer reported that CONCORD police turned red in the overview while attacking. CONCORD now sends the explicit blue standing thresholds in both initial snapshots and incremental NPC additions, overriding hostile catalog defaults. Those thresholds alone are insufficient: pinned build **3662168** `spacecomponents/client/components/entitystandings.pyj` `_get_icon_color_and_hint_from_entity_standing_response` unconditionally replaces a friendly color with `ICON_COLOR_BAD` when `threatAttackingMe` is true.

The signed login adapter now adds a narrow exception for native **groupConcordDrone 301**. Both response types, Captain **3885** and Commander **11125**, return the client's existing friendly color, sort order and hint even while attacking. Every other NPC delegates to the original native function. Target locks, damage, EWAR, threat state and targeting/attack indicators remain intact. The adapter is idempotent and shares the signed login expression with portraits; the challenge result remains an empty dictionary. No installed client archive or saved world is modified. Restart the server and fully close/reopen the client to receive the new signed adapter.

Sources: inert inspection of stock `code.ccp` SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**, including the entity-standing helper, `bracketVarious.GetIconColor`, `spaceObjectIcon.UpdateSpaceObjectIconColor` and `inSpaceBracket._ShouldUpdateIconColor`; the [EVE University overview reference](https://wiki.eveuniversity.org/Overview_settings). Consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp); existing native slim fields, marshal-string challenge and RSA signature remain unchanged.

**Automated validation:** The integrated solution build passed with zero warnings/errors in **6.73 seconds**. The final focused selection passed **96/96 cases, zero skips, in 16 seconds**, including both pinned Python 2 adapter checks. It covers the signed login signature/result, preserved portraits, CONCORD idle/attacking colors across standings, both response types in snapshots/additions, existing empire guard presentation, encounter wire models, CONCORD response and hosting boundaries. The exact development filter was `FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.ConcordOverviewTests.ConcordStaysBlueDuringNativeAttackingOverrideWithoutChangingOtherNpcColors`. Its headless pinned-Python-2 test passed in 201 ms after reproducing the original red result with the stock scalar color function. It checks both CONCORD types across the standing range, idle/attacking states, unchanged other-NPC colors and retained threat state, duplicate installation and the combined portrait/login adapter. The initial harness imported Python 3's `types` module into the embedded Python 2 runtime; it now constructs the inert scalar function without that import. Final review tightened the packet fixture to assert native CONCORD group/ownership IDs; its four snapshot/addition cases passed again in **4 seconds**, with unchanged production code. Both Python policy suites passed (**8 tests in 0.571 seconds**, **9 in 0.016 seconds**), as did formatting/140-character verification across 1,390 files and `git diff --check`.

The final filter was `FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.ConcordOverviewTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.CharacterPortraitTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotLoginTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.TypedFlightTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.ConcordTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcEncounterTests|FullyQualifiedName=Eden.Protocol.Tests.Combat.NpcGuardTests.AllEmpirePatrolHullsSendFriendlyThresholdsInSnapshotsAndAdditions|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, with `EDEN_TEST_CLIENT_ROOT` pointing at the pinned source client. No full .NET regression run was requested or performed.

**Live acceptance:** Not performed; agent client testing is disabled. The maintainer's red-icon report establishes the original symptom; the corrected native rendering remains unverified.

**Optional maintainer checks:** After restarting the server and reopening the client, inspect CONCORD during a criminal response; its icon should remain blue with attack warnings still visible.

## CONCORD criminal response — November 9, 2026

The [squad reuse and pulling update](#concord-squad-reuse-and-pulling) extends the first-response implementation recorded here.

High-security criminal aggression now dispatches a saved CONCORD response instead of the earlier blanket rejection. Supported player turret, missile, drone, tackle, electronic-warfare and capacitor-warfare offenses share the existing safety checks and criminal timer. Criminal remote assistance and entering space with an existing criminal timer use the same response owner. Alpha high-security safety remains full; lawful retaliation and low/null-security behavior retain their existing rules. Security-status penalties, sentry guns, faction-police pursuit and additional asset/structure crime categories are separate work.

Each offending ship receives one saved response deadline in `WorldConcordResponse` (world schema 126). Repeat offenses cannot move that deadline. A first-response squad contains two catalog CONCORD Police Captains **3885** and one Police Commander **11125**, owned by CONCORD **1000125**, faction **500006**. The Captain's pinned special effects are `targetDroneBandwidthMultiplier` **3661**, `concordTargetJam` **3710**, `concordWarpScramble` **3713**, `concordModifyTargetSpeed` **3714**, and neutralization **6691**. Existing NPC weapon/EWAR contacts carry the response. Its special jam blocks all targets and reduces drone bandwidth to zero; neutralization, web strength and disruption strength use catalog attributes.

Eden uses the [UniWiki fresh-response estimates](https://wiki.eveuniversity.org/CONCORD#Response_times) as deterministic first-action deadlines based on displayed security. The estimates already include locking. The Commander imposes terminal ship destruction **15 seconds after response arrival** if the Captains have yet to destroy the ship. Responders initially used only fresh arrivals at the offender's position and retired after settlement. The [squad reuse update](#concord-squad-reuse-and-pulling) records the current timing and disposition. Enforcement responders cannot be killed or farmed for rewards.

The loss transaction creates the normal wreck, inventory manifest, capsule and combat history, but pays no insurance and voids any paid policy, following [CCP insurance rules](https://support.eveonline.com/hc/en-us/articles/212726885-Insurance). The pending response completes atomically with any earlier ship loss. Capsules are exempt from CONCORD and may warp with a criminal timer; the weapons timer still independently restricts docking, jumping and ship changes. A pending ship response also blocks travel after flag expiry. Reconnects preserve responder ownership; restarts restore Captain aggression without moving either deadline. Offline maintenance settles disconnected offenders, including overdue responses whose original criminal timer has expired. Paid missile impacts do not recheck a later safety setting or criminalize a replacement capsule.

Quiet and pending resident monitoring cache both absent results and exact deadlines against their saved row dependencies. Ordinary position updates do not invalidate this view; docking/system membership, active ship, flags and response changes do. Offline candidate monitoring is likewise cached. Destruction remains an atomic SQL boundary under the existing world owner.

Sources: pinned build **3662168** catalog type/dogma records; inert inspection of `crimewatch/const.pyj` and `eve/client/script/ui/services/crimewatchSvc.pyj` in stock `code.ccp`, SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**; [CCP criminal timer](https://support.eveonline.com/hc/en-us/articles/203268591-Criminal-Timer); [CONCORD gameplay reference](https://wiki.eveuniversity.org/CONCORD). Consulted [Carbon Destiny Thunkers.cpp at 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp), specifically existing ball insertion, following and entity warp-in entry points. Eden reuses its established NPC scene, damage, EWAR and ship-loss adapters without a new wire format. No client code was executed.

**Automated validation:** The final affected filter passed **766 cases, zero failures, zero skips, in 6 minutes 15 seconds**, including **27 dedicated CONCORD cases**, hosting/dependency checks, safety, turret/missile/drone combat, EWAR, remote support, tackle, insurance and resident monitoring. The exact development filter was `FullyQualifiedName=Eden.Protocol.Tests.Combat.ConcordTests.CriminalAttackSpawnsNativeSquadAndDestroysOnlyTheOffenderOnceWithoutInsurance`; its disk/resident cases passed before widening coverage. Reopen/restart tests cover both pre-arrival and spawned responses after flag expiry; other cases cover offline host maintenance, duplicate/competing callbacks, failed dispatch/loss rollback, exact boundaries, capsule travel, insurance voiding and native damage/capsule notifications. Warm quiet/pending monitoring asserts zero SQL commands, connections and fitting calculations.

Earlier development runs corrected fixture catalog lifetime and responder encounter-slot identity issues. A wider intermediate run was stopped after **459 passes and two failures** (176.65 seconds): ordinary empire guard profiles carrying incomplete CONCORD-named effects, and a resident drone system-transition failure. The special effect handling now belongs specifically to the response Captain. The drone failure independently reproduced on the existing main checkout (five passes, one failure); system-ID writes now invalidate membership and the affected resident ship location, while ordinary coordinate updates remain distinct. Targeted corrections passed before the final 766-case run. Criminal drone repeats also use the transaction that saves their response deadline when earlier legal rights expire. Pinned tool restore and solution restore passed; the final solution build passed in **5.07 seconds**, with zero warnings/errors. Both Python policy suites passed (**8 tests in 1.060 seconds**, **9 in 0.020 seconds**). `tools/Format.ps1 -Check` passed all 1,378 files and the 140-character width check; `git diff --check` passed.

The final affected filter is reproduced below; the full .NET suite was not run.

```powershell
$affected = @(
  'Combat.ConcordTests', 'Combat.CrimewatchTests', 'Combat.PilotTurretTests', 'Combat.PilotMissileTests',
  'Combat.PilotDroneTests', 'Combat.CapsuleCombatTests', 'Combat.NpcCombatTests', 'Combat.PilotCombatTests',
  'Combat.NpcEwar', 'Combat.NpcGuardTests', 'Combat.RemoteAssistance', 'Combat.RemoteRepair', 'Combat.PlayerEwar',
  'Combat.CapacitorWarfare', 'Propulsion.TackleTests', 'Persistence.InsuranceTests', 'Persistence.ResidentReadTests',
  'Combat.ResidentCombatMonitoringTests', 'Combat.ResidentDroneTests', 'Hosting'
)
$filter = ($affected | ForEach-Object { 'FullyQualifiedName~Eden.Protocol.Tests.' + $_ }) -join '|'
dotnet test tests/Eden.Protocol.Tests/Eden.Protocol.Tests.csproj --no-build --artifacts-path artifacts/feature-tests --filter $filter
```

**Live acceptance:** Not performed; agent client testing is disabled. Native rendering, input and response timing remain unverified.

**Optional maintainer checks:** With an Omega test attacker and disabled safety, check response presentation and timing in high security; confirm the capsule transition and lack of insurance payment.

## Contents

- [Staff reimbursement of retired-character bounty pools](#staff-reimbursement-of-retired-character-bounty-pools)

- [Bulk target unlock](#bulk-target-unlock)

- [Silent bounty SP rewards, November 9, 2026](#silent-bounty-sp-rewards-november-9-2026)

- [NPC bounty skill point rewards, November 9, 2026](#npc-bounty-skill-point-rewards-november-9-2026)

- [Capsule destruction and home-station respawn, November 7, 2026](#capsule-destruction-and-home-station-respawn-november-7-2026)
- [In-space ship and capsule self-destruct](#in-space-ship-and-capsule-self-destruct)
- [Frigate Escape Bay recovery on ship loss](#frigate-escape-bay-recovery-on-ship-loss)
- [Offline missile contact reads, November 7, 2026](#offline-missile-contact-reads-november-7-2026)
- [Pilot missile combat and automatic retaliation (November 6, 2026)](#pilot-missile-combat-and-automatic-retaliation-november-6-2026)
- [Pilot turret combat and loss settlement (November 6, 2026)](#pilot-turret-combat-and-loss-settlement-november-6-2026)
- [Enforced safety and persistent aggression (November 6, 2026)](#enforced-safety-and-persistent-aggression-november-6-2026)
- [High-security NPC mining operations (November 6, 2026)](#high-security-npc-mining-operations-november-6-2026)
- [Mining fleet warp, response and name corrections (November 6, 2026)](#mining-fleet-warp-response-and-name-corrections-november-6-2026)
- [NPC jamming, scan cancellation and bracket cleanup (November 6, 2026)](#npc-jamming-scan-cancellation-and-bracket-cleanup-november-6-2026)
- [Passive high-security station convoys (November 6, 2026)](#passive-high-security-station-convoys-november-6-2026)
- [Empire patrol bracket colors (November 6, 2026)](#empire-patrol-bracket-colors-november-6-2026)
- [Catalog-driven NPC electronic warfare (November 5, 2026)](#catalog-driven-npc-electronic-warfare-november-5-2026)
- [Catalog-driven NPC self-repair (November 5, 2026)](#catalog-driven-npc-self-repair-november-5-2026)
- [Development NPCs excluded from regional belts](#development-npcs-excluded-from-regional-belts)
- [Local empire guard populations](#local-empire-guard-populations)
- [Regional belt pirate populations](#regional-belt-pirate-populations)
- [NPC missile combat](#npc-missile-combat)
- [NPC population foundation](#npc-population-foundation)
- [Persistent security status from pirate kills](#persistent-security-status-from-pirate-kills)
- [Native target locking, November 2, 2026](#native-target-locking-november-2-2026)
- [Combat calculation groundwork, November 2, 2026](#combat-calculation-groundwork-november-2-2026)
- [Saved ship health, November 2, 2026](#saved-ship-health-november-2-2026)
- [Persistent belt NPC contacts, November 2, 2026](#persistent-belt-npc-contacts-november-2-2026)
- [Civilian weapon firing, NPC destruction and bounties, November 2, 2026](#civilian-weapon-firing-npc-destruction-and-bounties-november-2-2026)
- [Rookie retaliation and capsule escape, November 2, 2026](#rookie-retaliation-and-capsule-escape-november-2-2026)
- [Native station repair, November 2, 2026](#native-station-repair-november-2-2026)
- [Rookie wrecks and native looting, November 2, 2026](#rookie-wrecks-and-native-looting-november-2-2026)
- [Player wrecks and surviving inventory, November 2, 2026](#player-wrecks-and-surviving-inventory-november-2-2026)
- [Retaliatory NPC pursuit and return, November 2, 2026](#retaliatory-npc-pursuit-and-return-november-2-2026)
- [Automatic belt NPC aggression](#automatic-belt-npc-aggression)
- [NPC combat orbiting](#npc-combat-orbiting)


## Capsule destruction and home-station respawn, November 7, 2026

Pilot turrets, missiles and light/medium combat drones now accept capsule targets through the same targeting, range, authoritative presence and Crimewatch boundaries as other pilot ships. Capsule recognition uses catalog group 29 for ordinary and variant capsules. Unprovoked lowsec capsule aggression requires disabled safety and records criminal rather than suspect aggression; existing lawful flag/outlaw/engagement rights still apply. Unsupported highsec criminal aggression remains blocked. NPCs continue to ignore capsules.

The shared `PilotLossSettlement` delegates ordinary hull loss to the existing capsule-escape/wreck/insurance path. Capsule
loss creates a fresh capsule docked at the saved home station, records the destroyed capsule and home transfer, and removes
the old capsule and active physical clone body in the same damage transaction. Destroyed implants appear in the victim and
attacker combat reports. The [Auroral implant](characters.md#auroral-capsule-and-clone-implant) transfers to the replacement
body and provides the golden capsule. Wallet, trained skills, stored ships and items, other installed clone bodies, jump-clone
cooldown and character-owned cerebral accelerators remain intact. Training advances with the saved old rate up to the impact
timestamp, then rebases the remaining queue after implant removal. There is no capsule insurance payment, NPC bounty, security
or standing reward, or ordinary ship wreck. Persistent recoverable corpse objects remain separate work.

Current and timed-offline pilots use that same settlement. A dead offline capsule's presence row is removed, so its docked replacement never appears as an in-space contact. Existing home-station fallback rules are reused without changing saved home settings or charging a transfer fee. If neither home nor fallback can resolve, or any loss/clone write fails, the full damage/payment/timer/body/history transaction rolls back. Concurrent callbacks settle one loss, one respawn and one set of participant reports. The existing schema-100 loss, clone, implant and training records suffice; no save migration is added.

The victim receives native incoming damage, the argument-free `OnPlayerPodDeath` notification, terminal old-pod removal and then the station/ship/system session delta. No replacement ego is added to the source ballpark. The retained flight session adopts the destination's static objects, clears old movement/travel/scene state and remains docked, including when home is in another system. Named inventory changes prime the removed and replacement capsules before the session delta; implant, character-attribute, training/brain and clone-cache updates follow the existing adapters. Tests assert emitted ordering and values; they do not establish native animation or input acceptance.

Sources rechecked: stock build **3662168** `evespacescene/playerdeath.pyj` subscribes to `OnPlayerPodDeath` with no event arguments, and its handler accesses the current space ego before the station transition. `inventorycommon/const.pyj` defines implant inventory flag **89**. Archive SHA-256: **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**. Existing session, damage and removal carriers retain the consulted Carbon Destiny **27ee40b38a563d29054b32f64c3ebc87fabaec1f** [Thunkers.cpp](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp) reference. No new Destiny serialization is introduced. Security-status penalties, sentries/CONCORD and expanded loot rights remain later combat milestones.

**Automated validation:** All **672 distinct affected cases** have passing results across the focused selections. The two implant/booster profile methods passed **211/211 in 43.81 seconds**. The remaining selection completed **460 passed / 1 failed of 461 in 162.45 seconds**; the existing resident NPC-loss restart case attempted startup while its world was running. After stopping the resident world and retaining the test clock across restart, its exact two-case rerun passed **2/2 in 5.22 seconds**. The initial broader run was interrupted after the same stale lifecycle pattern appeared in the implant/booster profile methods; those two methods received the same test-only correction before their successful 211-case run. Development also corrected synthetic capsule volume metadata and initial training-point expectations. Final tool/solution restores and build passed with **zero warnings/errors** (restore/build **1.80 seconds**, build **0.83 seconds**). Both Python policy suites passed (**8 catalog tests in 0.660 seconds**, **9 formatting-policy tests in 0.017 seconds**); formatting/140-character verification passed across **1,002 files in 15.81 seconds**. Documentation links and diff checks passed. Full .NET regression was not requested or run. Local TRX evidence is retained under ignored `artifacts/capsule-combat/verified`; native visuals and input remain unverified.

The separate profile filter was `FullyQualifiedName=Eden.Protocol.Tests.Persistence.BoosterTests.EveryPublishedLearningProfileConsumesOneUnitAndPersistsItsFixedLifetime|FullyQualifiedName=Eden.Protocol.Tests.Persistence.ImplantTests.PublishedProfilesConsumeOneItemApplyTheirAttributeAndSurviveRestart`. The remaining selection used `(FullyQualifiedName~Eden.Protocol.Tests.Combat.CapsuleCombatTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.PilotTurretTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.PilotMissileTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.PilotDroneTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.CrimewatchTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.CombatDroneTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.ResidentDroneTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.DroneRecoveryTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.DroneSynchronizationTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcCombatTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcMissileTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcAggressionTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.HomeStationTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.HomeStationServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.JumpCloneTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.JumpCloneServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ImplantTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.ImplantServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.BoosterTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.BoosterTimingTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.BoosterServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotTrainingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.DetachedCheckpointTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.LiveWorldTests)&FullyQualifiedName!=Eden.Protocol.Tests.Persistence.BoosterTests.EveryPublishedLearningProfileConsumesOneUnitAndPersistsItsFixedLifetime&FullyQualifiedName!=Eden.Protocol.Tests.Persistence.ImplantTests.PublishedProfilesConsumeOneItemApplyTheirAttributeAndSurviveRestart`. The corrected restart filter was `FullyQualifiedName=Eden.Protocol.Tests.Combat.NpcCombatTests.FatalDamageAtomicallyRecordsLossCreatesOneCapsuleAndRecoverableWreck`.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** With two pilots in a legal combat setting, inspect pod death, home-station loading and subsequent boarding/undock; compare implant and training displays before and after the loss.

## In-space ship and capsule self-destruct

The native `ship` moniker accepts `SelfDestruct(shipID)` and `AbortSelfDestruct(shipID)` for the current ship in space.
Both successful calls return Python None. The two-minute deadline is a FILETIME in the ship's `selfDestructTime` slim
field. It appears in the pilot's and observers' existing Destiny updates and snapshots. Abort replaces the slim without
the timer, and a duplicate start preserves the original deadline. The pilot receives the native localized start, abort,
warp cancellation, and completion messages. Eden uses the pinned `maxSelfDestruct` constant of 15,000 meters for
the distinct nearby observer messages.

Starting the countdown clears cloak and tether protection. Ordinary movement can continue, and an admitted warp or
leaving the scene cancels the timer. Safe Logoff reports the dedicated self-destruct condition. The countdown is tied
to the active flight and clears on disconnect. A request received before the deadline can abort the pending loss.
The cold private escalation lookup now enters the resident retry boundary before the warp command changes flight state.

Settlement uses the existing resident ship-loss transaction. A ship creates its ordinary wreck and eligible insurance.
The pilot receives the eligible [escape-bay frigate](#frigate-escape-bay-recovery-on-ship-loss) or an in-space capsule.
A destroyed capsule removes the active clone body and its implants and respawns at home.
Abyssal self-destruct settles the ship and capsule together and suppresses the wreck. A regular kill report credits
the highest recorded damage among recent player aggressors still in space in the same system. Eden records solo
self-destructs in the saved loss history. The terminal notification follows the committed loss and precedes the existing
ballpark and session transition.

Build **3662168** `menuFunctions.py` lines 548–576 (`a9c1c4c49984`) and `eveMoniker.py` lines 43–50 (`8176db461f99`)
identify the calls. `celestialCheckers.py` lines 1320–1329 and 1962–1963 (`790de9513e6a`) reads the countdown marker.
`michelle.py` lines 1484–1488 (`7c12610fce53`) replaces the old slim. `gameui.py` lines 349–358 and 462–463
(`fda542c00fd5`) handles observer messages and the terminal ship change. Pinned localization resources
`61f854588cc2` and `3dc0ccb96870` verify the owner and observer message payloads and the two-minute confirmation.
EVE.js **261108.1** `shipService.js` (`c34c3573c11c`) and `selfDestructRuntime.js` (`5f2328ad73e4`) corroborate
the replies and scene-bound countdown. [CCP Inferno 1.2 notes](https://www.eveonline.com/news/view/patch-notes-for-inferno-1.2) · [CCP Masterplan on solo losses](https://forums-archive.eveonline.com/message/1707289/) · [EVE University home station](https://wiki.eveuniversity.org/Home_Station#Self-destruction)

**Automated validation.** Eight exact cases passed in 21.56 seconds. The filter selected the four native
`ShipSelfDestructTests` methods, the three cases of `OnlyRecentAggressorsStillInSpaceReceiveTheFinalBlow`, and
`SelfDestructSettlesTheAbyssalHullAndCapsuleInOneCompletion`. The cases cover bound replies, the native slim and
messages, manual and warp cancellation, Safe Logoff, the exact deadline and old-hull request rejection, ordinary
wreck and capsule settlement, active implant loss, combat attribution, and Abyssal cleanup.

The affected filter passed 291 cases in 195.84 seconds with zero failures or skips. It covered self-destruct and
Safe Logoff, character logoff and pilot sessions, capsule, NPC, turret and missile combat, Abyssal solo,
environment and cooperative runs, DED and ghost sites, wrecks, insurance, tethering, and gate activity. The solution
built in 0.86 seconds without warnings or errors. Both Python policy suites (8 catalog and 9 formatting cases),
catalog runtime policy, .NET style, scoped CSharpier, line width, and documentation checks passed. The
repository-wide formatter flagged six ignored NuGet XML files under `.artifacts`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** With a nearby observer, start and abort the countdown. Complete it on an expendable
ship, then check the wreck and respawn from the replacement capsule.

## Frigate Escape Bay recovery on ship loss

An ordinary ship loss launches the eligible frigate already loaded in the Frigate Escape Bay. The frigate becomes
the active ship at the carrier's loss coordinates and keeps its item ID, fit, magazines, cargo and saved condition.
Eden settles the carrier's wreck and insurance in the same transaction. The escaped ship and all of its contents stay
out of the wreck and the loot rolls. A saved in-space logoff record follows the replacement hull.

The loss report shows the escaped frigate's hull under flag 179 and omits its contents. A public Vargur loss reports
one dropped unit of hull type 33468, singleton 0, with no child items. Eden sends those quantity and singleton values
and records the escape separately in the loss manifest. The entry grants no wreck loot or destruction credit.
[CCP ESI killmail 140257154](https://esi.evetech.net/killmails/140257154/bc1f45620437f1c8394779136e50d2719e2eddc1/)

An empty bay or an ineligible stored frigate leaves the pilot in the usual capsule. Eden preserves the mandatory
hull-and-capsule settlement in Abyssal Deadspace and the existing capsule outcome on a CONCORD final blow.
[CCP Abyssal Deadspace](https://support.eveonline.com/hc/en-us/articles/360000852629-Abyssal-Deadspace) ·
[Manual ejection and boarding](inventory.md#in-space-ejection-and-boarding)

Build **3662168** `inventorycommon/const.py:214` identifies flag 179, `dogma/const.py:1223` identifies capacity
attribute 3020, and `inventoryFlagsCommon.py:33–38` (`2fd020f1f895`) lists the eligible groups. The stock client adopts
the new ego through `gameui.py:622–631` (`fda542c00fd5`) on a `shipid` session change. Eden sends the new hull
and fitted modules before that change. `invCache.py:159–164` (`3ca1cebff577`) discards the old carrier's inventory.
`clientDogmaIM.py:30–39` (`25f6e68a3d86`) retains the existing dogma location, so Eden sends its established
`OnServerBrainUpdated` notification with the new hull's modifiers. `killReport.py:329–344` (`656b3ce13207`)
displays the two existing quantity fields. EVE.js **261108.1**
`specialShipHoldRegistry.js` (`70afe0938d67`) corroborates the storage rules. Its `shipDestruction.js` (`23aa50f04175`)
and `transitions.js` (`89ae36918b01`) use the regular capsule transition. [CCP launch notes](https://www.eveonline.com/news/view/loyalty-to-lowsec-coming-24-march) ·
[CCP escape bay design](https://forums.eveonline.com/t/frigate-escape-bay-feedback-thread/221753/2) ·
[EVE University battleships](https://wiki.eveuniversity.org/Battleship#Frigate_escape_bay)

**Automated validation.** The exact method filter passed 14 cases in 30.49 seconds after a 20.71-second feature build.
It selected `BattleshipLossActivatesTheFittedEscapeFrigateAndOnlyReportsItsHull`,
`BattleshipLossUsesACapsuleForAnEmptyBayOrConcord`, `FittedReplacementIsPublishedInTheFirstOwnerAndObserverAddBalls`,
and `CohortIncludesEveryMediumAndLargeCombatHullWithExplicitCapabilities`. It also selected the existing
`FatalDamageAtomicallyRecordsLossCreatesOneCapsuleAndRecoverableWreck`,
`FatalShotSettlesOneLossCapsuleWreckInsuranceAndBothHistoriesAcrossReopen`,
`NativeCountdownPublishesSlimDeadlineAndSettlesTheHullOnce`, `SelfDestructSettlesTheAbyssalHullAndCapsuleInOneCompletion`,
`ShipLossAwardsOnlyDestroyedValueAndPersistsNativeStatistics`, and `AutonomousMilitiaKillsKeepReportsAndStatsWithoutPayingLoyaltyPoints`.
The initial affected run found missing in-space capsule coordinates. The rerun verifies the fallback coordinate write
in both the new escape-bay cases and the existing death cases. The solution built in 0.84 seconds without warnings or errors.

The affected filter passed all 331 cases in 189.04 seconds with zero failures or skips. It combined
`FullyQualifiedName~Eden.Protocol.Tests.<namespace>.<suffix>` selections.

- `Persistence` included `ShipStorageTests`, `ShipContentCoverageTests` and `PilotBrainTests`.
- `Flight` included `FlightBoundaryTests` and `CapitalTravelTests.SharedMaintenanceBayGuestHullSettlesWithHostLoss`.
- `Combat` included `NpcCombatTests`, `NpcMissileTests`, `NpcAggressionTests`, `PilotTurretTests`, `PilotMissileTests`,
  `CapsuleCombatTests`, `CrimewatchTests`, `InsuranceLossTests` and `ShipSelfDestructSettlementTests`.
- `PilotSessions` included `ShipSelfDestructTests`, `CharacterInteractionHistoryTests`, `CharacterLogoffTests` and `SafeLogoffTests`.
- `Exploration` included `AbyssalTests`, `AbyssalCooperativeTests` and `AbyssalEnvironmentTests`.
- `FactionWarfare` included `MilitiaProgressionTests`.

Both Python policy suites passed (8 catalog and 9 formatting cases), along with catalog runtime policy, .NET style,
scoped CSharpier, line width and documentation checks. Fresh exports verified the role change on 35 Tech I entries
and 46 consolidated entries. The checked-in snapshots received these role changes. Repository-wide CSharpier reported
six pre-existing ignored NuGet XML files under `.artifacts`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Load a fitted frigate, lose the carrier in ordinary space, and inspect the new ego,
its fit, the wreck and the carrier's loss report.

## Offline missile contact reads, November 7, 2026

A missile-impact transaction previously called the general presence fallback for a logged-off victim. That fallback rebuilt a pilot snapshot in a second write transaction, which locked against the missile transaction. The previous verified build reproduces the same failure.

`IPilotCombatPresence.FindOnline` supplies the existing in-memory contact without an offline database fallback. Missile operations prefer that live contact and otherwise use the active pilot, position and unexpired logoff row already read in their own world transaction. They recheck the same ship/system identity and preserve zero offline velocity. Automatic retaliation loads/validates candidates before contact lookup. No observer packet or damage/timer formula changes. The general `Find` operation retains its existing live/offline observer behavior.

**Automated validation:** `PilotMissileTests.OfflineVictimRemainsHittableAndItsPvpDeadlineExtendsAtImpact` failed with the lock in the previous build and passes with the correction. It also verifies the distinction between live-only and general presence. `AutomaticMissilesChooseOnlyAnActualPilotAggressorAndRejectExpiredHostility` now covers both online and offline aggressors. Wider validation is recorded with the [combat catalog milestone](catalog.md#combat-and-simulation-catalog-adoption-november-7-2026). The full .NET suite was not run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None for this transaction/read correction.

## Pilot missile combat and automatic retaliation (November 6, 2026)

Supported missile launchers now admit locked pilot-owned ships. Each paid cycle uses the existing safety/legality checks, ammunition, cooldown, flight drive and warhead. Grouped launchers either pay every member or roll back every member. The weapons/PvP and applicable suspect/criminal timers begin at launch; changing safety later does not revoke a paid projectile. Criminal highsec launches remain rejected pending CONCORD. Capsules are excluded by their catalog group.

Missiles follow authoritative pilot motion and use the target's current fitted signature, speed and defenses at impact. Pilot-target launches retain their exact FILETIME rather than rounding birth down to a second; moving interception therefore starts from the same instant as its source/target geometry. Existing Carbon flight integration, intercept steering, swept contact, explosion application and orphan behavior are reused. Warp, docking, system departure, expired offline presence or hull replacement remove the target; an orphan never reacquires it. Source departure, disconnect, loss or cancellation retain the existing outgoing-projectile cancellation policy. Competing observers share saved flight boundaries, and impact settlement rechecks source/target hull identity after earlier fatal steps.

Impact health, contributions, PvP deadline updates, capsule escape, wrecks, insurance and participant reports commit together with the projectile's terminal state and saved attacker report. Failed impact settlement rolls back the flight and loss while retaining the ammunition/cooldown already paid at launch. Capsuleer impacts pay no NPC bounty or pirate security reward. Offline victims remain hittable through their saved presence deadline; applied damage extends their PvP deadline. Startup expires flying projectiles without replay or refund and preserves completed impact reports for exactly-once delivery.

Automatic missiles choose the nearest eligible NPC or pilot aggressor without a target lock, using the existing center-distance and identity tie-break rules. Schema **92** adds indexed directional `WorldPilotHostility` records to the shared paid player-aggression operation, covering tackle, turrets and missile launches. Only a ship that actually aggressed this source is a pilot candidate; target locks, suspect flags and third-party attacks alone do not qualify it. Capsule, unavailable and safety-rejected candidates are filtered before selection. The acquisition memory lasts through the paid cycle plus the existing 15-minute PvP interval, and expired rows are pruned on subsequent aggression. This bounded interval is explicit Eden acquisition policy, not a recovered private server AI rule. Historical timers cannot reconstruct who initiated old fights, so migration adds no guessed hostility records.

Schema 92 also adds `WorldMissile.TargetKind`, preserving projectile identities, payloads, paid deadlines and the allocation sequence. Existing pilot-sourced missiles default to NPC targets; NPC-sourced missiles are classified as pilot targets. The idempotent upgrade handles current saves and older missile-schema rebuilds. The narrow `IPilotCombatPresence` gameplay interface supplies authoritative live/offline contacts without exposing protocol objects. Named incoming damage events now carry weapon-independent health/damage fields shared by turrets and missiles. Victim updates are consumed immediately after missile advancement, before repair or NPC work can run against a destroyed hull; existing before-flight damage messages and capsule transitions are retained.

Sources: [Carbon Destiny thunkers, revision 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp), `PyMissileFollow`, confirms the source/target/owner identity arguments. This milestone reuses the existing build-**3662168** missile ball/effect and `OnDamageMessage` adapters; their wire shapes are unchanged. Launch/effect admission, automatic acquisition range, flight and explosion inputs come from the pinned catalog fixture and existing catalog adapters. The [turret record](#pilot-turret-combat-and-loss-settlement-november-6-2026) retains the pinned incoming damage owner-tuple inspection and source archive hash.

Automated validation: pinned tool/solution restores passed; the isolated final solution build passed with **zero warnings/errors in 2.35 seconds**. The final affected selection passed **475/475 tests in 1 minute 43 seconds**, using four workers, including **26 pilot-missile cases**. Both Python policy suites passed (**3 catalog tests in 0.239 seconds**, **9 formatting-policy tests in 0.020 seconds**). Formatting/140-character verification passed across **839 files**; documentation links/anchors, UTF-8/newline/whitespace and diff checks passed. Development coverage passed the existing **102 missile/NPC/turret/aggression cases in 26 seconds**, then **23 pilot-missile cases in 19 seconds** after the moving-target timing correction. Early fixture assertions incorrectly expected a flight beyond its lifetime and a fleeing target to be intercepted; coverage now checks paid expiration, actual closing motion/application, and an escaping faster target separately. Full .NET regression was not requested or run. Build outputs and TRX evidence are isolated under ignored `artifacts/pilot-missiles`; the running server and normal save were untouched.

The final filter was `FullyQualifiedName~Missile|FullyQualifiedName~WeaponBankTests|FullyQualifiedName~CrimewatchTests|FullyQualifiedName~ShipSafetyTests|FullyQualifiedName~TackleTests|FullyQualifiedName~PilotTurretTests|FullyQualifiedName~PilotCombatTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~InsuranceLossTests|FullyQualifiedName~InteractionHistory|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~LiveWorldTests|FullyQualifiedName~LiveCombatObjectTests|FullyQualifiedName~ResidentReadTests|FullyQualifiedName~TargetingTests|FullyQualifiedName~TargetLockSessionTests|FullyQualifiedName~CharacterLogoffTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, using `dotnet test --no-build -p:ArtifactsPath=artifacts/pilot-missiles/build` and `xUnit.MaxParallelThreads=4`. Coverage includes native locked activation and victim messages/capsule transitions, every paid bank member, rejection and unchanged state, lowsec/highsec/nullsec safety, moving interception and explosion application, exact launch timing at three subsecond phases, orphan/expiry behavior, actual/expired automatic aggressors, offline presence, competing impacts, failure rollback, insurance/history settlement and schema/restart preservation.

Live acceptance: Not performed; agent client testing is disabled.

Optional maintainer checks: inspect a two-pilot grouped missile volley and incoming damage; warp the target away during flight; inspect a missile kill's capsule, wreck and both combat histories.

Drone pilot targets, capsule destruction/clone consequences, security penalties, sentries/CONCORD and expanded loot/assistance rights remain subsequent combat milestones.

## Pilot turret combat and loss settlement (November 6, 2026)

Supported civilian and ammunition-fed turrets can now attack another pilot's locked, nearby active ship. Grouped turrets share the existing ammunition, crystal wear, capacitor, cooldown, accuracy and damage calculations. The target's fitted defenses, signature and authoritative space velocity feed application. Each repeat rechecks availability, range and Crimewatch legality before spending resources. Full safety rejects unlawful empire attacks; lowsec aggression with partial/disabled safety flags the attacker, while flagged targets and limited engagements permit lawful retaliation. Nullsec attacks need no suspect/criminal flag. Criminal highsec activation remains blocked pending CONCORD. Misses still pay the cycle and aggression timers.

Damage and fatal settlement run in one world transaction, including every bank member, both pilots' aggression deadlines and contribution records. A failure after a member pays or during loss creation rolls everything back. Fatal hits use the same loss owner as NPC damage: destroy the hull, preserve dropped/destroyed inventory manifests, create the catalog wreck, settle eligible insurance once and place the victim in a capsule. The victim and participating capsuleers receive saved combat reports with character, hull and weapon identities. Capsuleer kills create no NPC bounty or pirate security reward. Wreck ownership remains with the victim under the existing owner-only access policy; ordinary theft/loot rights are still pending.

Schema **91** makes the historical loss row's NPC attacker nullable and adds `AttackerPilotId`. Existing NPC losses, manifests, capsule identities and wreck references survive the atomic table replacement. The migration verifies all foreign keys before clearing SQLite's deferred reference to the replaced table, and reopening is idempotent. Historical interaction backfill continues to interpret only NPC-era losses; current participant reports are retained. No assets, skills or currency grants are introduced.

Connected victims receive named incoming damage messages, health attributes, insurance updates and the existing capsule transition. Incoming player damage uses `(UE_OWNERID=2, characterID)` for `owner`, with the attacking ship as `source`/`attackerID`; grouped hits set `isBanked`. Pending loss transitions are consumed before movement checkpoints, RPC dispatch or disconnect cleanup, preventing a stale session from republishing its destroyed ship. Shared-space health updates reach observers; a destroyed contact is removed immediately. Offline victims retain the extended PvP deadline and switch their saved presence to the new capsule. Reconnecting reads the persisted active hull. No offline shots are simulated.

This is the turret portion of the combat roadmap. Capsule destruction and clone consequences, missile/drone pilot targets, security-status penalties, sentries/CONCORD, corporation/war/duel rights and expanded loot/assistance rights remain later milestones. Turret pilot combat uses the transactional path; warmed NPC turret combat retains the existing resident optimization.

Sources: inert build-**3662168** inspection of `eve/client/script/environment/godma.pyj`, `Godma.OnDamageMessage`, confirms the owner tuple, source lookup, quality and bank fields. `code.ccp` SHA-256 remains `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`; inspection output is under ignored `artifacts/pilot-turrets/client-damage.txt`. [Carbon Blue revision af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) was consulted; this milestone reuses its established tuple/native serialization and introduces no codec or Destiny format changes. [CCP weapon and logoff timer documentation](https://support.eveonline.com/hc/en-us/articles/203208932-Weapon-and-Logoff-Timers) was checked for offensive-cycle and offline re-attack timing. Weapon, resistance, insurance and wreck values use the existing pinned catalog adapters.

Automated validation: pinned tool and solution restores passed. The final isolated build passed with **zero warnings/errors in 15.91 seconds**. The broader affected selection passed **1,050/1,050 cases in 13 minutes 17 seconds**. Final review then tightened capsule exclusion to the catalog group, cleared target locks before the early loss transition and removed nested inbox/world locking; the rebuilt affected correction selection passed **86/86 in 24 seconds**, including **24 pilot-turret cases**. Across the two selections, **1,052 distinct cases passed**, using four workers. Both Python policy suites passed (**3 catalog tests in 0.225 seconds**, **9 formatting-policy tests in 0.017 seconds**), as did formatting/140-character verification across **836 files**, documentation link/anchor/UTF-8/whitespace checks and `git diff --check`. Development coverage had passed **22/22 cases in 13 seconds**; the migration correction plus existing migration selection passed **11/11 in 6 seconds**. Early runs exposed test-fixture setup/precision mistakes and the deferred-table migration issue described above; those were corrected before final validation. Full .NET regression was not requested or run. Evidence and isolated build outputs are under ignored `artifacts/pilot-turrets`; the running server and normal save were untouched.

The broader filter was `FullyQualifiedName~Eden.Protocol.Tests.Combat|FullyQualifiedName~Eden.Protocol.Tests.Ammunition|FullyQualifiedName~ShipSafetyTests|FullyQualifiedName~TackleTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~LiveWorldTests|FullyQualifiedName~ResidentReadTests|FullyQualifiedName~CharacterLogoffTests|FullyQualifiedName~TargetingTests|FullyQualifiedName~TargetLockSessionTests|FullyQualifiedName~InteractionHistory|FullyQualifiedName~StarterProductionTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~Insurance|FullyQualifiedName~Wreck`. The final correction filter was `FullyQualifiedName~PilotTurretTests|FullyQualifiedName~TargetLockSessionTests|FullyQualifiedName~TargetingTests|FullyQualifiedName~CharacterLogoffTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`. Both runs used `dotnet test --no-build`, with isolated build paths under `artifacts/pilot-turrets` and `xUnit.MaxParallelThreads=4`. The existing production/replacement scenario accounts for most of the broader run's elapsed time.

Live acceptance: Not performed; agent client testing is disabled.

Optional maintainer checks: use two pilots in nullsec to inspect a turret cycle and incoming damage; inspect a ship loss's wreck/capsule transition and both combat histories; compare a full-safety rejection and lawful retaliation in empire space.

## Enforced safety and persistent aggression (November 6, 2026)

Existing player tackle now checks typed aggression rules before spending capacitor or saving a cycle. Full safety blocks unlawful player aggression in empire space; partial permits suspect actions; disabled also permits lowsec capsule aggression with a criminal flag. Nullsec aggression needs no suspect/criminal flag. Flagged targets, outlaws and active limited engagements permit lawful retaliation. Alpha pilots have effective full safety in highsec. Criminal highsec activation is explicitly rejected even with disabled safety until CONCORD enforcement is implemented. This is a player-tackle foundation: turret, missile and drone damage still targets NPCs; corporation/war/duel rights, player damage/loss attribution, security penalties, CONCORD/sentries and loot/assistance rights remain future work.

World schema **90** saves weapons, PvP, NPC, suspect and criminal timer deadlines, bilateral limited engagements and offline ship-presence deadlines. Paid activity remains active through its cycle, followed by 60 seconds for weapons, 15 minutes for PvP and suspect/criminal flags, five minutes for NPC aggression and five minutes for engagements. The victim receives PvP aggression without an attacker weapons flag. Criminal precedence survives subsequent suspect actions. NPC guns, missiles, drones, tackle and applied electronic warfare record NPC aggression; resident gunfire updates its in-memory timer and projects it with the paid shot at checkpoint. Rejected actions leave capacitor, cooldowns, effects and timers unchanged.

Weapons timers prevent docking and gate jumps. Criminal timers prevent the admitted travel actions in highsec and gate entry into highsec. Ordinary lowsec/nullsec warp remains available subject to tackle. Typed rules also expose ship-change and safe-logoff checks. The later [safe logoff countdown](startup.md#safe-logoff-in-space) uses the same combat rules. Existing ship changes remain station-only.

Disconnect and character Log Off keep an in-space ship visible at its saved position for 60 seconds, five minutes with an NPC timer, or 15 minutes with a PvP timer. Outgoing effects stop; incoming player tackle remains and another paid hostile cycle extends the offline victim's saved deadline. Expired bodies disappear and reject further tackle. Reconnect removes the offline record without duplicating the ship or clearing aggression. Startup reconciles saved combat deadlines after a crash without renewing them on repeated restarts. This retained body is stationary; emergency warp and world-owned offline NPC combat remain future work. Downtime never replays damage.

`crimewatch.GetClientStates()` now returns `(timers, engagements, (criminals, suspects), safety)`. The timer tuple order is weapons, PvP, NPC, criminal/suspect, disapproval; each entry is `(state, expiry)`, using `None` while active/idle and absolute FILETIME during countdown. The engagement dictionary maps pilot IDs to `-1` while ongoing or to its expiry. Scoped monitoring sends `OnWeaponsTimerUpdate`, `OnPvpTimerUpdate`, `OnNpcTimerUpdate`, `OnCriminalTimerUpdate`, `OnSystemCriminalFlagUpdates` and the four engagement lifecycle events only on changes. `OnCrimewatchEngagementStopTimeout` takes just the other pilot ID. The client applies a successful safety selection itself, so the server does not duplicate its safety event.

Sources: inert inspection of build **3662168** `crimewatch/const.pyj` and `eve/client/script/ui/services/crimewatchSvc.pyj` in `code.ccp` (SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`) established timer values, state order, engagement sentinels and event arguments. [Carbon Blue revision af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) was consulted; the codec and Destiny formats are unchanged. Official references: [ship safety](https://support.eveonline.com/hc/en-us/articles/205268171-Ship-Safety-Setting), [weapon and logoff timers](https://support.eveonline.com/hc/en-us/articles/203208932-Weapon-and-Logoff-Timers), [suspect](https://support.eveonline.com/hc/en-us/articles/203268571-Suspect-Timer), [criminal](https://support.eveonline.com/hc/en-us/articles/203268591-Criminal-Timer), [limited engagements](https://support.eveonline.com/hc/en-us/articles/203268611-Duels-Limited-Engagements) and [CONCORD](https://support.eveonline.com/hc/en-us/articles/203208902-CONCORD).

Automated validation: pinned tool and solution restores passed; the isolated solution build passed with zero warnings/errors in **4.96 seconds**. The final affected selection passed **613/613 tests in 2 minutes 42 seconds**, using four workers. Both Python policy suites passed (**3 catalog tests in 0.216 seconds**, **9 formatting-policy tests in 0.015 seconds**). Final formatting/140-character verification and documentation links/anchors, encoding/whitespace and diff checks passed. The initial development selection passed 89/90 tests; its old immediate-logoff expectation was updated for timed presence. A subsequent 30-case run exposed three test-fixture/probe mistakes (absent initial energy rows and unintended SQL reads inside the resident measurement); corrected coverage passed 39/39 in 11 seconds before the final gate/expiry cases. Full .NET regression was not requested or run. Evidence and isolated build outputs are under ignored `artifacts/crimewatch`; the running server and normal save were untouched.

The final filter was `FullyQualifiedName~CrimewatchTests|FullyQualifiedName~ShipSafetyTests|FullyQualifiedName~TackleTests|FullyQualifiedName~CharacterLogoffTests|FullyQualifiedName~Eden.Protocol.Tests.Flight|FullyQualifiedName~TargetingTests|FullyQualifiedName~TargetLockSessionTests|FullyQualifiedName~PilotCombatTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~MissileCombatTests|FullyQualifiedName~NpcMissileTests|FullyQualifiedName~CombatDroneTests|FullyQualifiedName~NpcEwarTests|FullyQualifiedName~LiveCombatObjectTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~LiveWorldTests|FullyQualifiedName~ResidentReadTests|FullyQualifiedName~DockedServicesTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`. Coverage includes security/safety boundaries, lawful retaliation, unchanged rejected state, both pilots’ saved timers, partial/countdown expiry, exact engagement event arguments, gate/docking rejection, timed offline presence and re-attacks, reconnect deduplication, schema 89 migration, repeated restart reconciliation and SQL-free warmed resident combat/timer reads.

Live acceptance: Not performed; agent client testing is disabled.

Optional maintainer checks: after rebuilding/restarting, observe two pilots' native safety/timer/flag displays during lowsec tackle and lawful retaliation; inspect a rejected gate/dock action and the offline ship's timed disappearance.

## High-security NPC mining operations (November 6, 2026)

Visited high-security empire systems now support one persisted mining operation, with three diamond miners, periodic hauler visits and a threatened-operation response fleet. Ownership comes from the Venture's native `sofOwnerMapper` entries joined to catalog NPC corporations: **11** corporations across the four empires qualify. Pirate/Thukker/ORE ownership, event variants and low/null-security response tiers are outside this high-security milestone. An operation selects an existing undepleted catalog belt; it never replenishes depleted rocks on login.

The admitted fleet consists of **27** exact build-3662168 types: miners **42533–42535**, eight ordinary mining haulers/transports **42654–42661**, and sixteen empire response frigates. Event miners and unrelated diamond frigates are excluded. Hull mass, radius, velocity, defenses, resistances, recharge, capacity, weapon/missile properties, ability effects and wrecks come from the catalog. Pinned mining inputs are retained literally:

| Miner | Volume per cycle | Cycle duration | Range | Capacitor |
| --- | --- | --- | --- | --- |
| Venture 42533 | 16 m³ | 1,920,000 ms | 11 km | 40 |
| Retriever 42534 | 16 m³ | 840,000 ms | 15 km | 180 |
| Skiff 42535 | 16 m³ | 760,000 ms | 15 km | 180 |

These are attributes **2489 / 2490 / 2673 / 2674**, not the guide's approximate combat speeds or an invented player fit. NPC mining pays capacitor, removes actual `WorldAsteroid.Quantity` and adds only the extracted units to saved NPC cargo. Hold limits use the catalog capacity and the same floating-point volume tolerance as player mining. Repeated reads, competing viewers and reopening the save cannot collect a cycle twice. The existing asteroid refresh path publishes depletion to nearby pilots.

Hauler timing is derived from the miners' combined catalog yield rate and half of the smaller available group/hauler hold capacity. Normal runs alternate T1 and T2 haulers independently of mining-fleet generations. They warp from a station stand-off point, visit miners within **2.5 km**, transfer existing ore without manufacturing cargo, and warp back before retiring as a delivery. In stationless systems a saved safe-space transit replaces the station endpoint. `WarpCourse` supplies movement and native mode-3 snapshots/`WarpTo` updates; warping ships are nonsolid and cannot be newly shot or tackled. Hauler cargo is cleared only on delivery or transfer to its destruction wreck. Mining lasers, repair beams and their stops replay through named timed special effects, including stopping mining before escape orders.

A paid offensive action alerts the operation in the same transaction as the attack. Civilian miners/haulers escape to a safe point when their effective warp-core status permits it. The catalog transports' **-2** base status permits escape against two tackle points and requires three to hold them. Corporation standings at or below **-5** also trigger an alarm for a nearby ship. The response arrives after a **5 s** dispatch delay plus an actual warp transit: two damage dealers, one tackler, one logistics ship and four faction EWAR ships. The eight-ship composition, three-miner cohort, thresholds, transfer distance, safe-point offset, response delay, **300 s** alarm lifetime and **600 s** reset cooldown are explicit Eden policies where the client export does not supply server spawn/behavior graphs.

Response weapons use the existing turret/missile combat paths. New behavior effects **6743–6745, 6746, 6754, 6755 and 6757** admit catalog webs, disruption/scrambling, guidance disruption, painting, dampening and ECM. Guidance disruption changes loaded missile velocity, lifetime, explosion radius and explosion velocity without modifying turrets. The Crucifier's declared tracking effect has no exported static tracking strength, so no replacement strength is invented. Logistics uses effects **6741/6742** and attributes **2491–2498** for range, falloff, duration and capacitor, together with catalog repair amount. It repairs missing fleet health, respects falloff and capacitor, and cannot pay/heal the same cycle twice.

Destroyed civilian miners and haulers use catalog bounty eligibility for their owner. They grant no pirate security rewards. Harvested cargo moves to the catalog wreck exactly once. Mining-fleet kills apply the guide's **0.0667% corporation standing loss**, without applying the type's legacy faction-loss attribute. Haulers may also drop their owning corporation's catalog strong box: Eden uses a stable **50% identity roll**, since neither a probability nor a strong-box contents table is available in the supplied reference/export. Opening the sealed boxes, combat probing of escaped fleets, remote-assister aggression and friendly-player logistics remain future work. This implements the mining/haul/escape/response loop rather than the complete retail behavior graph or player support/probe systems.

Persistence adds `WorldNpcMiningOperation`, `WorldNpcMiningMember` and `WorldNpcMiningCargo`. Schema **84** retains the concurrently published saved-fitting schema. Mining table creation is idempotent on every open, including saves already upgraded to 84 by that feature before mining was installed. Per-member cycle, capacitor, transit, support and cargo state survive reopen; existing worlds need no reset. Mining alerts use the transactional combat fallback so resident and SQL combat preserve the same payment/alert ordering.

Sources: the supplied [EVE University NPC Mining Operations guide, revision 219563](https://wiki.eveuniversity.org/index.php?title=NPC_Mining_Operations&oldid=219563) provides the operational pattern and corporation-standing scope. Exact quantities and ability definitions come from the pinned catalog. The isolated fixture was checked against the installed catalog: **56 types, 1,279 attributes and 154 source records**, including linked wrecks, missile charges and corporation containers. Carbon [Destiny thunkers, revision 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp) were consulted for native warp state; build-3662168 inert client inspection confirms the existing laser, remote armour/shield effect classes and guidance-disruption slot.

Automated validation: pinned tool/solution restores and the isolated solution build passed with zero warnings/errors (final build **2.85 seconds**). The broader affected run completed **713 passed / 3 failed of 716 in 3 minutes 47 seconds**: one older test assumed ordinary pirate/guard profiles covered every EWAR enum value, and two chat/translocation cases exhausted their shared 15-second connection deadline under twelve concurrent workers. The old-profile assertion now names its seven supported abilities; guidance disruption is covered by the mining fixture. A rebuilt, two-worker follow-up passed **122/122 in 48 seconds**, covering all three failures plus **40 mining cases**. Across these runs all **716 distinct affected cases** passed. Both Python policy suites passed (**3 catalog and 9 formatting-policy tests**). Development mining and saved-fitting checks also passed together after integration. A hold-boundary regression exposed the final-unit floating-point rounding issue; extraction now shares player mining's resource tolerance. Automated coverage includes all faction profiles, actual ore conservation, hold limits, station/stationless hauling, T2 warp strength with real tackle modules, paid/rejected attacks, response timing and missiles, armor/shield logistics, guidance modifiers, corporation-only standing loss, loot persistence, cooldown/reset, simultaneous visitors, old/current save schemas, beam ordering and native warp snapshots. Full .NET regression was not requested or run. Final formatting and 140-character code-width verification passed across **771 files**; documentation links/anchors, encoding/whitespace and diff checks passed. Build outputs and TRX evidence are isolated under ignored `artifacts/npc-mining`; the running server and normal world save were untouched.

The broader test filter was `FullyQualifiedName~Eden.Protocol.Tests.Mining|FullyQualifiedName~Npc|FullyQualifiedName~LiveSimulationTests|FullyQualifiedName~LiveCombatObjectTests|FullyQualifiedName~LiveWorldTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~TranslocationTests|FullyQualifiedName~Missile|FullyQualifiedName~TackleTests|FullyQualifiedName~PilotFittingTests|FullyQualifiedName~ModuleFittingTests|FullyQualifiedName~CatalogFittingReadTests|FullyQualifiedName~SavedFittingsTests|FullyQualifiedName~InteractionHistoryPersistenceTests|FullyQualifiedName~CharacterInteractionHistoryTests`. The correction filter was `FullyQualifiedName~NpcEwarTests|FullyQualifiedName~TranslocationTests|FullyQualifiedName~NpcMiningTests`.

Live acceptance: Not performed; agent client testing is disabled.

Optional maintainer checks: rebuild/restart and visit an empire high-security belt to inspect miner names/models/beams; observe a hauler arrival/pickup/departure; optionally provoke a fleet to inspect escape, response tackle/EWAR and repair visuals.

### Mining and drone startup compatibility fixes (November 6, 2026)

Two reported failures exposed incomplete startup/save compatibility. The login/flight-snapshot failure was `SQLite Error 1: no such column: w.HaulGeneration` in `NpcMiningSeeder.Seed`: the mining table already existed without the later per-haul counter, and `CREATE TABLE IF NOT EXISTS` left its columns unchanged. Startup now inspects the actual columns and adds the missing non-null counter with default **0**, inside the existing migration transaction. Existing operations, member cycles, harvested cargo, depleted ore and pilots survive; subsequent opens preserve established counters.

The second failure was `SQLite Error 1: no such table: WorldDrone` before the host could run its migrations. `ServerServices.Build(liveWorld: true)` constructs the resident owner before `WorldInitialization.Initialize`; the new eager drone-cache hydration read the missing table during that constructor. Cache warm-up now checks table availability and defers that read until initialization has migrated and cleared saved control. The idempotent drone schema reconciliation also runs for saves already at the current version. A read-only inspection of the maintainer's default save confirmed version **84**, an existing mining table without `HaulGeneration`, and missing drone tables; the normal save was not modified by the agent.

No save deletion/reset or manual SQL repair is required. Rebuild and restart the server: startup creates the missing drone schema and adds the missing mining column before normal gameplay reads. The upgrade is safe for versions **83**, **84**, current **85**, repeated opens and a new save. Already deployed drones retain the existing restart policy of releasing control without replaying combat.

Automated validation: pinned tool/solution restores and the isolated solution build passed with zero warnings/errors (**1.49 seconds**). The final focused filter `FullyQualifiedName~NpcMiningTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~SavedFittingsTests|FullyQualifiedName~CombatDroneTests|FullyQualifiedName~LiveWorldTests|FullyQualifiedName~LiveCombatObjectTests|FullyQualifiedName~LiveSimulationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **198/198 tests in 44 seconds** with two workers, against the integrated mining/drone checkout. Both Python policy suites passed (**3 catalog and 9 formatting-policy tests**); formatting and 140-character code-width verification passed across **782 files**. Documentation links/anchors, UTF-8/newline/whitespace and diff checks passed. No full .NET suite was requested or run. The regression tests first reproduced both exact exceptions before the fixes. Coverage includes actual host construction before initialization, fresh/current/older save schemas, repeated reopen, preserved mining operation/member/cargo state and depleted ore, a nonzero counter surviving another reopen, the normal NPC contact path, and drone restart/retaliation behavior. Outputs remain isolated under ignored `artifacts/npc-mining-schema`; the running server and normal world save are untouched.

Live acceptance: Not performed; agent client testing is disabled.

Optional maintainer check: rebuild/restart the host and select the affected pilot; confirm startup and the flight snapshot load using the existing save.

### Mining fleet warp, response and name corrections (November 6, 2026)

Maintainer reports and screenshots showed civilian miners disappearing during escape, an arriving Caldari response retaining no aggression, the diamond prefix rendered as garbled characters, and a nearby Kestrel rejected as too distant to target. These are evidence of the original failures; native acceptance of this correction remains unperformed.

The escape simulation had already started a timed warp while `WarpTo` asked the client to begin alignment. NPC entry, landing and immediate hauler turnaround now publish the affected ball's complete native state through `AddBalls`: mode 3 carries its existing start stamp, distance and warp factor; landing carries authoritative position, velocity and restored collision flags. The existing ball ID and scene are retained. Explicit `effects.Warping` start/stop events accompany departure, arrival and visibility removal; late snapshots replay the active effect. Contacts without shared motion use a relative warp age, which is rebased to the outgoing Destiny stamp instead of sending a negative alignment stamp. A ship in transit cannot be locked; landing refreshes the same target contact used by range checks.

The session combat loop had discarded aggression whenever the response was outside the visible grid, including its inbound transit from a station. A system-wide transit-ID set now preserves that saved threat while the fleet is warping, without firing weapons or publishing target locks in transit. Arrived defenders use the existing combat paths and publish locks normally. Ordinary off-grid disengagement and pilot departure still clear combat. NPC slim names now explicitly serialize as Python Unicode, preserving the catalog's **U+2666** diamond marker across all **27** mining, hauling and response hulls.

Reference evidence: Carbon [Destiny `Thunkers.cpp` at 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp), particularly `ReadFullStateFromStream` / `ReadBallFromStream`, and [`Ballpark.cpp` at the same revision](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp), `EvolveWarp`, `WarpTo` and existing-ball initialization. Inert inspection of build **3662168** `michelle.pyj` confirms `AddBalls` (line **1645**) reads partial full state before skipping existing slim IDs, while `SetState` (line **1224**) clears the park. `OnSpecialFX` (line **2087**) forwards the effect event. The inspected `code.ccp` SHA-256 is **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**. Carbon [Blue `Marshal.cpp` at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp) was consulted alongside the existing explicit Unicode adapter. Client code objects were parsed and disassembled as data, never executed.

Automated validation: pinned tool/solution restores and the isolated solution build passed with zero warnings/errors (**2.93 seconds**). The final affected run passed **584/584 tests in 2 minutes 56 seconds** with two workers, including **50 mining cases**. The seven new regression cases first failed against unmodified production code at `30a72ec`: both SQL and resident response sessions lost all seven aggression rows, escape/turnaround state updates were absent, and names decoded as bytes. An initial broader run on the correction was interrupted after an older ordinary-NPC test expected a CLR string in the pre-serialization slim; that assertion now explicitly checks the Unicode adapter. The final 584-case run includes that correction. Both Python policy suites passed (**3 catalog and 9 formatting-policy tests**). Formatting and 140-character width verification, **353** local documentation links/anchors, UTF-8/newline/whitespace and diff checks passed. The filter was `FullyQualifiedName~Npc|FullyQualifiedName~Eden.Protocol.Tests.Flight|FullyQualifiedName~Eden.Protocol.Tests.Mining|FullyQualifiedName~Targeting|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~LiveSimulationTests|FullyQualifiedName~LiveCombatObjectTests`. Full .NET regression was not requested or run. Tests cover Unicode for every admitted hull, ordered laser stops before native warp state, warp effects, unchanged reads, relative stamps, inbound target retention without premature locks/shots, post-arrival missile targeting and player lock acceptance, authoritative landing, direct hauler turnaround and normal disengagement. Build outputs and TRX evidence are isolated under ignored `artifacts/mining-fleet-fixes`.

Live acceptance: Not performed; agent client testing is disabled.

Optional maintainer check: rebuild/restart the server, provoke a mining fleet, and inspect diamond names, visible escape/arrival, response aggression and locking a nearby arrived defender.

## NPC jamming, scan cancellation and bracket cleanup (November 6, 2026)

Maintainer reports described surviving locks and locking animations during NPC ECM, followed by floating Kestrel text without a distance after the fleet departed. Screenshots establish the original presentation failure; the corrected native visuals remain unverified. The active-jammer exception is intentional: CCP's [October 2018 ECM explanation](https://www.eveonline.com/news/view/october-balance-pass) explicitly preserves existing locks on every ship currently jamming the victim, including NPCs. All other completed and pending locks must clear. A failed jammer cycle removes that ship's exception if another jammer remains active.

The pending-lock RPC lifecycle was incomplete. Eden immediately returned `AddTarget` success while retaining the scan on the server; later `OnTarget('lost', id, None)` cleared completed targets but never invoked the client's `FailLockTarget` path for its in-progress scan. Each pending scan now owns a typed completion. The session retains its original request and replies exactly once when the scan completes or is cancelled. Success retains the existing `OnTarget('add')` notification and native two-field reply; cancellation returns `exceptions.UserError('TargetingAttemptCancelled', {})`, which the pinned `_LockTarget` catch uses to clear targeting state and stop the locking loop. Duplicate requests share the same scan deadline and completion; unrelated calls and ticks continue. ECM, explicit cancellation, target departure, hull replacement and handler reset all resolve interrupted scans. Ended jams permit a fresh scan without reviving an old cancelled attempt. Target eligibility is evaluated against one incoming-EWAR snapshot per targeting update.

Departure cleanup now uses native `RemoveBalls([itemID], None, False)` for nonterminal removals. Unlike the individual removal path, it sends `DoBallsRemove` to the UI before deleting the underlying native ball, so brackets can close their labels and bindings while the ball is available. Destruction retains `RemoveBall(itemID, True)` and its explosion path. Timer updates collect contact changes and update targeting before flushing departures; completed cancellation replies and lost-lock notifications are delivered ahead of Destiny removal. The existing before-flight notification queue and later ordinary notifications retain their roles. This is an explicit native wire adapter change, with no client modification or new wire command vocabulary.

Evidence: inert inspection of build **3662168** `targetMgr.pyj`, particularly `_LockTarget` (**1586**), `FailLockTarget` (**1495**), `OnTargetLost` (**1313**) and `OnTargetClear` (**1399**); `michelle.pyj`, `RemoveBall` (**1762**) and `RemoveBalls` (**1811**); and `bracketMgr.pyj`, `RemoveBracket` (**623**). The individual loss handler does not clear the client's `targeting` dictionary/flag, whereas the cancellation catch does. The bracket's close path also closes its detached labels. The inspected `code.ccp` SHA-256 is **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**. Existing named error/tuple/list adapters were checked against Carbon [Blue `Marshal.cpp` at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp). Client code objects were parsed and disassembled as data, never executed.

Automated validation: pinned tool/solution restores and the isolated solution build passed with zero warnings/errors (**2.55 seconds**). The final affected run passed **768/768 tests in 2 minutes 57 seconds**, including **60 NPC EWAR cases**. Three baseline-compatible cases failed against unmodified production code at **2dab8ec**, demonstrating the premature native `AddTarget` response and the old individual nonterminal removal message. A development run passed **105 cases**; a later follow-up was interrupted at an incomplete empty-belt fixture, then the corrected retirement-tick and lifecycle filter passed **5/5**. The initial broad affected run was interrupted at an older ordinary-departure assertion expecting `RemoveBall`; three existing peer/wreck/asteroid wire assertions now check the native bulk form, and the final 768-case run includes them. Both Python policy suites passed (**3 catalog cases in 0.211 seconds; 9 formatting-policy cases in 0.016 seconds**). Formatting and 140-character width verification, **359** local documentation links/anchors, UTF-8/newline/whitespace and diff checks passed. Full .NET regression was not requested or run. Native rendering and UI animation cleanup remain unverified. Outputs and TRX evidence are isolated under ignored `artifacts/npc-jamming-fixes`.

The affected filter was `FullyQualifiedName~Npc|FullyQualifiedName~Eden.Protocol.Tests.Flight|FullyQualifiedName~Eden.Protocol.Tests.Mining|FullyQualifiedName~Eden.Protocol.Tests.Targeting|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~PilotBindingsTests|FullyQualifiedName~TypedSessionTests|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~TargetLockSessionTests|FullyQualifiedName~CharacterLogoffTests|FullyQualifiedName~ConnectionOwnershipTests|FullyQualifiedName~ServerPerformanceReplayTests|FullyQualifiedName~LiveSimulationTests|FullyQualifiedName~LiveCombatObjectTests|FullyQualifiedName~CombatDroneTests|FullyQualifiedName~WreckTests`. New coverage exercises simultaneous completed/pending non-jammer locks, real SQL/resident jams, multiple active jammers and failed cycles, fresh relocking without stale completion, explicit cancellation, retirement, reset and hull replacement, deferred replies without blocking other calls, exact native cancellation payloads, duplicate/repeated output suppression, actual timer-driven departure ordering, native bulk removal and preserved explosion messages.

Live acceptance: Not performed; agent client testing is disabled.

Optional maintainer checks: rebuild/restart and reconnect to clear the old client scene; provoke ECM while holding a completed lock and scanning another non-jammer target; watch the fleet depart and inspect the remaining brackets/text. Locks on active jammers should remain available.

## Passive high-security station convoys (November 6, 2026)

High-security stations owned by the four empire factions now host passive civilian convoy traffic. The build-3662168 catalog contains **24** group-297 haulers, six per race, and **five** group-298 armed escorts. Only the haulers enter the passive pool. Type/name, race, group/category, mass/radius, maximum speed, health/resistances/recharge and wreck link come from the pinned catalog. The station owner's `client/npccorporations` faction and race select the pool and corporation identity; missing/invalid metadata skips traffic instead of borrowing a pirate or navy hull. The existing NPC agility fallback applies where the type supplies no positive agility override. Native entity-standing defaults are **-11 / -11**, giving the civilian types blue brackets.

Eden's traffic policy is **two haulers per eligible station**, a **30 km** local leg, **3 km** formation spacing and a **600 s** cooldown. Eligibility uses the existing displayed high-security boundary. Routes stay outside station/celestial collision spheres, catalog exit rays and existing navy patrol envelopes. Saved encounter generations alternate outbound and inbound runs. A run's lifetime uses the slowest selected member's catalog travel time plus eight inertia times for settling. At that deadline surviving ships retire without an explosion or wreck; the next run starts after the cooldown. This is local station-area traffic: it does not simulate inter-station warp, docking/undocking animations, mining pickups or commodity cargo. Armed escorts, trade loot tables, sentry/CONCORD enforcement and mining defense fleets remain separate work.

`NpcRole.Convoy` never acquires targets, retaliates, launches NPC missiles or applies NPC EWAR, even though some convoy types have weapon attributes. Both SQL and resident combat paths enforce passivity. They remain targetable and destructible through normal player weapons and tackle, retaining their catalog **27202** wreck on destruction. The existing non-pirate settlement grants no pirate bounty/security reward or fabricated cargo. Their negative station encounter IDs keep them separate from the station navy's positive anchor IDs, so an attack cannot enlist the navy through shared encounter membership.

No schema migration is needed: `WorldNpcEncounter` already persists the anchor, generation and next transition deadline, and each `WorldNpc` persists its position, velocity, destination in `HomeX/Y/Z`, health and travelling state. Initial snapshots, incremental additions and movement use the existing native Goto path. Expiration uses non-exploding `RemoveBall`; completing or destroying a group schedules one replacement rather than independently replenishing its slots. Exact population deadlines are retained alongside the coarse once-per-second seeding stamp, fixing a boundary where a read immediately before a fractional-second deadline could delay the transition.

Source evidence: the isolated fixture retains all 29 convoy/escort types, their linked wreck and native type/dogma/component records from build **3662168**, plus minimal station-owner race/faction records. Carbon's [Destiny thunkers at 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp) were consulted for the existing free-ball Goto layout; no new wire mode or client modification is introduced. The supplied [EVE University NPC Mining Operations reference](https://wiki.eveuniversity.org/NPC_Mining_Operations) describes miners, periodic hauler pickups and threat-response fleets and is retained for a later mining milestone; its fleet behavior and approximate combat values are not assigned to these station convoys.

Automated validation: tool/solution restore and isolated solution build passed (2.88 s; zero warnings/errors). The focused NPC/motion/combat run passed **286/286** tests, including **29 convoy cases**, in **1 m 36 s**. Its filter was `FullyQualifiedName~NpcConvoyTests|FullyQualifiedName~NpcGuardTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~RegionalNpcTests|FullyQualifiedName~NpcPopulationTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~NpcAggressionTests|FullyQualifiedName~NpcPursuitTests|FullyQualifiedName~NpcOrbitTests|FullyQualifiedName~NpcMissileTests|FullyQualifiedName~NpcEwarTests|FullyQualifiedName~LiveSimulationTests|FullyQualifiedName~LiveCombatObjectTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~TranslocationTests`. Both Python policy suites passed (**3 + 9** tests). Fixture provenance checks matched **30 types, 1,405 attributes and 93 source records** against the installed catalog. Documentation checks passed for all four changed guides (**369** local links/anchors, UTF-8/newline/whitespace checks). Formatting verification and `git diff --check` passed; the full .NET suite was not run. Development checks cover all 24 hauler profiles, exclusion of all five escort types, all four empire pools in SQL/resident runtimes, all 44 catalog station models, route obstacles/exit rays, security and metadata boundaries, actual player attacks, saved health/identities, repeated motion, simultaneous viewers, complete-group destruction/cooldown, and native snapshot/addition/non-exploding retirement. The initial convoy run exposed the fractional-second population deadline bug in two lifecycle cases; both pass after the deadline correction. One development build also caught a missing category argument in a new exit-ray test fixture; corrected before tests.

Live acceptance: Not performed; agent client testing is disabled.

Optional maintainer checks: rebuild/restart, visit an empire-owned high-security station and confirm civilian names/models/blue brackets; observe travel and a later replacement without explosion; optionally attack a convoy and confirm it stays passive.

## Empire patrol bracket colors (November 6, 2026)

The reported client screenshot shows a red Caldari Navy Moa bracket alongside differently colored empire patrol contacts. The build-3662168 `client/spacecomponentsbytype` records explain the hull-dependent defaults: the four patrol frigates have entity-standing response thresholds **-5 / 5**, the four mission cruiser types (including Moa **15320**) have **11 / 11**, and the four customs types have **-11 / -11**. Missing slim thresholds therefore make the mission cruisers hostile at every normal standing, even though Eden uses them as defensive patrols.

`NpcSlimItem` now sends floating-point `hostile_response_threshold` and `friendly_response_threshold`, both **-11**, for the `Navy` and `Customs` roles. This follows the catalog's customs presentation policy for Eden's defensive guards: blue while idle, with the native client's `threatAttackingMe` override still able to turn an attacking guard red. Pirate slims retain their type defaults. Ship type, group, category, corporation, physical Destiny state and server retaliation rules are unchanged. Initial `SetState` snapshots and incremental `AddBalls` use the same adapter; existing saved guards need no database migration. A server rebuild/restart and fresh ballpark load are needed to receive the corrected slims.

The primary evidence is inert disassembly of build **3662168** `code.ccp` (SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`): `bracketVarious.GetIconColor`, `spacecomponents.client.components.entitystandings._get_icon_color_and_hint_from_entity_standing_response`, and `SlimItem.__getattr__`. The slim class returns `None` for missing ordinary attributes; the entity-standing helper then falls back to the catalog thresholds. Explicit thresholds bypass that fallback without changing its final attacking-state override. Carbon's [Blue marshaller at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp) was consulted for the existing named-object/state representation; the codec is unchanged.

Automated validation: tool restore and isolated solution restore/build passed (final build 2.26 s, zero warnings/errors). The final focused filter `FullyQualifiedName~NpcGuardTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~TranslocationTests|FullyQualifiedName~NpcCombatTests` passed **82/82** tests in **24 s**, including all twelve patrol types across all four empires in encoded/decoded snapshots and additions, native identity preservation, and pirate omission of the override. Both Python policy suites passed (**3 + 9** tests). The first two focused runs had four failures each in the new test fixture (a docked pilot position, then incorrect CLR integer-type expectations after Blue decoding); these were corrected, the four-case regression passed separately, and the final 82-test run covers the corrected tests. Full .NET regression and native rendering were not exercised. Formatting verification passed for **753** files with the 140-character limit; local documentation links/anchors, UTF-8/newlines/whitespace and `git diff --check` passed.

Live acceptance: Not performed; agent client testing is disabled. The supplied screenshot is the reported pre-fix observation, not acceptance of this change.

Optional maintainer checks: after restarting the rebuilt server, reload a gate or station ballpark and confirm the navy cruiser, frigate and customs brackets are blue while idle; verify a retaliating guard turns red for the attacked pilot.

## Catalog-driven NPC electronic warfare (November 5, 2026)

NPC abilities are admitted from each build-3662168 ship's declared `client/typedogma` effects, rather than granted from a faction label. The supported ordinary-space families are ECM **6695**, sensor dampening **1878**, tracking disruption **6846**, target painting **1879**, energy neutralization **6691**, webs **575** and warp disruption **563**. The same admission applies to empire guards, whose existing local-retaliation requirement remains intact. Customs enforcement effects, officer/event AI, guidance disruption, remote repair and player EWAR-module admission remain separate work.

Representative pinned inputs are:

| NPC | Ability | Duration | Optimal | Activation chance | Strength |
| --- | --- | --- | --- | --- | --- |
| Guristas Despoiler 2385 | ECM | 20 s | 28 km | 1 | 4.2 in each racial sensor channel |
| Serpentis Watchman 10284 | Sensor dampening | 10 s | 25 km, 50 km falloff | 0.05 | 0.85 target-range and scan-resolution multipliers |
| Sansha's Savage 10027 | Tracking disruption | 30 s | 50 km | 0.05 | -10% optimal/falloff; its tracking-speed bonus is zero |
| Angel Nomad 10015 | Target painting | 10 s | 25 km, 50 km falloff | 0.25 | +27.5% signature radius |
| Blood Sage 11901 | Energy neutralization | 10 s | 10 km | 0.25 | 50 GJ |
| Angel Breaker 11894 | Web | 5 s | 10 km | 0.075 | -37.5% maximum speed |
| Arch Angel Rogue 13032 | Warp disruption | 10 s | 20 km | 0.25 | +1 warp-disruption strength; also has a separate web cycle |

Profile inputs retain catalog defaults where applicable: ECM, dampening, painting and neutralization duration default to 30 seconds; web duration/range to 5 seconds/20 km; warp-disruption duration to 8 seconds. Tracking disruption uses its dedicated **2515-2517** duration/range/falloff and **933** chance, not obsolete generic tracking-disruption fields. Paint uses **554**, dampening uses **237/565**, neutralization uses **97/98/2452**, and ECM uses racial strength **238-241**, duration/chance/range/falloff **929/930/936/953**. Missing effect declarations never create an ability. Invalid timing, range, probability or strength is rejected.

Gameplay owns typed abilities, strengths, range/probability calculations and dogma modifiers. After the NPC's existing reaction deadline, each declared ability has its own saved next-attempt time. One due observation produces one draw and advances from the current time; multiple viewers and long gaps cannot replay missed cycles. Activation rolls use the catalog chance. Outside optimal, dampening, tracking disruption, painting and ECM use the Gaussian falloff factor `0.5^((distance-optimal)/falloff)^2`; zero falloff forbids an outside-optimal success. Neutralization attenuates the drained amount by that factor instead. All attempts retain the 250 km visibility limit, system identity, capsule exclusion and encounter leash. These scheduling choices are explicit Eden policy around public catalog inputs, not a reconstruction of private NPC AI.

Successful ECM also checks the matching racial jammer/sensor-strength ratio and **2253** ECM resistance; stronger sensors reduce jam chance. It clears non-jammer locks and denies new non-jammer locks, while allowing the active jammer to be targeted. This follows CCP's [October 2018 ECM change, including NPC sources](https://www.eveonline.com/news/view/patch-notes-for-october-2018-release). Damping changes real lock range and scan resolution through the catalog's post-/pre-multiply operators. Tracking disruption changes supported turrets only, preserving the source's distinct optimal, falloff and tracking values. Painting changes real signature radius, including incoming turret/missile application. Neutralizers atomically drain at most the current capacitor and retain the expenditure after restart. Webs change authoritative flight speed; warp disruption shares additive strength and stabilizer resistance without inventing an MWD block. Dampening, weapon disruption, painting, energy warfare and web resistances use their pinned attributes. The dogma graph adds a named sum expression to retain resistance-adjusted multipliers within the existing stacking/operator calculations.

World schema **82** adds `WorldNpcEwar`, keyed by NPC and ability kind, with typed JSON ability/applied-power snapshots and independent cycle timestamps. Its foreign key to aggression cascades encounter cancellation into EWAR removal. Source death/retirement, target docking/system change, hull loss, warp/disengagement and disconnect end effects through the encounter owner or the target's next validity check. Startup clears live EWAR and aggression without restoring spent capacitor. Fitting-revision triggers refresh committed modifier changes, including removal; unchanged successful renewals retain their modifiers across the cycle boundary. Active EWAR uses the established serialized SQL transaction boundary. A warmed resident encounter without declared EWAR performs zero added SQL commands, connection opens or fitting calculations. This milestone does not claim SQL-free active EWAR or a new fleet-capacity measurement.

Victims receive named `OnEwarStart`/`OnEwarEnd` notifications with the pinned `(sourceBallID, moduleID, targetBallID, buffSlot)` shape. Slots are `electronic`, `ewRemoteSensorDamp`, `ewTrackingDisrupt`, `ewTargetPaint`, `ewEnergyNeut`, `webify` and `warpScrambler`. NPCs have no fitted inventory module; the source ball supplies the stable native module reference and the slot distinguishes simultaneous abilities. Continuous renewals do not end/restart victim status indicators. Named contact records carry timed native effects to existing observers and new snapshots, and effective ship/turret/capacitor attributes refresh through existing notifications. Movement, Blue serialization and Destiny encoding remain unchanged. [Carbon Destiny revision 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp) remains the speed/flight reference. Inert inspection of pinned `tactical.OnEwarStart/End`, `dogma.effects.GetEwarTypeByEffectID` and `buffBarConst` confirmed the notification/slot contract; `code.ccp` SHA-256 remains **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. No client code was executed.

The reproducible **510-type** fixture now retains declared NPC effects, the seven supported effect definitions and relevant attribute/default definitions, including recursive minimum/maximum dependencies. Attribute values retain their existing normalized rows; typedogma fixture records preserve the exact effect declarations without duplicating those attribute payloads.

**Automated validation.** Tool and solution restores, isolated solution builds (zero warnings/errors; latest build **3.98 seconds**), both Python policy suites (**3 catalog tests in 0.221 seconds**, **9 formatting tests in 0.015 seconds**), formatting verification across **753 files**, diff verification and the byte-for-byte fixture re-export passed. The broad focused .NET run passed **468 cases in 1 minute 58 seconds**, including **48 NPC EWAR cases**. A subsequent test-only extension passed **two additional cases in 7 seconds**, proving that simultaneous neutralizers cannot overdraw capacitor and that a later invalid draw rolls back earlier drains and cycle creation in the same transaction. Production code was unchanged by that extension; the combined distinct coverage is **470 cases**, including **50 NPC EWAR cases**. Coverage includes every admitted ordinary pirate/guard profile, actual hull/turret/capacitor changes, probability and falloff boundaries, sensor strength and immunity, stacking and resistance, jammer targeting exceptions, successful/failed independent cycles, concurrent viewers, delayed-cycle deduplication, observer snapshots/effects, stable victim indicators, warp rejection, invalid targets/sources, encounter cancellation, checkpoint copies and reopening, startup cleanup and old-save migration. Development checks corrected fixture omissions of recursive attribute caps and test assertions for the existing success wrapper/native warp argument shape; the passing runs include those corrections. No full .NET suite was requested or run. Source/client data was inspected inertly; the normal server and world save were not changed.

The filter was `FullyQualifiedName~NpcEwarTests|FullyQualifiedName~NpcRepairTests|FullyQualifiedName~NpcPopulationTests|FullyQualifiedName~RegionalNpcTests|FullyQualifiedName~NpcGuardTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~NpcAggressionTests|FullyQualifiedName~NpcPursuitTests|FullyQualifiedName~NpcOrbitTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~NpcMissileTests|FullyQualifiedName~LiveSimulationTests|FullyQualifiedName~LiveCombatObjectTests|FullyQualifiedName~MissileCombatTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~InteractionHistoryPersistenceTests|FullyQualifiedName~TackleTests|FullyQualifiedName~TargetingTests|FullyQualifiedName~SupportModuleTests|FullyQualifiedName~PassiveFittingTests|FullyQualifiedName~DogmaGraphTests|FullyQualifiedName~PropulsionTests|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~MotionSynchronizationTests|FullyQualifiedName~ResidentReadTests|FullyQualifiedName~InventoryOwnershipTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`. The exact filter, isolated build, TRX results and fixture comparison are under ignored `artifacts/npc-ewar`.

The supplemental filter was `FullyQualifiedName~NpcEwarTests.MultipleNeutralizersClampToAvailableChargeAndAnInvalidLaterDrawRollsBackEarlierDrain`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Rebuild/restart to load schema 82; observe a representative faction's status indicator and affected targeting/weapon/capacitor behavior; disengage and confirm the effect clears. Native visuals and gameplay feel remain unverified.

## Catalog-driven NPC self-repair (November 5, 2026)

Living NPCs in an active system now attempt local shield boosting and armor repair independently of weapon cycles, aggression and navigation. Pirates and empire guards use their own pinned build-3662168 dogma: armor duration/amount **630/631**, shield duration/amount **636/637**, and legacy delay probabilities **638/639**. A single explicitly supplied size-specific probability (**1006-1011**) overrides its legacy probability and receives its corresponding multiplier (**1015-1020**, default one). With no single size override, the legacy probability applies. Pinned missing-value defaults remain 10,000 ms for shield duration, zero for armor delay and one for shield delay. Zero amounts disable that layer; invalid amounts, positive-amount durations or probabilities are rejected. No player module, capacitor cost or fitted inventory is invented for an NPC.

Examples retained in the reproducible catalog fixture are Guristas Invader **2383**, with **17.5 shield HP / 5 seconds / 0.18 delay probability**; Annihilator Drone **25632**, with **140 armor HP / 10 seconds / 0.42 delay probability** and no shield boost; and Caldari Navy Moa **15320**, with **160 shield HP / 10 seconds / 0.6 delay probability**. All admitted ordinary pirate profiles and the twelve guard types are checked automatically. Per-second repair attributes on excluded Clone Soldier definitions do not enable those special NPCs.

The scheduling is explicit Eden policy around those catalog inputs: the first damaged-layer observation starts a full interval, and a due interval draws once. A draw below the delay probability skips that attempt; the next attempt waits another full interval. Repairs clamp to the layer's capacity and never restore structure. Fully healthy layers clear their timer. A delayed observer performs at most one overdue attempt per layer rather than replaying missed cycles. Restart clears active repair deadlines while retaining saved health and the repair notification revision, so downtime cannot replay active repairs. Existing passive shield recharge remains unchanged. Destroyed or retired NPCs cannot repair or resurrect.

Typed profiles, timers and health calculations live in Gameplay. The resident runtime settles repairs before contact reads and outgoing damage, then starts newly damaged layers' timers after the hit. The SQL contact/damage adapters use the same rules, including the shared missile-impact settlement. Warm resident repair cycles require no SQL commands or connection opens. Checkpoints project the latest health, independent deadlines and revision together. Unaffected armor and structure damage remain intact, including historical damage above current capacity. World schema **81** adds zero-default repair deadlines and a notification revision; upgrades add the fields before historical interaction backfills materialize NPC rows.

NPC contacts carry the repair revision through snapshots and incremental updates. Flight sessions send the existing native `OnDamageStateChange` on a revision change, including shield increases that would otherwise be mistaken for passive recharge. Each observer receives that change once; new snapshots include current repaired health. No dedicated repair animation or new Blue/Destiny wire shape is introduced. The existing [Carbon Destiny reference at 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp) and prior pinned client health-notification path remain applicable; this milestone changes no movement integration or codec. Catalog sources are the installed `TypeAttribute` rows and `client/dogmaattributes` descriptions/defaults. The exporter now preserves the repair definitions alongside the same **510** NPC/dependency/loot types.

**Automated validation.** Pinned tool/solution restores and the isolated solution build passed with zero warnings/errors (final build **0.73 seconds**). The final focused .NET run passed **276 tests in 55 seconds**, including **28 NPC repair cases**, with two workers. Both Python policy suites passed (**3 catalog tests**, **9 formatting tests**); the restore/build/test/policy sequence took **59.02 seconds** before the final documentation and formatting checks. The 510-type catalog fixture re-export matched byte-for-byte. Tests cover independent deadlines, exact probability boundaries, full-health caps, delayed and repeated observations, concurrent viewers, unavailable/dead NPCs, all admitted pirate and guard profiles, turret and missile-settlement ordering, rejected repeated fire, zero-SQL warm repair cycles, observer delivery and joining snapshots, checkpoints/reopening, restart cancellation, untouched historical damage and migration from version 80 and older saves. Development validation found four historical-migration failures because the interaction backfill read NPC rows before the new columns existed; moving the schema upgrade before that read corrected them, and the final run covers the correction. A development assertion also needed floating-point tolerance for the existing passive recharge curve. No full .NET suite was requested or run. The running server and normal world save were not changed; outputs are isolated under ignored `artifacts/npc-repair`.

Final formatting verification passed across **745 files**, including the authored 140-character code-width policy, and diff verification passed. The final filter was `FullyQualifiedName~NpcRepairTests|FullyQualifiedName~NpcPopulationTests|FullyQualifiedName~RegionalNpcTests|FullyQualifiedName~NpcGuardTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~NpcAggressionTests|FullyQualifiedName~NpcPursuitTests|FullyQualifiedName~NpcOrbitTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~NpcMissileTests|FullyQualifiedName~LiveSimulationTests|FullyQualifiedName~LiveCombatObjectTests|FullyQualifiedName~MissileCombatTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~InteractionHistoryPersistenceTests|FullyQualifiedName~CorporationWalletTests`. The exact filter and TRX results remain under `artifacts/npc-repair`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Rebuild/restart the host to load schema 81 and the new behavior; observe shield/armor health changes during a fight and after disengagement. Native rendering and gameplay feel remain unverified.

## Development NPCs excluded from regional belts

The maintainer's screenshot shows **TEST DRAINER** at 16 km. In the pinned build-3662168 catalog, this is type **24630**, in ordinary Blood Raider asteroid cruiser group **555**. The same group audit found **TEST ATTACKER**, type **25806**, in Guristas asteroid frigate group **562**. Both carry usable combat and wreck definitions, so the previous group and profile checks admitted them. Their `client/types` records have `published=0`. Admission now explicitly excludes these two development IDs alongside the Clone Soldier exclusions. The existing 510-type fixture already contains both definitions.

Population policy version **3** applies the existing retirement transaction to living saved pirate instances of both types. System activation retires those rows, removes their aggression and expires their flying NPC missiles. A fully emptied occupied encounter can regenerate an ordinary group. A group with survivors retains those survivors. Automated checks cover both cases, unrelated aggression/projectiles, reward suppression and repeated reads after reopening. The normal save receives this cleanup through the updated server's activation path. World schema version remains **68**.

**Automated validation.** Tool/solution restore and build passed with zero warnings or errors. The filter `FullyQualifiedName~RegionalNpcTests|FullyQualifiedName~NpcPopulationTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~NpcAggressionTests|FullyQualifiedName~NpcMissileTests` passed **71 tests in 42 seconds** with four workers. Both Python suites passed (**3 catalog and 9 formatting-policy tests**), formatting verification passed, and the complete sequence took **60 seconds**. The full .NET suite was not run.

**Live acceptance.** Not performed; agent client testing is disabled. The screenshot establishes the original unwanted spawn.

**Optional maintainer check.** Rebuild/restart the server and return to the affected belt to verify that the development NPC has retired.

## Local empire guard populations

World version **68** completes the baseline known-space NPC population work. In ordinary high-/low-security systems owned by Caldari, Minmatar, Amarr or Gallente, each gate receives a cruiser, frigate and customs official; each station owned by a main-empire corporation receives a cruiser and frigate of that owner's faction. Null-security and special spaces receive no empire guard substitute. The explicit roster uses build-3662168 types **9998, 12439, 19372, 10046, 15320, 19385, 10052, 15325, 19383, 10058, 15324 and 19388**. Faction military corporation IDs come from the pinned faction records. Navy/customs stats, weapons and defenses retain their catalog values, including missile-capable cruisers.

Guards never acquire peaceful pilots. A validated/paid turret attempt (including a miss), missile launch or applied hostile tackle effect alerts only the attacked anchor's group within the operation's transaction. Alerting precedes lethal opening damage so surviving guards still respond. Existing targets and reaction deadlines remain unchanged by repeat alerts. Catalog reaction delays apply where present; the Eden fallback is **2.5 seconds** for guard types without a delay. Capsules remain exempt through shared NPC combat rules. Disengagement returns guards to their saved home before they resume patrol. No CONCORD, criminal/security-status pursuit, faction-standing enforcement, contraband scanning or NPC-versus-NPC combat is implied.

Guard home selection samples directions outside the anchor collision sphere, excludes other static collision boundaries and maximizes separation from the catalog's undock rays. Formation and patrol margins are included. Each guard follows a **3 km**, four-way local route with **60-second** legs through the existing authoritative Goto movement, ball streams and shared collision step. This is an Eden patrol policy; NPC obstacle avoidance during combat pursuit remains deferred. Missing safe placement or profile data skips the group with a diagnostic rather than fabricating a location or hull. Automated geometry checks cover all **44** catalog station models and their exit lanes.

Each saved guard has an encounter slot. A filtered unique index prevents duplicate live guards in that slot; a killed member receives a new identity after ten minutes while other members remain. Restarts preserve positions, damage and replacement deadlines and clear combat/projectiles. Guard kills receive no pirate bounty, positive security reward or generated loot. Navy types with a wreck link leave an empty catalog wreck. The selected customs officials have no wreck link and disappear on destruction, without an invented replacement wreck. Historical NPCs and existing pirate encounter generations remain intact.

The reproducible NPC fixture now contains **510** NPC/dependency/loot types, the four empire faction/corporation records and the pinned default signature radius (100 m) used where NPCs have no override. Normal pirate and guard contact profiles are cached; aggression acquisition queries are scoped to the requested systems. The explicit automated Rookie seeder remains confined to test fixtures. Source references are the unchanged pinned catalog and the Carbon motion/missile revisions already recorded above; the existing Goto/free-ball and notification adapters are reused without a new codec shape. No client was launched and no normal runtime database was modified by the agent.

Automated validation: tool restore, isolated solution restore/build (zero warnings/errors), and the expanded guard/combat/missile/tackle run (**106 passed in 1 minute 4 seconds**) succeeded. The final broader filter was `FullyQualifiedName~NpcGuardTests|FullyQualifiedName~RegionalNpcTests|FullyQualifiedName~NpcPopulationTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~NpcAggressionTests|FullyQualifiedName~NpcOrbitTests|FullyQualifiedName~NpcPursuitTests|FullyQualifiedName~NpcMissileTests|FullyQualifiedName~MissileCombatTests|FullyQualifiedName~TackleTests|FullyQualifiedName~WreckTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~SecurityStatusTests|FullyQualifiedName~StationUndockTests`: **276 passed, one historical fixture-setup failure, in 1 minute 55 seconds**. That fixture now removes the new guard index/slot before replaying version 64. Production code was unchanged by the correction; a fresh build and `FullyQualifiedName~NpcPopulationTests` passed **12/12 in 4 seconds**, including that migration. Both Python policy suites (**3 catalog + 9 formatting tests**) and formatting verification passed. The 510-type fixture export matched byte-for-byte. Outputs used `--artifacts-path artifacts/npc-population` to leave the existing server untouched. The full .NET suite was not run. The running host was not rebuilt/restarted by the agent; it must be rebuilt/restarted to load these changes. Live acceptance: **Not performed; agent client testing is disabled.** Optional maintainer checks: inspect pirate faction/hull variety in representative belts; observe peaceful guards and local retaliation at a gate/station; observe missiles, patrol rendering and restart continuity. Native rendering, input and gameplay feel remain unverified.

## Regional belt pirate populations

World version **67** adds saved encounters and activates ordinary belt populations across the **64** named known-space regions. A versioned explicit region map selects Guristas, Angels, Blood Raiders, Sansha, Serpentis or Rogue Drones. Developer regions UUA-F4/J7HZ-F/A821-A, Pochven, wormholes and later special regions have no substitute ordinary population. System security comes from the pinned `client/systems` record; missing metadata skips the system with a specific diagnostic. Empire sovereignty is not used as a pirate-faction fallback.

Eden policy selects approximately half of each system's belts with a stable integer seed, saving occupied and empty encounters. Displayed security uses one decimal, retaining positive low security at at least 0.1. Displayed 0.9-1.0 has no ordinary pirates; 0.5-0.8 receives 1-3 frigates/destroyers, 0.1-0.4 receives 2-4 ships with a cruiser/battlecruiser leader and frigate escorts, and null security receives 3-5 ships with two battleships and cruiser escorts. NPCs start 10 km from the belt anchor with radius-aware member spacing. These are explicit Eden spawn rules, not a recovered retail spawn table.

The **30** ordinary asteroid faction/hull groups provide **437** candidate types. The admission path checks identity, movement, health, weapon and wreck definitions, skipping unusable definitions with a diagnostic. Officers, commanders, haulers, capitals, mission and event groups are excluded. Immutable admitted profiles are cached for normal population contacts. Detection and leash distances cover each profile's nominal missile range as well as its direct attack range; detection remains within the 250 km visibility boundary. At this checkpoint the reproducible test snapshot contained **493** NPC/dependency/loot types (extended to 510 for the guard milestone), exported with `python tools/Export-NpcCatalog.py --catalog <catalog.sqlite> --output tests/Eden.Protocol.Tests/Fixtures/NpcPopulationCatalog.json`. The exporter reads the declared group and loot selectors; tests cover all 30 pools. Integrated direct weapons are identified by damage and cycle data independently of optional `gfxTurretID`, so rogue drones such as Annihilator Drone (25632) can attack without an invented turret graphic. An absent weapon type is serialized as None in incoming damage messages.

Each group keeps its identities and selected types until defeated. The last kill atomically advances its saved generation and sets a ten-minute deadline. Partial kills do not refill a group; downtime creates at most one replacement group when that system next activates. New NPCs use the high-water identity sequence, while defeated rows and reward identities remain historical. Population maintenance runs once per active system-second, shared by viewers. The injected automated Rookie seeder now lives in test fixtures; normal activation retires old Rookies without marking a kill or changing their health, historical wrecks or rewards.

Ordinary loot rolls once inside the fatal weapon transaction: **60%** for size-appropriate basic ammunition (100/200/300 rounds, one laser crystal, or 5/10/15 drone scraps) and independently **35%** for one ordinary repair/support/capacitor module. Guard roles receive no loot. The Rookie fixture retains its explicit historical starter loot for focused tests. Catalog type IDs are named in `NpcLootType`; missing selected definitions roll back the kill transaction. Native presentation, faction/officer loot, salvage and NPC special abilities remain unverified or deferred.

Source references: unchanged pinned catalog faction/corporation identities, types, typedogma, wreck links and security metadata. The regional map is an explicit Eden mapping informed by [EVE University's pirate-region overview](https://wiki.eveuniversity.org/Officer) and direct [Fade](https://evemaps.dotlan.net/system/0-ARFO)/[Outer Ring](https://evemaps.dotlan.net/system/4C-B7X) local-pirate observations (both Serpentis). Existing movement and projectile rules retain their previously consulted Carbon revisions. No game launch, client script execution or normal world database edit was performed by the agent.

Automated validation: tool restore, isolated solution restore/build (zero warnings/errors), and **166 focused tests in 1 minute 17 seconds** passed with `FullyQualifiedName~RegionalNpcTests|FullyQualifiedName~NpcPopulationTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~NpcAggressionTests|FullyQualifiedName~NpcOrbitTests|FullyQualifiedName~NpcPursuitTests|FullyQualifiedName~NpcMissileTests|FullyQualifiedName~MissileCombatTests|FullyQualifiedName~WreckTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~SecurityStatusTests`. After the subsequent missile-range detection/leash correction, a fresh build and **34 affected tests in 14 seconds** passed with `FullyQualifiedName~NpcMissileTests|FullyQualifiedName~NpcAggressionTests|FullyQualifiedName~NpcPopulationTests|FullyQualifiedName~RegionalNpcTests.PinnedCatalog`. Both Python policy suites (**3 catalog + 9 formatting tests**) and formatting verification passed. A second 493-type fixture export matched byte-for-byte. Development checks corrected an incorrectly typed test key and a 142-character SQL line; the final checks above cover those corrections. The full .NET suite was not run. Live acceptance: **Not performed; agent client testing is disabled.** Optional maintainer checks: visit representative high/low/null belts and inspect faction/hull composition; clear a group and inspect its replacement and wreck contents. Empire guards are the next milestone.

## NPC missile combat

NPC missiles now use the shared guided-flight and damage-application rules. A type with `entityMissileTypeID` launches its catalog charge on `missileLaunchDuration`, independently of its turret cooldown. NPC dogma applies velocity, flight-time, damage, explosion-radius, explosion-velocity and reduction-exponent multipliers to the saved launch snapshot. Player ammunition, skills, fittings and capacitor are not fabricated for NPCs. The native missile contact names the NPC ship, uses its corporation as owner and carries the target player's ship identity. Presentation is unverified.

`INpcMissiles` advances incoming flights for the connected target using authoritative position and velocity. Projectile tick boundaries, expiry and impact status are saved transactionally, so repeated calls cannot apply the same impact twice. Shared boundaries settle contacts in time order, allowing a newer, faster missile to own an earlier fatal hit. Damage uses the pilot's current defenses and signature. Lethal damage shares `NpcShipLossPersistence` with NPC turrets, preserving the same inventory survival, saved loss, insurance, wreck and capsule transaction. `NpcCombatHandler` delivers incoming damage/health notifications and capsule transitions without firing a turret beam for a missile impact. Existing player missile calls, outcomes and native ball adapters remain in use.

World version **66** adds a typed missile source discriminator and source type, and an independent NPC missile deadline. Source/target IDs now support both directions; owning operations validate availability instead of applying the former player-source/NPC-target foreign keys. The pilot FK remains. Migration preserves existing projectile IDs, snapshots, outcomes and the sequence high watermark. Startup clears active NPC aggression and cancels in-flight missiles, requiring a fresh reaction interval after reconnect. Docking, warp/disengagement, source destruction, retirement, changed hull and system departure cancel incoming flights. Ended incoming history is pruned after two minutes.

Reference: pinned catalog dogma attributes **506, 507, 212, 645, 646, 858, 859 and 860**, checked against Guristas missile profiles (including Invader 2383, Plunderer 2386 and Wrecker 10266). Shared launch/interception behavior was checked against [Carbon Destiny's missile evolution tests at 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/python/destiny/test/ballpark/evolve/test_missile.py). No game launch or client-script execution occurred. Launch modules use the NPC's stable ship identity because NPCs have no fitted player inventory module; native rendering remains explicitly unverified.

Automated validation: tool/solution restore and isolated build passed with zero warnings/errors. The expanded focused run passed **192 tests in 1 minute 20 seconds**, using `FullyQualifiedName~NpcMissileTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~MissileCombatTests|FullyQualifiedName~NpcPopulationTests|FullyQualifiedName~MissileBallparkTests|FullyQualifiedName~MissileFlightTests|FullyQualifiedName~MissileRulesTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~NpcAggressionTests|FullyQualifiedName~NpcPursuitTests|FullyQualifiedName~NpcOrbitTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~WreckTests|FullyQualifiedName~InsuranceTests`. After the subsequent legacy-position fallback correction, a fresh build and `FullyQualifiedName~NpcMissileTests` passed **12 tests in 12 seconds**. Both Python policy suites passed (**3 catalog + 9 formatting tests**), and formatting verification passed. Development checks exposed outdated restart expectations, which were corrected to distinguish persistence reopening/migration from host startup. A build attempted before the preceding test process released its output files failed on locks; the final build ran after that process exited and passed. Outputs use `--artifacts-path artifacts/npc-population`; the full .NET suite was not run. Live acceptance: **Not performed; agent client testing is disabled.** Optional maintainer checks: observe an NPC missile launch, delayed impact and capsule transition after regional missile NPCs are enabled. Regional populations, loot tables and empire patrol deployment remain subsequent work.

## NPC population foundation

This checkpoint prepares the approved known-space population expansion. `NpcContact` now exposes role and faction alongside its actual corporation. Saved NPCs carry an encounter identity, anchor kind, optional home coordinates and retirement time. Contacts and authoritative motion load each type's own attributes, defense and physical properties. Old belt rows retain their catalog belt-home fallback; new rows save explicit homes so station/gate populations need no synthetic belt.

Pirate acquisition is no longer restricted to Perimeter. Candidates are filtered to the NPC's system before nearest-target selection. Navy/customs roles do not acquire peaceful pilots. Detection remains at least 20 km and covers the catalog attack range; the leash remains at least 50 km and twice detection distance. Pirate kill security history uses the saved corporation; guard roles receive no positive security reward or pirate bounty even if their type advertises those attributes. Retired rows remain historical rather than destroyed and cannot be targeted by turrets, missiles or tackle.

World version 65 adds population metadata and encounter/active-system indexes. Version 64's former fixed Guristas population retains corporation **1000127**, faction **500010**, identity, health and reward records. Individual-column migration checks also support historical migration fixtures. No normal catalog rebuild or live-save modification was performed by the agent. The transitional normal seeder still creates the original Perimeter Rookies; regional distribution, missiles and guard behaviors are subsequent checkpoints, not completed features.

Reference: the pinned build **3662168** catalog supplies each NPC's typed dogma and hull properties. Existing free-ball motion and wire adapters reuse the consulted [Carbon Destiny revision 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp). No new codec or client service shape was introduced. Population policies are Eden rules.

Automated validation: tool restore, isolated solution restore/build (zero warnings/errors), **169 focused .NET tests passed in 58 seconds**, both Python policy suites (**3 catalog + 9 formatting tests**) passed, and formatting verification passed. The .NET filter was `FullyQualifiedName~NpcPopulationTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~NpcAggressionTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~NpcPursuitTests|FullyQualifiedName~NpcOrbitTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~SecurityStatusTests|FullyQualifiedName~MissileCombatTests|FullyQualifiedName~TackleTests|FullyQualifiedName~WreckTests`. Build/test outputs used `--artifacts-path artifacts/npc-population` because the existing server locked the ordinary outputs. An initial ordinary build failed on those locked files; the isolated build passed. The full .NET suite was not run. Live acceptance: **Not performed; agent client testing is disabled.** Optional maintainer checks: none for this preparatory checkpoint; client presentation of the eventual population remains unverified.

## Persistent security status from pirate kills

`SecurityStatusHandler` replaces the constant-zero `crimewatch.GetMySecurityStatus()` reply and owns `GetCharacterSecurityStatus(characterID)` and `GetSecurityStatusTransactions()`. Selection is required. Own/public status reads return a native scalar double for known local pilots; history is always the selected pilot's private list. Unexpected arguments, keywords, nonpositive IDs and unknown pilots fail without mutation. History rows are named `utillib.KeyVal` objects containing `eventID`, FILETIME `eventDate`, `eventTypeID`, `otherOwnerID`, `locationID`, fractional `modification` and `newValue`. The pinned panel multiplies modification by 100 for display; pirate-kill event type is **378**. Committed status changes produce one `OnSecurityStatusUpdate(value)` for the affected connection, preserving the before-flight queue.

Each credited eligible NPC kill opens or contributes to one saved **five-minute window per character**, across system changes. Eden selects the greatest potential applied gain, retaining the earlier kill on ties; later candidates never shift the original deadline. This is Eden's explicit interpretation of the largest eligible kill, rather than a claim that an unpublished Tranquility ranking algorithm was recovered. At the deadline, or on the next read after an offline interval, the candidate settles once. A kill exactly at the boundary settles the prior window before opening another. History uses the original deadline even when settlement is late. The range is **-10 to 10**; a new pilot starts at zero. Security status is independent of CONCORD and other faction/corporation standings, consistent with [CCP's security-status changes](https://www.eveonline.com/news/view/wanttotrade-tags-for-security-status), which describe character-wide five-minute ticks and Fast Talk's 5% bonus per level.

Typed Gameplay rules apply catalog attribute **252** as a percentage of the remaining distance to **10**, capped by the NPC's **563** maximum. Missing attributes retain their pinned zero defaults, including positive-bonus NPCs without an explicit maximum. Fast Talk **3358** uses catalog mutator **415**, with the effective trained level restricted by the pilot's Alpha/Omega grade. Candidate skill inputs are captured at the kill. The current Guristas Rookie **30380** has a **0.005%** reward and **5** cap: from zero, an unmodified qualifying window earns **0.0005**. Already-capped and zero-bonus kills do not create pending rewards. Current belt encounters explicitly use Guristas corporation **1000127**, which is recorded as the history owner; this does not invent ownership for future NPC encounter systems.

World version **54** adds `WorldPilotSecurity`, `WorldSecurityPending` and `WorldSecurityTransaction`, each tied to the pilot with cascading deletion. Both turret and missile deaths record rewards inside the existing NPC damage transaction alongside destruction, bounty and wreck creation. Pending/history write failures roll back related changes. Deadline settlement, state and history commit together; competing readers cannot award a window twice. An in-memory revision is published only after commit. Session monitoring captures the revision before its persistence snapshot so a kill between read and return cannot be missed; unchanged values do not emit duplicate updates. Upgrading a genuine version-53 world retains ships and appearance state and begins with neutral security values. No existing runtime database was changed by agent validation.

References: inert inspection of build **3662168** `code.ccp` (SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**), including `eve/client/script/ui/services/crimewatchSvc.pyj`, `ui/shared/neocom/charsheet/securityStatusPanel.pyj` and `eve/common/script/mgt/appLogConst.pyj`, plus pinned catalog dogma attributes, Fast Talk and clone-grade records. Consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), `ReadObjectNewobj`; existing primitive/KeyVal adapters preserve these replies without codec changes. No game or gameplay Python execution was used. Fleet reward sharing, PvP security penalties, police consequences, security-office tags, general faction standings, NPC-to-NPC standing matrices and agent mission rewards remain separate work.

**Automated validation.** Initial focused rule/persistence checks passed **19 cases** in approximately **six seconds** with `FullyQualifiedName~SecurityStatus`, before five concurrency/native-service cases were added. Formatting initially rejected one 142-character SQL line; splitting the literal resolved it without an exception. The final required root sequence passed **392 affected tests**, including **24 security-status cases**, in **1 minute 18 seconds**, using `FullyQualifiedName~SecurityStatus|FullyQualifiedName~CombatTests|FullyQualifiedName~Missile|FullyQualifiedName~TaskTracking|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~Insurance|FullyQualifiedName~Wreck|FullyQualifiedName~CloneGrade` with `xUnit.MaxParallelThreads=4`. Tool/solution restores, build with zero warnings/errors, Python catalog (**3**) and formatting-policy (**9**) suites, formatting (**513 files**), diff verification and documentation link/unique-anchor checks passed. The final sequence took **102.50 seconds** overall. Coverage includes exact deadlines and repeated cycles with `TestClock`, global strongest-candidate selection, caps/Fast Talk/clone grades, concurrent reads, offline restart, genuine version-53 migration, failed pending/history writes with unchanged state, real turret and missile deaths, native numeric/KeyVal replies, private history, invalid requests, single committed notifications and a kill racing the read/return boundary. The ignored TRX artifact retains the final results. No full .NET suite was authorized or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Kill a pirate, wait through the reward window and inspect the native character-sheet status/history. Reconnect across a pending deadline and confirm the native display refreshes once. Native presentation and gameplay feel remain unverified.

## Security Office tag exchanges

At a low-security CONCORD or DED NPC station, the Security Office exchanges Clone Soldier tags from the pilot's personal Item
Hangar to raise negative security status. The four tag bands begin at -10, -8, -5 and -2. Each tag raises security status by
0.5, so the last tag can take a pilot slightly above zero. The pinned catalog's processing fees are 3, 4, 5 and 6 million ISK
per tag, respectively. The Testing market and the installed Standard market snapshot sell the four tag types. Pilots can also
recover them from [Clone Soldier belt wrecks](#clone-soldier-belt-encounters).

Build 3662168 calls `crimewatch.ApplyTagsForSecStatus(targetSecurityStatus, currentSecurityStatus)` through the location
moniker and expects Python None. The server recomputes the required tags and fees, and rejects stale quotes. The tag stacks,
wallet debit (reference **117**) and security history (event **385**) commit together in the resident world and persist through
checkpoints. Inventory, wallet and security updates use the existing owner notification paths. The security revision publishes
after commit so other readers observe the updated value.

The client evidence is `securityOfficeWindow.pyj`, `securityOfficeSvc.pyj`, `crimewatch/const.pyj` and `crimewatch/util.pyj` in
the pinned `code.ccp` identified above. Catalog type IDs **33138–33141** carry dogma attribute **1904**. The stock client checks
low security and the NPC station's owner when enabling the office. EVE.js **261108.1** maps service **27** in
`npcStationDirectory.js` (SHA-256 `556c5cfebc2bcbdb25144b87f8b659ef5b364f49d77487d6bbc45eb6502ec2ab`). Its crimewatch handler
served as a compatibility reference. [CCP design record](https://www.eveonline.com/news/view/wanttotrade-tags-for-security-status) ·
[EVE University security tags](https://wiki.eveuniversity.org/Security_tags)

**Automated validation.** Both exact `SecurityOfficeTests` methods passed in 10.93 seconds. The resident test world exercises
the native bound request, mixed tag bands, committed notifications, checkpoint reopen and rejected exchanges.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Exchange tags in the native Jan Security Office and check refreshed inventory, wallet and
character-sheet history.

## Clone Soldier belt encounters

Occupied native asteroid belts in ordinary low-security systems can host one pirate Clone Soldier for their current
encounter generation. Eden uses a deterministic one-in-twenty roll per occupied generation. Displayed security selects the
tier. A 0.4 system selects a Trainer, 0.3 a Recruiter, 0.2 a Transporter, and 0.1 a Negotiator. The system's regional pirate
faction selects the ship from the Angel, Blood Raider, Guristas, Sansha or Serpentis variants. Highsec, nullsec, ice fields
and ordinary regional cruiser pools retain their existing admission rules. Incursions displace the Clone Soldier along with
other native belt pirates and restore the same native encounter roll after the focus withdraws.

The 20 pinned ships retain their catalog weapons, movement, defenses, bounties and racial wrecks. Transporters web at up to
10 km and Negotiators disrupt warp at up to 24 km through the ordinary NPC electronic warfare rules. A kill puts exactly one
corresponding security tag in the wreck. Existing rules assign loot rights by damage contribution and settle the bounty and
security gain. Destruction, wreck cargo and the next encounter deadline commit together in the resident world. Reconnecting
preserves the current occupant, and a checkpoint retains the loot and exact deadline. Legacy ordinary Clone Soldier spawns
still retire without a reward. The recorded population correction explains why ordinary cruiser-group admission was unsafe.
[Original population correction](navigation.md#npc-spawn-and-translocation-follow-up)

Build 3662168 catalog records for types **33132–33189** supply the faction hull and wreck links. The four security tags are
**33138–33141** in group **1206**. EVE.js **261108.1** `beltRatRuntime.js` and `npcLoot.js` were checked for regional belt
selection and wreck loot. Eden's rarity and encounter placement use local policy.
[CCP design record](https://www.eveonline.com/news/view/wanttotrade-tags-for-security-status) ·
[EVE University security tags](https://wiki.eveuniversity.org/Security_tags)

**Automated validation.** The exact `CloneSoldierTests.ResidentCloneSoldierWreckCarriesOneSecurityTagAcrossCheckpoint`
case passed in 2.53 seconds. It exercises tag pickup, the saved spawn deadline and checkpoint reopen through resident services.
All 6 `CloneSoldierTests`, 34 `RegionalNpcTests` and 11 `IncursionAmbientPopulationTests` cases passed in the combined run.
Clone Soldier coverage includes all faction and security mappings and the pinned electronic-warfare ranges. The combined
run's resident Pirate case in `NpcPopulationTests.KillRewardsUseRoleAndActualCorporation` also failed on untouched `d958de15`
in an exact six-case run. Its immediate-payment assertion predates resident bounty ticks.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Find a Clone Soldier in a lowsec asteroid belt, defeat it and exchange its tag at a Security
Office.

<a id="character-kill-right-lookup"></a>

## Character kill rights

Build 3662168's `eve/client/script/ui/shared/bountySvc.pyj` calls `bountyProxy.GetKillRightsOnCharacters(toIDs)` from
`FetchKillRightsFromServer`. The pinned `eve/common/lib/killRightTracker.pyj` builds a Python list of IDs whose cached entries are
stale or missing. `CacheKillRights` iterates the reply and caches the result for every requested ID, including IDs with no rows.
This was verified by inspecting the original `code.ccp` with SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

The victim earns a right when a committed player attack is classified as criminal. This covers high-security attacks and
criminal attacks against capsules in low security. Suspect-only attacks and attacks authorized by a limited engagement do not
award rights. The victim can earn a right before any loss occurs. Each owner and target pair has one unexpired right with its
original 30-day deadline. [CCP Kill Rights](https://support.eveonline.com/hc/en-us/articles/203208922-Kill-Rights) ·
[EVE University Kill Rights](https://wiki.eveuniversity.org/Kill_Rights)

`bountyProxy.GetMyKillRights()` lists rights a character owns and rights against that character. The target lookup returns
rights listed for the requesting pilot, corporation, alliance or everyone. `GetBountiesAndKillRights(set(ownerIDs), toIDs)`
returns the tuple of zero-bounty cache pairs and available rights. Kill-right lists contain `utillib.KeyVal` rows with
`killRightID`, `fromID`, `toID`, FILETIME `expiryTime`, nullable ISK `price` and nullable `restrictedTo`.
`SellKillRight(id, price, restrictedTo)` returns the updated right in a list and `CancelSellKillRight(id, toID)` returns None.
The client can advertise a right for free by sending a zero price. A None price means the right is private.

`killRightMgr.ActivateKillRight(id)` lets the owner activate their right for free. `BuyKillRight(id, price)` rechecks sale
access and the quoted price against the resident state. Both calls require the target on grid, return None on success, and
apply a 15-minute suspect timer. Eden permits one active right per target to prevent duplicate activation charges.
Any player final blow on the flagged target's ship or capsule during that activation consumes the right and records the
owner in `killRightSupplied`. An activation that times out can be retried while the right remains unexpired.

World schema 215 adds `WorldKillRight`. Awards, sale changes, activation, wallet journal entries, and consumption commit with
their owning resident transactions and persist through checkpoints. The wallet uses pinned `refKillRightBuy` (116).
Inbox types 115–120 cover earned, used and sale changes. The protocol emits the creation and consumption cache events to
the owner and target, the listing event to the target, and `OnKillRightActivated()` to the activator. Pinned sources also include
`eve/client/script/ui/shared/killRights.pyj`, `eve/common/lib/appConst.pyj` and
`eve/common/script/util/notificationconst.pyj`. EVE.js 261108.1's reference paths are
`server/src/services/bounty/bountyProxyService.js`, `killRightMgrService.js`, `killRightState.js` and
`server/src/space/combat/killmailTracker.js`. Its bounty proxy file has SHA-256
`10352991cfc32ad7dc67bbf546811c4f0c96190c90da901b1ba653f056283e1f`.

**Automated validation.** The lifecycle checks cover high-security and low-security capsule aggression, native list and
activation replies, restricted quotes, failed payments, concurrent activation, exact expiry, checkpoint reloads, and
consumption on ship loss. The final focused filter passed 191 tests in 46 seconds.

```text
KillRightLifecycleTests, CrimewatchTests, ConcordTests, CharacterInteractionHistoryTests, InteractionHistoryPersistenceTests,
InboxTests, InboxServiceTests, CorporationWalletTests, DockedServicesTests, TypedCallResultTests, WorldInitializationTests,
BlueMarshalTests
```

The broader 349-case filter passed 347 cases and skipped one optional case.
`CapsuleCombatTests.FailedCapsuleSettlementRollsBackBodyTrainingHealthPaymentAndNotifications` failed its resident
training-queue assertion at the same line on both the worktree and baseline `7eb62ab9`.

**Live acceptance.** Not performed; agent client testing is disabled.

## Bulk target unlock

Build 3662168's `eve/client/script/parklife/targetMgr.pyj`, `TargetMgr.UnlockTargets` at offset 30, passes a Python list
from `targetsByID.keys()` to `dogmaIM.RemoveTargets` and discards the reply. Eden validates the entire list before
dispatching through the existing ship or controlled-structure target owner. Listed locks and scans use the same removal
and notification rules as single-target unlock. The call returns Python None. Duplicate IDs are safe to retry and
unlisted targets retain their locks. Pinned archive SHA-256 is recorded in the [route inventory](../client-routes/README.md).

EVE.js 261108.1 `services/dogma/dogmaService/targeting.js` (SHA-256 prefix `8ad39ae7bf26`) also uses the existing
target-removal path with source and target notifications. See [EVE University targeting](https://wiki.eveuniversity.org/Targeting).

## Historical player bounties

The pinned client still has the Bounty Office and `bountyProxy` calls. CCP suspended player bounty placement in 2020.
Eden keeps that behavior by default. Set `EDEN_HISTORICAL_PLAYER_BOUNTIES=1` on a resident host to publish
`hide_player_bounties=0` in the login challenge and `machoNet.GetGlobalConfig`.
[CCP Wanted Bounties](https://support.eveonline.com/hc/en-us/articles/203207722--Wanted-Bounties) ·
[CCP 2020 suspension](https://forums.eveonline.com/t/player-bounties-killrights-temporarily-disabled/273017)

Placements debit the pilot wallet and credit the target's escrow pool in the same resident action. Historical minima are
100,000 ISK for a pilot, 20 million for a corporation, and 100 million for an alliance. Only player owners can receive
placements. The combat report determines the payout and caps it at 20% of the victim's loss value. It drains the pilot,
corporation and alliance pools in that order. A player final blow receives the payout. A CONCORD final blow can credit
the highest player damage dealer in the same report. The wallet credit, escrow debit, hunter totals and saved combat
report commit together. Existing NPC bounty calculations and aggression rules continue to apply independently.
[CCP Retribution patch notes](https://www.eveonline.com/news/view/patch-notes-for-retribution-1) ·
[EVE University Bounty Hunting System](https://wiki.eveuniversity.org/Bounty_Hunting_System)

Build 3662168 `bountySvc.pyj` and `bountyWindow.pyj` consume placement history, per-owner pool rows, ranked search tuples,
and `(rows, fetchedAt)` leaderboard replies. Hunter rows carry `bountyHunterID`, `bountiesClaimed`, `numberOfKills`, and
`rowNumber`. EVE.js 261130.2 comparison uses `bountyProxyService.js` (`3a18873955e5`) and `playerBountyState.js`
(`0e4481391175`). Eden supports funded ship and capsule combat reports. Structure awards, self-destruct without a
combat report remain open. The [staff reimbursement command](#staff-reimbursement-of-retired-character-bounty-pools)
handles verified custody for terminally retired characters.

**Automated validation.** The focused `PlayerBountyTests.HistoricalBountiesFundNativeBoardsAndPayOnlyFromEscrowAcrossCheckpoint`
case passed. It verifies minimums, wallet conservation, ordered pilot and organization pool debits, native leaderboard
and placement rows, repeat loss rejection, and checkpoint recovery. The same case passed with the neighboring
`KillRightLifecycleTests`, `ShipKillMarkTests`, and `MachoNetReadTests`. All eight ran in 24.07 seconds after a
26.97-second build with zero warnings or errors.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Enable the historical mode, place a bounty from the Bounty Office, and verify the
kill report's payout and pool reduction after an eligible pilot loss.

### Player bounty cache control

`GetBounties` and `GetBountiesAndKillRights` share a bounded world cache of per-owner bounty pool replies. A read batches
missing owners into one resident lookup. Pool changes, character changes, and relevant corporation or alliance membership
changes invalidate the affected replies after commit. A read inside an open transaction stays local to that transaction.

The low game master role can call `bountyProxy.GMClearBountyCache()` while historical bounties are enabled. The command
clears the host's cached pool replies and returns Python `None`. The next lookup reads the authoritative pool. The wallet,
placement history and kill-right records remain intact.

Build **3662168** `svc_slash.pyj` (`c1dedbceb627`) exposes `/clearbountycache`. `bountySvc.pyj` (`efc3d0043769`) invalidates
local cached calls and invokes the argument-free proxy method. The cache uses Eden's resident read model. EVE.js **261130.2**
`bountyProxyService.js` (`3a18873955e5`) confirms the method name. CCP identified repeated client bounty lookups as the main
bounty-side performance cost. [CCP 2020 suspension](https://forums.eveonline.com/t/player-bounties-killrights-temporarily-disabled/273017)

**Automated validation.** The exact `NativeStaffBountyCacheClearRebuildsTheSharedReadWithoutChangingBalances` passed
in 13.20 seconds after a 28.53-second build. It checks a shared warm lookup, narrowly scoped invalidation, transaction
rollback, role and argument gates, and wallet and placement continuity. The native lookup performed zero SQL commands,
connections, and fitting calculations throughout the test. `PlayerBountyTests|KillRightLifecycleTests|ShipKillMarkTests|MachoNetReadTests`
passed all nine cases in 30.01 seconds after a 2.89-second build. Both builds had zero warnings or errors.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Run `/clearbountycache` under a low game master account with historical bounties enabled,
then reopen a wanted pilot's information to confirm the displayed pool matches the Bounty Office.

### Staff reimbursement of retired-character bounty pools

With historical bounties enabled, a selected low game master can run the stock `/reimbursebounties` command.
`bountyProxy.GMReimburseBounties()` accepts no arguments and returns Python None. Eden uses a finalized, retained
character-deletion record as evidence of permanent retirement. Pending deletions, player absence, and a corporation
or alliance identity do not qualify.

Eden accepts a retired pilot's complete pool only when its available cents equal the sum of the original placements,
each placement has exactly one matching debit in its funder's journal, and every funder still has an accessible pilot
wallet. A partial payout, missing debit or retired funder leaves that pool in custody. Each command processes up to
16 eligible targets with at most 128 placements per target. The wallet returns half of each verified placement rounded
down to cents, and the other half leaves the pool. The credits, original-placement references and zeroed pools commit
in one resident action. Pool and wallet reads update after commit. A retry sees zero eligible balance for a reimbursed
target. The existing world checkpoint persists the wallet and pool together.

CCP's historical Retribution policy returned up to half the bounty funding after long target inactivity. Eden uses
the policy for terminal retirement, where the host has authoritative lifecycle evidence. The native journal consumes
entry type **115** and parses the target owner from `OWNERIDS` as text. [CCP Retribution patch notes](https://www.eveonline.com/news/view/patch-notes-for-retribution-1) ·
[EVE University Bounty Hunting System](https://wiki.eveuniversity.org/Bounty_Hunting_System)

The pinned build 3662168 archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
`eve/devtools/script/svc_slash.pyj` (`c1dedbceb6272261fdb36b3f39e0480141db941ea87d27232248e6b88e12e1e4`)
and `eve/client/script/ui/shared/bountySvc.pyj` (`efc3d004376942ae9912fdec3c5998cbbf880677fb583233851daaa6827e8c9a`)
identify the argless call. `eve/common/lib/appConst.pyj` (`91fcb869cb6c9ef98ff32d807b947ccb6348b154f1a127239f273806cd3ae60e`)
and `eve/client/script/ui/shared/neocom/wallet/transactionsUtil.pyj`
(`6c8e8db63f7296fcb357bc2d51779d89f232933ec3b9f9414796c4fbe13d8d2e`) establish the journal format. EVE.js **261130.2**
`bountyProxyService.js` (`3a18873955e574c9d7618e30f879d0b608fddddc1678adab2fa6611aac354960`) returns None without
changing balances.

**Automated validation.** The exact `NativeStaffRefundsVerifiedUnspentRetiredBountiesAndRollsBackOnWalletOverflow` and
`NativeStaffReimbursementRequiresHistoricalMode` tests passed in 27.65 seconds after a 41.86-second build with zero
warnings or errors. They cover staff and feature gates, original debits, two verified funders, cents rounding, partial
and unmatched escrow, a matured but unfinished deletion, overflow rollback, online wallet updates, native journal
metadata and retry after checkpoint reopen. The isolated overlay used checkpoint `b176539a`. Development corrected
an array span overload in the resident journal predicate after the first runtime run.
The affected filter covered `PlayerBountyTests`, `NpcBountyJournalTests`, `CharacterDeletionTests` and
`MarketTests.NativeCallsReturnVersionedBooksAndNotifyWalletAndInventoryTogether`. All 28 cases passed in
47.24 seconds after a 1.52-second build with zero warnings or errors. Formatter, line-width and diff checks passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** On a private test world, fund a test pilot's bounty before retiring it, then issue
`/reimbursebounties` as a low game master and inspect the funder's journal and the retired target's empty pool.

## Native target locking, November 2, 2026

The pinned `eve/client/script/parklife/targetMgr.pyj` calls `dogmaIM.AddTarget(itemID)` and unpacks `(pending, targetList)`. True means that the client should wait for `OnTarget("add", itemID, reason)`; a false pending flag restores an existing lock immediately. `RemoveTarget`, `CancelAddTarget`, `GetTargets` and `GetTargeters` use the same selected pilot's connection. The target service accepts visible ships and asteroid-category objects, validates surface range and available target slots including pending scans, and rejects self, unavailable objects and attempts outside a live non-warping ballpark. Asteroid spawning and mining activation remain separate work.

Lock duration in seconds is `40000 / (scanResolution * asinh(signatureRadius)^2)`, using a monotonic clock and the server's one-second session tick. Repeated AddTarget requests retain the original scan start. The pinned Ibis has 27,000 m base range, 475 scan resolution, signature radius 52 and three hull target slots. Long Range Targeting and Signature Analysis add five percent per trained level to range and resolution. The pilot's limit starts at two, adds Target Management and Advanced Target Management levels, and is capped by the hull. The seeded pilot's level-II range and scan skills yield 29,700 m and 522.5 resolution, with approximately 3.55 seconds to lock an Ibis. [CCP target-lock formula](https://developers.eveonline.com/docs/guides/useful-formulae/#target-lock-time). Attribute and skill IDs come from the build 3662168 catalog and are named in the corresponding enums.

A scoped handler owns pending scans and completed targets. A shared lock graph carries only ship IDs across connections; each connection emits its own `OnTarget("otheradd"/"otherlost", shipID, reason)` notifications. Range loss or a missing target cancels the scan or drops the lock. Beginning warp or a gate jump, docking, and disposing the connection remove outgoing and incoming locks. No locks are saved in the world database. Flight visibility and transit status reuse the existing Destiny implementation checked against [Carbon Destiny revision 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp). The notification envelope and nested UserError encoding reuse the existing Carbon Blue codec.

Selecting another pilot also calls `bountyProxy.GetBounties(set(ownerIDs))`. The pinned `bountySvc` caches a list of
`(ownerID, bounty)` pairs with `targetID` and `bounty` fields on each row. The [historical player bounty option](#historical-player-bounties)
supplies the pool amount when enabled. The [kill-right routes](#character-kill-rights) supply the rights in Selected Item
and the character sheet.

**Live Windows clients.** Used a separate copy of the cargo/fitting test save. Selected Eden Pilot and checked **Ibis (Ibis)** in Inventory. Undocked Pilot and Wing at Jita IV – Moon 4 – Caldari Navy Assembly Plant. On Pilot, right-clicked Wing at 1,406 m and chose **Lock Target**. The client showed the targeting countdown, then a target portrait labelled **Eden Wing [SAK]**, **Ibis**, **1,406 m**. Wing's Overview showed the yellow targeted indicator on Pilot. Pilot's menu changed to **Unlock Target**; choosing it removed the portrait and cleared Wing's indicator. Reacquired Wing, then docked Wing through its native station menu. Pilot remained in space while Wing's Overview entry, selection and target portrait disappeared. The host recorded AddTarget, RemoveTarget and the docking transition. The corrected build produced no target-manager or bounty-service exception in either client's captured log.

**Automated checks.** Restore, build with zero warnings/errors, all 103 tests and formatting verification passed. Controlled-clock checks cover delayed completion, duplicate requests retaining their timer, cancellation, target disappearance before completion, slot consumption by pending scans, self and unavailable targets, docked and out-of-range rejection, skill-adjusted limits, both pilots' notifications, unlock, range loss, either ship's warp, docking, gate departure and disconnect cleanup. A protocol regression checks the bounty cache response and empty kill-right list.

## Combat calculation groundwork, November 2, 2026

A pure calculation layer now combines turret range and angular tracking penalties, evaluates shot quality from an explicit random draw, and applies the four damage types through shield, armor and structure. Each layer consumes only the raw damage needed to exhaust it before the remaining original damage mixture meets the next layer's own resonances. An intact immune layer stops damage; an empty immune layer does not. Damage and health inputs reject negative or nonfinite values.

The accuracy model is `0.5^(trackingPenalty² + rangePenalty²)`, with `trackingPenalty = angularVelocity * signatureReference / (tracking * targetSignature)` and `rangePenalty = max(0, distance - optimal) / falloff`. Zero tracking or falloff cannot produce NaN at their boundaries. The [CCP accuracy discussion](https://www.eveonline.com/news/view/upcoming-balance-changes) describes signature scaling and 50% accuracy at one falloff or matching angular/tracking velocity. It is historical context, not proof of the current server implementation. Eden's initial shot-quality model uses the same draw for hit selection and quality: a successful draw below 0.01 does triple damage, otherwise the multiplier is draw + 0.49. This RNG policy has not been verified against Tranquility's server.

Build 3662168 catalog type 3638, Civilian Gatling Railgun, belongs to Energy Weapon group 53 despite its name. It has a built-in charge (attribute 127, type 20132), a 2,000 ms cycle, 4,800 m optimal, 2,000 m falloff, tracking 500, signature reference 40,000 m, damage multiplier 1.25 and base damage 3 kinetic / 2 thermal. Named enums now identify the relevant weapon, skill, damage, resonance and effect IDs. These are definitions for subsequent integration; this milestone does not fit or activate guns, spawn NPCs, save combat damage, or pay rewards. It changes no Blue or Destiny wire formats; the existing Carbon references remain unchanged.

**Automated checks.** Restore, build with zero warnings/errors, all **158 tests**, and formatting verification passed. New tests cover resistance-aware overflow across three layers, fully resisted hits and misses, health fractions, invalid input, combined range/tracking penalties, and hit-quality boundaries. **Live acceptance:** no player-facing behavior changes in this milestone, so no combat action was performed in the client. Weapon effects, health updates and encounters still require native client acceptance after integration.

## Saved ship health, November 2, 2026

World version 18 adds `WorldShipHealth`, keyed by owned ship ID with shield charge, armor damage, structure damage and a Windows FILETIME. Missing rows mean an undamaged hull; migration grants no damage, repairs, equipment or ISK. Armor and structure store damage amounts so changing maximum HP through skills retains existing damage. Shield charge uses the same elapsed-time curve as capacitor, now shared through `ChargedResource`. Reads do not repeatedly save recharge or heal armor/structure. The internal damage primitive participates in its caller's world transaction and is not exposed as a client RPC. Destruction, weapon activation, repairs and NPC attacks remain separate work.

Defense attributes include Mechanics (3392), Hull Upgrades (3394) and Shield Management (3419), each adding 5% per trained level to structure, armor and shields. Shield Operation (3416) reduces shield recharge duration 5% per level. These use build 3662168's skill attributes and effects: Mechanics 251/392, Hull Upgrades 270/271, Shield Management 280/446, and Shield Operation 283/486. Hull resistances come from the pinned type's dogma attributes; omitted resonance values default to one while an explicit zero means immunity.

Native dogma priming now sends saved structure damage (attribute 3), armor damage (266) and current shield charge (264). `dogma/const.pyj` defines `dgmAttributesByIdx`: online at index 1, structure damage at 2, capacitor charge at 3, skill points at 4, armor damage at 5, shield charge at 6 and incapacitated at 7. `GetAllInfo.shipState` supplies those same saved values for the active ship, rather than hardcoded undamaged instances. Ship capacities retain the skill-adjusted values instead of being overwritten by raw hull data. Ballpark SetState/AddBalls include ship damage fractions; `eveInflight/damageStateValue.pyj` expects `((shieldFraction, tau), armorFraction, structureFraction)`. Tau is the recharge duration divided by five in milliseconds, and `dogma.const.dgmTauConstant=10000` converts FILETIME ticks to milliseconds for client interpolation. No ball byte layout changed. The pinned code.ccp SHA-256 and Carbon Blue/Destiny references remain those recorded above.

**Automated checks.** Restore, build with zero warnings/errors, all **164 tests**, and formatting verification passed. Coverage adds durable layer damage and shield recharge, clock rollback, invalid damage rollback, concurrent hits without lost updates, catalog immunity and skill modifiers, keeping damage on the original hull while boarding another, dogma and Destiny payloads, and version-17 migration retaining ships, items, wallet and capacitor. Existing migration fixtures now remove the newer health table when reconstructing their historical schemas.

**Live Windows client.** Used the Computer Use skill on isolated lab `health-20261102`, copied from the verified Venture save. The server migrated it to version 18. Added an explicit acceptance fixture for Venture 2000000000012: 75 shield charge, 100 armor damage and 100 structure damage at the current FILETIME. This was injected test damage, not a combat encounter. Selected Eden Pilot; Inventory retained **prospector (Venture)** and **71 Veldspar / 7.1 m³** in Mining Hold. The ship visibly burned in the hangar. Fitting's Defense section showed trained maxima of **247 hp shield, 192 hp armor and 230 hp structure** (that panel truncates). Undocked; the health tooltip rounded to **248 shield, 193 armor and 230 structure** maximum and showed **93 armor (48%)**, **130 structure (57%)** and **145 shield (58%)** while recharging. The damaged model burned in space.

Restarted both host and client on the final build. The Venture and ore remained present, with **93/193 armor (48%)** and **130/230 structure (57%)** unchanged. Shields had recovered to **213/248 (86%)** while offline and continued recharging. SQLite retained the same original damage row and timestamp; a read/restart did not rewrite it as full health. No ship-health, dogma or damage-state exception appeared in either client log. Optional external gateway features and the existing periodic ping service remain unsupported. Other hull switching and concurrent damage are automated checks; live damage from weapons, NPC retaliation, destruction and rewards are not yet implemented.

## Persistent belt NPC contacts, November 2, 2026

World version 19 adds `WorldNpc`: durable NPC ID, belt/system/type, position, shield charge, armor/structure damage, health timestamp and an optional defeat timestamp. Eden's initial placement policy creates one catalog **Guristas Rookie (30380)** 3,500 m along X from each Perimeter (30000144) belt anchor. Guristas corporation 1000127 owns them. These are local encounter placements, not catalog spawn tables or a reproduction of high-security belt aggression. Concurrent readers serialize initialization through a world transaction and keep the same IDs. Reconnect does not heal armor/structure, replace defeated rows or pay ISK. Shield recharge advances from the saved timestamp. Movement, attacks, defeat/respawn lifecycle, wrecks and rewards still require integration.

The pinned type is group **286 Minor Threat**, category **11 Entity**, with 1,500,100 kg mass, 50 m radius, 440 m/s maximum speed, 20 shield, 15 armor, 20 structure, 33 m signature and 2,000,000 ms shield recharge. Shield/armor resonances are EM 0.7, explosive 0.8, kinetic 1 and thermal 0.9. The type omits agility and its catalog default is zero; the stationary free ball uses an explicit local inertia of 1 pending NPC movement. Build 3662168's `entityShip.pyj.LoadModel` reads `gfxTurretID` and `entityMissileTypeID` from godma's local type catalog. Its `FitHardpoints` fits the entity turret and keys it by the NPC's own ball ID. Eden sends entity slim items with catalog type/group/category, NPC corporation owner, name, null character ID and an empty player-module list.

NPCs use local free-ball STOP records, with mass, corporation, maximum velocity, zero current velocity, agility and formation fields, rather than rigid global celestial records. The existing full-state stream framing follows [Carbon Destiny Thunkers.cpp at 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp), particularly its old-style free-ball arguments and AddBalls loading. The pinned client's EntityShip handling supplies model behavior; Blue serialization continues to use the previously recorded Carbon Blue revision. The code.ccp SHA-256 is unchanged.

Snapshots include NPC slim items and health fractions; streamed AddBalls/RemoveBall add and unload nearby contacts at 250 km without replacing the whole ballpark. Only contacts in the pilot's current system and visibility range can be targeted or named through GetMultiLocationsEx. Native target locks use catalog signature and the existing scan-time, range and target-limit checks. Leaving visibility clears the lock. CmdFollowBall now accepts a visible NPC for Approach/Keep at Range. A live check exposed the belt marker being treated as solid: belt anchors are now nonmassive in the wire record and excluded from server collision/recovery tests. Asteroid rocks, stations and other solid catalog bodies keep their existing behavior.

**Automated checks.** Restore, build with zero warnings/errors, all **171 tests**, and formatting verification passed. New coverage checks shared persistent identity across simultaneous loads and restart, correct catalog stats, retaining damage and defeated entries, free-ball/slim/health wire fields, native lock completion and removal, entering visibility without replacing the ballpark, following across a virtual belt marker, and version-18 migration retaining saved ship health. Existing historical migration fixtures remove the newer NPC table before reconstructing older versions.


**Live Windows client.** Used the Computer Use skill on isolated lab `combat-20261102`, copied from the undamaged verified Venture save. Selected Eden Pilot and checked Inventory: **prospector (Venture)** with **71 Veldspar / 7.1 m³** in Mining Hold. Undocked and warped to Perimeter II – Asteroid Belt 1. The Mining Overview showed one red **Guristas Rookie**, settling at **4,721 m** after warp coast-down. Its selected-item panel displayed the catalog's **3,000 ISK bounty**. Lock Target completed and showed its portrait, **[G]** corporation ticker and full health rings. Look at rendered the native Rookie ship model. No firing or bounty payment occurred.

The first Approach stopped at **3,451 m** against the invisible belt marker. After the marker collision correction, rebuilt and restarted host/client. The same NPC returned at the saved position, with no duplicate; Approach crossed the marker and closed to about **100 m**. SQLite retained exactly three NPC IDs, **4000040009232**, **4000040009245** and **4000040009249**, one for each Perimeter belt. The active Venture, its ore and **1,000,000 wallet cents** remained unchanged.

For a separate health-display check, stopped both processes, set the first NPC to **10 shield charge, 5 armor damage and 5 structure damage** at the current FILETIME, and restarted on the final build. This was an explicit damage fixture, not a weapon hit. The same Rookie appeared near the ship, visibly burning; locking it showed partially depleted health rings. The save retained the fixture's damage and all three IDs. No NPC model, AddBalls, targeting, naming, godma or damage-state exception appeared in the final client log. Optional gateway features and the existing ping service remain unsupported. Streaming out of range, concurrent pilots and defeated-row preservation have automated coverage; the live run used one client. Actual combat and earned bounty acceptance remain outstanding.

## Civilian weapon firing, NPC destruction and bounties, November 2, 2026

World version 20 adds `WorldWeaponCooldown` and `WorldNpcBounty`. Migration grants one Civilian Gatling Railgun to each existing pilot at the active ship's saved station, retaining inventory, wallets, health, capacitor and NPC records. Newly created pilots receive the same gun with their starter miner. This universal gun grant is explicit Eden policy; race-specific civilian equipment and replacement corvettes remain separate work. Type **3638** is unpublished and has no market group in this catalog, so this milestone exposes the owned item through Inventory rather than fabricating a market listing.

The pinned catalog defines Civilian Gatling Railgun as **Energy Weapon group 53**, with required Gunnery I, effect **10 `targetAttack`**, built-in charge **20132**, 2,000 ms base cycle, 4,800 m optimal, 2,000 m falloff, tracking 500 and signature reference 40,000 m. It deals 3 kinetic and 2 thermal damage with a 1.25 multiplier, costs 1 GJ, and uses 4 CPU and 6 power grid. Despite its name, its requirement does not select Small Hybrid Turret bonuses. Catalog effects 414/582, 290, 2847, 587, 287 and 298 select Gunnery/Rapid Firing cycle reductions, Sharpshooter optimal, Motion Prediction tracking, Surgical Strike damage, Controlled Bursts capacitor reduction and Trajectory Analysis falloff. The fitting preview and firing calculation share these adjusted attributes. Other civilian guns and ammunition-fed weapons are not enabled yet.

One selected-pilot handler owns `dogmaIM.Activate` and `Deactivate`, dispatching `miningLaser` and `targetAttack` to their scoped cycle controllers. A turret shot is resolved at activation, after checkpointing motion and checking a completed visible NPC lock. Repeat cycles use the session clock; they do not catch up missed offline cycles. Manual deactivation stops after the paid cycle. A saved UTC cooldown prevents reconnects from firing the same module early. The server checks ownership, online state, fitted high slot, required skills, active ship, system, targeting range and capacitor. Accuracy uses surface range and transverse angular velocity against the stationary target; resistance-aware overflow retains the original damage mixture between layers. Shot-quality randomness remains the documented initial Eden model, rather than a claim about Tranquility's private server RNG.

Each shot atomically spends the shared ship capacitor, saves the module cooldown and applies NPC shield, armor and structure damage. The fatal shot also records destruction, increments the wallet in integer cents and inserts a bounty row with a unique NPC identity. A competing shot cannot pay the same bounty twice; overflow rolls back damage, resources, cooldown and payment together. Defeated rows remain durable. The local encounter policy creates a replacement with a new AUTOINCREMENT identity after **600 seconds**, without resetting the defeated row or its payment.

Wire behavior was checked against build 3662168's `eve/client/script/remote/michelle.pyj`, `damageStateValue.pyj`, weapon effects and wallet formatters in `code.ccp` (SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`). `ClientBallpark.OnDamageStateChange(shipID, damageState)` is a **Destiny action**: it stores the state with the simulation timestamp and notifies the health UI. Sending it through the ordinary notification service would bypass that ballpark owner. Hits therefore update health without replacing the entire ballpark. `RemoveBall(ballID, terminal)` sets the native explosion destruction effect when terminal is true. Weapon cycles pair `OnGodmaShipEffect` effect 10 with `OnSpecialFX` using `effects.Laser`, turret mode, the module/type IDs and its built-in charge. These Python callbacks extend the existing Destiny envelope; Carbon Destiny reference remains [revision 27ee40b](https://github.com/carbonengine/destiny/tree/27ee40b38a563d29054b32f64c3ebc87fabaec1f), and the unchanged Blue codec reference remains [revision af0d65b](https://github.com/carbonengine/blue/tree/af0d65b29f951260ea09140ca11adf5d40566997).

Build 3662168's `godma.OnDamageMessage` forwards a dictionary to `logger.AddCombatMessageFromDict` in `eve/client/script/ui/shared/uilog.pyj`. Health updates and turret effects alone do not create damage numbers. Eden now sends `OnDamageMessage` for each resolved shot with applied `damage`, integer `hitQuality`, `isBanked=False`, `attackType='me'`, target ball ID, weapon type ID and a dogma-attribute damage dictionary for the native icons. The client localizes quality codes 0 through 6 and rounds the amount for display. The labels' damage bands follow Eden's initial shot-quality model. The session sends combat text before pending Destiny removals so the fatal hit can still resolve the NPC's slim item and name. Duplicate activation and manual deactivation do not create additional shot messages. A session-level regression test decodes the outgoing envelopes and verifies that the fatal message precedes terminal target removal.

The catalog's Guristas Rookie bounty is **3,000 ISK**. Successful kills send `OnAccountChange('cash', pilotID, balance)`. The personal `account.GetTransactions` journal uses entry type **85 Bounty Prizes**, payer **CONCORD 1000125**, recipient pilot and the solar-system ID as the reference argument. The pinned `walletEntryFormat.pyj` formatter resolves that argument as a location; individual bounty type 17 uses a different argument meaning. Eden pays immediately per kill with no fleet sharing or bounty tax. This is local policy, not Tranquility's payout aggregation schedule.

**Automated checks.** Restore, build with zero warnings/errors, all **184 tests**, and formatting verification passed. Added coverage checks native activation and journal shapes, cycle-start damage, repeat/stop and target-loss behavior, restart cooldowns, range misses, angular geometry, gunnery modifiers, capacitor rejection, ownership/online/skill/system/space restrictions, no player targeting, one payment under competing fatal shots, atomic wallet-overflow rollback, terminal removal, delayed replacement identity and migration without repeated grants. Existing mining, fitting, fleet, market and reprocessing tests continue to run with both starter items.

**Live Windows client.** Used the Computer Use skill with an isolated copy of the verified Venture save, allowing migration from version 17 to 20. Selected **Eden Pilot**, checked **prospector (Venture)** in Inventory with its saved **71 Veldspar** in Mining Hold, and fitted the granted railgun through **Fit to Active Ship**. The native Fitting view showed both the Miner I and civilian gun online, **3.7 dps**, 224/288 CPU and 46/54 power grid. Undocked, warped to Perimeter II – Asteroid Belt 1, locked the Rookie at **4,721 m** and pressed **F2**. The gun's active indicator and target weapon icon appeared; repeated shots visibly reduced the target's health rings. The Rookie then disappeared from Overview and the target area, and the gun stopped. My Wallet increased from **10,000 to 13,000 ISK**. Transactions showed one **Bounty Prizes** row for **3,000 ISK**, balance **13,000 ISK**, and the native description “Eden Pilot got bounty prizes for killing pirates in Perimeter.” SQLite independently retained one bounty, a fully destroyed original NPC, the other two undamaged NPCs and the same fitted online gun. No relevant godma, effect, damage-state or wallet exception appeared in the client log. Restarted both host and client against the same save: Inventory retained the active Venture and 71 Veldspar, the HUD retained both fitted modules, My Wallet retained 13,000 ISK and its single bounty entry, and the defeated Rookie remained absent before its respawn delay. At Perimeter VIII – Asteroid Belt 1, locked the second Rookie at 2,775 m and selected Look at before firing. A weapon beam, bright impacts, fire and smoke rendered on its hull as the health rings fell. It was then removed and the camera returned to the Venture. The brief transition did not establish a separate explosion animation. The saved wallet reached 16,000 ISK with two distinct bounty rows. The first belt later received a replacement with a new ID after its delay; that replacement was initially confirmed in persistence rather than the client. These two kills preceded the damage-message correction, whose live verification is recorded below. NPC retaliation, player destruction/recovery, wrecks and loot remain unimplemented.


**Damage-message and mining follow-up.** After adding the separate combat event, restarted both processes and locked the replacement Rookie at Perimeter VIII. Native blue damage popups appeared with amounts including **9** and **4**, kinetic/thermal icons, the target name and localized quality text such as **Smashes**, **Penetrates**, **Hits** and **Glances Off**. The pilot confirmed the messages worked. The replacement died and the wallet reached **19,000 ISK** with a third bounty for its distinct saved identity. No combat-message formatting or missing-target exception appeared. The continuing green ring in the reported screenshot was identified by its tooltip as **Miner I (F1)**; it was collecting Scordite, while the railgun to its right was inactive. No weapon-stop code change was made for that observation.

The pilot also reported missing mining feedback. The native Log and Messages settings already had **Mining Messages** checked. Added notification-name tracing, restarted the host and client, locked Scordite at **4,859 m** and activated Miner I. A full cycle increased Scordite from **1,354 to 1,515** and the native log displayed **You mined 161 units of Scordite**. The host trace showed `OnItemChange`, `OnOreMined` and the cycle effect notifications. The pilot then confirmed the mining messages were working. The existing `OnOreMined` payload was retained; the earlier session's missing display was not isolated to a reproducible server defect. Restore, build, all **184 tests** and formatting verification passed on this build. The new trace records event names without notification contents.

## Rookie retaliation and capsule escape, November 2, 2026

World version 21 adds `WorldNpcAggression` and `WorldShipLoss`, without granting items, repairs, skills or ISK. The aggression row has one NPC identity, one target hull, a saved next-shot deadline and optional last-shot time. Eden's initial AI retaliates against the first player to fire on a surviving Rookie; another attacker does not steal that target. Merely arriving does not aggress. The pinned Guristas Rookie type supplies attack range **247 = 3,125 m**, minimum reaction delay **475 = 7,500 ms**, cycle **51 = 2,500 ms**, optimal **54 = 500 m**, falloff **158 = 3,000 m**, tracking **160 = 0.365**, signature reference **620 = 40 m**, graphics turret **245 = 562**, and **2 kinetic + 2 thermal** damage with multiplier **64 = 0.625**. This uses the catalog's minimum delay rather than reproducing a private server AI delay distribution. NPCs remain stationary; pursuit and autonomous aggression are separate work.

NPC shots use the existing Eden accuracy/quality model, relative angular velocity, trained target defense, layer resonances and shield recharge. Ibis shield role effects **5008, 5009, 5011 and 5012** multiply shield resonances by attribute **1829**, whose -8 percent value produces a 0.92 multiplier. Impairor armor resistance uses the corresponding rookie attribute **1825**. These bonuses are multipliers on damage taken, not flat resistance points. The saved shot deadline advances from the current tick, so overdue cycles do not burst. A world transaction serializes competing NPC ticks, damage and fatal loss. Leaving attack range, warping, docking, disconnecting or defeating the NPC ends aggression. Reconnect clears stale aggression; a new player attack is required. Capsules are not NPC targets in this initial policy.

A fatal hit inserts a unique loss record with pilot, original hull identity/type/name, attacker, system, position, time, replacement capsule ID and an inventory manifest. The same transaction creates catalog Capsule **670 / group 29** at the saved ship position, changes the active hull, and removes the destroyed ship plus its fitted, cargo and mining-hold items. Armor/shield/energy state and module cooldowns cascade with the lost hull. The pilot's wallet, skills, hangar and other ships are retained. Eden currently consumes all contents of the lost hull; wrecks, salvage, loot rolls, insurance and native killmail records are not yet implemented. The manifest is a durable audit of that loss, not recoverable inventory. Failed capsule creation rolls the whole loss back. A competing fatal tick cannot create a second capsule or loss row.

The pinned client `entityShip.FitHardpoints` keys NPC turrets by the NPC ball ID. NPC `OnSpecialFX` therefore uses that ID as both source and module, the catalog graphics turret type, no charge, and `effects.Laser`. Saved last-shot data lets observers receive the active beam. Incoming `OnDamageMessage` uses `attackType='otherPlayer'`, the NPC `source`/`attackerID` ball ID, and `owner=(UE_TYPEID, npcTypeID)`. `uilog.AddCombatMessageFromDict` selects received-damage localization, whose owner field requires that typed NPC name. `eveexceptions.const` defines UE_TYPEID as 4. Omitting owner leaves unresolved localization placeholders even though damage numbers appear. `OnDamageStateChange` updates the ship's health rings, while dogma attribute updates retain matching shield charge, armor damage and structure damage.

For loss, the session stops active mining and weapons, loads the capsule with AddBalls and removes the old hull with terminal=True before sending the `shipid` delta. `gameui._HandleSessionChangeInSpace` can adopt a loaded new ship as ego, or wait for its ball if the simulation update is delayed. The existing ballpark is retained through this transition. Targeting sends explicit `OnTarget('lost')` for pending/completed outgoing locks and `OnTarget('otherlost')` for incoming locks before forgetting the old hull. Clearing shared server edges alone left the client's portrait and targeted indicator visible after ejection. Other pilots receive terminal removal of the lost hull, the capsule addition and streamed health changes. Fatal text precedes the Destiny removal, including when the current client RPC is rejected. The source build/hash and Carbon Blue/Destiny revisions remain those recorded in the preceding sections.

**Automated checks.** Restore, build with zero warnings/errors, all **202 tests**, and formatting verification passed after the incoming-message and lock-clear fixes. Coverage includes reaction delay, no aggression on arrival, first-attacker retention, range/docking disengagement, durable cooldowns without overdue bursts, corvette role resistance, serialized competing shots, one atomic loss/capsule, consumed fitted/cargo items, retained wallet, capsule-creation rollback, migration without grants, restart and corvette recovery. Handler/session checks cover both directions of lock removal, stopped weapons, observer health/removal, localized incoming-message fields, capsule AddBalls before terminal removal and the ship delta, including a rejected concurrent RPC.

**Live Windows client.** Used the Computer Use skill on isolated lab `retaliation-20261102`, copied from the verified recovery save. Selected **Eden Pilot** and checked active **Ibis (Ibis)** in Inventory. Moved **2,200 Tritanium / 22 m³** into its cargo. Fitting showed both civilian modules online, **3.7 dps**, stable capacitor, **833 EHP**, and shield resistances **8%, 27%, 45%, 54%**. Undocked, warped to Perimeter II - Asteroid Belt 1, kept the Rookie near 1 km and fired. Arrival alone had created no aggression or damage. At normal catalog damage, an incoming beam and declining shield ring appeared; stopping the player gun did not stop the live NPC's retaliation. The initial red text had unresolved owner placeholders, which the typed owner field corrected.

At the pilot's request, accelerated destruction using **100 times NPC damage** in a separate physical copy of this lab's catalog: only type 30380's damage multiplier changed from **0.625 to 62.5**. The normal catalog was independently checked to remain **0.625**. Player weapon damage and ship health were not artificially changed. On the corrected message build, red popups included **186 from Guristas Rookie - Penetrates** and **117 - Glances Off**. The first loss removed Ibis **2000000000018**, its two fitted modules and 2,200 Tritanium; Inventory changed to **Capsule (Capsule)** with zero cargo capacity and no modules. The pilot confirmed ejection, but reported that both target locks remained. That observation led to the explicit lock notifications above.

Restart retained capsule **2000000000021**. The capsule's normal warp/dock path returned to Perimeter II - Moon 1, and the pilot manually boarded recovery Ibis **2000000000022**. Fitting again showed its online miner/gun, stable capacitor and 833 EHP. A second accelerated loss at Perimeter X - Asteroid Belt 1 then showed **CAPSULE EJECTED**, empty Capsule Inventory, no fitted modules, and immediate removal of both the target portrait and the NPC's targeted lock marker without reconnecting. Persistence retained exactly two losses, one capsule per lost hull, both lost kits in their manifests, no surviving aggression rows, and the unchanged **19,000 ISK** wallet. The Venture **prospector** and its **8,599 Scordite / 71 Veldspar** remained saved. No relevant damage-message, active-ship, target-event, capsule or removal exception appeared in the second-loss client log.

Stopped both processes, restored the lab catalog to the unchanged normal catalog and restarted the same save. Capsule **2000000000025** remained active at the saved belt position, with no target locks or resumed attacks. The pilot subsequently reported **"Recovery works I checked"**. Computer Use was stopped by the pilot, so that final recovery is maintainer acceptance rather than an additional agent-observed docking/boarding check. Multi-client observer behavior and other race recovery hulls have automated coverage or catalog support as described above, but were not separately exercised in this native run. Wrecks, loot, insurance, capsule combat and native killmails remain future work.

## Native station repair, November 2, 2026

The pinned `eve/client/script/ui/station/repairshop/base_repairshop.pyj` creates a `repairSvc` moniker with `(stationID, stationID, groupStation)`, calls `GetRepairQuotes(itemIDs)`, and submits `RepairItemsInStation(itemIDs, payment)`. Its quote response is a dictionary from each requested item ID to a list of objects with `itemID`, `typeID`, `groupID`, `damage`, `maxHealth` and `costToRepairOneUnitOfDamage`. The native window rounds each item's damage upward before computing its full price and offers a two-decimal ISK budget for partial ship repairs. The selected-pilot binding requires the current docked station and expires on departure. Pinned `appConst` defines **Repair Facilities service 13**, **Repair Bill reference type 15**, and **station group 15**. Catalog station operation services determine availability. The client build/hash and Carbon Blue/Destiny references remain unchanged; no wire codec or simulation format is added.

World version **22** adds `WorldRepairPayment`, retaining the payer, station and station owner, amount, balance, timestamp and a JSON audit of the armor/hull repaired per ship. Migration grants no money, health, equipment or skills. Quotes require owned assembled ships or supported modules in the current station; inactive hulls use their own catalog stats with the owner's trained skills. Eden does not yet simulate module heat/damage, so assembled modules quote zero damage. Structures, packaged items and inaccessible ships are rejected.

Eden's explicit initial price is **1 ISK per rounded armor-plus-hull damage point per selected ship**. This is local pricing policy, not a claim about Tranquility repair rates. Payment revalidates all items, service availability, damage and wallet in one SQLite transaction. A partial budget removes the same fraction of saved armor and hull damage from all selected ships. A fresh remaining quote rounds upward again. The debit is capped at the recomputed full bill, so a competing or repeated payment for a completed repair cannot charge twice. Insufficient funds reject the entire operation. Zero payment changes nothing. Shield snapshots/timestamps, capacitor, cargo and fitting are retained; natural recharge continues. The active hull receives armor/hull dogma updates and the wallet receives `OnAccountChange`. The personal journal combines saved market, bounty and Repair Bill entries with disjoint IDs.

**Automated checks.** Restore, build with zero warnings/errors, all **215 tests**, and formatting verification passed. Repair coverage checks nonmutating native quotes, partial rounding and layer proportions, full repair, retained shields/capacitor/inventory, restart and receipts, inactive hulls with trained health, zero/insufficient payments, concurrent stale payments, owned assembled modules, whole-batch ownership/location/service rejection, version-21 migration without repairs, selected-pilot binding and expiry, quote serialization, health/wallet notifications and Repair Bill journal fields.

**Live Windows client.** Used the Computer Use skill on isolated lab `repair-20261102`, copied from `recovery-final-20261102`. The normal catalog remained unchanged. This was an explicit artificial damage fixture on active Ibis **2000000000018**: **10.2 armor damage, 20.1 hull damage and 50 shield charge**, with a current shield timestamp. It was not weapon-earned damage. Migration from version 20 to 22 retained the ship, its kit, the Venture's ore and the 19,000 ISK wallet. Selected **Eden Pilot**, verified **Ibis (Ibis)** in Inventory, opened the station's crossed-tools **Repairshop** button, and requested the active Ibis quote. The other healthy Ibis correctly quoted zero. The damaged Ibis showed **307/339 HP, 9.2% damaged, 31 ISK**.

The pilot supplied/submitted the native payments while acceptance was in progress. After the first **14.99 ISK** payment, the agent observed the refreshed **322/339 HP, 4.7% damaged, 16 ISK** quote. The second payment was **16 ISK**. Persistence showed zero remaining armor/hull damage, exactly two receipts and **18,969.01 ISK**. The saved shield charge and timestamp were unchanged by payment. Opened My Wallet: both native **Repair Bill** entries displayed the localized description **Repair bill between Eden Pilot and Caldari Navy**. That panel truncates these small values to whole ISK (14 and 16, with a displayed 18,969 balance); SQLite retained the exact cents. Fitting retained the online miner and gun, **3.7 dps**, stable capacitor and **833 EHP**. Comparing the lab to its source confirmed all ship, item, pilot, skill and capacitor rows unchanged.

Restarted host and client on the same lab. Inventory retained the active Ibis; the wallet retained both bills and the same displayed balance. Reopened Repairshop and quoted the active Ibis: **0.0% damaged, Repair Cost 0 ISK**, no repairable rows and no Repair All button. The two receipts and zero saved armor/hull damage remained. No relevant repair, quote, wallet-formatting, account-change or health-attribute exception appeared in either client log. Native acceptance covered the active Ibis and maintainer-submitted partial/full payments. Multiple inactive hulls, service/location rejection and competing payments were covered automatically rather than repeated in the client. Module heat/damage, remote repair modules and player structures remain future work.

## Rookie wrecks and native looting, November 2, 2026

World version **23** adds `WorldWreck`: a separate identity, unique source NPC, owner/corporation, catalog wreck type, name, system/position and creation/expiry times. Fatal NPC damage, the saved defeat, bounty, wreck and loot all commit in the existing weapon transaction. The wreck ID occupies Eden's separate 8-trillion namespace and is derived from the never-reused source NPC ID. Migration does not backfill wrecks for earlier defeats. A new NPC replacement can leave its own wreck independently of the old NPC's two-hour wreck. The rows remain as an identity audit after expiry; expired, uncollected contents are removed lazily and cannot be accessed meanwhile.

Build 3662168's `client/types` record for Guristas Rookie **30380** supplies `wreckTypeID=26557`, catalog **Frigate Wreck / group 186 / category 2**, mass **10,000 kg** and radius **14 m**. Its appearance uses the pinned wreck model. The public catalog does not supply the server's random NPC loot table. Eden's explicit starter policy places **100 Tritanium (34)** in each new Rookie wreck; this is not a Tranquility loot claim. Only the credited killer has rights initially. Fleet sharing, abandonment/theft, salvage, wreck combat, randomized drops and player ship wrecks remain separate work. Existing player-loss manifests and full item consumption are unchanged.

Wrecks stream as non-global, nonmassive, interactive stationary free balls within Eden's 250 km visibility policy. The free-ball layout and AddBalls reuse [Carbon Destiny Thunkers.cpp at 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp), consulted again for the old-style mass/radius/velocity/agility arguments. Blue uses the previously recorded **af0d65b** revision. The pinned `spaceObject/wreck.pyj.Prepare` reads `launcherID`, looks up the defeated ship, adopts its rotation and arranges display after its explosion. Eden therefore adds the wreck before terminal removal of the NPC. Slim items include `launcherID`, name, owner/corporation, `isEmpty` and `lootRights=(ownerID, corpID, None, False)`. `michelle.Park.HaveLootRight` consumes that tuple; `OnSlimItemChange` updates empty markers without removing/readding the ball. Initial snapshots include existing wrecks; expiry streams ordinary removal.

Pinned `MenuSvc.OpenCargo` calls its native approach/navigation flow, then opens an `ItemWreck` inventory. `invCache.GetInventoryFromId` binds the container; `GetSelfInvItem` returns the ordinary inventory row and `List(flag=None)` returns contents. `invControllers.BaseCelestialContainer.LootAll` calls the active `ShipCargo.AddItems`, which uses inventory `Add` or `MultiAdd`; no new LootAll RPC is invented. `appConst.maxCargoContainerTransferDistance` is **2,500 m**. Each server read/transfer rechecks the owned current hull, system, unexpired wreck, rights and surface range; the protocol also rejects transfers in warp/transit. Transfers use the ordinary cargo hold, validate capacity before mutation and retain stack identity on a full move. Partial moves split quantity atomically. `OnItemChange` updates both container caches; a slim change marks the wreck empty. Bound wreck references expire on location changes. Names are available through the existing location lookup.

**Automated checks.** Restore, build with zero warnings/errors, all **226 tests**, and formatting verification passed. Added coverage checks persistent catalog wreck identity/content/rights, full and partial pickup without duplication, concurrent pickups, exact cargo capacity and rollback, ownership/ship/system/range/quantity rejection, expiry retaining collected cargo, native inventory binding/list/move/empty-slim notifications, complete free-ball bytes and loot fields, ordinary expiry removal, and migration without retroactive loot. Existing fatal-shot tests now assert one wreck/loot stack under competing killers, rollback of the wreck when bounty credit fails, and wreck AddBalls before terminal NPC removal.

**Live Windows client.** Used the Computer Use skill on isolated lab `loot-20261102`, copied from the repaired Ibis save at version 22. No new HP fixture or damage/catalog override was introduced. Selected **Eden Pilot** and verified **Ibis (Ibis)** with empty **0/125 m³** cargo. Undocked, warped to Perimeter II - Asteroid Belt 1, locked Rookie **4000040009250** at **4,732 m**, enabled the civilian gun's normal auto-repeat and fired with F2. Blue hit popups and hull fire appeared; the NPC disappeared and the gun stopped. The first saved wreck was **8000040009250**, with catalog type **26557**, name **Guristas Rookie Frigate Wreck**, the original NPC position and one **100 Tritanium** stack, item **2000000000021**. Its model rendered in space. One additional 3,000 ISK bounty raised the exact saved balance from **18,969.01 to 21,969.01 ISK**.

The maintainer approached/opened the wreck and transferred its contents during acceptance. The agent then observed **100 Tritanium / 1.0 of 125 m³** in the Ibis cargo, the selected wreck at **661 m**, and the wreck model beside the ship. The host trace recorded native `CmdFollowBall`, `GetInventoryFromId`, wreck `List`/`GetSelfInvItem`, ship `Add`, `OnItemChange` and the Destiny update. Reopened the wreck through Selected Item's **Open Cargo** control: its Inventory displayed **Nothing Found**, zero items and zero used volume. The General Overview showed the empty outlined wreck marker; the Mining preset hid wreck rows. Persistence retained exactly one new stack in cargo, no items in the wreck, one wreck and one additional bounty. All 15 pre-existing item rows were unchanged, and the Ibis retained zero armor/hull damage.

Restarted host and client on the same save. Inventory retained the Ibis and its **100 Tritanium / 1 m³**. The same empty wreck appeared in General Overview at **8 m**, and reopening it again showed **Nothing Found**. The saved stack identity, quantity, wreck, four total bounty records including the three inherited records, and **21,969.01 ISK** balance remained. No relevant wreck model, AddBalls, slim-change, loot/inventory or item-change exception appeared in either client log; the pre-existing optional PLEX gateway errors remained unrelated. The full pickup was maintainer input observed afterward, rather than an agent-submitted Loot All action. Partial quantities, capacity failures, expiry and competing pickups were automated coverage; they were not separately repeated in this native run.

## Player wrecks and surviving inventory, November 2, 2026

World version **24** allows each `WorldWreck` to reference exactly one defeated NPC or saved player `ShipLoss`, with a unique source and checked foreign keys. The upgrade preserves version-23 NPC wrecks and their existing item IDs. Earlier player losses remain historical: migration does not create wrecks or restore consumed contents. Player wreck IDs use a separate **10-trillion offset plus the lost hull ID**, including legacy seeded hulls. The wreck retains the lost hull's name, system/position, owner/corporation, catalog wreck type and two-hour expiry. Build 3662168's Ibis **601** specifies `wreckTypeID=26510`, **Caldari Rookie ship Wreck**, group **186**, radius **14 m**, mass **10,000 kg**.

Eden rolls an independent **50% survival chance per supported fitted module or whole cargo/mining-hold stack**, using two equally likely server RNG outcomes. [CCP's normal-loot explanation](https://www.eveonline.com/news/view/a-tale-of-two-reasonable-things) describes the 50% baseline; seasonal modifiers are not modeled. [CCP's ownership guidance](https://support.eveonline.com/hc/en-us/articles/115000597345-Container-and-Wreck-Ownership) assigns a player wreck to the lost ship's owner. Eden initially permits only that pilot to loot it; theft and fleet/corporation sharing remain unavailable. Rigs, nested containers, capsule loss, insurance and native killmails are outside the implemented item families.

The original item manifest is serialized before mutations. `ShipLoss.DroppedItemIdsJson` records the committed survivors independently of their later pickup or expiry. Survivors keep their item IDs, type, quantity and singleton state, move into the wreck as cargo, and become offline; all cooldowns from the old hull are removed. Non-survivors and the hull are deleted. Damage, cooldown, capsule, active ship, loss manifest, drop result and wreck changes share the fatal-shot transaction. Duplicate/concurrent ticks cannot create a second wreck or reroll a committed loss. Even a loss with no surviving contents leaves an empty catalog wreck.

The pinned `spaceObject/wreck.pyj.Wreck.Prepare` was checked again: it resolves `slim.launcherID` to the exploded ship and copies its rotation when a model exists. The fatal-retaliation handler now streams the wreck before adding the capsule and terminally removing the old hull. Observer refresh similarly adds wrecks before removing lost peer ships. This uses the existing free-ball, inventory and loot protocol, with no new codec. Client **3662168** / `code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, Carbon Destiny **27ee40b38a563d29054b32f64c3ebc87fabaec1f** and Blue **af0d65b29f951260ea09140ca11adf5d40566997** remain unchanged.

**Automated checks.** Restore, build with zero warnings/errors, all **230 tests**, and formatting verification passed. Added/extended coverage checks mixed/all/no surviving items, original slot/online state retained in the loss manifest, survivor identity and offline cargo state, removal of old module cooldowns, zero-capacity capsule pickup rejection, ownership, competing fatal ticks, capsule/wreck-definition rollback, restart without rerolls, recovery-hull pickup, wreck-before-hull-removal ordering for pilot and observer, and version-23 migration retaining NPC loot without inventing player drops.

**Live Windows client.** Used the Computer Use skill on isolated lab `player-wreck-20261102`, copied from the verified looting save at version 23. Selected **Eden Pilot** and verified active Ibis **2000000000018**, its online civilian kit and **100 Tritanium / 1 of 125 m³** cargo. The test used a separate physical catalog copy with the previously requested **100× NPC damage** override, **0.625 → 62.5**, while player damage stayed normal. No item-survival override or artificial hull damage was used. Disabled gun auto-repeat, locked the replacement Rookie **4000040009253** near **53 m**, and fired once. Incoming red damage messages appeared, the Ibis exploded, Inventory changed to empty Capsule **2000000000022**, both lock indicators cleared, and a **Caldari Rookie ship Wreck** appeared at the lost hull's position.

The saved wreck **12000000000018** used catalog type **26510** and name **Ibis Caldari Rookie ship Wreck**. This natural roll retained Civilian Miner **2000000000019** and Tritanium **2000000000021**, while railgun **2000000000020** was destroyed. Opened the wreck from the capsule: Inventory showed those two entries totaling **6 m³**. Warped/docked the capsule at **Perimeter II - Moon 1 - Caldari Navy Assembly Plant**, used **Board my Corvette**, verified replacement Ibis **2000000000023** in Inventory, undocked and warped back to the first belt. General Overview showed the same wreck near **3,699 m**. **Open Cargo** automatically approached and opened it. Pressed **Loot All**: both original items moved into the recovery Ibis, Inventory showed **6/125 m³**, and reopening the wreck showed **Nothing Found / 0 items** with the empty marker. These actions were agent inputs, not maintainer-submitted pickup.

Persistence retained one loss, the original three-item manifest and two surviving IDs, the assembled/offline miner in ordinary cargo, no old gun/cooldown, the unchanged **21,969.01 ISK** wallet and the Venture's **8,599 Scordite / 71 Veldspar**. The pre-existing NPC wreck also remained. SQLite integrity and foreign-key checks passed. During ejection the client logged two transient `holdTracker.BlinkAndUpdateIfChanged` errors while attempting to rebind Inventory for the already destroyed hull; the visible capsule, recovery and looting flow completed. That stale old-hull refresh is follow-up compatibility work. Optional gateway/standing errors also remain; there was no wreck preparation, loot transfer, singleton or empty-state failure.

Stopped the owned host/client, restored the lab's NPC damage multiplier to **0.625**, independently checked the normal catalog remained **0.625**, then restarted the same save. Inventory retained active Ibis **2000000000023** with its **100 Tritanium and Civilian Miner / 6 m³** cargo. Double-clicking the same player wreck in General Overview opened **Nothing Found / 0 items**. The saved two survivor identities, one loss, unchanged wallet and empty wreck persisted without another roll or grant. The restarted client logged no relevant wreck, inventory transfer, singleton or old-hull tracker exception. This native run covered an Ibis and a mixed natural drop result; other hull types, empty/all-surviving losses, observers and competing requests were automated coverage.

## Retaliatory NPC pursuit and return, November 2, 2026

Checked the same pinned build 3662168, script hash and catalog. Guristas Rookie **30380** has **37 / maxVelocity = 440**, **508 / entityCruiseSpeed = 220**, **416 / entityFlyRange = 1,250** and **247 / entityAttackRange = 3,125**, in metres/seconds as appropriate. Its minimum reaction delay remains **7,500 ms**. Eden retains first-attacker retaliation without arrival aggression; after the reaction delay the NPC follows toward the catalog's surface stand-off, continuing pursuit outside its weapon range. The weapon retains its own saved firing deadline and only fires inside attack range. Both NPC and player accuracy now use relative velocity rather than assuming the NPC is stationary.

Movement was checked against [Carbon Destiny Ballpark.cpp at 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp), especially `EvolveFollow` and `GotoThrust`. Follow chooses a point separated by both hull radii plus stand-off; thrust tapers within one tick's travel distance. The server uses player flight's exponential drag integration and retains velocity through turns. The Rookie has no positive agility override, so Eden explicitly supplies **agility 1**. A slow arrival ends within **25 m** at no more than **1 m/s**, preserving its actual position rather than snapping to the destination. That stopping tolerance and a **50 km leash from the NPC's home anchor** are local encounter policy, rather than extracted AI rules.

World version **26** adds named Idle/Pursuing/Returning state, three velocity components and `MotionAt` to each existing NPC. Existing identity, coordinates, health timestamps, defeated rows and firing deadlines remain intact. Movement has a separate clock from shield recharge; reads, pursuit and returns do not heal or reset the saved damage. Movement uses shared wall-clock second boundaries, so scheduling jitter does not skip steps. Ticks advance at most one second after a gap, and repeated or competing calls within the same second cannot move the NPC again. Disengagement on warp, docking, disconnect, capsule transition or leash loss returns the same surviving NPC toward its original belt placement. Defeated entries do not return or acquire a new bounty identity. No items, skills, ISK or health are granted by this migration.

Native snapshots and streamed additions now carry FOLLOW or GOTO free-ball records, velocity and speed fraction, with the existing STOP form for idle ships. Existing [Carbon Destiny Thunkers.cpp at 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp) confirms `FollowBall`, `GotoPoint`, `SetSpeedFraction` and `SetBallVelocity` signatures. Course and position changes stream through the existing Destiny envelope without replacing the ballpark. Ten-tick corrections bound client drift while moving. Player Approach refreshes a moving NPC's position instead of retaining the point where it was first selected. Blue serialization and its pinned revision are unchanged. Autonomous aggression, orbiting, obstacle avoidance and cross-grid pursuit remain separate work.

**Automated checks.** Restore, build with zero warnings/errors, all **300 tests**, and formatting verification passed. New checks cover delayed pursuit from beyond weapon range, catalog cruise speed and stand-off, continued aggression and eventual firing, competing movement ticks, scheduling jitter at shared-second boundaries, coasting through the exact return point without non-finite coordinates, bounded advancement after a day-long gap, clock rollback, damage/identity retention and stopped return, both turrets' relative velocity, FOLLOW snapshot fields and streamed return courses without SetState, player Approach following a changed NPC position, and version-25 migration retaining prior NPC damage and aggression deadlines. Existing docking/leash rejection, first-attacker, capsule, target-cleanup, bounty, ammunition and loss/drop tests continue to pass. Historical migration fixtures reconstruct the original NPC schema before testing each older upgrade.

**Live Windows client, first chase.** Used the Computer Use skill with an isolated backup of the verified normal-damage ammunition save (`npc-pursuit-20261102`), retaining the catalog Rookie damage multiplier **0.625**. Selected Eden Pilot and verified Inventory's recovered Ibis, recovered Civilian Miner and **100 Tritanium / 6 of 125 m³**. Disabled the gun's auto-repeat, warped to Perimeter II - Asteroid Belt 1 and found an idle Rookie at roughly **3.7 km**, beyond its attack range. Locked it and fired one Iron round: the magazine declined **18 → 17**, its shield ring lost health, and the player gun stopped. After the reaction interval the same locked ship closed toward **1,250 m**; Overview showed moving velocity and the distance settled around **1,224–1,232 m**. Incoming beams, shield impacts and red **1–2 damage** messages appeared. Chose the Navy Assembly Plant's Dock action: the target portrait cleared, incoming fire ended, and Overview briefly showed the returning NPC moving at **219 m/s** during departure. Docking completed with the same active Ibis and cargo. A read-only check found that same NPC within **0.42 m** of its original home, stopped with zero velocity and no aggression. Its stored shield charge (**8.275862036**), damage and health timestamp remained unchanged from the single player shot; return did not reset health or pay a bounty. Natural shield recharge continues through the existing health calculation.

**Final-build restart.** Rebuilt after the exact-home and shared-second regression checks, then restarted the same save. Read-only comparison retained every pilot, ship, item, wallet, skill, queue, cooldown, loss, wreck, bounty and NPC row across the restart. The client reopened docked with the recovered Ibis and its unchanged cargo; undocking showed **17 Iron rounds**.

Returned to the same belt at a **10 km warp offset**. The returned Rookie was idle at about **14 km**, retained visible shield damage, and did not renew aggression on arrival or target lock. Fired one more Iron round (**17 → 16**). Overview showed it accelerate to **219–220 m/s**, closing through **8.8 km** and **5.8 km** before entering weapon range. The locked portrait stayed present throughout. Incoming beams and red damage resumed inside range; it settled around **1,268 m / 0 m/s** after slowing and correcting its initial overshoot. Native miss feedback also appeared. Restored the gun's auto-repeat setting without firing, then chose Dock again; the lock cleared as departure began.

The longer return paused while all local pilots were docked; briefly undocked beside the station to resume the shared space ticks. NPC movement currently advances through connected space observations rather than a separate background AI scheduler, and never simulates an offline journey. Read-only comparison against the initial backup found exactly **two Iron rounds consumed / 16 remaining**, an unchanged **20,944.01 ISK** balance, unchanged pilot and hull identities, all other items, skills and queue rows intact, and no new loss, wreck or bounty. Saved weapon cooldown changes corresponded to the two actual shots. World version **26**, SQLite integrity and foreign-key checks passed. Captured client exception blocks contained no FOLLOW, GOTO, position/velocity update or ballpark decoding failure; optional gateway, cosmetic and PLEX services still report unsupported calls. Competing viewers, the 50 km leash, clock gaps, moving-target player Approach, and turret relative-velocity edge cases have automated coverage and were not repeated as native scenarios in this run.

The final read-only return check found the same surviving NPC **24.998 m from home**, Idle with zero velocity, no aggression, and the identical stored health and timestamp from the second shot. Redocked at the nearby station. The normal-damage save is left running with the recovered Ibis, unchanged cargo and **16 Iron loaded**, with auto-repeat restored (the menu now offers **Set Auto-Repeat Off**).

## Automatic belt NPC aggression

Idle Perimeter Rookies now detect eligible connected ships within **20 km surface distance**. Selection uses the closest ship, breaking equal-range ties by ship identity, and keeps that target until disengagement. An earlier player attack can still establish retaliation. Detection range, closest-ship selection, capsule exemption and the existing **50 km belt leash** are Eden encounter policy; the catalog does not supply a general belt guard's aggression range. Reaction uses Guristas Rookie **30380**'s pinned attribute **475 / entityAttackDelayMin = 7,500 ms**, shared with retaliation. It does not claim to reproduce Tranquility's private NPC AI.

The connection-owned shared-space samples admit only present ships outside warp/alignment and gate transitions, excluding capsules and destroyed hulls. The persistence operation rechecks the pilot/active-ship pair, current system, capsule group, saved position, surface range and belt leash. One transaction selects unoccupied idle NPCs and creates their existing aggression records. Competing clients cannot select a second target or reset a reaction/cycle deadline. A closer arrival or subsequent player shot retains an occupied NPC's target.

The existing pursuit, incoming target notifications, turret effects and damage pipeline perform the fight. Movement still follows Carbon Destiny **27ee40b38a563d29054b32f64c3ebc87fabaec1f**'s established Follow/inertia path; no new client RPC or movement record is introduced. Returning NPCs finish their journey before detecting again. Warp, docking, gate departure, disconnect and hull loss use the existing disengagement and target-lock cleanup. Reconnect clears the old fight; a guard can then return and acquire with a full new reaction interval, without offline shots or an overdue burst. World version remains **27**, without equipment, ammunition, SP or currency grants.

**Automated checks.** Restore, build with **zero warnings/errors**, all **339 tests**, and formatting verification passed. Eight new cases cover unprovoked detection and damage, minimum reaction timing without a player shot, deterministic nearest/tied selection with concurrent viewers, preserving an occupied target/deadline, mismatched or inactive pilot/ship pairs, docking, another system, capsules, surface-range boundaries, destroyed NPCs, completing return before reacquisition, first-attacker priority, invalid delay rejection, shared-space availability filters and native incoming-lock/warp cleanup. Existing pursuit, combat, loss and recovery tests remain green. Native observations follow separately.

**Live Windows client, November 2 local / November 3 UTC.** Used the Computer Use skill on a separate copy of the verified Orbit save (`npc-aggression-20261102`), retaining normal catalog Rookie damage multiplier **0.625**. Selected Eden Pilot and verified the active Ibis, retained Civilian Miner and **100 Tritanium / 6 of 125 m³** in Inventory. Undocked and chose **Perimeter II - Asteroid Belt 1 → Warp to Within 0 m** from the native celestial menu. Left Selected Item empty, did not lock the NPC, and kept every module inactive.

The arriving Rookie first appeared beyond four kilometres, then showed a yellow incoming targeted indicator and closed at **206 m/s** through **3,139 m**. It changed to the red incoming indicator, played beams and shield impacts, and showed red messages naming Guristas Rookie, including **2 damage / Smashes** and **5 damage / Wrecks**. Range settled around **1,237–1,238 m**. The Ibis had no NPC portrait lock and its gun remained inactive with **114 Iron rounds**. A read-only snapshot confirmed the same NPC **4000040009254** targeting the existing Ibis **2000000000023**, saved incoming-shot/cooldown state and shield damage without a player weapon cycle.

Chose **Dock** on the Navy Assembly Plant. Incoming targeting and fire ended during departure; a read-only check found no remaining aggression record and the same NPC returning at about **220 m/s**. The Ibis docked with its original cargo. Restarted both host and client there. Every world row matched the stopped snapshot, including inventory, health, NPC identity/state, wallet, skills, cooldowns and the completed manufacturing job. The client returned docked with the active Ibis and original cargo. The second visit checks fresh detection after that return and restart.

Undocked and returned to the same belt, again without selecting, locking or shooting the Rookie. It reacquired the same Ibis, approached and resumed incoming beams, hits and misses. The native gun count remained **114**, and the saved aggression had a fresh shot/cycle timestamp for the same NPC identity. Chose Dock again; targeting and fire ended, and the Ibis returned to **Perimeter II - Moon 1 - Caldari Navy Assembly Plant** with its original cargo. The acceptance save is left running there, docked with Inventory open.

The final read-only comparison found only NPC movement and incoming ship-health changes. Every item, loaded round, fitting state, wallet/market row, pilot skill/history/queue row, player module cooldown and manufacturing job matched the starting save; wallet remained **18,944.01 ISK**. NPC identities and saved shield/armor/structure damage were retained, and no aggression remained after departure. Schema **27**, SQLite integrity and foreign-key checks passed; server error output was empty. Competing multiplayer target selection, capsule exclusion, range boundaries, gate availability and the exact minimum-delay boundary have automated coverage; this native run verified single-pilot unprovoked aggression, disengagement, restart and repeat acquisition.

## NPC combat orbiting

Rookies now approach distant targets, then enter Orbit inside the pinned **665 / entityChaseMaxDistance = 1,875 m** surface range. Orbit aims at **416 / entityFlyRange = 1,250 m**, using **508 / entityCruiseSpeed = 220 m/s** against **37 / maxVelocity = 440 m/s**. If the target pulls beyond **247 / entityAttackRange = 3,125 m**, the NPC resumes pursuit. The two thresholds provide hysteresis so small radial overshoots do not repeatedly toggle modes. Using these catalog values as AI transition thresholds is Eden policy, not a claim about Tranquility's private decision logic. Rookies retain the existing positive-agility fallback because this type has no positive catalog override.

NPCs and players share the pure legacy Orbit steering adapted from Carbon Destiny **27ee40b38a563d29054b32f64c3ebc87fabaec1f**. The helper takes the target position and center radius, which includes surface range and both object radii. NPC combat receives the connection's shared Destiny stamp, so the precessing plane uses the same clock as native Orbit. Motion retains inertia and velocity through approach/orbit transitions and continues during the weapon's cooldown. One persisted wall-clock movement step prevents competing viewers or a late callback from moving the NPC twice or running an offline journey. [Carbon Orbit steering](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp) · [Native mode definitions](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/IDstConstants.h) · [Carbon license](../carbon-license.md)

Saved navigation adds the named **Orbiting** state to the existing integer field. Contacts and native joining streams carry Orbit mode **4**, target identity and float range; ongoing updates use **Orbit** or **FollowBall** as the AI changes course, without replacing the ballpark. The existing relative-velocity accuracy calculation uses the actual orbit velocity for both player and NPC turrets. Lost aggression, warp, docking, disconnect, leash escape and hull loss return the same NPC toward its anchor. Schema stays **27**; this introduces no new tables, equipment, SP, ammunition or economic grants.

**Automated checks.** Restore, build with **zero warnings/errors**, all **346 tests**, and formatting verification passed. Seven new cases cover movement between weapon cycles, sustained tangential orbits under catalog inertia/cruise, moving-target hysteresis with velocity continuity, observer commands and exact joining-stream Orbit bytes, competing/late ticks without duplicate movement or shots, saved orbit geometry and orphan-aggression return, coincident geometry and invalid thresholds. The pursuit test now checks transition into sustained Orbit; the published Carbon trajectory and all prior player-flight, combat, loss, recovery and aggression tests still pass. Native observations follow separately.
**Live Windows client, November 2 local / November 3 UTC.** Used the Computer Use skill on `npc-orbit-20261102`, a separate copy of the verified aggression save, with normal Rookie damage multiplier **0.625**. The first client hung while loading the station; restarting that client loaded the same save normally. Selected Eden Pilot, verified the active Ibis and its Civilian Miner plus **100 Tritanium / 6 of 125 m³** in Inventory, undocked and warped to **Perimeter II - Asteroid Belt 1**. Left the gun and every other module inactive, without locking or shooting the Rookie.

The Rookie acquired the Ibis and closed from about **4 km**. It then circled the stationary ship: Overview showed **1,453 m / 208 m/s / 8.23 angular**, followed by **1,423 m / 214 m/s / 8.66 angular**. Its position around the ship changed while incoming beams, shield impacts, red damage messages and miss messages continued. Read-only snapshots confirmed saved **Orbiting**, a changing tangential velocity and the same NPC **4000040009254** targeting Ibis **2000000000023**. The player gun retained **114 Iron rounds**.

Chose **Keep at Range → 5,000 m** on the Rookie. The Ibis accelerated to **334 m/s**; around **4.7 km** the NPC followed at **219 m/s**, its angular motion fell to **0.02**, the incoming indicator became yellow and incoming fire stopped. A read-only snapshot confirmed **Pursuing**. Pressed the HUD Stop control. The Rookie closed, resumed incoming fire and re-entered **Orbiting**, with Overview showing **1,500 m / 211 m/s / 7.02 angular** while the Ibis coasted to rest. Chose **Dock** on the Navy Assembly Plant. Aggression cleared and the same NPC entered **Returning**, retaining its saved damage and moving toward the belt anchor.

The Ibis docked at **Perimeter II - Moon 1 - Caldari Navy Assembly Plant** with its original cargo. Restarted both host and client on that save and verified the docked active Ibis and cargo again. Every world row matched the stopped snapshot, including the same NPC's returning position and velocity; no offline movement or aggression appeared. The acceptance save is left running there, docked with Inventory open.

The final comparison against the starting save found only NPC movement and incoming ship-health changes. All items and **114 loaded rounds**, fitting state, **121 pilot skills**, history/queue, module cooldowns, wallet/market records and the delivered manufacturing job remained identical. Wallet stayed **18,944.01 ISK**. NPC identities and shield/armor/structure damage were retained, and no aggression remained. Schema **27**, SQLite integrity and foreign-key checks passed, and both server error logs were empty. Joining-stream bytes, competing viewers, exact threshold boundaries, coincident geometry and losing an orbit's aggression have automated coverage; this native run verified approach, sustained circling, pulling away, pursuit, returning to Orbit, docking and save restart.


## Combat anomaly foundation (November 8, 2026)

Perimeter exposes one shared Guristas Hideaway Observation Post (dungeon 2134). Its scanner contracts are
`scanMgr.SignalTrackerRegister`, location-bound `GetSystemScanMgr().GetFullState()`, `OnSignalTrackerFullState`
and `OnSignalTrackerAnomalyUpdate`. Full state contains anomalies, signatures, static sites and structures,
in that order. Anomaly records supply instanceID, position, targetID, difficulty, dungeonID, archetypeID,
dungeonNameID, factionID, scanStrengthAttribute and allowedTypes. The native anomaly adapter supplies full
signal strength. Overlay item warps and fallback scan-ID warps resolve the active site in the current system,
then use existing point warp and landing range rules. Replaced identities are rejected.

Schema 109 saves identity, coordinates, wave and replacement deadline. NPCs save site membership through
EncounterId and the Anomaly anchor kind, plus home coordinates. Arrival within 100 km activates one initial
group. The last kill advances the wave in the existing damage/bounty/wreck transaction. Four ordinary groups
complete the site. Its replacement appears on the first read at or after ten minutes. Wrecks retain their
normal independent lifetime. Warm scanner reads and distant arrival checks use the shared cached view.

Catalog evidence is build 3662168 dungeon 2134, room 19217, entry object 851072 and spawner 851073.
The visible room landmark is radio telescope type 70824. Invisible spawners, audio emitters, clouds and
asteroid environment assets require other client adapters. Run this read-only coverage audit from the root:

```powershell
python tools/Audit-CombatAnomalies.py --catalog "$env:LOCALAPPDATA/Eden/catalog.sqlite" --output artifacts/combat-anomaly-coverage.json
```

The verified counts are 325 variants, 243 English names, 325 resolved entries, 258 single-room and 67
multi-room variants, 255 with NPC groups, 229 with triggered groups, 185 with objective links and 1,081
unresolved NPC group IDs. The optional `--fixture` argument exports the selected room, four Pithi types,
and their dogma, missile and wreck dependencies into CombatAnomalyCatalog.json.

The ordinary roster reconstructs the [Observation Post player report](https://eve-survival.org/?wakka=GuristasHideaway),
last edited October 6, 2015. Groups alternate Arrogator/Imputor and Infiltrator/Invader, with 1-2 ships in
the first two groups and 2-3 in the last two. Stable instance/wave/slot selection makes retries repeatable.
Final kills release reinforcements. The fifth catalog group, rare spawns and escalations remain unresolved.
Actual deadspace catalog stats, bounty and wreck types feed existing combat. These groups are outside the
ordinary belt loot pools and currently leave empty wrecks. Eden places replacements ten billion metres
along each axis from the system's lowest-ID catalog celestial. Placement and ten-minute replacement are
Eden policy. Other variants and regional distribution remain later milestones.

Sources checked by inert inspection of build 3662168 `code.ccp`, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, specifically `sensorSuiteService`,
`scanSvc`, `sensorsuite/overlay/anomalies` and `menusvc._WarpXToScanResult`.
Point warp reuses [Carbon Destiny revision 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp#L356-L377).
[CCP's anomaly guide](https://support.eveonline.com/hc/en-us/articles/203269611-Cosmic-Anomalies)
confirms immediate discovery without probes.

Automated coverage includes scanner notifications, binding release, both warp routes, stale identities,
warmed SQL/connection/fitting counts, concurrent arrival/fatal hits, rollback, rewards, waves, deadlines,
resident contacts and checkpoint reopening. Live acceptance was not performed; agent client testing is
disabled. Optional maintainer checks are native scanner presentation, telescope appearance and warp landing.


Validation before integration used tool restore, solution restore/build, 100 focused .NET cases (26.73 seconds
including test-host startup), eight catalog policy cases, nine formatting policy cases and `tools/Format.ps1 -Check`.
The .NET filter was `FullyQualifiedName~CombatAnomalyTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~NpcPopulationTests|FullyQualifiedName~NpcCatalogSharingTests|FullyQualifiedName~FlightBoundaryTests|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~TypedFlightTests|FullyQualifiedName~WorldMigrationTests`.
The first new lifecycle method was exercised individually before the combined run. Full .NET regression was
outside this milestone's requested validation. Early development fixture-resource, scope-resolution, nullable
and assertion-analyzer failures were corrected before the passing combined run.


After integration with main, the final focused run passed 101 cases in 30.08 seconds including test-host
startup (27 seconds reported test duration). It includes two simulated pilots discovering the same scanner
identity and activating one fleet through normal flight ticks after position advancement. The solution build
passed with zero warnings/errors. The Python policy suites again passed eight and nine cases respectively.
Anomaly refresh now belongs to the flight tick immediately after authoritative movement, before contacts.


## Anomaly scanner update serialization correction (November 8, 2026)

The native report showed `Session rejected: Unsupported Blue value` followed by account disconnection
while killing NPCs. Automated reproduction traced this error to `SignalTrackerAnomalyUpdate.Arguments`:
the removed-site collection was an outbound CLR HashSet, which BlueMarshal cannot encode. Both populated
and empty removal sets failed at `PilotSessionWire.Notification`, affecting completion/removal and later
replacement/addition updates. The original anomaly tests inspected notification models before this boundary.

The wire adapter now explicitly reduces `__builtin__.set` with one Python list argument using the existing
BlueConstructor adapter. Round-trip regressions exercise the actual session notification packet with no
changes, additions alone, removals alone and simultaneous additions/removals, and assert native set identity
and site fields after decoding. This preserves the client's Python set semantics for zero or multiple IDs.

Consulted [Carbon Blue Marshal.cpp revision af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp),
`TY_REDUCE` callable and argument handling. The existing Eden codec already supports
this representation. Automated reproduction failed all four new cases before the adapter correction and
passed all four afterward. Live acceptance was not performed; agent client testing is disabled. The optional
maintainer check is to complete an anomaly and confirm the session stays connected as its scanner entry clears.


Correction validation passed tool restore, solution restore/build, 39 focused .NET cases in 8.69 seconds
including host startup, eight catalog policy cases, nine formatting policy cases and formatting verification.
The initial filter was `FullyQualifiedName~CombatAnomalyTests.ScannerUpdateSerializesThroughSessionPacketWithNativeRemovalSet`.
The combined filter was `FullyQualifiedName~CombatAnomalyTests|FullyQualifiedName~BlueMarshalTests`.


## NPC population template exclusion and resident spawn pools (November 8, 2026)

The repeated `NPC population skips type 33352` warning came from an unpublished generic Serpentis Cruiser
in the pinned build. Its client/types record has group 571, published=0, mass 11,200,000 kg, radius 150 m and
wreck type 26586. It has no client/typedogma record and no TypeAttribute rows, so the spawn loader rejects
its missing movement, health and combat inputs. Type 33352 is now an explicit development-template exclusion
in the build-specific NPC policy. Other unpublished types retain their existing individual capability checks.
Historical saved instances use the existing excluded-NPC retirement path without kill rewards or wrecks.

The warning repeated because the combined spawn definitions lived only in the shared bounded catalog cache.
Eviction, or a cache budget smaller than that aggregate, caused every lookup to rebuild all profiles and
repeat rejection diagnostics. The singleton population reader now retains its active immutable spawn pools
against their CatalogProvider generation. Catalog invalidation refreshes them, while previous immutable
profiles remain valid snapshots. Ordinary repeated reads avoid SQL connections, queries and fitting work
even when the aggregate does not fit in the catalog memo budget. This retention is limited to the active
population reader's catalog generation.

The cache-pressure regression reproduced profile rebuilding before the change using a 1 MiB memo budget.
Tests cover warmed profile/pool reads and counters, catalog edits, the exact pinned placeholder metadata,
all ordinary faction/hull pools, and retirement with or without a surviving encounter member.
Gameplay references checked were [EVE University belt rats](https://wiki.eveuniversity.org/Belt_rat) and
[NPC naming conventions](https://wiki.eveuniversity.org/NPC_names). They describe normal pirate populations
and named variants. The specific template exclusion follows the build-3662168 catalog evidence above.
Live acceptance was not performed; agent client testing is disabled. Optional maintainer verification is to
restart the server and confirm population updates no longer repeat the type-33352 warning.


Validation passed tool restore, solution restore/build, 67 focused .NET cases in 25.28 seconds including
host startup, eight catalog policy cases, nine formatting policy cases and `tools/Format.ps1 -Check`.
The initial filter was `FullyQualifiedName~NpcCatalogSharingTests.ActiveSpawnPoolsSurviveCatalogCachePressureWithoutReloading`.
The combined filter was `FullyQualifiedName~NpcCatalogSharingTests|FullyQualifiedName~RegionalNpcTests|FullyQualifiedName~CatalogProviderTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~NpcPopulationTests`.

## Known-space combat anomalies (November 8, 2026)

The encounter catalog now covers all 199 ordinary known-space pirate and rogue-drone dungeon definitions
selected from build 3662168, representing 127 catalog display names and 126 normalized report names.
The five regional pirate factions and rogue drones use their own catalog hulls. Deadspace and commander
groups have separate loot metadata and never enter ordinary belt spawn pools.

The underlying audit remains 5,516 client dungeons, 507 published Combat Sites, and 325 Cosmic Anomaly
definitions. All 325 have room geometry and a positioned entry. Of these, 258 are single-room and 67
multi-room, 255 reference NPC groups, 229 contain waiting groups, and 185 link client objectives. The
1,081 referenced NPC group IDs still have no exported roster table. These facts do not establish encounter
scripts. The ordinary subset has 199 single-room definitions.

Gameplay sources are the [EVE University combat-site table](https://wiki.eveuniversity.org/Combat_site)
and 122 linked encounter pages. The committed numeric encounter file records their exact revision IDs,
reported quantities, alternative NPC identities and trigger markers. The dated
[EVE-Survival Hideaway report](https://eve-survival.org/?wakka=GuristasHideaway), edited October 6, 2015,
distinguishes telescope and bunker final waves. Dungeon 2134 and its duplicate 14211 use the telescope
recipe, while 2154 and 14212 use the bunker recipe. Guristas Haven gas/rock and Sanctum ring/station
bindings are also explicit. Other report-to-dungeon bindings are stable authored assignments exported
by the importer, because those reports do not identify client dungeon IDs.

Angel, Blood and Guristas Forsaken Sanctums plus Teeming Drone Horde have labeled authored recipes.
They use the documented Sansha Forsaken Sanctum wave quantities with faction-specific upper-third
deadspace hull pools ranked by catalog bounty. They are separate catalog definitions, and
[CCP's Equinox expansion notes](https://www.eveonline.com/news/view/equinox-expansion-notes)
explicitly describe Forsaken Sanctums and Teeming Drone Hordes as tougher Major Threat Detection Array
sites. Eden has no sovereignty-upgrade simulation yet. All six Major Threat families therefore default
to disabled availability. The administrator setting `NpcPopulation.MajorThreatAnomalies` allows these
tiers in null security as an explicit global development override. It does not simulate installed upgrades.

### Shared lifecycle and combat

Each visited known-space system lazily receives up to four independent persistent slots. The regional
pirate mapping and the combat-site table's high/low/null bands constrain selection. Rogue drones can
appear in any supported known-space region. A replacement chooses another eligible definition after
ten minutes. Site density, selection weights, coordinates, replacement delay and unknown probabilities
are Eden policy. Coordinates use the lowest-ID celestial plus a separate ten-billion-metre offset per slot.
The system directory lists materialized systems and does not populate the universe on an Agency read.

First arrival activates the saved encounter once. Group trigger kills can release reinforcements while
earlier enemies survive, ordinary waves wait for the final blocking ship, and reported timed headings
save their due time. Optional commanders use a deterministic five-percent roll. Four optional report rows
without a usable identity or quantity remain recorded in the import audit and omitted. Commanders use a
small explicit faction loot pool with a twenty-five-percent module roll, plus a tag and ammunition or drone
components. These are authored reward defaults, not reproduced CCP loot tables or exact drop rates.
Ordinary deadspace hulls use the existing faction/hull loot rules, catalog bounties and linked wreck types.

Stationary batteries remain stationary, acquire without ship reaction-delay dogma, use existing direct,
missile and EWAR paths, and may have no wreck where the catalog supplies none. Encounter acquisition
range follows the catalog spawner's guard range and is retained in SQL and resident combat. The same
range feeds acquisition, pursuit limits and EWAR. Scenery uses supported generic static-object adapters
at catalog offsets from the entry. Spawn formations currently use the first catalog entity spawner.

Schema 111 saves dungeon identity, slot, progress, NPC wave/trigger membership and reinforcement deadlines.
Schema-109 active Hideaways retain their original four-wave recipe. Fatal kills advance or complete the
site in the destruction transaction. Earned wrecks retain their independent expiry. Cache invalidation is
per system, and warmed scanner and directory reads reuse shared snapshots without SQL or fitting work.

The scanner retains `scanMgr.SignalTrackerRegister`, bound `GetFullState`, add/remove notifications and
both overlay item-ID and scan-target-ID warp paths. The pinned `dungeonInstanceCacheMgr` methods
`GetCombatAnomalyInstances` and `GetCombatAnomaliesCount` take no arguments and return system-keyed
Python lists and integer counts respectively. Verified by inert inspection of build 3662168 `code.ccp`,
SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
The existing Carbon-derived point warp and explicit Blue set reduction remain unchanged, with source
revisions recorded in the foundation and scanner-correction sections above.

### Reproducing the data

With the pinned generated catalog installed, run these read-only source tools from the repository root.
Reference snapshots and audits remain under ignored `artifacts`, while numeric facts and test fixtures
are committed. The importer uses explicit spelling corrections and faction/hull-constrained generic pools,
with no fuzzy NPC-name matching.

```powershell
python tools/Audit-CombatAnomalies.py --catalog "$env:LOCALAPPDATA/Eden/catalog.sqlite" --output artifacts/combat-anomaly-scope.json
python tools/Fetch-CombatAnomalyReferences.py --output artifacts/anomaly-references/pages.json
python tools/Import-CombatAnomalyEncounters.py --catalog "$env:LOCALAPPDATA/Eden/catalog.sqlite" --references artifacts/anomaly-references/pages.json --output src/Eden.World/Exploration/combat-anomaly-encounters-3662168.json
python tools/Export-AnomalyCatalog.py --catalog "$env:LOCALAPPDATA/Eden/catalog.sqlite" --output tests/Eden.Protocol.Tests/Fixtures/CombatAnomalyWorldCatalog.json
```

### Remaining fidelity and validation boundaries

The encounters are playable reconstructions from public reports and pinned geometry. Unknown or
conflicting proximity/structure scripts use the ordinary wave fallback. Exact per-group spawn positions,
environmental effects, native object orientation, complete loot tables, capital/officer behavior and
sovereignty distribution are not reproduced. Escalations, gated DED follow-ups, wormhole encounters and
special/event sites are not implemented by this expansion. Agency counts cover systems already materialized.

Automated validation covers all 199 definitions and their resolved NPC profiles, explicit Hideaway layouts,
regional/security filtering, independent slots, SQL-free warm reads, shared activation, fatal-hit ordering,
rollback, trigger overlap, timed restart recovery, legacy-save upgrades, rewards and scanner serialization.
Live acceptance: Not performed; agent client testing is disabled. Optional maintainer checks are scanner
presentation and warp landing, scenery placement, and battery/commander visuals during a shared fight.

Stable validation passed tool restore, solution restore/build with zero warnings/errors, 302 focused .NET
cases in 92.31 seconds including test-host startup, eight catalog policy cases, nine formatting policy
cases, and `tools/Format.ps1 -Check`. The first new methods were exercised individually during development.
The filter was:

```text
FullyQualifiedName~CombatAnomaly|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~NpcPopulationTests|FullyQualifiedName~NpcCatalogSharingTests|FullyQualifiedName~RegionalNpcTests|FullyQualifiedName~NpcPursuitTests|FullyQualifiedName~NpcMissileTests|FullyQualifiedName~LiveSimulationTests|FullyQualifiedName~WreckTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~TranslocationTests|FullyQualifiedName~FlightBoundaryTests|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~TypedFlightTests|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldConfigurationTests|FullyQualifiedName~AdministrationComponentTests
```

An earlier combined run was interrupted after finding a historical migration fixture that did not remove
the new NPC index, and a pre-existing pursuit test that reconciled an actively running resident world.
The fixture now drops its dependent index and the restart test stops the world before reopening it.
Roster inspection also corrected duplicate irregular drone names and generic commander hull selection,
with a focused regression. Refetching the 122 exact wiki revisions reproduces the committed encounter
facts byte for byte. The audit reproduces all coverage counts. Full .NET regression was not requested or run.

## Drone NPC damage messages and frame diagnostics (November 8, 2026)

A maintainer reported missing incoming damage messages in a rogue-drone combat site and choppy camera/UI
rendering without slow pilot-update warnings. They also noted concurrent work on main as a possible cause.
Investigation used an isolated worktree based on committed `cd817d3`, without the pending thermal changes.
The rendering slowdown has not been reproduced or attributed by these automated checks.

The notification adapter did contain an independent pinned-client incompatibility. NPCs with no
`gfxTurretID`, including Silverfish Alvi and several Strain and Sentient drone variants, sent `weapon=None`
with `attackType=otherPlayer`. The pinned logger's `AddCombatMessage` tests for key presence and calls
`evetypes.GetName` even when the value is None. Its `AttackMissRD` localization also requires a valid weapon
item. Omitting the weapon alone would therefore leave misses broken. The adapter now omits absent weapons
and selects `otherPlayerWeapons`, whose `AttackHitsR`/`AttackMissR` templates identify the source without
requiring a separate weapon. Hits, misses, source identity and damage attributes remain explicit. NPCs
with a graphics weapon retain their existing `otherPlayer` representation.

Confirmed by inert inspection of build 3662168 `Godma.OnDamageMessage`,
`Logger.AddCombatMessageFromDict`, `Logger.AddCombatMessage` and `_GetObjectName` from `code.ccp`, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. The English localization resource's
MD5 is `61aa7c6ea396176c7daa072ebdb9273a`; messages 285198/285203 use source names, while 285202 needs
`weapon.name`. Localization was read with executable pickle globals rejected. No client code or game
process was launched. Existing dictionary, None and integer serialization was cross-checked against
[Carbon Blue Marshal.cpp revision af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp).
[EVE University's log guide](https://wiki.eveuniversity.org/EVE_logs) distinguishes recorded combat feedback
from game-client error messages. Combat wire round trips now cover hits and misses with and without a
graphics weapon. The actual integrated-weapon regression retains its paid damage assertion.

Two automated 35-second session replays exercise Drone Horde dungeons 2351 and 2352, including scenery,
NPC acquisition, combat handlers, actual packet serialization and the test clock. Five frames warm each
world, followed by 30 measured frames. The observer's shield capacity is increased solely to keep it alive.
Both layouts deliver damage notifications and avoid repeated `AddBalls`/`SetState` scene reloads. In one
development measurement, both peaked below 10 KB and at 17 outgoing packets per frame. The tower-sentry
layout had zero warmed SQL commands, connections and fitting calculations, with 2.30 ms p95 frames. The
missile layout had 45.66 ms p95 frames, 4,303 SQL commands, 463 connections and 76 fitting calculations
across the 30 measured frames. Missile launches/impacts still use existing persistence paths. RNG affects
shot outcomes and costs; these are diagnostic measurements, not native FPS or capacity claims. The initial
SQL-free assertion was restricted to the direct/sentry layout after the missile replay exposed that distinction.

These checks do not establish that the camera/UI lag is fixed. Packet flooding and repeated scene loads
were absent in the tested committed workload. Native visual effects, scene rendering and the concurrent
uncommitted changes remain unverified. Live acceptance: Not performed; agent client testing is disabled.
Optional maintainer checks are incoming hit/miss text from drones without graphics weapons, and native
FPS/client profiling in the same site using a committed build.

The maintainer subsequently identified low available memory with multiple applications running as a
possible explanation for the rendering slowdown. No renderer or scenery changes were made on that assumption.

Validation passed tool and solution restore, a solution build with zero warnings/errors, 91 focused .NET
cases in 22.13 seconds including test-host startup, both Python policy suites (8 catalog and 9 formatting
cases), and formatting verification. The filter was:

```text
FullyQualifiedName~CombatMessageTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~NpcMissileTests|FullyQualifiedName~CombatAnomalyTests|FullyQualifiedName~DroneAnomalyProtocolTests|FullyQualifiedName~SessionPerformanceTests|FullyQualifiedName~NpcSceneUpdateTests|FullyQualifiedName~BlueMarshalTests
```

The initial integrated-weapon regression reproduced the invalid present weapon key before the fix.
An expanded run was interrupted after two unchanged connection-count assertions expected two connections
and observed one. Both failures reproduced on parent `cd817d3`. The test now preserves its two-connection
ceiling while accepting the shared catalog cache avoiding the second connection. Tackle and aggression
read-count assertions remain exact. Full .NET regression was not requested or run.

## Local anomaly scenery visibility (November 8, 2026)

The maintainer reported roughly 45 FPS in a combat site and a steady 300 FPS at the star. A later supplied
frame graph shows approximately 158 FPS in a Guristas Forlorn Hub with lower site-dependent plateaus.
Those observations establish a scene-dependent difference, not its cause. A passive process sample found
one client thread near one core of CPU usage and roughly 16–18 percent client 3D-engine GPU utilization.
No game input, interactive acceptance or client-code execution was performed by the agent.

An actual protocol mismatch was identified: `Ballpark.WriteObject` marked every non-asteroid static object
global, including all anomaly room scenery. Carbon's global bit means visibility from every ball, and its
client position path has special handling for global objects. The pinned client also launches
`SpaceObject._GlobalObjectHandlerThread` for global models of native type `EveStation2`. That handler
rechecks distance and changes model mute/display/update state once a second. Local encounter objects
should not enter that system-wide path.

`StaticSpaceObject` now carries explicit global visibility, with the existing default retained for system
celestials. Catalog anomaly objects opt out. The native Global flag follows that property, while asteroids
retain their existing local behavior. Geometry, object identities, supported scenery, collision flags and
the rigid-ball binary layout are unchanged. All 199 encounter definitions are checked for local objects,
and packet tests cover local/global, solid/non-solid and asteroid cases. The session-frame replay now
also covers Guristas Forlorn Hub dungeon 3454 alongside Drone Horde dungeons 2351 and 2352.

Sources: inert inspection of pinned build 3662168 `SpaceObject._AddModelToScene` and
`SpaceObject._GlobalObjectHandlerThread`, archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`;
[Carbon Destiny Ball.h](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Ball.h),
[Ball.cpp](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Ball.cpp)
and `IDstConstants.h` at revision `114e89fa584f0e1a81eb0a679aabf41af8870072`.
[EVE University's performance guide](https://wiki.eveuniversity.org/Optimizing_client_performance)
also distinguishes scene and bracket costs, but its settings advice does not establish this defect's FPS impact.

The layout regression failed on global scenery before the catalog correction and passed afterward.
This removes incorrect global visibility and associated native handler eligibility. It does not establish
an FPS improvement or identify every source of client CPU work. Live acceptance: Not performed; agent
client testing is disabled. Optional maintainer check: rebuild/restart the server and re-enter the same
site with the same camera and settings, comparing FPS with the star and the pre-change scene.

The maintainer supplied another frame graph with the recurring FPS steps after a server restart. The
running Protocol and World assemblies included the new visibility getter and setter. Consequently this
correction has not resolved the reported FPS behavior. Further diagnosis must distinguish bracket/UI
work from 3D scene work; native default toggles were verified as Alt+Shift+Z for hiding brackets and
Ctrl+Shift+F9 for the 3D view. No claim of a rendering-speed improvement is made.

Automated validation passed tool/solution restore, a solution build with zero warnings/errors, and 133
focused .NET cases in 57.58 seconds including test-host startup. Both Python policy suites passed
(8 catalog and 9 formatting cases), as did formatting verification. The .NET filter was:

```text
FullyQualifiedName~CombatAnomaly|FullyQualifiedName~TypedFlightTests|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~FlightBoundaryTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~TranslocationTests|FullyQualifiedName~NpcSceneUpdateTests
```

Full .NET regression was not requested or run.

## NPC overview error loop and resident polling (November 8, 2026)

The maintainer continued to observe periodic FPS steps while idle in a capsule. Disabling brackets and
the 3D view had not resolved the issue. A later focused screenshot explicitly showed no FPS throttling,
so background-window throttling did not explain the recurring pattern. The earlier global-scenery
correction remains valid but did not resolve these steps.

A passive sample of the already-running native client found the busiest thread using approximately
938 ms of CPU in one second. Of 100 instruction-pointer samples, 41 landed in `_trinity_dx11.dll` and
30 in `python27.dll`; none landed in `_destiny.dll`. These coarse samples do not assign all rendering
costs to any individual model. A separate 400-sample read of Python frame names found 77 samples in
Sentry error serialization; 43 samples retained the complete standing-error caller chain. The repeating caller was:

```text
overviewPulse.update_thread -> overviewWindow.OnVisibleEntryUpdatePulse -> LoadVisibleEntries
overviewScrollEntry.Load -> UpdateColumns -> UpdateIconColor -> bracketVarious.GetIconColor
entitystandings.get_icon_color_sort_value_and_hint_for_owner_standing
entitystandings._get_icon_color_and_hint_from_entity_standing_response -> logger.error -> Sentry
```

Inert inspection of build 3662168 confirmed that missing or None `hostile_response_threshold` makes
that last method load the catalog defaults and log an error on every overview refresh. Ordinary pirate
and convoy slim items omitted both threshold fields; guard and mining slim items already provided them.
The client serializes the error report synchronously, including expensive UI-object representations.
Hiding brackets leaves the overview refresh active, explaining why that earlier experiment did not
remove this work.

NPC hull profiles now read typed `entityStandings` thresholds from `client/spacecomponentsbytype` once
per catalog generation. Both legacy and resident contacts carry those values into their native slim
items. Every NPC slim supplies finite numeric hostile/friendly thresholds. The build-specific fallback
for types without the component is 11/11 for hostile pirates and -11/-11 for civilian convoys; existing
guard and mining response policies remain explicit. Automated round trips verify non-default catalog
values in both runtimes and default role values. The anomaly fixture includes only the relevant
standing component, rather than unrelated behavior trees. No client script or model was modified.

Two independent server costs were also corrected. Contacts/watchlist, pending redeem tokens and
corporation-wallet division reads now use the existing bounded resident snapshots, keyed by their
actual table dependencies. Committed contact, block, role, title, membership and balance changes
invalidate them; rolled-back writes cannot publish cached values. Token expiry retains its exact
saved deadline, including subsecond reads. Claim, trash, reversal and reopened-checkpoint cases are
covered. Destroyed NPCs anchored to anomalies no longer enter the regional belt/guard respawn
schedule. Previously, an old anomaly loss could leave that schedule due forever and reload/project
the population every second, even while a capsule was idle.

The same 35-second active-site replay, with five warmup ticks and an old anomaly loss retained, showed
the direct/sentry Drone Horde layout fall from 1,318 SQL commands and 460 connections to zero across
30 measured frames. Its diagnostic p95 fell from 12.83 ms to approximately 1 ms. Active missile layouts
still use their existing transactional missile paths and are not SQL-free. These timings measure
automated server/session work, not native FPS. Idle-capsule replays use the normal flight factory,
background monitors, encoded output and a second remote observer, covering an empty grid and the
Guristas Forlorn Hub both near and away from scenery. Checkpoint capture/projection/writing is
measured separately.

The identical idle replay on baseline `19584b7` and the correction had these deterministic budgets
across 30 measured two-session frames:

| Idle scene | Baseline SQL / connections | Corrected SQL / connections | Outgoing bytes per frame, both |
| --- | --- | --- | --- |
| Empty grid | 360 / 360 | 0 / 0 | 0 |
| Populated site, away from scenery | 1,380 / 540 | 0 / 0 | 0 |
| Populated site, near scenery | 1,380 / 540 | 0 / 0 | 0 |

All three corrected cases also have zero fitting calculations. The lack of outgoing traffic even on
baseline separates unnecessary server polling from the native overview error loop. Timing remains
diagnostic: the final concurrent affected run measured 1.10–6.60 ms idle two-session p95 frames;
the earlier isolated runs were 0.93–3.20 ms. Active missile frames are considerably more expensive.

Sources: pinned `spacecomponents/client/components/entitystandings.pyj`, `overviewScrollEntry.pyj`,
`overviewWindow.pyj`, `overviewPulse.pyj` and `cloud.pyj` in archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`; typed pinned catalog standing data;
[EVE University combat-site reference](https://wiki.eveuniversity.org/Combat_anomalies).
The cloud loader sets fixed orientation and radius-derived scale; the sample does not establish cloud
animation as a cause. Windows Performance Recorder refused CPU profiling, so the passive observations
used process/thread snapshots and read-only frame metadata. No game input, client-code injection,
interactive acceptance, telemetry changes or live-save edits were performed by the agent.

After the maintainer's retest, a second 400-sample frame-name capture contained no standing-error
caller chains and only two Sentry samples in total, compared with 77 before the correction. This is
passive diagnostic evidence, separate from interactive acceptance.

**Automated validation:** tool/solution restores and solution build passed with zero warnings/errors
(initial restore/build 6.42 seconds; final incremental build 0.81 seconds). All **339 distinct affected
cases have passing results**: the expanded selection completed 338 passed / 1 failed in 122.89 seconds;
its sole failure was an outdated administrative-grant test launching the World library as an executable.
Pointing that test at the Server assembly passed its exact rerun in 10.83 seconds, with a 6.32-second
feature build. No production changes followed the expanded run. An earlier selection exposed six
convoy restart cases calling startup while their resident world was still running; all six reproduced
on unmodified `19584b7`. Their test-only shutdown/clock correction passed the exact 12-case selection
and the expanded run. The standing-field regression failed before the fix in both runtimes and passed
afterward. The anomaly population deadline regression also failed before its correction and passed
afterward. The final expanded filter was:

```text
FullyQualifiedName~CombatAnomaly|FullyQualifiedName~IdleAnomalyFrameTests|FullyQualifiedName~ResidentPollingTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~NpcCatalogSharingTests|FullyQualifiedName~NpcGuardTests|FullyQualifiedName~NpcConvoyTests|FullyQualifiedName~NpcMiningSessionTests|FullyQualifiedName~LiveSimulationTests|FullyQualifiedName~ResidentCombatMonitoringTests|FullyQualifiedName~ResidentReadTests|FullyQualifiedName~OnlineStatusTests|FullyQualifiedName~PilotContactsTests|FullyQualifiedName~ContactsServiceTests|FullyQualifiedName~Redemption|FullyQualifiedName~CorporationWalletTests|FullyQualifiedName~CorporationRoleTests|FullyQualifiedName~TypedFlightTests|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~FlightBoundaryTests|FullyQualifiedName~NpcSceneUpdateTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~TranslocationTests|FullyQualifiedName~NpcPopulationTests|FullyQualifiedName~RegionalNpcTests
```

Both Python policy suites passed (8 catalog cases in 0.988 seconds; 9 formatting cases in 0.017
seconds). Formatting, 140-character verification, local documentation links and diff checks passed.
Full .NET regression was not requested or run. TRX evidence is retained under ignored
`artifacts/anomaly-performance-final` and `artifacts/feature-tests/results`.

Live acceptance: Not performed; agent client testing is disabled. **Maintainer-reported acceptance:**
after the standing-field correction the maintainer reported "dead steady now" and supplied a focused
site screenshot around 180 FPS, with clouds still visible and a flat frame graph. This supports removal
of the recurring dips in that scene; it is not an all-layout rendering benchmark.

Optional maintainer checks: none required for this correction; the reported site retest is recorded above.

## NPC bounty skill point rewards (November 9, 2026)

Eden now grants the pilot receiving an NPC kill bounty an additional **0.25% of the gross ISK bounty
as unallocated skill points**. The full ISK bounty and normal corporation tax remain unchanged. A
150,000 ISK bounty grants **375 SP**; a 3,000 ISK bounty grants **7 SP**. Whole points are calculated
from the settled bounty in cents with integer division by 40,000. Fractional points are discarded per
kill, with no minimum reward or carried remainder. This is an explicit Eden progression policy,
including its rounding and pre-tax basis; it is not an extracted EVE bounty mechanic.

`NpcSkillPointRewards` owns the typed calculation. The common NPC damage settlement credits the
killer's existing `WorldFreeSkillPoints` balance in the same
transaction as destruction, bounty/tax, wreck creation and combat history. Turrets, missiles and
combat drones all use that settlement. Existing bounty role eligibility applies. Nonfatal damage,
zero/sub-point bounties, non-bounty NPC roles and player kills grant no SP. The existing final-blow
recipient also receives the SP; fleet sharing is unchanged. Repeated or competing kill attempts cannot
pay the reward again. Invalid/overflowing point state rejects and rolls back the entire settlement.
The credit changes only the unallocated pool; it does not train a skill or rebuild a training queue
during combat. Existing skill-point spending rules remain authoritative.

The initial implementation incremented the saved notification revision and sent native
`OnFreeSkillPointsChanged(newBalance)` on the next selected-pilot poll. The
[silent reward correction](#silent-bounty-sp-rewards-november-9-2026) below supersedes that behavior.
Committed row changes invalidate resident point snapshots and survive checkpoints and reopening.
There is no new RPC, wire model, schema migration or client modification. The pinned
build-3662168 skill notification and queue contract is documented in
[unallocated skill points](characters.md#persistent-unallocated-skill-points).

References: [EVE University ratting](https://wiki.eveuniversity.org/Ratting) describes NPC type bounties
and final-blow attribution; [skills and learning](https://wiki.eveuniversity.org/Skills_and_learning)
describes applying unallocated SP. These informed the existing systems; neither establishes this new
0.25% rule. Consulted [Carbon Blue Marshal.cpp revision
af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp)
for the reused integer/tuple encoding. Blue and Destiny behavior are unchanged. Native service
evidence remains the pinned client inspection recorded in the character/skill notes; no new client
inspection or live observation is claimed.

**Automated validation.** Final affected filter passed **458 cases**, zero failures/skips, in
**186.09 seconds** including test-runner startup (reported test duration: 3 minutes 3 seconds):

```text
FullyQualifiedName~NpcSkillPointRewardTests|FullyQualifiedName~PilotCombatTests|FullyQualifiedName~MissileCombatTests|FullyQualifiedName~CombatDroneTests|FullyQualifiedName~NpcPopulationTests|FullyQualifiedName~CorporationWalletTests|FullyQualifiedName~FreeSkillPoint|FullyQualifiedName~SkillPointReward|FullyQualifiedName~SkillInjector|FullyQualifiedName~DroneDelegationSettlementTests|FullyQualifiedName~CombatAnomalyTests
```

Tool restore, solution restore, solution build (zero warnings/errors), both Python policy suites
(8 catalog cases in 0.588 seconds; 9 formatting cases in 0.016 seconds) and formatting verification
(1,334 files, maximum 140 characters) passed. The complete ordered validation took **207.83 seconds**.
Changed documentation UTF-8/newline/whitespace checks, all four added local links/anchors and
`git diff --check` passed. The full .NET suite was not requested or run. TRX evidence is retained at
`artifacts/feature-tests/results/bounty-sp-final/bounty-sp-final.trx`.

Initial exact-method filter
`FullyQualifiedName=Eden.Protocol.Tests.Combat.NpcSkillPointRewardTests.GrossBountyAwardsWholePointsAtOneQuarterPercent`
passed 10 cases (3.53-second build, 2.10-second test invocation). Development integration passed
48 cases (3.57-second build, 11.88-second test invocation), covering reward boundaries, addition to
existing balances, both resident and SQL persistence, checkpoints/reopening, recipient isolation,
native notification encoding/deduplication, competing turret/missile settlements, drone kills,
corporation tax independence, and invalid/overflowing balance/revision rollback. An initial compile
failure was a missing test import and was corrected before these successful runs.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Kill a bounty NPC with the skill window open and confirm the displayed
unallocated SP increases by the documented amount.

## Silent bounty SP rewards (November 9, 2026)

At the maintainer's request, NPC bounty SP gains are now silent. `CreditSilentFreePoints` updates the
saved pool inside the kill transaction without advancing the notification revision. The resident
snapshot still invalidates on committed row changes. Polling silently absorbs the latest balance;
`GetFreeSkillPoints` and `GetSkillQueueAndFreePoints` return the current total without sending
`OnFreeSkillPointsChanged` for bounty gains or triggering a skill/brain/queue refresh for those gains.
Redemption, injectors and spending keep their normal revisions and notifications. A mixed change can
therefore still report the complete balance when a normal notifying operation occurs. Reward rate,
rounding, ownership, atomicity and checkpoint persistence remain unchanged. No schema or wire format
changes were required; references remain those recorded in the preceding bounty milestone.

**Automated validation.** Final affected filter passed **121 cases**, zero failures/skips, in
**36.89 seconds** including runner startup (reported test duration: 34 seconds), on parent `5fedd18c`:

```text
FullyQualifiedName~NpcSkillPointRewardTests|FullyQualifiedName~FreeSkillPoint|FullyQualifiedName~SkillPointReward|FullyQualifiedName~SkillInjectorServiceTests|FullyQualifiedName~CompetingLastShotsAwardExactlyOneDurableBounty|FullyQualifiedName~CompetingAdvancersResolveOneKillBountyAndWreckWithoutDuplicatePayment|FullyQualifiedName~DroneFlightAndCombatAdvanceOncePerIntervalAndSettleOneKill
```

Tool restore, solution restore, solution build (zero warnings/errors), both Python policy suites
(8 catalog cases in 0.768 seconds; 9 formatting cases in 0.016 seconds), formatting verification
(1,346 files, maximum 140 characters), documentation links/encoding/whitespace and diff checks passed.
The ordered validation took **60.45 seconds**. No full .NET suite was requested or run. TRX evidence:
`artifacts/feature-tests/results/silent-bounty-sp/silent-bounty-sp.trx`.

Initial exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Combat.NpcSkillPointRewardTests.KillAddsToTheSavedPoolWithoutSkillPointNotifications`
passed both SQL/resident cases (7.09-second build, 6.93-second test invocation). Development integration
passed 38 cases (3.81-second build, 14.65-second test invocation), covering silent polls and balance/queue
reads, saved balances/revisions, recipient ownership, reopen/checkpoint behavior, normal reward/spend
notifications after silent credits, rollback and competing turret/missile/drone settlement.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Kill a bounty NPC and confirm no SP alert appears; refresh the skill
window to verify the updated unallocated total.

## Combat-site layout corrections — November 9, 2026

Comparison with the local evejs release identified missing uses of data already present in Eden's
build-3662168 catalog. The reference packs contain 176 pirate and 22 drone anomaly layouts;
all 198 dungeon identities exist among Eden's 199 supported definitions. The remaining definition,
Teeming Drone Horde, continues to use its own pinned geometry and explicitly reconstructed recipe.

The inspected reference files were `evejs-combat-anomalies-1.4.4.json` (SHA-256
`a14b1e4d69917cef442e5b35a912bcca443b0f195517f89a3cbcb244361799b9`) and
`evejs-drone-anomalies-1.4.0.json` (SHA-256
`cad158e85a6f220c09dbb7beb9beece6c9e3c29eed04f3ef3d26c2ae7bcd8e6b`). They were compiled from
client build 3475087. The local release has no Git metadata. These packs were used to find relevant
fields and original evidence; their authored placements, population tables and JavaScript were not
copied into Eden. Runtime coordinates and type identities come from Eden's existing pinned catalog.

Previously every wave formed one rectangular group beside whichever entity-bearing object happened
to be enumerated first. Fixed sentry batteries also used that position. The catalog reader now retains
each native spawn anchor, its initial/reinforcement flags and its aggression range. Report groups use
eligible mobile anchors; matching batteries use their own exact type-and-stage-specific positions,
without ship formation offsets. This restores the four-corner initial placement and central
reinforcement placement of the four-bunker Drone Horde, and the separate eight-tower ring positions
of its other layout. Coordinates remain relative to each dungeon's entry before translation to its
saved site location.

Nineteen previously alternating report bindings now follow unique native battery-type/count
signatures. Affected families are Angel Hub, Rally Point and Yard; Blood Haven; Drone Squad and
Surveillance; Guristas Refuge; Sansha Haven; and Serpentis Den, Haven and Yard. For example,
Angel Hub 2146 now uses Dirty Shipyard and 2172 uses Small Armory. Reviewed explicit bindings retain
precedence; ambiguous signatures retain their existing authored binding. The importer reproduces
these choices, and the previous bindings remain in the manifest for saved version-one encounters.

New encounters use definition version two. An unvisited version-one site adopts the correction when
its first wave starts. Started version-one sites keep their original recipe, wave indices and saved
reinforcement deadlines. Saved NPC rows are not relocated. Future waves use the corrected anchor
placement; schema-109/version-zero encounters retain their legacy formation. No database migration
or destructive save reset is required.

**Evidence and limits.** [Drone Horde](https://wiki.eveuniversity.org/Drone_Horde) describes the corner
and central spawn distinction. [Angel Hub](https://wiki.eveuniversity.org/Angel_Hub) distinguishes the
four- and six-battery layouts. Native `npcGroupingID` rosters remain unavailable. Rotating report
groups over eligible anchors and spacing mobile members in 1,500-metre rings are explicit Eden
placement policies; they do not establish exact retail per-ship coordinates or group-to-anchor
bindings. Reported batteries without an available type/stage match keep an authored fallback rather
than reusing an occupied fixed tower location. Other historical unknowns, including hidden triggers,
environmental effects, complete loot and capital/officer behavior, remain open. Existing Destiny
position serialization is unchanged; the reference remains
[Carbon Destiny Thunkers.cpp at 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp).

**Automated validation.** The eight-tower position regression failed against the original placement
and passed after correction. Focused coverage checks the 19 corrected bindings, all 199 layouts,
initial/reinforcement selection, exact battery positions, fallback behavior, transaction rollback,
reopened positions and version-one recipe/deadline compatibility. Importer regressions run with
`python tests/Eden.Protocol.Tests/Persistence/anomaly_layout_test.py`. Final milestone results are
110 passing .NET cases using `FullyQualifiedName~Eden.Protocol.Tests.Exploration` (47-second test
duration), including scanner/warp interfaces, bounty/wreck settlement, resident contacts and warmed
session-frame checks. Tool restore, solution restore and build (zero warnings/errors), both Python
policy suites (8 catalog cases in 0.727 seconds; 9 formatting cases in 0.016 seconds), the 3 importer
regressions in 0.136 seconds, formatting verification (1,417 files, maximum 140 characters), documentation
encoding/whitespace/anchor checks and `git diff --check` passed. The ordered build/test/policy/format
validation took **76.77 seconds**. No full .NET suite was requested or run. TRX evidence is retained at
`artifacts/feature-tests/results/site-layout-final/site-layouts.trx`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Inspect both Drone Horde layouts and the two Angel Hub layouts for
native scenery, battery placement and separated defender groups.

## Anomaly warp-in collision correction — November 9, 2026

The maintainer reported being thrown out of scenery after warping into Drone Assembly and Drone
Cluster. The requested native entry coordinates were correct, but the projected collision geometry
was not. `CombatAnomalyCatalog` used each dungeon object's authored `radius` as its physical ball
radius. For ore this field is a deposit quantity: Veldspar objects in Drone Assembly 2341 and 2354
therefore acquired collision spheres tens of kilometres across. A read-only catalog audit found
overlapping source-radius spheres at 62 of the 199 existing anomaly entry points.

Dungeon objects now use their item type's physical radius. Decorative ore rocks use Eden's existing
square-root-of-ore-volume belt-size policy, with the source quantity and pinned ore unit volume;
this is an explicit Eden size policy rather than an asserted retail asteroid-size formula. The
`Non-Interactable Object` group 1975 joins clouds and massive environments as non-solid scenery.
In Drone Cluster 2188 and 14215, the Spaceshuttle Shuttle Wreckage type 64550 retains its 6,000-metre
visual ball radius but no longer carries the Destiny Massive flag. Individual collidable rocks remain
solid, using their type radius instead of authored content bounds. Existing site identities, scene
object identities and warp targets are preserved; no save migration or reset is required.

The scan-target and item-target warp routes now check the actual landing point, including the ship's
radius, chosen warp distance and existing ship-ID landing offset. If it intersects a real solid body,
the target moves only far enough back along the approach ray to clear the connected obstacle spans
with one metre of clearance. Clear landings are unchanged. This also covers the two obstructed default
approaches to the Small Rock in Angel Refuge 2114 that remain after correcting the content radii.

Reference evidence: the local evejs combat/drone packs documented in the preceding record distinguish
`quantityProvenance: exact_dunRadius` for ore from physical type radii for scenery. This correction
uses Eden's own pinned types, object coordinates and ore volumes, without importing evejs code or
authored population data. [EVE University mining](https://wiki.eveuniversity.org/Mining) supplies the
ore quantity/volume context. Existing collision mechanics remain based on
[Carbon Destiny Ballpark.cpp at 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp);
the retained reference at 114e89fa584f0e1a81eb0a679aabf41af8870072 was also inspected for Massive-ball
eligibility. The existing protocol writer already maps `StaticSpaceObject.Solid` to that flag.

**Automated validation.** The stationary-arrival regression failed against the original catalog
projection and passed after correction across all 199 definitions with a 500-metre-radius hull.
Dedicated cases cover all six Drone Assembly/Cluster definitions, both native ship-ID landing offsets,
six approach directions and ten stationary collision frames after each landing. A protocol regression
checks the decorative wreck's radius and absent Massive flag. Pure cases distinguish ore quantity,
type radius and solid versus decorative groups. Additional cases check actual landings across all
199 definitions, overlapping obstacles, requested warp distances and unchanged clear arrivals.
Final filter:
`FullyQualifiedName~Eden.Protocol.Tests.Exploration|FullyQualifiedName~DungeonObjectGeometryTests|FullyQualifiedName~SiteWarpInRuleTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~TypedFlightTests`.
All **167 .NET cases passed** (66-second test duration), followed by the catalog policy suite (8 cases,
0.563 seconds), formatting policy suite (9 cases, 0.018 seconds) and formatting verification (1,426
files, maximum 140 characters). Tool/solution restore, solution build with zero warnings/errors,
documentation encoding/whitespace and diff checks passed. The ordered validation took **88.53 seconds**.
The idle-frame fixture was corrected to start beside an actual surface: its previous arbitrarily
enumerated spawn object could be the interior of the Ruined Monument. All three exact idle-frame
cases passed after that fixture correction, then the complete focused filter passed. No full .NET
suite was requested or run. TRX: `artifacts/feature-tests/results/warp-in-final/warp-in.trx`.

**Live acceptance.** Not performed; agent client testing is disabled. The reported ejection is
maintainer-observed evidence; the corrected native presentation remains unverified.

**Optional maintainer checks.** Restart the server, then warp to Drone Assembly and Drone Cluster and
confirm the ship remains stable after landing and while moving away from the entry.

## Anomaly asteroid rotation crash — November 11, 2026

The maintainer reported a client crash after warping to a combat anomaly and repeated crashes on
reconnect. The saved character was beside Serpentis Refuge dungeon **2315** in Botane. Three Windows
minidumps recorded integer divide-by-zero **0xc0000094** in `_trinity_dx11.dll+0x1374f1`. The captured
object's native RTTI identified `Tr2CurveRandomAxisRotation`, with its period equal to zero.

Inert bytecode inspection of the pinned build-3662168 `asteroid.pyj`, `Asteroid.Assemble`, establishes
the cause: the client computes `50 * (1 + random()) * log(radius)` and assigns that value to the native
rotation curve's period. A one-metre radius produces zero; the native update divides the current
time by that period before its later zero check. The catalog gives ordinary ore types a placeholder
radius of one. Some Serpentis Refuge rocks have no authored deposit quantity, so the existing dungeon
geometry fallback exposed that placeholder directly. Other anomaly layouts contain the same case.
The inspected staged archive includes local overlays; its SHA-256 was
`051a2f027309aa9e806273200c9f5e969cad8675f49ef97313ff57a6b4549bb9`.
The decompressed `asteroid.pyj` SHA-256 was
`8174194db67e9d91aeab00a341ee221bff899a7e548d8529edbe326eebeba9d4`.

`DungeonObjectGeometry` now applies a conservative **two-metre minimum** to decorative asteroid
radii, including missing/zero quantities and quantities whose derived radius is too small. Normal
quantity-derived radii and other object categories keep their existing calculation. The shared rule
also protects mission scenery. This is an Eden presentation safeguard, not an ore grant or a claim
about retail fallback sizes. Existing worlds need no migration: scenery is rebuilt from the catalog.
Destiny records and Blue fields are unchanged.

The gameplay reference is [EVE University's Serpentis Refuge](https://wiki.eveuniversity.org/Serpentis_Refuge).
The local evejs `server/src/space/asteroids/asteroidService.js` was checked as the requested engine
reference; its generated belts use an explicit larger shell-radius floor, rather than establishing
the fallback for Eden's pinned dungeon scenery. That local release has no Git metadata. No reference
implementation or content was copied; the correction follows the pinned client and catalog evidence.

**Recovery.** With the server stopped, a complete saved-world backup was made and only the affected
active ship's `WorldPosition` row was removed. Its retained station placed it in Dodixie. Owned items
were unchanged; SQLite quick and foreign-key checks passed. After restarting and resolving
the server DLL build lock, the maintainer confirmed login succeeded. Recovery artifacts, original
location and crash dumps are under `artifacts/login-recovery-20261111`; the backup is beside the local
world database as `world.pre-anomaly-login-recovery-20261111.sqlite`.

**Automated validation.** The exact-method regression filter combines
`FullyQualifiedName=Eden.Protocol.Tests.Flight.DungeonObjectGeometryTests.TinyDecorativeAsteroidsKeepTheNativeRotationPeriodPositive`
and
`FullyQualifiedName=Eden.Protocol.Tests.Exploration.AnomalyWarpInTests.SerpentisRefugeAndEveryOtherLayoutSendAsteroidsWithPositiveNativeRotationPeriods`.
All seven cases failed against the original rule, including a catalog-backed one-metre asteroid
encoded into an outbound ball. An initial test invocation also exposed incorrectly typed nullable
theory arguments; those arguments were corrected before the seven-case reproduction. After the fix,
`FullyQualifiedName~DungeonObjectGeometryTests|FullyQualifiedName~AnomalyWarpInTests` passed **25 cases**
in **36.76 seconds**, plus **4.62 seconds** building. Coverage checks missing/zero/tiny deposit inputs,
positive native rotation periods, the actual outbound radius across all **199** layouts, and existing
landing/collision behavior.

Final focused filter:

```text
FullyQualifiedName~Eden.Protocol.Tests.Exploration|FullyQualifiedName~DungeonObjectGeometryTests|FullyQualifiedName~MissionLayoutTests|FullyQualifiedName~MissionGateTests
```

All **241 cases passed**, with zero failures/skips, in **102.06 seconds** including runner startup
(reported duration: 1 minute 40 seconds). The solution build passed with zero warnings/errors in
**8.17 seconds**. Tool/solution restore and both Python policy suites passed (8 catalog cases in
0.714 seconds; 9 formatting cases in 0.016 seconds). Formatting verification passed for **1,645 files**
with the 140-character limit in **22.83 seconds**. The first repository formatting check found a
missing blank line in the unrelated, in-progress bot replay test; its spacing was corrected and
left outside this change. UTF-8, final-newline, whitespace, protocol-link/anchor and diff checks
passed. No full .NET suite was requested or run. TRX:
`artifacts/login-recovery-20261111/final-results/tests.trx`.

**Live acceptance.** Not performed; agent client testing is disabled. The maintainer confirmed
recovered station login; returning to the corrected anomaly remains unverified.

**Optional maintainer checks.** Restart with the rebuilt server and revisit Serpentis Refuge in
Botane, then reconnect while the character is at that site.


## Resident combat service state

Nanite repair starts, cancels, refunds and deadline settlement use resident actions.
Heat selection validates the current fit, paid cycles and repairs under the same owner.
Magazine reads, charge changes, unloads and weapon bank updates share the committed inventory
and cooldown state. Safety changes, Crimewatch snapshots and security-status settlement read
the resident rows, including pending rewards and their history.

Gameplay references are [overheating and nanite paste](https://wiki.eveuniversity.org/Overheating),
[weapon grouping](https://wiki.eveuniversity.org/Tips_and_Tricks#Modules/Rigs), and
[safety settings](https://wiki.eveuniversity.org/Safety_settings). The local EveJS 261108.1
comparison used `moduleHeat.js`, `moduleChargeReload.js` and `crimewatchState.js`
(SHA-256 prefixes `C5C30F1133BEF594`, `07183B1308F6A754` and `46CF97D25BA2F99B`).

**Automated validation.** The 558-case thermal, ammunition, bank, Crimewatch, security-status,
and gas test filter passed 552 cases in 4 minutes 29 seconds. Five of the six failures also
reproduced on the pre-milestone revision and injected SQL failures into resident commands.
Those tests now exercise the direct-file adapter. The sixth used a relational magazine baseline
that was still resident and wall clocks that differed across the fixture and world. The corrected
fixtures and the resident paste refund checkpoint retry passed the 12-case follow-up in 16 seconds.
The build, Python policy suites and formatting checks passed.

**Live acceptance.** Not performed. Agent client testing is disabled.

**Optional maintainer checks.** None.

### Module cooldowns after item removal

The resident handoff and detached checkpoint project paid module cycles and pending repairs only while the
module item still exists. A retained combat change can otherwise recreate a cooldown after inventory removed
the item, leaving `WorldWeaponCooldown` with a missing `WorldItem` parent and blocking the checkpoint. Other
changes from the same shot, including its capacitor payment, still project.

REA traced the `82fe626d` projection code in the baseline `Eden.World.dll` from `WorldSnapshot.Project`
through `CombatCheckpoint.Apply` to the unconditional cooldown upsert. The artifact SHA-256 is
`85c3ce6f7c88441d0478e941fb36b37df7ad8bded8a868c64239fab80bb0a160` and the MVID is
`34c9e2bb-3b35-43a3-bcd7-7ea058ce8660`. The call and SQL literal evidence IDs are
`ev_73c3d382e7dadbf55263d98ecdbbe250ba8eed40cb42179e6d50f9c6b5a3ee87` and
`ev_ad004386069e134a14cb58c07caa54cc9a60fa6046ec0ad7749724334d742e8f`.

`RemovedTurretCannotLeaveAnOrphanedCooldownInTheCheckpoint` replays a retained shot after removing its module
through the resident economy. The baseline rejected the detached replay with a SQLite foreign-key error and
the resident replay with `Missing resident OwnedItem reference`. Both cases passed with the guards in place.

## Server killboard

The authenticated administration page at `/killboard` shows the system, UTC time, destroyed ship or capsule, and final
blow for Eden's recorded combat events. Either side can be filtered independently by player, bot or NPC. Non-capsuleer
sources such as environmental damage are included under NPC when a combat report records them. The board uses the
victim's report for a capsuleer loss and the original kill report for an NPC loss. Participant copies remain available
in the native combat log. [Operator guide](../world-configuration.md#local-graphical-editor)

The resident combat report table builds its board index when the world loads and updates it with committed report
writes and deletes. The cursor uses event time and report ID to preserve ordering when events share a timestamp.
Existing checkpoints supply the history, including records backfilled from older saves. Encounters without a saved
report, including Abyssal NPC kills, and the imported zKillboard traffic snapshot are outside this feed.

UniWiki describes final-blow and victim roles. The local EVE.js 261108.1 reference, targeting build 3396210,
was checked in `server/src/space/combat/killmailTracker.js` (SHA-256 prefix `97CBFC3C26C59EFF`).
The board reads Eden's existing combat history for build 3662168.
[UniWiki Killmail](https://wiki.eveuniversity.org/Killmail) ·
[Character interaction history](characters.md#character-interaction-history-november-5-2026)

**Automated validation.** The two exact killboard and NPC turret methods passed in 17 seconds. The follow-up
filter covered `AdministrationTests`, `InteractionHistoryPersistenceTests`, `CharacterInteractionHistoryTests`,
`FatalShotSettlesOneLossCapsuleWreckInsuranceAndBothHistoriesAcrossReopen`, and
`ResidentLossCheckpointRetriesTheCapsuleWreckReportAndInsuranceTogether`. It passed 51 cases in 49 seconds
with one live-browser case skipped. The build, Python catalog and formatting policies, and format verification passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open Killboard after updating the server and use the NPC and bot filters against a known encounter.

## Festival and Display launchers

Ships can fit Festival Launcher (19660) and Display Launcher (44109) in a high slot without a missile launcher hardpoint.
Both carry 5 m³ of group 500 fireworks or snowballs and use the standard magazine load, reload and unload calls.
`dogmaIM.Activate(moduleID, "useMissiles", targetID, repeat)` starts a paid 4-second Festival or 20-second Display cycle.
Each cycle spends one compatible charge. The existing target lock and on-grid range rules apply to pilots, NPCs and Upwell
structures.

The resident world sends a projectile with the charge's own type, movement and target. Impact removes the projectile with
its explosion effect. Festival shots leave health, combat history, hostile indicators, ship safety and Crimewatch timers
untouched. Departed targets and expired projectiles use the existing missile cleanup. Fitting and flight support here covers
the two ship launchers in group 501. Standup Festival Launcher has separate structure fitting and control.

Build **3662168** catalog records have launcher group 501 and effect 101. The published group 500 charges use default
effect 2413 (`snowBallLaunching`) with `effects.MissileDeployment` and the fitted speed effect 598. Inert inspection of the
stock `code.ccp` (SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`) found
`eve/client/script/environment/spaceObject/missile.pyj` `Missile.LoadModel` reading the charge type graphic, source ship
and fitting IDs, and `Missile.Release` distinguishing explosion removal. No client code was executed.

The local EVE.js 261108.1 comparison used `server/src/space/combat/weaponDogma.js` and
`server/src/space/runtime/missileEntity.js` (SHA-256 prefixes `7346A3718ACE4DAD` and `7B27B19C4725272C`) for the group pair
and cosmetic impact. Eden reuses its existing missile ball and follow adapter.
[UniWiki Festival Launchers](https://wiki.eveuniversity.org/Missiles#Festival_Launchers) ·
[Carbon Destiny, revision 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp)

**Automated validation.** Both cases in `NativeFestivalLaunchersPayCyclesAndShowHarmlessContact` passed in the
11-case exact milestone run (15.08 seconds). They cover fitting without a hardpoint, ammunition compatibility,
lock rejection, paid native activation, observer-visible impact, full safety, and checkpointed combat state.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Fit either launcher, load a firework, and fire at a locked wingmate under full ship safety.

## Integrated Drifter weapons

Build **3662168** assigns these four weapon types through each NPC hull's `gfxTurretID` dogma attribute (245).
The integrated weapon type supplies the turret graphic and combat message identity. The host's effect 10 and dogma
attributes supply range, tracking, cycle and damage. The weapon rows have empty `dogmaEffects` and cannot activate
as fitted capsuleer weapons.

| Integrated weapon | Eden host | Graphic ID |
| --- | --- | ---: |
| Lux Kontos (34580) | Abyssal Drifter Foothold Battleship (47953) and Sleeper-site Drifter Response Battleship (37473) | 21058 |
| Lux Xiphos (47446) | Abyssal Drifter Entanglement Cruiser (47958) | 22052 |
| Lux Ballistra (88348) | Strategos Dreadnought (88154) | 28134 |
| Lux Kopis (88349) | Kobalos Frigate (88258) | 28249 |

The scanner exposes an Eden-authored encounter in Azdaja Redoubt (31000006) with one Kobalos and one Strategos.
Pinned dungeon 13008 supplies scanner metadata. Eden places both NPCs in a single grid and advances the encounter
on arrival under the resident owner. Defeating the frigate creates its catalog wreck and causes the dreadnought to
withdraw. The site follows the normal replacement deadline. Nexus Point vulnerabilities, the dreadnought superweapon
and the original Drifter Crisis progression are outside this encounter.

The Kobalos profile uses the build's default 1.0 multiplier from `client/dogmaattributes` attribute 64. Both new
hosts omit the legacy attack range and delay. Eden uses optimal plus falloff for range and allows the initial
reaction on acquisition. The existing NPC combat, damage history and Destiny adapters carry the bound weapon
ID through shots. The audit checks the deployed roster, native turret effect, weapon graphic and usable hull dogma.

Static inspection of stock `code.ccp` (SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`) found
`eve/client/script/environment/spaceObject/entityShip.pyj` reading `godmaType.gfxTurretID` in `LoadModel` at
line 41 and passing the resolved turret type to `TurretSet.FitTurret` in `FitHardpoints` at line 105.
`eve/client/script/environment/model/turretSet.pyj` resolves that item's graphic with `evetypes.GetGraphicID`
at line 349.

CCP places Strategos in the Azdaja Redoubt Nexus Point. UniWiki distinguishes the integrated Lux Kontos from
the Drifters' superweapon. The local EVE.js 261108.1 comparison used
`server/src/space/npc/trigDrifter/trigDrifterNpcCatalog.js` (SHA-256 prefix `CFA3803EA070A573`) for the Strategos SDE entity profile.
[CCP Drifter campaign report](https://universe.eveonline.com/new-eden-news/drifter-battles-turn-around-as-deathless-threaten-warden-connections) ·
[UniWiki Drifters](https://wiki.eveuniversity.org/Drifters)

**Automated validation.** `HostedDriftersFireTheirPinnedLuxWeaponsAndTheEscortKillEndsTheEncounter` passed in
8.00 seconds after a 7.74-second build. It verifies all four audit bindings, a rejected wrong binding, both newer weapons'
damage and combat messages, the shot deadline, wreck settlement, withdrawal, and replacement after checkpoint reopen.
The five-case `PinnedAbyssalWeaponsAggressAndDamageTheResidentPilot` filter passed in 12.17 seconds. The Kontos and
Xiphos cases verify applied damage and both weapon IDs in the typed shots and combat messages. The affected filter
covering integrated weapons, Agency activities, energy turrets, Abyssal rooms and Sleeper escalations passed
90 cases in 56.38 seconds before adding the two Abyssal Lux cases.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Scan the Azdaja Redoubt encounter and inspect the two Lux weapon names in incoming combat messages.

## Target scan cancellation after completion

`dogmaIM.CancelAddTarget` now cancels a pending scan while leaving a completed target lock available on both ships and
controlled structures. The pending AddTarget request still terminates with `TargetingAttemptCancelled`.

REA 6.10.1 extraction `ev_d75582391f9a8b8ca8514fb26cff5ffaa3d937ac72134307590b6d1dd5941421` identifies build 3662168
`targetMgr.pyj` (`84a954c2c07d`). `TargetMgr.CancelAddTarget`, line 1505, clears local locking UI before sending the RPC.
`TargetMgr.UnlockTarget`, line 1611, uses `RemoveTarget` for an acquired target. EVE.js 261130.2 `targeting.js`
(`f947b72b31e7`) likewise invokes its pending-only cancellation with local notification suppressed.

**Automated validation.** The 10-test exact-method filter passed in 12 seconds, including
`NativeCancellationOnlyRemovesPendingTargetScans` and `NativeStructureTargetingKeepsTheScanReplyPendingUntilTheResidentDeadline`.
The [affected-class validation](information.md#probe-scan-requests-and-ship-changes) passed 154 tests in 115.74 seconds.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.
