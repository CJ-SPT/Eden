# Interdiction

## Launched bubbles — November 16, 2026

Milestone 1 adds the Interdiction Sphere Launcher I and both published warp-disrupt probes from build **3662168**.
Ordinary probes have a 20 km radius and 120 second lifetime; surgical probes have a 10 km radius and 180 second lifetime.
A paid launch consumes one loaded probe, preserves the launcher magazine/reload rules and starts the weapons timer.
Only null-security and wormhole systems permit bubbles; Zarzakh is rejected. Corruption-based lowsec exceptions require
the separate faction-warfare simulation and are not enabled by this milestone.

The resident world owns independent probe identities, positions, health and exact expiry deadlines. Launch, charges,
capacitor and cooldowns commit together. Probes survive loss, offlining or departure of their launcher; smartbomb damage
can destroy them. Checkpoint projection writes the saved rows; the operation has no offline SQL implementation.
Expired/dead rows are pruned on the next launch in their system. Views exclude them at the exact expiry deadline.

Warp requests reject departure from inside a bubble regardless of warp core strength. A spherical intersection near the
requested destination catches or drags a warp to just inside the first bubble along its line. The 500 km destination
window and deterministic identity ordering are explicit Eden policies informed by the reference engine. Unrelated fields
and mid-route fields do not intercept the warp. Shared resident movement rechecks departure during alignment, including
ships advanced by another observer; a warp already in flight keeps its destination. Shuttles use catalog bubble immunity.

### References and pinned client

Gameplay references: [Interdictors](https://wiki.eveuniversity.org/Interdictors),
[Tackling](https://wiki.eveuniversity.org/Tackling),
[Heavy Interdiction Cruisers](https://wiki.eveuniversity.org/Heavy_Interdiction_Cruisers) and
[Interdiction Nullifier](https://wiki.eveuniversity.org/Interdiction_Nullifier).
The pinned catalog controls sizes, durations, restrictions and skills where contemporary descriptions differ.

The original client archive SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
Inert bytecode inspection confirms `MobileWarpDisruptor.Assemble` reads the type's `warpScrambleRange` and builds the
forcefield; the probe uses the existing native static-ball/slim path. `WarpDisruptFieldGenerating` accepts a range override
in `graphicInfo` for the later HIC milestone. `BaseWarpDisruptSphere` supplies signature and propulsion modifier consumers.
`interdiction_client_test.py` executes eight pinned forcefield setup cases against inert objects.
No client or renderer was started. Carbon's
[Destiny Thunkers.cpp](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Thunkers.cpp) was consulted for the existing
rigid-ball layout; this milestone adds no new binary ball format.

At the user's request, the local evejs snapshot at `F:\Git Repos\evejs` was consulted for behavior. It has no `.git`
metadata, so the consulted source snapshot is identified by SHA-256 rather than an invented revision. Its server package
identifies AGPL-3.0-only licensing; Eden's implementation is independently authored C# and includes no copied evejs code.

| Reference source under `server/src/services/ship/` | SHA-256 |
| --- | --- |
| `interdictionProbeRuntime.js` | `9e7b90ec2285d51b4a91a491b3d30b86e8c6b4969ac2742d2273b91c48b64b84` |
| `interdictionVolumes.js` | `5aabd7a0f983a5713f18f33cd2f57b9219fc099b39abac0ca1e7baff6c57732b` |
| `warpDisruptFieldGeneratorRuntime.js` | `1cf570256208432cf9ea2baed9edfa9bd3497da32016e04794fa1c0dbe077de5` |
| `mobileWarpDisruptorRuntime.js` | `9266f4bf44474ab54d36b270c4881cf100ee26fa9417b9d8a2376e6f705820b5` |

### Milestones and boundaries

1. Launched bubbles: resident probes, warp interception, lifecycle, checkpoints and native launch route.
2. HIC generator: moving fields, focused disruption/scrambling scripts, assistance restrictions and native cycle controls.
3. Nullifiers: eligible fitting, online penalties, paid immunity windows, cooldowns and bubble-only protection.

The later [mobile deployables and stasis probes](#mobile-warp-disruptors-and-stasis-webification-probes) milestone expands
this launch path. Capital travel has its own [protocol record](capital-logistics.md). Native rendering and interaction
are unverified until maintainer acceptance.

**Automated validation:** Tool/solution restore, solution build, 438 affected .NET tests, both Python policy suites
(8 catalog and 9 formatting cases) and formatting verification passed in **268.11 seconds**. The affected filter was
`FullyQualifiedName~Eden.Protocol.Tests.Propulsion|FullyQualifiedName~Eden.Protocol.Tests.Flight|FullyQualifiedName~SmartbombTests|FullyQualifiedName~AmmunitionTests`.
Eight additional pinned-client forcefield cases passed headlessly. Development began with exact geometry, probe-lifecycle
and native-launch method filters through `tools/Test-Feature.ps1`. The tests cover both probe profiles, geometry, security
rejection, launch notifications, smartbomb destruction, exact expiry, checkpoint reopen and warmed SQL-free reads.
An earlier affected run was stopped after 314 passes and nine failures from the newly injected service reading absent
resident fixtures. The correction returns an empty read view without adding SQL gameplay and passed the exact failing
factory method and the complete affected filter above. No full .NET regression suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Inspect a launched bubble and its expiry; verify catch/drag landing and alignment interruption.

## HIC fields and focused scripts — November 16, 2026

Milestone 2 admits all eight published static Warp Disruption Field Generators and both focused scripts. Unscripted
fields follow the current committed HIC position and share probe interception rules. Source loss, docking, travel,
offlining, disconnection and exact paid-cycle expiry remove their gameplay effect. Manual deactivation finishes the paid
cycle; repeats buy a fresh cycle and stop on failed payment, invalid membership, lost locks or targets.

The native script group 908 uses ordinary single-charge loading with no script consumption. Catalog fitted modifiers
change range, capacitor cost, duration, signature bonus and space restrictions. The ordinary generator has a 30-second
cycle; either script reduces it to six seconds. Focused disruption uses 150% of the unscripted range; focused scrambling
uses 80%. Hull skills still modify the actual module graph. Both targeted modes supply the catalog 100-point tackle,
use locks/range and existing Crimewatch legality, and permit empire activation. Scrambling also suppresses MWD;
both focused modes suppress micro jumps. Focused tackle prevents docking at player structures. Capital gate/cyno/jump
consumers remain with capital admission and are not supplied by this milestone.

Active generators reject targeted remote assistance through the existing fitting attribute. Unscripted generators apply
their catalog signature-radius penalty; loaded scripts remove it. Existing paid heat handles generator and launcher overload.
The common resident timed-module owner removes expired focused rows and moving fields, so late callbacks cannot keep an
unpaid tackle or assistance restriction alive. Checkpoints capture paid deadlines and fields; startup clears connection-owned
HIC effects while preserving independent launched probes and spent capacitor/cooldowns.

The pinned default effect is 3380 (`warpDisruptSphere`); script defaults are 6849/6848
(`shipModuleFocusedWarpDisruptionScript` / `shipModuleFocusedWarpScramblingScript`). Scripted beams and incoming EWAR use
the existing pinned tackle wire adapter. See [native HIC visuals and scripted activation](#native-hic-visuals-and-scripted-activation)
for the corrected module notification and `graphicInfo.range` payload.
The wiki, local evejs snapshot hashes and Carbon revision recorded above remain the references. Contemporary prose and
the pinned focused-disruption effect differ on micro-jump stopping; Eden applies the documented HIC gameplay restriction
explicitly without giving the disruption script MWD suppression.

**Automated validation:** Tool/solution restore, solution build, **559 affected .NET tests**, both Python policy suites
(8 catalog and 9 formatting cases) and formatting verification passed in **321.77 seconds**. Twelve pinned-client probe/HIC
setup cases also passed headlessly. Fourteen combined new-feature cases passed during development, including exact
moving-field, focused-profile and native-focused-route filters through `tools/Test-Feature.ps1`. They cover catalog
admission, typed rejection, movement, penalties, locks, native visuals/EWAR, checkpoint capture and exact expiry.

An initial affected run was stopped at 322 passes and seven failures. Two micro-jump cases exposed a query-adapter
translation issue in the new focused check; explicit enum comparisons corrected it. A complete-session structure-service
fixture could tick into Abyssal monitoring without a resident world; that fixture now starts a resident owner. All three
corrected cases passed together. A development rebuild attempted while the initial test host still held its assembly
produced a file-lock build failure; it was rerun after stopping that host, not counted as a test result.

Four other cases reproduce on unmodified milestone-1 commit `52559fab` and are excluded from the final affected filter:
`CapacitorWarfareTests.AdmittedEnergyHullBonusesConsumeTheirEarnedModifiersOnce` for hulls **49710** and **47269**
(the shared probe helper lacks skill 47870), and both
`RemoteAssistanceTests.FutureLogisticsHullSelectorsHaveKnownConsumersWithoutEnablingTheirHullCohort` cases
(11989/11978 are already admitted T2 hulls). The isolated baseline worktree was removed after saving its TRX evidence.
The structure-service case passed in isolation on that baseline, so it is treated as a timing-sensitive fixture correction,
not a baseline exclusion.

The next broad filter reached 575 passes before being stopped with three additional stale audit failures. Baseline
`52559fab` also reproduces the energy-hull helper failures for hulls **49711** (missing skill probe 3348) and **47270**
(missing skill probe 47871), and the old `MutadaptiveRemoteRepairTests.RestrictionsAndDuplicateFittingPreserveInventory`
assertion that an already-admitted T2 logistics hull cannot assemble. The final filter selects the actual owning classes
by their full namespace/class prefix, rather than matching other class names that contain `RemoteRepairTests`, and omits
the unrelated generic energy-hull audit method. All these broader-run limitations remain recorded; no full suite was run.

Final affected filter:

```text
(FullyQualifiedName~Eden.Protocol.Tests.Propulsion.|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SupportModuleTests.|FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteAssistanceTests.|FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteRepairTests.|FullyQualifiedName~Eden.Protocol.Tests.Combat.CapacitorWarfareTests.|FullyQualifiedName~Eden.Protocol.Tests.Structures.StructureTests.|FullyQualifiedName~Eden.Protocol.Tests.Docking.StructureServiceTests.|FullyQualifiedName~Eden.Protocol.Tests.Flight.FlightBoundaryTests.|FullyQualifiedName~Eden.Protocol.Tests.Thermal.ElectronicSupportHeatTests.|FullyQualifiedName~Eden.Protocol.Tests.Ammunition.AmmunitionTests.)&FullyQualifiedName!~FutureLogisticsHullSelectorsHaveKnownConsumersWithoutEnablingTheirHullCohort&FullyQualifiedName!~AdmittedEnergyHullBonusesConsumeTheirEarnedModifiersOnce
```


**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Inspect the moving field's earned radius; verify scripted beams and recipient EWAR indicators.

## Interdiction nullifiers — November 16, 2026

Milestone 3 admits all four published high-slot Interdiction Nullifiers from the pinned catalog. Existing hull fitting
restrictions and admission still apply; this does not enable strategic cruisers or other deferred hulls. One nullifier
can be fitted per ship. Online modules apply the catalog targeting-range, scan-resolution and drone-bandwidth penalties.
Earned hull modifiers operate on the same graph: the Ares role reduces the penalties and reactivation delay and doubles
the immunity duration. Fitting previews and resident calculations share these consumers.

| Nullifier | Base immunity | Reactivation after immunity | Capacitor |
| --- | --- | --- | --- |
| I (58919) | 10 s | 100 s | 50 GJ |
| Compact (58966) | 12 s | 130 s | 50 GJ |
| Enduring (58971) | 12 s | 130 s | 35 GJ |
| II (58972) | 15 s | 150 s | 50 GJ |

A paid activation commits capacitor, the exact active deadline and the reactivation deadline atomically in resident state.
The pinned effect 8117 (`interdictionNullifierBonus`) uses attribute 3115 (`durationHighisGood`) and is warp-safe.
It can activate through an existing cloak without breaking that cloak. Native notifications expose the active effect,
capacitor and next activation time. Nullifiers run one paid cycle without automatic repeat; manual deactivation ends
at the paid deadline. Offlining, source loss and disconnection remove immunity while preserving the cooldown and payment.
Checkpoint projection and reopened checkpoints preserve those costs and deadlines.

Immunity bypasses probe and unscripted HIC departure/catch/drag checks. Focused HIC scripts and ordinary targeted tackle
retain their effects. A nullifier that expires while a ship aligns inside a bubble stops that unfinished warp; an already
in-flight warp retains its selected destination. Fitted Higgs Anchor rigs and burst jammers suppress immunity, including
offline imported burst jammers; their fitted catalog effect also forces the reported ship attribute to zero. Burst-jammer
activation remains a separate feature. Innate shuttle immunity still works without a module.

The wiki and local evejs references above informed immunity eligibility and bubble-only behavior. The pinned catalog
controls profiles and role bonuses. Warmed bubble checks inspect resident membership and exact paid deadlines without
SQL or rebuilding a fit; source mutations remain serialized through the existing world owner.

**Automated validation:** Tool/solution restore, solution build, **484 affected .NET tests**, both Python policy suites
(8 catalog and 9 formatting cases), twelve pinned-client probe/HIC setup cases and formatting verification passed in
**257.96 seconds**. The content-coverage inventory was regenerated from the pinned catalog. Development exact filters
through `tools/Test-Feature.ps1` covered the four paid profiles, native cloaked activation/alignment expiry, incompatible
fits and checkpoint reopen.
The complete nullifier class passed 16 cases before final integration checks. Development exposed repeated fitting
calculations in observer immunity reads; the final lookup uses resident membership/deadlines and asserts zero SQL
commands, connections and fitting calculations. Test setup corrections positioned the cloaked ship away from scenery,
supplied the resident spatial service, and accounted for capacitor recharge after the saved cooldown. A missing namespace
import in the fitted-jammer attribute change caused a development build failure and was corrected before validation.
The first affected validation sequence was interrupted after the native translocation menu's in-space case reached Abyssal
monitoring with no resident world. Its complete-session fixture now starts a resident owner; the failing method is
included in the final affected filter. The interrupted run produced no completed TRX and is not counted as a pass.
No full .NET suite was requested or run.

Final affected filter:

```text
FullyQualifiedName~Eden.Protocol.Tests.Propulsion.|FullyQualifiedName~Eden.Protocol.Tests.Flight.|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PassiveFittingTests.|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingConstraintTests.|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ModuleFittingTests.|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipRigTests.|FullyQualifiedName~Eden.Protocol.Tests.Persistence.RigRulesTests.|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipContentCoverageTests.|FullyQualifiedName=Eden.Protocol.Tests.Persistence.TechTwoHullTests.EveryPublishedTechTwoSubcapitalHasAnExplicitOperationalOrDeferredOwner
```

Merge verification combined feature commit `2b48f0ee` with main's planetary fixes through `fb511962`.
The protocol-index conflict retained both topic entries. Tool/solution restore, solution build, **57 focused .NET tests**,
both Python policy suites and formatting verification passed in **80.56 seconds**. The merge filter was:

```text
FullyQualifiedName~Eden.Protocol.Tests.Propulsion.InterdictionTests.|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.HicInterdictionTests.|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.NullifierTests.|FullyQualifiedName~Eden.Protocol.Tests.Planetary.PlanetaryClientTests.|FullyQualifiedName~Eden.Protocol.Tests.Planetary.PlanetaryProtocolTests.
```

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Inspect nullifier cycle/cooldown indicators while cloaked; verify the native alignment stop at expiry.

## Interdiction cleanup during session ticks

On November 23, 2026, HostCram logged `PersistenceRequiredException` while ending an interdiction effect during a player
tick on revision `2fefe2156`. The tick supplied the pilot's system context. Cleanup took that system's owner before asking
for the shared resident transaction, which rejected the acquisition order and disconnected the session. The container
reported zero restarts and continued writing checkpoints after the incident.

Cleanup now acquires shared ownership before reading the focused tackle edge. The resident transaction then resolves the
source and any ship target to their owning systems and settles the active module, tackle, field and heat together. The
session clears the effect after resident cleanup succeeds. Paid deadlines and cooldowns retain the behavior covered by the
pinned catalog and the [focused HIC](#hic-fields-and-focused-scripts--november-16-2026) and
[nullifier](#interdiction-nullifiers--november-16-2026) records above.

**Automated validation.** Both native expiry flows reproduced the exception with the pilot's system context before the
fix. The focused `HicInterdictionTests`, `NullifierTests` and `InterdictionTests` selection passed all 37 cases after the
fix. The isolated build took 12.15 seconds and reported no warnings. The test runner reported 20 seconds.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Native HIC visuals and scripted activation

Build 3662168's `ModuleButton.GetRelevantEffect` checks the loaded script for targeting and safety. `ActivateEffect`
then calls the generator's default `EffectWrapper.Activate`, which sends `dogmaIM.Activate(moduleID, 'warpDisruptSphere',
targetID, repeat)`. Eden resolves the effective mode from the loaded charge inside the resident activation transaction.
The module's Godma state and start/stop notifications use effect 3380 because the button tracks that effect on the
generator. A focused cycle uses the corresponding disruption or scrambling beam and recipient EWAR indicator.

The pinned `FxSequencer.OnSpecialFX` passes `graphicInfo` through to the effect constructor. `WarpDisruptFieldGenerating`
reads its `range` attribute and scales the 20 km visual model to the paid gameplay radius. Eden sends a `utillib.KeyVal`
with that radius for both activation and grid-entry replay. These fixes keep the existing Destiny ball format.

The archive hash and gameplay references are recorded under [References and pinned client](#references-and-pinned-client).
The local evejs reference resolves the same module-to-charge transition in `server/src/space/runtime/moduleActivationEffectRecord.js`
(SHA-256 `3d5d044409219f924f0deef8d12426c1436c47ec6fb93f60ae2327b32eb38d7c`).

**Automated validation.** The two scripted activations and the bubble serialization failed against the original code.
The three exact cases passed after the fix (12.57 s build and 9.63 s runner time). The bubble case checks the same
19.2 km radius for the source and a late observer. The affected filter below passed 92 tests in 34.99 s. Tool and
solution restore, build, both Python policy suites, 14 inert pinned-client cases and the format check passed in 77.80 s
including the affected tests. The full .NET suite was outside the requested scope.

```text
FullyQualifiedName~Eden.Protocol.Tests.Propulsion.HicInterdictionTests.|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.InterdictionTests.|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.NullifierTests.|FullyQualifiedName~Eden.Protocol.Tests.Ammunition.AmmunitionTests.|FullyQualifiedName~Eden.Protocol.Tests.Combat.AdvancedWeaponTests.|FullyQualifiedName~Eden.Protocol.Tests.Fleets.CommandBurstTests.|FullyQualifiedName~Eden.Protocol.Tests.Structures.StructureTetherTests.
```

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Inspect the moving bubble from a second client. Cycle both focused scripts on a locked target.

## HIC bubble visuals across paid cycles

Eden previously sent an `OnSpecialFX` stop and start on each paid repeat. This recreated the bubble graphic on the
pilot's client, and peers received the same transition when the active contact changed. The one-cycle FX timer could
also expire before the server processed the renewal.

The pilot and observers now keep the original visual through a successful renewal at the same radius. The pinned
`FxSequencer.OnSpecialFX` adds one to the positive wire repeat count, so Eden uses `int.MaxValue - 1` for the bubble
visual. `Activation.PurgeTriggers` retains that activation across normal cycle boundaries, and the HIC effect's
`Repeat` method leaves the graphic in place. The server sends a stop when the generator ends and rebuilds the visual
when a newly paid cycle changes the radius. Each renewal charges capacitor and commits a new paid deadline in the
resident world.

The pinned archive and [gameplay references](#references-and-pinned-client) are the same as above. The local evejs
`server/src/space/runtime/activeModuleSpecialFx.js` uses extended client repeat counts for continuous beam visuals
(SHA-256 `235a5ae1bd7971ba1649cf58c42c0c5554b5ce7501684990c192444e38980e62`).

**Automated validation.** `HicInterdictionTests.NativeFieldDeactivateFinishesThePaidCycleAndPublishesRange` reproduced
the one-cycle FX payload before the fix. After the fix, the exact case passed (9.39 s build and 7.85 s runner time),
including a repeat processed 250 ms after its deadline. The test checks the pilot and observer command queues for
continuity and verifies one stop after deactivation. The affected filter passed 116 cases in 75.26 s. Both Python
policy suites and all 16 inert pinned-client cases passed, including native expiration and explicit trigger removal.
The shared checkout's format sweep included archived packages and concurrent edits. The clean worktree passed
the repository format and line-width checks after restore in 37.96 s.

```text
FullyQualifiedName~Eden.Protocol.Tests.Propulsion.HicInterdictionTests.|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.InterdictionTests.|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.NullifierTests.|FullyQualifiedName~Eden.Protocol.Tests.Combat.AdvancedWeaponTests.|FullyQualifiedName~Eden.Protocol.Tests.Combat.SmartbombTests.|FullyQualifiedName~Eden.Protocol.Tests.Combat.AreaWeaponTests.|FullyQualifiedName~Eden.Protocol.Tests.Fleets.CommandBurstTests.|FullyQualifiedName~Eden.Protocol.Tests.Structures.StructureTetherTests.
```

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Watch two consecutive bubble cycles from both clients and verify the bubble drops after deactivation.

## Mobile warp disruptors and stasis webification probes

Build 3662168 publishes nine mobile warp disruptors in group 361. A pilot can launch one unit from a cargo stack for
the pilot or their corporation through bound `ship.Drop`. The deployed item starts free. The owning pilot or a member
of the owning corporation can anchor or lift it within 5 km using `dogmaIM.Activate(itemID, effectID)` with numeric
effects 649 and 650. Both transitions use the type's `anchoringDelay`. `ship.Scoop` and `ship.ScoopToFleetHangar`
check range, hold capacity and loot rights before transferring a free item back to inventory. The resident action
commits the transfer, world identity and exact deadlines together.

| Cohort | Types | Small, medium and large range | Small, medium and large anchor or lift | Decay after launch |
| --- | --- | --- | --- | --- |
| Tech I | 12198, 12199, 12200 | 5, 11.5, 26.5 km | 120, 240, 480 s | 2 days |
| Tech II | 26892, 26890, 26888 | 7.5, 17.5, 40 km | 60, 120, 240 s | 7 days |
| Syndicate | 28774, 28772, 28770 | 7.5, 17.5, 40 km | 60, 120, 240 s | 14 days |

Anchor completion adds the same warp-departure, catch, drag and jump-blocking volume as the other supported bubbles.
Lift completion, decay or destruction removes it at the authoritative boundary. Active bubbles survive owner departure
and checkpoint reopen. Turrets, missiles, bombs and smartbombs settle damage against the deployable's catalog defenses.
Eden uses the EVE.js 2.5 km deployment offset and the pinned catalog's skill requirements, radii and decay durations.
The EVE.js snapshot and hashes appear under [References and pinned client](#references-and-pinned-client).
[EVE University mobile structures](https://wiki.eveuniversity.org/Mobile_structures)

The Stasis Webification Probe (56748, charge group 4088) consumes one round from the existing 15 m³ launcher magazine.
Its 3 m³ volume permits five rounds. The pinned profile gives it a two-second fuse and a 15 km pulse. The pulse applies
a −20% maximum-velocity modifier for 30 seconds to eligible ships in the radius at detonation, including the launcher
if it remains inside the radius. Stasis webifier resistance modifies the result. Successive hits refresh one effect per
target, and normal warp admission is unaffected. Bombs and smartbombs can destroy the probe before the fuse. Probe and
effect state survive launcher removal and checkpoint projection. Warp disruption probes keep their existing mechanics.
[CCP patch 19.01](https://www.eveonline.com/news/view/patch-notes-version-19-01)
[CCP patch 22.02](https://www.eveonline.com/news/view/patch-notes-version-22-02)

The pinned `itemCheckers.pyj` and `menusvc.pyj` identify `Drop`, `Scoop`, and `AnchorObject` for the two effect IDs.
`MobileWarpDisruptor.Assemble` reads the native free flag and catalog radius. The local contact uses Free/Stop before
anchoring and Rigid afterward. The native `AnchorDrop` and `AnchorLift` effects drive the forcefield colors, and
`SetBallFree` updates the existing ball for observers at the transition. `repository.pyj` maps group 4088 to `ScannerProbe`.
Its `Assemble` reads a nullable `warpDisruptionStartTime`, and its `Explode` callback publishes the detonation event.
Eden sends Python `None` for the stasis probe's warp-disruption timestamp and uses a terminal ball removal on fuse expiry.

**Automated validation.** The five focused cases in `InterdictionDeployableTests` and
`InterdictionTests.SmartbombDestroysProbe` passed (16.85 s build, 20 s test runner). They cover mobile anchoring, missile
destruction, range-state boundaries, scoop, checkpoint reopen, stasis damage, refresh, exact expiry and warmed reads.
`MobileDisruptorProtocolTests.NativeAnchoringChangesTheBallInPlaceAndReplaysForNewObservers` passed both cases (11.63 s).
The inert pinned client suite passed the added `AnchorDrop` and `AnchorLift` forcefield transitions.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Deploy and recover a corporation disruptor. Observe a stasis detonation and the victim speed indicator.
