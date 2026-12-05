# Information modules and salvage

[Documentation index](../README.md) / [Protocol index](../protocol.md)

## Probe travel, hacking boards, and rare exploration

### Probe travel and recall

The selected probe formation starts analysis when its last probe reaches its destination. Fitted analysis time starts
at that point. The probe scanner receives the pinned warp and state events followed by the scan countdown and result.
Directional scan samples the probes' current position along their routes. An unchanged placement has zero travel time.
Eden uses 8 AU/s with a travel window of 1–15 seconds for a nonzero leg and whole-millisecond wire timing.

A manual recall accepts the probe IDs and sends distant probes toward the requesting ship's position. The return checks
the requested ship, system, and available cargo at arrival. If the ship has gone or cargo has filled, the probe becomes
available at the arrival point until its normal expiry. Probes that reach expiry first are lost. The original docking,
system-jump, and flight-time expiry recovery rules still cover active probes. Save version **269** adds nullable transit
and return data. Earlier parked probes and pending analyses retain their saved positions and deadlines. The resident
deadline index schedules return and expiry, and the checkpoint captures the routes with the analysis.

### Hacking profiles

The six board profiles vary the connected hex layout, core strength, defender count, and utility and cache density.
Caches can contain tier-appropriate defenses or any of the four utilities. Restoration selects another revealed
defense from the board seed and turn. The hardest profile adds the pinned disruptor subtype **104**, which blocks new
utility activations until defeated. Training boards retain the simpler layout. Ghost Site boards send the data style
in `OnHackingTurnComplete`. The client reserves style **2** for multicore. Alternate subtype constants without a pinned
board or icon remain prototype/client-only evidence. Eden supplies the board distributions, disruptor rule and timing.

### Rare exploration sites

| Hosted family | Pinned identities | Eden encounter rules |
| --- | ---: | --- |
| Sleeper Caches | 3 | A data control opens the recovery area, another disables timed environmental damage, and the higher tiers add a separate archive control. Relic depots can yield Sleeper data items and one-run Polarized blueprints. |
| Abandoned Research Complexes | 12 | Nullsec drone-region data sites raise a timed drone response on failure. Repeat attempts can recover drone materials and `'Integrated'` or `'Augmented'` drone blueprint copies. |
| Chemical Labs | 4 | Lowsec faction labs can release a delayed thermal pulse on failure. The data containers hold corresponding booster blueprint copies and may hold the harvesting skillbook. |
| AEGIS Capital Ship Security Facility | 1 | A lowsec data control unlocks the vault. A failed hack can summon AEGIS responders. Loot includes an Electro-Neural Signaller and security records. |

Known-space placement rotates daily and weights the three Sleeper Cache tiers by security. Container progression,
defender and damage deadlines, and cargo rights live under the existing site owner. Locked compartments are absent from
scene and inventory reads. The scan route, targeting and analyzer entry points, cargo preview, and loot transfer are the
same ones used by other exploration sites. Eden authors the room arrangements, hazard and response schedules, and
seeded reward weights. The separate AEGIS transfer and forge combat escalation, Pochven nursery encounters, Drifter
campaign sites, and wormhole escalation content belong to their encounter or campaign categories.

The pinned client evidence is `scanSvc.py:256,283–305`, `probescanning/const.py:9–14`,
`probeTracker.py:139–141,230–235,315–319`, and `hackingConstants.py:6–8,45–58`. `hackingUIConst.py:55–62`
maps the renderable defenses and core icons. The catalog extractor reads identities, analyzer attributes, rewards and
defender data for build **3662168**. EVE.js `probeSceneRuntime.js` (`80545f9b9022`) and `hackingBoardEngine.js`
(`09646b00ac9b`) supplied comparison points for scene motion and board profiles.
[Catalog fixture exporter](../../tools/Export-RareExplorationCatalog.py) ·
[CCP Sleeper Cache design](https://www.eveonline.com/news/view/new-exploration-sites-new-modules) ·
[CCP New Dawn exploration](https://www.eveonline.com/news/view/patch-notes-version-19-10-2021-11-09-1)

[Scope and validation](../feature-audit-3662168.md#scanning-hacking-and-exploration-update-december-2-2026)

## Scanner probe recovery at flight-time expiry

When a core or combat scanner probe reaches its catalog flight-time limit, Eden returns it to the active ship's Cargo Hold
if its pilot is selected in space in that system and the whole charge fits. Expiry settles the earliest deadlines first,
then probe ID. Expired probes that cannot be returned are lost. A pilot who reconnects before the deadline can still
receive the probes when their timer runs out. An expired probe from a missed offline deadline cannot be reconnected or
credited after login.
[CCP Odyssey patch notes](https://www.eveonline.com/news/view/patch-notes-for) ·
[CCP Scanning guide](https://support.eveonline.com/hc/en-us/articles/203209902-Scanning) ·
[EVE University flight-time and cargo rules](https://wiki.eveuniversity.org/Probe_scanning#Maximum_Flight_Time)

Pinned build **3662168** `scannerListEntries.py:64–94` (`38fb3c042ee0`) displays the countdown.
`scanSvc.py:123–125` (`d214a9d4a13c`) and `probeTracker.py:54–59` (`b96390790afb`) apply the server's `OnRemoveProbe`.
Local EVE.js **261108.1** `probeRuntimeState.js:183–189,364–401` (`6fc4f6953995`) expires rows at the same boundary.
Its manual recovery path announces inventory changes before deferred probe removal in `scanMgrService.js:1279–1296,2980–2990`
(`a565e0c5064a`). Eden uses its existing inventory and scanner notifications for the result.

The resident probe index tracks saved deadlines through load, changes and deletion. The server checks the due prefix
and settles the return and probe removal in one transaction. The selected session also settles a visible deadline before
sending `OnRemoveProbe`. A due expiry settles before travel, space boarding or disconnect. Deactivating a deployed probe
opts it out of automatic recovery, including on docking and jumps. Its flight timer continues and the pilot can reactivate it
or recover it manually while it is still available. [CCP QA on deactivated probes](https://forums-archive.eveonline.com/message/3106478/)

**Automated validation.** On `5991a0fb` plus the change, the exact filter passed eight cases in 26.93 seconds of runner
time. `NativeProbeFlightExpiryReturnsOnlyWholeChargesOnce` covers the native timer and resident scheduler, a new stack,
existing stacks, partial and zero capacity, and retries. `ProbeFlightExpiryPreservesPredeadlineReconnectAndNeverCreditsAnOfflineDeadline`
checks replay across reopen and expiry while disconnected. `DisconnectAtProbeFlightExpiryReturnsCargoBeforeReleasingSelection`
covers cleanup at the exact deadline. `NativeGateJumpRecoversOnlyWholeProbesThatFitAndLeavesTheRestReconnectable` checks
that an inactive probe stays behind and can still be recovered manually.

The solution built in 4.06 seconds with zero warnings or errors. The affected selection passed all 207 cases in
167.04 seconds across probe scanning, directional scanning, encounters, boarding, logoff, travel, capsuleer handoffs
and deadlines, and server service registration.
All four expiry capacity cases passed again in 26.86 seconds with zero SQL commands, connections and fitting
calculations before the deadline. The Python suites, catalog access policy, scoped formatting and documentation
checks passed. The repository-wide formatter reported six ignored Roslyn dependency XML files.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Let a short-lived scanner probe reach its flight-time limit with cargo room available
and confirm the returned stack and removal from the Probe Scanner.

## Automatic scanner probe recovery on travel

Core and combat scanner probes return to the active ship's cargo when a pilot docks at a station or Upwell structure
or completes a system jump. The same rule applies to stargates, wormholes, Ansiblex links, capital jumps, conduit
passengers, and Abyssal transfers between systems. Confirmed departure cancels a pending scan. Disconnects leave
deployed probes available for reconnection. Moon survey probes keep their own launch and departure rules.
[CCP Scanning guide](https://support.eveonline.com/hc/en-us/articles/203209902-Scanning) ·
[EVE University Odyssey notes](https://wiki.eveuniversity.org/Odyssey)

Pinned build **3662168** `scanSvc.py:152–164,356–367` (`d214a9d4a13c`) clears the client tracker on a session change.
`movementFunctions.py:504–519` (`3f4d5b5d1ed3`), `structureDocking.py:65–82` (`bcb15a43caf7`) and
`gateJumpSvc.py:99–128` (`b7cc90ea1cad`) send their travel calls directly. The separate manual recovery call appears in
`scanSvc.py:325–342,418–422`. Local EVE.js **261108.1** `scanMgrService.js:1492ff` (`a565e0c5064a`) supplies the
manual refund comparison. Eden merges returned charges into the standard cargo stack and publishes the owner's
`OnItemChange` through the existing committed inventory signal.
[CCP cargo stack fix](https://www.eveonline.com/news/view/patch-notes-version-18-12)

Eden evaluates whole active probes in ascending probe ID when cargo space is limited. Unexpired inactive probes and
probes that cannot fit stay in the departure system and can be reconnected to there. Recovery uses authoritative cargo
capacity and settles with the accepted travel transaction. Rejected travel preserves the scan and probes. Same-system
movement, direct administrative relocation, and ship changes leave probes in space. Existing checkpoints preserve the
cargo and probe changes without a migration.

**Automated validation.** On `bbce11b0` plus the change, `NativeDockRecoversPendingScannerProbesIntoExistingCargoOnce`
and `NativeGateJumpRecoversOnlyWholeProbesThatFitAndLeavesTheRestReconnectable` in `ProbeScanningTests` both passed
in 16.31 seconds of runner time. The cases cover rejection, pending scans, owner inventory notifications, finite
cargo, probe ownership and expiry, durable state and manual recovery. `DeployingATracePreservesProbesAndEnteringRecallsThem`
in `AbyssalProbeRecoveryTests` passed in 10.46 seconds and checks the cooperative admission boundary and checkpoint.
`LoginPrimesCompleteSavedLogoRowsBeforeSelectionAndAfterLogoff` in `CorporationSelectionTests` passed all four
selection and logoff cases in 11.47 seconds.

The solution built in 3.92 seconds with zero warnings or errors. The broader selection covered probe scanning,
anomalies, wormholes, Abyssal travel, stargates, docking, capital jumps, conduits, Ansiblex and hosting. It passed
264 of 265 cases in 178.16 seconds. `MissingCatalogPrintsExpectedPathAndExitsWithRedirectedInput` timed out after
15 seconds in the wider run and in isolation on both this change and the unchanged `bbce11b0` baseline.
Both Python policy suites, catalog access policy, scoped formatting and documentation checks passed.
The repository-wide formatter reported six ignored Roslyn dependency XML files.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Launch core or combat probes, take a stargate and check the returned stack in the
ship's Cargo Hold.

## Pending moon survey probes

The launching pilot receives `OnNewMoonProbe` before the matching moving ball enters the flight scene. The
client combines the original launch position and scan range with the ball's heading to show the destination
in the Moon Probe and Analysis window while the survey is pending.

Build **3662168** `moonscan.py:86–93,132–162` (`fecf9e68003f`) registers the tracker entry and reads the ball's
velocity when its matching slim item arrives. `michelle.py:970–987,1210–1234` (`7c12610fce53`) routes both a full
state and incremental additions through the ball-added callback. `moonScanner.py:272–279,309–313`
(`c8d61a6247ec`) refreshes the destination label from the tracker. The pinned Quest, Discovery, and Gaze probes
each have a 30 m radius and a maximum speed of 30,000 m/s.

Eden publishes the moving probe to the launching pilot's connection and includes active probes in same-system
flight refreshes at their current positions. At the paid deadline, any result is published before the tracker
entry and ball are removed. Docking and system departure clear the pending survey and its flight state.
EVE.js **261108.1** `surveyProbeRuntime.js:398–434,630–646,679–702` (`0a9ea2c4ca85`) supplies the trajectory and
publication order. [CCP Moon Scanning](https://support.eveonline.com/hc/en-us/articles/115005405609-Moon-Scanning) ·
[EVE University Moon Scanning](https://wiki.eveuniversity.org/Moon_mining#Moon_Scanning) ·
[Carbon Destiny free and GOTO ball fields](https://github.com/carbonengine/destiny/blob/114e89fa/src/Thunkers.cpp#L3042-L3114)

**Automated validation.** The final exact filter passed eight cases in 16.54 seconds after a 20.35-second build.
`NativeSurveyProbeReportsTheFirstHitAtItsPaidDeadline` decodes the recipient, tracker and Destiny packet order,
the probe's initial motion, and the active refresh position. It checks ordered removal at the exact deadline and
clearing across docking and undocking between monitor ticks. The geometry cases in `MoonSurveyRuleTests` retain
coverage of range and first-hit behavior. The initial two exact free-ball regression cases passed in 9.62 seconds.

The solution built in 1.17 seconds with zero warnings or errors. The affected filter passed all 147 cases in
98.37 seconds across probe scanning, moon survey geometry, missile ballpark encoding, typed flight, station undocking,
the scanner full-state binding, and the probed wormhole round trip. Both Python policy suites, catalog access policy,
scoped formatting, and local documentation checks passed. The repository-wide `Format.ps1 -Check` flagged six ignored
NuGet XML files.

**Live acceptance.** Not performed; agent client testing is disabled.

## Moon survey probe results

A launched survey probe uses the ship's position and heading to test global catalog bodies and resident structures.
The body's center must lie within the probe's catalog range. Results use the nearest surface intersection, so a
planet, station, or structure can block a moon behind it. An eligible moon yields the same ore composition used
by refineries. A moon without eligible ore and a non-moon hit both return `OnScanNoMaterials` with the
hit body's ID. The client displays an empty result for a moon and a message for a non-moon hit.

The result goes to the launching session at the paid deadline, before `OnRemoveMoonProbe`. A miss produces just the
removal event. Every accepted launch consumes one charge. Docking or leaving the system clears pending surveys.

Survey Probe Launchers I and II (**33270** and **33272**) use their normal high-slot fitting and skill checks.
The pinned type dogma lists `useMissiles` (**101**) as the default effect and survey charges (**492**) in
`chargeGroup2` (**605**). Core and expanded scanner launchers use `chargeGroup1` for scanner probes.
Build **3662168** `inventorycommon/const.py:976,1800` (`1f21e9c7f2aa`) identifies the survey launcher group and Tech I type.
The Tech II launcher declares online effect **6965**, which targets Survey skill **3551** and contributes attribute
**2701** to probe flight time. The paid survey applies its pinned −10% once to the fitted charge flight time after
the Covert Ops hull bonus. The launcher validator accepts that precise effect shape.

The build 3662168 `client/types` and `client/typedogma` records publish all three survey charges with default
effect **127** (`torpedoLaunching`), base flight time **281** and maximum scan range **2697**. Loading validates
the same range and movement profile used by the paid launch. Each probe has a base scan range of **100,000 km**.
[Published charge inventory](../ship-content-coverage.json)

| Charge | Type ID | Base flight time | Volume | Astrometrics and Survey |
| --- | ---: | ---: | ---: | --- |
| Quest Survey Probe I | 18626 | 20 min | 5 m³ | III |
| Discovery Survey Probe I | 18635 | 5 min | 10 m³ | III |
| Gaze Survey Probe I | 18637 | 2 min 30 s | 5 m³ | V |

`PublishedSurveyChargesReachTheirPinnedDeadlines` uses the pinned probe records to check inventory admission,
resident loading, first-hit composition, charge consumption and each unmodified deadline.
`SurveyChargeWithoutScanRangeFailsAuditAdmission` covers a probe with an unusable scan profile.
[Charge closure validation](../feature-audit-3662168.md#published-charge-inventory-closure)

Build **3662168** `ballparkCommon/intersection.py:11–53` (`05c60db4aaf1`) gates global balls by center distance and
ranks them by distance to the nearer geometric root. `moonscan.py:32–49,140–162` (`fecf9e68003f`) interprets the
two result events and checks the launch direction. Carbon exposes `isGlobal` and `radius` on the ball, with a
separate flag for solidity. [Carbon Destiny ball attributes](https://github.com/carbonengine/destiny/blob/main/src/Ball_Blue.cpp)

EVE.js **261108.1** `surveyProbeRuntime.js:314–395,933–956,993–1017` (`0a9ea2c4ca85`) uses the same trajectory
checks, result types, and result-before-removal order. [CCP Moon Scanning](https://support.eveonline.com/hc/en-us/articles/115005405609-Moon-Scanning) ·
[EVE University Moon Scanning](https://wiki.eveuniversity.org/Moon_mining#Moon_Scanning)

**Automated validation.** The solution built in 1.26 seconds with zero warnings or errors. The affected filter
passed 121 cases in 104.62 seconds across probe scanning, moon geometry and extraction, ammunition, pilot fitting,
the probed wormhole round trip, and the automated exploration activity. The final exact filter passed eight cases
in 25.04 seconds after a 23.83-second build. `NativeSurveyProbeReportsTheFirstHitAtItsPaidDeadline` uses resident
fitting and loading with shortened fixture timing. It covers ore, empty moons, a planet occluder, a miss, and
docking before the deadline. The `MoonSurveyRuleTests` cases cover center range, surface order, and geometric ties.

Both Python policy suites, the catalog access policy, scoped formatting, and local documentation checks passed.
The repository-wide `Format.ps1 -Check` flagged six ignored NuGet XML files.

**Live acceptance.** Not performed; agent client testing is disabled.

## Scanner probe activity

The bound system scanner accepts `SetActivityState(probeIDs, active)` for owned, unexpired probes in the current
system. It validates the whole batch before changing any probe and sends `OnProbeStateChanged` to the requesting
pilot for each changed state. Repeating the same command succeeds without sending another event. A paid analysis
locks activity changes until its deadline. New analyses accept active probes only.

Inactive probes retain their location, lifetime, deployment slot, and directional-scan presence. Pilots can
reactivate, recover, or destroy them. World version **250** saves activity with the deployed probe and loads
older probe rows as active. On entry or reconnect, Eden announces an inactive probe before sending its state.
Build **3662168** `probeTracker.py:35–43,104–114,257–265` (`b96390790afb`) initially treats each announced probe as
idle and builds a new analysis from idle probes.

Pinned `scanSvc.py:202–204,424–437` (`d214a9d4a13c`) receives the state notification and contains the activation
and deactivation callbacks that invoke the bound method with a list and a boolean. `probescanning/const.py:9–13`
(`d6299e35cc81`) assigns **0** to inactive and **1** to idle. EVE.js **261108.1** `scanMgrService.js:2992–3010`
(`a565e0c5064a`) also resolves controllable probe IDs and returns `None`. Its `probeRuntimeState.js:496–524`
(`6fc4f6953995`) records the matching state values. [EVE University probe scanning](https://wiki.eveuniversity.org/Probe_scanning) ·
[CCP scanning guide](https://support.eveonline.com/hc/en-us/articles/203209902-Scanning)

**Automated validation.** The exact filter passed three cases in 31.35 seconds after an 18.02-second build.
`NativeProbeActivityIsPrivateAtomicAndReplayedAfterCheckpoint` exercises the native binding and notification envelope,
batch rejection, the paid scan deadline, checkpoint replay, recovery, and destruction.
`Version249UpgradePreservesDeployedProbesAsActive` upgrades a saved deployed probe.
`DirectionalScanTracksDeployedProbeLifecycleThroughWarmResidentReads` verifies that an inactive probe remains visible
at its saved position through restart and disappears at expiry.

The solution built in 1.19 seconds with zero warnings or errors. The affected filter passed all 70 cases in
85.05 seconds across `ProbeScanningTests`, `ProbeScanningRuleTests`, directional scanning, native call routing,
`ProbedWormholeSupportsRoundTripHarvestAndPersistentPolarization`, and `ExplorerBuysFitsScansHacksAndSellsSiteLoot`.
The Python policy suites, client route audit with its pinned `xdis` dependency, catalog access policy, scoped formatting,
and documentation checks passed. The repository-wide `Format.ps1 -Check` flagged six ignored NuGet XML files.

**Live acceptance.** Not performed; agent client testing is disabled.

## Scanner quality assurance controls

The bound system scanner exposes `QAOverrideProbeExpiry(durationMilliseconds)` and `QAScanSites(siteIDs)` to
connections with the QA account role in space. The expiry command applies a new deadline to the pilot's unexpired
probes in the current system. The updated deadline is checkpointed with each probe and drives ordinary expiry,
including client removal and eligible charge recovery. The client updates its displayed countdown from the same
millisecond duration.

The site command accepts one Python tuple containing numeric site IDs or scanner target IDs. An empty tuple selects
all available local signatures. It returns a Python list of native scan results with certainty 1 and exact positions,
which the client injects into the current system's scanner results. Eden persists resolution for the selected pilot
and uses it for ordinary warp and bookmark eligibility. Project contributions require the ordinary probe scan.
The shared availability check recognizes phased mining fields and current militia Rendezvous signatures.

Pinned build **3662168** evidence comes from `scanSvc.pyj` (`fc12a2f08313`), the QA duration picker in
`probeScannerPalette.pyj` (`9e33d7171bb51`), and the role-gated selection menu in `scanResults.pyj` (`ea5982e1e5c5`).
Local EVE.js **261130.2** `scanMgrService.js` and `probeRuntimeState.js` corroborate the expiry scope and the
resolved signature reply. [EVE University probe scanning](https://wiki.eveuniversity.org/Probe_scanning)

**Automated validation.** The exact filters `NativeQaProbeExpiryTracksTheExactResidentDeadline` and
`NativeQaSignatureScanResolvesOnlyRequestedLiveSites` passed in a three-case run after a 52.30-second build. The
test runner took 22.54 seconds. Coverage includes account roles, cross-pilot isolation, millisecond deadlines,
checkpoint reopening, selected and all-signature replies, and phased field resolution. The route classifier
passed 21 cases and recognizes both scanner pairs as ordinary handler candidates.

## Cargo scans preview exploration caches

Pilots can use a cargo scanner on a locked data, relic, Ghost Site, or Sleeper cache in scanner range. Eligible
militia Operations Center containers follow the same scan path and retain their faction and system eligibility rules.
At the paid deadline, a scan of a sealed cache projects the same rewards that a successful hack would create from
its saved loot seed. Scanning leaves the cache sealed, creates no inventory, and leaves the Ghost Site timer and
loot rights intact. Once hacked, the scan reads the remaining inventory, including any partial withdrawals.

The scan rechecks the target lock, system, surface range, and cache availability at completion. Retirement,
destruction, or expiry can cancel the result. A regular Ghost Site cache stops disclosing at the exact response
deadline. The bonus cache follows its existing exemption from that blast.

Build **3662168** `shipUI.py:1071–1077` (`e3e6aa0a13bc`) opens the cargo-scan result using the target ID.
`shipscan.py:156–171,193–216` (`27358550b63e`) resolves the target's visible name and reads the `(typeID, quantity)`
pairs. A licensed Ghost Site blueprint copy uses the ordinary **−2** quantity marker. EVE.js **261108.1**
`scannerModuleRuntime.js:427–478,503–551` (`1f5ddd4448f6`) rechecks the lock and range and sends the result to the
scanning session at completion. [EVE University relic and data sites](https://wiki.eveuniversity.org/Relic_and_data_sites#Tips_and_tricks) ·
[EVE University Ghost Sites](https://wiki.eveuniversity.org/Ghost_Sites#Getting_loot)

**Automated validation.** The exact method filter passed five cases in 20.06 seconds after a 15.09-second build.
`NativeCargoScanPreviewsStableExplorationLootAndThenReadsOnlyRemainingItems` compares repeated native data and relic
scans with the analyzer payout and rescans after a withdrawal. `NativeGhostCargoScanPreviewsLicensedBlueprintWithoutReleasingLoot`
checks the paid deadline, private result, and one-run copy on payout. `GhostCargoScanRechecksResponseDeadlineAndPreservesBonusCaches`
checks ordinary and bonus caches at the exact blast deadline.

The solution built in 4.52 seconds with zero warnings or errors. The affected filter passed all 237 cases in
177.49 seconds across `Information`, `TargetingTests`, `HackingWorldTests`, `HackingRuleTests`, `GhostCargoScanTests`,
`DedAndGhostSiteTests`, `SleeperGuardedSiteTests`, and `ExplorerBuysFitsScansHacksAndSellsSiteLoot`. Both Python suites,
the catalog access policy, scoped formatting, line-width checks, and local documentation links passed.
The repository-wide `Format.ps1 -Check` flagged six ignored NuGet XML files.

**Live acceptance.** Not performed; agent client testing is disabled.

## Cargo scans for field containers and blueprints

Cargo scanners can inspect a locked jetcan, deployed reusable container, ejected Upwell Hangar Container, or
Planetary Launch Container. The scanner rechecks system, surface range, and container availability at the paid
deadline. Recovering the last item from a jetcan or reaching a container's effective expiry can cancel disclosure.
The result belongs to the scanning pilot. Opening and taking items still use their existing range, password, and
loot-rights checks. Scans reveal one layer of carried container contents relative to the target.

Cargo results distinguish blueprint copies from originals in ship holds, wrecks, field containers, and the first
layer of carried inventory. Singleton copies use **−2**, singleton originals use **−1**, and packaged originals
use their positive stack quantity. Courier escrow uses the same quantity rules. Stored blueprint runs, ownership,
and quantities stay intact.

Build **3662168** `shipscan.py:193–216` (`27358550b63e`) reads signed quantity from `OnCargoScanComplete`.
`appConst.py:2000–2001` (`b424150a6925`) identifies the original and copy singleton markers. The pinned
`inventorycommon/const.py:2753–2766` (`1f21e9c7f2aa`) lists environment container groups and distinguishes the
Cargo Container, Hangar Container, and Planetary Launch Container identities. Small reusable types such as
Small Audit Log Secure Container **17363** omit a type-specific dogma signature radius. Eden uses their physical radius
when deployed, following EVE.js **261108.1** `inventorySpaceEntity.js:759–783` (`b55fcd5a1585`). Its
`scannerModuleRuntime.js:103–109,164–237`
(`1f5ddd4448f6`) uses the target's direct cargo, one-layer container projection, and signed blueprint quantities.
[EVE University cargo scanning](https://wiki.eveuniversity.org/Cargo_scanning) ·
[CCP Retribution patch notes](https://www.eveonline.com/news/view/patch-notes-for-retribution-1)

**Automated validation.** The exact method filter passed eight cases in 19.56 seconds after a 28.40-second build.
`NativeCargoScanPreservesBlueprintQuantitiesInShipAndWreckHolds` verifies ordinary and nested blueprint quantities,
one-layer disclosure, the paid deadline, and unchanged custody. `NativeCargoScanReadsForeignJetcanAndStopsWhenItsLastStackIsRecovered`
exercises native locks and completion at scanner range, including removal during a paid cycle.
`CargoScanReadsLockedAuditCanContentsWithoutOpeningTheCanAndStopsAtEffectiveExpiry` verifies native targeting,
the 10 m physical radius with the 100 m generic dogma default present, password-protected contents, and the anchored
deadline. `CargoScanReadsUpwellAndOrbitalLootOnlyInSystemAndModuleRange`
and `NativeCargoScanShowsOnlyImmediateCourierEscrowAssets` verify ejected and sealed cargo paths.

The solution built in 0.87 seconds with zero warnings or errors. The affected filter passed all 216 cases in 139.77 seconds.
It included `Information`, `Loot.JettisonTests`, `Inventory.CargoContainerAssemblyTests`, `Persistence.CourierContractTests`,
`PilotSessions.CourierServiceTests`, `Targeting.TargetingTests`, the planetary command-launch collection case, and the
wormhole structure-loot case. Both Python suites, the catalog access policy, scoped formatting, line-width checks,
and local documentation links passed. The repository-wide `Format.ps1 -Check` flagged six ignored NuGet XML files.

**Live acceptance.** Not performed; agent client testing is disabled.

## Ship scans identify loaded charges

Ship scanners include ammunition, scripts, and other charges loaded in fitted modules on piloted ships, vacant hulls,
and Upwell structures. A successful scan reads the magazines at the paid deadline. Reserve stacks in holds or bays
stay in the respective cargo or inventory view. Results group the revealed stacks by type and sum their actual quantities.

Within a ship scanner's optimal, it reports every fitted module and loaded stack. In falloff, each fitted module and
each magazine stack is sampled independently. Upwell scans return the complete fit and its loaded charges through
their permitted falloff range.

Build **3662168** `shipUI.py:1060–1069` (`e3e6aa0a13bc`) receives `OnShipScanCompleted` with a hardware list.
`shipscan.py:73–88,109–116` (`27358550b63e`) reads each `(typeID, quantity)` pair and displays charge types in the
**Charges** section. EVE.js **261108.1** `scannerModuleRuntime.js:269–296` (`1f5ddd4448f6`) includes loaded charges in
its fitted-item sampling. `moduleRuntimeCallbacks.js:810–843` (`60ed639a267d`) reads that inventory by target identity.
Eden reads the positive charge stacks attached to the fitted modules and returns the existing hardware format.
[CCP Retribution patch notes](https://www.eveonline.com/news/view/patch-notes-for-retribution-1) ·
[EVE University ship scanning](https://wiki.eveuniversity.org/Ship_scanning)

**Automated validation.** The exact method filter passed four cases in 17.46 seconds after a 12.99-second build.
`PaidShipScanReadsCurrentMagazineQuantitiesAndSamplesEachStackInFalloff` checks a real partial unload during
a paid scan, the current magazine totals, and independent results for ammunition, scripts, and their modules.
`NativeScannerReportsTheLockedEjectedHullOnlyToTheOperator` checks loaded quantities and reserve cargo in their
respective native replies. `NativeShipScannerReturnsCompleteUpwellFitThroughFalloffAndCancelsAfterDestruction`
checks an Upwell magazine quantity change, complete falloff results, and exclusion of the structure's reserve supply.

The solution built in 11.86 seconds with zero warnings or errors. The `Information`, `Ammunition.AmmunitionTests`,
`Structures.StructureAmmunitionTests`, `Persistence.SpaceBoardingTests`, and `Persistence.SupportModuleTests` filter
passed all 198 cases in 158.78 seconds. Both Python suites, the catalog access policy, scoped formatting, line-width
checks, and local documentation links passed. The repository-wide `Format.ps1 -Check` flagged six ignored NuGet XML
files under `.artifacts`.

**Live acceptance.** Not performed; agent client testing is disabled.

## Directional scans detect deployed probes

Directional scan shows deployed core and combat scanner probes within the current cone and range. This gives pilots
warning of nearby combat probing even when the launching ship is cloaked. A probe appears at launch and moves to its
committed formation position when the owner starts an analysis. Recovery, destruction, and the exact expiry deadline
remove it from subsequent scans. A saved, unexpired probe appears at its last committed position after restart.

Build **3662168** sends `ConeScan(angle, range, x, y, z)` from `directionalScanSvc.py:33–47` (`cf8e80270268`).
`directionalScannerPalette.py:593–657` (`3ce8ac052793`) accepts `id`, `typeID`, and `groupID`. It uses the catalog
name as a fallback and shows a dash for distance when the contact has no ball on grid. `inventorycommon/const.py:883`
(`1f21e9c7f2aa`) assigns scanner probes to group **479**. Eden's response contains those same three fields.

EVE.js **261108.1** uses each deployed probe's identity and position in `probeSceneRuntime.js:44–88,122–161,191–203`
(`80545f9b9022`). `scanMgrService.js:513–566,2654–2705` (`a565e0c5064a`) supplies the native directional contact
shape and filters the current system scene by cone and range. Eden indexes saved probes by system and refreshes the
probe view on committed position or membership changes. It checks expiry on each scan, including on warmed reads.
[EVE University directional scanning](https://wiki.eveuniversity.org/Directional_Scanning)

**Automated validation.** The exact method filter passed both cases in 14.39 seconds after a 12.62-second build.
`DirectionalScanReturnsTheNativeContactForACloakedPilotsProbe` checks the three-field reply, catalog name,
hidden launcher ship, and zeroed location coordinates. `DirectionalScanTracksDeployedProbeLifecycleThroughWarmResidentReads`
checks different systems, launch, formation movement, cone and range, recovery, destruction, restart, and exact expiry.
Repeat scans on the warmed resident view used zero SQL commands, connections, and fitting calculations.

The solution built in 0.87 seconds with zero warnings or errors. The `Information`, `Exploration.ProbeScanning`, and
`Persistence.WorldMigrationTests` filter passed all 182 cases in 159.51 seconds. Both Python suites, the catalog
access policy, scoped formatting, line-width checks, and local documentation links passed. The repository-wide
`Format.ps1 -Check` flagged six ignored NuGet XML files under `.artifacts`.

**Live acceptance.** Not performed; agent client testing is disabled.

## Combat probes resolve contacts in space

Combat probes can locate piloted and vacant ships, deployed drones and fighters, Upwell structures, and supported
public NPC and deployable contacts. Core probes continue to contribute to cosmic signatures. Only the combat probes
in a mixed formation contribute to contact results. Results sample the contacts in the current solar system at the
paid scan deadline. Your own ship and cloaked ships are excluded, and vacant hulls are sampled at their current drift
position. The scan uses the target's sensor strength and signature radius along with probe coverage and geometry.

Partial results reveal the inventory group at **25%** and type at **75%**. A **100%** contact stores the exact scan
point for warp and Save Location. Moving ships can leave that point after the scan. The next completed scan replaces
the available contact results, and changing your selected pilot or location clears them. Automatic signature updates
retain the current contact results. Coordinate warps use the existing deadspace destination rules. Saved locations are
ordinary coordinate bookmarks. The client can also use its ordinary item warp when a structure is in its positional tracker.

Build **3662168** marks combat probes with dogma attribute **1413**, `probeCanScanShips`.
`probescanning/const.py:15–43` (`d6299e35cc81`) defines the thresholds and scan groups.
`probescanning/util.py:22–34` (`b2907702ba41`) recognizes a full result from its tuple `data`.
`probescanning/results.py:38–110` (`660d41665447`) uses scalar deviation around `pos` for other results.
`menusvc.py:1405–1431` (`8cfb42a501b7`) calls `CmdWarpToStuff("scan", resultID)` with the numeric contact ID.
`bookmarkSvc.py:624–632` (`820964a0c60f`) passes that same ID to `BookmarkScanResult`.
EVE.js **261108.1** `probeScanRuntime.js:408–456,518–635,781–836` (`4973d4afe1c4`) supplies a comparative model
for target eligibility, strength, and numeric result identity. `probeScanWarpAuthority.js:77–125` (`6772e8390a7d`)
uses the last completed same-system scan and its sampled point. Eden applies its deterministic formation solver and
uses the existing Blue tuple and Destiny point warp formats. [EVE University probe scanning](https://wiki.eveuniversity.org/Probe_scanning) ·
[Carbon Blue tuple encoding](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp) ·
[Carbon Destiny warp movement](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ball.cpp)

**Automated validation.** The exact method filter passed six cases in 20.71 seconds after a 16.93-second build.
`NativeCombatProbeScanWarpsToTheLatestPerfectContactOnly` covers the exact deadline, native warp and bookmark routes,
session isolation and later target movement. `OnlyCombatProbesBuildContactCertaintyInAMixedFormation` verifies mixed
probe eligibility. `CombatProbeSourcesSampleVacantMotionAndOnlyIncludeDeployedObjects` exercises current vacancy
motion, drones, fighters, structure unanchoring and gate cloak expiry. `ContactCertaintyUsesSignatureRadiusAndSensorStrength`
checks partial and exact results. `AutomaticSignatureRefreshRetainsLatestCombatProbeRows` checks the contact rows
survive an automatic signature refresh and clear on location release.

The solution built in 1.00 second with zero warnings or errors. The affected filter passed all 126 cases in 143.75
seconds. It covered `ProbeScanning`, `HackingWorldTests`, `WormholeTravelTests`, `CareerExplorerTests`,
`BookmarkServiceTests`, `FlightBoundaryTests`, and `ExplorerBuysFitsScansHacksAndSellsSiteLoot`. Both Python suites,
the catalog access policy, scoped formatting, line widths, and local documentation links passed. The repository-wide
`Format.ps1 -Check` flagged six ignored NuGet XML files under `.artifacts`.

**Live acceptance.** Not performed; agent client testing is disabled.

## Targeted scans of vacant hulls

Cargo and ship scanners accept a completed lock on a visible, unpiloted hull in the same system.
Both measure surface range from the hull's current motion anchor at activation and at the paid deadline.
A hull that drifts out of the module's range before completion yields no result and the scanner keeps its paid cooldown.
Cargo scans apply the hull's catalog resistance and report its holds using the existing container disclosure rules.
Ship scans sample the hull's fitted items using the normal falloff rules and report the saved capacitor charge using
the unpiloted hull's catalog capacity and recharge rate. The result goes to the pilot who started the scan.

Build **3662168** `godma.py:2052–2075` (`3c95f8e99668`) binds `Activate(moduleID, effectName, targetID, repeat)`.
`shipUI.py:1060–1079` (`e3e6aa0a13bc`) receives `OnCargoScanComplete(targetID, rows)` and
`OnShipScanCompleted(targetID, capacitorCharge, capacitorCapacity, rows)`. `shipscan.py:49–88,193–216`
(`27358550b63e`) interprets rows as type and quantity pairs. The build catalog gives Crane type **12729** a
`cargoScanResistance` of **1.0** and Ship Scanner I type **443** an optimal of **50 km** and a falloff of **30 km**.

EVE.js **261108.1** `scannerModuleRuntime.js:431–584` (`1f5ddd4448f6`) checks the target ID, completed lock and
current surface range. `moduleRuntimeCallbacks.js:805–908` (`60ed639a267d`) reads inventory by hull ID and sends the
result to the activating session. Its ejection path keeps the hull entity and writes its capacitor condition during
space persistence. Eden uses its catalog hull attributes for vacant ships. The exact retail capacitor modifiers after
ejection remain unverified. [EVE University cargo scanning](https://wiki.eveuniversity.org/Cargo_scanning) ·
[EVE University ship scanning](https://wiki.eveuniversity.org/Ship_scanning) ·
[CCP Retribution patch notes](https://www.eveonline.com/news/view/patch-notes-for-retribution-1)

**Automated validation.** The exact method filter passed five cases in 17.87 seconds after a 15.33-second build.
`NativeScannerReportsTheLockedEjectedHullOnlyToTheOperator` verifies native results, saved capacitor charge and privacy
at the paid deadline. `LockedVacantHullDriftingOutOfRangePreventsScanDisclosureAndFurtherPayment` verifies the range
boundary for both scanners, and `VacantBlockadeRunnerRetainsCargoScanImmunityWithoutChargingTheScanner` verifies immunity
before payment. The solution built in 0.90 seconds with zero warnings or errors. The affected `Information`,
`Persistence.SpaceBoardingTests`, `PilotSessions.SpaceBoardingTests`, and `Targeting.TargetingTests` filter passed all
134 cases in 108.70 seconds. Both Python suites, the catalog access policy, scoped formatting, and line-width checks
passed. The root `Format.ps1 -Check` flagged six ignored NuGet XML files under `.artifacts`.

**Live acceptance.** Not performed; agent client testing is disabled.

## Directional scans follow vacant hull drift

Directional scan tests a vacant hull against the cone and range at the time of the scan. It samples the same
saved motion anchor as the flight scene and boarding. A moving hull can enter or leave the cone between scans,
and collision updates change the next bearing even when the scanner's contact cache is already warm. After
a checkpoint and restart, the hull drifts from the saved collision position and velocity. A successful
boarding returns the hull to the live pilot position source.

Build **3662168** `menuFunctions.py:178–207` (`a9c1c4c49984`) invokes `Eject()`. The scanner passes its five
cone arguments through `directionalScanSvc.py:34–50` (`cf8e80270268`) and reads the resulting
`id`, `typeID`, and `groupID` in `directionalScannerPalette.py:593–657` (`3ce8ac052793`). EVE.js **261108.1**
`transitions.js:3055–3069` (`89ae36918b01`) and `scene/sessions.js:1477–1508` (`041bb640c7a7`) leave the
old hull in space on ejection. `stopSpeedCommands.js:87–135` (`d27031e2bcb5`) applies STOP while keeping its
velocity. `scanMgrService.js:513–566,2654–2705` (`a565e0c5064a`) uses the current position of the ship.
Eden samples its existing STOP motion model for the position used by the cone.
[CCP on boarding and ejection](https://support.eveonline.com/hc/en-us/articles/5166514480796-Boarding-and-Ejecting) ·
[EVE University on scanning unpiloted ships](https://wiki.eveuniversity.org/Directional_Scanning) ·
[Carbon Destiny STOP at 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)

**Automated validation.** The exact `Test-Feature.ps1` filter passed four cases in 16.41 seconds after a
27.85-second build. `DirectionalScanSamplesDriftingEjectedHullWithWarmResidentReads` covers fractional motion
across cone and range boundaries, with combat objects enabled and disabled. The warmed scans used zero SQL
commands, zero connections, and zero fitting calculations. `PilotedShipBumpsVacantHullAndBoardingUsesCheckpointedMotion`
checks the warmed scan after a collision, the persisted fallback, the reopened resident world, and boarding.

The solution built in 0.90 seconds with zero warnings or errors. The affected filter passed all 145 cases in
120.85 seconds. It selected `Information`, `Persistence.SpaceBoardingTests`, `PilotSessions.SpaceBoardingTests`,
`Flight.ShipCollisionTests`, `Flight.FlightBoundaryTests`, `Capsuleers.PatrolHuntTests`, and the bound maintenance
bay scoop case. Both Python suites, the catalog access policy, scoped formatting and line-width checks passed.
The root `Format.ps1 -Check` flagged six ignored NuGet XML files under `.artifacts`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Eject from a moving ship and use a second pilot's narrow directional scan to
observe the old hull passing through the cone while it coasts.

## Directional scans for deployed cargo

Directional scan can locate deployed reusable containers, ejected Upwell Hangar Containers, and Planetary
Launch Containers within the existing cone and range. Results use each object's ID and catalog type, including
types 41567 and 2263 for the Upwell and planetary containers. Reusable containers retain their configured names
in the scanner and can appear while anchored or free-floating. A name lookup for an off-grid object uses the
scanning session's latest successful scan.

The scanner reads saved deployment positions. Deploying, renaming, or recovering a container invalidates the
affected system's cached scan results. Expiry removes a contact at its deadline. A pending anchor transition
uses the expiry derived from its saved completion time, including when anchoring crosses downtime. This read
leaves the transition and the container's contents to their existing World owners.

Build **3662168** `directionalScanSvc.py:34–50` (`cf8e80270268`) calls bound
`ConeScan(angleRadians, rangeMetres, x, y, z)`. `directionalScannerPalette.py:593–657` (`3ce8ac052793`) primes
locations by ID and applies the chosen preset to the returned group. The stock Loot preset includes cargo,
wreck, secure, and freight groups. The stock All preset also includes audit-log secure containers. Those groups
are present in `res:/staticdata/defaultOverviews.fsdbinary` (`33c7470bc3a2`).

EVE.js **261108.1** `scanMgrService.js:502–566,2586–2706` (`a565e0c5064a`) confirms the catalog immunity
check and the result row containing `id`, `typeID`, and `groupID`. The installed build catalog has no
immunity override for the supported container types. The existing Blue list and location-name replies carry
the scanner results.
[EVE University directional scanning](https://wiki.eveuniversity.org/Directional_Scanning) ·
[Carbon Blue list encoding at fcbf0c2](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp#L1273)

**Automated validation.** The exact `Test-Feature.ps1` filter passed three cases in 13.50 seconds after
a 27.39-second build. It selected `DirectionalReusableContainerLaunchRenameAndScoopRefreshTheBoundScanner`,
`DirectionalScanWarmCacheFindsHangarAndPlanetaryLootUntilExactExpiry`, and
`DirectionalScanUsesEffectiveAnchorExpiryAndPicksUpRenewal`. The cases check the native result and name replies,
same-tick changes after warming the scan, expiry at the exact tick, and the anchor transition across downtime.
Repeated warmed scans used zero SQL commands, zero connections, and zero fitting calculations.

The solution built in 1.08 seconds with zero warnings or errors. The affected filter passed all 185 cases in
121.60 seconds. It selected `Information`, `Loot.JettisonTests`, `Loot.WreckTests`,
`Planetary.PlanetaryIndustryTests`, and `Structures.AssetSafetyTests`. Both Python suites, the catalog access
policy, scoped formatting, line-width, and protocol link checks passed. The root `Format.ps1 -Check` flagged
six ignored NuGet XML files under `.artifacts`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Launch a secure container and scan for it from off-grid using the Loot preset.
Rename it on grid and verify that the next scan shows the new name. Scoop it and confirm it disappears from the scan.

## Lost probe reconnection

An explicit `ReconnectToLostProbes` request replays the pilot's unexpired deployed probes in the current system.
The request can restore a lost client view even when the server already published those probe IDs earlier in the
session. Probe expiry still produces the normal removal notifications.

Build 3662168 `scanSvc.pyj` calls the bound scanner without arguments and forwards `OnNewProbe` to
`probeTracker.pyj`, which stores it by probe ID. The local EVE.js `scanMgrService.js` (`a565e0c5064a`) also
replays the probes on reconnect. The resident regression checks a second replay, expiry and unchanged launcher charges.
[CCP scanning guide](https://support.eveonline.com/hc/en-us/articles/203209902-Scanning)

## Cargo scanning courier packages

A cargo scan now reveals the immediate contents of an intact courier package carried in a scannable hold.
The scanner resolves Plastic Wrap by its committed package ID and reads the top-level entries still held in
escrow. An in-progress delivery and an intact failed package both remain scannable. Nested containers or
ships appear by type and quantity, with their contents and fittings hidden. Singleton blueprint originals and
copies use the native quantity values **−1** and **−2** respectively.

The resident scanner reads the current package at the paid deadline. The scanner can be operated by a pilot
outside the contract, and the result goes only to the initiating session as an ordinary
`OnCargoScanComplete` list of type and quantity pairs. Escrow, wallet and package custody retain their usual
access rules. Unknown or unlinked Plastic Wrap is reported as a normal item. Contract creation retains its
existing prohibition on including an existing courier package in a new contract.

Build **3662168** identifies Plastic Wrap as type **3468**, freight container group **649**, and Cargo Scanner
effect **47**, `cargoScan`, with range attribute **126**. The [native scanner record](#native-scans-and-targeting)
establishes the pinned notification shape. EVE.js 261108.1 reads one layer of courier and ordinary containers in
`space/modules/scannerModuleRuntime.js`, SHA-256 `1F5DDD4448F6A0C94ACBB38E3A206ACFE08C9900208C3E7FEC39C56D2C3B85DC`.
[EVE University cargo scanning](https://wiki.eveuniversity.org/Cargo_scanning)

**Automated validation**

An isolated build of `81a2764d` plus this change passed with zero warnings or errors in 10.60 seconds. Exact
filter `FullyQualifiedName=Eden.Protocol.Tests.Information.InformationTests.NativeCargoScanShowsOnlyImmediateCourierEscrowAssets`
passed both cases in 9.49 seconds. The tests create, accept and load a real resident courier contract, scan
it as a non-party and check the same disclosure from a sealed failed delivery. They check private results,
nested contents, blueprint quantities and escrow preservation.

The selection covering `InformationTests`, `CourierContractTests` and `CourierServiceTests` passed all
79 cases in 56.81 seconds. The changed C# files passed formatting and line-width checks.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

Scan a hauling ship carrying a courier package with a blueprint and a container. Verify the scanner sees the
blueprint and container type and that the package remains sealed.

## Cargo scans through containers

A paid cargo scan shows the immediate contents of ordinary, secure, audit-log and freight containers found in
scannable holds. It omits the outer container and reports any container found inside it as an item. Deeper contents stay
hidden. The scan reads the container owner's ordinary, locked and unlocked rows at the cycle deadline. Items keep their
existing access restrictions. [Courier package scans](#cargo-scanning-courier-packages) use the escrow manifest.

CCP's Revelations II patch notes document scanning cargo containers. EVE University and the EVE.js 261108.1 scanner
reference describe the one-layer limit. The pinned 3662168 catalog uses container groups **12**, **340**, **448** and
**649**. Eden uses the existing `OnCargoScanComplete` item-type and quantity pairs for inner rows.
[CCP Revelations II patch notes](https://www.eveonline.com/news/view/revelations-ii-patch-notes-features-fixes-and-improvements-1) ·
[EVE University cargo scanning](https://wiki.eveuniversity.org/Cargo_scanning)

**Automated validation.** `NativeCargoScannerRevealsOneContainerLayerWithoutChangingContents` passed in 1.17 seconds
of test execution. The resident protocol case checks the paid deadline, one-layer disclosure from a password-protected
container, privacy of the result and preservation of item locations and access settings.

**Live acceptance.** Not performed; agent client testing is disabled.

## Ship scanning Upwell structures

A locked, targetable Upwell structure within ship-scan range now returns its complete fitted hardware and current
capacitor through `OnShipScanCompleted`. The scan uses the structure's surface distance, including normal scanner falloff
for range eligibility. Every fitted combat module, rig and service module is reported, including offline fittings.
Repeated modules are counted by type. The scanner reads the committed structure fit, [loaded charges](#ship-scans-identify-loaded-charges),
and capacitor at the paid deadline. Destruction, lost locks and invalid range cancel the result without refund. The scan belongs
to the initiating pilot and works without docking or fitting access.

EVE University documents complete Upwell scan results. The EVE.js 261108.1 scanner admits structures through its standard
target-inventory callback. Eden uses the same native result arguments as ship scans, verified against the pinned client
under [native scans and targeting](#native-scans-and-targeting). The pinned Astrahus profile **35832** supplies a **45 km**
radius and **200,000 GJ** base capacitor. [EVE University ship scanning](https://wiki.eveuniversity.org/Ship_scanning)

**Automated validation.** `NativeShipScannerReturnsCompleteUpwellFitThroughFalloffAndCancelsAfterDestruction` passed in
1.63 seconds of test execution. Its resident protocol flow checks the complete offline equipment and service fit,
capacitor, owner-independent access, private results and destruction before disclosure. The initial fixture registered the
structure without a valid inventory owner. The passing case creates the owning corporation through the resident service.

**Live acceptance.** Not performed; agent client testing is disabled.

## Ship scanner falloff

Ship scanners can complete a paid scan beyond optimal range. Ship Scanner I has **50 km** optimal and **30 km** falloff.
The compact scanner has **55 km + 33 km**, and Ship Scanner II has **60 km + 36 km**. Build 3662168 binds optimal
attribute **125** and falloff attribute **510** to `shipScan`, effect **46**. Attribute 510 defines the distance beyond
optimal at which accuracy is halved.

Eden uses surface distance and accepts targets through one falloff beyond optimal. At the paid deadline, the scanner
checks the current distance again. Inside optimal it reveals all fitted hardware. In falloff it rolls each fitted item
independently with reveal probability `0.5 ^ (((distance - optimal) / falloff) ^ 2)`. Results combine revealed items of
the same type and report the target's current capacitor. Moving beyond the allowed range before completion suppresses
the result and retains the scanner's paid cooldown.

The falloff curve, cutoff and per-item sampling follow the EVE.js scanner reference, `server/src/space/modules/scannerModuleRuntime.js`
in release 261108.1. CCP's balance record supplies the scanner ranges, and its Retribution notes confirm that scans can
omit hardware but report truthful quantities. [CCP scanner balance](https://www.eveonline.com/news/view/rebalancing-eve-one-module-at-a-time) ·
[CCP Retribution patch notes](https://www.eveonline.com/news/view/patch-notes-for-retribution-1) ·
[EVE University ship scanning](https://wiki.eveuniversity.org/Ship_scanning)

**Automated validation.** The focused methods `ShipScanAccuracyFollowsOptimalAndFalloffBoundaries` and
`PaidShipScansSampleCurrentFalloffWithoutInventingHardwareOrChargingForRejectedActivation` passed all six cases in
5.02 seconds of combined case time. They cover the range boundaries, exact half accuracy at one falloff, truthful item
counts, movement out of range during a paid scan and payment and cooldown behavior.

**Live acceptance.** Not performed; agent client testing is disabled.

## Cargo scan immunity

Cargo scanners reject a fully resistant ship before spending capacitor, starting a cooldown or publishing a scan effect.
The resident scan owner checks the target's current resistance again at the paid deadline before reading its cargo. If the
target gains immunity during the cycle, the scanner finishes without a result and retains the paid capacitor and cooldown.
Ship scanners can still read the target's fitting. The native scan notifications use the existing [scanner contract](#native-scans-and-targeting).

Build 3662168 identifies this property as dogma attribute **188**, `cargoScanResistance`. The Crane, Prorator, Prowler,
Viator, Deluge, Boobook, Cenotaph and Tholos all have value **1.0**. The Serpentis Battlecruiser catalog profile **38657**
has **1.1**. Pilot targets use their effective fitted attributes and NPC targets use their catalog attributes. Eden uses
the threshold **1.0** for full immunity. [EVE University cargo scanning](https://wiki.eveuniversity.org/Cargo_scanning) ·
[CCP Retribution patch notes](https://www.eveonline.com/news/view/patch-notes-for-retribution-1.1)

The EVE.js 261108.1 `server/src/space/modules/scannerModuleRuntime.js` reference uses the same attribute and rejects
fully resistant targets before activation. Its source SHA-256 is
`1F5DDD4448F6A0C94ACBB38E3A206ACFE08C9900208C3E7FEC39C56D2C3B85DC`.

**Automated validation.** `CargoScanImmunityIsEnforcedBeforePaymentAndAtDisclosure` passed both resident protocol
cases in 2.43 seconds of combined case time. The Crane fixture checks the failed activation, the still-functional ship
scan and a paid scan whose target regains immunity before disclosure.

**Live acceptance.** Not performed; agent client testing is disabled.

## DED complexes and Ghost Sites

**DED complexes.** High- and low-security systems in the corresponding pirate regions can spawn Serpentis Drug Outlet
(1/10, dungeon 116) and Guristas Scout Outpost (4/10, dungeon 2249). Resolve the combat signature and use the
acceleration gates to move between shared pockets. Room coordinates use pinned placements relative to their entry
beacons. Eden spaces the rooms 50,000 km apart. The entry lobby and later rooms spawn their saved encounters on arrival.
Ordinary warps into inner pockets redirect to the lobby from outside the complex. Within the complex, use the gates.
Each gate model faces its destination pocket. [Acceleration gate facing](agents.md#acceleration-gate-facing--november-15-2026)

The Drug Outlet's room sequence is 4437, 4434, 4435, 4436. Gate objects 96282, 96198 and 96203 use pinned ship
type list 482. The last gate requires clearing the retail pocket and a Drugdealer Passcard to Storage Area (17892)
from the Drugstore Overseer (17890). A paid key unlock is saved per pilot until the next downtime boundary. The
Scout Outpost's sequence is 18985, 18983, 18984. The entrance uses list 382 and the inner gate uses list 387 and
requires clearing the perimeter. Rejected activations leave cargo unchanged.

The Drugstore Overseer also drops sixth-tier effects (19405). The Financing Office (catalog type 18634, object 96261)
has a Coreli C-type pool with a chance of a Shadow Serpentis module or licensed Daredevil copy. The Scout Officer
(17284) drops seventh-tier effects (19406). The Radiating Telescope (type 18632, object 841471) drops eighth-tier
effects (19407), a Pithum C-type module and a chance of a licensed Gila copy. Structure rewards drop in a cargo
container and commit with the kill. Gate destinations, room-clear and key rules use encounter reports where the
catalog supplies only the connection source. Exact NPC rosters and drop weights are server-side. Eden selects
reported roster variants and uses deterministic loot rolls with an initial subset of the reported module pools.
The validation below records the initial two-complex milestone. The expanded catalog and expedition flow are documented under
[DED catalog expansion and escalations](#ded-catalog-expansion-and-escalations).

**Ghost Sites.** All 20 Covert Research Facilities (5533–5552) use the pinned entry and cache positions. Lesser,
Standard, Improved and Superior sites follow highsec, lowsec, nullsec and wormhole space respectively. There are
four ordinary group-306 caches per room. Lesser and Standard also have one bonus cache. The pinned dogma
hacking flags and difficulty values determine cache access and board difficulty. The first failure destroys
the cache and applies explosive area damage through normal ship health and loss settlement. Entering uncloaked
arms the site. After a hidden interval a pirate response spawns and the client receives the last 30 seconds of
the countdown. Remaining ordinary caches detonate at expiry. The bonus cache survives the response and still
requires a successful hack. Saved deadlines and outcomes prevent duplicate explosions and response fleets.

Earned loot uses published research tools, Villard Wheels, capital control components and a subset of reported
Ascendancy, depot and tractor-unit blueprints. Blueprint drops are singleton one-run copies. Hidden timer bounds,
response rosters, drop weights and blueprint runs are Eden policy. Native timer values use the client's
`OnEnteringDungeonRoom`, `OnDungeonValues` and `OnExitingDungeon` calls. Build-3662168 dungeon objectives 74,
chain 115, objective type 68 and task type 30 map `destruction_timer` to `start_time` and `end_time`.
Inert client inspection covered `dungeonTracking.pyj` and `objectives/client/objective_task/timer.pyj` from
archive SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`.

**Reference verification.** The read-only [catalog exporter](../../tools/Export-DedAndGhostCatalog.py) compared the
local evejs 261108.1 packs against Eden build 3662168. The packs contain geometry labeled build 3475087.
Across all 50 DED and 20 Ghost Site references, room membership, entry and object IDs, object types, positions
to within 1 cm and raw gate connection records matched. Runtime content comes from Eden's pinned catalog. Source hashes for
`evejs-ded-rated-sites-1.0.2.json` and `evejs-ghost-sites-1.1.0.json` are
`ea9b6f4292c4cfebbed0684fcbebc013364adca6cc6d28bb4883a9e5cbbca1a0` and
`409efd28cb4bde88905c2e09bddca87b85ebc8438cf6208e40d4d93c334804d9`.
Evejs's `dungeonTrackingRuntime.js` also served as a reference for dungeon notifications, SHA-256
`c632edb39169c7b9a5e29c1722bd072648ed923e5daa68b482dfe478c1aac155`.
World schema 153 adds Ghost Site phase fields and saved DED gate unlocks.

Gameplay evidence includes [Serpentis Drug Outlet](https://wiki.eveuniversity.org/index.php?title=Serpentis_Drug_Outlet&oldid=225101),
[Guristas Scout Outpost](https://wiki.eveuniversity.org/index.php?title=Guristas_Scout_Outpost&oldid=231931),
[CCP DED Complexes](https://support.eveonline.com/hc/en-us/articles/203269661-DED-Complexes),
[CCP Ghost Sites](https://support.eveonline.com/hc/en-us/articles/203209812-Ghost-Sites-Covert-Research-Facility-Besieged-Research-Facility),
and [Ghost Sites](https://wiki.eveuniversity.org/Ghost_Sites).

**Automated validation.** The final ordered sequence took 201.20 seconds. The solution built with zero warnings
and errors. All 328 affected .NET cases passed in 171.17 seconds with zero failures or skips. The catalog and
formatting policy suites passed 8 and 9 cases in 0.824 and 0.013 seconds. Formatting checked 2,023 files.
The pinned test fixture reproduced byte-for-byte. No full .NET suite was requested or run.

The first exact filter was
`FullyQualifiedName=Eden.Protocol.Tests.Exploration.DedAndGhostSiteTests.PinnedCatalogResolvesLayoutsRestrictionsAndCacheTypes`.
It passed in 7.62 seconds after correcting the fixture reply accessor. Development also exercised saved passcard
consumption, telescope settlement through SQL and resident combat, the response deadline across reopen, and
licensed hack loot and first-failure ship loss. Initial fixture omissions and a file-backed site-cache invalidation
bug were corrected before the final run.

Final affected filter:

```text
FullyQualifiedName~Eden.Protocol.Tests.Exploration|FullyQualifiedName~MissionGate|FullyQualifiedName~MissionStructure|FullyQualifiedName~JettisonTests|FullyQualifiedName~WreckTests|FullyQualifiedName~DetachedCheckpointTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting
```

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Confirm the inner DED gates and loot containers in the stock client. Confirm the Ghost
Site countdown renders when the response arrives.

## DED catalog expansion and escalations

Eden loads all 50 DED layouts in the evejs reference pack and the pinned Angel Mineral Acquisition Outpost and
Serpentis Logistical Outpost follow-ups (2485 and 2507). The 52 definitions cover 275 rooms and 258 gate connections.
Public signatures rotate among the applicable regional and security-band sites. The client scan difficulty comes
from the pinned dungeon record, so The Maze scans at difficulty 5 and retains its 10/10 encounter rating. Gates keep
the pinned hull and fitting restrictions. A saved room mask permits alternate branches and return gates without
respawning visited pockets and preserves progress in saves from the first milestone.

The exporter compared build 3662168 against evejs 261108.1 across all 50 DED and 20 Ghost Site entries. Entry objects,
room membership, object IDs, types and coordinates within 1 cm, and all raw connection records matched. It also
checks reachability, pinned NPC anchors, gate key identities, published rewards and blueprint records. Build 3662168
supplies gate sources and restrictions. Encounter reports supply gate destinations and locks, overseer effects,
deadspace grades and blueprint candidates. The Maze's forward route follows the reported gate positions. The
assignment of its other gates to the intermediate return pockets is inferred. Site reports and pinned faction hulls
fill NPC groupings that the client does not publish. Some sites use combined reinforcements, and loot probabilities,
quantities and faction module pools are Eden reconstructions. Lootable overseer structures and supply cans currently
settle through destroy-and-loot containers. [EVE University DED index](https://wiki.eveuniversity.org/Template:DED_Complexes)
[The Maze](https://wiki.eveuniversity.org/index.php?title=The_Maze&oldid=232574)
[Angel outpost encounter report](https://gamingwithdaopa.ellatha.com/eveonline/angel-mineral-acquisition-outpost/)
[Serpentis outpost encounter report](https://wiki.eveuniversity.org/index.php?title=Serpentis_Logistical_Outpost_Part_2&oldid=231535)

Supported anomaly completions roll once in the same transaction as the kill, and both outpost first parts award
their follow-up on completion. Eden uses a 5% anomaly roll and searches up to five stargate jumps for an eligible
system, with a same-system fallback where eligible. For drone anomalies, Eden allocates a portion of successful
nullsec rolls to Drone Infested Mine. Exact retail routing and rates are server-side. Escalations are private to the
recipient, omitted from probes and public directories, and expire after 24 hours, or eight hours for Drone Infested
Mine. Other expedition families such as unrated chains and capital or shielded starbases are outside this DED pass.
[Combat site escalation table](https://wiki.eveuniversity.org/index.php?title=Combat_site&oldid=230825)
[Drone Infested Mine](https://wiki.eveuniversity.org/index.php?title=Drone_Infested_Mine&oldid=230491)

The pinned client consumes `dungeonExplorationMgr.GetMyEscalatingPathDetails` in `neocom/journal.pyj` and reads
`dungeon.destDungeonID`, `dungeon.instanceID`, `dungeon.solarSystemID` and `expiryTime` in the Opportunities provider.
The provider and journal both handle `OnEscalatingPathMessage(instanceID)`. Opportunities and Agency use
`CmdWarpToStuff("epinstance", instanceID)`. Evejs's `dungeonExplorationMgrService.js` supplies an empty reference
rowset (SHA-256 `01b2022b1fa83a621b2c8d2ecbe923cc9bcf92bfa3b414444a015c94907c4744`). Eden fills it from world
schema 154 and uses pinned description localization for incoming transmissions.

**Automated validation.** The initial exact filters were
`FullyQualifiedName=Eden.Protocol.Tests.Exploration.DedAndGhostSiteTests.PinnedCatalogResolvesLayoutsRestrictionsAndCacheTypes`
and `FullyQualifiedName=Eden.Protocol.Tests.Exploration.DedAndGhostSiteTests.ExpeditionGrantIsPrivatePersistentAndExpires`.
They covered the pinned layouts, rollback and exactly-once grant settlement, private warp authorization, the
journal row shape, and expiry and retirement on reopen through SQL and resident settlement. The fixture reproduced
byte-for-byte. No full .NET suite was requested or run.

The affected run passed 331 cases in 256.74 seconds. The final catalog-only correction replaced three drone hull
variants that had no pinned hit points. The solution rebuilt without warnings or errors and all seven DED and
Ghost Site tests passed against that revision in 117.64 seconds. The catalog and formatting policy suites passed
eight and nine cases in 1.092 and 0.018 seconds. The ordered validation took 321.63 seconds and formatting checked
2,026 files. The final catalog export also checked that each spawned NPC has positive pinned structure hit points.

```text
FullyQualifiedName~Eden.Protocol.Tests.Exploration|FullyQualifiedName~MissionGate|FullyQualifiedName~MissionStructure|FullyQualifiedName~JettisonTests|FullyQualifiedName~WreckTests|FullyQualifiedName~DetachedCheckpointTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~LiveNpc|FullyQualifiedName~Eden.Protocol.Tests.Hosting
```

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open a newly awarded escalation in Opportunities, then travel to its system and warp
from the card. Follow The Maze's reported route and return through an incorrect gate.

## Celestial Show Info resource reads — November 9, 2026

The continued evejs comparison found a public-gateway dependency missing from Sun and Planet Show Info. In pinned
build **3662168**, `Info.GetCelestialStatisticsForSun` asks `sovereigntyResourceSvc` for stellar power before finishing
the Attributes tab. `ConfigurationDataSource._prime_data_from_external_source` sends
`eve_public.sovereignty.resource.star.api.GetAllConfigurationsRequest` and turns the gateway's previous **501**
reply into `DataUnavailableError`; this sun path does not catch that error. The corresponding planet path requests
planetary resource definitions and catches unavailable data, so it omitted the resource attributes instead.

The gateway now serves these three read-only native messages:

| Request | Reply and limits |
| --- | --- |
| `star.api.GetAllConfigurationsRequest` | A successful empty `configurations` collection lets the sun window retain its physical attributes. No authoritative stellar-power configurations exist in Eden's pinned catalog, so the optional power attribute remains absent. No spectral-class estimate is invented. |
| `planet.api.GetAllDefinitionsRequest` | Sorted definitions from the existing typed `sde/planetResources` catalog: planet ID, power, workforce and optional reagent type, amount per cycle, cycle duration and capacities. A content-derived semantic version identifies the immutable projection; an equal known version returns native **304**, otherwise **200** includes the current definitions/version. |
| `planet.api.GetDefinitionsVersionRequest` | The current exact version returns **200** and its definitions. Absent/stale versions return native **404**; historical resource snapshots are not stored. |

The full type prefix for the planet requests is `eve_public.sovereignty.resource.planet.api`; the star request uses
`eve_public.sovereignty.resource.star.api`. Malformed payloads return **400** without affecting other gateway
routes. Replies preserve request correlation/application IDs. Public catalog data requires no selected pilot and
does not expose or change saved-world state. The World directory shares an immutable catalog definition; repeated
warmed reads issue no SQL or connections. Its revision covers the projected values, so catalog changes invalidate
the client's resource cache even within one pinned build.

The installed pinned dataset contains **25,798** planetary resource definitions. Its reagent cycle periods are
**3,600 seconds**, preserved as protobuf durations. The native Info window derives the displayed amount per minute
from the full cycle amount/duration. The SDE does not publish a security-split percentage; the wire field retains
its zero default, and this correction enables no skyhook, harvesting, sovereignty-hub or resource-transfer gameplay.
Planets absent from the resource catalog retain their physical attributes without fabricated resource values.

Other inspected paths and boundaries:

| Path | Audit result |
| --- | --- |
| NPC corporation CEO → character header | Existing public NPC profiles and `corpmgr.GetCorporationIDForCharacter` already resolve the catalog corporation. No session-corporation fallback is needed. |
| Militia rank → Hierarchy | The local `facwar.GetCharacterRankOverview(session.charid)` calls the existing zero-argument `GetMyCharacterRankOverview`; the apparent missing same-named remote method is not used. |
| Stargate → destination | Existing slim-item `jumps` rows provide `toCelestialID` and `locationID`; the native info callback uses them directly. |
| Station → Services/Location | Existing station replies supply geography, ownership and service masks. Standing restrictions and security-office eligibility are local static checks. |
| Ship overview and item attributes | Existing native killmark-read shape and local/static or primed attribute paths are retained. This audit adds no per-hull killmark persistence or mutable-item gameplay. |
| Player alliances, Upwell/customs structures and anchored secure-container expiry | These require authoritative gameplay/state Eden does not currently implement. The audit does not fabricate owners, memberships, structures or expiry dates. Inventory-only secure-container info returns before the anchored-container expiry read. |

Evidence: inert inspection of preserved `E:/EdenDev/3662168/.eden-original-code.ccp`, SHA-256
**37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Reviewed `infosvc`, the resource service,
`sovereignty/resource/client/data_sources`, `messenger`, the resource cache and the generated public protobuf
descriptors. Binary descriptors were extracted as raw marshal string data, preserving non-ASCII bytes; no client
Python was imported or executed. A fixture independently encoded using those descriptors checks Eden's outgoing
planet/reagent bytes. Only enclosing API types use `Any.TypeUrl`; the named value projections preserve the native
field numbers, unsigned widths, duration representation and deprecated/current reagent-ID fields.

Secondary reference: local **evejs 261108.1** `server/src/_secondary/express/gatewayServices/sovereigntyGatewayService.js`,
SHA-256 **44B9E0C466CE42368EC8DBC489C7D35E4F92D9C4D9C15A91685C42E1DD953124**, and
`server/src/services/sovereignty/sovStaticData.js`, SHA-256
**37AF5EF18049E9AB12A986F6C68CC7E709D994AB814C3D6FE8AB2774A5170A47**. Eden uses its pinned typed SDE values;
evejs's older imported authority, synthetic resource fallbacks and active sovereignty implementation are not imported.
Gameplay context follows [EVE University's sovereignty resources](https://wiki.eveuniversity.org/Sovereignty) and
[Orbital Skyhook resource overview](https://wiki.eveuniversity.org/Orbital_Skyhook). The existing Blue/Destiny transport
is unchanged; the [previously checked Carbon reference](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp)
continues to own that encoding evidence.

**Automated validation:** Development began with exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Gateway.CelestialInfoGatewayTests.SunInfoCanPrimeTheStarResourceConfigurationInsteadOfFailingTheWindow`.
It reproduced **501 instead of 200** (build **8.97s**, tests **3.42s**). An initial implementation build caught a
misplaced import; after correcting it, the exact regression passed (build **7.66s**, tests **2.75s**).
The expanded gateway filter passed **16 tests** (build **7.23s**, tests **8.28s**) before adding the independent
native-descriptor byte assertion. Cases cover real World/host composition, power/workforce/reagent values, empty
catalogs, native cache statuses, changing catalog versions, old immutable snapshots, reopen, malformed requests,
invalid unsigned inputs and warmed read counters. The first integrated validation built successfully and passed
**76/77** cases, then stopped on the pre-existing `GeneratedCatalogModelsHaveNoUntypedJsonProperties` guard. It
scanned the handwritten `CatalogStoredRecord.Payload`, whose raw JSON is the documented catalog browser boundary.
The guard now exempts only that display record; generated payloads remain fully checked. Its exact correction
filter passed (build **5.89s**, tests **2.63s**). Final validation on integrated main **c63535c6** passed tool/solution
restores, solution build with zero warnings/errors, **77 focused .NET cases in 13s**, both Python policy suites
(**8 catalog + 9 formatting**), formatting (**1,564 files**), width, documentation-link and diff checks.
The ordered restore/build/test/policy/format sequence took **57.95s**. A separate read-only catalog audit validated
the projected numeric ranges for all **25,798** installed records. The catalog-access inventory was regenerated.
Native semantic-version inspection also confirmed that equality/hash identity preserves build tags used by the
resource revision. No full .NET suite was requested or run. Final filter:
`FullyQualifiedName~CelestialInfoGatewayTests|FullyQualifiedName~GatewayRequestsTests|FullyQualifiedName~MapStartupTests|FullyQualifiedName~MapNavigationTests|FullyQualifiedName~Sovereignty|FullyQualifiedName~CatalogProviderTests|FullyQualifiedName~CatalogSchemaTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Restart and open Sun Show Info; open Planet Show Info for a null-security planet
with catalog resource data. Check that Attributes finish loading and known resource values appear. Native rendering
and client-side construction remain unverified.

## Probe launcher undocking crash correction, November 9, 2026

The maintainer reported `Nullable object must have a value` at `PilotProbeScanningStore.Launch` when activating a probe launcher. Ordinary undocking saves a flight position without an explicit system ID; navigation resolves that position through the ship's last station. Probe launch instead dereferenced the nullable ID, aborting the connection before its transaction committed. Existing tests always supplied an explicit system and missed this state.

Probe launch, deployed-probe limits, recovery, destruction, scan startup and scan completion now resolve the same effective system: the explicit flight system takes precedence, otherwise the last station's catalog system applies. A missing flight position still means docked. No saved-world migration, protocol shape, probe profile or scan rule changes are required.

Automated coverage exercises native module activation, notifications, perfect scan resolution and warp authorization with both explicit and station-inferred systems. Additional cases cover split launches and unchanged inventory at the eight-probe limit, recovery/destruction, pending-scan restart, and docked rejection without inventory/probe changes or result disclosure. The initial native regression reproduced the reported exception exactly. An initial docked test compared positions from before scanning; its assertion now captures the deployed state after scan placement.

Gameplay reference: [EVE University probe scanning](https://wiki.eveuniversity.org/Probe_scanning). Rechecked Carbon [Destiny Ballpark.cpp at 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp) for existing movement ownership. This correction is confined to Eden's saved-position interpretation; Blue and Destiny behavior are unchanged. Pinned build-3662168 module activation and probe reply/notification adapters are reused.

Automated validation: the final ordered tool restore, solution restore/build, focused .NET tests, both Python policy suites and formatting verification passed in **160.66 seconds**. The solution built with zero warnings/errors; **169 .NET cases passed with zero failures/skips** (75.97 seconds including runner startup), along with **8 catalog + 9 formatting policy cases** (3.227 + 0.056 seconds). Formatting verified **1,441 files**. The new documentation anchor, UTF-8, final newline, trailing whitespace and `git diff --check` checks passed. No full .NET regression run was requested.

Final affected filter: `FullyQualifiedName~ProbeScanningTests|FullyQualifiedName~ProbeScanningRuleTests|FullyQualifiedName~HackingWorldTests|FullyQualifiedName~AmmunitionTests|FullyQualifiedName~StationUndockTests|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~WorldInitializationTests`. Development started with exact method filter `FullyQualifiedName=Eden.Protocol.Tests.Exploration.ProbeScanningTests.NativeLaunchScanNotificationsAndWarpRequireAPerPilotPerfectResult`; it initially passed the explicit-system case and failed the station-inferred case at the reported launch line. After correction, both native cases and the restart lifecycle passed; the docked assertion correction passed its exact method filter before final validation.

Live acceptance: **Not performed; agent client testing is disabled.** The reported failure is historical evidence, not acceptance of this fix.

Optional maintainer checks: after restarting the updated server, undock normally, launch probes from the fitted launcher, scan, and recover them.

## Hacking and archaeology, November 9, 2026

Native data and relic analyzers now open the client's hacking minigame against ordinary pirate exploration containers. The supported cohort contains all **ten published static analyzer profiles** in build 3662168, including integrated analyzers and their actual virus coherence, strength, utility slots, range, CPU/power, skill and hull restrictions. Hacking and Archaeology skills, operational hull bonuses and supported analyzer rigs feed the existing fitting graph. Integrated analyzers retain both required-skill contributions. Purloined Sansha equipment retains its Echelon restriction; this milestone does not admit unrelated hull capabilities.

### Discoverable sites and earned contents

The pinned catalog export admits **209 ordinary pirate definitions: 105 data and 104 relic sites, containing 1,001 hackable container placements**. Selection requires a known pirate faction, the ordinary data/relic archetype, the appropriate name/security tier, one room, real hackable container types and no NPC entity anchors. Container coordinates retain their offsets from the catalog entry object. Scenery, decorative objects and exact retail site scripts are not reconstructed. No combat layout, evejs content pack or older-build geometry is imported.

Eligible known-space pirate systems receive one data and one relic signature appropriate to their local faction and security band. They use the existing progressive probe solver, per-pilot resolutions, scanner IDs, native warp validation and shared space scene. The data and relic scan categories use pinned radar/magnetometric attributes **208/210** and archetypes **45/44**. Discovery reveals no exact position until the normal perfect scan. Combat signatures keep their existing content and progression. Exploration scanner identifiers occupy the reserved sequence range starting at 8,000,000, separate from ordinary combat-site sequences.

Population and timing are explicit Eden policy: site generation uses the existing pirate-population setting, a site expires after 24 hours, and clearing or expiry schedules replacement after ten minutes. A site clears when every container is destroyed or successfully hacked and emptied. Partial progress and container identities survive restart. Replacement gets new site/container identities and cannot reuse the previous pilot's resolved warp target. Existing ordinary probe/Heron production and catalog manufacturing provide the equipment foundation; no finished analyzer or exploration input is granted by this feature.

Winning creates real owned container inventory in the same transaction that marks the container hacked. Data containers award published datacores or generic decryptors; relic containers use the existing faction salvage pools (normal salvage in high/low security, with one third of null-security containers using advanced salvage). Quantities and weighting are an explicit initial Eden distribution: two seeded rolls of 1–3 units, merged normally when they select the same type; one third of data containers use the decryptor pool. Data reward pools are broad catalog pools; exact retail drop weights are not reconstructed. The saved container seed fixes its contents before the attempt and retries cannot reroll or grant them twice. There are no blueprint-copy, filament or special-site rewards in this cohort. Only the successful hacker can retrieve these contents under Eden's current individual loot-rights policy.

Opening and transferring contents independently recheck the current ship, system, outcome, owner and 2,500 m surface range. Transfers reuse normal hold rules, volume checks, stack identity/splitting and item notifications. Failed capacity or ownership checks leave the earned contents unchanged. Collecting the final contents updates the shared slim state and can retire the site. This adds actual exploration material sources, without adding substitute NPC offers for other missing industrial materials.

### Minigame, authority and native calls

One fitted analyzer activation spends capacitor and saves its module cooldown, immutable fitted profile and exclusive container reservation atomically. The analyzer must be online on the active ship, pass normal skill/hull and nanite-repair guards, and have the container locked and in fitted range. The native effect is `dogmaIM.Activate(moduleID, 'doHacking', targetID, repeat)`; repetition never starts automatic attempts. Direct `hackingMgr.StartNewGameInstance` requests cannot supply a target, difficulty or virus stats to bypass this admission.

The native `ClickedOnTile`, `UsedUtilityElement`, `UsedUtilityElementOnVirus` and `QuitHackingAttempt` methods operate the server-owned board. `OnHackingTurnComplete` carries explicit event dictionaries in a Python list, coordinates as tuples, and native tile/virus/utility forms. Hidden tiles disclose neither subtype nor combat stats. Invalid actions leave the board unchanged and acknowledge input. Native turn results, analyzer dogma state, `effects.TargetScan` and the container's `hackingSecurityState` update through the existing notification/Destiny queues. Normal `invbroker.GetInventoryFromId` and inventory transfers retrieve earned contents; no custom loot RPC is introduced.

The pure Gameplay engine implements offset-hex adjacency, reveal/block rules, core and defense combat, antivirus/firewall/restoration/suppression, caches, distance hints, self repair, kernel rot, secondary vector and polymorphic shields. Restoration never heals the core; defenses retaliate only when they survive, and lethal retaliation cannot be undone by a later repair tick. Earlier board snapshots remain unchanged. The **8×8 full-grid generator, defense distributions, cache generation, difficulty tuning and deterministic restoration ordering are Eden reconstructions**, not a recovered CCP server algorithm. Rare/special defenses and exact board-distribution fidelity remain unverified.

World version **131** adds exploration sites, container outcomes and saved active boards. Each accepted turn commits before its events are published. Quit, deactivation, lock loss, range loss, warp/travel, changing ships and disconnect abandon the active attempt; each abandonment counts once. Two failures destroy an ordinary container. Startup abandons any interrupted board once while retaining paid capacitor/cooldowns, existing failures and completed loot. No offline hack succeeds or pays rewards. Saved tables participate in the ordinary detached checkpoint image. Warm signature reads and active/idle hacking monitoring do not issue SQL or rebuild fittings; mutation commands retain their transaction boundary.

### Evidence and validation

Inert inspection used the original build-3662168 `code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**: `hackingcommon/hackingConstants`, native hacking UI service/window/tile/utility consumers, offset geometry, and the `hackingSecurityState` slim consumers. No client Python was executed. `tools/Export-HackingCatalog.py` reproduces both the typed content payload in `Eden.Data` and the automated-test fixture from the read-only pinned catalog.

Gameplay references: [EVE University Hacking](https://wiki.eveuniversity.org/Hacking) and [Relic and data sites](https://wiki.eveuniversity.org/Relic_and_data_sites). Consulted Carbon [Blue Marshal.cpp at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) for the existing list/dictionary/tuple encoding and [Destiny Ballpark.cpp at 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp) for unchanged scene/update ownership. The earlier evejs 261108.1 audit informed the feature comparison; the implementation and pinned-build export are authored for Eden, with no evejs source or content-pack import.

Automated validation: **835 affected .NET tests passed, zero failures/skips**, including **50 hacking/archaeology cases**. The test step took **523.79 seconds** wall time (feature build 1.38 seconds); the complete ordered restore/build/test/policy/format/export/documentation sequence took **569.88 seconds**. The solution built with zero warnings/errors. Both Python policy suites passed (**8 catalog cases in 1.101 seconds; 9 formatting cases in 0.024 seconds**), and formatting/line-width verification checked **1,441 files**. The content and fixture reproduced byte-for-byte, the catalog-access audit reported zero violations, and documentation links, UTF-8/newlines and diff checks passed. A separate content audit confirmed all 1,001 placements match their site's analyzer skill and lie within 250 km of the entry anchor. Final validation covers the integrated `1394b8e0` base plus this milestone; a pre-integration affected run was intentionally interrupted to include the concurrent combat layout and warp-in corrections and is not counted as a pass. Development failures in reward-pool selection, fixtures and warp-alignment cancellation were corrected and covered by the final run. No full .NET suite was requested or run. Development began with exact filter `FullyQualifiedName=Eden.Protocol.Tests.Exploration.HackingRuleTests.CoreRetaliatesOnlyIfItSurvivesAndEarlierSnapshotsRemainUnchanged`. Automated coverage includes native generated-board wins for both analyzers, normal inventory delivery, probe resolution, module variants, skills/rigs, immutable calculations, rejection and unchanged-state checks, failures/restart, replacement, checkpoint capture and warm-read counters. Ghost sites, Sleeper caches/sites, wormholes, career/mission hacking objectives and multicore event boards remain separate work.

Final affected filter: `FullyQualifiedName~Eden.Protocol.Tests.Exploration|FullyQualifiedName~Eden.Protocol.Tests.Targeting|FullyQualifiedName~Eden.Protocol.Tests.Information|FullyQualifiedName~Eden.Protocol.Tests.Flight|FullyQualifiedName~ModuleFittingTests|FullyQualifiedName~EquipmentBonusTests|FullyQualifiedName~SmallHullBonusTests|FullyQualifiedName~ShipRigTests|FullyQualifiedName~ShipContentCoverageTests|FullyQualifiedName~Eden.Protocol.Tests.Inventory|FullyQualifiedName~TypedInventoryTests|FullyQualifiedName~InventoryPersistenceTests|FullyQualifiedName~InventoryStackMergeTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~DetachedCheckpointTests|FullyQualifiedName~LiveWorldTests|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~PilotBindingsTests|FullyQualifiedName~ProductionCatalogTests|FullyQualifiedName~ProductionInventoryTests|FullyQualifiedName~StarterProductionTests|FullyQualifiedName~MissionRetrievalTests`.

Live acceptance: **Not performed; agent client testing is disabled.** Native animations, interaction and gameplay feel remain unverified.

Optional maintainer checks:

1. Fit a data or relic analyzer, resolve the matching signature and approach/lock a container to open the native board.
2. Use utilities, complete or abandon a hack, then inspect container/bracket changes and collect earned contents.
3. Reopen after restart and check preserved container progress, normal loot delivery and replacement scanner entries.

## Probe scanning and combat signatures, November 9, 2026

The initial native probe scanner milestone supplied fitted launchers, real owned scanner-probe ammunition, up to eight deployed probes per pilot/system, formation destinations and range steps, timed scans, progressive results, recovery, destruction, expiry and reconnecting to saved probes. Core launchers reject combat-sized probes. Expanded launchers accept core and combat scanner probes. Both scan signatures, and [combat probes now resolve contacts in space](#combat-probes-resolve-contacts-in-space).

Seven published static launcher profiles and six scanner-probe profiles are admitted from build 3662168, along with the ten published rangefinding, pinpointing and acquisition arrays. The four ordinary exploration frigates consume their existing probe bonuses. Astrometrics, Astrometric Rangefinding, Astrometric Pinpointing and Astrometric Acquisition feed the fitting graph; scan strength, deviation, duration, supported rigs and equipment update on the next scan after skills or fittings change. The native launched-probe bonus fallback receives actual ship/equipment contributions.

### Content and scan policy

Eligible pirate regions receive up to **two additional hidden combat sites**, separately from their ordinary anomalies. This initial cohort uses existing low-difficulty, report-backed anomaly layouts and waves as **Eden signature variants**, not reconstructions of CCP's gated signature complexes. Population settings still govern new generation. Hidden sites reuse the shared arrival, NPC combat, bounty/wreck, completion and ten-minute replacement lifecycle. They are omitted from anomaly lists and Agency anomaly counts. Both pilots observe the same site and its committed progress.

The pinned client exports probe ranges, strength, deviation, lifetime and result thresholds, but no authoritative server-side scanning solver or signature population distribution. Eden uses a documented deterministic approximation: coverage falls with squared center distance within each probe sphere; effective strength falls with the catalog range-step factor. Average covered strength is divided by `20 * max(1, site difficulty)`, multiplied by `min(1, covered probes / 4)` and a geometry factor between 0.5 and 1. The geometry term uses the largest scalar triple product of normalized probe-to-site vectors. Fewer than four covered probes or nearly coplanar/coincident geometry cannot produce a perfect result. Unchanged formations never improve or reroll by repeated analysis.

Unresolved error follows a stable site-specific direction with magnitude `minimum covered maximum deviation * (1 - certainty)`. The initial overlay exposes only a position rounded to whole AU and a one-AU uncertainty. The combat group appears at **25%**, the name at **75%**, and exact coordinates/direct warp at **100%**. Partial results carry an uncertain sphere rather than a warpable point. A reported-position/range-reduction test proves the initial coarse result can be refined to a perfect fix.

The initial implementation applied probe repositioning and recovery immediately and used the fitted duration for analysis.
The later milestone adds separate travel and recall deadlines. [Probe travel and recall](#probe-travel-and-recall)

### Protocol, persistence and equipment supply

`dogmaIM.LaunchProbes(moduleID, count)` and ordinary `Activate(moduleID, 'useMissiles', targetID, repeat)` share the launch owner. Native `@systemScan.RequestScans(probeDict)` accepts named probe records, validates owned IDs, finite destinations and legal range steps, and derives profiles from the server's fitted catalog inputs. Client-supplied type, scan range, strength and lifetime cannot override them. `RecoverProbes`, `DestroyProbe` and `ReconnectToLostProbes` share ownership/system checks. Notifications use `OnNewProbe`, `OnRemoveProbe`, `OnSystemScanStarted` and `OnSystemScanStopped`. Tracker full state retains the four-part tuple and adds the signature map; membership changes use `OnSignalTrackerSignatureUpdate`.

World version **128** adds probe rows, pending scan snapshots and per-pilot resolved-signature records, plus a signature discriminator on encounter rows. Launching consumes the real magazine and commits probe creation/cooldown together. Recovery checks cargo capacity and deposits the original probe types atomically; duplicate recovery cannot deliver again. A scan's authoritative snapshot and deadline survive restart. Completion checks current ship/system, live probes and site availability, then records earned resolutions once. Completion requires the scan's ship to be in space in the same system. Completion/replacement invalidates stale warp targets; one pilot's resolution does not authorize another pilot's direct signature warp. Ordinary point bookmarks and fleet travel keep their existing rules.

The basic **Heron / Core Probe Launcher I / Core Scanner Probe I** production cohort uses pinned recipes and ordinary industry delivery/market unlocks. Its blueprint types are **952 / 17939 / 30014**. The catalog lists corporation **1000035** for the Heron original and **1000125, 1000132, 1000137, 1000143** for the launcher/probe originals; existing institutional supply selects their actual stations. This introduces no new finished-goods grant. The Heron joins material-valued insurance. Advanced launchers/probes retain the existing supply boundaries.

The reported scanner-ID problem showed multiple rows as `EDN-00`. The earlier `EDN-001` sequence varied only its clipped final digit. IDs now use deterministic letter-first `AAA-000`, `BAA-000`, etc. identifiers derived from persistent site identities; replacement gets a new ID and restart preserves it. The suffix also varies visible digits before its final digit as the letter space cycles. Existing site identities, waves and rewards are preserved; clients should reopen their scanner after the updated server starts.

### Evidence and validation

Inert inspection used the original build-3662168 archive, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**: `scanSvc.pyj`, `probescanning/{const,probeTracker,scanHandler,results,util,explorationSites,scanBonusController}.pyj` and the signature/anomaly overlay consumers. No client bytecode was executed. `tools/Export-ProbeCatalog.py` reproduces the fixture from the read-only pinned catalog, including prerequisite/bonus and basic recipe closure. Gameplay references: [EVE University probe scanning](https://wiki.eveuniversity.org/Probe_scanning) and [exploration](https://wiki.eveuniversity.org/Exploration). Their guidance supplies the career loop; the pinned client/catalog supply build-specific constants, and the solver/population choices above are explicit Eden policy.

Consulted Carbon [Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp) for native instance/dictionary/list/tuple forms, and [Destiny Ballpark.cpp at 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp) for existing warp/state ownership. Existing codecs and ship flight are reused; no reference implementation was copied and no new physical probe simulation is claimed.

Automated validation: **532 unique focused .NET cases passed, zero failures/skips**. The 507-case affected run took **371.86 seconds** wall time; the separate 25-case insurance run took **10.41 seconds**, with no overlapping cases. The final ordered restore/build/affected-test/Python/format sequence took **399.13 seconds**. Solution build completed with zero warnings/errors; Python policy suites passed **8 catalog + 9 formatting cases** (0.781 + 0.015 seconds); formatting checked **1,406 files**. All nine added/changed local documentation links/anchors and deterministic fixture regeneration passed. Warm probe monitoring asserts zero SQL commands, connections and fitting calculations.

The first broad run was intentionally interrupted after **377 passes and two failures** in the shared hull-bonus test helper. Newly operational probe bonuses were falling through to its missile probe or missing its Astrometrics mapping. The helper now loads actual probe inputs and selects the appropriate launcher/charge; both exact failing cases passed before the final affected run. The earlier ordinary-output solution build was blocked by the maintainer's running server; final validation used the separate artifact output and left that server running.

Final affected filter: `FullyQualifiedName~Eden.Protocol.Tests.Exploration|FullyQualifiedName~Eden.Protocol.Tests.Information|FullyQualifiedName~AmmunitionTests|FullyQualifiedName~ModuleFittingTests|FullyQualifiedName~PassiveFittingTests|FullyQualifiedName~EquipmentBonusTests|FullyQualifiedName~SmallHullBonusTests|FullyQualifiedName~UtilityHullTests|FullyQualifiedName~ShipRigTests|FullyQualifiedName~ShipContentCoverageTests|FullyQualifiedName~Eden.Protocol.Tests.Industry|FullyQualifiedName~RegionalMarket|FullyQualifiedName~MarketProgression|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~DetachedCheckpointTests|FullyQualifiedName~LiveWorldTests|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~PilotBindingsTests`. Additional insurance filter: `FullyQualifiedName~Eden.Protocol.Tests.Persistence.InsuranceTests|FullyQualifiedName~InsuranceServiceTests|FullyQualifiedName~InsuranceLossTests`.

 Development began with exact filter `FullyQualifiedName=Eden.Protocol.Tests.Exploration.ProbeScanningRuleTests.ScannerIdentifiersRemainDistinctInNativeVisiblePrefix`, then the exact lifecycle regression `FullyQualifiedName=Eden.Protocol.Tests.Exploration.ProbeScanningTests.LaunchScanResolveCombatRewardAndReplacementSurviveRestart`. The native module activation and production admission paths are tested separately before widening coverage. Tests cover progressive geometry, invalid/forged inputs, paid deadlines, inventory conservation, recovery rejection, per-pilot warp rights, skill/equipment changes, completion/restart/replacement, detached snapshots, and warm monitoring with zero SQL commands, connections and fitting calculations. No full .NET regression run was requested.

Live acceptance: **Not performed; agent client testing is disabled.** The maintainer's ID screenshot is evidence of the prior display problem, not acceptance of this correction. Native probe-map interaction, animations and gameplay feel remain unverified.

Optional maintainer checks:

1. Fit a Heron, load eight core probes and refine a hidden combat signature from its coarse overlay result to a warpable point.
2. Clear the site, collect its ordinary rewards, and compare scanner removal/replacement and recovery after restarting.
3. Confirm distinct anomaly IDs and ship/equipment scan bonuses in the native scanner.


## Directional scanner during undocking, November 9, 2026

The maintainer reported **Use the directional scanner while in space.** during undocking. Build **3662168** `DirectionalScannerPalette.ApplyAttributes` defaults `scanOnOpen` to true, so restoring the palette can call `ConeScan` before the server has initialized the ballpark. `OnBallparkSetState` requests another scan once the scene is ready. The former server guard reused the self-module readiness check and turned that expected initial refresh into a modal information dialog.

`ConeScan` now returns the ordinary native empty result list while the flight cannot use the scanner, including docked and session-transition states. It clears cached scan names and checks readiness before the cooldown, so a restored palette stays quiet even after a recent scan. It neither queries world contacts nor starts a cooldown while unavailable. Once the ballpark is ready, existing scan limits, contact/name disclosure, warp support and the **1500 ms** cooldown apply. The World operation continues to reject actual docked scans; the transition reply discloses no contacts and does not enable scanning inside stations. Module readiness and flight transitions are unchanged.

Evidence: inert inspection of the original build archive, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. The scanner palette and service modules match the staged skill-overlay client byte-for-byte. [EVE University directional scanning](https://wiki.eveuniversity.org/Directional_scanning) remains the gameplay reference. The existing native list codec follows [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp); no codec or Destiny changes were needed.

**Automated validation.** Tool/solution restore and the solution build passed with zero warnings/errors. The combined filter `FullyQualifiedName~Eden.Protocol.Tests.Fittings|FullyQualifiedName~Eden.Protocol.Tests.Information|FullyQualifiedName~Eden.Protocol.Tests.Exploration.CombatAnomalyTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.StationUndockTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **234 cases**, zero failed/skipped, in **69 seconds** (**72.85 seconds** test-command wall time). Both Python policy suites passed (**8 catalog + 9 formatting cases**), as did formatting verification (**1394 files**), line-width checks and `git diff --check`. The required sequence took **101.77 seconds**. Edited-document encoding/whitespace and **502 local documentation links/anchors** passed; unrelated linked pages were read tolerantly for pre-existing non-UTF-8 punctuation when resolving their headings. No full .NET suite or client acceptance was requested or run. Exact development filter `FullyQualifiedName=Eden.Protocol.Tests.Information.InformationTests.DirectionalUndockRestorationReturnsEmptyUntilBallparkAndDoesNotConsumeCooldown` passed. The regression uses the production router and Blue round trips through two actual undock/snapshot/dock cycles with `TestClock`. It asserts empty docked and pre-ballpark replies, immediate post-snapshot contacts, normal duplicate-scan rejection, quiet docking before cooldown expiry, cleared names, saved docked positions and empty notification queues. Direct World scanning still rejects docked pilots.

**Live acceptance.** Not performed; agent client testing is disabled. The attached screenshot is evidence of the previous failure. Native window restoration remains unverified.

**Optional maintainer checks.** After updating/restarting the server, leave the directional scanner open, dock and undock, then confirm no information dialog appears and scanning returns normal results in space.

## Scanners and salvage operations, November 8, 2026

This checkpoint admits all **32 published static module profiles** in the pinned catalog: four cargo scanners, three ship scanners, five mining survey chipsets, six passive targeters, six automatic targeters, six tractor beams and two salvagers. Their native effects, fitting requirements, skills, costs and modifiers are validated. Three capital tractors retain their industrial-capital hull dependency. No hull cohort or supply policy is expanded.

### Native scans and targeting

Cargo and ship scanners use `dogmaIM.Activate(moduleID, effectName, targetID, repeat)` with `cargoScan` or `shipScan`. They require a lock, pay once at activation and produce one result at the saved deadline. They never repeat automatically. Manual shutdown finishes the paid scan; lock loss, invalid travel, offlining and disconnect cancel disclosure without refund. Restart clears pending results while retaining expenditure and cooldowns. The saved paid module definition prevents later skill/fitting changes from altering an earlier cycle.

| Notification | Arguments |
| --- | --- |
| `OnCargoScanComplete` | target ID, Python list of `(typeID, quantity)` tuples |
| `OnShipScanCompleted` | ship ID, capacitor charge, capacitor capacity, Python list of hardware tuples |

Results belong only to the scanning session. Cargo reads expose supported ship holds, wreck/container contents and saved NPC mining cargo without transferring ownership. Ship reads expose fitted player hardware, [loaded charges](#ship-scans-identify-loaded-charges), and current capacitor. NPCs use their existing nominal capacitor profile and have no synthetic inventory modules. See [ship scanner falloff](#ship-scanner-falloff) for partial hardware results and [Upwell structure scans](#ship-scanning-upwell-structures) for their complete fitting reports.

`Survey` is skill **3551**, distinct from CPU Management **3426**. Its pinned modifiers enter the existing fitting graph once. Duration, native skill brain and paid deadlines share that calculation. Five online survey chipsets apply their mining critical/residue modifiers and `miningScannerUpgrade`, with real group limits. On an eligible hull with `integratedMiningScanner`, `miningScanMgr.perform_scan()` returns Python-list triples `(asteroidID, typeID, remainingQuantity)` for live deposits within the pinned **250 km** radius. Unupgraded tier-one presentation remains client-local.

Directional scanning uses the location-scoped `@systemScan` binding and `ConeScan(angleRadians, rangeMetres, x, y, z)`. Finite cone/range inputs, hull range and d-scan immunity are enforced. Native results contain `id`, `typeID` and `groupID`. Supported off-grid pilot ships, drones, wrecks/containers, mining NPCs and catalog celestials are cone-filtered; ordinary combat NPCs are omitted. Results contain no cargo, hardware or health. Cloaks and probes remain separate milestones.

Passive targeters use `targetPassively` for an ordinary timed lock without publishing the victim's targeted marker. Normal source target limits remain enforced. Successful offensive activation reveals the shared lock. Automatic targeters use `targetHostiles`, add their catalog online target allowance and acquire actual saved attackers within range at a paid cycle boundary. Merely locking an innocent ship does not make it a candidate.

### Tractor and salvage operations

Tractors use `tractorBeamCan` and their catalog range, speed, cost and duration. They require a locked container belonging to the pilot or a current fleet member. Membership changes revoke access before another resident movement step, including observer-first reads. Tractor access grants no loot rights. Two beams cannot claim one target simultaneously. Movement stops at a **1,500 m surface separation**, respects paid deadlines and never overshoots. Earned Noctis range, velocity and cycle bonuses feed actual operations.

Tractor movement lives under the existing world owner. Shared contacts expose moved positions immediately and reuse unchanged views. SQL projection occurs at transaction boundaries and checkpoints; detached captures retain positions from the same relational generation. Failed mutations retain the last committed position and can reload a still-paid tractor. Warmed movement/observer tests assert zero SQL commands, connections and fitting calculations.

Salvagers use `salvaging`. Each attempt pays at the start and resolves once at the deadline. Chance is `(catalog accessDifficulty + effective accessDifficultyBonus) / 100`, clamped to `[0, 1]`. Salvaging skill, hull cycle reductions and additive, unpenalized Salvage Tackle bonuses use the fitting graph. Impossible wrecks and unknown material families are rejected. Failure can begin another paid attempt; success ends the chain. Salvaging another pilot's wreck creates no aggression and transfers no existing loot rights.

World version **113** adds saved information cycles and wreck salvage manifests/completion timestamps. New wrecks receive their material outcome in the destruction transaction. Existing recognized wrecks are backfilled once from stable identities. Success atomically checks cargo capacity, deposits saved materials and marks the wreck consumed. Duplicate/concurrent completion cannot pay twice. Full cargo leaves the wreck, manifest and inventory intact. Empty wrecks disappear; unlooted wrecks become native Cargo Containers at the same identity/position, retaining contents, ownership and expiry.

### Authorized Eden salvage distribution

The maintainer authorized defaults for weights and quantities absent from public server data. EVE University's faction tables determine material eligibility. Basic Amarr/Blood/Sansha, Minmatar/Angel, Caldari/Guristas, Gallente/Serpentis and Rogue Drone wrecks use the listed T1 pools. Advanced recognized empire/pirate wrecks use T2 pools, with Blood and Sansha separated; advanced Amarr player wrecks use the combined Amarr pools. Unknown/special families receive no invented pool.

The distribution is **25% empty**. Otherwise choose one eligible material uniformly, then choose **1–3 units** for small basic wrecks, **1–6** for medium basic wrecks or **1–10** for large/advanced recognized wrecks. Size cohorts use catalog access difficulty. SHA-256 of wreck identity, type and creation time supplies a stable initial draw. This is Eden policy, not a claim about CCP drop rates. Skills and retries never reroll or improve manifest contents.

### Evidence and validation

Gameplay references: [EVE University Salvaging](https://wiki.eveuniversity.org/Salvaging), including distribution, ownership, success chance and loot preservation; [cargo scanning](https://wiki.eveuniversity.org/Cargo_scanning); [directional scanning](https://wiki.eveuniversity.org/Directional_scanning); and [scanning skills](https://wiki.eveuniversity.org/Skills:Scanning). The linked Chruker distribution table was also inspected. Only material eligibility is taken from those tables; quantities/weights are the authorized policy above.

Native evidence: staged build **3662168**, archive SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Inert inspection covers `shipHud/shipUI.pyj` callbacks, `shipscan.pyj` tuple consumers, `asteroid_scanning_service.pyj._perform_tier2_scan`, `mining/client/mining_const.pyj`, `directionalScanSvc.pyj`, directional result consumers and `targetMgr.pyj.LockTargetPassively`. An initial inspection used the ordinary installation archive; all used shapes/constants were subsequently rechecked against the hash-verified staged archive. No client bytecode was executed.

Catalog fingerprint: **45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA**. `tools/Export-InformationCatalog.py` reproduces the 32-profile fixture with hull/skill/wreck, material and salvage-rig closure. Carbon Destiny [revision 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp) was consulted for authoritative movement/update ownership. Existing stamped position, special-effect and ball replacement adapters are reused; no reference source was copied and no Blue codec changed.

Automated validation: **245 unique affected .NET cases passed** across the final runs. The 210-case information/targeting/wreck/fitting/rig/coverage/checkpoint/startup/small-hull filter took **216.73 s**, the 36-case targeting correction plus utility hull bonus filter took **76.23 s**, and the 11 pure information-rule cases were rerun after the final finite-vector guard in **3.19 s**. The utility filter overlaps one targeting case; the rule rerun overlaps the main filter. Profiles, paid notifications, unchanged-state rejection, actual-budget Noctis fits, Survey identity, mining scans, targeting, cargo-full rollback, foreign wrecks, fleet revocation, resident movement and reopened checkpoints are covered. The initial combined run was interrupted after exposing a catalog edit-scope fixture error and missing tractor/salvage hull probes; both fixtures were corrected before these passes. Full .NET regression testing was not requested.

Filters: `FullyQualifiedName~Eden.Protocol.Tests.Information` combined with the affected `TargetingTests`, `WreckTests`, `ModuleFittingTests`, `ShipContentCoverageTests`, `ShipRigTests`, `DetachedCheckpointTests`, `LiveWorldTests`, `WorldInitializationTests` and `SmallHullBonusTests` classes; separately, `TargetingTests.LockUsesScanTimeAndNotifiesBothPilotsUntilUnlocked|UtilityHullTests.EverySupportedBonusUsesItsCatalogSelectorAndEarnedAmount`; finally, `FullyQualifiedName~Eden.Protocol.Tests.Information.InformationRuleTests`. Tool and solution restore, solution/affected builds, both Python policy suites (**8 + 9 tests**, **0.716 + 0.018 s**), formatting and local documentation-link verification passed. No game or interactive server acceptance session was used.

Live acceptance: **Not performed; agent client testing is disabled.** Native rendering, input, result-window layout and beams remain unverified.

Optional maintainer checks:

1. Compare cargo/ship scan windows and upgraded mining survey results with known contents.
2. Tractor a wreck on a Noctis and compare another pilot's observer view.
3. Salvage an unlooted wreck, recover its preserved container contents and verify restart cannot pay salvage again.

## Directional scanning completion, November 8, 2026

This milestone completes the earlier cone-scan slice for Eden's existing space entities. `scanMgr.GetSystemScanMgr()` retains its location-scoped `@systemScan` reference. A dedicated scoped handler owns `ConeScan(angleRadians, rangeMetres, x, y, z)`. The client filters result groups through its selected overview preset; there is no server-side overview argument.

The full cone opening is applied about the requested direction, with inclusive center-distance and angular boundaries. Inputs must be finite, the direction must be nonzero, and the requested radius must respect both the ship's `maxDirectionalScanRange` and the legacy maximum **2,147,483,648,000 metres**. Zero radius produces only eligible coincident contacts. All seven native angle presets are covered. Scans work during warp after advancing the existing flight owner. Docking, destroyed-ship transitions and system travel prevent scans until the ship is usable in space.

The pinned client `directionalScanSvc.pyj` sets `THROTTLE_TIME = 1500` milliseconds. Successful scans, including empty results, start the same **1.5-second** session cooldown on the server. Failed requests do not consume a new cooldown. EVE University's current article describes two seconds; this build-specific implementation follows the inspected client constant.

Results retain the native Python list of `utillib.KeyVal` objects with exactly `id`, `typeID` and `groupID`. Inert inspection of `DirectionalScannerPalette.UpdateScroll` shows that off-grid IDs are primed through `cfg.evelocations.Prime`, and `GetScrollEntry` reads each location name. `config.GetMultiLocationsEx` now resolves names from the scanning session's latest successful result, with zero placeholders for unavailable coordinates. Visible-object rows keep priority. Arbitrary requested IDs gain no access, and releasing the scan binding on location change revokes these supplemental names. No distance, coordinates, cargo, fitting, health or pilot identity is added to scan replies.

Eligible contacts include piloted and unpiloted ships in the same system, deployed drones and [scanner probes](#directional-scans-detect-deployed-probes), unexpired wrecks and containers, supported mining-operation NPCs, catalog celestials including stargates, and stations. Ship cloak and `directionalScanImmune` affect visibility. Wreck, probe, and logoff deadlines are evaluated on each read, including exact expiry and resident PvP logoff extensions. Ordinary NPCs, beacons, anomalies and their scenery were excluded from the original scan coverage.

World reads share immutable system membership/name baselines and per-pilot range/origin inputs under the existing owner. Dependency changes invalidate those baselines. Current ship, drone, NPC and tractor positions are overlaid from resident state before filtering. This explicit read path does not open a transaction or project mutable combat resources just to discover names and positions. The existing command/checkpoint persistence boundaries remain authoritative.

Evidence: hash-verified staged build **3662168**, `code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Relevant inert bytecode: `directionalScanSvc.pyj` (`DirectionalScan`, `ReportCooldownAfterThrottle`), `directionalScanUtil.pyj` (range/angle helpers), `directionalScannerPalette.pyj` (`UpdateScroll`, `GetScrollEntry`) and `directionalScanResultEntry.pyj`. No client bytecode was executed. Gameplay reference: [EVE University directional scanning](https://wiki.eveuniversity.org/Directional_scanning). Carbon Destiny [revision 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp) was consulted for movement ownership and current position state; this change reads Eden's existing resident motion and changes no Destiny or Blue encoding.

Automated validation: **350 unique affected .NET cases passed** across the final runs. The broader information/anomaly/fleet/storage/drone/resident/checkpoint filter ran 349 cases in **127.78 s**, with 348 passing and one pre-existing migration assertion expecting schema 113 instead of current 118. That assertion now uses `WorldMigration.CurrentVersion`; the final **68 information cases passed in 29.49 s**, covering the corrected migration, the new complete-frame comparison and all scanner changes. The remaining 282 immediate-dependency cases from the broader run are unchanged. Early development runs also exposed incomplete drone catalog metadata and a docked fixture incorrectly requesting a space snapshot; both fixtures were corrected before final validation. Full .NET regression testing was not requested.

Final filter: `FullyQualifiedName~Eden.Protocol.Tests.Information`. The broader filter combined that namespace with `Exploration.CombatAnomalyTests`, `Persistence.PilotFleetTests`, `Persistence.ShipStorageTests`, `Persistence.DetachedCheckpointTests`, `Persistence.LiveWorldTests`, `Combat.CombatDroneTests` and `Combat.ResidentPollingTests`. Tool/solution restore, solution build, both Python policy suites (**8 + 9 cases**, **0.608 + 0.031 s**), formatting and documentation links passed. The final ordered validation sequence took **58.26 s**. The focused development runs cover native binding/reply/name lookup, exact cooldown, warp use, eligibility and immunity, hull range invalidation, same-tick committed membership changes, rollback, expiry and detached-checkpoint reopening. A deterministic 30-read workload compares resident reads enabled/disabled with the same two moving pilots. The enabled path asserts zero SQL commands, zero connections and zero fitting calculations; the disabled baseline asserts nonzero counts. The counter assertions cover world reads. A separate complete-session test runs eight ticks with a scan and encoded output per tick, measuring the final five after warmup. With all resident reads disabled/enabled, the final run measured **17.44/0.16 ms mean** and **19.95/0.30 ms maximum** frame latency. Detached checkpoint capture was **0.35/0.29 ms**, with projection **1.39/1.33 ms**, measured separately from frames. The toggle affects all existing resident readers, so the full-frame difference cannot be attributed solely to the scanner. This small deterministic fixture is not a production-scale latency guarantee. Native rendering remains unverified.

Live acceptance: **Not performed; agent client testing is disabled.**

Optional maintainer checks: open Alt+D, compare narrow and full scans against a named off-grid ship, then repeat during warp and after changing systems. Confirm the name appears and off-grid distance remains unavailable.

## Directional scanner first-open range correction, November 8, 2026

The maintainer reported that the native scanner still displayed **Invalid directional scan cone.**, with a screenshot after the previous completion checkpoint. That observation supersedes any implication that the earlier automated checks established a usable first-open client flow.

Hash-verified build **3662168** (`code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**) explains the failure. In `directionalScanUtil.pyj`, `GetScanRange` reads `dir_scanrange` with default `const.AU * GetMaxRangeAU()`, already a metre value. `GetScanRangeInMeters` multiplies it by **1000** again, because the saved setting otherwise uses kilometres. With an unset setting, the resulting first-open request is therefore **1000 times the allowed range**. The stock `DirectionalScannerPalette.ApplyAttributes` can scan immediately on opening. The prior synthetic tests supplied valid ranges and missed this native fallback. Inert inspection also reconfirmed `GetMaxRangeM`, `GetMaxRangeKM`, `ConvertKmToAu` and `ConvertAuToKm`; no client code was executed and no settings or client installation was changed.

Typed Gameplay range rules now cap every finite, nonnegative request at the lesser of the ship limit and Eden's global directional limit, before cone geometry is evaluated. The world operation applies that rule before validation and again with its authoritative fitted ship limit. A huge client value can no longer cause this rejection or reveal a contact beyond legal range. Shorter requested ranges are retained. Negative and nonfinite requests, invalid angles and invalid directions remain rejected. This corrects first-open compatibility without interpreting oversized requests as a request for privileged visibility.

The regression sends the pinned first-open range through Blue encode/decode and the native handler, checks an off-grid target exactly at the ship maximum, then checks one metre beyond it after the next cooldown boundary. It runs against both database and resident reads. It failed against the original implementation and passed after the correction. Pure rules cover short/equal/oversized requests, the global ceiling, huge finite values and invalid request/ship limits. The existing catalog-change test now verifies that oversized scans are capped when a hull limit changes.

Gameplay reference: [EVE University directional scanning](https://wiki.eveuniversity.org/Directional_scanning), including finite scan radius and cone selection. This correction changes no Blue codec, transport or Destiny simulation behavior; the previously recorded Carbon revision remains the reference for the unchanged movement owner.

Automated validation: **96 affected .NET cases passed in 30.69 s** using `FullyQualifiedName~Eden.Protocol.Tests.Information|FullyQualifiedName~Eden.Protocol.Tests.Exploration.CombatAnomalyTests`. Tool and solution restore, solution build, both Python policy suites (**8 + 9 cases**, **0.860 + 0.027 s**), formatting and **358 local documentation links** passed. The exact development filter was `FullyQualifiedName=Eden.Protocol.Tests.Information.InformationTests.DirectionalFirstOpenClientRangeIsCappedToTheShipLimit`; both database/resident cases passed in **6.52 s** after reproducing the pre-fix rejection. Full .NET regression testing was not requested.

Live acceptance: **Not performed; agent client testing is disabled.** The maintainer's attached rejection screenshot is failure evidence for the previous revision, not acceptance of this fix.

Optional maintainer check: after updating/restarting the server, reopen Alt+D using the same client profile and verify that first-open scanning and subsequent range changes show results without the rejection dialog.


## Resident combat and resource sites

Combat anomaly creation, arrival, reinforcement waves, DED pockets, passcard consumption,
expedition listing and expiry, and public gas and ice fields use resident actions when the world
is running. The Agency counts read the same committed site rows without generating sites or
revealing unresolved signatures. Resource and NPC rows are committed with their sites, and the
checkpoint projects those changes into the existing save schema.

The pinned catalog remains the authority for site eligibility, scene geometry, and gate requirements.
The gameplay references are [combat sites](https://wiki.eveuniversity.org/Guide_to_combat_sites),
[gas harvesting](https://wiki.eveuniversity.org/Gas_cloud_harvesting), and
[ice harvesting](https://wiki.eveuniversity.org/Ice_Harvesting). The local EveJS 261108.1 comparison
used the scene anomaly and mining anomaly providers (SHA-256 prefixes
`3FE86662CA432452` and `EF6895CC753D3459`) and `deadspaceWarpPolicy.js`
(`BB21382CF4B83932`).

**Automated validation.** Build passed with zero warnings or errors. The nine focused anomaly,
DED/Ghost, Agency, gas and ice test classes passed 136 cases in 2 minutes 7 seconds. The DED
passcard test measured zero SQL commands or connections during live activation and reuse, then
verified persistence after reopening. The Agency signature count and first gas-site creation also
used zero SQL commands and connections after their dependencies initialized. Both Python policy
suites and formatting verification passed.

**Live acceptance.** Not performed. Agent client testing is disabled.

**Optional maintainer checks.** None.


## Resident probes and pirate exploration

Probe launch, recovery, destruction, pending scans, resolution, and moon surveys read and update
resident state. Probe reservations, launcher charges, and cooldowns commit together. Scan completion
rechecks the ship, system, probe lifetimes, and current signature before granting warp access.
Detached checkpoints keep probes, scan results, and signature rights from the same generation.

Pirate site creation and retirement, analyzer activation and board moves, container claims, loot,
and Ghost Site responses now use resident actions. Blast settlement uses current positions,
damage, and loss state for pilots in the affected system. Damage notifications publish after commit.
Restart retains the existing reconciliation of abandoned hacking attempts.

Gameplay references are [probe scanning](https://wiki.eveuniversity.org/Probe_scanning),
[moon surveying](https://wiki.eveuniversity.org/Moon_mining#Moon_Scanning), and
[Ghost Sites](https://wiki.eveuniversity.org/Ghost_Site). The EveJS 261108.1 comparison used
`probeScanRuntime.js`, `surveyProbeRuntime.js` and `hackingContainerState.js`
(SHA-256 prefixes `4973D4AFE1C46906`, `0A9EA2C4CA852EA2` and `FD64BD3CE4F31EC9`).

**Automated validation.** The build passed with zero warnings or errors. The focused probe,
hacking, DED/Ghost, Agency, moon mining and wormhole filter passed 132 cases in 1 minute 19 seconds.
The probe read regression measured zero SQL commands and connections. The Ghost Site test covered
response arrival, ship loss, bonus cache survival and checkpoint reopen in both persistence modes.

**Live acceptance.** Not performed. Agent client testing is disabled.

**Optional maintainer checks.** None.


## Resident ship information modules and drone commands

Information-module cycles, their capacitor payments and active markers, salvage settlement and
scanner results use resident actions. Directional scan baselines use resident membership and current
positions. Tractor start and stop follow the cycle commit and live tractor movement is captured
with the same checkpoint. Drone delegation, scooping, bay health and settings use resident rows
for the pilot, controlled drone and inventory.

Gameplay references are [directional scanning](https://wiki.eveuniversity.org/Directional_Scanning),
[cargo scanning](https://wiki.eveuniversity.org/Cargo_scanning),
[salvaging](https://wiki.eveuniversity.org/Salvaging), and
[drones](https://wiki.eveuniversity.org/Drones). The local EveJS 261108.1 comparison used
`scanMgrService.js`, `salvagerRuntime.js` and `droneRuntime.js`
(SHA-256 prefixes `A565E0C5064A3115`, `9659E071D1D19988` and `163795E56D651C4B`).

**Automated validation.** The focused information and drone filter passed 403 of 404 cases in
5 minutes 23 seconds. The uncached directional test still expected SQL. An updated assertion
verified zero SQL commands or connections with either cache setting. That follow-up and the
resident tractor regression passed all three cases in 11 seconds. The build, Python policy
suites and formatting checks passed.

**Live acceptance.** Not performed. Agent client testing is disabled.

**Optional maintainer checks.** None.

## Automatic signature resolution — November 15, 2026

The administrator's **World & economy → Exploration → Always resolve cosmic signatures** option stages
`settings.exploration.alwaysResolvedSignatures` through the existing revision/import/export workflow.
It defaults to false for new worlds and older documents, and activates only after restart.
Enabled worlds publish exact 100% scanner results at subscription, full-state refresh and signature creation,
and clear retired scanner results. Warp and bookmark authorization uses the active setting while still checking
the current resident site's availability and system. Automatic discovery creates no permanent per-pilot scan grants;
disabling the setting after restart restores normal probe requirements.

Gameplay reference: [EVE University probe scanning](https://wiki.eveuniversity.org/Probe_scanning) describes
normal 25% group, 75% name and 100% warp thresholds. This option is an explicit Eden convenience policy.
Pinned build-3662168 `sensorsuite.overlay.signatures.SignatureHandler.GetSiteData` initializes overlay signals
at zero strength regardless of extra fields. `probescanning.scanHandler.ScanHandler.OnSystemScanStopped`
accepts an empty probe list and registers results without a running scan. Eden reuses that notification and
its existing perfect-result adapter for categories, names and exact positions, following each signature update.
The local EveJS `scanMgrService.js` comparison (SHA-256 prefix `A565E0C5064A3115`) also emits
`OnSystemScanStopped(probeIDs, results, absentTargets)` and records server warp authority separately.
No Carbon-owned codec, transport or Destiny behavior changes.

**Automated validation.** The ordered tool/solution restore, solution build, affected tests, both Python policy
suites and formatting verification passed in **92.97 seconds**. The build had zero warnings/errors;
**257 .NET tests passed** in **58 seconds**, with seven unrelated opt-in package/browser tests skipped.
The catalog policy suite passed eight cases, formatting policy passed nine, and formatting checked 2,316 files.
Documentation targets/anchors, UTF-8/newlines and `git diff --check` also passed. No full regression suite was requested.

Development began with exact filters
`FullyQualifiedName=Eden.Protocol.Tests.Exploration.ProbeScanningTests.AutomaticSignaturesActivateAfterRestartAndPermitNativeWarpAndBookmarksWithoutProbes`
and
`FullyQualifiedName=Eden.Protocol.Tests.Exploration.ProbeScanningTests.AutomaticSignaturesRemoveRetiredResultsAndRevealReplacements`.
The final OR filter used `FullyQualifiedName~` for each of these prefixes:
`Eden.Protocol.Tests.Exploration.ProbeScanning`, `Eden.Protocol.Tests.Exploration.WormholeTravelTests`,
`Eden.Protocol.Tests.Administration`, `Eden.Protocol.Tests.Persistence.WorldConfigurationTests`,
`Eden.Protocol.Tests.Persistence.WorldTuningTests`, `Eden.Protocol.Tests.Persistence.PilotBookmarksTests`,
and `Eden.Protocol.Tests.PilotSessions.BookmarkServiceTests`.
Coverage includes legacy import, staged activation, export/reopen, disabling the policy, native 100% result fields,
warp/bookmark calls without probes, unavailable/foreign-system rejection, retirement/replacement notifications,
and detached checkpoints without permanent automatic scan grants. Initial test-only failures from expecting a
Unicode string instead of native bytes and reading the fixture's ship ID inside a resident transaction were corrected
before the passing final run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** After enabling and restarting, open the scanner without probes,
verify 100% signatures and warp/bookmark actions, then check a newly entered system.

## Probe scan requests and ship changes

Three defects affected the Probe Scanner. Analyze with no idle probes now accepts `RequestScans(None)` and runs a timed
onboard scan with empty probe and result collections. Signature resolution stays unchanged. Ejecting or boarding in the
same system cancels the outgoing hull's active scan in the same resident transaction as the hull change. Deployed probes
remain in the system. A completed combat scan's coordinates are scoped to the hull that performed the scan and are cleared
on a ship change. The new hull requires a fresh combat scan to warp or bookmark a scanned contact.

REA 6.10.1 selected `scanSvc.pyj` (`f49e1f7d1cd3`) and `probeTracker.pyj` (`45084480c225`) from the build 3662168 archive
with SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`
in `ev_d75582391f9a8b8ca8514fb26cff5ffaa3d937ac72134307590b6d1dd5941421`, and `scanHandler.pyj` (`2d9010911023`)
in `ev_f33b37b43ac77a6eb96910ca4ed5411da630e42b55ace9a4fe3b8bce485fb069`. `ScanSvc.RequestScans`, line 245,
uses the active ship ID when `GetProbesForScanning` returns None. `ScanSvc.OnSessionChanged`, line 193, resets scan state
on `shipid` changes and clears combat results while still in space. `ScanHandler.OnSystemScanStarted` and
`OnSystemScanStopped`, lines 29 and 48, consume the two lifecycle notifications. EVE.js 261130.2 `probeScanRuntime.js`
(`4f9ea792d145`) supplies the eight-second default. [EVE University probe scanning](https://wiki.eveuniversity.org/Probe_scanning)

**Automated validation.** The 10-test exact-method filter passed in 12 seconds. The scanner cases verified one timed
onboard completion, cancellation of a durable active scan while keeping probes deployed, and loss of combat coordinates on ejection.
The affected-class filter passed 154 tests in 115.74 seconds. It included `ProbeScanningTests`, `TargetingTests`,
`StructureTargetingTests`, `BookmarkServiceTests`, `SharedBookmarkServiceTests`, `SharedBookmarksTests`,
`CareerExplorerTests`, and both session and persistence `SpaceBoardingTests`. The reports are under
`artifacts/feature-tests/navigation-rea-20261205/results/`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Analyze without deployed probes, then eject during a deployed-probe scan in a cleared system.
