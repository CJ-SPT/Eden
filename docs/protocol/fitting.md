# Fitting and module families

[Documentation](../README.md) / [Protocol index](../protocol.md)

## Attribute Inspector item binding

The stock GM Attribute Inspector resolves an `i2` moniker, asks `IsPrimed(itemID)`, then reads the type ID from
`GetItem(itemID)` when present. Eden admits the location in the caller's session and the same Game Master Low or World
Mod roles that show the stock GM menu. References are connection scoped and expire when the pilot leaves the location.

| Request | Native arguments and reply |
| --- | --- |
| `i2.MachoResolveObject` | The current `(solarSystemID, 5)` or `(stationID, 15)` bind tuple, returning Eden's node ID. |
| `i2.MachoBindObject` | The same tuple and an optional embedded first call, returning the bound reference and that call's result. |
| Bound `IsPrimed` | A positive item ID, returning a Python Boolean. |
| Bound `GetItem` | A positive item ID, returning an inventory `blue.DBRow` when present or Python `None` when absent. |

Primed rows come from the selected character and active hull, owned inventory at the active hull or current dockable,
the dockable's own record, and current flight scene ships, NPCs and space objects. Inspection reads the same resident
inventory and flight view as the session. Foreign docked inventory and off-system IDs provide no row. The bind rules
use system routing at an Upwell docking location. Standard Show Info
and item comparison use the pilot tools described by EVE University. [Show Info and Compare](https://wiki.eveuniversity.org/Show_Info_and_Compare)

Static evidence for build `3662168` comes from the original archive with SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
`AttributeInspector.Refresh` creates the moniker at offset 352, checks priming at 361, and reads the item at 379.
`GetLocationBindParams` supplies the location group tuple. `GetGMMenu` checks `ROLE_GML | ROLE_WORLDMOD`, and the
inspector's free-entry field is enabled for `ROLE_GMH` in the client.

| Decompressed archive entry | SHA-256 |
| --- | --- |
| `eve/devtools/script/svc_dgmattr.pyj` | `b37d3b738e5702f493f0f9cda32fa200c6341e101be514bdd125752d17771e30` |
| `eve/common/script/net/eveMoniker.pyj` | `be14810d589bdb33997db3e06c61bf1b3fa07fe49620efc497ff0524a0fb949f` |
| `eve/client/script/ui/services/menusvc.pyj` | `403dc5ee4f22ed78b37d1f436a77d4842ff91b09723e128aa97bdea4c1047b3d` |

EVE.js `261130.2` has no `i2` service. Its adjacent Dogma Inspector reads appear in
`server/src/services/dogma/dogmaService/itemInfo.js` at SHA-256
`0409d7acf5f9a301472105d499e31b9917bd02afda77b508aed560eaa622fd9e`. Eden follows the pinned client for item reads.

**Automated validation.** The exact filter
`FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.DeveloperItemInspectorTests.InspectorBindsOnlyForStaffAtCurrentLocationAndReturnsNativeRows`
passed both role cases in 10 seconds of reported test time after the isolated build. The cases verify selection,
roles, foreign bindings and items, nested priming, the native inventory descriptor, and rebinding after travel.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Attribute Inspector fitting graph

Build **3662168** uses `dogmaIM.FullyDescribeAttribute(itemID, attributeID, reason)` to request a native list of
text lines. The Attribute Inspector extracts the current value at index 2, the original type value at index 3,
and the modifier graph from index 4 onward. Its adjacent `QueryAttributeValue(itemID, attributeID)` and
`QueryAllAttributesForItem(itemID)` calls read the same fitted attributes as a number and a numeric-keyed map.

Eden uses the selected ship's resident fitting state for Game Master Low and World Mod. The requests accept the
active hull, its fitted modules, or a loaded charge as `(shipID, flagID, typeID)`. The reply includes the pinned
type value and the value from the ordinary fitting projection, including the rules applied after graph evaluation.
The graph records incoming and outgoing operator dependencies, their operands, and stacking exemptions. Read-only
inspection builds a transient graph without retaining it in the shared fitting cache. Separate charged resources,
motion, and combat-cycle state use their existing readers. [EVE University fitting modifiers](https://wiki.eveuniversity.org/Stacking_penalties)

`StateManager.LogAttributeViaStateManager` calls the remote method at offset 151. The pinned
`BaseDogmaLocation` defines the report layout and walks incoming and outgoing dependencies. The stock
inspector uses the role-gated item binding above to resolve physical items before it displays their values.
EVE.js `261130.2` corroborates the description and value replies. Eden supplies the real fitting graph for the
modifier section. The build 3662168 archive has SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

| Evidence file | SHA-256 |
| --- | --- |
| `eve/common/script/dogma/baseDogmaLocation.pyj` | `7e54ec0fc40645b1c8b04a05c038f76cfe279dd9d56a6a0c2f9e6f4bf83867b4` |
| `eve/devtools/script/svc_dgmattr.pyj` | `b37d3b738e5702f493f0f9cda32fa200c6341e101be514bdd125752d17771e30` |
| `eve/client/script/environment/godma.pyj` | `c07388de69e9a1c62b41681daf6c39940c92bcc54a6d22db8e9949147dfa0065` |
| EVE.js `server/src/services/dogma/dogmaService/itemInfo.js` | `0409d7acf5f9a301472105d499e31b9917bd02afda77b508aed560eaa622fd9e` |

**Automated validation.** The exact `NativeInspectorReportsTheCurrentOwnedFittingGraph` filter and the
`Eden.Protocol.Tests.Persistence.DogmaGraphTests` class passed all 10 cases on `371ea5f6` plus the inspection
changes. `tools/Test-Feature.ps1` built in 33.01 seconds with zero warnings or errors and ran in 22.02 seconds.
The route case covers account permissions, rejecting a foreign hull, the native description slots, real incoming
and outgoing edges, the fitted value after skill adjustments, and the change after taking the extender offline.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Neutralizers and NPC local repair

Paid ship neutralizer pulses lower a separate entity capacitor level in the same transaction as the actual GJ drain and
module cycle. Build 3662168 defines a baseline level of one (attribute 1894) and a module multiplier for each NPC size
(1895–1897). A Small Energy Neutralizer I (533) uses approximately 0.88235, 0.96667, and 0.99167 for the three sizes.
The pinned repair attributes identify the size where one is declared. Otherwise Eden uses the nominal signature radius,
with medium starting at 100 m and large at 300 m. Range, capacitor warfare resistance, and signature application scale
each pulse's reduction. Multiple pulses multiply the retained level. The level recovers along the standard capacitor
recharge curve using the NPC recharge duration or the common 500-second NPC value where the duration is absent.

The resident shield and armor scheduler multiplies each due attempt's success probability by the recovered level. It
keeps the repair amount, cycle duration, and independent shield and armor deadlines. Nosferatu changes the GJ pool
independently. Checkpoints preserve both resources, and saved GJ rows from earlier versions start at the baseline repair
level. A due repair reads the resident energy row by NPC ID. The existing SQL path batches due contacts when listing a
system.

This is Eden's hosted implementation of the documented neutralizer effect on NPC local repair chance. CCP's article
establishes the neutralizer and nosferatu distinction. Pinned catalog fingerprint
`45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA` establishes the size modifiers. The EVE.js
`localCycleRuntime.js` (`BD87197A9275`) and `hostileModuleRuntime.js` (`DB747AA99975`) show separate repair probability
and capacitor-pulse paths. The server's original formula for combining the pinned modifiers with the repair roll remains
unavailable. [CCP's Revelations 2.2 notes](https://www.eveonline.com/es/news/view/more-balancing-changes-for-revelations-2.2) ·
[EVE University capacitor warfare](https://wiki.eveuniversity.org/Capacitor_warfare#Capacitor_warfare_and_PvE)

The pinned coverage export marks all 58 published ship neutralizers complete. Focused tests compare a neutralizer and
a nosferatu at a due repair deadline, verify recovery across a checkpoint, and reopen a version-279 capacitor table
with its previous balance intact.

## Tactical ship modes

Confessor, Svipul, Jackdaw, Hecate, Skua, and Anhinga use the three build-3662168 ship modes. Assembly installs
the first mode as a hidden inventory item. The resident world replaces that item and records the next allowed
switch in one commit. The normal cooldown is 10 seconds and Skua's is 2 seconds. Selecting the current mode
leaves the cooldown alone. Boarding, docking, and a checkpoint reopen retain the selected mode. Existing ships
without a saved modifier use the first mode.

`shipStanceMgr.SetShipStance(shipID, stanceID)` returns the previous mode ID. The owner receives the hidden
inventory changes and `OnStanceActive(shipID, stanceID)`. The owner and observers receive the slim field
`shipStance = (oldStanceID, switchTime, newStanceID)`. The shared fitting graph applies the pinned mode
programs to the hull, fitted modules, and loaded charges. Post-division and post-multiplication stay in their
own stacking groups, as in the pinned `dogma/attributes/stackingNurfedAttribute.pyj`. The fitting transition preserves settled shield and
capacitor state. Modules already in a paid cycle use their new module statistics when the next cycle begins.

The verified original `code.ccp` SHA-256 is
`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`.
`shipmode/data.pyj`, `shipmode/notifier.pyj`, and the in-flight stance UI establish the six hull mappings,
the active event, and the slim field. The pinned catalog provides attribute 1985 and the 18 mode programs.
The EVE.js 261108.1 `shipStanceRuntime.js` reference (SHA-256 prefix `BD4BF289B07E`) corroborates the previous-mode
reply and hidden inventory flow. Eden reuses its shared fitting graph and existing Destiny slim updates.
[Tactical Destroyers](https://wiki.eveuniversity.org/T3D) · [Skua](https://wiki.eveuniversity.org/Skua) ·
[Carbon Destiny Ballpark](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)

**Automated validation.** The exact methods `EveryPinnedStanceHullAssemblesAndCompilesThreeModes`,
`NativeStancesRefreshDogmaAndKeepTheExactLockoutAcrossCheckpoint`, and
`PostDivisorsDiminishSeparatelyFromPostMultipliers` passed all three cases in 9.76 seconds after a
13.75-second build with zero warnings or errors. The tests exercise native argument, reply, notification,
and slim item shapes, trained fitting attributes, and the precise saved cooldown boundary.
`tools/Export-TechTwoHullCatalog.py --tactical-modes` reproduced the catalog fixture byte-for-byte.
[Tactical stance tests](../../tests/Eden.Protocol.Tests/Persistence/TacticalStanceTests.cs)

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Switch modes on a tactical destroyer and inspect the HUD and a nearby observer's ship model.

## Strategic cruiser subsystems

Legion, Tengu, Proteus, and Loki each accept one racial subsystem in each of the core, defensive, offensive,
and propulsion slots. Assembly validates all four owned inputs before creating the assembled hull. The
resident fitting graph applies the subsystem layout, hardpoints, resource capacity, role modifiers, and earned
skill bonuses. Active and saved fits use the resulting layout. A pilot can exchange parts at a fitting service,
store spares in the subsystem bay, and remove strategic cruiser rigs intact. Boarding and departure require all
four slots. Fitting changes and the underlying subsystem identities survive a checkpoint.

Build 3662168 `invItemFunctions.AssembleShip` sends a scalar hull ID and the `subSystems` list from
`assembleModularShip`. `clientDogmaLocation.TryFit` uses inventory `Add` for a named subsystem flag.
`fittingSvc.LoadFitting` includes those flags in replacement fits. The pinned catalog uses attributes 1366 and
1380 for the slot and compatible hull, attributes 1368, 1369, and 1374–1376 for the layout, and attribute 2675
for the subsystem bay. The original archive hash is recorded above.

The EVE.js 261108.1 reference uses `liveFittingState.js` (SHA-256 prefix `604FC96B1E57`) and
`shipService.js` (`C34C3573C11C`) for part compatibility and complete-hull checks.
[CCP strategic cruiser refitting](https://www.eveonline.com/fr/news/view/a-tale-of-two-reasonable-things) ·
[EVE University Strategic Cruisers](https://wiki.eveuniversity.org/Strategic_Cruiser)

## Capital propulsion and Abyssal siege

The build-3662168 10000MN afterburners and 50000MN microwarpdrives use the regular paid propulsion and overload
programs. The catalog restricts them to eight capital hull groups. The same checks apply to the two Abyssal
results, which use their rolled attributes when a pilot fits, onlines, or activates the drive. Capital mobility
locks also apply at activation. The standard siege program accepts the published Strategos and Abyssal modules.
Fuel cost and cycle deadlines use the existing siege lifecycle. The active graph consumes the Abyssal module's
own repair, weapon, and fitting rolls.
[Afterburner evidence](#fitting-expansion-milestone-12-afterburner-tier-validation) ·
[Capital ship modes](capital-logistics.md) · [Mutation bounds](abyssal.md#per-item-mutation-coverage)

## Fitting workflow audit

The follow-up audit started at Eden `a65c5408`. It covered client refreshes, applying saved fittings, removing fitted
equipment, and checking imported replacement fits.

- The tuple form of `dogmaIM.ItemGetInfo` reads the same visible capacitor-booster magazine as `GetAllInfo`.
  A slot refresh during reload preserves the visible count and publishes the new count when the reload completes.
- A client that already loaded a corporation or alliance fitting list receives the accumulated changes when access
  returns in the same login. The monitor retains the client's last known revision while membership is absent.
- Applying a fit gives newly installed modules priority for shutdown when the completed layout exceeds CPU, power
  grid, or an online group limit. Existing online modules are preserved when the hull can still power them.
- `DestroyFitting(itemID)` uses the ship bound to the inventory call. An owned inactive hull in the current hangar
  updates its own fitting. Docked module removal and rig destruction enforce Upwell fitting service access.
- Replacement-fit preview checks the module's rack, the hull restrictions, rig size, and total calibration using
  the same rules as the committed fitting path.

Build 3662168 original archive SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
`godma.pyj::StateManager.UpdateItem` reads `ItemGetInfo(itemKey)` at offsets 1249–1267. `fittingSvc.pyj` primes a shared
owner only when its cache is missing (offsets 0–49 in `PrimeFittings`). `LoadFitting` sends the fitting plan at
offsets 898–958. `fittingSlotController.pyj::Unfit` calls `DestroyFitting` on the bound inventory after confirmation.

EVE.js 261108.1 `fittingOperations.js` (`c0f37f9719aa`) preserves matching modules, reconsiders newly fitted modules
for onlining, and validates the bound hull and its docked fitting service before rig removal.
`invBrokerService.js` (`8cec4112de1b`) also checks Upwell fitting access for direct removal.
`fittingMgrServiceHelpers.js` (`8c41ca9b9c44`) filters shared updates by current owner membership.
[EVE University fitting rules](https://wiki.eveuniversity.org/Fitting_ships) ·
[CCP Quantum Core release notes](https://www.eveonline.com/news/view/patch-notes-version-18-12)

### Automated validation

The six exact method filters reproduced all ten cases on `a65c5408` in 34.84 seconds across two runs.
All ten passed with the fixes in 36.71 seconds after a 10.57-second feature build. The final solution build
took 5.92 seconds and finished with zero warnings or errors. The adjacent selection passed 165 cases in
183.22 seconds. The replacement fitting selection passed ten cases in 39.73 seconds. `Format.ps1 -Check` passed
in 76.44 seconds in the isolated verification worktree. The formatting and catalog setup policies passed nine and
eight Python cases respectively.

<details>
<summary>Focused and adjacent test filters</summary>

Prefix each suffix with `Eden.Protocol.Tests.` and join the `FullyQualifiedName` selectors with `|`.
The focused selection uses `=`.

```text
Ammunition.CapacitorBoosterTests.NativeBoosterReloadKeepsTheChargeHiddenUntilItsPaidWindowCompletes
Fittings.SavedFittingsTests.PrimedCorporationFittingsResynchronizeAfterRejoiningInTheSameSession
Fittings.ApplyFittingTests.NativeApplyKeepsExistingOnlineModuleWhenNewModuleExceedsCpu
Fittings.ApplyFittingTests.ReplacementFitPreviewRejectsInvalidRigRackSizeAndCalibration
Fittings.StripFittingTests.NativeDestroyFittingUsesTheBoundLocalInactiveShip
Fittings.StripFittingTests.NativeUnfitAndRigDestructionRequireAvailableUpwellFittingService
```

The adjacent selection uses `~` for these prefixes.

```text
Fittings.
Ammunition.CapacitorBoosterTests
Persistence.PilotFittingTests
Persistence.ModuleFittingTests
Persistence.ShipRigTests
Persistence.FittingConstraintTests
Persistence.PassiveFittingTests
Structures.StructureFittingRulesTests
```

It also includes these exact methods.

```text
Flight.CapitalTravelTests.FittedModuleTogglesAwayFromServiceAndOnlyOnliningChargesCapacitor
Flight.CapitalTravelTests.VentureRefitsAtRorqualAndRespectsRangeAndWeaponsDeadline
```

Two additional exact methods cover the consumers of replacement-fit preview.

```text
Capsuleers.CapsuleerAmmunitionSupplyTests.StrandedBotTravelsToJitaAndBuysAnOnlineFitAcrossRestart
Capsuleers.CapsuleerAmmunitionSupplyTests.EstablishedPilotBuysItsFirstPvpFitFromBountiesAndKeepsItAfterReopen
```

</details>

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

1. Apply a fitting that adds one module beyond the ship's available CPU and check which module stays offline.
2. Remove a rig through the fitting window of an inactive ship in the local hangar.
3. Reopen the booster tooltip while auto-reload is in progress and check the charge count after the sweep finishes.

## Capacitor booster cycle and reload HUD

In space, a capacitor booster reports the duration of its paid cycle to Godma, including changes when overheating
starts or ends at a cycle boundary. Repriming an active booster uses that same duration. The paid cycle continues to
consume one charge (or the catalog charge rate) per activation.

Reload sends the module's reload deadline and the native reload animation before publishing the new charge quantity.
The charge sublocation updates at the committed deadline, then the button's reload lock clears. A client that reconnects
and primes during the reload uses the same saved deadline. The existing ammunition transaction reserves the stacks and
enforces the deadline while the HUD shows the reload.

The pinned Windows client is build 3662168, original archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
`shipmodulebutton.pyj::GetEffectTiming` reads the effect's duration attribute first (offsets 18–145) and
`ShowReloadLeft` uses milliseconds. `godma.pyj::GetReloadTimes` derives the window from `nextActivationTime` and
`reloadTime`. EVE.js 261108.1 publishes the reload window before it publishes the loaded charge in
`dogmaService.js` (SHA-256 prefix `2d54d3db0e48`). `localCycleRuntime.js` (`bd87197a9275`) applies the injection
and charge consumption at the start of the funded cycle. [EVE University capacitor boosters](https://wiki.eveuniversity.org/Capacitor)

## Remote fit preview and fitting receipts

- Ghost Fitting reads an owned remote ship at its saved dockable location. Loaded charges are reported at the
  matching fitted slots so the simulator can reconstruct the fit. The location and solar system must match.
- The fitting UI's available turret hardpoints reflect the actual installed turrets, including offline modules.
- Fitting one unit from a stack preserves its custom volume and builds the fitting receipt from the committed item.

Build 3662168 `tryFit.GhostFitShip` uses `fittingSvc.FittingDictForRemoteShip` and calls
`invbroker.GetContainerContents(shipID, dockableLocationID, solarSystemID)`.
The task tracker calls the bound `GetAvailableTurretSlots` on a high-slot change.
EVE.js 261108.1 references are `invBrokerService.js` (`8cec4112de1b`) and `fittingOperations.js` (`c0f37f9719aa`).
The resident stack split uses the same item condition and volume fields as the compatible SQL fitting path.

## Weapon bank grouping and ammunition holds

- Matching fitted weapon types also need compatible loaded ammunition and charge counts for grouping. Group All
  retains an existing eligible bank master.
- A partial unload takes the requested quantity across the whole bank. The native request carries the bank master
  and one quantity.
- Manual loading resolves the named stacks in the ship's specialized ammunition hold. Exchanging charge types
  preserves the source hold's capacity and returns any removed charges to that hold.

Build 3662168 `clientDogmaLocation.pyj::UnloadAmmoToContainer` resolves the bank master and forwards one quantity.
`DropLoadChargeToModule` passes the selected charge row's `locationID` through to `LoadAmmo`.
EVE.js 261108.1 references are `moduleGroupingRules.js`, `moduleGroupingRuntime.js`, and
`moduleOperation.js` (`c27f281deb63`). [EVE University fitting guide](https://wiki.eveuniversity.org/Fitting_Guidelines)

## Station repair for carried hulls and fittings

Station repair resolves a carried hull and its fitted modules through the carrier's current docking location. An assembled
hull placed in a ship maintenance bay retains its prior NPC station ID. A carrier in space therefore made the stored hull
look available for repair at that station. Quotes and settlement now use the same location check. The resident regression
also covers a carrier docked at the repair facility and preserves the entire payment and repair batch on rejection.

The build 3662168 `repairSvc` calls keep their existing shapes. EVE.js 261108.1 resolves docking through an item's ancestors
in `services/station/repairRuntime.js` (SHA-256 prefix `bec61da2c6cc`).
[EVE University assembly and repair](https://wiki.eveuniversity.org/Assembly_and_Repackaging)

## Dragging loaded charges between fitting slots

The build 3662168 fitting window reads the first returned destination stack ID when a pilot drags a fitted charge
to another module. `FittingSlotController.FitCharges` calls `DogmaLocation.UnloadAmmoToContainer` with ship cargo
as the destination, substitutes the returned item ID for the source sublocation tuple and then loads the charge.
`UnloadAmmoToContainer` returns the actual `dogmaIM.UnloadAmmo` reply. Eden previously moved the ammunition but
returned Python None, so the client kept the old sublocation instead of loading the new cargo stack.

`UnloadAmmo` now returns a Python list of destination stack IDs from the committed inventory changes for ships and
structures. A partial transfer returns the split stack's ID. An unload that moves no charges returns Python None.
`LoadAmmo` continues to return Python None. The fitting window's second call uses the existing loading, compatibility
and reload checks.

Static inspection used the original client archive SHA-256
`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. EVE.js 261108.1 for build 3396210
returns the same list or None in `moduleOperation.js` (SHA-256 prefix `C27F281DEB63`). Eden reuses its existing
Blue list serialization and the pinned 75mm Gatling Rail I and Antimatter Charge S test inputs.
[CCP fitting window](https://support.eveonline.com/hc/en-us/articles/213287845-Fitting-Window) ·
[EVE University fitting by dragging charges](https://wiki.eveuniversity.org/Enforcer_(Career_Agent))

**Automated validation.** Both cases of
`FullyQualifiedName=Eden.Protocol.Tests.Ammunition.AmmunitionTests.NativeSlotToSlotDragReloadsFromTheStackReturnedByUnload`
reproduced the Python None reply before the correction. The final exact filter selected that method,
`NativeLoadingPrimesTheTupleSublocationAndReloadStateForReconnect`,
`AcceptsTheSimulationAmmoSetAndContinuesWithTheNativeLoadCall` and
`NativeBayLoadTuplePrimingPartialUnloadAndPersonalWithdrawalUseCorporationCustody`. All five cases passed in 32.32
seconds. Full and partial ship transfers load another gun using the decoded stack ID and conserve rounds. The simulation
case covers empty unloads and the structure case checks the corporation's destination stack.

The solution build passed in 7.31 seconds with zero warnings or errors. All 86 cases in `AmmunitionTests`,
`WeaponBankTests`, `ApplyFittingTests`, `PilotFittingTests` and `StructureAmmunitionTests` passed. The build and
affected tests took 55.11 seconds. The catalog and formatting policy suites passed eight and nine tests. The added
documentation links, file encoding, whitespace and `git diff --check` passed. `Format.ps1 -Check` passed across
3,150 files. The build, tests and policy checks took 95.03 seconds in total.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Drag loaded ammunition from one fitted railgun onto another compatible railgun in the
fitting window and check that the charge leaves the first module and reloads in the second.

## Module online state in space

Pilots can switch fitted, idle modules online or offline in normal flight without a nearby fitting service. Offlining
does not cost capacitor. Onlining away from an eligible fitting service requires at least 95% charge and reduces it to
33% of capacity. Docked pilots and pilots with access to Eden's mobile fitting service can online modules without that
charge. A weapons timer prevents use of the fitting service, so the ordinary capacitor rule applies to onlining. Installing
or removing a module in space still requires a fitting service.

Build 3662168 `OnlineEffect.Start` in `eve/common/script/dogma/online.pyj` checks `CanFitItemInSpace` before charging
capacitor. `appConst.pyj` specifies 95 and 33 for the minimum and remainder. Below the threshold the native
`NotEnoughCapacitorForOnline` error reports the module type and current and required charge percentages. Both
`dogmaIM.SetModuleOnline` and `TakeModuleOffline` and the bound Godma `online` effect calls use the same resident
operation. Capacitor and module online state commit together and are saved by the existing checkpoint.

The original client archive SHA-256 is `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`.
EVE.js 261108.1 for build 3396210 also supports in-space toggles and checks for 95% charge in
`moduleOperation.js` (SHA-256 prefix `C27F281DEB63`). It uses a 5% remainder. Eden takes the value from its pinned
client. The tests use the build-3662168 Venture and Civilian Gatling Railgun catalog records.
[EVE University modules](https://wiki.eveuniversity.org/Modules#Offline) ·
[EVE University Orca fitting service](https://wiki.eveuniversity.org/Orca_Guide)

**Automated validation.** The solution build passed in 20.31 seconds with zero warnings or errors. The exact-method
filter selected `FittedModuleTogglesAwayFromServiceAndOnlyOnliningChargesCapacitor`,
`VentureRefitsAtRorqualAndRespectsRangeAndWeaponsDeadline` and
`GameplayRejectionShowsTextAndKeepsTheModuleAndSessionIntact`. All seven cases passed in 14.25 seconds. They cover both
native routes, refusal below 95%, success at 95%, capacitor and online-state persistence, idempotent retries, fitting-service
exemption, the weapons timer and the original invalid-operation dialog.

The same filter plus the `PilotFittingTests`, `FittingConstraintTests`, `DeveloperFittingTests` and `MicrowarpdriveTests`
classes passed all 42 cases in 26.89 seconds. The catalog and formatting policy suites passed eight and nine tests.
`Format.ps1 -Check` passed across 3,150 files. The affected run and policy checks took 73.21 seconds in total.
The new documentation links, file encoding, whitespace and `git diff --check` passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Toggle an idle module offline and online outside fitting-service range. After it goes
online, try to online a second fitted module before the capacitor recovers.

## Trained skills in fitting simulation

The build 3662168 fitting simulator reads the selected character's skill modifiers from its local dogma location. If that
location has not been created, `ClientDogmaInstanceManager._GetBrainForGhostFitting` calls
`dogmaIM.GetAllInfo(characterID, None, None)` and consumes `charInfo` as the four-part brain. Ordinary `StateManager.Prime`
passes three flags to `GetAllInfo` and unpacks `charInfo` as a character item map and a brain. Eden recognizes the simulator
request for the selected pilot and returns the four-part brain directly in `charInfo`. Normal ship and structure priming
continue to use the two-part `charInfo` tuple.

The brain now sends the hull bonuses that authoritative fitting already applies for trained CPU, power grid, capacitor
capacity and recharge, targeting range and scan resolution, and shield, armor and structure HP and shield recharge.
Bootstrap and skill-change notifications use the same modifiers, including effective Expert System levels.

Combat drones receive owner-required-skill modifiers for the trained size and racial specialization skills, Drone
Interfacing, Drone Navigation, Drone Sharpshooting and Drone Durability. The client applies each modifier to drones whose
catalog prerequisites match its selector. Catalog effects 316 and 504 carry trained drone count and avionics bonuses for
the local graph. Godma item primes supply effective counts and range for live readouts. The pinned client applies a
five-drone minimum to its fitting preview limit.

The original client archive SHA-256 is
`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. Static inspection covered
`clientDogmaIM._GetBrainForGhostFitting`, `StateManager.Prime`, `FittingDogmaLocation.GetMaxActiveDrones`,
`CharacterDogmaItem.Load`, and `BaseDogmaLocation._UpdateShipEffectsFromBrain`. Build 3662168 supplies hull effects
397, 490, 2432, 485, 507, 699, 392, 271, 446 and 486 and drone effects 316, 504 and 6663–6667. The pinned
`DroneDmgBonus` Python effect 1730 establishes the size and specialization selectors. EVE.js 261108.1 for build 3396210
uses the same effect selector in `fittingBrainBuilder.js` (SHA-256 prefix `6DBAEFBE0CC7`).
[EVE University fitting skills](https://wiki.eveuniversity.org/Fitting_Skills) ·
[EVE University drone skills](https://wiki.eveuniversity.org/Skills:Drones)

**Automated validation.** `Test-Feature.ps1` passed 13 cases after a 15.50-second build and 22.71-second test command.
The filter selected `EarnedShipAttributeSkillsMatchTheAuthoritativeFit`,
`NativeDronePrimeUsesSkilledHpAndDamageForTooltipsAndBayDamageGauges`, `NativePrimeAndFittingBrainCarryDroneControlAndTracking`,
`NativeExpertSystemUnlocksRetrieverAndStripMinerUntilExactExpiryThenSupportsRemoval` and
`DockedControlInstallsAthanorCoreFuelAndServiceAndCheckpointsTheRealShip`. Coverage includes untrained through level V,
the simulator's reply at a station and under structure control, an active Expert System and the different skill selectors
on Warrior I and II. On `8e41f234`, the same filter with the entire `ExpertSystemTests` class passed 15 cases in 18.15 seconds
after a 19.15-second solution build. Catalog and formatting policy checks passed eight and nine tests respectively.
`Format.ps1 -Check` passed in 56.39 seconds.

The broader check on `6bef7afb` with this change passed 466 of 467 cases in 6 minutes 14 seconds. The filter selected
`PilotBrainTests`, `PilotFittingTests`, `AmmunitionTests`, `CombatDroneTests`, `DroneHullTests`, `DroneEquipmentTests`,
`ExpertSystemTests`, `StructureControlTests`, `TypedCallResultTests`, `FreeSkillPointServiceTests`, `PilotHealthTests`,
`TargetingTests`, `FittingConfigurationTests` and `FittingSnapshotTests` by fully qualified name substring.
`ModuleAndBrainReadsShareTheCommittedGraphAndReturnIndependentAttributes` counted 10 SQL commands against a limit of 9.
The exact-method replay on unchanged `6bef7afb` reproduced the same failure in 13.07 seconds. The full suite was outside
the scope of this run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Simulate the same fit on pilots with different capacitor and shield skills. Compare
Warrior I and II with Minmatar Drone Specialization trained and check the simulated drone control range.

## Marauder Bastion modules

The pinned build **3662168** catalog gives Bastion Module I type **33400**, group **515**, and default effect **6658**
(`moduleBonusBastionModule`, `effects.SiegeMode`). The four Navy and Fleet variants share the effect and use their own
catalog values (types **93999**, **94008**, **94009**, and **94010**). Each fits one module per Marauder, requires Advanced
Weapon Upgrades V and Energy Grid Upgrades V, and has a **60-second** cycle without fuel or capacitor cost. The 50 catalog
modifiers cover mobility, weapon cadence and range, local repairs, damage resistance and remote assistance. Rate of fire is
exempt from stacking penalties. Bastion's range, repair amount and resistance bonuses share the corresponding stacking
groups. Rapid Heavy Missile Launchers receive neither Bastion's cadence bonus nor its missile range bonus.

EVE.js **261108.1**, build **3396210**, identifies the effect and enforces movement restrictions in `shipActionRestrictions.js`
(`d394bb2c65f1`) and stops propulsion on activation in `scene/modules.js` (`9dece322a041`).
[Bastion behavior](https://wiki.eveuniversity.org/Marauders#Bastion_Module) ·
[CCP balance notes](https://www.eveonline.com/news/view/patch-notes-version-23-01)

Eden activates Bastion through the native dogma call. An active cycle stops propulsion and locks movement, warp, docking and
tethering. The weapons timer ends 60 seconds after the last active cycle. Deactivating the module cancels repeats and lets
the current cycle finish. Repeats are scheduled while the pilot stays connected. The world checkpoint preserves the active
cycle and weapons timer, and the ship resumes its native Bastion effect on reconnect while the cycle is active.
[Ship content inventory](../ship-content-coverage.json)

**Automated validation.** The exact method `MarauderBastionRunsWithoutFuelAndRestoresItsDeadlineAfterCheckpoint` passed
through `Test-Feature.ps1` in 8.67 seconds after a 10.00-second build. It covers activation without fuel, interruption of
active propulsion, the native effect and 60-second cycle, weapon cadence and shield resistance, checkpoint reopen,
the weapons timer, timed repeats and deactivation. The pinned-catalog export verified fitting and operation admission for
all five module types and the Bastion role on all five Marauder hulls.

Before rebasing, the following focused filter passed **209 tests** in 242.28 seconds.

```text
FullyQualifiedName~TechTwoHullTests|FullyQualifiedName~ShipContentCoverageTests|FullyQualifiedName~PropulsionTests|FullyQualifiedName~StructureTetherTests|FullyQualifiedName~CrimewatchTests|FullyQualifiedName~CapitalTravelTests.MarauderBastionRunsWithoutFuelAndRestoresItsDeadlineAfterCheckpoint|FullyQualifiedName~CapitalTravelTests.RevelationJumpsAndPaysForSiegeThroughCheckpointReopen|FullyQualifiedName~CapitalTravelTests.ApostleJumpsAndAppliesPaidTriageArmorRepair|FullyQualifiedName~CapitalTravelTests.CombatCapitalCannotTakeStargateIntoHighSecurityOrWhileInSiege
```

After rebasing onto `3cdda38f`, the solution built in 15.70 seconds with zero warnings or errors. The overlap filter passed
**15 tests** in 16.64 seconds, including the career-agent repair lesson and the resident remote-repair path.

```text
FullyQualifiedName~CapitalTravelTests.MarauderBastionRunsWithoutFuelAndRestoresItsDeadlineAfterCheckpoint|FullyQualifiedName~CapitalTravelTests.RevelationJumpsAndPaysForSiegeThroughCheckpointReopen|FullyQualifiedName~CapitalTravelTests.ApostleJumpsAndAppliesPaidTriageArmorRepair|FullyQualifiedName~CapitalTravelTests.CombatCapitalCannotTakeStargateIntoHighSecurityOrWhileInSiege|FullyQualifiedName~CareerMissionTests.SoldierModuleLessonsRequireTheMatchingTargetAndPaidRepairCycle|FullyQualifiedName~RemoteRepairTests.WarmRemoteRepairPaysAndSettlesOnceOnResidentWorld|FullyQualifiedName~ShipContentCoverageTests
```

The final exact-method replay on `1547ae5f` passed in 8.39 seconds after an 11.58-second build. The catalog setup and
formatting policy suites passed 8 and 9 cases. `Format.ps1 -Check` and the whitespace check passed. The full .NET suite
was outside the scope of this run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Activate Bastion in a Marauder with a running afterburner. Confirm the transformation,
immobilization, module timer and remaining weapons timer when the cycle finishes.

## Capital Flex Armor and Shield Hardeners

Capital pilots can fit and activate the published Capital Flex Armor and Shield Hardeners. The existing hardener cycle
pays capacitor at activation, applies the fitted resistance modifiers while active and honors the paid cycle when
the pilot requests a stop. Standard fitting restrictions and the one-module-per-group limit apply. The shield variants
also use their catalog hull list, including the Avalanche. Its hull effect 12071 reduces the shield module's grid and
capacitor requirements.

| Family | Module group | Published type IDs | Script group | Effect |
| --- | --- | --- | --- | --- |
| Capital Flex Armor Hardener | 1699 | 41515, 41525–41527 | 1701 | 5231 `modifyActiveArmorResonancePostPercent` |
| Capital Flex Shield Hardener | 1700 | 41516, 41528–41531 | 1702 | 5230 `modifyActiveShieldResonancePostPercent` |

The build 3662168 versions give all four resistances a bonus of 16%, 19% or 20% before stacking penalties, depending
on the module. Each family has four scripts. Effect 6629 triples the selected resistance bonus and zeroes the other
three through the containing module's attributes. Scripts remain loaded across activations and use the existing ammunition
inventory rules. Resistance Phasing uses effects 208, 225, 4976 and 5162 for the catalog's 10% shorter cycle and 15% lower
capacitor cost per skill level. The base cycle is 60 seconds. The normal hardener overload path applies its own pinned
resistance and heat program. `tools/Export-CapitalTravelCatalog.py` regenerates the pinned fitting fixture, SHA-256
`A8E4347A18CBFEB1672B969F67F24A80CE0E10295B2DC8A57A449E53A5FD1834` with LF line endings.

The EVE.js 261108.1 reference applies native hardener effects 5230 and 5231 from effective module attributes, including
charge and overload modifiers. The local `space/runtime/activeShipModifiers.js` SHA-256 is
`260739F3C320F5AABB098CA2BDF6561F8141AE53C71CA08260F28AA52FBF8C62`.
[EVE University capital modules](https://wiki.eveuniversity.org/Capital_Ship_Modules) ·
[EVE University scripts](https://wiki.eveuniversity.org/Scripts) ·
[EVE University Resistance Phasing](https://wiki.eveuniversity.org/Skills:Engineering#Resistance_Phasing)

**Automated validation**

The shared exact selection passed seven cases in 14.35 seconds. It included
`FullyQualifiedName=Eden.Protocol.Tests.Flight.CapitalTravelTests.CapitalFlexVariantsAndScriptsHavePinnedOperatingProfiles`
and `FullyQualifiedName=Eden.Protocol.Tests.Flight.CapitalTravelTests.CapitalFlexHardenerUsesNativePaidCyclesAndRacialScript`.
The three flex-hardener cases cover fitting admission, the Avalanche role, the eight script profiles, wrong-script
rejection via native loading, the unscripted and scripted resistances, capacitor spend, exact expiry and saved cooldowns.
The fixture regenerated byte for byte.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

Load a resistance script, activate the hardener and verify the selected resistance in the ship fitting window.

## Configurable ship fitting budgets

World configuration scales final CPU output, power output, calibration capacity and drone
bandwidth after fitting bonuses. Resident module onlining and full-fit validation use the tuned
CPU and power grid. Rig admission uses the same calibration capacity reported by ship dogma.
Drone launch, continued control, reconnect and delegation use the tuned bandwidth. The world
stores the policy as a configuration revision and activates it at startup.

Build 3662168 catalog IDs are 48 (`cpuOutput`), 11 (`powerOutput`), 1132
(`upgradeCapacity`) and 1271 (`droneBandwidth`). The original archive has SHA-256 prefix
`37FB2AF4FA0EC5C8F`. In `clientDogmaLocation.pyj`, `CheckApplyBrainEffects` applies ship
effects to loaded dogma items and `OnlineModule` runs local activation. In
`baseDogmaLocation.pyj`, `CheckPowerCpuRequirementForOnlineModules` reads both capacity
attributes. Eden sends non-default factors through the existing native item post-multiply
brain effects. The local EVE.js comparison checked `moduleOperation.js` (SHA-256 prefix
`C27F281DEB63C503`), whose online operation compares load against fitted CPU and power output.
See the [CCP fitting window guide](https://support.eveonline.com/hc/en-us/articles/213287845-Fitting-Window).

**Automated validation.** The exact filter passed nine cases in 22 seconds. It covered
`ConfiguredBudgetsDriveResidentFittingAndNativeModifiersAcrossRestart`,
`FullStackLaunchUsesOnlyAvailableControlAndBandwidth`,
`SettingsSaveUpdatesStatusAndKeepsControlsInteractiveAcrossRepeatedSaves` and
`WorldSettingsPageRendersAllActivityTabsAndTheSharedRestartSaveBar`.

The focused fitting, drone, pilot brain and world configuration suites passed 237 of
238 cases in 5 minutes 22 seconds. The only failure, in
`FittingSnapshotTests.ModuleAndBrainReadsShareTheCommittedGraphAndReturnIndependentAttributes`,
counted 10 SQL commands against a limit of 9. An isolated replay on the previous main
commit (`abdddb2d`) reproduced the same result. The solution build, both Python policy
suites and formatting verification passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Save a higher CPU multiplier, restart and confirm the active
ship's Fitting window and module onlining use the larger budget.

[World settings and export keys](../world-configuration.md#fitting)

## Resident inventory and fitting commands

Ship assembly, naming, boarding, capsule exit, corvette recovery, repackaging, and
trashing publish under the resident owner. Trashing checks the complete containment
tree, including escrowed descendants, before removing any item.

Fitting, unfitting, rig removal, online state, and applying a saved fitting use the
resident fitting transaction. Loaded charges follow a removed module into the
destination hold. Applying a saved fitting evaluates the final rack as a unit and
publishes slot, item, and resource changes together. Personal and corporation fitting
plans use resident storage with owner-scoped revision updates after commit.

Gameplay references are [Assembling and repackaging](https://wiki.eveuniversity.org/Assembling_and_repackaging)
and [Fitting ships](https://wiki.eveuniversity.org/Fitting_Guidelines).
The local EveJS 261108.1 comparison used `shipService.js`, `repackagingService.js`, and
`invBrokerService.js` (SHA-256 prefixes `C34C3573C11CBAEC`, `A43E005E94D3270F`, and
`8CEC4112DE1B312B`).

**Automated validation.** The focused inventory, fitting, ship, clone, and character
deletion run passed 418 tests in 7 minutes. The resident assembly test observed no
world-table SQL across assembly, boarding, naming, and a retry, then verified the
active hull and its consumed package after reopen. Solution build, both Python
policy suites, and formatting verification passed.

**Live acceptance.** Not performed. Agent client testing is disabled.

**Optional maintainer checks.** None.

## Multifit rig checkbox on packaged ships, November 22, 2026

Clicking **Fit Ships** with a packaged Venture and matching hangar stock returned `Invalid ship fitting request`.
Build **3662168** `MultiFitWnd.DoFitShips` forwards `rigCB.GetValue()` through `fittingSvc.DoFitManyShips`
as the `ship.FitShips` keyword `fitRigs`. In `carbonui/control/checkbox.pyj`, `SetChecked` stores an integer and
`GetValue` returns it. `fittingSvc.LoadFitting` sends a Boolean on the assembled-ship `FitFitting` route.
The Multifit adapter accepts `0`, `1` and Boolean values and converts them before the shared fitting parser.
Invalid values fail before the resident world assembles a hull or consumes stock.

Inert inspection used pinned archive SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
The `multiFitWnd.pyj` decoded payload SHA-256 is `7072a6670bfbfe081bc3e2b4a665dc379607b7edf36dc823d9719c42005290e4`.
The `checkbox.pyj` decoded payload SHA-256 is `2e32ab9a3d825a7d4e9255214ecdfd635ee79841b6df0f0813ab63bd2c627e1b`.
All three client modules match the staged overlay byte-for-byte. The
[native batch record](#native-multifit-batches-november-15-2026) identifies the EVE.js snapshot and notes the
historical EVE University ship-supply procedure. Carbon Blue distinguishes integer zero and one from the Boolean tags.
[Carbon Blue Marshal.cpp at fcbf0c2][multifit-carbon]

**Automated validation.** The exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Fittings.MultifitTests.NativeRigCheckboxFitsPackagedShipsAndPreservesTheFinalPackageId`
reproduced `Invalid ship fitting request` in all three cases before the fix. After the fix, all three passed in 26.69 s
(17.14 s build), covering one and two packaged Ventures, rig selection and preservation of the final package ID.
The combined `FullyQualifiedName~Eden.Protocol.Tests.Fittings.MultifitTests` and
`FullyQualifiedName~Eden.Protocol.Tests.Fittings.ApplyFittingTests` filter passed 30 cases in 48.86 s.
The solution build passed in 2.21 s with zero warnings or errors. The catalog and formatting policy suites passed 8 and 9 cases.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Click **Fit Ships** on one packaged Venture with the modules in the Item Hangar.
For a fit with a rig, select **Fit Rigs** and confirm the rig is installed on the assembled hull.

[multifit-carbon]: https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp

## Multifit exhausted-stack notifications, November 17, 2026

The maintainer reported an invisible fitted module occupying a slot while appearing to remain in the
hangar after Multifit. The resident batch correctly moves each unit and coalesces changes by item ID.
When the original stack's last unit becomes an assembled module, its final change spans the original
stack quantity and the fitted singleton. The shared notification adapter previously included
`ixQuantity` alongside the assembled row's negative physical quantity (**-1**).

Inert inspection of pinned build **3662168** `invCache.OnItemChange`, lines 252–255, confirms that an
`ixQuantity` change with a negative old or new physical quantity raises `RuntimeError` before inventory
cache processing and Godma forwarding. This explains the stale hangar entry and absent fitted module
without a second authoritative item. The adapter now omits `ixQuantity` for assembled rows while
retaining `ixStackSize` with the original count, plus the location, flag and singleton changes.
Ordinary stack quantity notifications retain both quantity fields. The correction applies to Multifit
and saved-fit application through their existing shared adapter.

The decoded `eve/client/script/environment/invCache.pyj` payload SHA-256 is
`0a8e0dc64921c75f095a0b61eea9319eee24fa61b2024256b3247a3bc147cda8`.
The [EVE University fitting guide](https://wiki.eveuniversity.org/Fitting_ships) supplies the gameplay reference.
Local EVE.js `invBroker/fittingOperations.js` was consulted for its committed fitting-change publication
contract (SHA-256 `c0f37f9719aa8c4c46a01601967d680c25671537b9d329001159ac054347a1d5`, no Git metadata).
Existing Blue DBRow serialization retains the
[Carbon Marshal.cpp reference at fcbf0c2](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp).
The codec, resident inventory transaction and checkpoint format are unchanged.

**Automated validation.** The exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Fittings.MultifitTests.NativeBoundMultifitSplitsPackagesFitsInactiveHullsAndSurvivesCheckpoint`
initially passed the two leftover-stack variants and failed the exhausted-stack variant on the invalid
`ixQuantity` field (9.74-second build, 8.01-second test command). After the correction, combining that
method with `FullyQualifiedName=Eden.Protocol.Tests.Fittings.ApplyFittingTests.AppliesNativeSimulationFitAndReportsShortages`
passed all six cases (5.68-second build, 8.47-second test command). These extend existing flows with
exhausted stacks, one/two leftover units, final notification rows, original stack counts, conserved units,
checkpoint persistence and repeated saved-fit application.

Final validation against `main` at `5ade3cd4` passed **404 affected tests**, zero failed/skipped, in
**203.36 seconds** command wall time with this filter:

```text
FullyQualifiedName~Eden.Protocol.Tests.Fittings|FullyQualifiedName~Eden.Protocol.Tests.Inventory|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotFleetTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingConstraintTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ModuleFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipRigTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotInventoryTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.InventoryStack|FullyQualifiedName~Eden.Protocol.Tests.Docking.TypedInventoryTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionSingletonTests|FullyQualifiedName~Eden.Protocol.Tests.Ammunition.AmmunitionTests
```

Tool restore (**0.17 seconds**), solution restore (**0.72 seconds**) and the solution build
(**18.46 seconds**, zero warnings/errors) passed. Both Python policy suites passed: **8 catalog tests**
(**1.42 seconds**) and **9 formatting tests** (**0.16 seconds**). Formatting verification passed for
**2,598 files** with the 140-character width policy in **46.25 seconds**. The final validation sequence
took **270.54 seconds**. Added documentation links/anchors and `git diff --check` passed.
The full .NET suite was not requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** After updating and reconnecting, Multifit a plan that consumes the full
module stack, then board the resulting hull and verify its modules and the hangar display.

## Native Multifit batches, November 15, 2026

The reported `Unsupported local call ship.MachoBindObject (FitShips)` came from the native Multifit window.
`ship.FitShips` now accepts the keyword-only request, including when embedded in the initial binding call,
and assembles and fits packaged hulls in the pilot's current personal item hangar. The operation leaves the
active ship selected and preserves its rack. The existing supported-hull and module rules, skill checks,
online effects, rig confirmation, fitting limits and hold capacities apply to each new hull.

One resident transaction checks all stock, splits packages without losing units, installs the requested
modules, supplies cargo/drone/fighter holds and assigns ship names. The final package retains its item ID
when it becomes an assembled hull. Successful batches return Python `None`; shortages return
`(listOfTypeQuantityPairs, None)` and assemble nothing. A later fitting or capacity error rolls back the
whole batch, including earlier completed hulls. Notifications publish only committed final item changes
and names. Competing batches serialize under the world owner, and its checkpoints persist the result.
No SQLite gameplay fallback or schema change was added.

Eden bounds a batch to **100 ships**. Stock must be in the current personal item hangar; nested or
corporation containers are rejected. The public-QA item-creation capability remains disabled.

Inert inspection of build **3662168** `fittingSvc.DoFitManyShips` established the eight keywords
`shipTypeID`, `fitInfo`, `itemLocationID`, `cargoItemsByType`, `fitRigs`, `name`, `numToFit`, and
`itemContainerID`, plus the two-field shortage result. The prepared `fittingSvc.pyj` decoded payload
SHA-256 was `a614ecacf2e78c3256c89a0f65bf6e47e7a01b7864c44046eed0fd2c8f822c4b`.
The local EVE.js `shipService.js` snapshot SHA-256 was
`c34c3573c11cbaeca041d2cdc4791e19db7db6759a94f73125ad71e6b62848f1` (no Git metadata; older build 3396210).
It was consulted as a behavior reference without copying implementation; the pinned client determines the
wire shape. Existing explicit Blue adapters are reused without codec changes; the Carbon serialization
reference remains [Marshal.cpp at fcbf0c2](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp).
The [EVE University fitting-management guide](https://wiki.eveuniversity.org/NeoCom#Fitting_Management)
describes Multifit from saved fitting plans; the
[historical ship-supply procedure](https://wiki.eveuniversity.org/Archive%3ANSC_Campus_Defense_Ship_Supply/Creating_the_contracts)
provides supporting evidence for packaged-hull batches and the rig confirmation option.

**Automated validation.** Development began with exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Fittings.MultifitTests.NativeBoundMultifitSplitsPackagesFitsInactiveHullsAndSurvivesCheckpoint`.
Its first two runs exposed incomplete hull-admission metadata in the test fixture, followed by an outbound
bound-reference decoding limitation in the test helper. The corrected fixture uses an admitted Venture and
decodes only the embedded payload; the exact test passed in **7.28 seconds**, with a **5.31-second** build.
The initial **11-case** Multifit selection passed in **12.41 seconds**. After adding full-stack,
competing-batch, in-space and typed-limit coverage, the combined `MultifitTests`, `ApplyFittingTests` and
`PilotFleetTests` selection passed **38 tests** in **17.20 seconds**, with a **5.01-second** build.
An intermediate feature build caught a missing namespace import in the added concurrency test; it was
corrected before that successful run.

Final tool/solution restore passed. The solution build passed with **zero warnings/errors** in **12.97 seconds**.
The following focused filter passed **169 tests**, zero failed/skipped, in **77.40 seconds** command wall time:

```text
FullyQualifiedName~Eden.Protocol.Tests.Fittings|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotFleetTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingConstraintTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ModuleFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipRigTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotInventoryTests|FullyQualifiedName~Eden.Protocol.Tests.Ammunition.AmmunitionTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.ShipTreeSkillServiceTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.FreeSkillPointServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotTrainingTests
```

Both Python policy suites passed (**8 catalog + 9 formatting tests**) in **1.50 seconds**. Formatting verification
passed for **2,261 files** in **31.64 seconds**, along with the 140-character width policy and `git diff --check`.
The build-through-verification sequence took **123.61 seconds**. No full .NET regression suite was requested or run.

Integration with the later container-workflow merge on `main` retained both `containerAccess` and the explicit
target-hull parameter in the resident fitting helper. The final integration filter below passed **46 tests**,
zero failed/skipped, with solution/tool restore, a clean solution build, both Python policy suites and formatting
verification (**2,267 files**) passing. The integration sequence took **76.19 seconds**.

```text
FullyQualifiedName~Eden.Protocol.Tests.Fittings.MultifitTests|FullyQualifiedName~Eden.Protocol.Tests.Fittings.ApplyFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Inventory.CargoContainerWorkflowTests|FullyQualifiedName~Eden.Protocol.Tests.Industry.IndustryContainerTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.ShipTreeSkillServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ModuleFittingTests
```

**Live acceptance.** Not performed; agent client testing is disabled. The supplied screenshot is evidence
of the original failure. Native rendering, input and gameplay feel remain unverified.

**Optional maintainer checks.** From a saved fitting, Multifit two packaged hulls with stock in the Item
Hangar, then confirm their names and contents while the original ship remains active.

## Apply a simulated fitting to the active ship

Build **3662168** routes **Fit Ship** through `hullAndHardwareTypeBrowser.FitShip` and `fittingSvc.LoadFitting`.
The latter calls the bound active ship inventory's `FitFitting` with ship ID, hull type ID, a `defaultdict(set)`
of selected hangar item IDs by type, the docked location, a `utillib.KeyVal` describing the fit, cargo quantities,
and the rig confirmation flag. The reply is a Python list of `(typeID, quantity)` shortage tuples. The browser
then calls the Dogma unload and load routes for ammunition in individual slots. The fitting-name preference sends
a separate `invbroker.SetLabel` call for the active ship.

Eden uses the selected stacks from the pilot's personal hangar and applies supported equipment to the requested slots
of the matching docked active hull. A slot with matching equipment keeps its item identity. Replacing a module returns
it and any loaded charges to the hangar. Fitted rigs stay installed, and fitting new rigs requires the client's
confirmation. The transaction applies module limits, skills, CPU, power grid, calibration, and hold capacity. Cargo,
drone bay, and fighter bay quantities are topped up from available stacks. Slot and hold changes commit together.
The server publishes the final inventory rows, magazine removals, online effects, and ship attributes. The separate
ammunition call accepts the native set of module IDs, including an empty set.

Inert inspection used the original archive for build **3662168**, SHA-256
`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`, specifically `fittingSvc.LoadFitting`,
`shipfitting.fitting.Fitting.GetKeyValForApplyingFit`, and `clientDogmaLocation.UnloadAmmoFromModules`.
Carbon Blue's `ReadObjectReduce` and `ReadObjectDictIter` define the key-then-value iterator that Eden reads as
inert IDs and sets. The local evejs **261108.1** fitting service was consulted for matching-slot behavior and
shortage replies. [Carbon Marshal.cpp revision fcbf0c2](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp) ·
[EVE University fitting guide](https://wiki.eveuniversity.org/Fitting_ships)

**Automated validation.** `ApplyFittingTests` exercises the bound call and native argument encoding, replacement
and unloaded charges, shortages, repeated application, rig confirmation, ammunition follow-up, wrong hull and foreign
source handling, capacity rollback, notifications, and reopened persistence. The focused .NET filter included
`ApplyFittingTests`, `SavedFittingsTests`, `MultifitCapabilityTests`, `PilotFittingTests`, `FittingConstraintTests`,
`ModuleFittingTests`, `ShipRigTests`, `PilotFleetTests`, `PilotInventoryTests`, `AmmunitionTests`, and `BlueMarshalTests`.
It passed 188 tests in 54 seconds. The solution build and both Python policy suites passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer check.** While docked, simulate a fit for your active hull with the parts in your Item Hangar.
Click **Fit Ship** and verify the installed modules and loaded ammunition after leaving simulation.

## Strip fitting from a docked ship

Build **3662168** `menusvc.StripFitting` prompts for confirmation and passes the selected ship ID to
`invCache.StripFitting`. The wrapper binds that ship with `GetInventoryFromId`, calls `StripFitting()` with no
wire arguments, then scatters the local `OnFittingStripped` event for that ship. Inert inspection verified these
calls and `evetypes.const.TYPE_LIST_CANNOT_BE_UNFITTED` (**338**) in the original archive, SHA-256
`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. The pinned catalog's restricted list is empty.
The local Eve.js **261108.1** reference skips rigs and returns True when it moves equipment, or None when empty.
[EVE University asset management](https://wiki.eveuniversity.org/Managing_Your_Assets) documents the docked workflow.

The bound operation strips a local, owned, assembled ship into the personal Item Hangar while docked. It reuses
the fitting service checks and the existing atomic inventory move for all removable modules and their loaded
charges. Rigs, cargo and separate holds stay aboard. Equipment on the restricted list blocks the entire
operation. Cargo capacity is checked against the stripped fitting, and a rejected strip restores every module
and magazine. Successful changes update inventory and module online effects. Stripping the active ship also
refreshes its magazine, weapon banks and dogma attributes.

**Automated validation.** `StripFittingTests` covers active and inactive ships through the native binding,
loaded charge recovery, rig retention, checkpoint reopening and rollback on protected equipment or cargo overflow.
The strip, apply fitting, inactive inventory and ammunition classes passed 51 cases.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer check.** Strip a docked ship with a loaded weapon and a rig, then confirm the weapon and
rounds appear in the Item Hangar and the rig stays installed.

## Bulk and corporation saved fittings — November 11, 2026

Milestone 4 completes existing fitting-plan management with native `SaveManyFittings` and `DeleteManyFittings` on
`charFittingMgr`, and the same seven single/bulk operations on `corpFittingMgr`. `GetCommunityFittings` remains an
empty directory; this milestone does not introduce community or alliance fitting ownership.

Pinned build **3662168** `fittingSvc.PersistManyFittings` sends a dictionary keyed by decreasing negative temporary
IDs. Each value is the existing `utillib.KeyVal` fitting model. Save returns a Python **list** of KeyVals with
`tempFittingID` and `realFittingID`; delete accepts a Python list of positive IDs and returns the committed ID list.
Empty batches succeed without notifications. Both batches validate all entries and owner access before committing;
unknown catalog types, malformed wire values, duplicates, foreign/missing fitting IDs, exhausted capacity and database
failures leave the selection unchanged. Quotas from pinned `appConst` are **500 personal** and **600 corporation**
fittings, including a whole import batch. Overwrites retain the original ID and work at capacity.

Corporation reads require actual current membership. Mutations require the current **CEO**, **Director** or global
**Fitting Manager** role, including title-derived roles; permissions are read from saved membership and effective roles
inside the mutation transaction. Stale session roles, other pilots, other corporations and NPC-corporation writes do not
authorize access. Template changes never buy, fit or move inventory or change wallets.

Schema **142** reuses the existing pilot/corporation inventory-owner registry for saved-fitting ownership. The upgrade
preserves personal rows, IDs, saved timestamps, the AUTOINCREMENT high-water mark, indexes and table triggers. Explicit
pilot/corporation deletion triggers preserve template cleanup. Startup retains foreign-key enforcement throughout the
fitting-table conversion. Earlier records describing the pilot-only foreign key are historical.

Primed fitting sessions monitor an in-memory owner revision; unchanged polls open no connections, run no SQL and perform
no fitting calculations. A committed change reloads an authorized snapshot and emits native add, update and delete
notifications. A local acknowledgement suppresses its own duplicate event while still publishing other committed changes.
Membership is rechecked on reload and departed members receive no fitting contents. Add uses the integer form of
`OnFittingAdded`; overwrite/rename uses its Python-list form because the pinned client invalidates an **existing** cached
ID only in the list branch. Bulk deletion uses `OnManyFittingsDeleted(ownerID, listOfIDs)`. Corporation reads return the
same native dictionary as personal reads, without adding a second object-cache wrapper requiring remote cache eviction.

References: [EVE University corporation role guide](https://wiki.eveuniversity.org/Managing_corporation_members) describes
Fitting Manager and Director authority; [fitting management](https://wiki.eveuniversity.org/NeoCom#Fitting_Management)
describes personal/corporate plans and import/export. Inert inspection used `fittingSvc` bulk persistence/deletion,
`PrimeFittings`, `OnFittingAdded`, `OnFittingDeleted`, `OnManyFittingsDeleted`, and `appConst` from the unchanged pinned
archive SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. No client code was executed.
The existing explicit Blue adapters retain native dictionary/list/tuple/KeyVal forms; the codec and transport are unchanged.
[Carbon Blue Marshal.cpp](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp)
remains the serialization reference at revision `fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae`.

EveJs installed source **261108.1** was consulted as a behavioral reference, independently reconciled with the pinned
client; no implementation was copied. Its snapshot has no Git metadata. Source SHA-256 identifiers:

- `services/fitting/charFittingMgrService.js`: `4A781900585AB05F95F3293FFABD20296ACD5C5739E3B58FF17DCA1106321ADC`
- `services/fitting/corpFittingMgrService.js`: `7C2AAB6C205601A6AAA01CE362461D99C59B1F7052391A192817F7E5846A5B0F`
- `services/fitting/fittingMgrServiceHelpers.js`: `8C41CA9B9C4424285B03915E57B70EA5969F665A5B57885400979340CE01DC5F`
- `_secondary/fitting/fittingStore.js`: `BE4E3EBD0B4CB389C74576E91542D636B1C59D3203192149D0E79247BD4602C9`

**Automated validation:** Tool/solution restore and solution build passed with zero warnings/errors. Final filter
`FullyQualifiedName~Eden.Protocol.Tests.Fittings|FullyQualifiedName~CorporationRoleTests|FullyQualifiedName~CorporationMembershipTests|FullyQualifiedName~CorporationStorageTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~CharacterDeletionTests|FullyQualifiedName~PilotFittingTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`
passed **207 cases** (including **43 saved-fitting cases**), zero failed/skipped, in **72.70 seconds** with four test
workers. Both Python policy suites passed (**8 catalog**, **9 formatting**), formatting verification checked **1,699 files**,
and text/link/anchor/whitespace checks passed. Required checks took **120.72 seconds** on base `bc0444de` plus this
milestone. Coverage includes disk/resident bulk replies and reopen, transaction failures, whole-batch quotas, role
revocation/title/director/CEO authority, foreign-owner isolation, native notifications, unchanged polling, concurrent
change acknowledgement, pilot deletion cleanup and the pilot-only ownership upgrade including sequence/index/trigger
preservation. Development exact filters selected the native bulk/reopen method (2 cases), then the failed-request and
migration/deletion methods (3 cases); all passed after fixture corrections. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Import/delete several personal fits in the fitting browser; with two corporation members,
change a corporation fit and confirm the other open browser refreshes. Native rendering remains unverified.

## T2 subcapital hull admission, November 9, 2026

All **130 published Tech II subcapital hulls** in build **3662168** now support station assembly, boarding, fitting,
flight and saved ownership, including special editions. The original 235-hull set remains, for 365 admitted hulls.
Capital hulls, including jump freighters/lancers/command carriers, and T3 remain excluded. Acquisition and production
remain independent of flight admission.

The typed fitting graph applies supported earned ship/specialization bonuses, native base defenses, fitting reductions,
weapons, propulsion, tackle, remote support, probes, mining and combat-drone traits. T2 drone-bay hulls use the existing
combat-drone controller. Existing assault damage controls gain their eligible hulls. Hull-wide heat selectors and cloak
delay/velocity assignment effects 2252/2253/6385 have explicit adapters; cloak assignments accept only known source/target
attribute pairs. Unknown hull modifiers still reject admission.

No module family or previously rejected module profile is enabled. Missing bombs, bursts, bastion, interdiction equipment,
micro-jump fields, cynos/portals/jump drives, mining/utility drones, Mercoxit, survey probes and special booster/security
traits retain their separate gaps. Affected hulls remain partial in the coverage inventory. Fleet/maintenance bay access
and refitting remain unavailable. Hull admission permits ordinary travel and supported fits without completing these roles.
The coverage refresh also records the previously implemented 14 cloaks and four standard micro-jump drives; their module
admission predates this milestone. The updated inventory marks 47 T2 hulls complete and 83 partial, with 231 admitted
drone-bay hulls across both tech cohorts.

References: [UniWiki ships](https://wiki.eveuniversity.org/Ships) and
[T2 natural resistances](https://wiki.eveuniversity.org/Natural_resistances). Exact defenses, prerequisites and bonuses come
from the pinned catalog, rather than a generic racial resistance formula. Existing Blue/Destiny formats are unchanged.
`tools/Export-TechTwoHullCatalog.py` reproduces the 130-hull fixture and recursive skill/effect/attribute definitions from
the read-only installed catalog. No client was launched.

Automated validation: **801 distinct focused cases passed**, with no failures/skips in the three completed selections:
131 initial T2 admission/lifecycle cases (200.78 s including runner startup), 99 existing small-hull bonus cases (225.31 s),
and 572 affected cases (330.20 s). The admission audit appears in two selections and is counted once. The lifecycle selection
preceded later diagnostic classification/evidence and test-helper corrections; the final affected selection covers those
corrections. All 130 lifecycle cases use real fitting budgets. The full .NET suite was neither requested nor run.
Tool/solution restore, the final zero-warning/error solution build (7.04 s), both Python policy suites (8 catalog cases in
0.765 s and 9 formatting cases in 0.017 s), formatting/width verification for 1,555 files and diff checks passed. The final
restore/format/build/policy/format-check sequence took 68.59 s. The catalog fixture reproduced byte-for-byte, and new
documentation links/anchors and UTF-8 were checked. The last formatter change was layout only in the bonus test helper.

The broader run exposed one **pre-existing performance failure** in
`DroneEquipmentTests.NativeOmniCyclesKeepOnePaidRingRefreshBayAndSpaceAndLeaveWarmObserversWithoutSql(resident: True)`:
the second warmed observer loop issues five SQL commands against an expectation of zero. An exact two-case replay on
unchanged base `4e88e757` and this branch each produced one pass and the identical resident failure. The final 572-case
selection explicitly excludes this method (both parameter cases); its assertion is unchanged. Baseline comparison evidence
was retained locally, and the temporary baseline worktree was removed. This is a known validation limitation, not a T2 fix.

Development corrected outdated T2-rejection expectations and added an existing cloak profile to the general hull-bonus
test helper. Earlier broad runs were stopped on those concrete failures and are not reported as passes. One development
build collided with a running test host; the later build completed after the host exited. Development began with exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Persistence.TechTwoHullTests.EveryPublishedTechTwoSubcapitalHasAnExplicitOperationalOrDeferredOwner`.
Lifecycle cases use real budgets and existing world/session operations, including skill rejection, inventory, ammunition,
saved damage, reopening, undocking and docking. No artificial fitting resources are added.

Completed filters: `FullyQualifiedName~TechTwoHullTests` (initial lifecycle selection),
`FullyQualifiedName~Eden.Protocol.Tests.Persistence.SmallHullBonusTests`, and:

```text
(FullyQualifiedName~TechTwoHullTests|FullyQualifiedName~FittingCapabilityRulesTests|FullyQualifiedName~ShipContentCoverageTests|FullyQualifiedName~CatalogFittingReadTests|FullyQualifiedName~DogmaGraphTests|FullyQualifiedName~FittingConstraintTests|FullyQualifiedName~AssaultDamageControlTests|FullyQualifiedName~DroneRulesTests|FullyQualifiedName~CombatDroneTests|FullyQualifiedName~DroneHullTests|FullyQualifiedName~DroneEquipmentTests|FullyQualifiedName~SpatialModule|FullyQualifiedName~OverloadFitting|FullyQualifiedName~ModuleFittingTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~Hosting)&FullyQualifiedName!~HullLifecycleRetainsSkillsResourcesFittingAndFlightAcrossRestart&FullyQualifiedName!~NativeOmniCyclesKeepOnePaidRingRefreshBayAndSpaceAndLeaveWarmObserversWithoutSql
```

Live acceptance: **Not performed; agent client testing is disabled.**

Optional maintainer checks: inspect a T2 combat fit and a covert/transport fit; board/undock/redock with ordinary trained
skills; verify a missing specialist module still rejects on its newly available hull.

For simulated travelers, refresh the traffic snapshot with the updated build and restart the server to admit newly legal
T2 observations. Every recorded module must already be supported; incomplete/unsupported fits still reject as a whole.
Saved imported pilots retain their existing hulls/fits. Untouched generated Badgers may convert once while docked and
undamaged under the existing traffic provisioning rules.

Catalog fitting rules, weapon tiers, ammunition, repairs, propulsion and tackle.

These records preserve milestone evidence and historical observations. Dates, schema versions, test results and live acceptance apply to the recorded change; they do not establish acceptance of later changes.

## Contents

- [Configurable ship fitting budgets](#configurable-ship-fitting-budgets)

- [Bulk and corporation saved fittings, November 11, 2026](#bulk-and-corporation-saved-fittings--november-11-2026)

- [Multifit item-creation capability, November 9, 2026](#multifit-item-creation-capability-november-9-2026)

- [CPU and power-grid skill budgets, November 9, 2026](#cpu-and-power-grid-skill-budgets-november-9-2026)

- [Paid nanite repair runtime, November 7, 2026](#paid-nanite-repair-runtime-november-7-2026)

- [Nanite repair calculations and character skills, November 7, 2026](#nanite-repair-calculations-and-character-skills-november-7-2026)

- [Overheating calculation foundation, November 7, 2026](#overheating-calculation-foundation-november-7-2026)

- [Assault damage controls and reactive-hardener evidence, November 7, 2026](#assault-damage-controls-and-reactive-hardener-evidence-november-7-2026)

- [Mutadaptive remote armor repairs, November 7, 2026](#mutadaptive-remote-armor-repairs-november-7-2026)

- [Ship content milestone 2: hull and fitting foundation, November 7, 2026](#ship-content-milestone-2-hull-and-fitting-foundation-november-7-2026)

- [Ship content coverage milestone 1, November 7, 2026](#ship-content-coverage-milestone-1-november-7-2026)

- [Player remote shield and armor repairs, November 7, 2026](#player-remote-shield-and-armor-repairs-november-7-2026)

- [Player remote hull repair, November 7, 2026](#player-remote-hull-repair-november-7-2026)

- [Player capacitor warfare and transfers, November 7, 2026](#player-capacitor-warfare-and-transfers-november-7-2026)

- [NPC capacitor pools and drains, November 7, 2026](#npc-capacitor-pools-and-drains-november-7-2026)

- [Remote-assistance calculation foundation, November 7, 2026](#remote-assistance-calculation-foundation-november-7-2026)

- [Player remote tracking and sensor assistance, November 7, 2026](#player-remote-tracking-and-sensor-assistance-november-7-2026)

- [Local ancillary armor and shield repairs, November 7, 2026](#local-ancillary-armor-and-shield-repairs-november-7-2026)

- [Ancillary remote armor and shield repairs, November 7, 2026](#ancillary-remote-armor-and-shield-repairs-november-7-2026)

- [Signature suppression calculation foundation, November 7, 2026](#signature-suppression-calculation-foundation-november-7-2026)

- [Signature suppression operation and timed activation expiry, November 7, 2026](#signature-suppression-operation-and-timed-activation-expiry-november-7-2026)

- [T1 and T2 ship rigs, November 6, 2026](#t1-and-t2-ship-rigs-november-6-2026)
- [Personal saved fitting plans (November 6, 2026)](#personal-saved-fitting-plans-november-6-2026)
- [Persistent weapon grouping](#persistent-weapon-grouping)
- [Shield boosters and physical skillbooks, November 2, 2026](#shield-boosters-and-physical-skillbooks-november-2-2026)
- [Fitting defense-rate selector, November 2, 2026](#fitting-defense-rate-selector-november-2-2026)
- [Small hybrid turrets and ammunition, November 2, 2026](#small-hybrid-turrets-and-ammunition-november-2-2026)
- [Trained weapon tooltip calculations, November 2, 2026](#trained-weapon-tooltip-calculations-november-2-2026)
- [Afterburner propulsion and Navigation skills](#afterburner-propulsion-and-navigation-skills)
- [Rearranging fitted modules](#rearranging-fitted-modules)
- [Fitting expansion milestone 1: catalog fitting definitions](#fitting-expansion-milestone-1-catalog-fitting-definitions)
- [Fitting expansion milestone 2: hull passives and shared modifiers](#fitting-expansion-milestone-2-hull-passives-and-shared-modifiers)
- [Fitting expansion milestone 3: passive equipment bonuses](#fitting-expansion-milestone-3-passive-equipment-bonuses)
- [Repeating module HUD timer repair](#repeating-module-hud-timer-repair)
- [Fitting expansion milestone 4: local Tech I armor repairers](#fitting-expansion-milestone-4-local-tech-i-armor-repairers)
- [Fitting expansion milestone 5: active Tech I hardeners](#fitting-expansion-milestone-5-active-tech-i-hardeners)
- [Fitting expansion milestone 6: Tech I capacitor boosters](#fitting-expansion-milestone-6-tech-i-capacitor-boosters)
- [Fitting expansion milestone 7: unrestricted microwarpdrives across tiers](#fitting-expansion-milestone-7-unrestricted-microwarpdrives-across-tiers)
- [Fitting expansion milestone 8: passive tier backfill](#fitting-expansion-milestone-8-passive-tier-backfill)
- [Fitting expansion milestone 9: capacitor-booster tier backfill](#fitting-expansion-milestone-9-capacitor-booster-tier-backfill)
- [Fitting expansion milestone 10: armor-repair and hardener tier backfill](#fitting-expansion-milestone-10-armor-repair-and-hardener-tier-backfill)
- [Fitting expansion milestone 11: shield-booster tier validation and skill ownership](#fitting-expansion-milestone-11-shield-booster-tier-validation-and-skill-ownership)
- [Fitting expansion milestone 12: afterburner tier validation](#fitting-expansion-milestone-12-afterburner-tier-validation)
- [Fitting expansion milestone 13: ordinary ore-laser tiers, residue and rounding](#fitting-expansion-milestone-13-ordinary-ore-laser-tiers-residue-and-rounding)
- [Fitting expansion milestone 14: hybrid turret and charge tiers](#fitting-expansion-milestone-14-hybrid-turret-and-charge-tiers)
- [Fitting expansion milestone 15: projectile turrets and ammunition](#fitting-expansion-milestone-15-projectile-turrets-and-ammunition)
- [Fitting expansion milestone 16: energy turrets and persistent frequency crystals](#fitting-expansion-milestone-16-energy-turrets-and-persistent-frequency-crystals)
- [Fitting expansion milestone 17: local hull repairers across tiers](#fitting-expansion-milestone-17-local-hull-repairers-across-tiers)
- [Fitting expansion milestone 18: missile fitting, ammunition and owner modifiers](#fitting-expansion-milestone-18-missile-fitting-ammunition-and-owner-modifiers)
- [Fitting expansion milestone 19: missile motion, swept contact and native balls](#fitting-expansion-milestone-19-missile-motion-swept-contact-and-native-balls)
- [Fitting expansion milestone 20: paid missile firing and shared NPC impacts](#fitting-expansion-milestone-20-paid-missile-firing-and-shared-npc-impacts)
- [Fitting expansion milestone 21: scripted tracking, guidance and sensor modules](#fitting-expansion-milestone-21-scripted-tracking-guidance-and-sensor-modules)
- [Fitting expansion milestone 22: tackle and warp navigation](#fitting-expansion-milestone-22-tackle-and-warp-navigation)

## Local ancillary armor and shield repairs, November 7, 2026

Milestone 5's first checkpoint enables all **18 ordinary static local ancillary repairers** in build **3662168**: ten shield boosters (group **1156**) and eight armor repairers (**1199**), including the Xarasier variants and capital-size module profiles. The eight published Abyssal mutation templates remain excluded. The production inventory retains **6,079 entries**, **235 admitted hulls** and **76 drones**; module/rig admissions increase from 3,366 to **3,384**, and charge admissions from 800 to **801**. Exactly these 18 modules and Nanite Repair Paste change. Every repairer retains an overheating gap; paste retains its unfinished overheating-repair consumer. This checkpoint does not close advanced defenses or the full completion program.

Shield effect **4936**, `fueledShieldBoosting`, repairs at cycle start. A loaded cycle consumes one capacitor charge and pays no capacitor; an empty cycle pays the effective capacitor cost for the same repair amount. Charge group comes from catalog attribute **605**, `chargeGroup2`, and charge sizes must match exactly. Small boosters use meaningful size **0**, including Cap Booster 25. Larger boosters cannot load smaller-size charges to extend their burst. Actual charge volume determines magazine capacity: for example a small booster holds seven normal 25s or nine Navy 25s, with the same repair per activation.

Armor effect **5275**, `fueledArmorRepair`, always spends capacitor at cycle start and repairs at cycle end. Paste is type **28668**, group **916**, with volume **0.01**. Required paste is the module's integer `chargeRate`; the catalog's charged armor multiplier **1886** is three. If fewer units remain, all are consumed and only the additional paste bonus scales with that fraction. A medium repairer with base amount 207 and rate four repairs 310.5, 414 or 517.5 with one, two or three paste, and 621 with four. Empty operation repairs its base amount. Catalog fitted-group limits enforce one ancillary armor repairer while allowing ordinary repairers alongside it.

The existing fitting graph supplies earned skill, rig and hull modifiers before payment. Shield Compensation reduces the empty shield capacitor cost; charged cycles remain free of capacitor cost. Armor duration follows its prerequisite repair skills. Real-budget Incursus and Breacher tests verify their trained repair bonuses. Full-profile tests use artificially enlarged Ibis fitting/resource budgets to exercise every static module, including capital sizes; they establish module behavior, not capital hull admission or real-budget capital fits. The module graph retains the nominal armor amount: the pinned tooltip applies its own charged multiplier, so projecting the fueled amount into the graph would count that multiplier twice.

Fuel ownership, stack form, positive quantity, exact compatibility and magazine capacity are checked in the same transaction as capacitor, health or pending repair, and cooldown. A rejected request leaves all of them unchanged. Existing loading/unloading checks reject changes during a paid cycle or reload. Reload uses the catalog's **60,000 ms** deadline. Schema remains **104**: existing owned charge stacks, module cooldowns and paid local-repair rows persist the result without new saved entity fields. Restart retains remaining paste, spent capacitor and the exact paid armor amount/deadline; that amount completes once. Shield repair is already committed at cycle start. Restored pending armor cycles use the native ancillary effect identity and do not invent offline repeats.

Native activation dispatch accepts the two fueled effect names and publishes the actual **4936/5275** effect identities through the ordinary HUD and ship-state prime. Quantity changes use the existing magazine adapter, including zero at depletion; observer graphics reuse `effects.ShieldBoosting` and `effects.ArmorRepair`. A fueled chain finishes its last paid interval and stops when its magazine empties. The client may then request an ordinary cargo reload according to its own auto-reload setting. No server-side auto-reload preference is invented. Explicitly activating an empty module supports its unfueled mode and repeats while payment succeeds. Manual stop finishes the paid interval.

Evidence: the pinned client archive SHA-256 is **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, and catalog fingerprint remains **45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA**. Inert inspection of `shipmodulebutton.pyj.AutoReload` and `Update` establishes the client-owned setting and inactive-effect/zero-quantity trigger. `clientDogmaLocation.pyj.LoadAmmoTypeToModule` resolves matching cargo stacks and invokes the existing load route. `godma.pyj.GetReloadTimes` reads next activation and reload time; `moduleButtonTooltip.pyj.AddArmorRepairersInfo` applies the charged multiplier when a charge exists. No client Python was executed and no game was launched. Partial-paste tooltip rendering remains unverified.

CCP's [No Brakes balancing record](https://www.eveonline.com/fr/news/view/no-brakes-retribution-1.1-balancing) establishes capacitor use, proportional partial-paste bonuses, reload duration and the armor fitted limit; current amounts come from the pinned catalog rather than that historical balance patch. The open-source EOS [fueled armor](https://github.com/pyfa-org/eos/blob/c2cc80fd3b1951ac44be3702d59e5047cc7fa494/eos/eve_obj/effect/repairs/fueled_armor_repair.py) and [fueled shield](https://github.com/pyfa-org/eos/blob/c2cc80fd3b1951ac44be3702d59e5047cc7fa494/eos/eve_obj/effect/repairs/fueled_shield_boosting.py) calculators at revision **c2cc80fd3b1951ac44be3702d59e5047cc7fa494** support fitting interpretation, not an authoritative server lifecycle. No source was copied. This checkpoint changes no Carbon-owned Blue, transport or Destiny simulation rules; earlier engine references remain applicable.

`tools/Export-AncillaryRepairCatalog.py` opens the catalog read-only, rejects input overwrite and exports all **26 published profiles**, fuel, prerequisite skills and relevant hull/effect definitions into the **219-type** `AncillaryRepairCatalog.json` fixture. Regenerate with:

```powershell
$catalog = Join-Path $env:LOCALAPPDATA 'Eden\catalog.sqlite'
python tools/Export-AncillaryRepairCatalog.py --catalog $catalog
```

**Automated validation:** Tool/solution restore and solution build passed with zero warnings/errors (1.53 seconds combined). The **448-case affected selection passed** in **154.51 seconds** for the test command, including all **62 new ancillary cases**. After adding explicit unchanged-armor and reopened paid-amount assertions, the seven affected cases passed again (7.73 seconds; build 2.81 seconds). Both Python suites passed (**8 catalog**, **9 formatting** cases, 0.91 seconds combined). Formatting verification checked **1,068 files**, including the 140-column check (14.13 seconds). Documentation checks verified **527 local links and anchors**. Fixture export reproduced byte-for-byte; input overwrite was rejected and source catalog bytes were unchanged (2.70 seconds). Fixture SHA-256: **EB84BAB31954D47E585D72A0F22B4CD41BE86BBE3A3C1B8FEA8DEBAD471903B4**.

Coverage includes all static profiles and mutation exclusions, proportional paste, exact charge sizes and volumes, empty capacitor payment and skills, real-budget hull bonuses, atomic rejection, one-AAR limits, saved paid deadlines and amount, native prime/effects/quantity, cargo reload, depletion/repeats and manual stop. Twelve warmed ancillary-handler frames assert zero SQL commands, opened connections and fitting recalculations for both families; this is a handler check, not a complete session-frame or checkpoint benchmark. Existing ordinary repairs, ammunition, remote repairs/assistance, fitting constraints/snapshots, resident fits and historical migrations passed in the affected selection.

Development started with exact `AncillaryRepairRuleTests.PartialPasteConsumesRemainingFuelAndScalesOnlyTheBonus`, `AncillaryRepairTests.AllStaticTiersConsumeRealFuelAndCommitTheirPublishedRepairAmount` and `AncillaryRepairTests.NativeDepletionFinishesThePaidCycleThenPermitsARealClientReload` filters. The final affected filter was

```text
FullyQualifiedName~Eden.Protocol.Tests.Repair.|FullyQualifiedName~Eden.Protocol.Tests.Ammunition.|FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteAssistanceTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.FittingSnapshotTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.ResidentFitTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ModuleFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingConstraintTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingCapabilityRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipContentCoverageTests|FullyQualifiedName~Eden.Protocol.Tests.Fixtures.TestWorldSeedTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting.DataModelOwnershipTests|FullyQualifiedName=Eden.Protocol.Tests.Hosting.ServerServicesTests.SharesWorldAndGateButIsolatesPilotSessions|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.TackleTests.RestartAndVersionThirtyFourMigration|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.MicrowarpdriveTests.VersionThirtyMigration|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CloneGradeTests.VersionThirtySixMigration|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipStorageTests.VersionThirtySeven|FullyQualifiedName~Eden.Protocol.Tests.Combat.EnergyTierTests.Version31|FullyQualifiedName~Eden.Protocol.Tests.Combat.MissileCombatTests.VersionThirtyThree|FullyQualifiedName~Eden.Protocol.Tests.Combat.ShipSafetyTests.VersionThirtyFiveMigration
```

Final assertion-only filter:

```text
FullyQualifiedName=Eden.Protocol.Tests.Repair.AncillaryRepairTests.RejectedArmorActivationsLeaveFuelResourcesHealthAndCooldownUnchanged|FullyQualifiedName=Eden.Protocol.Tests.Repair.AncillaryRepairTests.CheckpointReopenRetainsSpentPasteAndExactlyOnePaidArmorCompletion
```

An initial build lacked the Gameplay repair namespace import in the audit; it was corrected. The first broader affected run failed the historical version-28 repair migration and was interrupted. Its downgrade fixture retained the newer remote-assistance triggers while removing their active-module table. Shared historical schema teardown now removes remote assistance before older schema changes; the exact failing method passed after correction. No production migration was changed. The interrupted run is not passing validation. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** On a copied save, observe fueled quantity/reload HUD behavior with auto-reload enabled; compare partial-paste tooltip and actual repair; confirm observer repair graphics finish with a manual stop. Automated protocol checks establish emitted content, not native rendering or gameplay feel.

Ancillary remote repairs, mutadaptive remote repairs, reactive hardeners, assault damage controls and signature suppressors remain in milestone 5. Overheating and paste repair remain in milestone 6. The separate NPC neutralizer repair-suppression evidence blocker remains open in milestone 4.

## Ancillary remote armor and shield repairs, November 7, 2026

Milestone 5's targeted ancillary checkpoint enables all **eight published static profiles** in build **3662168**: four ancillary remote shield boosters (group **1697**, types **41480–41483**) and four ancillary remote armor repairers (**1698**, **41476–41479**). These use high slots and retain the catalog's one-fitted-module limit for each group. They share the existing player remote-repair lifecycle and the preceding local ancillary fuel rules. Mutadaptive repairs, reactive hardeners, assault damage controls and signature suppression remain unfinished, as does overheating.

The production inventory retains **6,079 entries**, **235 admitted hulls**, **801 charges** and **76 combat drones**. Module/rig admissions increase from 3,384 to **3,392**. Exactly **18 entries** change: these eight modules and ten admitted hulls' ancillary consumer checks. Bantam, Inquisitor, Navitas, Burst, Osprey and Augoror now pass their recorded hull checks; Scythe, Exequror, Orca and Porpoise retain other unfinished roles. The same hull IDs remain admitted. These inventory states do not establish live acceptance or production/acquisition coverage.

Effect **6652**, `shipModuleAncillaryRemoteShieldBooster`, heals at cycle start. A loaded activation consumes one matching-size capacitor charge instead of capacitor; empty activation pays its effective capacitor need for the same shield amount. Effect **6651**, `shipModuleAncillaryRemoteArmorRepairer`, always pays capacitor and heals at cycle end. Paste triples a fully fueled nominal armor repair; a partial magazine consumes all remaining paste and proportionally scales only the added bonus. For example, the medium profile's base 145 armor becomes 217.5, 290, 362.5 or 435 with one through four paste. These remote modules declare fuel through **chargeGroup1 (604)**; local ancillary modules use **chargeGroup2 (605)**. Shared typed compatibility accepts the deliberate field at the adapter boundary and preserves meaningful size zero for small shield charges.

The authoritative transaction validates selected ownership, online high-slot membership, prerequisites, a locked live player target, system, targeting/effect range, assistance policy, real fuel ownership/stack/capacity and the paid deadline. Fuel, capacitor, assistance consequences, saved cycle and cooldown commit together; rejection preserves health, fuel and resources. Shield repairs publish only after commit. Armor saves the paid fueled amount, then samples current target distance and remote repair impedance at completion. The extra paste bonus precedes those shared application multipliers. The existing graph applies earned emission skills and source hull modifiers once.

Ancillary group selectors are now operational remote repair consumers in the shared hull graph. Actual-budget **Bantam (582)** and **Inquisitor (590)** fits verify their trained repair amounts and group-based range/falloff bonuses. All eight module profiles, including capital sizes, are also exercised using explicit artificial Ibis budgets; those cases do not establish capital hull admission or real-budget capital fits. Mutadaptive group selectors remain deferred.

The native dispatcher, ship-state prime and HUD use the actual **6651/6652** identities, with existing `effects.RemoteArmourRepair` and `effects.ShieldTransfer` observer graphics. Fuel notifications include the depleted quantity. A fueled chain stops after its final paid interval; the client's existing auto-reload preference may then request the ordinary cargo load, subject to its **60,000 ms** deadline. Loading during a paid cycle/reload rejects. Explicit empty activation supports unfueled repeats and manual stop finishes the current paid interval. Lock loss, offlining, source/target disappearance, docking, warp and disconnect retain the existing remote cancellation rules. Schema remains **104**: spent fuel and cooldown persist, while restart clears connection-owned remote cycles without refund or offline armor repair. This differs from the paid local armor lifecycle recorded above.

Evidence is the pinned catalog fingerprint **45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA**, including effect phase/range/impedance metadata, module descriptions, fuel fields and hull selectors. The previously inspected build-3662168 archive **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368** supplies the shared client-owned auto-reload and magazine behavior; no new client execution or live gameplay occurred. CCP's [Citadel patch notes](https://www.eveonline.com/news/view/patch-notes-for-eve-online-citadel) record corrected remote ancillary paste consumption; actual rates/amounts come from this pinned catalog. EOS's [ancillary remote armor](https://github.com/pyfa-org/eos/blob/c2cc80fd3b1951ac44be3702d59e5047cc7fa494/eos/eve_obj/effect/repairs/ship_module_ancillary_remote_armor_repairer.py) and [ancillary remote shield](https://github.com/pyfa-org/eos/blob/c2cc80fd3b1951ac44be3702d59e5047cc7fa494/eos/eve_obj/effect/repairs/ship_module_ancillary_remote_shield_booster.py) calculators at **c2cc80fd3b1951ac44be3702d59e5047cc7fa494** confirm their remote repair families and generic reload-cycle fitting interpretation. They do not provide an authoritative server lifecycle; no source was copied. The [Carbon Destiny thunks](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp) at **27ee40b38a563d29054b32f64c3ebc87fabaec1f** were reviewed for the engine boundary; this checkpoint changes no codec, transport or movement rules. That engine reference does not supply EVE-specific remote fuel rules.

`tools/Export-AncillaryRemoteRepairCatalog.py` reads the source catalog without opening a saved world and exports all eight modules, normal/Navy fuel, paste, prerequisites and relevant hull/effect records into the **185-type** `AncillaryRemoteRepairCatalog.json` fixture. It rejects input overwrite. Regenerate with:

```powershell
$catalog = Join-Path $env:LOCALAPPDATA 'Eden\catalog.sqlite'
python tools/Export-AncillaryRemoteRepairCatalog.py --catalog $catalog
```

**Automated validation:** Tool/solution restore and solution build passed with zero warnings/errors (2.99 seconds combined). The **650-case affected selection passed**, including all **38 new ancillary remote cases**, in **461.46 seconds** for the test command (feature build 1.11 seconds). The expanded combat/utility hull matrices account for this broader run's longer duration. Both Python suites passed (**8 catalog**, **9 formatting** cases, 0.92 seconds combined); formatting verification passed **1,070 files**, including the 140-column check (15.40 seconds). Documentation checks verified **531 local links and anchors**. Export reproduced byte-for-byte, source catalog bytes remained unchanged and input overwrite was rejected (4.63 seconds). Fixture SHA-256: **77852E5F9CEFE39E22C102A0B5A8C5BB88976DDE40F4756FBD2C5B15B74A6BA5**.

The new cases cover all profiles, zero/partial/full paste, capacitor skills, primary versus secondary fuel fields, magazine capacity and exact sizes, group limits, actual-budget hull bonuses, completion distance/impedance, unchanged-state rejection, restart cancellation and retained payment/deadlines. Native cases assert targeted effect identity, ship-state prime, fuel quantity, observer and recipient updates, paid depletion, cargo reload, empty repeats, manual stop and lock-loss/disconnect cancellation. Twelve warmed ancillary remote-handler frames for each family assert zero SQL commands, opened connections and fitting recalculations; this does not measure complete session frames or checkpoint cost. The final affected filter was

```text
FullyQualifiedName~Eden.Protocol.Tests.Combat.AncillaryRemoteRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteHullRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Repair.AncillaryRepair|FullyQualifiedName~Eden.Protocol.Tests.Ammunition.|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ModuleFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingConstraintTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingCapabilityRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipContentCoverageTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.FittingSnapshotTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.ResidentFitTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SmallHullBonusTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.TechOneHullTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.UtilityHullTests|FullyQualifiedName=Eden.Protocol.Tests.Persistence.SmallHullTests.CohortIncludesEverySmallTechOneEntryAndEveryEffectHasAnExplicitOwner|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CombatHullTests
```

Development started with the exact `AncillaryRemoteRepairTests.EveryStaticProfilePaysRealFuelAndRepairsAtItsOwnPhase` filter (eight cases), followed by exact native depletion/reload filters (two cases). A protocol test initially lacked its ShipEnergy namespace import. The first new-class run passed 30 cases and failed two cancellation assertions that compared capacitor against its pre-lock value after recharge; assertions now compare payment at the same instant. The completion-impedance fixture initially omitted the compact attribute definition required by its foreign key; it now seeds that definition and preserves the real source metadata. A setup string syntax error was also corrected. Exact corrected methods passed. The first broader affected run was interrupted after the shared hull-bonus verifier rejected the newly operational ancillary groups because it lacked probes. It now conditionally loads the ancillary fixture and verifies both groups through real module attributes; the three exact logistics cases passed after correction. These earlier failed or interrupted runs do not establish validation. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** On a copied save, observe targeted ancillary fuel/reload HUD state and the recipient's repair update; confirm observer graphics stop after lock loss or manual stop. Native rendering, input and gameplay feel remain unverified.

## Signature suppression calculation foundation, November 7, 2026

Milestone 5's signature suppression foundation covers all **five published static modules** in group **1154**: Signature Radius Suppressor I (**4409**), Domination (**83643**), Dread Guristas (**83644**), Zohar's Modified (**83660**) and Hakuzosu's Modified (**83661**). `SignatureSuppressionRules` defines immutable profiles, shared dogma modifiers and exact duration/reactivation deadlines. `SignatureSuppressionCatalog` validates their complete four-effect shape, declared default, policy and hull restrictions. This validator is not yet connected to production fitting; all five remain unadmitted. No protocol handler, payment operation, saved schema or runtime behavior changes in this foundation.

Effect **8108**, `signatureRadiusBonusOnline`, applies attribute **3113** to ship signature radius **552** while online. Default active effect **8109**, `targetSpectrumBreakerBonus`, applies **3114** to the same ship attribute, pays capacitor attribute **6** and takes duration from **3115**, rather than the ordinary duration attribute. Both native modifiers are **post-multipliers (operation 4)**. Signature radius declares `stackable=0`; the foundation preserves the shared dogma stacking bucket and does not invent an exemption for either effect. The active modifier joins the online modifier, rather than replacing it. An initial five-profile test incorrectly expected their unpenalized product; it failed and was corrected against the pinned stacking metadata. For example, the basic module on a 420-signature input gives 378 while online and approximately **115.04908824** in the foundation's active graph with the second stacking penalty applied to its weaker online reduction. Native rendering/acceptance is unverified.

The basic profile has online/active factors **0.9/0.3**, **12 seconds** duration and **660 GJ** cost. Faction factors are **0.875/0.25** or **0.875/0.275**, with **14 seconds** duration; officer factors are **0.85/0.2** or **0.85/0.225**, with **16 seconds** duration. Dread Guristas and Hakuzosu use **520 GJ**; the others use 660. All declare **150,000 ms** reactivation delay, one fitted/active module per group and disallowed repeating activation. The prepared schedule adds the duration and then the reactivation delay, rounds fractional ticks upward and rejects negative clocks or overflow. Runtime cancellation and restart handling remain operational work.

Signature Masking (**4411**) selects group 1154 and increases attribute 3115 by **5% per level**. Calculation tests use its actual selector and source modifier with levels 0, 1, 3 and 5; the basic duration reaches 15 seconds at level 5 without changing cost, cooldown or multipliers. This does not yet add the skill's consumer to production fitting. The three exact restriction alternatives are Battleship (**27**), Black Ops (**898**) and Marauder (**900**). The common typed restriction reader accepts those alternatives and rejects cruiser/corvette inputs. Additional or missing restriction slots, altered fitted/active/repeat policies, missing defaults, malformed profiles and changed effect operators fail validation.

Evidence is build **3662168**, catalog fingerprint **45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA**, including all module, attribute, effect and prerequisite records. CCP's [March 2021 rebalance notes](https://www.eveonline.com/news/view/patch-notes-version-19-02) establish the module's passive/active roles, duration skill, costs, delay and allowed hull classes. Its [Equinox expansion notes](https://www.eveonline.com/news/view/equinox-expansion-notes) identify the four faction/officer additions. Current values and stacking flags come from the pinned catalog. No source was copied. Shared dogma behavior and preceding engine references remain unchanged; this checkpoint changes no Carbon-owned Blue, transport or Destiny rules and conducts no client execution.

`tools/Export-SignatureSuppressionCatalog.py` exports all five modules, Signature Masking, representative hull/MWD inputs and prerequisite closure into the **25-type** `SignatureSuppressionCatalog.json` fixture. It reads only the catalog and rejects an output path matching its input. Regenerate with:

```powershell
$catalog = Join-Path $env:LOCALAPPDATA 'Eden\catalog.sqlite'
python tools/Export-SignatureSuppressionCatalog.py --catalog $catalog
```

**Automated validation:** Tool/solution restore and solution build passed with zero warnings/errors (4.40 seconds combined). The **70-case affected selection passed**, including all **33 new calculation/catalog cases**, in **5.56 seconds** for the test command (feature build 1.09 seconds). Both Python suites passed (**8 catalog**, **9 formatting** cases, 0.92 seconds combined). Formatting verification checked **1,073 files**, including the 140-column check (15.19 seconds); documentation checks verified **482 local links and anchors**. Fixture export reproduced byte-for-byte, input overwrite was rejected and source catalog bytes remained unchanged (4.10 seconds). Fixture SHA-256: **4CE0F65CFF798822485BD0AED9EAB09312D3BC50B927C443A814048C52271DEE**. The production coverage export reproduced the existing **6,079-entry** inventory byte-for-byte, retaining 235 admitted hulls, 3,392 modules/rigs, 801 charges and 76 combat drones. No full .NET suite was requested or run.

Development began with the exact `SignatureSuppressionTests.EveryStaticProfilePreservesItsTwoNativeMultipliersAndRemainsUnadmitted` filter. Its initial five failures exposed the incorrect unpenalized-product test expectation, as recorded above; the corrected profile cases and final affected selection passed. Final filter:

```text
FullyQualifiedName~Eden.Protocol.Tests.Defenses.SignatureSuppressionTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.DogmaGraphTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingCapabilityRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingConstraintTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogFittingReadTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipContentCoverageTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting.DataModelOwnershipTests
```

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None for this calculation foundation; the modules are not enabled.

Remaining operational work must connect real-budget fitting and skill admission, atomic capacitor payment and saved cooldown, coherent online/active graph invalidation, exact expiry under the existing world owner, zero-SQL warmed observer reads, cancellation/restart handling, signature consumers and native HUD/prime/graphics/next-activation notifications. That work must pass focused persistence/protocol and deadline tests before the five profiles are admitted. Mutadaptive repairs, reactive hardeners and assault damage controls remain open alongside this signature suppression lifecycle.

## Signature suppression operation and timed activation expiry, November 7, 2026

Milestone 5's signature suppression operation enables all **five published static profiles** from the preceding calculation foundation. The existing **235-hull** admission set is unchanged. Eligible admitted battleships can fit one suppressor in a medium slot; the catalog's Battleship, Marauder and Black Ops alternatives remain enforced without enabling the later T2 cohorts. All five profiles are tested on assembled/boarded **Raven (638)** hulls with their actual budgets and trained prerequisites. No artificial fitting or resource capacities are added. Signature Masking **4411** now reaches the production module graph once, increasing duration through attribute **3115** while leaving cost and reactivation delay unchanged.

Online suppression uses effect **8108** and the native **3113** multiplier. Paid activation uses default effect **8109**, `targetSpectrumBreakerBonus`, adding the **3114** multiplier to the shared dogma stacking bucket. The preceding foundation's pinned stacking interpretation is retained. On the current catalog Raven, base signature 410 becomes 369 online with the basic module and approximately **112.30982424** during its paid burst. Targeting signature reads, lock-time calculations and turret application inputs consume the same committed graph; expiry restores the online reduction without leaving an active penalty behind. Ordinary MWD modifiers continue to use their existing operator bucket.

The World operation validates live selected ownership, singleton/online medium-slot membership, current catalog support, allowed hull, prerequisites, capacitor, health and the paid deadline. It also rejects an already active suppressor in an inconsistent saved fit. Capacitor, activation marker and cooldown commit together, and repeated activation cannot pay twice. The native route accepts only self activation outside warp, normalizes repeat requests to a single cycle and finishes the paid interval after manual deactivation. Offlining, docking, ship change, warp, disconnect and service disposal release the active bonus; payment and its saved cooldown are retained. Restart clears connection-owned markers without replay, preserving remaining reactivation time.

Schema **105** adds `ExpiresAt` to `WorldActiveModule`, with an index over positive deadlines. Its default **zero** preserves ordinary repeating-module markers. The paid cooldown remains in the existing module-cooldown row. The migration checks actual column presence, so historical fixture replays and repeated initialization remain safe; version-104 coverage preserves inventory, marker default and paid cooldown without a grant or refund. Checkpoint/reopen tests retain spent capacitor and the exact saved ready time while clearing the active bonus at restart.

`LiveTimedModules` checks the earliest positive deadline under the existing world owner before coherent reads, including repeated reads within one owner lease. It removes only expired timed markers, causing ordinary fitting revision invalidation before observer or combat snapshots are published. The unchanged/absent deadline cache depends on activation rows and schema, so warmed frames do not scan SQL. Row hooks remain enabled when optional combat/read views are disabled; those switches do not disable lifecycle correctness. Rollback never publishes an uncommitted marker/deadline, and rewinding the clock after expiry does not revive a removed bonus. The SQL fallback's signature-read transaction also commits expiry.

The activation-membership view depends on `WorldActiveModule` and actual item membership, excluding quantity-only updates. The existing tackle sweep now checks only warp-core activation markers, so an active suppressor does not create unrelated tackle reads. A regression updates cargo quantity and asserts zero subsequent SQL, connections or fit recalculations for suppression/tackle/fit views. These changes preserve ordinary indefinite markers and their existing lifecycle.

Native ship-state primes and `OnGodmaShipEffect` use actual effect **8109**, its paid start, effective duration and zero repeats. Module attributes report capacitor, signature radius and `nextActivationTime`; the saved deadline gates the next activation exactly. Observer graphics use existing `effects.Invulnerability` with the module and source ship identities. Shared contacts expire that graphic independently of a late source connection, and a later full snapshot cannot replay the expired graphic. Protocol tests verify manual stop, expiry, cooldown rejection just before the deadline, exact readiness, owner/observer content and cancellation. Native rendering/input remain unverified.

The production inventory retains **6,079 entries**, **235 admitted hulls**, **801 charges** and **76 drones**. Module/rig admissions increase from 3,392 to **3,397**, changing exactly these five profiles from planned to complete under their recorded checks. They declare no overload effect in the pinned catalog; this does not implement the separate overheating milestone or enable other advanced-defense families.

Source evidence remains the build-3662168 catalog fingerprint **45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA**, the complete five-profile fixture and the first-party records linked in the calculation foundation. Existing native effect/attribute shapes and preceding Carbon engine references are preserved; no Blue codec, transport or movement arithmetic changes occur. No source was copied and no game or client Python was executed. The unchanged **25-type** fixture remains reproducible through `tools/Export-SignatureSuppressionCatalog.py`.

**Automated validation:** Tool/solution restore and solution build passed with zero warnings/errors (1.61 seconds combined). The **314-case affected selection passed** in **70.49 seconds** for the test command (feature build 1.10 seconds), including **30 new operational/persistence/native cases** and the 33 calculation/catalog cases. Coverage includes exact tick expiry and reactivation, all five actual-budget profiles, atomic rejection, one-active limits, old-schema migration, checkpoint/reopen, rollback, clock rewind, preserved indefinite markers, SQL fallback, disabled optional views, quantity-only invalidation, native prime/HUD/observer graphics and signature consumers. Both Python suites passed (**8 catalog**, **9 formatting** cases, 0.71 seconds combined). Formatting verification checked **1,082 files**, including the 140-column check (14.14 seconds); documentation checks verified **538 local links and anchors**. Production/fixture exports, unchanged source bytes, exact five-entry coverage changes and input-overwrite rejection passed in **12.02 seconds**. Fixture SHA-256 remains **4CE0F65CFF798822485BD0AED9EAB09312D3BC50B927C443A814048C52271DEE**. No full .NET suite was requested or run.

The deterministic complete-frame check uses the same two pilots, 50-ms cadence, 40 warm-up frames and 40 measured paired owner/observer session ticks in both states, including ordinary monitoring and output serialization. Final observations:

| Sample | Total elapsed | SQL commands | Opened connections | Fit rebuilds |
| --- | --- | --- | --- | --- |
| 40 paired frames, online reduction only | 6.03 ms | 0 | 0 | 0 |
| 40 paired frames, paid suppression active | 5.31 ms | 0 | 0 | 0 |

These are local timing observations, not a claimed speedup or native/socket latency measurement. A separate checkpoint took **11.92 ms** including capture **0.29 ms**, projection **0.19 ms** and file write **9.83 ms** for **1,380,352 bytes**; checkpoint work is excluded from frame timing.

Development began with the exact `SignatureSuppressionOperationTests.AllProfilesFitRealBudgetsPayOnceAndExpireBeforeObserverReads` filter, followed by exact native, migration, rollback, optional-view and frame-budget filters. The final affected filter was

```text
FullyQualifiedName~Eden.Protocol.Tests.Defenses.|FullyQualifiedName~Eden.Protocol.Tests.Repair.HardenerTests|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.TackleTests|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.MicrowarpdriveTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.LiveWorldTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.DetachedCheckpointTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ModuleFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingConstraintTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingCapabilityRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogFittingReadTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.DogmaGraphTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipContentCoverageTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.FittingSnapshotTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.ResidentFitTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.PlayerFrameWorkTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcCombatTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteAssistanceTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting.DataModelOwnershipTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting.ConnectionOwnershipTests|FullyQualifiedName=Eden.Protocol.Tests.Hosting.ServerServicesTests.SharesWorldAndGateButIsolatesPilotSessions
```

Development corrections: the first all-profile test truncated floating-point duration to milliseconds and sampled early for three profiles; it now exercises the saved deadline at one tick before and exactly at expiry. Warm-counter assertions initially included a fixture ship-ID query and a cold post-expiry membership lookup; those inputs/views are now warmed before measurement. An offlining fixture used the dock-only fitting operation in space; direct fixture mutation now exercises external membership loss. Two test builds used an incorrect result namespace and a nonexistent slot enum member; both were corrected. The SQL fallback expiry commit and disabled-optional-view row hooks were inspected and covered explicitly. Earlier failed checks are not passing validation.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** On a copied save, observe signature/HUD changes and module cooldown across a burst; confirm observer graphics end after expiry and cancellation. Automated checks establish emitted content and authoritative state, not native rendering or gameplay feel.

Mutadaptive repairs, reactive hardeners and assault damage controls remain open in milestone 5. The independent NPC neutralizer repair-suppression evidence blocker remains open in milestone 4, and the full 23-stage completion program remains active.

## T1 and T2 ship rigs, November 6, 2026

Ship fitting now admits all **642 published Tech I/II ship rigs** in the pinned build **3662168**, across 14 groups and small, medium, large and capital sizes. Admission requires the rig-slot effect, complete fitted-effect metadata, a valid size/calibration cost and an ordinary T1/T2 profile. Structure rigs, unpublished types and other technology tiers are excluded. Some stock T1 records omit `metaGroupID`; their explicit `techLevel` still identifies them. The reproducible [rig exporter](../../tools/Export-RigCatalog.py) reads only the catalog and supplies the embedded test fixture, including prerequisite skills, attribute definitions and effect records.

Fitting uses the existing bound ship inventory `Add`/`MultiAdd` routes with automatic allocation or rig flags **92–94**. It requires the selected pilot's docked active ship, owned equipment from its cargo/current hangar, an available hull rig slot, matching `rigSize`, sufficient `upgradeCapacity` calibration, and any catalog hull/group/type allowances. Corvettes have no rig allowance. Fitting one unit from a stack creates an assembled singleton; a failed batch rolls back every unit, slot and calibration change. Rig slots consume neither ordinary rack slots nor turret/launcher hardpoints. `upgradeLoad` reports the sum of installed calibration costs; `upgradeSlotsLeft` reports remaining slots. Rigs cannot be switched online/offline or moved between fitted slots to recover their item.

All rig effects apply while fitted, independently of online state. The existing typed attribute graph evaluates bonuses, drawbacks, native stacking flags and stacking penalties alongside other fittings. It handles hull attributes, group/required-skill equipment modifiers, missile character/warhead modifiers, and drone owner modifiers. Armor rigs in this build increase **inertia**, through attribute 70, rather than directly reducing maximum speed. Shield rigs can increase signature; weapon rigs can increase turret power or launcher CPU; drone rigs can reduce CPU output. The exact catalog determines each individual profile. Jury Rigging has no drawback reduction; the nine specialist rigging skills apply their catalog group reductions through `rigDrawbackBonus` and `drawback`, normally reducing a 10% drawback to 5% at level V. They also appear in native brain replies. The rig types have no fitting skill prerequisites in this catalog; installing a rig does not require inventing a legacy skill gate.

Drone rigs feed the existing light/medium combat-drone profiles and actual command/control ranges. Their speed, optimal range and durability bonuses reach simulation as well as item readouts; pilot drone skills remain applied once by the existing drone rules. Cached owner profiles use the same fitting revision invalidation as other equipment. Bonuses targeting unavailable equipment or systems remain attribute modifiers: fitting a salvage, scanning, remote-repair, command or utility-drone rig does not introduce those separate gameplay systems. The currently supported hull and drone families retain their existing limits. This milestone adds no rig manufacturing recipes or economic supply changes.

Inert inspection of stock `eve/client/script/ui/shared/fitting/fittingSlotController.pyj`, `Unfit`, confirms the client displays **RigUnFittingInfo** and then calls its bound ship inventory's **`DestroyFitting(itemID)`**. The selected-pilot handler validates ownership, active hull, docked state and the installed rig flag. It atomically deletes the rig, updates calibration/resources and sends the existing junk-location `OnItemChange` plus ship/module attribute notifications. Ordinary cargo/hangar move requests also destroy installed rigs, closing a recovery bypass. Resource reconciliation preserves health/capacitor semantics and offlines equipment when needed; removal of cargo expansion is rejected atomically if the remaining cargo cannot fit. Fitted rigs are always destroyed during ship-loss settlement, whereas unfitted cargo rigs retain ordinary loot rolls. Persistence uses existing item/skill rows; **world version 95** adds rig-slot fitting-revision triggers so committed changes invalidate resident ship and owner-profile caches. Repackaging continues to require fittings to be removed first; destructive repackage retries and special rig-preserving hull exceptions are outside the supported hull scope.

Sources: exact-build type, dogma, effect and skill catalog records; inert code-object inspection of the unchanged client archive, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Consulted [Carbon Blue Marshal.cpp, revision af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp); existing dictionaries, primitive values and inventory/attribute notifications require no codec or Destiny format changes. Gameplay rig behavior comes from the pinned catalog/client rather than Carbon's lower-level transport code.

**Automated validation:** the exact typed method `RigRulesTests.SizeAndCalibrationMustFitExactly` first passed **13 cases** through `tools/Test-Feature.ps1`. The broader affected filter below passed **706 tests** in **207.12 s**, with tool/solution restore, a zero-warning solution build, both Python policy suites (**3 + 9 cases**) and formatting verification passing in **225.88 s** overall. That build preceded the concurrent main-branch biomass migration (version 94). After integrating `2d5bbd6` and assigning rigs version 95, the final affected filter passed **84 tests** in **17.90 s**; all restore/build/policy/format gates passed again in **33.88 s**. The final filter covers the 32 rig cases, version-94 upgrade/reopen, general migrations/initialization, character deletion, inventory ownership and resident fitting caches. No full .NET suite or live client acceptance was run.

<details>
<summary>Broader affected filter (706 cases)</summary>

```powershell
$rigClasses = @(
    'Persistence.ShipRigTests', 'Persistence.RigRulesTests', 'Persistence.DogmaGraphTests',
    'Persistence.PilotFittingTests', 'Persistence.ModuleFittingTests', 'Persistence.PassiveFittingTests',
    'Persistence.EquipmentBonusTests', 'Persistence.CatalogFittingReadTests', 'Persistence.PilotInventoryTests',
    'Persistence.InventoryOwnershipTests', 'Persistence.InventoryPersistenceTests', 'Persistence.ShipInventoryRulesTests',
    'Persistence.ShipStorageTests', 'Persistence.WorldMigrationTests', 'Persistence.WorldInitializationTests',
    'Docking.TypedInventoryTests', 'Fittings.SavedFittingsTests', 'Combat.MissileFittingTests',
    'Combat.PilotMissileTests', 'Combat.CombatDroneTests', 'Combat.DroneRecoveryTests',
    'Combat.DroneSynchronizationTests', 'Combat.ResidentFitTests', 'Combat.ResidentFitFleetTests',
    'Combat.InsuranceLossTests', 'Propulsion.PropulsionTests'
)
$rigFilter = ($rigClasses | ForEach-Object { 'FullyQualifiedName~Eden.Protocol.Tests.' + $_ }) -join '|'
dotnet test --no-build --artifacts-path artifacts/feature-tests --filter $rigFilter
```

</details>

<details>
<summary>Final integration filter (84 cases)</summary>

```powershell
$rigClasses = @(
    'Persistence.RigRulesTests', 'Persistence.ShipRigTests', 'Persistence.WorldMigrationTests',
    'Persistence.WorldInitializationTests', 'Persistence.CharacterDeletionTests', 'Persistence.InventoryOwnershipTests',
    'Combat.ResidentFitTests'
)
$rigFilter = ($rigClasses | ForEach-Object { 'FullyQualifiedName~Eden.Protocol.Tests.' + $_ }) -join '|'
dotnet test --no-build --artifacts-path artifacts/feature-tests --filter $rigFilter
```

</details>

**Live acceptance:** Not performed; agent client testing is disabled. Native rendering, confirmation input and fitting-panel presentation remain unverified.

**Optional maintainer checks:** fit one matching-size T1/T2 pair and inspect calibration/bonuses; remove a rig through its confirmation and verify it disappears; reconnect with a fitted rig and inspect its retained effects.

## Multifit item-creation capability, November 9, 2026

The maintainer reported **Invalid Packet Destination: Unsupported local call publicQaToolsServer.CanGiveItemForMultifit**. Build **3662168** `PublicQaToolsClient.CanGiveItemForMultifit` forwards a zero-argument call and returns its Boolean reply directly. `MultiFitWnd.AddButtons` and `SetInventoryStatus` use that capability only to construct and update the public-QA **Create Missing** button. Its `GiveAllPlayer` callback builds `/giveitem` commands through `publicQaToolsServer.SlashCmd`. Ordinary fitting controls do not depend on a positive capability reply.

See [Native MultiFit Create Missing](#native-multifit-create-missing) for the subsequent behavior.

Eden now owns this exact service/method in a selected-pilot handler and returns native Python **False**. The public-QA item-spawning path is unavailable for ordinary and developer accounts alike. Additional positional or keyword arguments fail explicitly; unrelated QA methods remain unsupported. The query changes no inventory, wallet or saved fitting and emits no notifications. This fixes capability discovery; it does not add batch fitting or public-QA commands.

Gameplay reference: [EVE University fitting management](https://wiki.eveuniversity.org/NeoCom#Fitting_Management), which describes multifit as fitting multiple ships. Protocol evidence comes from inert inspection of the hash-verified original script archive, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Both relevant modules match the currently staged skill-overlay client byte-for-byte. Consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), specifically native Boolean read/write forms. The existing Blue codec is unchanged.

**Automated validation.** Tool/solution restore and the solution build passed with zero warnings/errors. The combined filter `FullyQualifiedName~Eden.Protocol.Tests.Fittings|FullyQualifiedName~Eden.Protocol.Tests.Information|FullyQualifiedName~Eden.Protocol.Tests.Exploration.CombatAnomalyTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.StationUndockTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **234 cases**, zero failed/skipped, in **69 seconds** (**72.85 seconds** test-command wall time). Both Python policy suites passed (**8 catalog + 9 formatting cases**), as did formatting verification (**1394 files**), line-width checks and `git diff --check`. The required sequence took **101.77 seconds**. Edited-document encoding/whitespace and **502 local documentation links/anchors** passed; unrelated linked pages were read tolerantly for pre-existing non-UTF-8 punctuation when resolving their headings. No full .NET suite or client acceptance was requested or run. The exact development filter `FullyQualifiedName=Eden.Protocol.Tests.Fittings.MultifitCapabilityTests.NativeCapabilityCheckReturnsFalseWithoutChangingAssetsOrNotifying` passed four cases, covering docked/in-space players and developers, selection gating, repeated queries, Blue Boolean round trips, malformed arguments, unsupported neighboring methods, unchanged funded assets and empty notification queues.

**Live acceptance.** Not performed; agent client testing is disabled. The screenshot records the original failure, not acceptance of the correction.

**Optional maintainer checks.** After updating/restarting the server, reopen Multifit and confirm it opens without the unsupported-call dialog and without a Create Missing button.

## Native MultiFit Create Missing

Build 3662168 `MultiFitWnd.GiveAllPlayer` sends `/giveitem <typeID>|<quantity>[,<typeID>|<quantity>]` through
`publicQaToolsServer.SlashCmd`. `CanGiveItemForMultifit` enables the button for selected, docked World Modifiers. The batch
handler repeats the role and docking checks, confirms the active hull in the resident owner, and delivers the full request
to the pilot's current hangar. A malformed, duplicate or invalid type rejects the batch before any item notifications.

The route accepts the pinned MultiFit payload. Other public-QA aliases require their own authority and gameplay handlers.
EVE.js 261108.1 `publicQaToolsServerService.js` confirms the authenticated staff boundary, while the pinned
`GiveAllPlayer` bytecode supplies the batch grammar.

**Automated validation:** The exact MultiFit Create Missing test passed in 9.18 s. It exercised player rejection, the batch
rollback on an unknown second type, successful batch delivery and checkpoint storage. The 112-case affected fitting,
item creation, developer command and Move Me selection passed in 52.44 s. The solution build and format checks passed.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Open MultiFit while docked as a World Modifier and use Create Missing on one hull and module.

## Personal saved fitting plans (November 6, 2026)

The user reported **Invalid Packet Destination: Unsupported local call charFittingMgr.SaveFitting** while saving a Brutix Navy Issue fitting. Eden previously returned an empty dictionary for personal fitting reads and had no save implementation. This milestone adds personal plan storage without fitting equipment, buying items or changing the active ship.

Inert inspection of pinned build **3662168** `eve/client/script/environment/fittingSvc.pyj` confirms `SaveFitting(ownerID, fitting)` returns a positive fitting ID; `UpdateFitting(ownerID, fitting, fittingID=...)` overwrites an existing ID; `GetFittings(ownerID)` returns a dictionary keyed by fitting ID. `DeleteFitting(ownerID, fittingID)` and `UpdateNameAndDescription(fittingID, ownerID, name, description)` return None. Each fitting is `utillib.KeyVal` with `name`, `description`, `shipTypeID`, `fitData` and `ownerID`; saved replies additionally include `fittingID` and FILETIME `savedDate`. `fitData` remains an ordered Python list of **(typeID, flag, quantity)** tuples. Names/descriptions retain Unicode and quantities retain integer wire forms.

Native `PersistFitting` updates the local cache itself only for an overwrite. A newly saved fit needs **OnFittingAdded(ownerID, fittingID)** after the successful reply: the native handler invalidates the primed fitting dictionary when that ID is absent, allowing the next draw to fetch the new entry. Eden queues this notification only after a committed create. Rename, overwrite and delete retain the client's existing reply-driven cache updates.

The handler derives the owner from the selected pilot and checks the explicit owner argument and any payload owner field against it. Fitting IDs are owner-scoped for updates, renames and deletion. Saving is allowed both docked and in space; a template does not require owning its listed equipment or meeting fitting/skill/capacity requirements. The catalog must contain a ship or structure hull and every listed item type. Gameplay checks the pinned **50-character name**, **500-character description**, **500 personal fitting** limit, nonempty data, positive quantities, reserved `@@` marker and allowed fitting/cargo/drone/fighter flags. The flag set follows `inventorycommon.const.fittingFlags` and `IsShipFittingFlag`, including three rig, four subsystem and eight service positions, plus hidden modifiers. Eden additionally bounds a template to **1024 entries**. Corporation/alliance storage and bulk import are deferred; their support is not implied by saving a personal plan.

World schema **84** adds `WorldSavedFitting`, with an autoincrement ID, pilot foreign key, owner index, hull, name, description, typed-item JSON and save timestamp. Creates enforce the per-pilot quota inside the same transaction as the insert; overwrites preserve IDs and remain available at the quota. Related fields commit together. Reopening retains plans and deletions. Schema version **83** is reserved for concurrent NPC mining work; that work will create its tables idempotently even for saves already upgraded to version 84 by fittings. No runtime database or client files were edited.

Sources: unchanged staged `code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, `fittingSvc` save/prime/verify/cache methods and `appConst` limits. Consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp) for native dictionaries, lists, tuples and object state. Existing explicit Blue adapters suffice; the codec and transport remain unchanged. Client bytecode was inspected as data, never executed.

**Automated validation:** Tool/solution restore and build passed with zero warnings/errors. Final filter `FullyQualifiedName~SavedFittingsTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~PilotFittingTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~Eden.Protocol.Tests.Market.MarketTests`, run with `dotnet test --no-build` after rebasing onto purchasing fix **1fe56c0**, passed **110 tests** with zero failed/skipped in **21 seconds**. Both Python policy suites (**3 catalog**, **9 formatting**), formatting verification (**763 files**), documentation link/anchor/whitespace checks and `git diff --check` passed. Required restore/build/test/policy/format checks took **43.31 seconds** combined. Coverage includes native request/reply/notification order, preselection rejection, Brutix Navy Issue and in-space saves, Unicode, list/tuple distinctions, overwrite/rename/delete, unknown/foreign owners and IDs, malformed entries, native fitting-location boundaries, quota/reclaimed capacity, forced update rollback, unchanged ships/items/funded wallets, version-82/83 upgrades and restart persistence. The earlier affected filter without market tests passed **77 tests in 16 seconds**; the pre-rebase final check passed the same 77 cases in **15 seconds**, with all required checks passing in **37.02 seconds**. A later funded-wallet refinement passed those 77 cases in **20 seconds** before the purchasing rebase; the run named `integrated.trx` predates that rebase and is not evidence for the combined tree. The first development run exposed an assertion assuming empty dictionaries decode with numeric keys; the fixture now accepts the existing empty-dictionary representation. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled. The screenshot is evidence of the original unsupported call; post-change native UI behavior remains unverified.

**Optional maintainer checks:** After updating/rebuilding/restarting the server, save the Brutix Navy Issue as a personal fitting, reopen the fitting browser and reconnect to confirm it remains available. Overwrite the same plan, rename it and delete the test entry.

## Grouped turrets on the target bracket

In build 3662168, `targetInBar.ProcessShipEffect` adds an icon keyed by the effect's module ID when the
notification names that target. On bracket creation, `godma.GetActiveModulesOnTargetID` also selects by
the target recorded on each active module. Inert inspection used the pinned `code.ccp` archive
SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`.

Eden previously sent the target on every member's active effect. The turret bank now assigns the target to
the master in its start and stop notifications and in the active effect shown by ship primes. Every member
still has a cycle state and its own Destiny firing effect. The reference EVE.js
`space/runtime/scene/modules.js` publishes individual firing graphics for grouped turrets.

**Automated validation**

The two-gun regression on `cba9c4e6` produced two notifications carrying the same target. The fixed test
activates through a non-master gun and checks for one targeted start and stop, a targetless active effect
on the other gun, and two firing graphics. The exact test passed in 12.17 seconds including runner startup.
The combined class filter for `WeaponBankTests`, `PilotCombatTests`, `PilotTurretTests`,
`RemainingModuleHeatTests`, and `NaniteRepairProtocolTests` passed 90 cases in 75.50 seconds. All 17 Python
policy cases and the repository formatting check passed.

After rebasing onto `ce56936d`, the solution built in 59.67 seconds with zero warnings or errors and the
`WeaponBankTests` and `FlightBoundaryTests` filter passed all 37 cases in 91.20 seconds.

**Live acceptance**

Not performed; agent client testing is disabled.

## Persistent weapon grouping

Build 3662168's dogma location calls now support `LinkWeapons(ship, master, source)`, `MergeModuleGroups`, `PeelAndLink`, `UnlinkModule(ship, master)`, `DestroyWeaponBank`, `LinkAllWeapons` and `UnlinkAllModules`. Link/merge/peel/group-all return the complete master-to-slave-list map. Unlink returns the detached slave ID. Destroy and ungroup-all return None. The client updates its bank cache from these replies. The third member of the four-member ship-state tuple carries the same map for login and boarding. Fitting changes notify `OnWeaponBanksChanged(ship, banks)`.

Gameplay owns typed grouping rules. Supported online high-slot weapons group by exact module type. Merge combines banks, peel moves one slave, unlink detaches one slave and destroy dissolves a bank. Group-all builds one bank per module type in slot order. Ownership, active ship, supported/online modules, active effects and paid cycle/reload deadlines are checked before changes. World schema **70** adds `WorldWeaponLink`, with cascading ship/module references. Existing worlds start with empty banks. Unfitting, offlining and automatic resource shutdown prune invalid membership within the fitting transaction. Destruction cascades through existing inventory cleanup.

A turret bank has one repeating controller and one damage settlement per volley. Each member pays ammunition, independent crystal wear, capacitor and cooldown, with independent accuracy draws. All members prepare in one transaction before combined damage is applied, including fatal volleys. An invalid member rolls back the entire payment and damage. The owner receives each magazine and module effect, all turret space effects and one banked combat message per volley. The bank waits for its slowest cycle and stops as a unit. Missile banks keep one native projectile per launcher, with one atomic launch transaction and one repeating bank controller. Existing projectile impact handling settles each warhead. Reload/unload expands scalar or list bank requests to distinct members. A partial ammunition stack is shared across the bank's remaining magazines. A grouped load that leaves a member without the requested ammunition rolls back.

References are inert inspection of pinned `code.ccp` SHA-256 `9EC838341FCDAAC99080BC849FAB47DBFABBA9EBF97A1AA0F2CBAE474265C6D3`, particularly `clientDogmaLocation.LinkWeapons`, `UngroupModule`, `LinkAllWeapons`, `UnlinkAllWeapons`, `DestroyWeaponBank`, `_MakeShipActive` and `baseDogmaLocation.SetWeaponBanks`. Carbon's public repository inventory was checked for the relevant ownership boundary. Container representations reuse the existing Blue adapters, checked against locally saved [Carbon Marshal.cpp revision fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), including distinct tuple/list readers. Native presentation remains unverified.

**Automated validation.** Integrated resident-fit milestone `c7cbd1a` while retaining revision checks, staged cache publication and the bounded catalog connection around each bank transaction. The final tool/solution restore and build passed with zero warnings/errors. Filter `FullyQualifiedName~WeaponBankTests|FullyQualifiedName~AmmunitionTests|FullyQualifiedName~PilotCombatTests|FullyQualifiedName~MissileCombatTests|FullyQualifiedName~HybridTierTests|FullyQualifiedName~EnergyTierTests|FullyQualifiedName~ProjectileTierTests|FullyQualifiedName~FittingTests|FullyQualifiedName~InventoryTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~ShipLossTests|FullyQualifiedName~FleetTests|FullyQualifiedName~EquipmentBonusTests|FullyQualifiedName~ResidentFitTests|FullyQualifiedName~ResidentFitFleetTests|FullyQualifiedName~NpcCombatTests` passed **328 cases in 98 seconds**, with two workers. Coverage includes version-68/version-69 upgrades, short ammunition stacks, rejected bank payments, fatal volleys, native group replies, firing/repeat/stop notifications, ship primes, energy/projectile charge rules and missile banks. A dedicated integration case requires zero fitting rebuilds on warm grouped volleys and refreshes after a grouped ammunition-type change. Both Python policy suites passed (3 catalog setup and 9 formatting cases), and formatting/diff checks passed. The full .NET suite was not requested or run.

An expanded development run was stopped after mining fixture failures at `MiningTests.Fixture.Client` line 182, before weapon code executed. The representative `MiningTests.NativeActivationWaitsForCyclePaysCapacitorAndRetriesDoNotDuplicateYield` case failed identically on isolated unchanged parent `9b40a03`. This baseline mining limitation remains outside the passing filters. A later focused run exposed redundant bank notifications on ungrouped fitting changes; notifications now compare membership before/after, with coverage for both existing notification order and clearing a pruned bank. An initial grouped-cache test counted an incidental fixture pilot lookup; the corrected measurement scopes the actual volley.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Restart onto the updated server and check the grouped icon/count on the restored Brutix Navy Issue. Fire, stop, reload and split the bank. Reconnect and confirm the saved group returns.

## Shield boosters and physical skillbooks, November 2, 2026

Checked the same build **3662168** and pinned `code.ccp` SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**. The catalog's default effect for shield-booster group **40** is **4 / shieldBoosting**, with **effects.ShieldBoosting**, capacitor attribute **6**, duration attribute **73**, and `isWarpSafe=1`. Small Shield Booster I **399** uses a medium slot (effect 13), 25 CPU, 2 power grid, 20 capacitor and 26 shield HP per 2,000 ms, requiring Shield Operation **3416** level I. Civilian Shield Booster **10039** belongs to the same supported family but is not a starter market offer. Shield Compensation **21059**, effects **1499/1500**, multiplies capacitor need by its trained level and attribute **851** (-2 percent per level). Overheating and ancillary charge behavior are not implemented.

The native module button reaches the existing `dogmaIM.Activate(itemID, 'shieldBoosting', targetID, repeat)` call, with no target for this self effect. One activation owner dispatches mining, weapons and shield boosters to their scoped controllers. Fitting allocates medium flags **19–26** separately from high flags **27–34**, preserves turret hardpoints, and accounts for CPU/grid across both racks. Godma item and ship primes include medium-slot attributes, online state and active effect 4.

Each boost is one world transaction: validate the owned online assembled medium-slot module on the active ship in space, check skills and durable cooldown, recharge/read shared capacitor and shields, spend capacitor, clamp the shield increase to capacity and save the next deadline. Armor, structure, cargo and wallet stay unchanged. Eden applies the boost immediately at cycle start; a manual stop finishes that paid cycle. A full shield still consumes capacitor. The session permits this warp-safe effect during warp, stops it on docking, transitions or hull loss, and advances at most one overdue cycle rather than simulating missed boosts. NPC damage and shield boosts serialize through the same SQLite world. The C# cooldown entity is now `ModuleCooldown`, retaining the existing `WorldWeaponCooldown` table and all saved rows; schema remains **24**.

`OnGodmaShipEffect` carries effect 4 and the paid cycle's start/duration/repeats. `OnModuleAttributeChanges` updates capacitor and shield charge, and `OnDamageStateChange` updates the health ring after healing. `OnSpecialFX` uses the native shield effect with the ship as source/target and the fitted module identity. Shared contacts publish the active effect and positive shield changes to observers. These use existing Blue/Destiny shapes; the previously recorded Carbon revisions remain applicable and no codec change is required.

The legacy Eden Pilot lacks Shield Operation, so the starter policy now offers its physical book for **5,000 ISK** and Small Shield Booster I for **1,000 ISK**, each with finite initial stock of 100. These are explicit Eden starter prices, not the catalog's base price or a live market feed. Existing station orders retain their stock and history; only missing offers are added. No pilot receives a skill, book, module or ISK on migration.

Pinned `SkillsSvc.InjectSkillIntoBrain` collects physical item IDs and calls `godma.GetDogmaLM().InjectSkillIntoBrain(skillIDList)`. It checks published types, then raises its own skill-injected notification after a successful response. Eden's selected-pilot skill handler owns that dogma call and returns None. Book consumption and adding `WorldPilotSkill` at **zero SP** are atomic. A stack loses exactly one book; the last book uses the existing junk-location `OnItemChange` removal. `OnServerSkillsChanged` sends `CharacterSkillEntry(typeID, 0, 0, rank, None)`, allowing the existing queue to train level I. Owned ordinary cargo on the current hull or the current docked station hangar is accessible; foreign, remote, specialized-hold, unpublished, non-skill, repeated-ID, repeated-type and already-known requests are rejected as a batch. Injection does not start training, spend free points or bypass the queue's prerequisite/Alpha restrictions. Injection without prerequisites follows [CCP's February 2016 skillbook change](https://www.eveonline.com/news/view/patch-notes-for-february-2016-release). Direct `SkillsSvc.PurchaseSkills` remote purchases are separate work.

**Automated checks.** Restore, build with zero warnings/errors, all **265 tests**, and formatting verification passed. New checks cover mid-slot purchase/fitting/unfitting and resource limits, required skills, immediate/clamped healing, retained armor/hull and wallet, trained capacitor cost, insufficient-capacitor rollback, restart cooldowns, competing boosts and NPC damage, native activation/prime shapes, observer healing/effects, warp safety and fatal-loss cleanup. Physical-book checks cover market stock/payment, single-stack consumption, zero-SP injection before prerequisites, ordinary-cargo injection, inaccessible/invalid batches, duplicate and competing requests, native notifications, selection gating, restart and subsequent earned training.

The station Market button now owns the native `corpStationMgr.DoStandingCheckForStationService(7)` check, validating the current docked station and catalog service without seeding orders or moving ISK. A failed first method inside `MachoBindObject` now propagates its RPC error instead of embedding an internal error object in a successful binding tuple. Regression coverage verifies an unavailable market check returns ErrorResponse and the same authenticated session can still read its wallet.

**Live Windows client, purchase and training.** Used the Computer Use skill on isolated `shield-boost-20261102`, copied from the verified recovery save. Its separate physical catalog has a documented **5× NPC-only damage** fixture (0.625 → 3.125), while normal catalog and player damage remain unchanged. Selected **Eden Pilot**, verified active recovery Ibis **2000000000023** and the recovered **100 Tritanium / Civilian Miner / 6 of 125 m³** cargo, and flew/docked at Perimeter II - Moon 1. The first docking attempt after warp produced an unsupported bound CmdDock error; retrying Dock succeeded. That arrival compatibility issue remains follow-up work.

Bought one **Shield Operation** book for **5,000 ISK** through Regional Market. Item Hangar showed it with quantity 1; **Inject Skill** removed the tile and displayed the native **Skill Injected — Shield Operation** notification. Skill Catalogue showed a trainable level-zero Shield Operation with **250 SP required / 15 SP per minute**. Added level I; the queue immediately ran with **16m 40s** remaining. Bought one **Small Shield Booster I** for **1,000 ISK**, leaving **15,969.01 ISK**. The first purchase displays the client's regional-average warning because no local booster trade history exists yet; the fixed Eden starter price was accepted. Attempting **Fit to Active Ship** before training completed correctly retained the packaged booster and reported missing module skills (the existing generic error dialog uses the title Invalid Packet Destination).

Stopped both host and client while training, rebuilt the final station-service correction, and restarted the same save. Inventory retained the purchased booster and the Ibis's cargo. The running queue retained its original deadline rather than restarting its duration. The client displayed **Skill Training Complete — Shield Operation: Level 1** at the saved deadline; persistence retained **250 SP** and an empty queue. The station's Market button then opened Regional Market without the earlier unsupported service-check error. These were agent inputs. The book's automatic native notification and queue completion were observed in the client, not inferred from database rows.

Used **Fit to Active Ship** again: the booster left Item Hangar. Opened the station's circled ship **Fitting** button; Small Shield Booster I appeared in a medium slot beside the retained high-slot civilian miner and gun, with **3.7 dps**, **68/162 CPU**, **17.6/27.6 power grid** and **833 EHP**. Persistence independently showed the same module **2000000000027**, singleton and online at medium flag **19**, miner **24** at flag 27 and gun **25** at flag 28. Undocked; all three module buttons appeared on the HUD and Inventory retained the active Ibis and 6 m³ cargo.

**Live Windows client, shield cycles.** Returned to the first belt, locked Rookie **4000040009253**, kept it near **1,030 m**, disabled gun auto-repeat and fired one shot. Retaliation displayed incoming beams and red damage messages. Clicked the booster's HUD button after shield damage: the shield ring recovered while capacitor bars declined. Its native tooltip read **26 HP bonus per 2s**. Independent saved snapshots moved from **134.53 shield / 148.6 capacitor** before boosting to **211.39 shield / 62.75 capacitor** during repeated boosts and continuing NPC fire; these are elapsed combat samples, not one isolated boost. The booster eventually stopped with insufficient capacitor (last paid cycle left **4.17**), after which incoming damage reduced shields again. Armor and structure remained undamaged.

Warped back using the station's Dock action; this return docked automatically without the earlier arrival error. Undocked safely and activated the booster again by clicking its button. The green cycle ring appeared and the damaged health ring filled to its **220 HP** shield capacity. Clicked the active button to stop. The cycle ring returned idle, with **54.56 capacitor** remaining. Repeated reads after the paid deadline retained identical shield, capacitor and cooldown timestamps, confirming that manual stopping prevented another paid cycle while capacitor was still available. Restored gun auto-repeat for normal play. The attempted Alt-F1 automation selected a camera cursor rather than reliably triggering the module, so acceptance used the observed HUD button. Warp-safe activation, observer rendering and fatal-loss cleanup have automated coverage; they were not separately accepted in this native run. Native Fitting displayed **0 HP/s** under its selected passive-recharge calculation; the later selector check below resolves that initial observation. The HUD tooltip and actual shield recovery worked.

Stopped the owned host and client, restored the isolated catalog's NPC multiplier **3.125 → 0.625**, and independently verified the normal catalog and original recovery lab were also **0.625**. Restarted the same shield-booster save. Inventory showed active Ibis **2000000000023** with **100 Tritanium and the recovered Civilian Miner / 6 of 125 m³**, all three module buttons remained fitted and idle, and no boost restarted on reconnect. Persistence retained Shield Operation's **250 earned SP**, an empty queue, online booster **27** at flag 19, the consumed book, **15,969.01 ISK**, and the unchanged loss/wreck history. SQLite integrity and foreign-key checks passed. The captured client log had no relevant shield-effect, module-button, attribute-change or book-injection exception; optional gateway services still reported unsupported calls. The normal-damage save is left running outside the station.

## Fitting defense-rate selector, November 2, 2026

Rechecked the prior **0 HP/s** observation against the same pinned client/build/hash. `DefensePanel.UpdateBestRepair` defaults its `activeBestRepair` preference to passive shield recharge. `UpdatePassiveShieldRecharge` explicitly converts the calculated rate to `int` before displaying it. The Ibis's peak passive recharge is below one HP/s, so zero is the native rounded display. Selecting **Shield boost rate** instead uses `GetTotalHpPerSec`, summing the fitted boosters' shield amount divided by their duration in seconds. No server behavior or client assets needed changing.

**Live Windows client.** Used the Computer Use skill on the normal-damage recovered-Ibis save. Inventory showed the active Ibis with its **100 Tritanium and Civilian Miner / 6 of 125 m³**. Opened Fitting using the circled ship button, expanded Defense, opened the repair-rate selector, and selected **Shield boost rate**. The display changed from passive **0 HP/s** to **13.0 HP/s**, with one fitted booster. The panel also showed the expected trained **220 HP shield / 817 s recharge**, **68/162 CPU** and **17.6/27.6 power grid**. This resolves the earlier suspected active-defense readout issue. This milestone changes documentation only; the preceding **270-test** code validation remains the current automated result.

## Small hybrid turrets and ammunition, November 2, 2026

Checked the same pinned build **3662168**, `code.ccp` SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**, and catalog definitions. Small Tech I hybrid turrets have group **74**, charge size **128 = 1**, and tech level **422 = 1**. 75mm Gatling Rail I **561** has **0.5 m³** magazine capacity, **5,000 ms** reload attribute **1795**, charge group **604 = 85**, and charge rate **56 = 1**. Iron Charge S **215** and Antimatter Charge S **222** each occupy **0.0025 m³**, making 200 rounds per full magazine. The default firing effect is **34 / projectileFired / effects.ProjectileFired**, even for this railgun. These shapes reuse the existing Blue and Destiny codecs and their previously recorded Carbon revisions.

The starter policy adds the 75mm gun at **1,000 ISK**, plus Iron and Antimatter at **1 ISK per round**, with finite stocks of 100 guns and 100,000 of each charge at visited market stations. Existing orders, stock and history stay intact. Other small Tech I hybrid types can use the family implementation when available as owned equipment; the starter market initially offers only the 75mm gun. Required skills, high-slot/turret limits and combined CPU/grid remain enforced.

Pinned `DogmaLocation.LoadChargesToModule` and `LoadAmmoToModules` call `dogmaIM.LoadAmmo(shipID, moduleIDList, chargeItemIDList, ammoLocationID)`. `UnloadAmmoFromModules` passes a module list; `UnloadAmmoToContainer` passes a single module, a `(locationID, ownerID, flagID)` destination and optional quantity. The HUD's native unload menu uses current-ship cargo. One ammunition handler owns both methods; source IDs must be distinct owned stacks of one compatible charge type in ordinary cargo or the current docked station hangar. Unload supports partial quantities for a single module. Invalid batches and capacity failures roll back the entire transfer.

See [dragging loaded charges between fitting slots](#dragging-loaded-charges-between-fitting-slots) for the unload reply.

Loaded rounds remain actual owned stacks whose durable `LocationId` is the fitted module's ID. They are absent from ordinary cargo until unloaded. The wire identity is the native **(shipID, flagID, chargeTypeID)** sublocation. Godma primes carry a null `invItem`, that tuple identity, charge attributes including **805 / quantity**, and no active effects. Mixed-key `shipInfo` uses the existing `BlueDictionary` type. `shipState.instanceFlagQuantityCache` contains a four-column native DBRow `(locationID, flagID, typeID, quantity)` per slot, as consumed by `BaseDogmaLocation.LoadSublocations` and `GetQuantityFromCache`. Quantity changes use the tuple as the item key; zero quantity removes the exhausted sublocation. The existing reduction opcode now carries the inventory descriptor's reduce state; no new opcode is introduced.

Loading, topping up or swapping consumes only real selected stacks, returns the old charge type to the source, fills available magazine capacity and commits a reload deadline. `OnGodmaPrimeItem`, `OnModuleAttributeChanges` and `OnChargeBeingLoadedToModule(moduleIDs, chargeTypeID, milliseconds)` drive the native charge/count/reload presentation. Attribute **2729 / nextActivationTime** permits the existing `StateManager.GetReloadTimes` calculation after reconnect. World version **25** adds a named `ModuleCooldownKind` to the retained `WorldWeaponCooldown` table; old deadlines become ordinary cycles without being reset. Reload and firing serialize through that same module deadline. Migration grants no equipment, ammunition, skills or ISK.

Each hybrid shot checks owned fitted online state, skills, same-system target/range, compatible loaded rounds and the saved deadline before spending capacitor or ammunition. It spends charge-rate rounds even on a miss. The magazine, capacitor, next cycle, NPC health, aggression, fatal wreck and bounty share one transaction. The existing hit-quality/resistance calculations and gunnery modifiers apply. Small Hybrid Turret adds damage; Ibis's catalog rookie hybrid bonus adds optimal range. Charge effect **596** multiplies range by attribute **120** (Iron **1.6**, Antimatter **0.5**); effect **804** applies capacitor percent **317** (Iron **-30%**, Antimatter **0%**). Ammo supplies the damage mixture: Iron **3 kinetic + 2 thermal**, Antimatter **7 kinetic + 5 thermal**. The civilian gun retains its built-in charge and effect 10.

Unfitting atomically returns remaining rounds into the module's destination, with combined cargo-capacity validation. Fatal hull loss includes the loaded stacks in its original manifest and rolls their normal independent survival chance; surviving rounds become loose wreck cargo even if the gun itself is destroyed. No nested rounds are orphaned or rerolled. Grouped weapon banks, other turret/launcher families, Tech II hybrid charge groups and heat remain separate work.

**Automated checks.** Restore, build with zero warnings/errors, all **286 tests**, and formatting verification passed. New cases cover market-funded equipment and ammo, physical quantity conservation, partial/unload/swap paths, reload persistence, catalog range/capacitor/damage modifiers, paid hits and misses, empty-magazine rejection, concurrent reloads and shot-versus-reload competition, inaccessible/invalid batches, capacity rollback, unfit returns, native sublocation/quantity-cache/reload notifications, loaded-round loss/drop accounting, and version-24 migration retaining existing deadlines without grants.

The native loading check exposed the inventory header's two physical extra columns: Godma derives nine-field charge rows and seven-field internal rows from this header, so physical `stacksize`/`singleton` produced `sequence is too short` and a null stack size. [Carbon Blue `PyRowSet.cpp` at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/PyRowSet.cpp) confirms that descriptor reduction state carries virtual `(name, getter)` pairs. The header now has nine stored fields and the pinned `eve.common.script.sys.eveCfg.StackSize`/`Singleton` getters as its two virtual fields, preserving indices 9/10. The decoder retains this exact allowlisted state as inert data, rejects other getters, and never executes Python globals. Packed-row validation still counts only stored fields. Regression coverage checks the derived header lengths and state round-trip. Native reconnect restored five Antimatter rounds and displayed the fitted gun's charge icon and offense calculation. `clientDogmaLocation.OnModuleAttributeChanges` also requires an explicit positive quantity update after a new charge prime to fit its tuple sublocation; a prime alone updates Godma but leaves the live fitting calculation empty.

**Live Windows client, purchase and loading.** Used the Computer Use skill on isolated `hybrid-ammo-20261102`, copied from the verified recovered-Ibis save. The catalog retained the normal **0.625 NPC damage multiplier** throughout; no equipment, ammunition, skills or ISK were added outside gameplay. Selected **Eden Pilot** and verified active recovery Ibis **2000000000023**, its recovered Civilian Miner and **100 Tritanium / 6 of 125 m³** cargo. Bought one **75mm Gatling Rail I**, **five Antimatter Charge S** and **20 Iron Charge S** through Regional Market for **1,025 ISK** total. Unfit the civilian gun into Item Hangar and used **Fit to Active Ship** on the purchased gun. The new gun **2000000000028** occupied online high slot **28**, retaining miner **24** at slot 27 and booster **27** at slot 19. Dragging charges onto the gun in the circled-ship Fitting window loaded the selected type; swapping to Antimatter returned the 20 Iron rounds to hangar. After the two notification/header corrections above, the live charge icon and offense calculation updated without reconnecting. Moved the Iron reserve into ordinary cargo.

**Live Windows client, firing and reload.** Undocked and warped to Perimeter II - Asteroid Belt 1. Locked the Rookie and fired Antimatter: the magazine declined **5 → 2**, the NPC exploded and became a wreck, the target lock disappeared and the weapon ring stopped. At Perimeter VIII - Asteroid Belt 1, fired the last **two Antimatter** rounds at a second Rookie. The magazine emptied, the gun stopped and the damaged NPC remained alive. Chose **Iron Charge S [20]** from the gun's HUD menu. The client displayed **Loading the Hybrid Charge into the Hybrid Weapon; this will take approximately 5.00 seconds**, removed the reserve stack from cargo and showed **20 loaded**. Iron's in-space tooltip showed roughly **13 km optimal / 3.9 DPS**, compared with Antimatter's **3,960 m / 9.4 DPS**. After reloading, two Iron shots killed the second Rookie, removed its lock and left the gun idle with **18 rounds**. **Unload to Cargo** displayed the same 18-round stack in Inventory; reloading it removed that stack and restored **18 loaded** with the native five-second message. Health changes, explosions, wrecks, quantities and idle rings were observed in the game. Floating damage text was not separately captured during these short fights; server notification logs alone are not acceptance of its rendering.

Returned using the station's Dock action, which completed warp and docking automatically. Stopped the owned host/client and restarted the same save. Inventory retained the active Ibis, recovered miner and 100 Tritanium. Fitting retained the gun, miner and booster; hovering the gun showed **18 Iron Charge S**, and the offense panel showed **3.9 DPS**. Independent read-only checks retained every item, wallet, skill, queue and cooldown row across this restart. Exactly **25 rounds purchased − seven fired = 18 remaining**, with no Antimatter left anywhere. Wallet balance was **20,944.01 ISK**, equal to the original **15,969.01 − 1,025 purchases + 6,000 bounties**. World version 25, SQLite integrity and foreign-key checks passed. Relevant charge-prime, quantity-change and firing-effect exceptions were absent in the final captured client logs; optional achievement, cosmetic and gateway services still report unsupported calls. The normal-damage lab is left running docked with 18 Iron loaded. Loaded-round hull loss, partial unloads, competing transfers, misses and reconnecting during an unfinished reload have automated coverage; they were not repeated in this native run. The docked gun tooltip still shows a different trained-stat calculation from the in-space tooltip and Fitting offense panel; reconciling those readouts is follow-up work.

## Trained weapon tooltip calculations, November 2, 2026

Investigated the preceding mismatch on the same pinned build and `code.ccp` hash. `ModuleButtonTooltip.LoadTooltip` chooses the current client Dogma location. `clientDogmaLocation.GetAccurateAttributeValue` explicitly uses its local modifier graph when docked, and Godma's server-primed values while in space. Eden sent an empty four-part pilot brain in `GetAllInfo.charInfo`, so the docked graph applied hull and charge effects but lacked earned weapon-skill modifiers. The observed Iron tooltip was **3.2 DPS / 12 km optimal / 136.50 tracking**, while the offense panel and in-space readout used **3.9 DPS / 13 km / 150.15**.

`GetAllInfo.charInfo[1]` now supplies `(version, characterEffects, shipEffects, structureEffects)`. Weapon skill effects occupy `shipEffects` and use the pinned `eve.common.script.dogma.effect.BrainEffect` state: resolved percentage value, source skill IDs, **LRS** location-required-skill modifier, affected attribute, **6 / post-percent** operation and `(requiredSkillID,)` application arguments. Shared gunnery bonuses target modules requiring Gunnery; Small Hybrid Turret's damage bonus targets its own requirement. Surgical Strike uses the catalog's **LG** location-group modifiers for the supported Energy Weapon **53** and Hybrid Weapon **74** families. The catalog confirms effects **414, 582, 290, 2847, 287, 298 and 173** use `shipID`/LocationRequiredSkillModifier, while **587/589** use LocationGroupModifier. Native owner modifiers exclude ordinary fitted modules and are not used for these effects. Zero-level and unrelated skills contribute no weapon effects. The authoritative weapon calculation and native brain use one named definition of each supported bonus. Firing, charge and hull rules remain authoritative in persistence, and this read does not grant skills or change saved SP.

The first live check rejected an old-style `INSTANCE` encoding of this new-style Python class. [Carbon Blue `Marshal.cpp` at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) distinguishes `ReadObjectInstance` from `ReadObjectNewobj`: the latter reads `((class,), state)`, calls the class's allocator and then restores its dictionary. Eden now sends BrainEffect with the existing **35 / NEWOBJ** opcode and two empty iterator markers. The existing paper-doll named-tuple form retains its validation. Incoming brain objects are retained as inert name/state data for this exact class only; no Python callable is executed by the server. Skill progress notifications include `OnServerBrainUpdated((version, marshaled(characterEffects, shipEffects, structureEffects)))`, allowing the native client to remove its old modifiers before applying the new earned levels. This requires no world migration.

**Automated checks.** Restore, build with zero warnings/errors, all **291 tests**, and formatting verification passed. Coverage adds initial pilot-brain integration in GetAllInfo, source skills and earned levels, required-skill versus group targets, unrelated/zero-level exclusions, versioned gray-matter refresh, training-completion notifications without duplicate completion, and NEWOBJ state round-trip with rejection of unknown classes, non-dictionary state and invalid iterator markers. Existing shot, fitting, ammunition and paper-doll tests continue to pass with the shared modifier definitions.

**Live Windows client.** Used the Computer Use skill on the same normal-damage `hybrid-ammo-20261102` save after the final rebuild/restart. Selected **Eden Pilot** and verified Inventory's active recovered Ibis, Civilian Miner and **100 Tritanium / 6 of 125 m³**. Opened the circled-ship Fitting button and hovered the loaded 75mm gun. Its tooltip now showed **18 Iron Charge S**, **3.9 DPS**, approximately **13 km optimal / 16 km optimal plus falloff**, and **150.15 tracking**; the offense panel also showed **3.9 DPS**. This visibly corrected the preceding 3.2 DPS / 12 km / 136.50 result. The fitted miner and booster remained present, with **13.0 HP/s** still selected under Defense.

Closed Fitting, undocked safely outside the same station, and hovered the gun's HUD button. It displayed the identical **18 rounds / 3.9 DPS / 13 km / 150.15** values. Selected the nearby Caldari Navy Assembly Plant, docked, reopened Fitting and hovered the gun again: the same values remained, without stacking an extra copy of the bonuses. No weapon was activated. Independent read-only comparison retained every item, wallet, skill, queue and cooldown row across the code restarts and this round trip; **20,944.01 ISK** and 18 loaded Iron remained. SQLite integrity and foreign-key checks passed. The final client log had no brain, new-style-object, unmarshal or modifier-application exception; unrelated optional services remain unsupported. The normal-damage lab is left running docked with Fitting open. Native acceptance covers initial learned modifiers and dock/undock persistence; notification-driven training refresh is automated coverage. Other skill domains and simulated unsupported weapon families remain separate work.

## Afterburner propulsion and Navigation skills

Build **3662168**'s `eve/common/script/dogma/pythonEffects/propulsionModules.pyj`, inspected without executing its code, adds the afterburner's mass before reading ship mass for the speed multiplier. It then applies `1 + speedFactor / 100 * speedBoostFactor / modifiedShipMass` to the unboosted maximum velocity. Stop removes both modifiers; refresh replaces the speed modifier rather than stacking it. The packaged `code.ccp` SHA-256 remains **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**.

The pinned **1MN Afterburner I / 439**, group **46**, has duration **73 = 10,000 ms**, capacitor need **6 = 20 GJ**, speed factor **20 = 115%**, thrust **567 = 1,500,000**, mass addition **796 = 500,000 kg**, maximum active group count **763 = 1**, CPU **50 = 15**, power **30 = 10**, and requires Afterburner I. Its default activation effect is **6731 / moduleBonusAfterburner**, graphic **effects.Afterburner**. Navigation **3449** supplies **315 = +5% speed per level**; Afterburner **3450** supplies **66 = -5% duration** and **317 = -10% capacitor cost** per level. Fuel Conservation **3451** separately multiplies capacitor cost through attribute 317. Acceleration Control **3452** supplies **318 = +5% speed factor** per level. Brain effects use the catalog's ship item, required-skill and group modifiers so native previews agree with paid server activations.

The Ibis's **295 m/s** base becomes **339.25 m/s** at Navigation III. Adding the module changes its mass **1,163,000 → 1,663,000 kg**, and its limit becomes **691.15 m/s**. Afterburner III produces **8,500 ms / 14 GJ** cycles. Changing earned Navigation updates the unboosted baseline once and reapplies an active module to that baseline. Module costs and bonuses are reread for each new paid cycle.

Destiny updates use **SetBallMass** and **SetMaxSpeed**, retaining actual velocity so acceleration and deceleration follow the changed inertia. Nearby pilots receive the same properties and propulsion effect; joining snapshots retain the active contact. This reuses Carbon Destiny **27ee40b38a563d29054b32f64c3ebc87fabaec1f**, whose thunks accept `(long ID, double mass)` and `(long ID, float speed)` and whose ballpark updates mass/time factor and maximum velocity. [Carbon thunks](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp) · [Carbon ballpark](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)

Activation validates ownership, active hull, in-space state, medium slot, online state, requirements, group limit, health and capacitor. Paying saves capacitor and the UTC cycle deadline atomically in the existing records. World version stays **27**; no equipment, SP or money is granted. A late tick starts at most one new paid cycle. Consecutive paid cycles retain the same flight properties, avoiding a temporary base-speed command at each boundary. Manual deactivation finishes the paid cycle. A warp order prevents another cycle; docking, loss, gate transition and disconnect remove the effect. Reconnecting restores the ordinary Navigation limit and preserves an unexpired cooldown, without simulating offline cycles. The finite starter market adds 100 modules at **1,000 ISK** each as explicit Eden pricing. Microwarpdrives, overheating, implants and other navigation bonuses remain separate work.

**Automated checks.** Restore, build with **zero warnings/errors**, all **324 tests**, and formatting verification passed. New coverage checks catalog/brain agreement, mass-dependent speed, trained cost and speed bonuses, atomic competing activations, persisted cooldown and charge, missing skills/ownership/online/rack/resource rejection, combined fitting limits, one active module, manual stop, velocity continuity, observer updates, non-stacking repeats without transient base-speed commands, insufficient capacitor, invalid targets, loss cleanup, warp/docking cleanup and Navigation training during an active cycle. Native observations follow separately.

**Live Windows client, November 2 local / November 3 UTC.** Used the Computer Use skill with a separate copy of the completed manufacturing save, retaining normal catalog data and existing skills. Selected Eden Pilot; Inventory showed the active Ibis, Civilian Miner and **100 Tritanium / 6 of 125 m³**. Searched Regional Market for `1m`, bought one **1MN Afterburner I for 1,000 ISK**, and chose **Fit to Active Ship** in Item Hangar. The module appeared beside the shield booster in the second medium slot. The circled-ship Fitting window showed **339.3 m/s** Navigation, and the module tooltip showed **339.25 without / 691.15 m/s with**.

Undocked, set a direction and full speed, then activated the HUD module. The cycle ring ran and speed rose above the ordinary limit. Clicking it again finished the paid cycle, cleared the ring and restored the **339 m/s** full-speed tooltip while velocity coasted down. This first run exposed a brief repeated-cycle slowdown; the corrected build retains flight properties across paid repeats. After rebuilding and restarting both host and client on the same save, the HUD returned with **339 m/s** normal limit, an inactive afterburner, **115 rounds** and the original cargo. Reactivated on the final build: speed rose through **687, 690 and 691 m/s** while repeated cycles continued, with no accumulating speed bonus.

Chose **Dock** on **Perimeter II - Moon 1 - Ducia Foundry Mineral Reserve** while the module ran. The client warped, the afterburner ring cleared, and the Ibis docked with its cargo intact. Undocked without reactivating and used Dock to return to the **Caldari Navy Assembly Plant**. Fitting again showed **339.3 m/s** and the retained module. The acceptance save is left running there, docked with Fitting and Inventory open.

Read-only SQLite comparisons retained every pre-existing item and skill row, the completed job and its exact recipe/deadline, and all **115 Iron rounds**. Exactly one purchased module, **2000000000043**, was added, fitted online in flag **20**. Wallet became **18,944.01 ISK**, exactly 1,000 less than before. The restart preserved capacitor and cooldown records; only movement advanced between the pre-stop and restarted snapshots. Final changes were the purchased item, finite market stock/trade/wallet, and paid capacitor/cooldown records. Schema **27**, integrity and foreign-key checks passed; server error output was empty. Peer visuals, loss cleanup, immediate unexpired-cooldown rejection, insufficient capacitor and other propulsion skill levels were tested automatically rather than repeated in the native client.

## Rearranging fitted modules

The existing ship-inventory **Add(itemID, sourceID, qty=1, flag=destinationSlot)** call now accepts an already fitted module on the docked active hull. Dropping it onto an empty compatible slot moves that same module; dropping onto another compatible fitted module exchanges their slots in one transaction. AutoFit or the current slot is an idempotent operation for an already fitted module. Ownership, active-hull/location, assembled quantity, required skills, rack limits and turret hardpoints remain authoritative. Cargo/hangar fitting retains its existing free-slot checks rather than replacing another module.

Both modules retain their item identities, quantities and online state. Loaded rounds remain real child stacks inside their module, and paid cycle/reload records remain keyed to the same module ID; rearranging does not grant ammunition, change a deadline or spend capacitor. Medium-slot swaps retain their existing CPU/power costs and cannot trigger a boost. World version stays **27**, with no schema or economic change.

Inspected build **3662168**'s `fittingScreen/fittingSlotController.ShipFittingSlotController.AddRealItem`, `fitting/fittingSlotController.FitModule` and `clientDogmaLocation.DogmaLocation.TryFit` without executing their code. They forward a fitted item's identity/current ship and requested flag through that existing Add call. `FittingSlotController.GetDragData` returns charge nodes instead of the module when a charge is loaded; dragging the other unloaded module onto a loaded gun exercises a slot swap without unloading its ammunition. The staged `code.ccp` SHA-256 remains **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. No Carbon codec or Destiny behavior changes are involved.

A native check exposed why inventory flag updates alone are insufficient: `DogmaLocation.OnItemChange` updates a continuously fitted item's `flagID` while retaining the ship's prior slot/effect association. The moved gun still showed its rounds, but Iron's range modifier applied to the miner in its former slot. Notifications therefore clear all old charge tuple quantities, detach every relocated module from the client rack using a temporary cargo flag, and publish the final module rows. Charge primes and quantities wait until fresh `ItemGetInfo` requests have read every relocated module; the connection sends the final module reply before those charge notifications, so charge passive effects can bind to the new rack. The temporary cargo rows are cache staging only; persistence commits the final fitting atomically without moving modules or rounds into real cargo or changing its capacity. Clearing the old tuples first also prevents one gun's removal from clearing another gun's new tuple during a loaded-gun swap.

**Automated checks.** Restore, build with zero warnings/errors, all **360 tests**, and formatting verification passed. New cases cover moving a loaded gun to an empty slot, exchanging two loaded guns, preserved identities/online costs/physical rounds/reload deadlines, atomic rejection of invalid moves, fresh-module-before-charge notification ordering, persistence, and medium-slot swaps without activation or repair.

**Live Windows client, final swap and flight.** Used the Computer Use skill on isolated `fitting-layout-verified-20261103`, copied from the completed module-manufacturing save with the ordinary catalog. Selected **Eden Pilot** and checked active Ibis **2000000000023** in Inventory, retaining **100 Tritanium**, the spare Civilian Miner and **6/125 m³** cargo. Automated short drags were interpreted as online toggles/current-slot drops; the maintainer performed the final occupied-slot drag in Fitting. The resulting normal Add call exchanged Civilian Miner **2000000000024** from high slot **27 to 28** and manufactured railgun **2000000000045** from **28 to 27**. Comparing all 23 world tables against the initial snapshot showed exactly those two flag changes: identities, online state, **113 Iron rounds**, wallet **16,686.41 ISK**, completed jobs, skills and all other rows were unchanged.

Without reconnecting, the gun tooltip showed **F1**, **113 Iron Charge S**, **13 km** optimal, **16 km** falloff, **3.9 DPS** and **150.15** tracking; the miner showed **F2**, its original **10 km** optimal and **6 m³ per 10 seconds**. This verifies the fresh-module-before-charge correction on the native client. Undocked, warped to Perimeter II Asteroid Belt 1, locked the Guristas Rookie and pressed **F1** with Auto-Repeat Off. The first gun's count decreased **113 to 112**, and the saved child stack remained inside the same manufactured module. Incoming NPC damage and movement continued normally. Further maintainer input fired another round and exercised the afterburner during this flight; those ordinary gameplay changes are accounted for separately from the earlier swap-only comparison.

**Live Windows client, restart.** The maintainer docked the Ibis at Perimeter II – Moon 1 – Caldari Navy Assembly Plant. Verified the docked station and active Ibis inventory, stopped both isolated processes, and restarted the host/client against the same save. All **23 world tables** matched exactly between the stopped and reconnected snapshots. Reopened Fitting using the station's circled-ship button: the railgun retained **F1**, **111 Iron rounds** after the two shots, **13 km** optimal, **16 km** falloff and **3.9 DPS**; the miner remained in the second high slot. Inventory still showed the original **6/125 m³** cargo. Both modules were online, the wallet and completed jobs were unchanged, no NPC aggression remained, world version **27** and SQLite integrity/foreign keys passed, and both final host error logs were empty. Empty-slot moves, loaded-gun-to-loaded-gun swaps and medium-slot swaps have automated coverage; this native run exercised the miner/loaded-gun exchange, new F1 weapon activation and full restart.

## Fitting expansion milestone 1: catalog fitting definitions

Fitting now reads the pinned type's rack, turret/launcher fitting markers and group/type limits rather than inferring every high-slot item's hardpoint from its position. Rack capacity and hardpoint capacity are independent: a hull with three high slots and one turret hardpoint can put its single turret in the third slot. Named low-slot flags and hull attributes are recognized throughout fitting, inventory transfer and dogma priming, preparing the passive-module milestones without enabling unsupported effects.

Existing active families require their catalog activation effect. At this milestone, propulsion group 46 microwarpdrives with effect 6730 moduleBonusMicrowarpdrive were rejected by fitting, afterburner activation and manufacturing eligibility; effect 6731 moduleBonusAfterburner remained supported. The later MWD milestone below supersedes fitting/activation rejection for unrestricted static drives. Existing unsupported stored items were not deleted. No world schema change or market adjustment was involved in this original milestone.

References: build 3662168 client/typedogma and client/dogmaeffects; inventorycommon.const low flags 11–18, medium 19–26, high 27–34; dogma attributes lowSlots 12, launcherSlotsLeft 101, maxGroupFitted 1544 and maxTypeFitted 2431. The packaged code.ccp SHA-256 is unchanged. Blue and Destiny retain the Carbon revisions already recorded above; this milestone changes neither codec nor simulation format.

Automated acceptance: restore and build passed with zero warnings/errors; all 430 .NET tests passed; both Python suites passed (3 and 9 tests); formatting verification passed. New regressions cover propulsion effect eligibility, independent slot/hardpoint limits, remaining-hardpoint totals and atomic rejection without consuming the remaining stack.

Live acceptance used the Computer Use skill on the separate fitting-passives-20261103 save copied from the current world. Eden Pilot entered Jita IV Moon 4 in the Ibis; Inventory showed Ibis (Ibis) and 0/125 m³ cargo. Opened native Fitting with the station service and used Item Hangar → Civilian Miner → Fit to Active Ship. The miner appeared online in the first high slot, and available resources changed from 162/162 CPU and 27.6/27.6 power grid to 97/162 and 25.6/27.6. Read-only inspection confirmed the original module identity in flag 27, online. Slot-position rejection and microwarpdrive eligibility were automated checks, not additional native actions.

## Fitting expansion milestone 2: hull passives and shared modifiers

Gameplay now evaluates a typed dogma attribute graph with item, group and required-skill selectors, pre-multiplication, addition, post-multiplication and percentages. The server normalizes the pinned catalog into those inputs. The first profile boundary enables 107 published meta-group-1 Tech I variants in 22 hull-passive families. Every effect must be recognized; mixed equipment-bonus profiles remain disabled until their final consumer milestone. Active variants sharing Damage Control group 60 are rejected rather than receiving partial passive behavior. Low slots use the same fitting, swap, unfit, online and saved inventory paths as other racks.

Fitted category-0 penalties and category-4 online bonuses have distinct lifetimes. Damage Control's pre-multiplied resonances remain outside stacking penalties. Penalized multipliers use strongest-first, separate positive/negative sequences and the pinned eight-entry exp((index / 2.67)^2) denominator table. Skills are exempt. Relevant compensation, fitting-cost, armor-layering and mining/weapon-upgrade skills feed module source attributes and the native brain. Existing hull, weapon and Navigation skill rules keep their single owners. Catalog attribute defaults, limits and integer/numeric forms are interpreted at the boundary; missing redundant attribute IDs are resolved from the source-record key.

Cargo transfers, reprocessing output, ordinary-hold mining, magazine unloading and wreck pickup read the evaluated hold capacity. Targeting uses fitted ship signature for player targets and catalog signature for other contacts. Flight snapshots and local fitting refreshes use evaluated mass, agility, speed and capacities; reconnect does not restore raw hull values. Existing weapon/mining/shield/propulsion calculations receive evaluated module inputs. Skill completion publishes the brain update before current ship attributes.

Fitting mutations checkpoint capacitor and shield recharge under the previous fit, preserve charged percentages across capacity changes, and retain armor/hull damage. They reject cargo overflow or a resulting zero-structure hull. Lowered CPU/power output and fitted penalties recalculate until legal, offlining the highest consumer of the most overloaded resource (item-ID tie break), in the same world transaction. SetOnline returns all resulting item changes. An explicit online request that cannot afford its final fit still fails atomically. Paid cycles, magazines, identity and economics are unaffected. World version remains 28; no schema or market/production expansion is introduced.

References: build 3662168 dogma/attributes/{attribute,chargedAttribute,stackingNurfedAttribute}, baseDogmaLocation fitting/resource checks, clientDogmaLocation online/fitting paths, and the imported client/typedogma, client/dogmaeffects and client/dogmaattributes. The code.ccp hash and Carbon Blue af0d65b / Destiny 27ee40b references remain unchanged. Tests embed a minimal pinned catalog fixture, not a world save or resource cache.

Automated acceptance: restore/build passed with zero warnings/errors, all 437 .NET tests passed, both Python suites passed (3 and 9 tests), and formatting verification passed. New coverage checks the complete hull profile count, active/mixed exclusions, stacked resistances, modifier ordering, cycles, compensation-to-brain mapping, fitted penalties, overfilled rollback, automatic CPU shutdown, charged percentages, preserved armor/hull damage and restart. The signature regression verifies a shield-extender Ibis at 54 m against its 52 m hull basis. Existing magazine, mining, targeting, propulsion, flight, combat, economic and migration tests remain green.

Live acceptance used Computer Use on fitting-passives-20261103. Eight two-item passive stacks were supplied only to that copied save; pilot skills, wallet and ordinary catalog were retained. Selected Eden Pilot and verified the active Ibis in Inventory at Jita IV Moon 4. Fit Expanded Cargohold I through the native item menu: Fitting showed 146.9 m³ cargo, 288.4 m/s and 161 structure HP. Put Offline returned cargo to 125 m³ while retaining those penalties; Unfit restored 339.3 m/s and 201 structure HP. Fit Co-Processor I: output became 175.0 CPU (174.96 before UI rounding). Small Shield Extender I raised shields from 220 to 660 HP. Added 200mm Steel Plates I: armor showed 632 HP, mass 1,303.00 t, agility 4.5000 and align time 8.13 s. The final fitting retained the original Civilian Miner, the plate in flag 11, processor in flag 12 and extender in flag 19, all online, with 75.0/175.0 CPU and 12.8/27.6 power available.

Undocked that fitting, double-clicked a heading and observed acceleration through 74.5 and 307 m/s to about 339 m/s. Chose Dock on the Navy Assembly Plant and observed the automatic approach and return to its hangar. Stopped both processes, saved a consistent snapshot and launched the final compiled host/client against the same save. After login, all 24 world tables matched the stopped snapshot exactly. Reopened Fitting: all four modules, 660 shield HP, 632 armor HP, 201 structure HP, 1,303.00 t mass, 339.3 m/s and the same resource totals returned. SQLite integrity and foreign-key checks passed and both host error files were empty. Cargo overflow, cascade ordering, compensation and fitted target-signature effects were automated coverage; this native run did not include a belt fight or a two-pilot lock.

## Fitting expansion milestone 3: passive equipment bonuses

The complete boundary now enables **130 published Tech I/meta-group-1 variants across 31 families**. This extends the 107 hull profiles with weapon damage/cycle upgrades, tracking enhancers, mining upgrades, shield-boost amplifiers and mixed capacitor-relay profiles. Character-domain ballistic-control and required-skill missile-guidance modifiers use the same graph; missile launcher activation and other new weapon families remain unavailable. Missing effect records, unknown modifier functions/operators and activated special variants still reject the whole profile. Market, manufacturing eligibility and world schema remain unchanged.

Weapon, mining and shield operations consume the evaluated module attributes, then apply their existing skill rules once. Mining-upgrade CPU penalties use the fitted phase while yield requires online state. Shield boost amplifiers and capacitor relay penalties affect actual restored shields. Public fitting reads use a consistent world transaction. Equipment changes now send evaluated attribute updates for existing fitted modules as well as the ship, using the same module projection as initial dogma priming. This fixes stale gun readouts after fitting or offlining upgrades. The native information panel retains its displayed rows while open; close and reopen Attributes when comparing a changed fit.

Native testing also exposed an empty-ammunition call in the passive unfit path. UnloadAmmo now accepts owned fitted supported equipment in every rack when it has no loaded charge, without producing any item or magazine change. Real charge loading remains restricted to supported high-slot hybrid weapons. Ownership, destination, distinct-item and paid-deadline validation remain in place.

References: the same pinned build 3662168 typedogma/effect/attribute records and stackingNurfedAttribute implementation recorded in milestone 2. Stacking eligibility follows each target attribute's stackable flag, so not every module family is penalized. Equal penalized modifiers contribute at 100%, 86.91199808%, 57.05831435% and subsequent table weights. Skills remain exempt. Milestone 18 corrects the former blanket pre-multiplier exemption: native pre-multipliers have their own stacking sequence, which matters for multiple ballistic controls. A lone Damage Control remains separate from post-percent resistance modules. Carbon Blue/Destiny references and the code.ccp hash are unchanged.

Live acceptance used the Computer Use skill on the same copied fitting-passives-20261103 world. Supplied two Heat Sink I and two Tracking Enhancer I only to that save. Eden Pilot remained docked in the Ibis at Jita IV Moon 4; Inventory showed its active ship. Fitted the original civilian gun, removed the plate/processor to free low slots, and fitted two tracking enhancers. The maintainer also exercised the native fitting controls during this run. The civilian gun is catalog group 53 / Energy Weapon despite its name, so its damage-upgrade comparison used Heat Sink I.

After restarting into the corrected host with both enhancers online, the gun's Attributes showed **6,019 m optimal, 2,707 m falloff and 624.303397609 tracking**. Offlined one enhancer and reopened Attributes without restarting: **5,662 m optimal, 2,404 m falloff and 588.5 tracking** appeared. The trained basis is 5,280 m / 2,100 m / 550; exact server multipliers for two enhancers are 1.1400795105071109 / 1.289295644812386 / 1.1350970865619499. Two unpenalized optimal modifiers would instead show 6,073 m. This directly verifies the diminished second modifier and updated native values.

Unfit the offline enhancer through its native menu: the slot cleared and the same module returned to Item Hangar without the previous ammunition error. Fit Heat Sink I into that slot. Offense changed from **3.7 DPS to 4.3 DPS**; Put Offline restored **3.7 DPS**. The remaining tracking enhancer stayed fitted. SQLite integrity and foreign-key checks passed at world version 28. Read-only comparisons with the pre-equipment snapshot confirmed wallet, skills, training queue, weapon cooldowns, industry jobs and testing grants unchanged; the host error file remained empty. The final client is on the copied acceptance save. Actual mining and shield-boost bonus cycles were automated checks, not additional native belt actions in this milestone.


The maintainer correctly distinguished Heat Sinks from hybrid upgrades. Confirmed the civilian classification against client/types, not only Eden's normalized ItemType: Civilian Gatling Railgun / 3638 has group 53, while 75mm Gatling Rail I / 561 has hybrid group 74. Supplied one standard railgun and one Magnetic Field Stabilizer I to the copied save, preserving skills. Replaced the civilian gun through native Unfit/Fit controls. With Heat Sink I online, the hybrid Attributes panel showed **1.732× damage and a 2.2 s cycle**; removing the heat sink left both unchanged. Fitting Magnetic Field Stabilizer I instead changed them to **1.854× and 2.0 s**, with the existing tracking enhancer retained. The gun was unloaded, so this comparison used damage/cycle attributes rather than DPS. Added explicit cross-family regression coverage and kept the pinned catalog classification intact.


Automated final acceptance: pinned tool/solution restore and build passed with zero warnings/errors; **447 .NET tests**, **3 catalog setup Python tests**, **9 formatting policy Python tests**, and formatting verification passed. New regressions cover all 130 variants/31 families, hybrid upgrade damage/cycle stacking with unpenalized skills, Heat Sink exclusion from hybrid weapons, group/required-skill isolation, exact diminished enhancer values in native notifications and offline removal, fitted mining CPU penalties and online yield, actual shield restoration with mixed amplifier/relay modifiers, character-domain ballistic multipliers, empty passive ammunition unload, and whole-profile rejection for unknown/missing effects. Existing combat, ammunition, mining, targeting, flight, training, economic and migration tests remain green.

## Repeating module HUD timer repair

The maintainer reported periodic resets of the circle around active HUD modules. The four module controllers sent a stopped OnGodmaShipEffect followed immediately by a new start at every automatic repeat. In build 3662168 shipmodulebutton.pyj, ModuleButton.Update routes that stop through SetIdle and IdleRamps. IdleRamps clears ramp_active and deletes the module from shipui.sr.rampTimers. The next start therefore creates a new DoActivateRampsThread with first-activation timing correction, even though the module should remain continuously active. This is distinct from the normal full-circle wrap at a completed cycle.

Automatic repeats now retain the existing dogma activation. Each repeat still calls its authoritative operation to validate, spend capacitor/ammunition and apply damage, yield, repair or propulsion. Only the initial activation and actual shutdown send HUD start/stop notifications. Per-cycle Destiny graphics and contact snapshots retain their existing updates. Failed payment, target loss, exhaustion, manual-stop policy and transition cancellation still stop the effect. Start timestamps for monotonic scheduling are captured before persistence work so that database time is included in the paid cycle, matching its wall-clock deadline.

References: directly inspected the pinned modulebutton Update, SetActive, IdleRamps, GetRampStartTime and DoActivateRampsThread, together with Godma StateManager.OnGodmaShipEffect/ActualStopEffect. The pinned client hash and the previously recorded Carbon Blue/Destiny references remain unchanged; there is no wire-format, simulation-packet or schema change.


Automated acceptance: tool/solution restore and build passed with zero warnings/errors; all **451 .NET tests**, **3 catalog setup Python tests**, **9 formatting policy Python tests** and formatting verification passed. Four new regressions exercise two automatic repeats with deliberately late scheduler advances, assert no intermediate HUD stop/start notifications, and verify that a real manual stop emits the final stop. Existing payment, ore, damage, reload, target-loss, shutdown and persistence coverage remains green.

Native acceptance (2026-11-03): used Computer Use with the same copied fitting-passives-20261103 save. Supplied one 1MN Afterburner I without changing skills or wallet. The maintainer fitted it, undocked the active Ibis, activated it and flew a heading. Inventory showed Ibis with 0/125 m³ cargo. Observed the green active module and progressing HUD circle while the ship accelerated through 365, 640, 657 and 668 m/s. Four paid-cycle attribute updates occurred with only one HUD activation message after Activate; the saved cooldown advanced with those payments. A real shutdown produced the second HUD message. The maintainer explicitly confirmed, "its fixed". Host stderr remained empty. Other module families received automated repeat/stop coverage; this live run used the afterburner.

## Fitting expansion milestone 4: local Tech I armor repairers

Ordinary Tech I armor repairers in group 62 now fit in low slots and activate through `dogmaIM.Activate` / `Deactivate` with effect `armorRepair` (27). The pinned basic Small Armor Repairer I (523) uses attribute 84 for its 69 HP repair, attribute 6 for 40 capacitor and attribute 73 for a 6,000 ms base duration. Repair Systems (3393) applies its -5% per level duration modifier once, through the shared evaluated module graph and native brain. Twelve ordinary published Tech I variants are represented in the catalog fixture; Tech II, remote and ancillary repairers and overload activation remain outside this milestone.

Capacitor is paid at activation; armor is restored at the paid cycle's end, capped at maximum armor without healing shield or structure. A pending repair captures its paid amount, original start and completion deadline in the same transaction as capacitor and cooldown. World version 29 adds `WorldArmorRepair`, retaining prior inventory, skills, health and cooldowns and inventing no pending cycles. Health/resource reads settle due repairs transactionally once, before combat or fitting uses the result. A destroyed hull never receives armor or revives. Manual stop completes the current paid repair. Docking and disconnects retain that one completion without buying offline cycles. Reconnecting into space before the deadline restores its original HUD interval with zero repeats and no second payment. Live repeats retain the Godma active state fixed in the preceding timer milestone.

References: unchanged build 3662168 `client/typedogma`, `client/dogmaeffects` (effect 27, `effects.ArmorRepair`, warp-safe) and `client/dogmaattributes`; Repair Systems effects 216/272 and source durationBonus 312. The code.ccp hash remains unchanged. Existing native notification and Destiny adapters reuse the consulted [Carbon Blue af0d65b](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) and [Carbon Destiny 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp); neither codec nor simulation stream format changes. No market or manufacturing offers are added.

Automated acceptance: tool/solution restore and build passed with zero warnings/errors; all **466 .NET tests** passed; both Python suites passed (3 catalog and 9 formatting-policy tests); formatting verification passed. Armor regressions cover the ordinary Tech I cohort and Tech II exclusion, skill-to-brain duration, payment before delayed repair, exact deadline, clamp, two simultaneous repairs, destroyed hulls, invalid starts without payment, reconnect without double payment or offline repeats, docking/resource-read settlement, stable repeat HUD state, paid manual stop, and version-28 migration retaining items and cooldowns. Restart/reconnect behavior was covered automatically rather than repeated as a live acceptance action. Warp safety follows the pinned effect flag and existing self-module flight gate; it was not separately exercised in this client check.

Live acceptance used the Computer Use skill on the separate `fitting-passives-20261103` save, backed up as `before-armor-check.sqlite` before version-29 migration. The normal save and read-only catalog were retained. This explicit fixture supplied one Small Armor Repairer I (2000000000025), set the pilot's existing Repair Systems skill to level I (250 SP), and set the active Ibis to 100 armor damage with no structure damage. This was artificial test damage, not combat-earned damage. The maintainer selected Eden Pilot, opened Inventory (Ibis (Ibis), 0/125 m³ cargo), replaced the magnetic field stabilizer with the repairer in low slot 11, and undocked at Jita IV Moon 4. The agent observed the repairer fitted and online, the damaged HUD armor ring, and subsequent active cycle ring. Read-only sampling during activation recorded 109.5 capacitor (149.5 minus 40) while armor damage was still 100, then 31 damage at the original 5.7-second completion. Further paid cycles brought armor damage to zero, and the native HUD showed full armor. The maintainer explicitly confirmed “works.” The agent clicked the active repairer to stop it; the host received Deactivate, completed the paid repair and emitted its final effect stop. The native tooltip showed 69 HP repaired per 5.7s. The host's error log remained empty. Native acceptance covers fitting, activation, paid end-of-cycle repair, manual stop and repeat display; restart, simultaneous repairs and destruction safeguards have automated coverage.

## Fitting expansion milestone 5: active Tech I hardeners

Fitting now enables the 15 published ordinary Tech I shield-hardener variants (group 77) and 12 armor-hardener variants (group 328). Catalog eligibility checks publication, meta group, tech level, complete known effects and supported modifiers. Shield modules use medium slots and effect 5230 `modifyActiveShieldResonancePostPercent`; armor modules use low slots and effect 5231 `modifyActiveArmorResonancePostPercent`. The pinned EM Shield Hardener I (2293) costs 20 capacitor per 10,000 ms, while EM Armor Hardener I (11301) costs 30 per 20,000 ms. Both use -50% EM resonance bonus attribute 984. Multispectrum Shield Hardener I (578) supplies -25% to each shield resonance and costs 40 per 10 seconds. Required skills and evaluated CPU/power costs use normal fitting paths. Tech II, reactive, flex, scripted and overload activation remain excluded.

Each activation transaction validates owner, active hull, position, rack, online status, catalog effect, skills, health and cooldown before spending capacitor and recording its activation marker. The graph reads live markers only for online modules still fitted to that hull. Active and passive post-percent modifiers share the same strongest-first stacking sequence, while Damage Control retains its exempt pre-multiplication. Combat and health readers use the resulting real defenses. Hardeners do not repair HP, compound a bonus on repeats or gain passive-amplifier compensation bonuses. Repeats retain the Godma HUD active state; manual stop retains resistance through the paid cycle. An unpaid repeat removes it. The native graphics are `effects.ModifyShieldResonance` and `effects.ArmorHardening`, replayed to nearby pilots through existing timed-effect adapters.

World version 30 adds `WorldActiveHardener` connection-owned markers without adding equipment, SP, offers or money. Docking, gate/hull transitions and connection-scope disposal remove markers; explicit world initialization clears orphaned markers after validation/migration so a host restart cannot leave permanent resistance. Saved capacitor and cooldowns remain authoritative across reconnects and prevent a free early reactivation. These live markers represent the server's current module-cycle state, advanced on the existing session tick; they do not buy offline cycles. The clock captures activation before persistence, as in the HUD timer repair. Blue and Destiny formats retain the already consulted Carbon Blue af0d65b / Destiny 27ee40b implementations; activation names, effects, warp-safe flags and numeric attributes come from unchanged build 3662168 catalog records.

Automated acceptance: restore/build passed with zero warnings/errors; all **485 .NET tests**, both Python suites (3 catalog and 9 formatting-policy checks), and formatting verification passed. New regressions cover the full 27-module cohort, Tech II rejection, real shield and armor damage mitigation, separate capacitor/deadline values, duplicate activation, stacked hardeners, passive/active stacking and Damage Control exemption, compensation exclusions, repeat HUD continuity, paid manual stop, failed payment, disconnect disposal, restart cleanup, warp-safe activation, hull-loss cancellation, invalid starts without payment, native active-effect priming, peer graphics and version-29 migration retaining equipment/cooldowns.

Live acceptance used Computer Use on `fitting-passives-20261103`, backed up before migration as `before-hardener-check.sqlite`. The normal save and read-only catalog stayed separate. This explicit test fixture supplied two EM Shield Hardener I modules (2000000000026/27) and one EM Armor Hardener I (2000000000028), docked the test Ibis, and raised only its existing Hull Upgrades from 2,829 SP to the required level III / 16,000 SP. Tactical Shield Manipulation already had 5,657 SP and remained unchanged. The intermediate 8,000-SP fixture setup was corrected before fitting the armor hardener; `before-hardener-skill-correction.sqlite` retains that intermediate snapshot.

Selected Eden Pilot and verified Ibis (Ibis) in Inventory, with 0/125 m³ cargo. Through native fitting controls, returned the afterburner, extender and tracking enhancer to Item Hangar, took the miner offline for CPU room, and fitted the two shield hardeners in flags 19/20 and armor hardener in flag 12. The repairer and unloaded railgun remained fitted. While online but inactive, Defense showed the original 8% shield and 50% armor EM resistance. Undocked at Jita IV Moon 4. The maintainer activated both shield hardeners; the agent observed 74% shield EM resistance across repeated payments, with the two activation markers and falling/recharging capacitor confirmed read-only. The agent activated the armor hardener on the HUD and observed armor EM rise to 75%. No HP was repaired. Stopping one shield hardener kept its bonus through the paid interval, then the panel showed 54% with one remaining; stopping the second returned shield EM to 8%. Stopping the armor hardener retained 75% until its paid cycle ended, then returned armor EM to 50%; the saved activation table was empty. The 74%/54%/8% progression matches shared stacking penalties rather than an accumulating repeat bonus. Native tooltips showed -50% EM damage resistance bonus for each module. Restart cleanup, insufficient payment, actual incoming damage and peer graphics were automated checks rather than additional live scenarios. The host error log remained empty.

## Fitting expansion milestone 6: Tech I capacitor boosters

Eight ordinary published Tech I capacitor-booster variants in group 76 now fit in medium slots and activate through effect 48 `powerBooster`. Eligibility checks the pinned publication/meta-group/tech-level profile and normal fitting effect. Loaded cap charges use group 87 and capacitorBonus attribute 67; the Small Capacitor Booster I (3566) has a 12 m³ magazine, chargeRate 56 = 1, a 15,000 ms cycle and a 10,000 ms reload. Cap Booster 100 (3554) occupies 4 m³ and injects 100 GJ. Compatibility is determined by charge group and available magazine volume, not the weapon-only charge-size restriction. All 18 published cap-charge variants are represented in the fixture, including Navy and capital charges; oversized charges still cannot fit a small magazine. Tech II booster fitting and overload activation remain excluded. Manufacturing eligibility and market offers are unchanged.

Magazine reading, priming, reload/unload and native charge quantities now support fitted medium slots as well as weapons. An activation validates the owned online fitted booster, required skills, compatible loaded charge, quantity, hull health and cooldown before atomically consuming the real charge, adding capacitor up to capacity and saving the new cycle deadline. Activating with insufficient missing capacitor still consumes the charge; excess injection is wasted. No public resource-grant RPC is added. Loaded charges participate in existing unfit and loss accounting. Repeats keep the native Godma HUD active, consume another charge only at each successful next cycle and stop on an empty magazine. Manual shutdown finishes the current interval. Docking, loss and disconnect remove the live controller; already injected capacitor, remaining charges and reload/cycle deadlines persist without offline injections. World version stays 30.

References: unchanged build 3662168 `client/typedogma`, `client/dogmaeffects` 48/3002 and `client/dogmaattributes` 56/67/73/604/1795. Effect 48 is warp-safe and has no spatial effect guid, so it uses HUD notifications without inventing a Destiny particle effect. Existing Blue row/sublocation adapters retain the consulted Carbon Blue af0d65b implementation; transport and Destiny stream formats are unchanged. The shared fitting fixture now passes its TestClock through the host's optional clock registration so handler calls and reload deadlines use the same clock. Production still defaults to TimeProvider.System.

Automated acceptance: tool/solution restore and build passed with zero warnings/errors; all **503 .NET tests** passed, both Python suites passed (3 catalog and 9 formatting-policy checks), and formatting verification passed. New tests cover all eight fitting profiles and Tech II exclusion, volume-based charge limits including larger/Navy charges, medium-slot reload deadline priming, mixed-load atomic rollback, oversized rejection, immediate injection and clipping, real charge consumption, duplicate activation, empty-magazine shutdown, stable repeat HUD state, paid manual stop, restart without offline injections, saved reloads, returned charges on unfit, warp-safe activation, hull-loss cancellation, failed starts without mutations, and native active-effect/magazine priming. Existing ammunition, fitting, repair, hardener and persistence regressions remain green.

Maintainer acceptance used the separate `fitting-passives-20261103` save, backed up as `before-capacitor-booster-check.sqlite`, with one supplied Small Capacitor Booster I (2000000000029), three Cap Booster 100 charges in the station hangar and nine in Ibis cargo. No additional skill or wallet grants were made for this check. The agent's Computer Use attempt was stopped with Escape; the maintainer asked that game windows be left alone, then manually tested the module and explicitly reported “the booster works.” The agent did not repeat input or independently observe the capacitor-gain animation after that instruction. Read-only checks corroborated the online booster fitted in the active Ibis's medium slot 19, native LoadAmmo/Activate/Deactivate calls with reload and quantity notifications, and five consumed charges: six remained in ordinary cargo and one in the reloaded magazine. The host error log remained empty. Exact injection amounts, reload duration, empty-magazine handling, restart behavior and other failure cases have automated coverage; the native result is maintainer-confirmed rather than an agent-observed screenshot sequence.

## Fitting expansion milestone 7: unrestricted microwarpdrives across tiers

Group 46 now admits all **62 unrestricted static MWD profiles** in build 3662168: Tech I/named, Tech II, storyline, faction, deadspace and officer. All use the complete effect set 13/16/58/3175/6730. Eligibility validates publication, static tech attributes, supported effects and the absence of any canFitShipType/canFitShipGroup restriction. The seven ship-restricted capital profiles are deferred under the maintainer's ordering instruction. Four Abyssal types lack a static tech profile and require per-item mutation persistence before use; they remain rejected. Manufacturing and market offers are unchanged.

Pinned `eve/common/script/dogma/pythonEffects/propulsionModules.pyj` defines Microwarpdrive as Afterburner.MODIFIER_CHANGES plus a ship signatureRadius post-percent modifier from signatureRadiusBonus. The same mass-first thrust calculation therefore owns flight speed/mass. Effect 58 applies the module's capacitorCapacityMultiplier (147) to ship capacitorCapacity (482) while online, including when inactive. The fitting graph applies this penalty and preserves the charged percentage through online/offline changes. Only active MWD markers add signatureRadiusBonus (554) to signatureRadius (552); this includes signature changes from other fitted equipment. Skills are selected by actual required skill or group: Afterburner/Fuel Conservation do not affect MWDs, High Speed Maneuvering affects MWD capacitor need once, and Acceleration Control applies to both propulsion families.

The 5MN Microwarpdrive I has a 25% online capacity penalty, 500% speed factor, 500% active signature bonus, 1,500,000 thrust, 500,000 kg added mass and a base 45 GJ / 10-second cycle. High Speed Maneuvering III reduces cost to 38.25 GJ. Higher tiers retain their distinct catalog values: the 5MN II uses 80% capacity, a 510% speed factor and 475% signature bonus; Domination uses 90% / 512% / 450%; Coreli A-Type 97% / 518% / 410%; Asine's Modified 99% / 520% / 390%. No universal tier multiplier is invented.

Activation pays capacitor and saves its cooldown and live marker in one transaction. Afterburners and MWDs share the single active propulsion limit. Repeats retain one flight/signature bonus and the native HUD effect; manual stop finishes the paid interval. Warp blocks new activation/repeats. Docking, hull loss, connection disposal and explicit host initialization clear the live bonus. World version **31** renames `WorldActiveHardener` to shared `WorldActiveModule`, retaining foreign-key cleanup while preserving paid resources and deadlines. Hardener behavior remains unchanged. Stopping a module never deletes its cooldown, so reconnecting cannot buy an early free cycle. No offline propulsion is simulated.

Native activation uses `moduleBonusMicrowarpdrive` and `effects.MicroWarpDrive`; active-effect priming and peer replay preserve the MWD identity. Blue/Destiny wire formats retain the consulted Carbon Blue revision af0d65b29f951260ea09140ca11adf5d40566997 and Destiny revision 27ee40b38a563d29054b32f64c3ebc87fabaec1f. Effect, attribute, skill and graphics details come from the unchanged build 3662168 catalog and inert inspection of the staged code archive (code.ccp SHA-256 37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368).

Automated acceptance: tool/solution restore and build passed with zero warnings/errors; all **522 .NET tests** passed, both Python suites passed (3 catalog and 9 formatting-policy checks), and formatting verification passed. Coverage includes full cohort eligibility; deferred capital/Abyssal exclusion; online capacitor penalty and charge-fraction preservation; inactive/active signature; skill separation and single application; four higher-tier payment/attribute profiles; simultaneous propulsion rejection; continuous repeats; paid manual stop; failed payment; scope disposal; warp gating; invalid starts without resource changes; version-30 migration/restart retaining cooldowns; native priming and observer MWD graphics. Historical save fixtures now remove the newer live table before replaying old migrations and capture modern pilot snapshots before downgrading their schema.

Native MWD acceptance remains **pending**. The maintainer instructed that game windows be left alone; no MWD was staged into or activated in a running client, and neither the lab host/save nor the separate launcher/client was restarted for this change. The Windows client guide contains the pending fitting, online capacity, active speed/signature, HUD, shutdown and restart checks. Automated results do not establish visible native acceptance.

The continuing scope now includes every tier of existing module families before additional families, with ship-type/group-restricted modules deferred until unrestricted modules are implemented. This supersedes the original Tech-I-only expansion scope; it does not claim that the remaining tier backfill or module families are complete.

## Fitting expansion milestone 8: passive tier backfill

The original 130-Tech-I gate is replaced by complete behavior validation across the existing 31 passive families. Of the **889 published profiles** in the unchanged build 3662168 catalog, **856 unrestricted static variants** now fit and apply their catalog modifiers. This includes Tech I/named, Tech II, storyline, faction, deadspace, officer and static limited variants. Tier labels do not supply invented bonuses or eligibility by themselves: the static officer expanded cargohold 93905 has catalog techLevel 5, and Frostline Omnivore 49792 has no techLevel; both have evaluable static effects and are admitted. Abyssal meta-group 15 remains excluded even when a mutated type retains an ordinary tech-level attribute.

The entire effect set still must use supported fitted/online phases and normalized modifiers. Ship-type/group-restricted profiles remain deferred. The 33 rejected published profiles are 15 Abyssal types (including one restricted assault variant), 11 other ship-restricted damage controls/energizers, six turret/missile upgrades with an additional OwnerRequiredSkillModifier drone bonus, and the active Breach Control. Those additional effects need their implementation; the tier expansion does not silently discard them. Market and manufacturing eligibility are unchanged, no equipment/skills/money are granted, and world version remains 31. This is progress on the expanded goal, not completion of all module tiers/families.

Higher-tier fitting uses the existing authoritative modifier graph, resource checks, required skills, fitted penalties, online state, compensation rules and native priming. No duplicate tier multiplier is added. The new fixture retains all 889 published profiles, their pinned attributes, 58 complete effect definitions and 126 attribute metadata records. The fixture loader can select the profiles needed by a test; the full cohort is loaded once for exhaustive eligibility, without loading every higher-tier item into unrelated tests.

Automated acceptance: tool/solution restore and build passed with zero warnings/errors; all **538 .NET tests** passed, both Python suites passed (3 catalog and 9 formatting-policy checks), and formatting verification passed. Focused regressions verify Tech II/Federation Navy/Cormack hybrid damage and cycle values; Tech II/Imperial Navy/Chelm heat-sink exclusion from hybrid guns; strongest-first stacking across Tech II/officer modules in either fitting order; Tech II/faction shield additions before hull skills and preservation of health; distinct Tech II/officer cargo capacity and offline penalties; deadspace compensation applied once; and Tech II/officer Damage Control remaining exempt from resistance stacking. The focused passive/equipment run passed all 31 tests, including the exhaustive 889-profile eligibility audit.

References remain the pinned build 3662168 client/types, typedogma, dogmaeffects and dogmaattributes. Graph evaluation and native wire formats retain the previously consulted Carbon Blue af0d65b and Destiny 27ee40b references; this change introduces no transport or serialization format. Native higher-tier acceptance is **pending**: no game-window input, host/client restart or running-save mutation was performed because the maintainer asked that game windows be left alone. The client guide records the pending higher-tier fitting, display, stacking, offline-state and preservation checks. Earlier Tech I native observations are retained as historical evidence, not substituted for these checks.

## Fitting expansion milestone 9: capacitor-booster tier backfill

All **43 published static group-76 variants** now fit, load and activate across Tech I/named, Tech II, storyline, faction and officer tiers. The previous meta-group-1/tech-1 gate is replaced by a complete catalog activation profile: effects 13/16/48/3002, with powerBooster (48) using active category 1, duration attribute 73 and warp-safe activation. The known category-5 duration-overload effect 3002 is retained in the definition without enabling overheating. Additional effects, unpublished or mutated profiles and ship restrictions are rejected before fitting. The original notes' overload-reference typo is corrected to 3002. No recipe, market, equipment, skill or wallet grants are added, and world version remains 31.

Magazine limits continue to use real volume rather than a tier shortcut. Small Capacitor Booster II (3568) requires Capacitor Systems Operation III, holds 15 m³ and cycles in 12,000 ms. Small Siesta (20555) uses 12 m³ / 13,500 ms; Dark Blood Small (14184) 12 m³ / 11,250 ms; Saddle Small (23807) 15 m³ / 13,750 ms; Usaras' Modified Small (85027) 12 m³ / 9,000 ms. One Cap Booster 25 (263) occupies 1 m³ and injects 25 GJ, exposing the volume differences directly. A 100-GJ charge still occupies 4 m³, so both the basic 12 m³ and Tech II 15 m³ small magazines hold three of those charges. Real charge consumption, clipping, reload, native magazine priming, paid stop and reconnect behavior retain the existing shared owners.

Automated acceptance: tool/solution restore and build passed with zero warnings/errors; all **550 .NET tests** passed, both Python suites passed (3 catalog and 9 formatting-policy checks), and formatting verification passed. The active-tier fixture currently contains the complete 43-profile cohort, four complete effect records and 17 attribute metadata records. Regressions verify every cohort member and available tier, five distinct volume/duration profiles, exact charge conservation and saved deadlines, no early duplicate injection, Tech II's level-III requirement before payment, restart without offline injection, and rejection of publication/mutation/restriction/extra-effect changes without moving the item. The focused ammunition/booster run passed all 54 tests.

References: unchanged build 3662168 type, effect and attribute records; the existing consulted Carbon Blue af0d65b / Destiny 27ee40b formats remain unchanged. Higher-tier native acceptance is **pending** under the maintainer's instruction to leave game windows alone. No running host/client was restarted or given new code, and no running save was mutated for this tier change. The prior Small Capacitor Booster I maintainer acceptance remains recorded separately; it does not establish the new tiers' visible values or cycle timing.

## Fitting expansion milestone 10: armor-repair and hardener tier backfill

The catalog gate now admits all **101 unrestricted static armor repairers**, **103 shield hardeners** and **148 armor hardeners** published in build 3662168. The repair cohort spans civilian, Tech I/named, Tech II, storyline, faction, deadspace and officer profiles; the hardener cohorts retain the available tiers and civilian shield profiles. Four published Abyssal repairer types remain rejected until per-item mutations are represented. Ship-type/group restrictions, unpublished profiles, unexpected additional effects and mutation metadata never grant tier eligibility. Normal fitting budgets and the actual module's required skills still apply. There are no grants, market/industry changes or world schema migration; version stays 31.

Armor repair validates the complete 11/16/27/3200 profile. Effect 27 is active, warp-safe and uses discharge attribute 6 and duration 73; its known overload effect remains inactive. Small Armor Repairer II (1183) requires Repair Systems III and Mechanics III and pays 40 GJ for 92 HP after a base 6-second cycle. At Repair Systems III it completes after 5,100 ms. Domination Small (13962) pays 36 GJ for 83 HP; Coreli A-Type Small (19015) 40 GJ for 120 HP; Asine's Modified Small (84970) 40 GJ for 130 HP; Makra's Modified Small (84971) 45 GJ for 145 HP. Harmony Small (22887) uses 40 GJ / 104 HP and a base 6,750 ms, yielding 5,737.5 ms at level III. The saved completion retains its exact tick deadline, pays once and clips healing to missing armor without repairing hull or reviving a destroyed ship.

Capital Repair Systems (21803, rank 8) now participates in the existing skill modifier graph and native brain. Pinned effect 216 multiplies its durationBonus (312) by skillLevel (280); effect 1635 applies it only to modules requiring 21803. Ordinary Repair Systems uses effect 272's required-skill selector 3393, so both trained skills do not double-reduce a capital repairer's cycle. Capital Armor Repairer II (41500) retains 2,880 GJ, 11,520 HP, base 30 seconds and Capital Repair Systems IV. At level IV the paid cycle is 24 seconds. The capital regression uses explicitly artificial CPU/power/capacitor budgets to isolate module/skill behavior; it is not evidence that a real Ibis can fit this module.

Hardeners validate their complete four-effect profiles and warp-safe active effects 5230/5231, with the existing four ship resonance modifiers and paid start. Tier labels never replace the catalog values: shield II gives 55% for 20 GJ / 10 seconds; Dread Guristas EM 56.24% for 20 GJ / 15 seconds; Pith X-Type EM 63.5% for 20 GJ / 12 seconds; Estamel EM 64% for 20 GJ / 12 seconds. Armor II gives 55% for 30 GJ / 20 seconds; Domination EM 55% for 10 GJ / 24 seconds; Core X-Type EM 62.88% for 46 GJ / 20 seconds; Chelm EM 64% for 46 GJ / 20 seconds. Different tiers share strongest-first stacking order regardless of fitting/activation order. Active bonuses remain excluded from passive compensation; ordinary Damage Control remains exempt from their stacking penalty. Manual paid stop, failed repeat, warp-safe use, cancellation and connection/restart cleanup keep their existing shared owner.

Automated acceptance: tool/solution restore and build passed with zero warnings/errors; all **579 .NET tests** passed, both Python suites passed (3 catalog and 9 formatting-policy checks), and formatting verification passed. The expanded active-tier fixture retains 399 published module profiles plus Capital Repair Systems, 17 complete effect records and 44 attribute metadata definitions. The older minimal armor-effect fixture now retains the full pinned fields needed to validate effect 27. Regressions cover every published cohort member, four Abyssal rejections, six distinct repair profiles and exact/end-only completion, capital skill separation/native brain/payment/clipping, nine actual resistance/payment profiles, cross-tier stacking with Damage Control in either order, higher skill rejection before payment, unsupported profile rejection, and restart retaining one paid repair while clearing live hardening without a refund. The repair/ammunition focused run passed 105 tests; the final tier-specific run passed all 29 tests after adding the six profile-rejection cases.

References: unchanged build 3662168 type/attribute/effect records, especially 27/216/272/1635/5230/5231. Blue/Destiny formats retain the consulted Carbon Blue af0d65b / Destiny 27ee40b revisions; no wire format is changed. Higher-tier native acceptance is **pending** because the maintainer asked that game windows be left alone. No client input, host/client restart, deployment into the running host or running-save edit was performed. Earlier Tech I live observations remain historical evidence; the client guide lists the pending tier comparisons and shutdown/restart checks.

## Fitting expansion milestone 11: shield-booster tier validation and skill ownership

The normal shield-booster catalog boundary now validates all **89 unrestricted static profiles** among the 94 published group-40 definitions: civilian, Tech I/named, Tech II, storyline, faction, deadspace and officer. The five Abyssal types (small through capital) remain rejected even when a mutated type retains an ordinary tech-level attribute. Profiles require the complete 4/13/16/3201 effect set, with shieldBoosting (4) active, warp-safe and using discharge 6/duration 73. The known overload effect stays inactive. Extra effects, mutations and ship restrictions cannot activate through an already stored fitted item. No market/industry eligibility is broadened, no grants are added and world version remains 31.

Shield Compensation (21059) and Capital Shield Operation (21802) now use the existing typed modifier graph and native brain. Effect 1499 scales shieldBoostCapacitorBonus (851) by the trained level; effect 1500 selects modules requiring Shield Operation (3416), while 1634 selects those requiring Capital Shield Operation (21802). This replaces the old blanket group-40 adjustment, which incorrectly applied ordinary compensation to capital boosters and omitted the capital skill. The shared graph owns payment, module priming and native skill effects, preventing a second manual reduction. Unfitted items retain their base attributes because these are ship-location modifiers.

Small Shield Booster II (400) retains 35 HP / 20 GJ / 2 seconds and requires Shield Operation III. Domination Small (13952) uses 28 HP / 16 GJ / 1.6 seconds; Small Settler (20617) 28 HP / 20 GJ / 2 seconds; Pithi A-Type Small (19179) 76 HP / 20 GJ / 2 seconds; Gistii A-Type Small (19173) 57 HP / 13 GJ / 2 seconds; Ramaku's Modified Small (84998) 66 HP / 14 GJ / 2 seconds; Panola's Modified Small (84999) 86 HP / 20 GJ / 2 seconds. Shield Compensation III applies a single 0.94 cost factor. Capital Shield Booster II (41507) uses 8,640 HP and base 2,880 GJ / 10 seconds; Capital Shield Operation IV reduces cost to 2,649.6 GJ even when ordinary Compensation V is also trained. Its regression uses explicitly artificial fitting/capacitor budgets, not a real Ibis fit. Healing is immediate, clips to missing shields and never repairs armor/hull or refunds wasted gain. Paid intervals and cooldown/reconnect behavior retain the existing controller.

Automated acceptance: tool/solution restore and build passed with zero warnings/errors; all **593 .NET tests** passed, both Python suites passed (3 catalog and 9 formatting-policy checks), and formatting verification passed. The active fixture now retains 493 published module profiles and three skills, 22 complete effect definitions and 47 attribute metadata records. Legacy shield/industry fixtures load the complete pinned metadata without overwriting their artificial attribute budgets. The original base shield-effect fixture is aligned with the complete pinned profile. Existing shield/equipment/industry checks passed all 50 tests. Fourteen new regressions cover exhaustive eligibility, five mutation rejections, seven tier-specific amounts/cycles/payments, ordinary/capital selector separation and native brain, module attribute consistency, amplification/clipping, skill rejection, restart without free boosting and unsupported stored-profile rejection.

References: unchanged build 3662168 type/effect/attribute records, particularly 4/1499/1500/1634/3201. Existing consulted Carbon Blue af0d65b and Destiny 27ee40b wire formats are unchanged. Higher-tier native acceptance remains **pending** under the maintainer's instruction to leave game windows alone. No client input, running host/client restart, deployment or running-save mutation occurred. The client guide records the pending tooltip, expenditure, amplification, shutdown and restart comparisons.

The wider goal remains open. A read-only inventory of published category-7 types in the same pinned catalog found 3,984 types in 153 groups. Classifying positive canFitShipGroup/canFitShipType restrictions first gives 283 ship-restricted types; among the rest, 79 have Abyssal meta-group 15 and 3,622 are unrestricted static types across 118 groups. These are scope counts, not support or acceptance claims. The implemented cohorts above cover only part of that inventory. Remaining unrestricted groups, existing-family backfills and mutation behavior precede ship-restricted work.

## Fitting expansion milestone 12: afterburner tier validation

All **64 unrestricted static afterburner profiles** now have a complete catalog boundary across Tech I/named, Tech II, storyline, faction, deadspace and officer tiers. The pinned catalog has 74 published afterburners in group 46: the remaining six have explicit ship-group restrictions, and four are Abyssal types needing per-item mutation attributes. They are rejected before fitting and cannot activate through a previously stored item. This preserves the maintainer's unrestricted-first ordering. Module group alone cannot admit an unsupported extra effect. Manufacturing eligibility, market offers, equipment, skills and money remain unchanged; world version stays 31.

The complete afterburner profile is 13/16/3175/6731. Effect 6731 is active, not warp-safe and uses capacitorNeed (6) and duration (73); its known speed-overload effect remains inactive. Flight keeps the pinned propulsionModules.Afterburner rule that adds mass before applying speedFactor * thrust / resulting mass. Skill selection still uses each module's actual required skill or group. Navigation applies to normal hull speed, Afterburner to ordinary cycle/cost, Fuel Conservation to afterburner cost, and Acceleration Control to propulsion speed factor. High Speed Maneuvering is confined to MWD-required modules and does not grant an afterburner discount. Afterburners add neither the MWD online capacitor-capacity penalty nor its active signature bloom.

1MN Afterburner II (438) requires Afterburner IV and has base 135% speed factor / 22 GJ. Domination 1MN (14110) uses 145% / 18 GJ; Gistii A-Type 1MN (18670) 160% / 18 GJ; Analog Booster 1MN (21470) 135% / 15 GJ; Asine's Modified 1MN (84966) 165% / 18 GJ; Usaras' Modified 1MN (85025) 170% / 24 GJ; True Sansha 1MN (85031) 147.5% / 18 GJ. These small variants have 1,500,000 thrust, 500,000 kg added mass and base 10-second cycles. At Afterburner IV/Fuel Conservation III/Acceleration Control II, the cycle is 8 seconds, cost is base * 0.6 * 0.7, and speed factor is base * 1.1. Each paid repeat keeps one flight bonus and a continuous HUD effect; a manual stop finishes its paid interval. Existing warp, docking, loss and disconnect ownership is unchanged.

Automated acceptance: tool/solution restore and build passed with zero warnings/errors; all **606 .NET tests** passed, both Python suites passed (3 catalog and 9 formatting-policy checks), and formatting verification passed. The active fixture now includes 640 published module definitions and eight skill definitions, with 36 complete effects and 70 attribute metadata records. Legacy propulsion/industry fixtures load pinned metadata while retaining their artificial attribute budgets. Thirteen new cases audit all 74 published profiles, validate mass/thrust on every admitted size, exercise seven higher-tier payments/speeds without MWD penalties, compare native skill effects, check stable repeats/paid shutdown, enforce Tech II's level-IV requirement, preserve cooldown on restart and reject unsupported stored effect/mutation/restriction profiles without paying or applying a live bonus. The propulsion/industry focused run passed all 63 tests.

References: unchanged build 3662168 catalog and the previously inspected staged propulsionModules.Afterburner implementation. Consulted Carbon Blue af0d65b / Destiny 27ee40b formats remain unchanged. Higher-tier native acceptance is **pending** under the instruction to leave game windows alone. No game input, running-save change, client/host restart or deployment into the running host was performed. The client guide lists the pending native tier, tooltip, speed, HUD and restart comparisons.

## Fitting expansion milestone 13: ordinary ore-laser tiers, residue and rounding

The existing mining family now validates all **10 published ordinary ore-laser profiles** in group 54, including civilian, Tech I/named, Tech II, storyline, ORE faction and the static Habitat profile without a meta-group value. The group contains 18 published definitions: two deep-core variants still need Mercoxit cloud hazards, three static ice variants explicitly require particular ships, and three Abyssal variants need per-item mutation attributes. Those eight profiles are rejected during fitting and activation through stored items. Deep-core work remains part of the unrestricted backlog; ice work follows the maintainer's unrestricted-first ordering. No officer or deadspace ore-laser tiers exist in this pinned cohort.

Effect 67 must be targeted, not warp-safe and use maxRange (54), capacitorNeed (6) and duration (73). Its complete profile is 12/16/42/67 with no additional modifiers. Actual skills, rack, hardpoints, CPU and grid still gate fitting. Activation no longer adds a corvette/Venture-only whitelist to unrestricted equipment. Ordinary ore groups have an explicit typed resource boundary; ice, gas, Mercoxit, decorative and non-interactable rocks cannot pay or produce ore through this path. Destroyed ships cannot start or settle a cycle. This does not expand hull assembly or implement bonuses for every hull.

Pinned profiles include Miner II (482): 12 km / 15 seconds / 15 m³ / 18 GJ / Mining IV; EP-S Gaussian Scoped (5239): 16 km / 15 seconds / 13 m³ / 5 GJ; Gallente (21841): 10 km / 15 seconds / 12 m³ / 2 GJ; Habitat (22921): 12 km / 15 seconds / 14 m³ / 5 GJ; and ORE Miner (28750): 16 km / 15 seconds / 21 m³ / 18 GJ. Mining, Astrogeology, critical skills, supported Venture bonuses and fitted mining upgrades retain their existing ownership. New tiers do not invent manufacturing recipes or grants. World version remains 31.

Mining waste probability (3154) is a percentage: Miner II is 34%, Gallente is 20%, and the other ordinary profiles are 0%. Their waste-volume multiplier (3153) is catalog-driven. Typed cycle inputs supply independent probability and rounding rolls to pure gameplay rules. Cargo bounds the planned base yield; a residue success removes its bounded amount from the deposit before extraction, and a completed-cycle critical success adds bonus cargo without consuming the deposit or increasing residue. Partial manual stops prorate yield and residue but cannot crit. Base yield, bonus and residue use stochastic rounding independently, with floating-point noise suppressed at integer boundaries. Cargo additions and both deposit reductions commit together, including residue-only depletion with no cargo row.

Source references: unchanged build 3662168 catalog, plus inert code-object inspection of the staged `notifications/client/oreMinedNotificationAdapter.pyj` and `mining/client/asteroid_scanning_service.pyj` in code.ccp (SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`). `quantity_removed` means extracted base ore; the native scanner separately adds `amountWasted` when subtracting from its estimate. Including residue in both would double its visible depletion. `quantity_added` includes critical ore, while `amountCritBonus` stays separate. Existing effects.Laser and consulted Carbon Blue af0d65b / Destiny 27ee40b transport/FX formats are unchanged.

[CCP's Catalyst notes](https://www.eveonline.com/news/view/catalyst-expansion-notes) specify stochastic rounding and critical bonus ore independent of asteroid contents. The residue-first exhaustion rule follows [CCP Swift's design-team clarification](https://forums.eveonline.com/t/from-extraction-to-production/336331/1015). That clarification predates this client; exact residue ordering at exhaustion and cargo clipping still need native comparison. Current probabilities come from the pinned catalog, not the earlier pre-release balance table.

Automated acceptance: tool/solution restore and build passed with zero warnings/errors; all **642 .NET tests** passed, both Python suites passed (3 catalog and 9 formatting-policy checks), and formatting verification passed. The focused mining run passed all **59 tests**. The expanded active fixture contains 658 published module profiles and 13 skill definitions, 47 effects and 84 attribute metadata records; existing active-family definitions and metadata are unchanged. Older minimal mining fixtures now include the targeted effect contract while preserving their artificial values. The 36 new cases audit all 18 profiles, every admitted tier's payment/range/cycle/yield, residue thresholds, stochastic expectations, independent bonus/residue rounding, cargo bounds, zero-yield depletion, persistence/replay rejection, invalid inputs/resources, unrestricted hull activation, destroyed ships and unsupported stored profiles.

Higher-tier native acceptance remains **pending** under the explicit instruction to leave game windows alone. No game input, running-save mutation, deployment or host/client restart occurred. The broader fitting/module goal remains open, including both deep-core lasers, hybrid tier backfills, remaining unrestricted families, instance mutations and subsequent ship-restricted work.

## Fitting expansion milestone 14: hybrid turret and charge tiers

The published group-74 cohort contains **223 hybrid turrets**. All **216 unrestricted profiles** now pass the complete fitting/firing boundary: small, medium, large and capital weapons across Tech I/named, Tech II, storyline, faction and officer tiers, including all three polarized blasters. The seven profiles with explicit positive ship restrictions remain deferred under the maintainer's ordering. This cohort has no published deadspace or Abyssal variants; defensive mutation/unknown-effect checks also reject synthetic or changed stored profiles. Capital weapons without ship restrictions still need their real fitting resources and skills. No hull assembly, manufacturing, grants or market policy is expanded; world version remains 31.

Each turret must have 12/16/34/42 and exactly one known overload effect (3001 or 3025); polarized variants additionally have the complete paired 5994/5995 overrides. Effect 34 is targeted, not warp-safe and uses duration 51, capacitor 6, range 54, falloff 158 and tracking 160. Overload remains inactive. Fitting, loading and firing all revalidate the supported profile, including an item already saved in a fitted slot. Destroyed hull checks, transactional ammunition/capacitor/cooldown/NPC updates, the existing hit-quality model and continuous HUD effect ownership apply to every admitted size.

All **224 published hybrid charges** are supported: 208 ordinary/faction group-85 profiles, eight advanced railgun group-373 charges and eight advanced blaster group-377 charges. Loading and firing require matching size and either chargeGroup1 (604) or chargeGroup2 (605). This follows the actual catalog rather than assuming advanced ammunition requires a Tech II gun: several faction, officer and storyline guns also advertise a secondary advanced group. Ammunition skill requirements are checked on load and again on fire, independently of the gun's requirements. A wrong group/size or unsupported charge effect cannot pay, move a stack, consume a round or damage a target.

Charge effects 596/599/600/804 multiply optimal range, falloff, tracking and capacitor respectively, using source attributes 120/517/244/317 and their pinned defaults. Effect 1173 uses hidden source 779 to modify sentry/NPC orbit range (416), whose default is 500 m; it does not replace player turret optimal range. Void S retains its 0.75 optimal / 0.5 falloff / 0.75 tracking / +25% capacitor changes. Spike S retains 1.8 optimal and 0.25 tracking; Javelin S uses 0.25 optimal and 1.25 tracking. Missing identity multipliers do not zero other attributes. Real magazine volume, partial unloads, paid reload/cycle deadlines and per-shot charge-rate consumption remain shared across all sizes.

Small/Medium/Large/Capital Hybrid Turret each grant 5% damage per level only to modules requiring that skill. Matching railgun/blaster specializations grant 2% per level only to guns requiring that specialization; loading advanced ammo into an eligible faction gun does not invent a specialization bonus on the gun. All eight specialization types are represented, including capital. Generic gunnery selectors remain required-skill/group based, and the native brain uses the same table. The existing rookie hybrid optimal bonus is confined to Small Hybrid Turret selectors. Other hull-specific weapon traits remain separate work. Heat sinks continue to affect energy weapons only.

The polarized profiles require post-assignment operation **7**. Re-inspection of build 3662168's inert `dogma/const.pyj` confirms its position after ordinary multipliers and percent modifiers. `dogma/attributes/attribute.pyj`, `Attribute.Update` lines 362–376, clamps both the base and final modified value. The graph previously performed only the first clamp; it now implements final clamping and post-assignment. Polarized shield/armor source 1978 assigns 100 and hull source 1979 assigns 1; the catalog resonance ceilings then clamp all twelve to 1, meaning zero resistance. Damage Control, active hardeners and corvette resistance roles cannot survive that final override. Fitted phase-0 penalties remain while offline. Corvette role resistance bonuses now live in the shared graph before the override instead of being applied again afterward. Unfitting removes the override without healing saved damage.

Representative pinned values: 125mm Railgun II is 2.64 damage multiplier / 3.25 seconds / 1.505 GJ and requires Small Hybrid V plus Small Railgun Specialization I. Shadow Serpentis 200mm is 3.16 / 4.455 seconds / 3.612 GJ; Asine's Light Neutron is 5.145 / 3.5 seconds / 1.4161 GJ. 425mm Railgun II is 3.63 / 8.129 seconds / 21 GJ. Dual 1000mm Railgun II is 8.16756534 / 20 seconds / 300 GJ; Ion Siege Blaster II is 6.125625 / 10 seconds / 100 GJ. At Gunnery V/Rapid Firing V, cycles use 0.9 * 0.8; Controlled Bursts V applies 0.75 before the charge's cost modifier. The existing industry product boundary explicitly retains small Tech I hybrids while fitting expands.

Automated acceptance: tool/solution restore and build passed with zero warnings/errors; all **674 .NET tests** passed, both Python suites passed (3 catalog and 9 formatting-policy checks), and formatting verification passed. The focused hybrid/graph run passed **34 tests**. The 32 new cases cover the tier expansion and attribute corrections; existing ammunition, combat, fitting, industry, mining and other feature tests passed in the final full suite. The dedicated fixture includes 223 turret profiles, 224 charge profiles, 19 skills, 43 effects and 82 attribute definitions including transitive bounds. Legacy fixtures retain artificial attributes while loading complete effect metadata. Exhaustive eligibility, twelve representative paid shots across all sizes/tiers, magazine capacities/reload persistence, group/size rollback, module/ammo skill gates, native brain selectors, polarized offline/online restoration and stored-profile rejection have automated coverage. Larger-weapon shot fixtures explicitly use artificial fitting/capacitor budgets and establish no real Ibis fitting claim.

References: pinned build 3662168 type/effect/attribute records and inert dogma code-object inspection in code.ccp, SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. Existing consulted Carbon Blue af0d65b / Destiny 27ee40b formats and projectile FX are unchanged. The user-directed game-window hold remains in force: no client input, host/client restart, deployment or running-save change occurred. Tooltip/defense, advanced charge effects, actual resource expenditure and native HUD acceptance remain **pending**.

At this checkpoint deep-core hazards, new weapon/module families, outstanding mixed/drone effects and per-item mutations
remained open. The later [Mercoxit mining pollution clouds](industry.md#mercoxit-mining-pollution-clouds) record covers
the pinned hazard, paid-cycle trigger, damage, lifetime and native visibility.

## Fitting expansion milestone 15: projectile turrets and ammunition

The pinned group-55 cohort contains **167 published projectile turrets**. All **160 unrestricted profiles** now fit and fire through the shared ammunition-fed turret path: small, medium, large and capital autocannons/artillery across Tech I/named, Tech II, storyline, faction and officer variants, including all three polarized autocannons. Seven explicit ship-restricted profiles remain deferred. No published deadspace or Abyssal projectile profile occurs in this cohort. Synthetic mutations, unknown effects and changed default firing modes are rejected even through already stored fittings. No market policy, manufacturing product scope or world schema changes; world version remains 31.

Hybrid-specific helpers were generalized into typed turret rules and catalog adapters. Both families use default `projectileFired` effect 34 with the existing wire/FX path, real magazines, reload and paid-cycle cooldowns. Projectile weapons retain **zero capacitor need**, including at empty capacitor, and still consume charge-rate ammunition on misses. Magazine capacity comes from catalog volume: 125mm Gatling I with small charges holds 200; Dual 180mm I with medium charges 200; 1200mm Artillery II with large charges 40; Hexa 2500mm II with XL charges 80. All use ten-second reloads. Hybrid reloads retain their own five-second values.

All **144 published projectile charge profiles** are supported: 128 ordinary/faction group-83 types and eight each in advanced autocannon group 372 and artillery group 376. Catalog chargeGroup1/2 and exact size determine compatibility, including eligible faction/storyline/officer guns with advanced groups. The shared adapter validates the complete expected fitted effect set for each charge group, including optional capacitor modifiers on applicable hybrid charges. Missing or extra effects cannot be loaded or fired. Ordinary projectile charges use 596/600/1173; advanced projectile charges also use falloff effect 599. Four damage components, range, tracking and falloff retain each charge's real values. Hail S uses 0.5 optimal, 0.75 tracking and 0.75 falloff; Quake S uses 0.25 optimal and 1.25 tracking.

Small/Medium/Large/Capital Projectile Turret each grant 5% damage per level only to modules requiring that size skill. Eight autocannon/artillery specialization skills grant 2% per level only to guns requiring the corresponding specialization. Surgical Strike selects projectile group 55 as well as the existing supported turret groups; generic gunnery cycle/range/tracking/falloff selectors retain their own ownership. Loading advanced ammunition requires its specialization independently of the gun and firing rechecks it. Reaper's existing catalog role source `rookieSPTDamageBonus` (1836) supplies 10% damage only to Small Projectile Turret selectors; Ibis's small-hybrid optimal bonus cannot leak into projectile guns. This adds that weapon-role calculation without claiming complete Reaper hull behavior.

Gyrostabilizers now affect an operational projectile weapon path. Their damage/cycle modifiers retain strongest-first stacking penalties: the second and third factors are approximately 0.8691199808003975 and 0.5705831435105602. Heat sinks and magnetic field stabilizers remain confined to their respective other weapon groups. Polarized autocannons reuse the final resistance overrides and catalog ceilings implemented for hybrid polarized weapons, including offline fitted penalties and restoration after unfitting. They do not heal saved damage.

The full projectile effect profile also contains legacy fitted derivations 253/254 and non-default targeted effect 263 (`barrage`). The catalog boundary checks those records and requires effect 34 as the unique default. Derived attributes 326/328 are calculated from the final skilled/fitted damage multiplier and falloff, with mutators 324/325; these stay distinct from advanced Barrage ammunition. A separate legacy barrage activation is not routed. Overload and that alternate activation remain explicit future work. The pure graph now supports pre-assignment -1 with an explicit native operator order; enumeration's unsigned sorting would place -1 last. This ordering is covered by a calculation whose correct result depends on pre-assignment preceding addition and percentages.

Client module priming now dispatches projectile group 55 to the authoritative combat attribute calculator, alongside hybrid group 74. It includes loaded charge modifiers, earned skill effects, legacy derived attributes and the paid reload deadline rather than returning only base fitting attributes. A scoped protocol regression checks the precise 125mm Gatling II/Hail readout: 3.6073125 damage multiplier, 2,268 ms cycle, 528 m optimal, 359.6625 tracking and 3,386.25 m falloff at the fixture's specified skills. The native brain advertises the same required-skill selectors. Existing HUD repeat ownership and paid shutdown are retained.

Automated acceptance: tool/solution restore and build passed with zero warnings/errors; all **717 .NET tests** passed, both Python suites passed (3 catalog and 9 formatting-policy checks), and formatting verification passed. The 43 new cases include the projectile family, native module priming and pre-assignment ordering; existing hybrid, ammunition, fitting, industry, mining, combat and other paths passed in the final full suite. The projectile fixture has 167 turret profiles, 144 charges, 31 combat skills, 57 effects and 86 attribute metadata definitions. The hybrid fixture adds the 12 shared projectile skill definitions/effects while retaining its existing gun/charge definitions; it now has 478 total definitions, 55 effects and 82 attribute definitions. Coverage audits every profile/charge, fourteen representative paid shots across sizes/tiers, empty-capacitor misses, magazine volume/reload/restart conservation, group/size/skill rejection, specialization brain selectors, all three polarized profiles, gyrostabilizer diminishing returns/family isolation, role/legacy derivations, native module priming and unsupported stored profiles. Larger-gun fixtures use explicitly artificial CPU/grid/capacitor budgets and establish no real corvette fitting claim.

References: unchanged build 3662168 catalog type/effect/attribute records, particularly 34/253/254/263/5994/5995 and the projectile skill effects. The staged `eve/client/script/environment/effects/turrets.pyj` was inspected as inert code objects. The code.ccp SHA-256 remains `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. Consulted Carbon Blue af0d65b / Destiny 27ee40b transport/simulation formats are unchanged. No game input, host/client restart, deployment or running-save change occurred. Native module readouts, charge effects, expenditure, polarized defenses and HUD acceptance remain **pending** under the explicit instruction to leave game windows alone. The overall module goal remains open, including energy weapons and crystal wear, other unrestricted families, deep-core hazards, mutations, overload and later ship-restricted work.

## Fitting expansion milestone 16: energy turrets and persistent frequency crystals

Build 3662168 contains **216 published group-53 energy weapons**. The **204 functional unrestricted profiles** now fit and fire: small, medium, large and capital beam/pulse weapons across Tech I/named, Tech II, storyline, faction and officer variants, including three polarized pulse lasers. Eight explicit ship-restricted entries remain deferred. Lux Kontos 34580, Lux Xiphos 47446, Lux Ballistra 88348 and Lux Kopis 88349 have no normal fitting/firing dogma definitions and remain unavailable; publication alone does not establish a usable module. No published deadspace/Abyssal energy profile occurs in this cohort. Changed mutation, ship-restriction and additional firing-effect profiles are rejected at the authoritative fitting/firing boundary. No market policy, inventory grants or manufacturing product rules were changed.

Ordinary energy weapons use default **10 / targetAttack / effects.Laser**, with cycle 51, range 54, tracking 160, falloff 158 and capacitor 6. This shares the native laser activation/FX with the starter Civilian Gatling Railgun, whose built-in charge exception remains intact. The typed activation/effect names now describe laser firing rather than assuming effect 10 only belongs to civilian equipment. Energy weapons require a real loaded crystal. Their catalog reload value **1795 = 0.01 ms** is retained as a saved 100-FILETIME-tick deadline; it is not replaced with a hybrid/projectile reload. Only one crystal is loaded per weapon, with catalog volume and capacity still enforced. Dual Afocal Light Laser I 6633 also retains a non-default legacy barrage effect 263, validated as metadata while only its default laser firing is routed; alternate barrage activation remains pending. Paid cycle/reload cooldowns and stable repeated HUD effects use the existing owners.

All **200 published frequency crystals** are validated against their complete fitted-effect profiles: 184 ordinary/faction group 86 (596/804/1173), eight advanced beam group 374 (596/599/600/1173), and eight advanced pulse group 375 (those four plus 804). Exact charge size and the weapon's chargeGroup1/2 determine compatibility; eligible faction/officer weapons can use advanced crystals when their catalog allows it. Charge specialization requirements are checked during loading and again during firing. Scorch S uses its actual 1.4 optimal and 0.75 tracking multipliers, retaining hidden 1.5 entity fly-range separately. Gleam S uses 0.25 optimal and 1.25 tracking. Swaps notify range, tracking, falloff, capacitor and reload attributes.

Small/Medium/Large/Capital Energy Turret grant 5% damage per trained level only to their required-skill selectors. Eight beam/pulse specializations grant 2% per level only to weapons requiring the specific skill; loading advanced crystals does not grant a specialization damage bonus to an otherwise ineligible faction gun. Generic Gunnery, Rapid Firing, Controlled Bursts, Sharpshooter, Motion Prediction, Trajectory Analysis and group-selected Surgical Strike apply once. The native pilot brain uses the same typed skill modifiers. Impairor role attributes 1822 (-20% capacitor) and 1823 (+10% damage), from catalog effects 4990/4991, apply only to Small Energy Turret selectors. This implements those weapon role inputs without claiming complete Impairor hull behavior. Heat sinks modify operational energy guns with the existing strongest-first stacking penalties; magnetic field stabilizers and gyrostabilizers do not. Polarized lasers retain the fitted resistance overrides, including while offline.

Crystal condition is separate from ammunition quantity. Catalog **783 crystalVolatilityChance** is a probability, **784 crystalVolatilityDamage** is HP per wear event and **786 crystalsGetDamaged** enables wear; HP is attribute 9. Ordinary Tech I crystals have flag 0 and never wear. Faction crystals have flag 1, chance 1 and damage 0.00025, lasting 4,000 paid shots from pristine HP 1. Tech II crystals have chance 0.1 and damage 0.01; a draw below 0.1 causes wear. Independent server randomness supplies wear draws; pure rules accept explicit draws for deterministic boundary tests. Decimal accumulation prevents floating-point drift from granting a nominal extra shot. Misses still use and can break crystals. Failed activation rolls back resources, condition, damage and deadlines. A breaking crystal pays and resolves its final shot, is removed atomically, and prevents another shot until reloaded.

**World version 32** adds zero-default CrystalDamage to owned items without granting inventory or resetting resources. Loaded wearable crystals are individual singleton items. Unloading, same-type crystal swaps, cargo/hangar moves, unfit and restart retain the individual ID and wear instead of merging with fresh stacks. Existing wreck movement retains the owned row. Native magazine primes and damage notifications carry attribute 3 on the existing charge sublocation; quantity becomes zero when a crystal breaks. Saved worn items expose their condition in the typed inventory model and owned loose crystals answer ItemGetInfo in current cargo or the docked station hangar. This is crystal condition only; module overheating and module repair remain future work.

Pinned client evidence: inert marshal/code-object inspection of `shipModuleButton/moduleButtonTooltip.pyj` shows `GetCrystalDamage` calls `GetAccurateAttributeValue(chargeInfoItem.itemID, const.attributeDamage)`, and `GetChargeText` displays crystal damage as a percentage. `shipmodulebutton.pyj` hides the ordinary quantity label for crystal groups. No game Python was imported or executed. Archive SHA-256 remains **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. The [Carbon Blue source](https://github.com/carbonengine/blue/tree/af0d65b29f951260ea09140ca11adf5d40566997) was consulted again; existing Blue/DBRow and Destiny FX formats remain unchanged (Destiny revision 27ee40b38a563d29054b32f64c3ebc87fabaec1f). Wear values come from the exact pinned catalog, rather than current balance documentation.

Automated acceptance: tool/solution restore and build passed with zero warnings/errors; all **759 .NET tests** passed in 11 minutes 8 seconds, both Python suites passed (3 catalog and 9 formatting-policy checks), and formatting verification passed across 322 files. The 42 new energy cases passed alongside the existing fitting, ammunition, combat, mining, propulsion, repair, inventory, industry and migration regressions. The isolated energy fixture contains 216 weapons, 200 crystals, 43 combat skills, 68 effects and 86 attribute metadata definitions. The hybrid and projectile tier fixtures also now contain all 43 shared combat skills (490 and 354 total type definitions respectively); comparison against their prior JSON preserved every existing weapon, charge and metadata record. This keeps their restart checks valid when training the expanded combat-skill enum. Tests exercise every functional profile, negative controls, representative shots across sizes/tiers, real crystal modifiers/capacitor payments, wear boundaries and 4,000-shot faction lifetime, last-shot destruction, independent miss wear, saved identity, failed transactions, native primes, skills, stacking and schema migration. Large/capital shot fixtures deliberately increase an Ibis's resource budgets; they do not establish a valid real corvette fit.

Native acceptance remains **pending** because the maintainer requested leaving game windows alone. No client window was controlled, running host restarted, normal save changed or deployment made. Laser FX, crystal tooltip wear, swap timing, break feedback and repeated HUD rings still need a copied-save client check when testing resumes.

## Fitting expansion milestone 17: local hull repairers across tiers

All **25 published group-63 Hull Repair Unit profiles** in build 3662168 are unrestricted and now supported: 18 Tech I/named, four Tech II and three storyline profiles across small, medium, large and capital sizes. This cohort contains no published faction, deadspace, officer or Abyssal profiles. Synthetic ship restrictions and mutations are rejected. Hull repairers use medium-power effect 13, online effect 16, default **26 / structureRepair / effects.StructureRepair**, and overload-duration effect 3002. The catalog adapter validates the complete fitting/default/effect profile and rejects malformed amount/duration/cost inputs. No market policy, inventory grants or manufacturing product rules changed.

Hull repair amount is **attribute 83**, separate from armor amount 84. Small Hull Repairer I 524 repairs 25 HP for 30 GJ over 30 seconds; Small Hull Repairer II 2355 repairs 30 HP for 30 GJ over 24 seconds. Small Inefficient 5693 uses 30 HP / 24 seconds at lower CPU; Small Integrative 21504 uses 45 HP / 20 seconds. Medium/large profiles retain their own fitting, amount, cost and duration. Capital Hull Repairer I 41511 uses 1,800 HP / 720 GJ / 60 seconds, Capital Hull Repairer II 41514 uses 2,160 HP / 864 GJ / 60 seconds, and capital Enduring 41512 and Compact 41513 use 1,980 HP with their distinct costs. Tests deliberately increase an Ibis's budgets for large/capital rules; they do not establish a real corvette fit.

Repair Systems 3393 effect 272 applies -5% duration per level through required-skill selector 3393. Capital Repair Systems 21803 effect 1635 applies -5% per level to selector 21803. Capital **hull** repairers require both, so both apply once: V/IV gives 60,000 × 0.75 × 0.8 = **36,000 ms**. Ordinary hull repairers receive only Repair Systems. Existing capital **armor** repairers retain their separate capital-only selector. Native skill brain effects and module primes match the authoritative calculation. Decimal conversion to FILETIME ticks prevents a binary artifact from adding an extra 100 ns tick while preserving legitimate fractional milliseconds.

Armor-specific schedule/controller/contact types were generalized into typed local-repair models carrying **RepairLayer.Armor/Hull**. Gameplay owns validated cycles, deadline conversion and layer-specific clamped health results. Persistence checks ownership, active ship, online singleton, correct rack/group, complete fitting profile, skills, health, resources and paid cooldown before committing the schedule and capacitor payment together. The scoped controller remains the single activation/repeat owner. Duplicate activation cannot buy a second cycle; the other layer's activation/deactivation effect is rejected. Armor call defaults and native armor wire names remain unchanged.

Repairs resolve at the end of the paid cycle. Multiple repairers add independent completions rather than sharing a passive stacking penalty. Excess repair is discarded without a capacitor refund. Settlement writes only the repaired layer, including when another layer's saved damage exceeds its current maximum, and leaves destroyed hull damage untouched. Manual stop finishes the paid cycle; docking/disconnect stop repeats, and restart restores at most that one payment without offline repeats. Warp remains safe for this catalog effect. Moving the module to another ship retains its deadline: a due old-ship repair settles on the original hull before a new cycle can start, preventing duplicate pending module keys or transferring repair to the new ship.

**World version 33** adds a zero-default Layer column to the historical WorldArmorRepair table. Existing rows become armor schedules while retaining module/ship IDs, amount, start/completion times and resources. The table name and indexes remain. A paid armor-cycle migration and repeated initialization verify preservation and idempotence; older migration fixtures reconstruct the pre-33 table before replay.

Pinned native evidence: `client/effects` registers **effects.StructureRepair** as **ImpactEffect**, with animationName **hullrepair**, merge flags [1,2], transform flags [0] and a 10,000 ms base visual duration. Armor's separate registration uses armorrepair. The existing timed FX carrier supplies actual module duration and saved start time for pilot and observer replay. Hull HUD effect 26 and damage attribute 3 remain distinct from armor. The client archive SHA-256 remains **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Consulted [Carbon Destiny](https://github.com/carbonengine/destiny) and [Blue](https://github.com/carbonengine/blue) again; existing carriers require no packet-format changes (previously recorded Destiny 27ee40b38a563d29054b32f64c3ebc87fabaec1f and Blue af0d65b29f951260ea09140ca11adf5d40566997).

Automated acceptance: tool/solution restore and build passed with zero warnings/errors; all **796 .NET tests** passed in 12 minutes 9 seconds, the Python suites passed (3 catalog and 9 formatting-policy checks), and formatting verification passed across 326 files. The 37 new hull-repair cases passed alongside all existing regressions. Focused armor/hull checks also passed (52 cases), covering every hull profile, representative sizes/tiers, capital skill ownership, exact deadlines, clipping, failure rollback, restart, shutdown, independent layers, native HUD/FX selection, module transfer and version-32 migration. The isolated fixture contains 25 modules, three skills, ten effects and 27 attribute metadata definitions.

Native acceptance remains **pending** under the maintainer's request to leave game windows alone. No game server restart, deployment or normal-save mutation occurred. A copied-save client check still needs to verify fitting, start payment/end repair, repeat rings, manual stop, hull animation/observer replay and restored paid cycles. Record native observations separately from automated results.

## Fitting expansion milestone 18: missile fitting, ammunition and owner modifiers

Build 3662168's ordinary launcher cohort contains 145 published profiles. The 139 unrestricted profiles now have validated fitting and loading rules across groups 506/507/508/509/510/511/524/771/1245/1674, including civilian, Tech I/named, Tech II, storyline, faction, officer and polarized variants where present. The Defender launcher and five rapid-torpedo profiles have explicit ship restrictions and remain deferred. Bomb, probe, festival and other special launcher mechanics are separate families. This milestone does not implement missile activation or flight; existing turret firing rejects missile launchers without spending their rounds or damaging an NPC.

All 201 published compatible charges have validated missile effect/warhead profiles, including ordinary, faction, advanced and auto-targeting ammunition. Launchers select from all six native charge-group attributes 604–609, rather than turret charge size. Torpedo Launcher I uses selector 606; Republic Fleet Cruise accepts advanced cruise ammunition through selector 609. Volume determines magazine size: Light I 40 rounds, Rocket I 37, Rapid Light I 19, Torpedo I 30 and XL Cruise I 15. Normal reloads take ten seconds and rapid launchers 35 seconds; the real stacks and reload deadlines survive restart and partial/full unloading. Loading checks the ammunition's own skill requirements independently of the launcher. Civilian Light Missile Launcher consumes a high slot without inventing an effect-40 launcher hardpoint.

The fitting graph now includes loaded charge nodes. Character-domain OwnerRequiredSkill modifiers select implemented missile skills, while ordinary ship LocationRequiredSkill modifiers reach loaded ammunition for guidance enhancers. Six mixed drone upgrades remain unavailable because their drone selectors are still unsupported. Legacy skill effects 660/661/662/668 and specialization effect 1851 are normalized at the catalog boundary. Missile Launcher Operation and Rapid Launch affect launcher cycle; matching specializations affect only launchers requiring them. Base missile skills and Warhead Upgrades modify ammunition damage; auto-targeting ammunition also requires and receives its own skill. Bombardment, Projection, Guided Missile Precision and Target Navigation Prediction modify flight time, speed, explosion radius and explosion velocity. Skills remain exempt from equipment stacking penalties. Ibis role effect 5000/source 1827 adds kinetic damage to missile ammunition without changing other components or claiming full Ibis hull behavior.

Ballistic controls retain the character's missileDamageMultiplier (212) separately from the charge's four damage attributes. Inspection of pinned dogma.const and stackingNurfedAttribute corrects an earlier graph assumption: pre-multiply operator 0 belongs to dgmNurfableOperations. Multiple ballistic-control damage bonuses therefore diminish strongest-first, in their own operator bucket, just as their post-multiplied rate bonuses do. A single Damage Control pre-multiplier stays separate from post-percent resistance bonuses. Heat sinks, hybrid upgrades and gyrostabilizers cannot modify missiles. Guidance equipment shares each applicable charge attribute's stacking sequence, independently of exempt skills. Polarized launchers reuse the shared fitted resistance overrides, including while offline.

Native charge primes now use effective loaded missile attributes and include quantity; the pilot brain emits owner-required-skill effects as `ORS` in CharacterEffects, targeting the pilot. Launcher priming includes its saved reload deadline. Pure application rules cap damage by target signature and speed. Catalog 1353 already stores the transformed reduction exponent (light 0.604, rocket 0.644, torpedo 0.944); it is not transformed through log(drf)/log(5.5) again. These rules are preparation for delayed impacts, not an instant-hit missile implementation.

References: pinned catalog types/typedogma/effects/attributes and inert code-object inspection of dogma/effect.pyj, dogma/const.pyj, dogma/attributes/stackingNurfedAttribute.pyj and the native missile space object. The code.ccp SHA-256 remains `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. Flight investigation consulted Carbon Destiny revision `114e89fa584f0e1a81eb0a679aabf41af8870072`, Ballpark::MissileFollowBall and the public missile evolution tests. The client reads sourceShipID/launchModules from the missile slim and its target from the following ball; actual missile balls, guidance, expiry, delayed NPC damage, observer replay and auto-target acquisition remain to be implemented. No wire simulation or world schema is added here; world version remains 33.

Automated acceptance: pinned tool/solution restore and build passed with zero warnings/errors; all **852 .NET tests** passed in 15 minutes 17 seconds. Both Python suites passed (3 catalog setup and 9 formatting-policy tests), and formatting verification passed across 333 files. The 56 new cases cover missile profiles, magazines/reload/restart conservation, independent module/ammunition skills, damage and application inputs, owner brain/primes, mixed-tier stacking in both fitting orders, guidance removal, wrong-family isolation, polarized overrides, civilian hardpoints and unsupported-profile rollback. The older ballistic-control regression now expects the native diminished second bonus. All 796 existing cases remain covered by the final run. The isolated missile fixture contains 371 types (145 launchers including six restricted controls, 201 charges, 24 skills and Ibis), 47 effects and 159 attribute metadata definitions. Larger-launcher fixtures use artificial budgets; the civilian hardpoint test explicitly removes hardpoints from its test hull rather than assuming the catalog Ibis has none.

Native acceptance and deployment remain pending under the explicit instruction to leave game windows alone. No game input, host/client restart, normal-save mutation or staged deployment occurred. Fitting/charge readouts, skill refresh, guidance/ballistic stacking, reload timing and polarized defense displays still need visible acceptance on a copied save. Launch/impact acceptance must wait for the separate flight implementation.

## Fitting expansion milestone 19: missile motion, swept contact and native balls

The shared missile flight component now implements launch, guidance, exponential inertia, contact and lifetime independently of hosting/persistence. It is the motion component for the upcoming launcher firing path; no module activation, ammunition payment or NPC damage has been connected to it yet. The existing turret operation continues to reject launchers. This milestone adds no world schema or running-server change; world version remains 33.

Reference: [Carbon Destiny revision 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/tree/114e89fa584f0e1a81eb0a679aabf41af8870072), particularly Thunkers.cpp's PyLaunchMissile and WriteBallToStream, Ballpark.cpp's EvolveMissile/GotoThrust/Integrate/StopAllFollowers, IDstConstants.h and python/destiny/test/ballpark/evolve/test_missile.py. Build 3662168's inert missile-space-object inspection and code.ccp hash remain as recorded in milestone 18. There are no new live client observations under the game-window hold.

Unaimed launches inherit platform velocity plus max(150 m/s, platform maximum speed) along its movement direction, or the supplied rear orientation when stationary. Aimed launches start at a unit 1 m/s velocity toward the target, matching Carbon's public tests. MissileFollow's initial absolute guidance point is velocity direction times 1e16. Native evolution uses one-second ticks; the 800 ms straight-launch condition occupies the first tick. Later ticks aim at the target's current position plus its velocity times distance/missile maximum speed. The negative follow range makes this a center interception. Mass times agility / 1,000,000 supplies inertia, with the same analytic exponential-drag solution as Carbon. Stable small-ratio forms avoid cancellation for large inertia. Guided missile thrust remains full near the target; ordinary initial/orphaned Goto retains its fourth-power taper. After losing a target, a missile keeps flying along its velocity, without reacquiring or dealing contact damage, until its original lifetime expires.

Contact follows the analytic missile curve and the target's supplied linear motion within each tick. An adaptive sweep bounds exponential curvature before solving relative segment entry into the sum of the two radii; it searches earlier intervals first. The curve tolerance is 0.1 mm, subject to floating-point coordinate precision. This catches fast and crossing targets between endpoints, avoids false hits where a chord cuts inside a curved trajectory, and permits a faster target to escape. Fractional final ticks stop at the exact lifetime budget. Impact and expiry are terminal states. This is Eden's explicit contact policy for nonmassive missiles; it does not claim to implement Carbon's full general-purpose collision response. The core accepts the target's availability from the owning world operation, which still needs integration.

The missile charge catalog now builds a typed drive from catalog mass/radius and effective speed/agility/lifetime, validating finite positive motor inputs before loading. All 201 published charge profiles pass the stronger admission check. A malformed motor with a valid warhead cannot move rounds or create a reload deadline.

Native serialization supports navigation mode 5 / MISSILE. After the normal free-ball header/kinematics and formation byte, it writes target ID (int64), negative combined follow range (float32), launching ship ID (int64), launch stamp (int32), and absolute guidance point (three float64 values). Projectiles use the free flag and have no health entry. The slim uses charge category 8, pilot ownerID, sourceShipID and a list-valued launchModules field. Snapshot and incremental additions share the same writer. A lost-target missile uses Goto mode with only its guidance point, retaining no stale follower payload. Completed or nonfinite states cannot be streamed as live balls. Grouped launcher operation remains pending despite the native field's list shape.

Automated acceptance: pinned tool/solution restore and build passed with zero warnings/errors; all **886 .NET tests** passed in 15 minutes 27 seconds. All 35 focused motion/native/catalog checks passed. The 34 new cases cover Carbon's public launch and twenty-tick guidance expectations, inherited platform speed/orientation, velocity-led guidance, moving/crossing targets, tunneling, false chord hits and small curved-path contacts, escape and fractional lifetime boundaries, lost-target coasting, stable large inertia, invalid geometry/motors, exact native byte fields/slim types, orphan payloads, terminal-state exclusion, and snapshot/addition agreement. Both Python suites passed (3 catalog setup and 9 formatting-policy tests), and formatting verification passed across 337 files. All 201 missile charge profiles retain admission under motor validation.

Remaining integration includes atomic launch/payment/cooldown/projectile storage, shared NPC impact damage and single bounty/wreck ownership, auto-target aggressor acquisition, HUD cycle ownership, world ticking, observer visibility/removal, and transition/restart behavior. No operational missile-fire acceptance is claimed from the component tests. Native validation remains pending under the maintainer's instruction to leave game windows alone.

## Fitting expansion milestone 20: paid missile firing and shared NPC impacts

The launcher firing path now connects the 139 unrestricted ordinary launcher profiles and 201 validated charges from milestone 18 to milestone 19's flight rules. This includes the supported static tiers and sizes; restricted launchers and special bomb/probe/festival mechanics remain deferred. Existing module and ammunition skills, magazine volumes, guidance modifiers, Ibis kinetic role and diminished ballistic-control bonuses feed actual shots. Launcher activation requires a real owned online high-slot module, sufficient compatible rounds, completed reload/cycle deadlines, a live source hull and an available NPC. Ordinary ammunition requires an authoritative target lock and targeting/visibility range. Missiles consume no capacitor. Rejected operations preserve ammunition and prior deadlines.

One SQLite transaction pays the round, saves the next launcher deadline, snapshots the effective motor/warhead and inserts the projectile. Later skill or fitting changes do not rewrite an in-flight shot. Catalog attribute 644 (`aimedLaunch`) selects Carbon's launch mode. Flight ages start at shared FILETIME one-second boundaries, while paid cycle deadlines retain their actual activation time. Connection ticks advance shared world projectiles under a transaction, independently of which observer triggers the tick. Each saved boundary runs once. Target positions use saved NPC motion and linear velocity within the missile tick; contact uses the swept analytic path. Impact damage then applies the target's current signature, speed, defenses and remaining health. Losing a lock stops future ordinary shots but does not erase an already launched missile; losing the target makes the missile coast without reacquiring.

Automatic ammunition effect 104 acquires only a live same-system NPC whose saved aggression targets the launching hull. Attribute 2700 supplies its acquisition range, capped by Eden's visibility range. The nearest eligible aggressor wins, with ID as a deterministic tie break. An idle nearer NPC is not eligible. The native call may omit a target lock/ID for this ammunition. This is the current NPC encounter policy; player combat and arbitrary non-NPC targets are not introduced.

World version **34** adds `WorldMissile` with source, target, launch times, typed flight/warhead snapshot and an optional typed impact outcome. Source-generated JSON serialization uses explicit model metadata, excluding computed vector properties. Projectile IDs start at 6,000,000,000,000 and use SQLite AUTOINCREMENT so cleanup cannot reuse them. Migration retains fitting, charges and existing paid deadlines, without granting items or skills. A projectile keeps its launching module ID even if inventory later removes the module; it deliberately has no inventory foreign key. Completed reported/empty outcomes can be removed after 120 seconds while a system has active missile work; unreported impacts remain available to their owner.

NPC damage, recharge, retaliation, kill rewards and wreck creation now share one persistence helper with turret combat. A launch starts retaliation rather than waiting for contact. Terminal steps are settled by contact time then projectile ID inside the shared transaction. Simultaneous arrivals cannot destroy the same NPC twice, pay two bounties or create duplicate wrecks. Impact outcomes are claimed once by the firing pilot and queued before flight updates; the damage log identifies the ammunition as the weapon. Observers receive health, wreck/NPC changes and projectile state without claiming another pilot's combat log or reward.

The scoped missile controller owns the paid HUD cycle. Duplicate activation does not buy another shot, repeated payments do not send idle/restart effect pairs, and manual stop finishes its paid interval. Every repeat rechecks the saved magazine, fitting/skills and target. Native module primes can read the active effect from the same controller. Flight snapshots and incremental additions include projectiles with the correct source/module/target identities; subsequent updates reconcile position/velocity, switch a lost-target ball to Goto and remove impact balls with the terminal flag. No turret firing effect is substituted for missile flight.

Disconnect, docking, warp initiation, accepted gate jump, hull loss and restart cancel pending projectiles without refunding rounds or cooldowns. The shared store also checks that the source is still the active in-space hull in the same system, so a stale observer cannot settle shots after a saved docking/loss transition. A lifetime that passed without observation does not replay retrospective damage. Boot expires remaining flying rows; completed impacts/rewards cannot be applied again. These are explicit Eden transition/offline policies, not a claim of the full cluster simulation behavior.

References: [Carbon Destiny revision 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/tree/114e89fa584f0e1a81eb0a679aabf41af8870072), including Thunkers.cpp, Ballpark.cpp, Ball.cpp and the public missile tests. Inert inspection of pinned build 3662168's ModuleButton.ActivateEffect/GetRelevantEffect and godma EffectWrapper/StateManager confirms the launcher Activate call and charge-selected targeting requirement. The missile space object's Prepare reads sourceShipID, launchModules and followId; its native model schedules its warheads from time-to-target. Michelle's RemoveBall terminal flag selects destruction handling. The previously recorded code.ccp hash is unchanged. Automated ball/removal checks do not establish visible launch, trail, collision callback or explosion behavior; those need direct native observation.

Automated acceptance: pinned tool/solution restore and build passed with zero warnings/errors. All **916 .NET tests** passed in **17 minutes 13 seconds**, covering the 886 existing cases and 30 new operational missile cases. All 30 focused missile cases also passed independently, including representative ordinary/named/Tech II/faction/officer and XL shots, real payment/cooldown rollback, delayed contact, signature application, automatic aggressor filtering, mixed-tier ballistic diminishing returns at zero capacitor, immutable launch skills, restart/cancellation, v33 migration, concurrent kill settlement and production dispatch/HUD/observer packets. Both Python suites passed (3 catalog setup and 9 formatting-policy tests), and formatting verification passed across 343 files. Tests used isolated temporary worlds/catalogs; larger launchers used artificial fitting budgets rather than claiming their Ibis fixture is a legal in-game fit.

Native/deployment acceptance remains pending because the maintainer instructed us to leave game windows alone. No server/client restart, staging, game input or normal-save mutation was performed. Required visible checks are launcher/ammunition behavior, moving missile/warhead/impact effects, expiry/lost-target behavior, observers and late joins, uninterrupted repeat circles, reward/wreck ownership and paid-state conservation through transitions. The Windows client guide records the reproducible checks for when testing resumes.

## Fitting expansion milestone 21: scripted tracking, guidance and sensor modules

Build 3662168 contains **32 published modules** across these three unrestricted families: group 213 has 11 tracking computers, group 1396 has five missile guidance computers, and group 212 has 16 sensor boosters. All are now admitted through their complete fitted/online/default/overload-metadata profiles, across their actual Tech I/named, Tech II, storyline, faction and officer tiers. This cohort has no published deadspace or Abyssal profiles. Synthetic ship restrictions, Abyssal metadata, missing defaults and unsupported active modifier functions are rejected. Remote tracking/sensor boosters, guidance disruptors and drone tracking modules remain separate families. No inventory/skill/money grants, market policy changes or manufacturing additions are made.

The default effects are **4559 / gunneryMaxRangeFalloffTrackingSpeedBonus**, **6135 / missileGuidanceComputerBonus4**, and **2670 / sensorBoosterActivePercentage**. Each is category 1, warp-safe, pays capacitor attribute 6 and uses duration 73. Tracking Computer I costs 7 GJ per ten seconds and adds 5% optimal, 10% falloff and 10% tracking. Tech II costs 10 GJ and adds 7.5%/15%/15%; Cormack's costs 14 GJ and adds 9.9%/19.8%/21%. Missile Guidance Computer I costs 7 GJ and adds 4% missile speed/lifetime, 5.5% explosion velocity and -5.5% explosion radius. Tech II retains 7 GJ and uses 5.5%/5.5%/8.25%/-8.25%; the Caldari Navy and Republic Fleet variants retain their distinct range/application strengths. Sensor Booster I costs 10 GJ and adds 25% lock range/scan resolution and 40% sensor strength; Tech II costs 12 GJ and gives 30%/30%/48%. All other profiles retain their own catalog values rather than inheriting a tier-wide multiplier.

The existing typed dogma graph applies tracking computers only to equipment requiring Gunnery, and guidance computers to loaded ammunition requiring Missile Launcher Operation. Sensor boosters modify the hull's target range, scan resolution and four sensor strengths. Their equipment modifiers share the existing attribute/operator stacking sequences with passive tracking enhancers, guidance enhancers and signal amplifiers; earned skills remain exempt. Manual firing/target-lock operations read these effective values. Sensor-strength attributes are primed, but this does not implement the separate ECM/jamming family.

All **seven published scripts** are supported as real owned, reusable one-unit sublocations: Optimal Range/Tracking Speed (group 907), Targeting Range/Scan Resolution/ECCM (910), and Missile Range/Missile Precision (1400). Complete script effect sets are validated, including native `otherID` ItemModifier targets and post-percent operator 6. The graph adapts those modifiers explicitly to the containing module, without widening the general passive modifier parser. A script doubles selected source bonuses and suppresses alternatives by 100%; script changes themselves do not acquire an equipment stacking penalty. Tracking scripts retain their additional missile-related metadata rather than silently dropping it. Group, charge size and launcher compatibility prevent using a script in the wrong family. Empty modules work with their unscripted base bonuses.

Script loading/unloading uses the existing owned-magazine transactions, source/destination checks and saved deadlines. Capacity and the explicit one-script limit prevent stacked scripts in a module. Catalog reload attribute 1795 is **0.01 ms**, retained as 100 FILETIME ticks rather than replaced with a gun reload. Repeats never consume or damage scripts. Changing a running module's script is rejected even if its previous deadline has passed but its active marker has not yet been removed; stop and complete the paid interval first. Wrong-family/size/effect requests preserve stacks, the existing magazine and its deadline. Swap/unload/restart conserve all script units.

The scoped support controller pays capacitor, adds a connection-owned `ActiveFittedModule` marker and saves a cycle deadline in one transaction. It retains one HUD active effect across ordinary repeats, rechecks each payment, finishes the paid interval on manual stop, and removes the bonus when another interval cannot be paid. Docking, gate/hull transitions and disconnect stop the live effect; warp remains valid for these effects. Restart clears active markers while preserving scripts, capacitor expenditure and deadlines. Existing schema **34** already owns those tables; no migration is needed. Duplicate activation does not pay twice. Invalid wire shapes are declined before advancing the controller. The current pilot, fitted slot, online state, skill requirements, live hull and requested effect are checked before payment.

Native module primes include effective scripted source bonuses and the controller's active effect. Start/stop also notify effective turret, loaded missile and hull sensor attributes. Repeats update timed space effects without resetting the HUD effect. Shared-space contacts and snapshots carry typed support contacts, so existing observers and fresh snapshots replay the same effect. Tracking/guidance use catalog GUID `effects.TurretWeaponRangeTrackingSpeedMultiplyActivate`; sensors use `effects.ElectronicAttributeModifyActivate`, through the existing timed OnSpecialFX adapter. Source/module/ship identities and paid start time remain explicit. This reuses the established Blue/Destiny wire path and does not change Carbon simulation or ball encoding.

References: read-only pinned catalog types/typedogma/dogmaeffects/dogmaattributes, plus the inert build-3662168 ModuleButton/EffectWrapper activation inspection recorded in milestones 18–20. The same code.ccp SHA-256 and Carbon Blue/Destiny source revisions recorded there remain in use. The static fixtures contain 43 types (32 modules, seven scripts, three prerequisite skills and Ibis), 32 effects and 149 attribute definitions; they contain no normal world/save data. Integration fixtures use artificial medium-slot/CPU/power budgets where multiple large test combinations require them, and place ships outside physical celestial/station collision volumes for targeting acceptance.

Automated acceptance: pinned tool/solution restore and build passed with zero warnings/errors. All **957 .NET tests** passed in **18 minutes**, including the 916 existing cases and 41 new support-module cases. All 41 focused support-module tests also passed independently. Coverage includes full catalog admission, representative tier costs/bonuses, all seven scripts, gun/miner isolation, loaded missile flight/application, mixed active/passive stacking in both activation orders, script conservation and active-swap rejection, unsupported-profile/skill/payment rollback, restart cleanup, unpaid repeats, production dispatch/primes, stable HUD effects, extended target lock/removal, and observer/snapshot effects. Both Python suites passed (3 catalog setup and 9 formatting-policy tests), and formatting verification passed across 350 files. All changed behavior was tested in isolated temporary worlds/catalogs.

Deployment and native acceptance remain pending under the maintainer's game-window hold. No game-window input, staged deployment, running-server/client restart or normal-save mutation occurred. Native checks still need to cover actual fit/script drag-and-drop, tooltip/target-lock/application values, tier-specific costs, continuous repeat rings, warp and paid stop, observer/snapshot visuals, and reconnect/restart conservation. The Windows client guide records those checks separately from the automated evidence.

## Fitting expansion milestone 22: tackle and warp navigation

The resumed module goal prioritizes unrestricted tackle/navigation before ship-restricted equipment. Build 3662168 has **82 published unrestricted static profiles** in this cohort: 18 webifiers (group 65), 53 disruptors/scramblers (52), eight warp core stabilizers (315) and three hyperspatial accelerators (1289). Every static Tech I/named, Tech II, storyline, faction, officer and heavy profile present in these groups is admitted through its complete catalog effects. Five Abyssal profiles remain excluded because per-item mutations are not implemented. Cloaks and micro jump systems remain separate work. No normal-save grants, market changes or manufacturing offers are added.

Targeted defaults are **6426 / remoteWebifierFalloff**, **39 / warpDisrupt**, and **5934 / warpScrambleBlockMWDWithNPCEffect**. They require an online medium-slot module, its earned skills, a live source hull, an actual locked player ship or NPC in the same system, target range and module range. Payment, the live contact and the saved cycle deadline commit together. Each repeat revalidates and pays its actual catalog capacitor cost; Propulsion Jamming reduces qualifying costs by 5% per earned level. Civilian web/disruptor profiles do not require that skill and receive no discount. Civilian disruption strength is genuinely zero. Manual stop completes the paid cycle. Unpaid repeats, target-lock loss, transitions, hull loss and disconnect remove live effects; restart clears effects while retaining capacitor expenditure and deadlines.

Web strength uses source speedFactor (20) multiplied by target stasisWebifierResistance (2115, default 1). Max velocity (37) shares the existing strongest-first dogma stacking sequence, with independent positive/negative sequences and skills exempt. Tech I is -50%, Tech II -60%, X5 -55%, and the civilian module -35%; every other profile retains its own values. All 18 static web profiles have zero falloff (2044). Nonzero or unsupported falloff metadata is rejected. NPC maximum and cruise speed are scaled together to preserve the catalog cruise/max ratio; actual NPC integration and native SetMaxSpeed both consume those values. Player motion retains inertia rather than truncating velocity when a web starts or ends.

Stationary NPCs with zero or absent catalog maximum speed keep zero cruise speed when webbed. Scramble strength still applies. [Regression coverage](performance.md#in-space-frame-stalls-during-bot-traffic)

Disruption strength (105) adds to target warpScrambleStatus (104) without a stacking penalty. Warp is denied when the total is positive: equal core and hostile strength permits it. Scramblers also add activationBlocked (1349) to MWDs requiring High Speed Maneuvering, cancel a running MWD, and restore its online signature/mass/speed policy. A disruptor does not block MWDs. Targeting remains available during warp alignment, so new points cancel an existing alignment order; actual warp entry clears targeting. Subcapital gate travel and ordinary station docking remain available. Micro jump stoppers remain catalog validation metadata until that module family is implemented.

Warp core effect **8121 / warpCoreStabilizerActive** is a self-only, non-warp-safe low-slot activation. It pays 80 GJ, grants -2 disruption status for its own duration (10 seconds Tech I, 15 Tech II, 18 Aura), forces a single cycle, and retains the 150-second post-cycle reactivation delay (669) through stop/restart. Shared sweeps expire core strength even if the owner's controller has not advanced. Online scan resolution, targeting range and drone bandwidth penalties use the catalog's own modifiers. Only one stabilizer can fit; offline removes its online penalties. Drone bandwidth math does not implement drone combat. Core strength does not bypass scrambler MWD blocking.

The three hyperspatial accelerators use online effect 5900 to add source warpSpeedAddition (1950) to warpSpeedMultiplier (600), with a maximum of three fitted. The effective baseWarpSpeed (1281) times multiplier now drives both saved pilot flight and in-session fitting refresh; raw hull values previously hid this fitted bonus from actual warp timing. Basic/Experimental/Prototype add 0.2/0.25/0.3 AU/s on the Ibis's base of 1.

Typed source contacts feed the existing timed native effects: `effects.ModifyTargetSpeed`, `effects.WarpDisrupt`, `effects.WarpScramble`, and the core's catalog `effects.Invulnerability`. Source repeats preserve the single HUD active effect. The victim also receives named `OnEwarStart`/`OnEwarEnd` notifications with exactly `(sourceBallID, moduleID, targetBallID, buffSlot)`. Pinned buffBarConst names are `webify`, `warpScrambler` and `warpScramblerMWD`; these differ from the module effect names. Continuous repeats do not churn victim status indicators. Effective speed, disruption status, MWD activation block and capacitor/cooldown values use explicit module attribute notifications.

Schema **35** adds WorldTackle with owned source/module identities, polymorphic ship/NPC target, paid attributes and start/expiry. Migration from version 34 is transactional. Live rows have no polymorphic target foreign key; sweeps validate target existence, system and hull state. Source item/ship/pilot references use normal ownership foreign keys. Restart removes live rows and active markers while retaining resource/cooldown rows. Native Blue/Destiny encoding is reused.

References: read-only pinned catalog types/typedogma/dogmaeffects/dogmaattributes and inert inspection of tactical.OnEwarStart/End, OnEwarOnConnect, dogma.effects.GetEwarTypeByEffectID and buffBarConst in unchanged code.ccp SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. Carbon Destiny revision `114e89fa584f0e1a81eb0a679aabf41af8870072`, Ballpark.cpp SetMaxSpeed and Thunkers.cpp PySetMaxSpeed, confirms the native speed update and inertia boundary. CCP's [warp scrambling/disruption reference](https://support.eveonline.com/hc/en-us/articles/115004925705-Warp-Scrambling-and-Warp-Disruption) supports additive strength, equality and the distinct MWD policy; its [stacking reference](https://support.eveonline.com/hc/en-us/articles/203280381-Bonuses-and-Stacking-Penalties) distinguishes absolute warp strength from penalized bonuses. The isolated fixture contains 91 types, 26 effects and 135 attribute definitions. Automated combinations use artificial CPU/power/capacitor and rack budgets; live acceptance uses legal Ibis fits in a copied save.

During manual acceptance, the maintainer found that the safety selector could not change to yellow. The host trace confirmed native `crimewatch.SetSafetyLevel` calls reached Eden but had no handler. The existing GetClientStates response also hardcoded full safety. The handler now validates the exact 0/1/2 wire values, saves a typed per-pilot safety preference and returns Python None; GetClientStates returns that saved preference. Pinned crimewatchSvc.SetSafetyLevel updates its own state and scatters OnSafetyLevelChanged after a successful reply, so the server does not duplicate that notification. OnSessionChanged reads the fourth GetClientStates member after ship/system transitions. Schema **36** adds a default-full SafetyLevel to WorldPilot; migration from 35 and new saves preserve full safety until a pilot chooses otherwise. Settings survive restart/reconnect and are isolated between pilots. This enables the native selector; full criminal/suspect timers, CONCORD, security penalties and duel mechanics remain unimplemented. The local player-versus-player test requires red safety because yellow still prevents criminal actions.

The next manual check exposed the pinned client's independent **Alpha clone** restriction: Alpha cannot disable safety in high security space even when the selector RPC works. `clonegrade.const` in the same pinned archive defines Alpha/Omega as 0/1 and the Alpha training multiplier as 0.5. Schema **37** adds a saved per-account CloneGrade, defaulting to Alpha for both migrated and new accounts. Native subscriptionMgr.GetCloneGrade and pilot/account reads now use that saved grade. Training uses half rate and the existing skill/SP caps for Alpha; Omega uses full rate and removes those two Alpha limits while preserving prerequisites, level validation and queue limits. The two accounts in the isolated copied acceptance save were explicitly set to Omega, and fresh development clients were launched. No normal account was upgraded and no external subscription was changed.

The maintainer then observed severe input delay and periodic recovery of the webbed ship's speed. The broad regression run was stopped to separate development load from live behavior; it had been using the runner's default processor-based concurrency on a 20-logical-processor machine. The test assembly now copies an explicit xunit.runner.json with four conservative workers, following [xUnit's configuration reference](https://xunit.net/docs/config-xunit-runner-json). This limits later test load; it does not by itself prove that every reported live delay is resolved. Slow native RPC processing and pilot updates (250 ms or more) now log elapsed time, with RPC dispatch and subsequent updates separated, without logging payloads.

The web discontinuity was a connection-order race: shared cleanup deleted a row at its nominal paid end before the source connection renewed the next paid interval. Remote rows now remain owned by their source controller, which atomically renews the row or explicitly stops it. Shared cleanup still removes invalid hull/module/location/target states, and disconnect/restart clears connection-owned effects. NPC web reads use the same ownership rule. This follows the lifetime already used by other connection-owned active module markers. The source captures wall and monotonic cycle starts before payment so its row and native phase share a start time. A regression deliberately advances the victim first at three consecutive cycle boundaries, then advances the source: actual webbed speed and scrambler strength remain unchanged, EWAR does not end/start, and explicit cancellation restores both. All 40 focused tackle cases passed after this correction. The updated host and fresh Omega clients were staged on the copied acceptance save for a further manual check.

With the broad regression runner stopped, timing logs still showed real multi-second pilot updates (including 6,136 ms) and module dispatches over 1,300 ms. A bounded read-only probe against the copied save and full catalog measured two consecutive pilots' fitting calculations at 419-504 ms. The nonpooled catalog connection was being reopened for individual queries throughout a fitting graph. FittingCalculation now explicitly keeps that connection open for its owning catalog context; disposal still closes it, without introducing pooled handles or cached mutable gameplay state. The same probe measured 53-70 ms for two warm reads after the change (110 ms on the first measured pair). This is a measured calculation improvement, distinct from native end-to-end latency. The broad regression run is bounded to four workers; it is not run during the active manual acceptance check.

Native acceptance: selected **Eden Pilot**, opened the existing Inventory view and selected its active **Ibis**; its cargo view showed 0/125 m3. Opened Fitting and observed Webifier II/Scrambler I plus the Prototype Hyperspatial Accelerator, with **3.30 AU/s** warp speed and **368.8 m/s** maximum speed. Undocked Pilot and Wing, selected the other ship, and issued Wing's native **1,000 m Orbit** before manual takeover. The maintainer then performed the module checks, identified the safety/Alpha restrictions and repeat-boundary gap described above, and after the updated build explicitly confirmed: **“The modules work as intended.”** Host traces showed the saved red safety selection, native module activations and victim OnEwarStart/End notifications. That report confirms the exercised test fits; it does not establish individual native acceptance of all 82 tiers, NPC web motion, every observer/snapshot path or all transitions. Automated coverage remains separate. All staging, fixture skills and module loadouts used the copied test save; the normal save was not changed.

Final automated acceptance: pinned tool/solution restore and build passed with zero warnings/errors. All **1,010 .NET tests** passed in **8 minutes 10 seconds**, including the 957 previous cases, 40 tackle cases, eight safety cases and five clone-grade cases. The focused tackle run also passed all 40 cases independently after the cycle-boundary correction; the account/safety/training focus passed all 20 selected cases. Existing warp-order assertions were updated to exercise actual warp entry, with synthetic ships clear of collision volumes, while retaining the paid-cycle and hull-loss checks. Both Python suites passed (3 catalog setup and 9 formatting-policy cases); formatting verification passed across 361 files and the 140-character width policy. The full run used the four-worker configuration. Read-only production-catalog performance measurements and the maintainer's native acceptance are recorded separately above. Native end-to-end latency after the final connection-lifetime improvement remains unmeasured; the measured fitting bottleneck is substantially reduced.

The maintainer requested stopping after this milestone. The module goal is paused after committing and pushing this verified milestone; no subsequent module family is started.

## Player electronic warfare (November 6, 2026)

The unrestricted player EWAR cohort implements **77 published static modules**: 71 active modules and six passive Signal Distortion Amplifiers. `tools/Export-PlayerEwarCatalog.py` reproducibly extracts the read-only build-3662168 definitions, their requirements, representative hulls, skills and six scripts into `PlayerEwarCatalog.json`. This fixture also retains the eleven excluded burst jammers, so the admission audit verifies the restriction boundary rather than dropping those entries from its input.

| Family | Group | Supported profiles | Default activation |
| --- | --- | --- | --- |
| Racial and multispectral ECM | 201 | 43 | 6470 / `remoteECMFalloff` |
| Remote sensor dampeners | 208 | 6 | 6422 / `remoteSensorDampFalloff` |
| Tracking disruptors | 291 | 6 | 6424 / `shipModuleTrackingDisruptor` |
| Guidance disruptors | 291 | 7 | 6423 / `shipModuleGuidanceDisruptor` |
| Target painters | 379 | 9 | 6425 / `remoteTargetPaintFalloff` |
| Signal Distortion Amplifiers | 514 | 6 | Online passive effects 4358/4809–4812 |

All published unrestricted Tech I/named, Tech II, storyline, faction and officer profiles present in these families are admitted. There are no published deadspace or Abyssal entries in this cohort. Synthetic mutations, extra/default-effect changes, unsupported effect metadata and ship restrictions are rejected. All eleven published group-80 burst jammers require specific ship groups in the pinned catalog; they remain unavailable under the unrestricted-first scope. No items, skills, ISK, market offers or manufacturing recipes are granted by this work.

Gameplay owns typed module profiles, range/application rules and effective target modifiers. The integration includes origin/main's resident drone changes through 8d08821. World owns complete catalog admission, ownership/skills, fitting/online checks, source/target health and location, saved capacitor/cooldowns, legality and atomic contact updates. Protocol owns effect-name dispatch, connection-owned cycles, module primes, notifications and observer/snapshot effects. ECM/dampening/disruption/painting skills and the four racial Sensor Compensation skills run through the existing catalog graph once. Admitted hull EWAR bonuses now have an operational owner; representative Maulus, Griffin, Vigil and Impairor coverage checks their earned or role bonuses independently of work skills. Signal Distortion Amplifiers affect only ECM modules through their own catalog selectors and ordinary stacking sequences.

Targeted activation requires a locked live player ship or NPC in the same system, within the effective lock range and the 250 km targeting envelope. It pays the actual effective capacitor cost and writes the contact and cycle deadline in one transaction. Player aggression is checked before payment and recorded even when ECM fails. Non-ECM falloff scales strength by `0.5 ** (((distance - optimal) / falloff) ** 2)` outside optimal. ECM instead rolls racial jamming strength / target racial sensor strength, scaled by range and ECM resistance, clamped to [0,1]; zero resistance is immunity and rolls at or above the resulting probability fail. A failed roll still spends the cycle. Successful ECM removes unrelated locked and pending targets, including completing pending RPCs with cancellation, while permitting any currently successful jammer to be targeted. NPC and player jamming share that targeting exception. A jammed NPC may still attack the jammer itself, but cannot redirect that exception to the jammer's drones.

Dampening modifies ship lock range and scan resolution with target dampening resistance. Tracking disruption modifies turret optimal/falloff/tracking without affecting miners or missiles. Guidance disruption modifies loaded missile motor lifetime/speed and explosion radius/velocity without changing ship speed or turret tracking. Painting modifies signature radius, consumed by lock timing and turret/missile/drone application. Effective modifiers share the native strongest-first dogma stacking sequences. NPC combat uses effective attributes in both SQL and resident paths; NPC missile guidance uses the hull's missile multipliers. Where an NPC catalog profile omits maxTargetRange, dampening uses Eden's existing detection envelope (including nominal missile range where available) as its temporary lock ceiling. This is an explicit adaptation of the existing NPC policy, rather than a claim that the client catalog supplied a missing range.

Scripts 29005/29007 (group 909), 29013/29015 (911) and 40334/40335 (1569) are real reusable one-unit magazines. Selected bonuses double and alternatives are suppressed; the catalog's 0.01 ms reload remains 100 FILETIME ticks. The guidance disruption scripts retain pinned launcherGroup 1396 even though their actual disruptors belong to group 291; the adapter accepts that exact combination only with matching chargeGroup 1569. Wrong-family scripts and active swaps preserve all inventory and paid state. Active markers prevent swapping even after a nominal deadline until the source controller settles its repeat or stop.

Source controllers own paid intervals. Victim-first updates at consecutive repeat boundaries cannot remove an effect before renewal; repeats preserve one HUD active effect. Manual shutdown completes the paid interval. Unpaid repeats, lock loss, source transitions, hull loss and disconnect remove outgoing effects. Incoming player effects may remain on a timed logged-off victim; ordinary travel removes incoming contacts. **World schema 96** adds WorldPlayerEwar, owned module/source/pilot foreign keys, target indexes and transactional fit-cache invalidation triggers. The polymorphic target has no invalid ship-only foreign key. Warm source and victim ticks use resident contact snapshots and a module-ownership/online membership view; they perform no SQL, open no connections and rebuild no fits until a relevant change. Controllers own cancellation; observer ticks do not sweep relational state. Module membership invalidates on item/escrow changes and catalog resets. Restart clears live contacts/active markers while retaining resources, scripts and deadlines. Version-95 migration and repeated initialization are covered without touching the user's save.

Native evidence is inert inspection only: build-3662168 `code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, `godma.pyj`, `shipmodulebutton.pyj` and `buffBarConst.pyj`, plus catalog types/typedogma/effects/attributes. `OnEwarStart`/`OnEwarEnd` retain `(sourceBallID,moduleID,targetBallID,buffSlot)`. Successful ECM also supplies `OnJamStart` with the same identities, `electronic`, paid start time and duration, and `OnJamEnd` with the four identifying fields. Observer and snapshot contacts use the catalog GUIDs `effects.SensorDampening`, `effects.TrackingDisruption`, `effects.TargetPaint` and `effects.ElectronicAttributeModifyTarget` through the existing timed OnSpecialFX carrier. The [Carbon Destiny reference](https://github.com/carbonengine/destiny/tree/114e89fa584f0e1a81eb0a679aabf41af8870072) was inspected at revision **114e89fa584f0e1a81eb0a679aabf41af8870072**, including its network client event path; no Carbon ball/transport/Blue format changes are introduced. CCP's [October ECM change](https://www.eveonline.com/news/view/patch-notes-for-october-2018-release) independently documents the jammer-targeting exception; all module values come from the pinned local catalog.

**Automated validation:** Tool and solution restore passed. The solution build passed with zero warnings/errors in **8.19 seconds**. All **1,140 affected .NET cases**, including **65 new player EWAR cases**, passed in **11 minutes 43 seconds** (**705.01 seconds** runner elapsed). This covers admission of every unrestricted profile, all scripts and amplifiers, skill/hull bonuses, actual target and weapon attributes, ECM targeting and pending RPC cancellation, safety/payment rollback, repeated cycles, observer notifications, NPC SQL/resident paths, warm zero-SQL reads, migration and restart. The exact affected selection is recorded below; no full .NET suite was authorized or run.

The final main integration also includes **2cbab8f**, whose additions are limited to capacity-benchmark tests, tooling and documentation. A subsequent build passed with zero warnings/errors in **12.23 seconds**; **39 additional focused cases** (35 utility-hull lifecycle and four world-initialization cases) passed in **51 seconds** (**53.47 seconds** runner elapsed). Both Python policy suites passed: **three catalog-setup cases** in **0.221 seconds** and **nine formatting-policy cases** in **0.017 seconds**. Formatting verification passed across **902 files**, including the 140-character width policy, in **14.04 seconds**. All gameplay validation used isolated temporary worlds; the capacity benchmark itself was not rerun for this milestone.

Earlier combined development runs were stopped on concrete fixture failures and remain incomplete rather than counted as successful runs. Corrections supplied missing security metadata in tackle fixtures, added EWAR equipment probes to the hull-bonus harness, replaced a stale schema-version assertion with the saved version check, and made the shared hull lifecycle test approach the station before docking when undock collision clearance exceeds docking range. The 99 small-hull lifecycle cases also passed independently after that correction. The completed selections cover the corrected fixtures and the final gameplay changes.

The final affected selection uses the following exact .NET filter (join the lines without whitespace):

```text
FullyQualifiedName~Eden.Protocol.Tests.Combat.PlayerEwarTests|
FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcEwarTests|
FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcJammingTargetTests|
FullyQualifiedName~Eden.Protocol.Tests.Targeting.TargetingTests|
FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.TargetLockSessionTests|
FullyQualifiedName~Eden.Protocol.Tests.Persistence.SupportModuleTests|
FullyQualifiedName~Eden.Protocol.Tests.Propulsion.TackleTests|
FullyQualifiedName~Eden.Protocol.Tests.Persistence.PassiveFittingTests|
FullyQualifiedName~Eden.Protocol.Tests.Persistence.PassiveTierTests|
FullyQualifiedName~Eden.Protocol.Tests.Ammunition.AmmunitionTests|
FullyQualifiedName~Eden.Protocol.Tests.Combat.LiveCombatObjectTests|
FullyQualifiedName~Eden.Protocol.Tests.Combat.LiveSimulationTests|
FullyQualifiedName~Eden.Protocol.Tests.Combat.PilotCombatTests|
FullyQualifiedName~Eden.Protocol.Tests.Combat.PilotMissileTests|
FullyQualifiedName~Eden.Protocol.Tests.Combat.MissileCombatTests|
FullyQualifiedName~Eden.Protocol.Tests.Combat.MissileFittingTests|
FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcCombatTests|
FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcMissileTests|
FullyQualifiedName~Eden.Protocol.Tests.Combat.CombatDroneTests|
FullyQualifiedName~Eden.Protocol.Tests.Combat.CrimewatchTests|
FullyQualifiedName~Eden.Protocol.Tests.Persistence.ResidentReadTests|
FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|
FullyQualifiedName~Eden.Protocol.Tests.Persistence.SmallHullTests|
FullyQualifiedName~Eden.Protocol.Tests.Persistence.SmallHullBonusTests|
FullyQualifiedName~Eden.Protocol.Tests.Persistence.SmallHullOperationTests|
FullyQualifiedName~Eden.Protocol.Tests.Persistence.CombatHullTests|
FullyQualifiedName~Eden.Protocol.Tests.Persistence.CombatHullOperationTests|
FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipRigTests|
FullyQualifiedName~Eden.Protocol.Tests.Hosting.ServerServicesTests|
FullyQualifiedName~Eden.Protocol.Tests.Hosting.GameplayDependenciesTests|
FullyQualifiedName=Eden.Protocol.Tests.Persistence.UtilityHullTests.EverySupportedBonusUsesItsCatalogSelectorAndEarnedAmount|
FullyQualifiedName~Eden.Protocol.Tests.Combat.ResidentDroneTests|
FullyQualifiedName~Eden.Protocol.Tests.Combat.LiveDroneRulesTests|
FullyQualifiedName~Eden.Protocol.Tests.Combat.DronePerformanceReplayTests
```

The additional post-integration selection was:

```text
FullyQualifiedName=Eden.Protocol.Tests.Persistence.UtilityHullTests.HullSupportsAcquisitionSkillsFittingFlightAndRestart|
FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests
```

**Live acceptance:** Not performed; agent client testing is disabled. Native rendering, input and gameplay feel remain unverified. No game was launched, running host restarted or normal save edited.

**Optional maintainer checks:** See the three [player EWAR checks](../live-checks.md#optional-player-electronic-warfare-checks) on a copied save.


## Player remote shield and armor repairs, November 7, 2026

This first player logistics milestone admits **89 published unrestricted static modules** from build 3662168: all **44 remote shield boosters** (group 41) and **45 remote armor repairers** (325), small through capital sizes, across the catalog tiers where present. All four Abyssal remote armor profiles remain rejected. Ancillary/mutadaptive repair families, remote hull repair, capacitor transmitters, NPC/structure targets, overheating and ship-restricted equipment remain separate work. No items, skills, ISK, market supply or manufacturing recipes are granted. `tools/Export-RemoteRepairCatalog.py` reproduces the 93-module fixture, including excluded profiles and representative logistics hulls/prerequisites.

Native activation uses `dogmaIM.Activate(moduleID,effectName,targetID,repeat)` with `shipModuleRemoteShieldBooster` (6186) or `shipModuleRemoteArmorRepairer` (6188). It requires an owned online high-slot repairer, earned prerequisites, a live source and a different locked player ship in the same system within the effective targeting envelope. Unsupported profiles, self/NPC targets, wrong owners/effects, missing skills, offline modules, destroyed ships, unavailable targets and insufficient capacitor reject before payment or healing. Medium fitted effect 6953 applies its catalog CPU/grid multiplier. Ordinary/capital emission and remote-repair skills use their own selectors once; supported hull shield/armor logistics bonuses now have an operational owner. Other remote equipment groups remain deferred.

Shield HP transfers immediately on payment; armor HP transfers once at the saved cycle end after source/module/target and assistance revalidation. Both clip to missing HP and cannot revive a destroyed hull. Edge distance subtracts both radii. Beyond optimal, amount scales by `0.5 ** (((distance - optimal) / falloff) ** 2)` and target `remoteRepairImpedance` (2116, default 1). Attribute 854, `disallowAssistance`, rejects assistance. Unaffected saved damage is preserved. Repeats pay each successful new cycle; manual shutdown finishes the paid interval. Lock/target loss, source travel, offlining, ship loss and disconnect cancel outgoing cycles. Restart clears pending remote work and retains paid capacitor/cooldowns, with no offline healing. This deliberately differs from local-repair paid completion.

Typed assistance rules run before payment. High-security aid to suspects, criminals, outlaws or pilots in a limited engagement is blocked pending CONCORD enforcement, with safety/Alpha restrictions also enforced. Low-security aid inherits legal flags and incurs the additional suspect offense for intervening in an engagement or an outlaw's active combat; a peaceful outlaw alone creates no offense. Weapons, PvP, NPC and legal timers transfer with their remaining deadlines, so mutually repairing pilots cannot repeatedly reset countdowns. Assistance creates no hostile contact or limited engagement against the repaired pilot.

**World schema 98** adds `WorldRemoteRepair` with module/source/pilot/target references and a target index. Payment, timers, cooldown and healing/schedule commit together through the existing world owner and transaction projection bridge. Committed changes invalidate resident resources; rejections preserve them. Per-frame module membership uses dependency-invalidated resident snapshots, without SQL or fit recalculation once warmed. Post-commit repair events update shared health and the recipient's native attributes. Receiving notifications read current committed health to avoid overwriting a later hit with an older repair message. Repeats preserve one HUD activation. Observers and snapshots receive targeted, nonoffensive `effects.ShieldTransfer` and `effects.RemoteArmourRepair` effects.

Sources: read-only pinned catalog types/typedogma/effects/attributes and inert code-object inspection of staged `code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. `godma.pyj` confirms activation arguments and the existing `OnGodmaShipEffect` environment; `shipmodulebutton.pyj` resolves target/repeat; `crimewatchSvc.pyj` distinguishes assistance for safety. Consulted [Carbon Blue Marshal.cpp](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp), revision **af0d65b29f951260ea09140ca11adf5d40566997**, for the existing tuple/list/primitive boundary; no codec changes are needed. CCP's [Crimewatch introduction](https://www.eveonline.com/news/view/introducing-the-new-and-improved-crimewatch), [neutral-assistance update](https://www.eveonline.com/news/view/war-war-sometimes-changes) and [criminal-timer reference](https://support.eveonline.com/hc/en-us/articles/203268591-Criminal-Timer) establish remaining-time inheritance and later high-security restrictions. No client was launched or controlled.

**Automated validation:** Tool/solution restore and solution build passed with zero warnings/errors (build **0.64 seconds**). All **33 focused .NET cases** passed, comprising 28 new remote-repair cases and five immediate-dependency cases, in approximately **15 seconds** of reported test duration. Both Python policy suites passed (**3 catalog** and **9 formatting** tests); formatting verification passed across **938 files**, including the 140-character check. The final sequence took **32.40 seconds**. Catalog cohort extraction and the regenerated per-hull capability record use the read-only installed catalog; test worlds/sessions are isolated. No full .NET suite was run. The final filter was:

```text
FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ModuleFittingTests|FullyQualifiedName=Eden.Protocol.Tests.Combat.CrimewatchTests.TimerBoundariesAndCriminalPrecedenceNeverShortenExistingDeadlines|FullyQualifiedName=Eden.Protocol.Tests.Repair.ArmorRepairTests.PaysAtStartRepairsOnlyAtEndAndUsesRepairSystemsDurationOnce|FullyQualifiedName=Eden.Protocol.Tests.Hosting.ServerServicesTests.SharesWorldAndGateButIsolatesPilotSessions
```

 Development started with exact catalog-admission, payment/timing, checkpoint and hull-bonus methods, followed by `FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteRepairTests`. Earlier incomplete runs exposed corrected legacy nullable-system handling and fixture expectations for sub-ULP recharge and membership-query instrumentation; they are not final passing validation. The full .NET suite was not authorized or run.

**Live acceptance:** Not performed; agent client testing is disabled. Native rendering, input and gameplay feel remain unverified.

**Optional maintainer checks:** See the three [remote repair checks](../live-checks.md#optional-remote-shield-and-armor-repair-checks) on a copied save.

At that checkpoint the maintainer requested stopping; remote hull repair and capacitor transfer had not started. Remote hull repair subsequently continued under the ship-content program below.

## Player remote hull repair, November 7, 2026

Ship-content milestone **4a** adds all **eight published static remote hull repairers** from build 3662168, group 585: T1/T2 small, medium, large and capital profiles (3986, 4296, 4299, 27904, 27930, 27932, 27934 and 41475). Player logistics now admits 97 static repairers. The production-backed coverage export retains the new profiles as **Partial** because overheating remains unfinished. Capacitor warfare/transfers and tracking/sensor assistance remain in milestone 4; this checkpoint does not close that milestone or the completion program. Existing player-only target scope remains: drone, NPC and structure repair targets are not added here. Capital-sized profiles are exercised with explicit fixture budgets on a corvette, not represented as real-budget capital fits or newly admitted capital hulls.

The native activation name is `shipModuleRemoteHullRepairer`, effect **6185**; its catalog graphic is `effects.RemoteHullRepair`. Amount comes from `structureDamageAmount` (**83**, typed `HullRepairAmount`); duration, capacitor, optimal, falloff and impedance use the same explicit targeted-repair fields as existing logistics. Remote Hull Repair Systems (**27902**) and Capital Remote Hull Repair Systems (**27936**) each contribute their catalog 5% capacitor reduction per earned level to modules requiring that skill. Capital profiles require both skills, so both multipliers apply once; neither changes amount or duration. No new hull bonus classification is inferred.

Capacitor, assistance consequences, cooldown and the pending cycle commit atomically at activation. Hull HP is applied at the saved cycle end after source/module/target and assistance revalidation. Healing clips to missing structure, preserves armor and cannot revive a destroyed ship. Edge distance, falloff and target impedance are evaluated at completion. Repeated or early completions cannot duplicate or accelerate healing. Manual deactivation finishes the paid interval; lock loss, disconnect, travel or offlining cancel pending work. Restart clears pending work while retaining spent capacitor, cooldowns and completed repairs. Existing `WorldRemoteRepair` storage is reused with the appended Hull enum value; no schema change or offline healing is introduced.

Committed repair events use current recipient health for shield, armor and structure attribute updates; structure damage is native attribute **3**, not hit points or repair amount. Native activation/repeats retain one HUD cycle and targeted nonoffensive observer effects, including snapshot replay. Hull updates cannot overwrite a later hit with a stale repair event. No items, skills, supply, production recipes or safety privileges are granted.

Sources: read-only installed build-3662168 catalog, fingerprint **45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA**, including effects 6185/3002, attributes 83/2116, the eight module definitions and skill selectors 2979/2980. `tools/Export-RemoteRepairCatalog.py` now reproduces 101 published shield/armor/hull profiles, including the four still-rejected mutated armor profiles and all required skill records. Existing fixture records are semantically unchanged. Inert inspection of pinned `moduleButtonTooltip.pyj`, `AddRemoteHullRepairInfo`, confirms the structure-damage-amount field and native hull-repair tooltip; effect naming/graphics come from catalog metadata. Staged `code.ccp` SHA-256 was verified as **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. This reuses the [existing Carbon-reviewed codec/repair boundary](#player-remote-shield-and-armor-repairs-november-7-2026); no serialization or Destiny movement rules change. No client was launched or controlled.

**Automated validation:** Tool/solution restore and solution build passed with zero warnings/errors. All **158 affected .NET cases** passed; the timed restore/build/test sequence took **41.49 seconds**, including **38.01 seconds** for the test runner. Cases cover every new profile, earned skill levels and both capital selectors, exact deadlines, duplicate completion, health-layer preservation, real edge-distance falloff/impedance, invalid ownership/skills/resources/targets/range, assistance safety, completion revalidation, native repeat/manual stop/lock-loss/disconnect, observer replay and resident checkpoint/restart behavior. The focused selection is recorded below. Both Python policy suites passed (**8 catalog**, **9 formatting** cases; **0.94 seconds** combined command time). Formatting verification passed across **1,035 files**, including the 140-column check, in **14.14 seconds**. Evidence checks verified **458 local documentation links**, the new section anchors and byte-identical fixture reproduction in **0.32 seconds**; existing fixture records remain semantically unchanged. The production export changes exactly the eight new repair profiles and increases admitted modules/rigs from 3,196 to **3,204**. No full .NET suite was requested or run.

```text
FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ModuleFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PassiveFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipContentCoverageTests|FullyQualifiedName~Eden.Protocol.Tests.Repair.HullRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Repair.ArmorRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Repair.ShieldBoostTests|FullyQualifiedName=Eden.Protocol.Tests.Combat.CrimewatchTests.TimerBoundariesAndCriminalPrecedenceNeverShortenExistingDeadlines|FullyQualifiedName=Eden.Protocol.Tests.Hosting.ServerServicesTests.SharesWorldAndGateButIsolatesPilotSessions
```

Development began with exact `EveryStaticHullRepairerPaysEarnedCostAndHealsOnlyOnceAtItsDeadline`, then the logistics class and exact new boundary methods. Earlier failed builds exposed a missing import and an incorrect nullable-value assumption in new tests. Earlier falloff runs exposed missing fixture attribute metadata and station coordinates used instead of ship position. These were corrected; the final 158-case run covers the corrected source and fixtures.

**Live acceptance:** Not performed; agent client testing is disabled. Native rendering, input and gameplay feel remain unverified.

**Optional maintainer checks:** On a copied save, activate a remote hull repairer on a damaged wingmate and observe the hull bar and beam at cycle end; manually stop during a paid interval and confirm it finishes once; interrupt a second interval by losing lock and confirm it does not heal.

## Player capacitor warfare and transfers, November 7, 2026

Ship-content milestone **4b's player-target checkpoint** admits **146 published static profiles** from build 3662168: **37 remote capacitor transmitters** (group 67), **55 energy nosferatu** (68) and **54 energy neutralizers** (71), including their capital and static faction/officer/storyline/CONCORD tiers where present. All eight mutated nosferatu/neutralizer templates remain rejected. These are player-to-player operations; NPC capacitor pools and neutralizer effects on NPC repair behavior remain unfinished. The coverage exporter records that missing consumer on all **109 hostile profiles**, alongside their pending overheating checks. Remote tracking/sensor assistance also remains in milestone 4. No new hull cohort, supply or acquisition chain is enabled.

`CapacitorWarfareRules` owns typed profile validation and two-pool calculations. Each successful pulse spends its effective capacitor cost immediately, applies the transfer/drain immediately, and saves a cooldown at its exact duration. Transmitters add their amount up to the target's available capacity; activation payment is independent of the amount received. Neutralizers remove up to the target's remaining charge. Nosferatu compare absolute remaining GJ, then drain and replenish the source up to its capacity. Equal/higher source capacitor prevents ordinary nosferatu draining; Blood Raider overrides remove that comparison. Empty targets, full recipients, zero resistance and insufficient source energy have explicit bounded outcomes. Range uses edge distance and continuous falloff. Capital nosferatu/neutralizers use `min(1,targetSignature/moduleSignatureResolution)`; ordinary profiles have no resolution penalty.

Transmitters use effect **6184**, `shipModuleRemoteCapacitorTransmitter`, amount **90** and resistance **6463** (`remoteCapacitorImpedance`), independently of remote-repair impedance. Nosferatu use **6197**, `energyNosferatuFalloff`, amount 90; neutralizers use **6187**, `energyNeutralizerFalloff`, amount **97**. Both hostile families use energy-warfare resistance **2045**. Duration/cost/range/falloff use catalog attributes 73/6/54/2044; capital signature resolution is **2451**. The catalog's common overload effect **3002** is recognized metadata, not implemented heat behavior.

Capacitor Emission Systems (**3423**) and Capital Capacitor Emission Systems (**24572**) each apply their earned 5% per-level capacitor reduction through their own required-skill selector. Capital transmitters require both skills, so both multipliers apply once; capital nosferatu/neutralizers retain their actual ordinary-emission requirements. Hull energy modifiers now have an operational consumer on the **18 already-admitted energy-bonus hulls**. Pinned Blood Raider effect **5854** assigns attribute **1945** from the hull onto fitted nosferatu modules using operation 7. The parser accepts that specific group/attribute/source assignment; activation reads the effective module flag. Capital nosferatu signature overrides continue through the module's effective resolution field. No generic unknown assignment or unsupported hull effect is admitted.

The World operation validates active ownership, online high-slot membership, earned prerequisites, live source and target, lock, system and range before committing payment. Offensive immunity and assistance restrictions are distinct. Transfer assistance reuses the same safety, remaining-timer inheritance and engagement rules as remote repairs through `AssistancePersistence`. Hostile pulses use existing player aggression rules and ordered drone-module/incoming triggers, including attempts which drain no energy. Unsafe or invalid requests preserve both pools, cooldowns, active state and aggression; no event publishes before commit. `WorldShipEnergy`, `WorldWeaponCooldown` and `WorldActiveModule` are reused without a migration. Resident resource projection/checkpoint boundaries preserve same-tick changes, rollback and competing-command serialization. Restart retains resource changes and paid cooldowns, clears active modules and never replays a pulse.

The new exact-GJ boundary regression exposed rounding drift in the shared recharge curve when elapsed time was zero: two saved 1,000-GJ pools with different capacities could compare as unequal and incorrectly permit an 8-GJ nosferatu drain. `ChargedResource.Recharged` now returns the exactly clamped saved balance at zero/nonpositive elapsed time when a positive recharge duration exists. Positive-elapsed recharge retains the existing exponential curve; the clock is not rounded. Direct curve cases and the real two-ship activation regression cover this correction.

`CapacitorWarfareHandler` owns native repeats, paid shutdown and cancellation; the shared activation router and pilot coordinator advance/clear it alongside existing modules. Manual stop finishes the paid interval without a third pulse. Lock loss, source travel/warp, committed offlining, ship changes and disconnect stop future pulses without refunds. Targeted `effects.EnergyTransfer`, `effects.EnergyVampire` and `effects.EnergyDestabilization` graphics replay through shared contacts and snapshots; only the hostile graphics are offensive. Incoming HUD slots distinguish `ewEnergyVampire` and `ewEnergyNeut`. The bounded contact registry is indexed by recipient and module, shares unchanged arrays and expires at exact deadlines. Dirty recipient events read current committed capacitor rather than replaying an old balance. Unchanged warmed source/recipient frames perform no SQL, connection opens or fitting recalculations.

Sources: pinned catalog fingerprint **45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA**, including all module effects/attributes, emission skill selectors **5607/2356** and hull modifier selectors. `tools/Export-CapacitorModuleCatalog.py` reproduces the 154-profile fixture, including excluded mutation templates, relevant hulls and prerequisite closure. Inert inspection of staged `dogma/effects/__init__.pyj` and `buffBarConst.pyj` confirms both native energy slots; catalog effect guids establish graphics. The client archive is the same verified build-3662168 SHA-256 recorded in the preceding checkpoint. CCP's [Odyssey 1.1 balance explanation](https://www.eveonline.com/news/view/28-ships-later) establishes the absolute-GJ nosferatu comparison. The historical [Revelations 2.2 explanation](https://www.eveonline.com/es/news/view/more-balancing-changes-for-revelations-2.2) separates NPC nosferatu drains from neutralizer effects on NPC repair chance; those consumers remain open here. [EOS's nosferatu effect](https://github.com/pyfa-org/eos/blob/c2cc80fd3b1951ac44be3702d59e5047cc7fa494/eos/eve_obj/effect/neut/energy_nosferatu_falloff.py) independently reads the override from module attributes; its fitting-rate calculation is not a server simulation. Existing Carbon-reviewed Blue/Destiny packet construction is reused, without codec or movement changes. No client was launched or controlled.

**Automated validation:** Tool/solution restore and solution builds passed with zero warnings/errors. The **400-case affected run** passed before the zero-elapsed recharge correction (**260.25 seconds** test runner, **262.01 seconds** restore/build/test sequence). After that correction and the fixture lifecycle repairs, the **275-case resource follow-up** passed (**54.85 seconds** runner, **56.31 seconds** sequence), covering the final capacitor code, remote and local repair dependencies, capacitor boosters, mining/fleet fixtures, and NPC neutralizer resource/checkpoint boundaries. The unchanged 200-case hull-bonus matrix was not repeated after the recharge correction. Both Python policy suites passed (**8 catalog**, **9 formatting** cases; **0.95 seconds** combined command time). Formatting verification passed across **1,045 files**, including the 140-column check, in **16.03 seconds**. Evidence checks verified **461 local documentation links**, new anchors and byte-identical fixture reproduction in **0.23 seconds**. The fixture SHA-256 is **EA9EC14FCD15E84FB569D994A846865B7D752C86B48C67CD4588F2FDC387CC1A**. Production exports retain **235 hull admissions**, **800 charges** and **76 combat drones**, while increasing module/rig admissions from 3,204 to **3,350**; exactly 146 module records and 18 existing hull capability records change. The zero-SQL frame assertions cover unchanged frames, not paid command transactions. No full .NET suite was requested or run.

The broad affected filter was:

```text
FullyQualifiedName~Eden.Protocol.Tests.Combat.CapacitorWarfare|FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SmallHullBonusTests|FullyQualifiedName=Eden.Protocol.Tests.Persistence.CombatHullTests.EverySupportedBonusUsesItsCatalogSelectorAndEarnedAmount|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingCapabilityRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingConstraintTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ModuleFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipContentCoverageTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.DogmaGraphTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogFittingReadTests|FullyQualifiedName=Eden.Protocol.Tests.Hosting.ServerServicesTests.SharesWorldAndGateButIsolatesPilotSessions
```

The final resource filter was:

```text
(FullyQualifiedName~Eden.Protocol.Tests.Combat.CapacitorWarfare&FullyQualifiedName!~AdmittedEnergyHullBonusesConsumeTheirEarnedModifiersOnce)|FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Repair.ShieldBoostTests|FullyQualifiedName~Eden.Protocol.Tests.Repair.ArmorRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Repair.HullRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Ammunition.CapacitorBoosterTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotFleetTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTests|FullyQualifiedName=Eden.Protocol.Tests.Combat.NpcEwarTests.MultipleNeutralizersClampToAvailableChargeAndAnInvalidLaterDrawRollsBackEarlierDrain|FullyQualifiedName=Eden.Protocol.Tests.Combat.NpcEwarTests.CheckpointsRetainSpentCapacitorAndRestartClearsAllLiveEffects
```

Development began with the exact pure payment method, catalog-admission method and native dispatch method, then expanded to resource, safety, hull-selector, persistence and protocol boundaries. Earlier builds exposed missing imports. Earlier native runs exposed the missing central activation route, now connected. A recipient test incorrectly opened nested database operations inside its test transaction; attributes and IDs now come from the surrounding context. Hull validation exposed the real module-scoped nosferatu assignment plus missing ordinary weapon fixture inputs; these are now covered by actual admitted hulls. One lifecycle test initially attempted the later in-space refitting API; it now exercises committed module membership invalidation. The equality regression reproduced an incorrect 8-GJ drain before the zero-elapsed correction. Resource follow-ups exposed old mining/Venture fixture catalog edits extending into world operations and restart tests reconciling a running world; catalog publication and stopped-world reopen helpers now enforce the real boundaries. The corrected mining/fleet classes passed 27 cases independently, then in the final resource selection. Earlier failed and interrupted expansions are not counted as passing runs.

**Live acceptance:** Not performed; agent client testing is disabled. Native rendering, input and gameplay feel remain unverified.

**Optional maintainer checks:** On copied saves, observe energy beams, capacitor bars and distinct incoming NOS/neut indicators between two pilots; check manual stop versus lock-loss cancellation; compare a Blood Raider nosferatu against a target with less remaining capacitor.

## NPC capacitor pools and drains, November 7, 2026

Milestone 4's NPC capacitor checkpoint extends all **55 static nosferatu** and **54 static neutralizers** to live NPC ships with verified capacitor profiles. Transfers remain player-to-player. No hull or module admission changes: the production inventory retains **235 hulls**, **3,350 modules/rigs**, **800 charges** and **76 combat drones**. Exactly **109** coverage records change. The remaining **54** energy-consumer failures identify neutralizer suppression of NPC repair chance; that formula remains evidence-blocked. Overheating and remote tracking/sensor assistance retain their separate unfinished milestones.

`NpcCapacitorRules` reads nominal capacity **482** and recharge duration **55** and uses the existing charged-resource curve. Catalog attribute **18** binds charge to maximum attribute 482 and recharge-time attribute 55. A new identity starts at full capacity; subsequent reads recharge the saved balance at exact elapsed time and preserve exact charge at zero elapsed time. Invalid/nonfinite values and positive-capacity profiles without a verified positive recharge duration are rejected. Zero-capacity actors have an inert pool. Every admitted ordinary NPC spawn profile has a valid nominal profile; this does not admit arbitrary structures or wreck-like Entity definitions with incomplete recharge data.

Schema **103** adds `WorldNpcEnergy`, keyed by NPC identity with charge and update time and a cascading `WorldNpc` foreign key. Pools are saved lazily on capacitor commands rather than updated by a per-frame SQL loop. Transactions project resident state before validating live targets and commit source payment, target charge, cooldown, active module, NPC hostility and ordered drone triggers together. Rejections preserve those fields and publish no resource event. NOS uses the same absolute-GJ gate and fitted Blood Raider override as player targets; neutralizers clamp to available charge. Both retain edge distance, falloff, resistance and capital signature scaling. NPC attacks use NPC aggression consequences without player-versus-player timers, HP damage contributions or bounty credit. Only the source receives a personal capacitor notification.

Checkpoints retain the saved pool and paid cooldown. Restart clears live module activity without replaying payment or drain. A replacement NPC identity starts a fresh pool; deleting an NPC cascades its saved energy row. Ordinary NPC weapon and repair AI remain independent of this nominal pool. NOS does not suppress repairs. Neutralizer repair suppression is deliberately unimplemented until its amount, chance and recovery rules can be established; the nominal pool is not substituted for that private formula.

Native cycles carry an explicit NPC target kind, reuse the existing offensive energy graphics, and avoid registering a personal incoming HUD for NPC recipients. Repeats revalidate locks, source state and NPC availability. NPC warp state now includes the shared contact's authoritative `Warping` state as well as transit membership, so a warp without a current course also cancels the next pulse. Paid shutdown and loss/warp cancellation preserve payment already committed. Twelve unchanged warmed session frames assert zero SQL commands, connection opens and fitting calculations; paid command transactions remain outside that claim.

Evidence: the pinned catalog fingerprint remains **45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA**, and inert client inspection uses the build-3662168 archive SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. CCP's historical [Revelations 2.2 explanation](https://www.eveonline.com/es/news/view/more-balancing-changes-for-revelations-2.2) distinguishes NPC energy leeching from neutralizer suppression of repair chance; its [Odyssey 1.1 explanation](https://www.eveonline.com/news/view/28-ships-later) establishes the absolute-GJ NOS gate. NPC capacitor-level attributes **1894–1897** and neutralizer size modifiers exist in the catalog, but no exposed modifier program establishes their repair formula. Client inspection found their constants, not an authoritative server implementation. The independent historical [EVEmu NPC implementation](https://github.com/EvEmu-Project/evemu_Crucible/blob/f55b488a006e3090470d3b481aee47a1d7a0dade/src/eve-server/npc/NPC.cpp) initializes capacitor from capacity; its [AI implementation](https://github.com/EvEmu-Project/evemu_Crucible/blob/f55b488a006e3090470d3b481aee47a1d7a0dade/src/eve-server/npc/NPCAI.cpp) keeps repair probabilities separately. These were read as supporting historical evidence, with no source copied. Carbon's public repositories expose no private NPC gameplay formula; existing Carbon-reviewed Blue/Destiny packet construction is reused without codec or movement formula changes.

**Automated validation:** Tool restore, solution restore and solution build passed with zero warnings/errors. The final **237-case affected selection passed** in **61.26 seconds** for the test command and **62.70 seconds** for restore/build/test together. It includes NPC pure rules, player/NPC capacitor operations, target rejection and unchanged-state checks, same-tick competing modules, all ordinary spawn profiles, edge/falloff/resistance/signature boundaries, migration/reopen/checkpoint behavior, native cancellation, NPC repair/EWAR and shared scene/mining dependencies. The unchanged 18-case energy hull-bonus matrix was excluded. Both Python policy suites passed (**8 catalog**, **9 formatting** tests; **0.90 seconds** combined). Formatting verification passed **1,051 files**, including the 140-column check, in **14.40 seconds**. No full .NET suite was requested or run.

The production coverage export reproduced byte-for-byte, and documentation checks verified **464 local links and anchors**. Development began with the exact NPC pulse method, then expanded through pure-rule, persistence and native boundaries. Initial failures exposed a missing NPC home anchor and an omitted encounter source in the simulated client fixture. Native cancellation exposed authoritative warp states absent from the transit set; shared contact lookup now covers them. An initial final selection passed 236 cases and failed the existing NPC repair restart test because it reconciled a still-running world. The fixture now stops its live owner before advancing the offline clock; both exact restart variants and the complete final affected selection passed. Earlier failed/interrupted selections are not counted as passing runs.

The final affected filter was:

```text
(FullyQualifiedName~Eden.Protocol.Tests.Combat.CapacitorWarfare&FullyQualifiedName!~AdmittedEnergyHullBonusesConsumeTheirEarnedModifiersOnce)|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcCapacitorRuleTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcEwarTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.PlayerEwarNpcTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcSceneUpdateTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.NpcMiningSessionTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipContentCoverageTests|FullyQualifiedName~Eden.Protocol.Tests.Fixtures.TestWorldSeedTests|FullyQualifiedName=Eden.Protocol.Tests.Hosting.ServerServicesTests.SharesWorldAndGateButIsolatesPilotSessions
```

**Live acceptance:** Not performed; agent client testing is disabled. Native rendering, input and gameplay feel remain unverified.

**Optional maintainer checks:** On copied saves, observe NOS gain against a locked NPC; compare manual stop with lock loss or NPC warp; confirm targeted energy graphics disappear after cancellation.

## Remote-assistance calculation foundation, November 7, 2026

Milestone 4's next foundation covers the calculations for all **eight static remote tracking computers** (group **209**) and **eight remote sensor boosters** (**290**) in build 3662168. `RemoteAssistanceRules` defines their typed cycle/range/bonus profiles, continuous falloff and recipient modifiers. These modules remain unadmitted until their authoritative World operation, saved effect lifecycle and native controller are connected and validated. No production coverage or hull/module admission changes; no schema migration occurs in this foundation.

Tracking effect **6428**, `shipModuleRemoteTrackingComputer`, projects optimal, falloff and tracking percentages onto the recipient's location modules requiring Gunnery. It does not boost the recipient hull or missile ammunition. Sensor effect **6427**, `remoteSensorBoostFalloff`, projects targeting range, scan resolution and all four sensor strengths onto the recipient ship. Recipient remote electronic assistance impedance **2135** scales both families. Range uses the existing continuous `0.5 ^ (((edgeDistance - optimal) / falloff) ^ 2)` strength convention outside optimal, with exact optimal and zero-falloff boundaries. These are positive percentage modifiers in the recipient's ordinary dogma graph, sharing stacking order with comparable local bonuses rather than receiving an independent exemption.

Scripts use existing tracking **907** and sensor **910** charge families. The fixture includes Optimal Range **28999**, Tracking Speed **29001**, Targeting Range **29009**, Scan Resolution **29011** and ECCM **41155**. Their real catalog modifiers concentrate bonuses on the source module before projection. They remain nonconsumable script definitions; this foundation does not enable loading them into these still-unadmitted remote modules. Invalid/nonfinite cycle, range, cost, bonus and application inputs fail explicitly.

Sources: inert inspection of the pinned `remoteTrackingComputer.pyj.BaseRemoteTrackingComputer` confirms three post-percent Gunnery location selectors; `sensorFalloff.pyj.BaseSensorFalloffEffect` confirms the six ship attributes. The archive was hash-verified again as **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Catalog fingerprint remains **45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA**; target attribute metadata establishes shared stacking, and the tracking effect plus sensor module `remoteResistanceID` field identify impedance 2135. CCP's [March 2016 patch notes](https://www.eveonline.com/de/news/view/patch-notes-for-march-2016-release) establish continuous strength reduction in falloff rather than random electronic-warfare success. Its [Trinity script record](https://www.eveonline.com/news/view/eve-trinity-features-improvements-and-balance-changes-1) establishes shared nonconsumable scripts for local and remote support. No Carbon-owned codec, transport or Destiny simulation changes occur here.

`tools/Export-RemoteAssistanceCatalog.py` reads the installed catalog in read-only mode and rejects an output path that would overwrite its input. It exports the **16 modules**, **five scripts**, prerequisite closure and relevant hull/attribute/effect definitions into the **39-type** `RemoteAssistanceCatalog.json` fixture. Regenerate with:

```powershell
$catalog = Join-Path $env:LOCALAPPDATA 'Eden\catalog.sqlite'
python tools/Export-RemoteAssistanceCatalog.py --catalog $catalog
```

**Automated validation:** Tool/solution restore and solution build passed with zero warnings/errors. The final **92-case affected selection passed** in **20.64 seconds** for the test command; restore/build/tests, both Python policy suites and formatting verification together took **39.92 seconds**. The selection covers all **38** new profile/calculation/script cases plus existing support-module, dogma-graph and production-coverage dependencies. Both Python suites passed (**8 catalog**, **9 formatting** cases); formatting verification passed **1,053 files**, including the 140-column check. Fixture export reproduced byte-for-byte, catalog bytes remained unchanged, and input-overwrite rejection passed in **4.84 seconds**. Fixture SHA-256: **8AB1794D0DDCED35D227DBD1085A853E29D85508A57E97C14E13C52C8F6FA968**. Documentation checks verified **467 local links and anchors**.

Development started with the exact `RemoteAssistanceRuleTests.TrackingChangesOnlySelectedGunneryModulesAndUsesRecipientImpedance` filter. An initial build used the wrong test catalog accessor; the fixture now resolves its catalog through `WorldDatabase`. Operational persistence, payment, safety inheritance, live lifecycle and native remote-assistance behavior are outside this foundation and remain unfinished. No full .NET suite was requested or run. The final affected filter was

```text
FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteAssistanceRuleTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SupportModuleTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.DogmaGraphTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipContentCoverageTests
```

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None for this calculation foundation; these modules are not enabled yet.

## Player remote tracking and sensor assistance, November 7, 2026

Milestone 4's remote electronic assistance operation enables all **eight static remote tracking computers** (group **209**) and **eight remote sensor boosters** (**290**) across their published static tiers. The preceding calculation foundation is now connected to authoritative payment, saved effect membership, recipient fitting and native cycles. Targets are other pilots' live ships; NPC, drone, structure and self assistance are not admitted. Overheating remains unfinished. NPC neutralizer repair suppression remains evidence-blocked, so this checkpoint does not close milestone 4 or the full completion program.

The production export retains **6,079 entries**, **235 admitted hulls**, **800 charges** and **76 combat drones**, while module/rig admissions increase from 3,350 to **3,366**. Exactly **18 entries** change: these 16 modules and the two future logistics hulls' remote selector classifications. Scimitar and Oneiros move from an unknown-selector evidence block to their planned T2 cohort; they remain unadmitted. The 54 neutralizer repair-suppression consumer checks remain unfinished.

Tracking effect **6428**, `shipModuleRemoteTrackingComputer`, modifies the recipient's fitted modules requiring Gunnery, including their effective optimal, falloff and tracking attributes. Sensor effect **6427**, `remoteSensorBoostFalloff`, modifies targeting range, scan resolution and all four ship sensor strengths. The existing dogma graph owns positive/negative stacking and target attribute bounds. Range strength is sampled at each paid activation/repeat using current edge distance; recipient remote electronic assistance impedance **2135** is read through the current recipient graph. It remains distinct from remote repair and capacitor impedance. Both generic assistance restrictions and the pinned modules' disallow-against-EW-immune policy **1798** are enforced. Unknown effects, altered policy shapes, mutation templates and unverified restrictions fail admission.

All five existing tracking/sensor scripts retain their actual source-module modifiers. They concentrate range/tracking, targeting range/scan resolution or sensor strength before projection and are never consumed by paid cycles. Loading/unloading is rejected while the module remains active or its paid cycle/reload is unfinished. Sensor Linking (**3433**) applies its earned 5% capacitor reduction once through the existing required-skill selector. No new hull cohort is enabled. The **four remote tracking selector effects on each of Scimitar and Oneiros** now classify as operational remote electronic assistance and parse through the generic hull graph; their T2 assembly and real-budget fits remain in milestone 15.

Schema **104** adds `WorldRemoteAssistance`, keyed by module with source pilot/ship, recipient ship, system and a named immutable contact snapshot. Activation validates selected ownership, online medium-slot membership, prerequisites, compatible scripts, live source/recipient, lock, system, targeting range and effect range before saving. Capacitor payment, assistance safety/timer consequences, exact cooldown, active marker and recipient bonus membership commit together. It reuses `AssistancePersistence` rather than hostile player aggression; unsafe assistance leaves resources, timers, cooldown and recipient attributes unchanged. Repeats replace one module's contact atomically and do not accumulate stale bonuses.

SQL membership triggers clear effects when the source module leaves its fit, goes offline, changes ownership/type, loses its active marker, or when either ship docks, changes selection/ownership or leaves the saved system. Recipient fit revision and shared incoming state invalidate in the same transaction; repeated reads before another session frame already see the removal. Coordinate-only movement preserves membership. Trigger-generated changes roll back with the owning command. Checkpoints preserve payment and deadlines; initialization clears live effects and activation markers without refund, offline accumulation or replay.

`RemoteAssistanceHandler` is the selected-pilot native controller, routed by the common activation owner and advanced/cancelled by the pilot coordinator. Paid repeats use one HUD activation, refresh effective source/recipient attributes, and preserve paid manual shutdown. Missing locks, warp, disappearance, committed offlining, ship loss and disconnect cancel further pulses. Late frames start at most one new paid cycle at the current time. The standard dogma prime discovers the controller through `IModuleEffectSource`. Targeted `effects.TurretWeaponRangeTrackingSpeedMultiplyTarget` and `effects.ElectronicAttributeModifyTarget` graphics are nonoffensive and replay through shared contacts/snapshots. Incoming `OnEwarStart`/`OnEwarEnd` use the pinned assistance slots `remoteTracking` and `sensorBooster`.

Sources: pinned catalog fingerprint **45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA**, effect metadata/graphics, script selectors, Sensor Linking and hull modifier records. Inert inspection of the same hash-verified build-3662168 archive recorded in the foundation supplies `BaseRemoteTrackingComputer`, `BaseSensorFalloffEffect` and `buffBarConst.pyj` assistance slots. The public [Carbon Destiny client update batching](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/python/destiny/net/client/_util.py) was consulted; the existing stamped packet builder and Blue codec are reused without transport or movement-formula changes. No client interpreter or game window was launched.

**Automated validation:** Tool/solution restore and the solution build passed with zero warnings/errors. The final **341-case affected selection passed** in **56.59 seconds** for the test command; restore/build/tests, both Python policy suites and formatting verification together took **77.50 seconds**. It contains **104 remote-assistance cases** (38 calculation and 66 operational/native cases) plus support modules, player EWAR, remote repairs, fitting snapshots/cache/constraints, dogma, migration, seed, ownership and DI dependencies. Twelve unchanged warmed source/recipient frames assert zero SQL commands, connection opens and fitting calculations; this excludes paid command transactions. Both Python suites passed (**8 catalog**, **9 formatting** cases). Formatting verification passed **1,062 files**, including the 140-column check, in **14.74 seconds**. Fixture export reproduced byte-for-byte, preserved catalog bytes and rejected input overwrite in **2.48 seconds**. The updated 39-type fixture includes the assistance/immunity metadata, with SHA-256 **E5D13D07E4805ABD398C2FDDCCABD72570FAD9E1E3BE2C1696F12DF0012B9917**. Documentation checks verified **523 local links and anchors**. No full .NET suite was requested or run.

Development began with the exact `RemoteAssistanceTests.PaidActivationAtomicallyChangesOnlyTheRecipientAndRetainsExactCooldown` filter, followed by exact native dispatch, membership, migration and falloff filters. Initial development exposed an over-budget targeting-range fixture, missing relational attribute rows for perturbed metadata, a detached catalog edit, a nested test helper transaction and station-coordinate use in a space-range assertion; the fixtures now publish metadata explicitly and capture identities/current positions at the correct boundary. Immediate membership tests led to atomic trigger cleanup instead of waiting for a source frame. Legacy migration fixtures remove the newer cross-table assistance triggers before reconstructing their historical schemas. Earlier failed selections are not counted as passing results. The final affected filter was

```text
FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteAssistance|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SupportModuleTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.PlayerEwar|FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteRepair|FullyQualifiedName~Eden.Protocol.Tests.Combat.FittingSnapshotTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.ResidentFitTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ModuleFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingConstraintTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingCapabilityRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.DogmaGraphTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipContentCoverageTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Fixtures.TestWorldSeedTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting.DataModelOwnershipTests|FullyQualifiedName=Eden.Protocol.Tests.Hosting.ServerServicesTests.SharesWorldAndGateButIsolatesPilotSessions|FullyQualifiedName=Eden.Protocol.Tests.Combat.CapacitorWarfareTests.NativeCyclesRepeatWithOneHudActivationAndReplayTargetedEffects
```

**Live acceptance:** Not performed; agent client testing is disabled. Native rendering, input and gameplay feel remain unverified.

**Optional maintainer checks:** Observe recipient weapon/sensor tooltips and the two assistance indicators; compare script changes after paid shutdown; observe beam cleanup after lock loss or warp.

## Ship content coverage milestone 1, November 7, 2026

The new [ship and module completion program](../feature-notes.md#ship-and-module-completion-program) resumes with an offline, typed inventory. `--export-ship-content-coverage <catalog.sqlite> <output.json>` reads the catalog without opening a saved world or starting listeners. It records production admission separately from capability completion and assigns missing work to the agreed 23 milestones. Unknown families/effects remain explicit evidence blockers. Structure equipment, structure fighters/charges, moon-survey and Entosis outcomes are external dependencies. The initial November export deferred Abyssal profiles and festival content and listed the four Lux weapon definitions as nonfunctional. The report does not certify native acceptance or economic supply. [Current Lux weapon coverage](combat.md#integrated-drifter-weapons)

The committed [snapshot](../ship-content-coverage.json) contains all **6,079 published entries** across ships, modules/rigs, charges, drones, subsystems, structure modules and fighters. Source fingerprint: **45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA**. An independent read-only SQL/typed-source comparison confirms the exact ID set, with no missing or duplicate published entries. A second process produced byte-identical JSON (SHA-256 **DC27161DD736F4EC3D4170BCC87083DE29D9AD2B2F5AF1F6C0ADFFEBAC2BFBD8**).

Production admission is **235 hulls**, **3,144 modules/rigs**, **800 charges** and **41 drones**. Missing overload mechanics remain visible on otherwise supported modules. Drone/exploration/salvage rigs retain fitting/modifier coverage separately from unfinished consumer coverage. The old Tech I report no longer unconditionally defers the two working Brutix drone bays; it still retains genuinely missing drone bonuses/roles. Unclassified hull effects retain their IDs and earlier successful assembly checks. Ammunition loading and the new report share the same admission predicate rather than maintaining a second whitelist.

Source evidence is the pinned catalog plus the actual hull, fitting, rig, drone, turret/missile charge and script validators. This offline inventory adds no native wire behavior or simulation mechanics; the previously documented Carbon references remain unchanged. No client or running world was accessed. An initial export used a nonexistent project-relative output directory and failed without writing a report; the documented absolute-path invocation and final exports succeeded.

**Automated validation:** tool/solution restore passed; solution build passed with zero warnings/errors (3.15 seconds). The final focused filter passed **151 tests in 37 seconds**, including six new inventory tests, ammunition, capacitor boosters, scripted support, missile fitting, rigs and the three existing hull-cohort audits. Development began with the exact `ShipContentCoverageTests.PublishedInventoryRetainsUnknownExternalDeferredAndNonfunctionalEntries` filter. Final filter:

```text
FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipContentCoverageTests|FullyQualifiedName~Eden.Protocol.Tests.Ammunition.AmmunitionTests|FullyQualifiedName~Eden.Protocol.Tests.Ammunition.CapacitorBoosterTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SupportModuleTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.MissileFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipRigTests|FullyQualifiedName=Eden.Protocol.Tests.Persistence.UtilityHullTests.CohortIncludesEveryIndustrialAndUtilityHullWithExplicitCapabilities|FullyQualifiedName=Eden.Protocol.Tests.Persistence.SmallHullTests.CohortIncludesEverySmallTechOneEntryAndEveryEffectHasAnExplicitOwner|FullyQualifiedName=Eden.Protocol.Tests.Persistence.CombatHullTests.CohortIncludesEveryMediumAndLargeCombatHullWithExplicitCapabilities
```

Both Python suites passed (eight catalog-policy/setup tests in 0.623 seconds and nine formatting-policy tests in 0.017 seconds); formatting verification passed. Export reproduction took approximately nine seconds. Tests cover unpublished/out-of-category exclusion, unknown-family retention, external/deferred/nonfunctional classification, supported drone bays and rigs, EWAR/overload separation, missing effect definitions, unclassified hull roles, deterministic ordering, unchanged catalog bytes and input-overwrite rejection. The full .NET suite was not requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None; this milestone adds offline diagnostics and shares an existing admission predicate.

## Ship content milestone 2: hull and fitting foundation, November 7, 2026

Generic `HullSupportRules` now consume explicit tech-level cohorts. Assembly and bonus loading no longer hard-code T1 eligibility. The enabled cohorts still admit precisely the same **235 IDs**, and future T2/T3/capital cohorts need explicit declarations plus verified capabilities. World caches admission by catalog generation and rejects missing effects, unclassified hull modifiers and unsupported operational modifier shapes. Known deferred roles remain visible on already admitted hulls. Invalid stored operational profiles cannot silently receive the legacy corvette bonus path.

Typed ship restrictions validate all 20 group and 12 type alternatives before numeric conversion. Pilot prerequisites remain independently checked by fitting operations. Effective group/type fitted limits now apply to the entire committed fitting, including existing members. Hull assignment modifiers can raise or lower those limits. Attribute **978** (`maxGroupOnline`) is separate: its lowest declared effective value across all fitted members governs the number online, even if the restrictive member is offline. An explicitly assigned zero permits no online modules; absence means no online limit. Explicit online requests reject excess without notifications or state changes. Fitting/attribute changes that lower the limit offline excess members using Eden's existing highest-item-ID tie break and emit ordinary online-state changes. Slot/hardpoint capacity, allocation and final validation use a coherent graph snapshot. Losing an occupied slot rejects the change without dropping equipment.

Evidence: hash-verified build-3662168 archive **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Inert inspection of `dogma/items/locationDogmaItem.pyj` confirms `CheckCanOnlineItem`, `_GetLowestMaxGroupOnlineDict`, `_OfflineExcessModulesInGroup` and type-attribute presence checks; the minimum includes offline fitted items. `eve/common/script/dogma/baseDogmaStaticSvc.pyj.CanFitModuleToShipTypeOrGroup` confirms alternative group/type admission. `clientDogmaLocation.pyj.CheckCanFitByShipAndType` distinguishes fitted group/type limits. Catalog effect **8029** assigns **1544/978** from hull attribute **793** to capacitor-booster group **76**, establishing the supported hull assignment shape. Hull parsing admits post-assignment only for these fitted/online limit targets; it does not generally enable unknown assignment effects. No Blue/Destiny behavior changes; preceding Carbon references remain applicable.

**Automated validation:** tool/solution restore and solution build passed with zero warnings/errors (3.05 seconds). **93 focused tests passed in 18 seconds**, including 14 new typed-rule and real-world/protocol regressions. They cover exact cohort boundaries, future-tech declarations, every ship-restriction slot, malformed IDs/limits, mixed-type counts, zero versus absence, offline minimum limits, hardpoints and occupied slots, hull-modified allowances, inventory rollback, emitted offlining notifications, rejection without notifications, and reopen persistence. Existing fitting, rig, snapshot, hull assembly and audit checks passed. The final filter was:

```text
FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingCapabilityRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingConstraintTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ModuleFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PassiveFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipRigTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.RigRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogAdoptionTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.FittingSnapshotTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipContentCoverageTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.TechOneHullTests|FullyQualifiedName=Eden.Protocol.Tests.Persistence.UtilityHullTests.CohortIncludesEveryIndustrialAndUtilityHullWithExplicitCapabilities|FullyQualifiedName=Eden.Protocol.Tests.Persistence.SmallHullTests.CohortIncludesEverySmallTechOneEntryAndEveryEffectHasAnExplicitOwner|FullyQualifiedName=Eden.Protocol.Tests.Persistence.CombatHullTests.CohortIncludesEveryMediumAndLargeCombatHullWithExplicitCapabilities
```

Development began with exact `FittingConstraintTests.HullModifiedFittedLimitAllowsTheSecondModuleAndRejectsTheThirdAtomically`, `EffectiveSlotAllocationAndCapacityRemovalShareOneAuthoritativeGraph` and `LowerOnlineLimitOfflinesExcessAndRejectedOnlinePreservesStateAcrossRestart` filters. The first allowance run exposed the unsupported hull post-assignment path, which is now implemented narrowly. A slot-fixture run failed because its no-tracking catalog edit was not saved; explicit fixture tracking corrected it. Those initial failures are not passing validation. The full .NET suite was not requested or run.

Both Python suites passed (eight catalog setup/policy cases and nine formatting-policy cases), as did formatting verification. The regenerated 6,079-entry inventory retains the exact published and admitted ID sets and state totals from milestone 1; its new SHA-256 is **4C9A2019A56BF09ED6CB66E5F2151D63908082D362406197994D994C38F4A897**. Source catalog fingerprint and saved-world schema are unchanged. This completes the common admission/constraint foundation; role-specific selectors, deployed equipment and additional hull cohorts continue with their owning milestones.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** On a copied save, optionally confirm the native fitting window reflects cascaded offlining; automated checks establish notification contents, not rendering.

## Mutadaptive remote armor repairs, November 7, 2026

Milestone 5 now implements all **five published static mutadaptive remote armor repairers** in group **2018**: 49770, 49771, 49772, 49773 and 49774. They retain their exact catalog tier, requirements, fitting costs and one-per-ship limit. Rodiva (49712) and Zarmazd (49713) remain the only permitted types. All five operate on the already admitted Rodiva within its real CPU/power/slot budgets. This adds no hull cohort: Zarmazd assembly and complete T2 role verification remain in milestone 15; overheating remains in milestone 6. Reactive hardeners and assault damage controls remain open in milestone 5. No items, skills, ISK or acquisition sources are granted.

The first paid six-second cycle uses base repair. Each additional completed-cycle continuation on the same target earns one additive step from **2796**, bounded by **2797**: the four ordinary profiles add 10% of base per step up to 150% added; Perun adds 12% up to 180% added. These are additive base-amount bonuses, not compounding multipliers. Earned Rodiva Precursor Cruiser bonuses affect amount and capacitor once, alongside Remote Armor Repair Systems' capacitor reduction. At cruiser V, the basic repairer starts at **637 HP**, caps at **1,592.5 HP**, and costs **261.5625 GJ** per cycle with both relevant skills V. Range receives the actual 525% role bonus. There is no falloff. Recipient impedance is applied to the saved cycle amount at completion, and healing clips to missing armor while preserving other health layers.

Payment, assistance consequences, deadline and cycle state commit together. A repeat requests continuation, not an arbitrary ramp step: World verifies its saved completed predecessor, source/target/module identity and system. Settlement retains a completed marker only for mutadaptive chains, so duplicate/early callbacks cannot heal or advance the ramp. A successful next payment replaces that marker with one pending cycle; failed payments roll back and the session cancels the chain. Manual deactivation finishes the paid interval, then resets; fresh activations start at base. Lock loss, leaving optimal range, offlining, travel, ship loss and disconnect cancel pending work without refund or late healing. Delayed frames settle one paid interval and start at most one new interval at the current time; elapsed time does not fabricate extra steps.

Existing `WorldRemoteRepair.CycleJson` holds named ramp/settled fields with backward-compatible defaults. Ordinary remote cycles still delete their row on settlement. Checkpoints retain committed health, capacitor and cooldowns; initialization clears all connection-owned remote work, including completed ramp markers. Restart never restores an active ramp or performs offline remote healing. Saved-world schema remains **105**. The native activation name preserves the catalog's capital S, `ShipModuleRemoteArmorMutadaptiveRepairer`, with effect **7166**. Existing module activation/priming, capacitor notifications, recipient armor updates and observer replay are reused. The catalog's two graphics, `effects.TriglavianBeam` and `effects.AttackMode`, are emitted separately through the unchanged timed special-effect format. Warm range/cancellation polling uses current shared contacts and the existing cached online lookup.

Sources: pinned build-3662168 catalog fingerprint **45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA**; `tools/Export-MutadaptiveRemoteRepairCatalog.py` exports the five profiles, both restricted hulls, recipient/baseline definitions and prerequisite/wreck closure into a 30-type inert fixture. CCP's [December 2018 release notes](https://www.eveonline.com/de/news/view/parch-notes-for-december-2018-release) establish the additional-cycle additive rule, one-per-ship limit and restricted hulls; current numeric variants come from the pinned catalog. [EOS revision c2cc80fd3b1951ac44be3702d59e5047cc7fa494](https://github.com/pyfa-org/eos/blob/c2cc80fd3b1951ac44be3702d59e5047cc7fa494/eos/eve_obj/effect/repairs/ship_module_remote_armor_mutadaptive_repairer.py) independently treats the maximum as an additional multiplier. No reference source was copied. Inert archive inspection confirmed the native remote-mutadaptive slot and TriglavianBeam implementation using code.ccp SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Carbon Destiny revision **114e89fa584f0e1a81eb0a679aabf41af8870072**, including its ordered special-effect/history handling, was reviewed; no movement arithmetic, Blue codec or Destiny wire shape changes are introduced.

**Automated validation:** Tool/solution restore and solution build passed with zero warnings/errors in **1.69 seconds**. The final **210-case affected selection passed**, including **50 new cases**, in **50.75 seconds** for the test command (feature build **1.10 seconds**). Coverage includes every static profile through and beyond its cap, actual-budget Rodiva fitting, earned skills, unchanged state after rejected fitting/payment, exact surface-range and impedance boundaries, early/duplicate completion, manual stop, failed repeats, late frames, lock/range/offline/disconnect/loss cancellation, native priming/notifications/observer replay and checkpoint/restart behavior. Warm polling asserts **zero SQL commands, connections and fitting calculations**. The focused selection was:

```text
FullyQualifiedName~RemoteRepairTests|FullyQualifiedName~MutadaptiveRepair|FullyQualifiedName~FittingCapabilityRulesTests|FullyQualifiedName~FittingConstraintTests|FullyQualifiedName~FittingSnapshotTests|FullyQualifiedName~ModuleFittingTests|FullyQualifiedName~ShipContentCoverageTests|FullyQualifiedName~FlightSessionTests|FullyQualifiedName=Eden.Protocol.Tests.Persistence.SmallHullTests.CohortIncludesEverySmallTechOneEntryAndEveryEffectHasAnExplicitOwner|FullyQualifiedName=Eden.Protocol.Tests.Persistence.CombatHullTests.CohortIncludesEveryMediumAndLargeCombatHullWithExplicitCapabilities|FullyQualifiedName=Eden.Protocol.Tests.Persistence.UtilityHullTests.CohortIncludesEveryIndustrialAndUtilityHullWithExplicitCapabilities
```

Both Python policy suites passed (**8 catalog**, **9 formatting** cases; **0.75 seconds** combined). Formatting verification passed across **1,086 files**, including the 140-character width policy. The regenerated inventory retains **6,079 entries**, the exact **235 admitted hull IDs**, **801 admitted charges** and **76 combat drones**; admitted modules/rigs increase from 3,397 to **3,402**. Exactly **six** records change: the five repairers and Rodiva's now-operational repair role. Zarmazd's entry remains unchanged because its T2 admission is still pending. All five repairers remain Partial for overheating. Fixture reproduction is byte-identical, source-catalog bytes remain unchanged, and overwriting the source is rejected (**10.54 seconds** combined evidence checks). Fixture SHA-256: **EB1F6705679156C4684393CDE96A2CBF580AC25A9F422AF1C8B1E85C84C084D4**. Local documentation links and anchors were checked. No full .NET suite was requested or run.

Development began with the exact `EveryStaticProfileUsesActualRodivaBonusesAndPaidRamping` method, then expanded to the new rule/catalog/lifecycle cases and the final affected selection. The first feature build failed on incorrect test-fixture Fit/CanAssemble call signatures; these were corrected before the five-profile test passed. An evidence assertion initially expected Zarmazd's entry to change; inspection confirmed its unadmitted capabilities remain pending, and the expectation was corrected to the actual six-record change. Neither failed check is counted as passing validation.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Optionally confirm the native Rodiva ramp presentation and both beam/ship animation effects. Automated checks establish event contents and timing, not rendering.

## Assault damage controls and reactive-hardener evidence, November 7, 2026

Milestone 5 now implements the **six ordinary static assault damage control profiles** in build 3662168, including T1/compact/enduring, T2, faction and officer tiers. Their group **60** remains shared with ordinary damage controls, so the catalog one-per-group fitted limit prevents combining an ordinary and assault damage control. The Abyssal template **52230** remains rejected. Group 60's six active profiles now map individually to Advanced Defenses in the coverage inventory; ordinary passive damage controls retain their previous classification.

| Type | Profile | Capacitor | Paid duration |
| --- | --- | --- | --- |
| 47254 | Assault Damage Control I | 32 GJ | 8.775 s |
| 47255 | EFFA Compact Assault Damage Control | 32 GJ | 8.775 s |
| 47256 | FFR Enduring Assault Damage Control | 26 GJ | 8.775 s |
| 47257 | Assault Damage Control II | 35 GJ | 10.125 s |
| 47258 | Shadow Serpentis Assault Damage Control | 30 GJ | 10.8 s |
| 84961 | Asine's Modified Assault Damage Control | 35 GJ | 12.5 s |

The exact restrictions are heavy assault cruisers (**358**), assault frigates (**324**) and the individual Herald (**97793**, electronic-attack group 893). This checkpoint enables **no hull cohort**: all eligible hulls remain outside the current 235-hull assembly set. Production coverage records these six modules as **Partial** for milestone-15 hull consumers. Tests seed existing owned Wolf, Vagabond and Herald hulls with their real catalog attributes, budgets and earned requirements; they do not claim player-reachable T2 assembly or complete hull-role acceptance. The complete T2 cohorts remain in milestone 15.

Online effect **2302** projects twelve module resonance attributes onto the ship by native pre-multiplication, covering all four damage types in shield, armor and structure. Active effect **7012**, `moduleBonusAssaultDamageControl`, post-assigns those twelve module attributes from **2746**, `resistanceMultiplier` (**0.25** on all six profiles). Activation therefore replaces the module's passive values with 0.25; it does not multiply an additional 0.25 into those passive values. Structure module attributes **974–977** map to ship structure attributes **113/111/109/110**. The shared Gameplay graph evaluates these assignments and their dependent ship multipliers. Catalog validation admits exactly those two modifier programs, fitting/online effects, restrictions and one-shot metadata; the generic passive parser is not relaxed to accept arbitrary assignments. Other armor/shield resistance modules retain their existing operator and stacking behavior. Health and damage consumers read the same committed fitting graph.

Activation validates ownership, fitted low slot, online membership, hull restriction, earned skills, hull health and capacitor. Payment, positive `WorldActiveModule.ExpiresAt` and `WorldWeaponCooldown.ReadyAt` commit atomically. The cooldown is the end of the paid interval plus the catalog **150 seconds**. Repeated Activate requests are idempotent while active; requested repeats are normalized to zero. Manual deactivation finishes the paid burst. Offlining, docking, travel, loss and disconnect clear active work while retaining spent capacitor and the original cooldown. Online passive protection remains whenever the module remains online. Checkpoints/restart retain payment and cooldown but clear active bursts; a restart cannot replay or refund activation. Cleanup matches the original paid expiry, so a delayed old controller cannot remove a newer paid burst.

This reuses world schema **105** and the existing world-owner timed expiry and SQL fallback. Resistance bonuses disappear before health/fitting reads at the exact deadline even when the source session is late. Native priming/HUD uses effect 7012, capacitor/resistance/next-activation notifications carry typed values, and observer contacts use `effects.Invulnerability`. SharedSpace prunes expired signature-suppression and assault-control contacts independently, once per expired membership, so observer refresh/re-entry cannot replay a stale burst. Warm active-membership reads use their actual active-row/item-membership dependencies.

The two **reactive armor hardeners**, 4403 and 88709, remain unadmitted and now have an explicit **EvidenceBlocked** classification. Their pinned profiles expose initial armor resonances (0.85 and 0.84 respectively), duration/capacitor, shift amount 6 and active effect **4928**, `adaptiveArmorHardener`, but no modifier program defining adaptation. Inert client inspection found constants and the current-resistance tooltip, not an authoritative server algorithm. [EOS's simulator at c2cc80fd3b1951ac44be3702d59e5047cc7fa494](https://github.com/pyfa-org/eos/blob/c2cc80fd3b1951ac44be3702d59e5047cc7fa494/eos/sim/reactive_armor_hardener.py) models fitting outcomes and averages repeated resistance states; its tick/cycle model does not establish the pinned live server's damage-sampling window, adaptation deadline and edge behavior. The [original investigator discussion](https://github.com/pyfa-org/Pyfa/issues/680) also distinguishes combat-source cases. These are useful evidence, not authority to substitute a steady fitting profile for live adaptation. No simulator source was copied, and no approximate hardener was enabled. Milestone 5 remains open on that evidence; independent overheating work can proceed.

Sources: read-only build-3662168 catalog fingerprint **45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA**; `tools/Export-AssaultDamageControlCatalog.py` exports all six static profiles, the mutation template, representative eligible/rejected hulls, ordinary controls, both reactive profiles and prerequisite/wreck closure into a **37-type** fixture. The hash-verified client archive remains SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Existing Carbon Destiny revision **114e89fa584f0e1a81eb0a679aabf41af8870072** and its ordered special-effect/history behavior are reused; no Blue codec, Destiny wire format or movement arithmetic changes are introduced. No client was launched or controlled.

**Automated validation:** Tool/solution restore and solution build passed with zero warnings/errors in **3.84 seconds**. The final affected selection passed **186 cases**, including **49 new cases**, in **37.30 seconds** for the test command (feature build **1.09 seconds**). It covers every static profile and all twelve resistance channels, exact duration/cooldown boundaries, pure invalid profiles and overflow, owned eligible-hull fixtures with unchanged budgets, restricted/duplicate fitting, rejected activation with unchanged resources, stale cleanup after a newer payment, health/damage consumers, native one-shot priming/HUD/notifications, observer expiry/re-entry, cancellation, checkpoint and restart. The selection was:

```text
FullyQualifiedName~AssaultDamageControl|FullyQualifiedName~SignatureSuppression|FullyQualifiedName~HardenerTests|FullyQualifiedName~ModuleFittingTests|FullyQualifiedName~PassiveFittingTests|FullyQualifiedName~FittingConstraintTests|FullyQualifiedName~FittingCapabilityRulesTests|FullyQualifiedName~FittingSnapshotTests|FullyQualifiedName~ShipContentCoverageTests|FullyQualifiedName~FlightSessionTests
```

Paired complete owner/observer frames use the same 50 ms clock cadence, 40 warm-up frames and 40 measured frames per sample. Online-only control took **8.14 ms** total; active control took **6.02 ms** total. Both performed **zero SQL commands, connections and fitting calculations**; this establishes the warmed budget, not a speedup claim. A separate checkpoint took **13.05 ms**: capture **0.70 ms**, projection **0.21 ms**, writing **11.68 ms**, **1,380,352 bytes**.

Both Python suites passed (**8 catalog**, **9 formatting** cases; **0.92 seconds** combined). Formatting verification passed across **1,095 files** in **14.46 seconds**, including the 140-character width check. The reproducible inventory retains **6,079 entries**, the exact **235 admitted hull IDs**, **801 charges** and **76 combat drones**. Admitted modules/rigs rise from 3,402 to **3,408**. Exactly **eight** entries change: six assault controls become admitted/Partial with their T2 consumer dependency, and the two reactive profiles become EvidenceBlocked. Fixture reproduction is byte-identical, source catalog bytes remain unchanged, and source overwrite is rejected (**9.70 seconds** combined evidence checks). Fixture SHA-256: **EA935F671A99E30EB1FBB006E1A1368E2D0CC3EFEB4DF0D42AE05001DD1F5EAD**. Local documentation links and anchors were checked. No full .NET suite was requested or run.

Development began with the exact six-profile lifecycle method before expanding to the new rule/protocol/consumer cases. The first expanded run passed 46 of 47 cases and exposed an open audit SQL reader when nested catalog definitions initialized. Materializing the query fixed the immediate failure. The catalog-policy gate then rejected that direct feature-table access; the final implementation enumerates typed source records through the shared catalog boundary, with its exact coverage regression and all final checks passing. A formatting failure identified a long evidence string, which was split without an exception. A 185-case selection passed before the shared-reader correction; the final 186-case selection covers that correction and the additional stale-cleanup regression. Failed/intermediate checks are not counted as final validation.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** After eligible T2 hull admission, optionally check the native resistance/cooldown display and burst graphics. Automated event verification does not establish rendering.

## Reactive armor hardeners

Build 3662168 publishes the Reactive Armor Hardener (4403) and the Xarasier Reactive Armor Hardener (88709).
Both occupy a low slot and share the catalog's one-per-group fitting limit. The first paid cycle starts at the
catalog's four equal armor resonances of 0.85 and 0.84 respectively. The base cycles cost 42 GJ over 10 seconds and
28 GJ over 8 seconds. Resistance Phasing applies its catalog cost and duration modifiers. The native overload program
shortens the funded cycle and generates rack heat through the existing overload owner.

Each cycle records the effective EM, explosive, kinetic and thermal damage absorbed by armor. Shield absorption and
structure damage leave the sample unchanged. A funded repeat ranks the completed sample, redistributes resistance from
the lowest-ranked channels toward the highest-ranked channels, and starts a fresh sample. The catalog six-point shift
limits each donor, and a single recipient can receive the combined donations. An empty sample preserves the current
distribution. At the paid deadline the old bonus ends, while a repeat can use that cycle's sample. Stopping or restarting
clears the distribution. The live module's four values feed the fitting graph and native tooltip notifications.

The pinned `adaptiveHardener.pyj` applies four armor resonance pre-multipliers, placing them in the same stacking group as
Damage Controls. The native effect is `adaptiveArmorHardener` (4928) with observer graphic `effects.ArmorHardening`.
The pinned client leaves damage sampling and redistribution to the server. Eden follows the behavior described by local
EVE.js 261108.1 `reactiveArmorHardenerRuntime.js` (SHA-256 prefix `64f316c12e68`) and `activeShipModifiers.js`
(`260739f3c320`), including reading the absorbed armor mix and using channel order to resolve ties.
[EVE University tanking](https://wiki.eveuniversity.org/Tanking) ·
[EVE University stacking penalties](https://wiki.eveuniversity.org/Stacking_penalties) ·
[EOS resistance model](https://github.com/pyfa-org/eos/blob/c2cc80fd3b1951ac44be3702d59e5047cc7fa494/eos/sim/reactive_armor_hardener.py)

### Automated validation

The exact `ReactiveArmorHardenerTests` lifecycle and redistribution methods and the exact
`AssaultDamageControlRuleTests.CoverageCompletesSixAssaultAndBothReactiveProfiles` method passed four cases in 14.59 seconds.
The separate exact overload, stacking and checkpoint test passed in 10.59 seconds. The warmed armor-hit and subsequent fitting
read used zero SQL commands, connections and fitting calculations. The two exact fitting-cache and fallback-expiry checks
passed in 8.32 seconds after batching the existing expiry queries into a single SQL command. The cache check reproduced
10 warm commands against a budget of nine on unmodified `34f2bd48`.

The adjacent hardener, active defense, fitting snapshot and overload fitting selection passed 145 of 146 cases in 53.71 seconds.
`SignatureSuppressionOperationTests.AnUnrelatedResidentTransactionCannotPublishAnExpiredDefenseToAnotherSystem` failed the
same owner-wait assertion in a separate run on `34f2bd48`.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

Take a few cycles of single-type armor damage with a reactive hardener active and check the shifted values in its tooltip.

## Overheating calculation foundation, November 7, 2026

Milestone 6 begins with pure typed heat rules and immutable catalog overload programs. This checkpoint does **not** enable overheating: native module/rack toggles, paid-cycle integration, authoritative rack heat/damage, saved module condition, burnout and nanite paste repair remain open. Existing fitting admission, active bonuses, health, inventory and saved-world schema **105** are unchanged. The production coverage export keeps all existing overheating checks false while recording whether their calculation profile validates.

`OverloadCatalog` reads the shared typed catalog boundary and requires a published, admitted non-rig module, excluding Abyssal templates. All **1,826 currently admitted heatable profiles** have one overload effect, spanning **19 distinct native programs**. Each program contains only its own module's percentage modifiers (category 5, `itemID`/`ItemModifier`, operation 6). Unknown domains, selectors, operators, oversized/unnamed attributes, duplicate targets and missing/nonfinite bonus sources remain rejected. Ordinary damage controls, assault damage controls and signature suppressors have no overload program and remain outside this cohort. Valid profiles retain the actual module HP, heat damage, heat absorption, Thermodynamics requirement and immutable target/source bindings.

The programs cover weapon rate/damage, cycle duration, armor/shield repair amount, resistance bonuses, range, propulsion, ECM, tracking/sensor/painter strength, missile guidance and omnidirectional drone tracking links. Modifiers continue to reference effective source attributes inside the Gameplay graph; a future hull/skill modifier can change an overload bonus without replacing it with a hard-coded constant. They target only the intended module and do not change adjacent modules' bonus attributes. No such modifiers are added to live fittings yet. Thermodynamics (**28164**) has its verified 3195 level-scaling and 3196 location-damage selector shape: its -5% per earned level reduces module heat damage, not rack heat generation. The typed damage rule supports levels 0–5 and rejects negative multipliers and invalid values; runtime skill application remains part of activation integration.

Rack profiles keep high, medium and low capacity/dissipation/attenuation separate, with the shared ship generation multiplier. Rig slots do not form a thermal rack. All **657** declared populated racks in the **235 admitted hulls** validate. `HeatRules` follows build 3662168's `dogma/attributes/heatAttribute.pyj.CalculateHeat`, using raw capacity units (normally 100), elapsed milliseconds and unrounded double values. With incoming heat at or above **5e-8**, the rack approaches capacity exponentially using incoming rate times generation multiplier. Below that threshold it cools exponentially by dissipation rate. Native positive Python-2 rounding clears cooled values strictly below **0.5**, retains exactly 0.5, and does not round the remaining temperature. Changing capacity does not forcibly clamp an existing higher temperature; the native heating curve converges toward the new capacity. Independent rack states retain their timestamp and do not rewind it when the supplied clock regresses; sub-millisecond elapsed time is preserved. Invalid inputs and calculation overflow are rejected.

`tools/Export-NativeHeatVectors.py` verifies the archive SHA-256 before extracting only the inert scalar function's code object. It evaluates 13 bounded numeric cases with the staged Python runtime, providing math/round explicitly; it executes no client module-level code, imports no game modules and launches no game process. The committed reference vectors include cold/hot starts, cooling, exact cutoff/rate boundaries, fractional elapsed time, non-default capacity/generation and an initial temperature above capacity. Ordinary automated tests consume the inert JSON and do not require a client installation. The pinned archive remains SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**.

`tools/Export-OverloadCatalog.py` exports a **60-type** representative fixture covering all 19 overload programs, real hull profiles, non-overload controls, Thermodynamics and prerequisite/wreck closure. Its compact matrix separately covers every one of the 1,826 profiles, all 235 admitted hulls, source defaults and attribute bounds. It uses the production coverage inventory's admitted set, guards the expected cohort/build and rejects overwriting source inputs. The matrix records source fingerprint **45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA**. The [historical EOS heat research](https://github.com/pyfa-org/eos/issues/12) remains supporting evidence for later damage/spread work, separately from the pinned native temperature calculation. Carbon's [published components](https://github.com/carbonengine) were consulted; this checkpoint changes no Blue/Destiny packet shape or movement arithmetic.

Inert client inspection also identifies the module/rack overload paths and the paste-cost helper in `baseDogmaLocation.pyj.FindNumUnitsToRepairModule`. Those calls are evidence for the remaining operational integration; no synthetic acknowledgement or cost-free overload is added here. Module/rack commands, loaded-script/hull-skill composition, damage probability and ordering, burnout cancellation, condition persistence, paid paste quantities/rate, station repair integration and native heat/condition notifications must be verified before milestone 6 can close.

**Automated validation:** Tool/solution restore and solution build passed with zero warnings/errors in **4.45 seconds**. All **89 affected cases passed**, including **67 new cases**, in **5.81 seconds** for the test command (feature build **1.11 seconds**). The new cases include thirteen native scalar reference vectors, every admitted heatable profile inside the complete 1,826-profile matrix, all 657 populated hull racks, every distinct production program, Thermodynamics selectors/levels, exact cooling/rate thresholds, fractional ticks, clock regression, immutable bindings, effective graph sources, cross-item isolation, missing/duplicate/unknown metadata, malformed domains/operators and overflow. The selection was:

```text
FullyQualifiedName~Eden.Protocol.Tests.Thermal|FullyQualifiedName~ShipContentCoverageTests|FullyQualifiedName~DogmaGraphTests|FullyQualifiedName~ModuleFittingTests|FullyQualifiedName~FittingSnapshotTests|FullyQualifiedName~CatalogAdoptionTests
```

Both Python suites passed (**8 catalog**, **9 formatting** cases; **0.91 seconds** combined). Formatting verification passed across **1,102 files** in **14.18 seconds**, including the 140-character width check. Fixture, matrix and native-vector reproduction are byte-identical; source catalog bytes remain unchanged and source overwrite is rejected (**10.12 seconds** combined evidence checks). SHA-256 values are **41626964E894F14BB678A599902F0311C4E3613276842D08516A02B33043B8F3** (representatives), **A406408B52AF7C3B2FA3DDF51DE870B27B40E74D669B5968DCC64CBD33A6AD5A** (matrix) and **F26491B09C6A0E9880B1FE68B3DA39DFDE6F649B8E1CF096BCF2AC7755DA5C93** (native vectors). The regenerated 6,079-entry inventory changes exactly **1,826 evidence strings**; every admitted ID, support state and total remains unchanged (**235 hulls**, **3,408 modules/rigs**, **801 charges**, **76 combat drones**). Every overheating check remains false. Local documentation links and anchors were checked. No saved-world migration or live simulation path changes, and no full .NET suite was requested or run.

Development began with the exact thirteen-vector native comparison, which passed before the broader selection. The first thermal selection passed 60 of 66 cases; six malformed-program fixture cases failed because the edited no-tracking source record was not explicitly updated. Explicit fixture attachment made those edits persistent, and the exact six-case rejection filter passed. An initial formatting pass identified a long evidence string, which was split without an exception. The final affected selection includes all corrections and the additional immutable/effective-source case. Failed/intermediate checks are not counted as final validation.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None; this checkpoint adds calculation and catalog evidence without enabling a client operation.

## Persistent module condition and station repair, November 7, 2026

Milestone 6 now has a persistent condition boundary for the forthcoming heat-cycle owner. This checkpoint enables no overload bonus or player-callable damage command. The native calculation and catalog evidence remain in the [preceding record](#overheating-calculation-foundation-november-7-2026). Paid-cycle heat generation, rack damage probability/spread, module/rack commands, scoped activation cancellation and observer notifications, resource resizing on burnout, and nanite paste repair remain open. Overheating coverage stays false for every existing profile.

Saved-world schema **106** adds `WorldModuleCondition`, keyed by the existing module item identity with cascading deletion. No row means healthy. Damage persists through unfitting, movement, ownership changes, checkpoints and restart; repackaging rejects damaged modules. Opening an older save creates an empty table without inventing damage. Finite nonnegative damage is enforced by SQLite and typed Gameplay rules. Current catalog structure HP is used for condition; damage above a changed capacity is retained rather than silently healed.

The internal World transaction helper accepts assembled quantity-one modules fitted to an owned high, medium or low rack, including offline and passive targets. It saturates new damage at HP. Burnout sets the item offline and cancels saved active bonuses, pending local repairs, remote repair/assistance, EWAR and tackle rows in the same transaction. It preserves paid cooldowns, capacitor, consumed fuel and launched ordnance. Rollback restores damage, online state and activity together. Restart reconciles a burned-out saved item with an incorrectly online flag before normal use. Live cycle producers and their native stop notifications must still be integrated before this can become an operational overheating feature.

Station `repairSvc` quotes now report a damaged assembled module's actual damage and HP. Repairs use Eden's existing **1 ISK per damage point** pricing policy, including each quote's native upward damage rounding. One budget fraction applies to every selected damaged ship layer and module. Wallet debit, module condition, ship repair, receipt and journal settle atomically; rejected ownership, location, service or payment leaves them unchanged. Healthy/zero-budget selections cannot consume a payment. Full repair deletes the condition row but never automatically brings a burned-out module online. Ship-only receipt JSON retains its historical array shape; module/mixed receipts store named ship and module lists.

Dogma module priming reads current damage attribute **3** outside the cached fitting graph, including specialized weapon/mining/booster readers. Station repair publishes typed `OnModuleAttributeChanges` with the remaining damage. Charge crystal wear and drone condition retain their separate owners. A condition-only change does not rebuild fitting; committed burnout invalidates online/active bonuses through the existing inventory and activation hooks. This adds a point lookup during module attribute reads, not a new simulation monitor.

### Automated validation

The first exact regression filter was `FullyQualifiedName=Eden.Protocol.Tests.Thermal.ModuleConditionTests.PaidModuleRepairQuotesActualDamageAndKeepsConditionAfterRestart` (**1 passed**, test command **4.83 seconds**). The final affected filter was:

```powershell
$filter = @(
  'FullyQualifiedName~Eden.Protocol.Tests.Thermal'
  'FullyQualifiedName~Eden.Protocol.Tests.Repair.RepairTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Repair.ArmorRepairTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Repair.HullRepairTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Repair.HardenerTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Repair.ShieldBoostTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.EnergyTierTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.FittingSnapshotTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.ModuleFittingTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.PassiveFittingTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.InventoryStackSplitTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Industry.ProductionInventoryTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests'
) -join '|'
.\tools\Test-Feature.ps1 -Filter $filter
```

All **289** affected cases passed, including **26 new condition cases**, in **77.94 seconds**; the feature build took **1.08 seconds**. Coverage includes damage saturation and invalid input, passive/offline/high/medium/low targets, real paid local-repair cancellation, passive/active bonus removal, cooldown/capacitor preservation, transaction rollback, mixed payments, ownership/location/payment rejection, native prime/repair attributes, unchanged crystal wear, condition reads without fitting recalculation, unfitting/transfer/repackaging, schema-77/105 upgrades, deletion cascades, checkpoints and restart reconciliation. TRX: `artifacts/feature-tests/results/f9b108239ec24ba69516f259566ca5d8/tests.trx`. Initial development builds rejected a missing inventory import and test initialization/SQL-call errors; these were corrected before the passing runs. No full .NET suite was requested or run.

Pinned tool restore and root solution restore/build passed with no warnings or errors (**4.76 seconds** for root restore/build). Both Python suites passed (**8 catalog** cases in **0.83 seconds**, **9 formatting** cases in **0.15 seconds**). Formatting verification passed across **1,108 files** in **14.69 seconds**, including the 140-character width check. The production coverage export is byte-identical to the preceding checkpoint: all 6,079 records, admitted cohorts and overheating flags remain unchanged; source catalog bytes are unchanged (**13.74 seconds**). Local documentation links and anchors were checked.

### Live acceptance

Not performed; agent client testing is disabled. Native module damage display and repair-window presentation remain unverified.

### Optional maintainer checks

None for this internal condition boundary. Native overload and burnout acceptance belongs to the later operational integration.

## Overload fitting composition and Thermodynamics, November 7, 2026

Milestone 6 now evaluates explicit overload selections within the same typed fitting graph as earned skills, hull bonuses, loaded scripts and active module-to-ship modifiers. The internal cycle-calculation input admits only owned fitted working online modules with validated overload profiles and the required Thermodynamics level. An unselected module retains its ordinary values. This is a calculation boundary for the future paid-cycle owner: native overload commands and automatic heat generation/damage are still disabled. Saved-world schema remains **106** and every production overheating check remains false.

Thermodynamics (28164) is now a relevant fitting skill. Pinned fitted effects **3195/3196** scale attribute **1229** by the trained level and apply it to fitted module heat damage (**1211**) through the ship's location selector. Base bonus **-5% per level** changes damage, independently of rack heat absorption/generation. Cargo and loose hangar equipment do not receive that ship-location modifier. Training invalidates the existing fitting cache and updates the effective damage and skill brain together. The exact native skill program, phases and selectors are checked; the general passive parser still rejects arbitrary `LocationModifier` programs.

Native brain serialization adds selector **`L`**, without extras, for that ship-wide modifier. Inert inspection of build 3662168's `eve/common/script/dogma/effect.pyj` confirms that `ApplyBrainEffect['L']` calls `AddLocationModifierWithSource`. The existing new-style `BrainEffect` wire class and Blue codec are unchanged. The archive SHA-256 is **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. No game module-level code or client UI was executed.

Explicit cycle calculations bypass ordinary module and ship caches and cannot publish their temporary values into those caches, including a cold cache and a successful transaction commit. Overload source attributes are evaluated inside the graph, so scripted tracking/range bonuses propagate through the active computer to its weapon, resistance bonuses propagate through an active hardener to the ship, and eligible Raven torpedo-launcher bonuses compose with the earned hull rate-of-fire reduction at actual catalog fitting budgets. Optional neutral missile-guidance attributes use their native defaults when overload introduces the modifier. All 19 native overload programs have real fitted composition cases, in addition to the existing 1,826-profile matrix.

The next integration must retain paid cycle boundaries and stable burnout ordering rather than simply toggling a permanent fitting overlay. Further inert inspection distinguishes the network calls from client-local simulation: Godma's `StateManager.Overload(itemID,effectID)` first calls `GetDogmaLM().Overload`, then updates its pending flag and local dogma effect. `OverloadRack(itemID)` receives the selected module IDs from the server before applying local state. Paste repair uses `InitiateModuleRepair(itemID)` and `StopModuleRepair(itemID)`; its native UI estimates completion from damage divided by character `moduleRepairRate` (**1267**, default **10 HP/minute**). These findings are evidence for unfinished lifecycle/payment integration, not enabled commands. The [historical heat research](https://github.com/pyfa-org/eos/issues/12) remains supporting evidence for later stochastic damage work, not a substitute for establishing pinned cycle and cancellation behavior.

### Automated validation

Development began with the exact filter `FullyQualifiedName=Eden.Protocol.Tests.Thermal.OverloadFittingTests.EarnedThermodynamicsReducesEffectiveModuleDamageAndSendsTheNativeLocationBrainModifier` (**4 passed**, **6.18 seconds**, feature build **2.96 seconds**). The final affected filter was:

```powershell
$filter = @(
  'FullyQualifiedName~Eden.Protocol.Tests.Thermal'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.PassiveFittingTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.ModuleFittingTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotBrainTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.DogmaGraphTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.SupportModuleTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.FittingSnapshotTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.MissileFittingTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Repair.HardenerTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Market.TypedServiceModelsTests'
) -join '|'
.\tools\Test-Feature.ps1 -Filter $filter
```

All **260 affected cases** passed in **39.86 seconds**, including **41 new cases** (36 fitting/composition and five catalog rejection cases); the feature build took **1.09 seconds**. Assertions cover every native overload program, Thermodynamics levels 0/1/3/5, warm skill changes, native `L` serialization, unchanged heat generation, ownership/online/burnout/skill rejection, active resistance propagation, both tracking scripts, ordinary versus temporary cache isolation across commit, actual-budget Ibis fits and an eligible Raven/torpedo fit. Existing graph, skill brain, support, missile, hardener, condition and cache-count checks also pass. TRX: `artifacts/feature-tests/results/c001c835afc349e7a1fe2f11a66f3944/tests.trx`.

Development failures in native-default, resistance and cache assertions were investigated and corrected. The stricter skill-program allowlist initially omitted standard skill effect **132**; inspection of the actual typedogma program corrected that omission. The Raven case uses an eligible torpedo launcher rather than an unbonused light launcher. The final run covers all corrections. No full .NET suite was requested or run.

Pinned tool restore and root solution restore/build passed with no warnings or errors (**4.10 seconds** for root restore/build). Both Python suites passed (**8 catalog** cases in **0.82 seconds**, **9 formatting** cases in **0.14 seconds**). Formatting verification passed across **1,109 files** in **14.00 seconds**, including the 140-character width check. The production coverage export is byte-identical: all 6,079 records, admitted cohorts and false overheating flags remain unchanged; source catalog bytes are unchanged (**13.95 seconds**). The pinned archive hash was verified and local documentation links and anchors were checked.

### Live acceptance

Not performed; agent client testing is disabled. Native brain display and eventual overload HUD behavior remain unverified.

### Optional maintainer checks

None for this internal fitting boundary. Native overload acceptance belongs to the later paid-cycle integration.

## Resident rack heat and paid cycles, November 7, 2026

Milestone 6 now has a world-owned temperature lifecycle for paid overload contributions. High, medium and low racks use the pinned scalar heat curve with their own capacities, dissipation and the sum of current effective absorption rates. Rigs do not contribute a rack. Contributions stop at their saved completion deadlines even when advancement is late, then the rack cools for the rest of the elapsed interval. Overlapping contributions use their actual intervals. Exact cycle keys prevent duplicate registration and stale cancellation; fractional filetime deadlines and clock regressions preserve ordering. Cooling below the native cutoff resets in the same tick when the final source stops. Profile/capacity changes preserve existing heat and apply the new rate at the mutation boundary.

This checkpoint does **not** enable native overload commands. Temperature completions carry their exact rack heat and can be advanced one deadline at a time, allowing the future damage owner to settle a burnout and remove its source before continuing a late frame. Stochastic damage/spread, the remaining paid module producers, native module/rack pending states and notifications, scoped burnout cancellation, resource resizing and paste repair remain open. No temperature-only path is exposed to players, and every production overheating check remains false.

Saved-world schema **107** adds `WorldShipHeat`, with a cascading ship identity and a validated named snapshot containing rack profiles, heat, timestamps and the remaining paid contributions. Older saves gain an empty table, and malformed timelines fail initialization. Pure immutable Gameplay snapshots separate temperature calculations from SQLite and wire models. The typed `IPilotShipHeat` reader authorizes current ownership; cold foreign reads reject before fitting work. Idle healthy reads do not create saved heat, and unchanged saved idle reads do not queue projection. Ownership, fitting, skill, membership, module condition and catalog changes invalidate their actual resident inputs; ordinary coordinate writes do not force heat hydration. Catalog changes preserve unprojected heat rather than reloading an older SQL value.

The resident owner advances active/cooling ships before subsequent world work, independently of a particular client frame. A newly paid contribution is published to that owner only after its transaction commits. Startup restores saved active/cooling ships before frames begin; neither path requires a heat read to start advancement. Warm reads perform no SQL or fitting calculations. Unheated idle entries are bounded and excluded from background advancement; their invalidated profiles reload only when requested. Dirty temperature snapshots project before SQL transaction boundaries, survive rollback of a later command and remain pending after failed saves. Checkpoints capture immutable heat and the relational image from one generation, then project heat and combat together in one transaction outside the owner. A heat-projection failure rolls back earlier combat projection, including spent ammunition in the detached image, and can retry the same captured generation.

An internal shield-booster producer exercises the real operation: the selected temporary fitting graph supplies overloaded amount/duration, and capacitor or ancillary charges, shield restoration, cooldown and heat contribution commit together. A rejected heat write rolls all of them back. Both ordinary and ancillary shield boosters have automated operation cases at actual fitting budgets; thermal cancellation does not refund their payment. The public shield-booster operation retains its ordinary behavior and cannot register heat. The internal overload producer still prepares a temporary fitting graph per call; player activation integration must reuse effective cycle profiles by fitting/overload generation before enablement. This is one producer, not coverage of every active family.

Pinned temperature evidence remains the [native calculation record](#overheating-calculation-foundation-november-7-2026), and fitting/skill composition remains in the [preceding checkpoint](#overload-fitting-composition-and-thermodynamics-november-7-2026). Carbon Destiny's [server ticker at 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/python/destiny/net/server/_baseticker.py) was consulted for its ordered world-update boundary. No Destiny timestamps, bubble updates or packet formats change; dogma temperature follows the pinned client instead of importing movement tick arithmetic.

### Automated validation

Development started with the exact filter `FullyQualifiedName=Eden.Protocol.Tests.Thermal.HeatCycleRuleTests.LateAdvancementUsesEachPaidDeadlineAndThenCoolsWithoutInventingCycles` (**1 passed**, **2.69 seconds**, feature build **9.09 seconds**). Two later exact-method cases verified committed registration and restart advancement before any heat read (**2 passed**, **5.58 seconds**, feature build **3.75 seconds**). The final affected filter was:

```powershell
$filter = @(
  'FullyQualifiedName~Eden.Protocol.Tests.Thermal'
  'FullyQualifiedName~Eden.Protocol.Tests.Repair.ShieldBoostTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Repair.ShieldBoosterTierTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Repair.AncillaryRepairTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.DetachedCheckpointTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.LiveWorldTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.ResidentReadTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.FittingSnapshotTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.LiveCombatObjectTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.LiveSimulationTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.ResidentCombatMonitoringTests'
) -join '|'
.\tools\Test-Feature.ps1 -Filter $filter
```

All **308 affected cases** passed in **56.14 seconds** (feature build **1.08 seconds**), including **32 new cases**. They cover exact/overlapping deadlines, same-time ordering, immutable snapshots, fractional ticks, cutoff boundaries, invalid input/overflow, clock regression, actual ordinary/ancillary shield-booster payment, unchanged state after rejection, stale cancellation, docking/burnout interruption, catalog changes, schema upgrade, invalid saved timelines, detached-generation consistency, restart, failed-save retry and atomic combat/heat projection rollback. Both unobserved paid/restored advancement and 100 warmed frames assert **zero SQL commands, connections and fitting calculations**. TRX: `artifacts/feature-tests/results/163eeef85f384be4a8e441aa1789755e/tests.trx`.

Development compile/type errors were corrected before final validation. An injected heat-write test initially expected a raw SQLite exception; it now checks EF's `DbUpdateException` and the inner `SqliteException`, alongside unchanged resources and saved state. No full .NET suite was requested or run.

Pinned tool restore, root solution restore and build passed with zero warnings/errors in **2.13 seconds**. Both Python policy suites passed (**8 catalog**, **9 formatting** cases, **0.94 seconds** combined). Formatting verification passed across **1,117 files** in **14.46 seconds**, including the 140-character width check. Documentation checks verified **556 local links and anchors**, and the whitespace check passed. The production coverage export reproduced byte-for-byte with all 6,079 entries and false overheating flags unchanged; source catalog bytes remained unchanged (**13.22 seconds**, output SHA-256 **7004CDD18A15156E35365EC2965E9E99F368FC4BF29A5E845D47DEF654D74393**).

### Live acceptance

Not performed; agent client testing is disabled. Heat gauges, overload controls and gameplay feel remain unverified.

### Optional maintainer checks

None for this internal temperature boundary. Native overload acceptance belongs to the later damage and activation integration.

## Nanite repair calculations and character skills, November 7, 2026

Milestone 6 now prepares typed nanite repair quotes from actual saved module damage and the earned fitting graph. This checkpoint enables the two Nanite skill modifiers and their native character brain effects. It does **not** enable `InitiateModuleRepair`, `InitiateModuleRepairMany` or `StopModuleRepair`, consume paste, schedule repairs, heal module damage or declare overheating complete. Payment, progress/cancellation, restart behavior, activation exclusion and the native repair lifecycle remain open alongside damage/spread and the remaining overload producers.

Pinned build **3662168**, archive SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, supplies the pricing evidence. In `eve/common/script/dogma/baseDogmaLocation.pyj`, `FindNumUnitsToRepairModule` uses `inventoryUtil.GetComputedBasePrice(typeID, 1)` rather than the module's listed base price. That helper uses the static type-material recipe, truncates material unit prices and divides by material portion size in both the unit and final material calculation. It falls back to the item's base price/portion only when no recipe exists. Material rows with zero portion are skipped; an item's zero portion uses one in the fallback path. Paste cost is the ceiling of damage times computed value/HP times character `shipBrokenModuleRepairCostMultiplier` (**1277**), divided by paste type **28668**'s base price (**6,500 ISK**), without dividing by the paste's own production portion. These are static valuation inputs, not market order prices.

The [native vector exporter](../../tools/Export-NativeNaniteVectors.py) constructs only the two isolated function objects, supplies inert typed-catalog adapters and math, and executes no client module or dogma class body. Its [reference matrix](../../tests/Eden.Protocol.Tests/Fixtures/NaniteRepairReference.json) covers all **2,766 admitted non-rig rack modules**, three earned cost levels per profile, and six extra truncation/fallback/zero-value cases. Pure Gameplay calculations match those native results. A zero computed value has a special native free-repair path; the typed quote reports zero units/duration while leaving actual healing to the future command. Reads never clear damage. Burned-out modules cannot receive paste quotes; station repair remains their implemented recovery path.

Nanite Operation (**28879**) applies its level-scaled **1294** bonus to character cost attribute **1277**; Nanite Interfacing (**28880**) applies its level-scaled **1295** bonus to character rate **1267**, whose native default is **10 HP/minute**. The four exact fitted programs (**3521**, **3522**, **3524**, **3723**) and the standard skill program are validated before their selectors enter the graph. Defaults and bonus values come from catalog metadata; trained levels come from saved skill points. Quotes use a filetime ceiling of damage divided by the effective HP/minute rate. The client UI's separate integer-millisecond estimate plus one-second stop-call grace is not a paste cost or a second repair-rate multiplier.

The native brain now sends character-domain fitting bonuses in `CharacterEffects`, addressed to the pilot with the native `M` form. Ship-domain and owner-required-skill forms retain their respective routing. This corrects the previous blanket routing of non-owner fitting bonuses to the ship and makes the earned Nanite modifiers reach the same character node used by server calculations. Training invalidates the existing fitting snapshot; the next evaluation refreshes once, and subsequent bonus reads reuse it. No module or hull admission changes, and no saved-world schema change is needed.

The [overload fixture exporter](../../tools/Export-OverloadCatalog.py) now includes Nanite skill prerequisites, exact material recipes and their price inputs for the existing native-program representatives and a passive-module case. Carbon Destiny revision **114e89fa584f0e1a81eb0a679aabf41af8870072** was checked for relevant repair ownership; this work follows the pinned dogma functions and does not copy movement/ticker behavior.

### Automated validation

Development started with the exact filter `FullyQualifiedName=Eden.Protocol.Tests.Thermal.NaniteRepairRuleTests.EveryAdmittedModulePriceAndSkillCostMatchesTheIsolatedNativeFunctions` (**1 passed**, **1.96 seconds**, feature build **4.68 seconds**). It compares all 2,766 admitted module prices and six edge profiles, with three native cost results per profile. The broader affected filter was:

```powershell
$filter = @(
  'FullyQualifiedName~Eden.Protocol.Tests.Thermal'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.PassiveFittingTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.ModuleFittingTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotBrainTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.DogmaGraphTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.SupportModuleTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.ResidentReadTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.FittingSnapshotTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.MissileFittingTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Repair.HardenerTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Market.TypedServiceModelsTests'
) -join '|'
.\tools\Test-Feature.ps1 -Filter $filter
```

All **320 affected cases** passed in **55.77 seconds** (feature build **1.10 seconds**), including **23 new cases**. The new coverage includes native values across the complete admitted rack-module matrix; real catalog pricing for all 19 overload program representatives plus a passive module; cost/rate levels 0/1/3/5; native character `M` addressing; exact ceiling/fractional timing; free/healthy quotes; burnout, ownership, slot and malformed-program rejection; unchanged saved damage/cargo; numeric overflow; and one fitting refresh after training. TRX: `artifacts/feature-tests/results/2b96fa28ed8e41dabb6e6ba6a0cb0129/tests.trx`. After replacing literal source IDs with named constants, the final `FullyQualifiedName~Eden.Protocol.Tests.Thermal.NaniteRepair` filter passed all **23 new cases** again (**12.00 seconds**, feature build **1.12 seconds**); TRX: `artifacts/feature-tests/results/f26d2eb92cc34bbdb1db64cb8989a65b/tests.trx`.

Development failures were investigated rather than retried unchanged. Compilation needed the cooldown namespace and the appropriate collection assertion. Native wire assertions initially used incorrect field names; they now check `modifierType` and `toItemID`. The real-catalog pricing case initially included unrelated minimal passive-fixture records without price payloads; it now explicitly covers the 20 complete native representatives, while the pure matrix retains all 2,766 production module prices. Exporter isolation initially lacked Python 2 helper/builtin bindings; it now supplies only the required builtins, closes its output on failure and finalizes the isolated interpreter. No full .NET suite was requested or run.

Final pinned tool restore, root solution restore and build passed with zero warnings/errors in **4.11 seconds**. Both Python policy suites passed (**8 catalog**, **9 formatting** cases, **0.94 seconds** combined). Formatting verification passed across **1,122 files** in **14.50 seconds**, including the 140-character width check. Documentation checks verified **562 local links and anchors**, and the whitespace check passed. The expanded overload fixture, unchanged thermal matrix and native Nanite reference all reproduce byte-for-byte. Native output-to-input rejection and unchanged catalog bytes passed; production coverage remains byte-identical with all 6,079 entries and false overheating flags unchanged (**15.11 seconds** combined). Overload fixture SHA-256: **3ED0E83A4E258DF117E6BF4D406F32072DF4DB2348BB4007BAFCF66C4305037C**. Nanite reference SHA-256: **A51255FCA12C836C861F47ED1DB9BD6663D8F429F208CF52F91793DFF43CF350**.

### Live acceptance

Not performed; agent client testing is disabled. Native Nanite skill displays and future paste-repair controls remain unverified.

### Optional maintainer checks

None for the internal quote boundary. Paid native repair acceptance belongs to the later lifecycle integration.

## Paid nanite repair runtime, November 7, 2026

Milestone 6 now has an internal typed paid repair operation and world-owned deadline processing. `IPilotNaniteRepair` starts explicit distinct module selections, stops an exact repair identity, and cancels an owning pilot/ship's work. This checkpoint does **not** bind `InitiateModuleRepair`, `InitiateModuleRepairMany` or `StopModuleRepair`. Native weapon-bank expansion, client-local repair flags, notification/controller cleanup and system-transfer integration still need their adapter. Overload toggles, damage/spread, remaining producers and live burnout orchestration also remain unfinished; production overheating flags stay false.

Saved-world schema **108** adds `WorldNaniteRepair`: one pending repair per module, with pilot/ship identity, a fresh generation, start/completion times, original damage/HP and paid paste quantity. Ship/item/pilot deletion cascades the schedule; the active generation is unique. A same-tick cancel/restart gets a new generation even when both timestamps match, so an old typed stop cannot cancel the replacement. Validated immutable Gameplay schedules clamp elapsed work at both boundaries, preserve fractional ticks, reject invalid profiles/keys and avoid clock-rewind credit. Quotes for positive repair work have at least one filetime tick; a verified zero-value repair remains immediate and free.

The internal payment contract spends the complete quoted amount from owned, unassembled paste stacks in the active ship's ordinary cargo, in stable item order. Hangar, fitted charges and foreign stacks do not fund repairs. Batch results separately name started modules, modules missing paste and rejected modules; a failed selection consumes no partial item quantity. Damage, timer creation/removal and inventory changes commit together. Duplicate starts cannot spend again. Early cancellation applies only the elapsed fraction, without refund; late completion applies at most the original paid work, once. The paid rate and cost are fixed by the earned graph at start. Burned-out modules are neither paste-healed nor brought online. These are the implemented internal lifecycle rules; native payment/refund fidelity remains part of the unbound client lifecycle rather than a claim of observed CCP server behavior.

The world owner caches the active identities and next deadline. Empty worlds, unchanged active repairs and completed/idle frames need no polling SQL or fitting recalculation. Cache dependencies distinguish relevant module/ship/pilot changes from coordinates and unrelated item membership. Invalidation records the mutation's commit time, so a delayed frame after docking settles at the docking boundary rather than crediting time spent in station. The wreck transaction settles earned work before modules move or disappear; surviving item identities retain the resulting damage. Checkpoints copy the paid row, initial condition and consumed cargo together. Reopening settles bounded paid elapsed work once at the reopen clock, then removes the outstanding timer; it does not recreate the client's lost local timer or replay payment. This includes bounded paid work during an offline interval, not a second repair.

Current SQL activation owners and the resident turret/weapon-bank path reject repairing modules before publishing a paid activation. A bank rejects if any selected member is repairing. Other modules remain usable. Paid overload contributions and nanite repairs exclude each other for the ship. Mining now records its funded beam deadline and clears it on collection or cancellation, so repair checks can see active mining without depending on a socket controller. Stale controller stops cannot remove a replacement cycle from the handler's active map.

The preceding [pricing and skill record](#nanite-repair-calculations-and-character-skills-november-7-2026) remains the calculation evidence. Further inert inspection of pinned Godma shows that repair-many deconstructs **three** lists: success, missing charges and failed modules. The single-module path also has weapon-bank-specific failure handling; these must be preserved when the native calls are connected. Carbon Destiny's [ordered ticker at 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/python/destiny/net/server/_baseticker.py) was consulted for update ordering. No movement arithmetic or packets change, and no repair math is taken from the ticker.

### Automated validation

Development began with `FullyQualifiedName=Eden.Protocol.Tests.Thermal.PaidNaniteRepairTests.PaidRepairCommitsCargoAndItsExactDeadlineAndCancelsOnlyElapsedWork` (**1 passed**, **4.93 seconds**, feature build **3.13 seconds**). Intermediate paid-repair, pure-rule and mining selections passed before the final loss/fixture corrections. The broader activation-family selection was:

```powershell
$filter = @(
  'FullyQualifiedName~Eden.Protocol.Tests.Thermal'
  'FullyQualifiedName~Eden.Protocol.Tests.Repair'
  'FullyQualifiedName~Eden.Protocol.Tests.Propulsion'
  'FullyQualifiedName~Eden.Protocol.Tests.Defenses'
  'FullyQualifiedName~Eden.Protocol.Tests.Ammunition.CapacitorBooster'
  'FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTierTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.PilotCombatTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.LiveCombatObjectTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.LiveSimulationTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.FittingSnapshotTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.WeaponBankTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.MissileTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.CapacitorWarfare'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcCapacitorTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.PlayerEwar'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteRepair'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteHullRepairTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.AncillaryRemoteRepair'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.MutadaptiveRemoteRepair'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteAssistance'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.SupportModuleTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.DetachedCheckpointTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.LiveWorldTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.ResidentReadTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Hosting'
) -join '|'
.\tools\Test-Feature.ps1 -Filter $filter
```

That pre-final selection completed **1,324 cases: 1,323 passed and one failed**, in **588.68 seconds** (feature build **1.15 seconds**). The failure was the existing Rodiva case's missing operational probe for mutadaptive group **2018**. The exact filter `FullyQualifiedName=Eden.Protocol.Tests.Combat.CapacitorWarfareTests.AdmittedEnergyHullBonusesConsumeTheirEarnedModifiersOnce&DisplayName~49712` reproduces it on untouched baseline **9c547f481827053020607c96a04bec0c3c60b302** (**1 failed**, **6.97 seconds**, build **13.23 seconds**). The test helper now loads the full mutadaptive fixture and probes native module **49770**, preserving its assertions. This broader result precedes the final wreck hook and batched membership-input reads; it is not presented as a passing final run. TRX: `artifacts/feature-tests/results/d76d38cdae2246c3887ca497b452add8/tests.trx`; copied baseline evidence: `artifacts/overheating/nanite-baseline-rodiva.trx`.

The later 383-case selection exposed five existing wreck restart/migration tests using a running resident fixture, contrary to the unchanged stopped-world startup contract. Only those reconciliation fixtures now use stopped SQL worlds; ordinary wreck tests retain their live owner. All **13 wreck cases** then passed (**7.54 seconds**, build **2.90 seconds**). The dedicated loss regression uses the complete capsule/wreck transition and native capsule fixture data, rather than fabricating a wreck without its required loss parent. Other development corrections included required namespaces, raw-string layout, fitting setup before undocking, and holding the malformed-input test's constraint pragma on one connection. No full .NET suite was requested or run.

The final affected selection, including actual missile activation classes omitted by the earlier `MissileTests` prefix, is:

```powershell
$filter = @(
  'FullyQualifiedName~Eden.Protocol.Tests.Thermal'
  'FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTierTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Loot.WreckTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.InsuranceLossTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.PilotMissileTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.MissileCombatTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.LiveCombatObjectTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.DetachedCheckpointTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.LiveWorldTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.ResidentReadTests'
  ('FullyQualifiedName=Eden.Protocol.Tests.Combat.CapacitorWarfareTests.' +
    'AdmittedEnergyHullBonusesConsumeTheirEarnedModifiersOnce&DisplayName~49712')
) -join '|'
.\tools\Test-Feature.ps1 -Filter $filter
```

The final selection passed **383 cases**, with zero failed/skipped, in **89.36 seconds** (feature build **1.12 seconds**). It includes **28 new cases**: 25 paid persistence/runtime cases, two pure scheduling cases and the mining-deadline regression. A subsequent test-only addition verifies the reverse, ship-wide exclusion with a different module: exact filter `FullyQualifiedName=Eden.Protocol.Tests.Thermal.PaidNaniteRepairTests.ARepairCannotStartOnAnotherModuleWhileAnOverloadCycleIsAlreadyPaid` passed **1 case** (**5.50 seconds**, build **3.07 seconds**), bringing the new coverage to **29 cases** without changing production code. TRX files: `artifacts/feature-tests/results/bbedbeaccaa84da899ac2eb21db8c7b8/tests.trx` and `artifacts/feature-tests/results/e7795a71089f4fc480b7042e4922df9c/tests.trx`.

Combined coverage includes same-tick generation replacement, stale/duplicate calls, exact/fractional completion, rewind/overflow, free repair, partial batch funding, unchanged state after rejected ownership/location/funding, both directions of overload exclusion, both volley owners and master/slave bank members, transactional start/stop failure, docking commit-time settlement, burnout, surviving wreck identity, detached generations, restart and schema upgrade/malformed input. Active and idle 100-frame runs, unrelated metadata and checkpoint capture assert **zero SQL commands, connections and fitting calculations**. Membership validation reads module, condition and pilot-location inputs in batches.

Final pinned tool restore, root solution restore and build passed with zero warnings/errors in **1.56 seconds**. Both Python policy suites passed (**8 catalog**, **9 formatting** cases, **0.95 seconds** combined). Formatting verification passed across **1,127 files** in **15.58 seconds**, including the 140-character width check. Documentation checks verified **566 local links and anchors**; the whitespace check passed. The expanded 96-type overload fixture and unchanged thermal matrix reproduced byte-for-byte, production coverage retained all 6,079 entries and false overheating flags, and source catalog bytes remained unchanged (**17.51 seconds** combined). Current overload fixture SHA-256: **CA2B9D060EF7764CA476616B30E9F5104E35A4746E252F7D68D8C4FC837118EE**. No full .NET suite was requested or run.

### Live acceptance

Not performed; agent client testing is disabled. Native repair controls, bank presentation and gameplay feel remain unverified.

### Optional maintainer checks

None for the internal paid operation. Native repair acceptance belongs to the later call/controller integration.

## Native nanite repair controls, November 7, 2026

Milestone 6 now binds `dogmaIM.InitiateModuleRepair`, `InitiateModuleRepairMany` and `StopModuleRepair` to the paid nanite runtime. The single call returns a boolean, or the named `NotEnoughRepairMaterialToFinishAllRepairs` error when paste is insufficient. The batch returns one tuple containing three Python lists: started module IDs, missing-paste IDs and failed IDs, in selection order. Invalid, repeated, empty and oversized selections cannot spend cargo. Successful payments use the shared inventory-change adapter, including exhausted-stack removal. Free immediate work publishes its resulting damage directly.

The scoped handler tracks exact paid generations, monitors world-owned completion, and sends native damage attributes once when work stops or completes. It checks live module controllers as well as saved activation guards: a repeating module remains busy at its paid deadline until its controller stops, even when dispatch happens before the next update. Unchanged active frames share an immutable schedule view and perform no SQL, connection opens or fitting calculations. Docking, gate initiation, developer travel and disconnect clear the session's work; a fresh session settles any orphaned paid schedule rather than replaying payment or restoring a lost client-local timestamp. If the world has already settled docking or expiry, cleanup reads the resulting condition without applying a second repair.

### Pinned native evidence

Inert code-object inspection used build **3662168** `tq/code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. No client module was executed and no game was launched. `eve/client/script/environment/godma.pyj`, `StateManager.RepairModule`, starts its local timestamp/thread only when the remote result is not false. `RepairManyModules` unpacks the three result lists and starts local timers for successes. `RepairModule_thread` waits for the damage/rate duration plus one second, then checks the original local timestamp before issuing a stop. `StopRepairModule` sends the remote stop and clears the local state/event itself. `ProcessSessionChange` stops its outstanding module repairs when processing the new session.

`eve/client/script/ui/inflight/shipModuleButton/shipmodulebutton.pyj`, `ModuleButton.RepairModule`, sends separate calls for the master and each slave. It catches the insufficient-material error while continuing other members. The server therefore repairs only the explicitly requested item; expanding the bank again would risk duplicate requests and payment. Automated tests exercise the master/slave calls separately. Inspection output is retained locally in `artifacts/overheating/paste-inspection.txt` and `artifacts/overheating/repair-lifecycle-inspection.txt`.

Carbon Destiny's [ordered ticker at 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/python/destiny/net/server/_baseticker.py) was consulted for update ordering. Its ticker does not specify dogma repair pricing or payment/refund behavior. The preceding paid-runtime record remains the implemented payment contract; these client call shapes do not independently establish CCP server refund or offline-repair semantics.

### Automated validation

Development started with exact filter `FullyQualifiedName=Eden.Protocol.Tests.Thermal.PaidNaniteRepairTests.NativeSingleRepairRoutesOnceSpendsCargoAndPublishesElapsedDamageOnStop`: **1 passed**, **6.95 seconds** (feature build **5.47 seconds**). The first paid-repair class selection passed **37 cases** in **23.01 seconds**. A subsequent four-case development selection found the docking handoff missing its damage notification after the world had already settled the timer; cleanup now reads and publishes that settled condition. The exact docking regression passed after correction (**1 case**, **6.04 seconds**), followed by the exact gate-initiation case (**1 case**, **7.80 seconds**).

The final affected selection uses:

```powershell
$filter = @(
  'FullyQualifiedName~Eden.Protocol.Tests.Thermal'
  'FullyQualifiedName~Eden.Protocol.Tests.Repair'
  'FullyQualifiedName~Eden.Protocol.Tests.Flight.FlightSessionTests'
  'FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotServicesTests'
  'FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.CharacterLogoffTests'
  'FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.TypedSessionTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Hosting.ServerServicesTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.ResidentRead'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.LiveWorld'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitialization'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigration'
) -join '|'
.\tools\Test-Feature.ps1 -Filter $filter
```

The final selection passed **558 cases**, with zero failed/skipped, in **195.88 seconds** (feature build **1.38 seconds**). It includes **15 new protocol cases** covering routed single starts, repeated starts/stops, three-list batch shape, partial funding, the named insufficient-paste error, invalid selections, exact completion, bank-member charging, a still-running controller at its paid deadline, orphaned sessions, docking, gate initiation, developer travel and disconnect. The completion case uses the session coordinator and asserts **zero SQL commands, connections and fitting calculations across 100 unchanged active frames**. Existing paid persistence, restart/migration, repair-family and session/hosting coverage is included. TRX: `artifacts/feature-tests/results/c778087c811f41339fb9dc92206140fa/tests.trx`.

Pinned tool and solution restores passed. The final root build passed with zero warnings/errors in **5.60 seconds**. Both Python policy suites passed (**8 catalog**, **9 formatting** cases, **1.10 seconds** combined). Formatting verification passed across **1,130 files**, including the 140-character width check, in **30.30 seconds**. Documentation checks verified **568 local links and anchors**; whitespace verification passed. No full .NET suite was requested or run. No catalog, fixture or production content-coverage data changed.

### Live acceptance

Not performed; agent client testing is disabled. Native button/menu presentation, local repair indicators and gameplay feel remain unverified.

### Optional maintainer checks

- On a damaged bank, start and cancel paste repairs through the module menu, including insufficient cargo paste; inspect per-member indicators and cargo updates.
- Let a repair complete, then repeat after docking or a gate jump; confirm damage and local repair indicators agree after the session change.

Overheating remains incomplete: native overload controls, the remaining paid producers, heat damage/spread and live burnout orchestration are still pending. This checkpoint enables no player overload bonus and changes no production overheating coverage flag.

## Paid repair-family overload cycles, November 7, 2026

The paid overload producer now extends from shield boosters to local armor/hull repairs and targeted remote shield/armor/hull repairs. Internal `StartOverloaded` paths select the actual module's overload program in the earned fitting graph, reuse that calculation for ship and module values, pay capacitor/fuel, and register the exact funded deadline with rack heat in the same transaction. Heat is published only after commit. Normal fitting snapshots retain their ordinary values; production protocol calls still select normal cycles. This checkpoint enables no player overload controls, damage approximation, new hull cohort or content-coverage flag.

Local repairs retain their paid completion amount and modified deadline in `PendingLocalRepair` records in the existing `WorldArmorRepair` table. Ancillary local armor repair and ancillary remote armor/shield repair use their existing native fuel rules after the overload modifiers: charged armor multiplies the modified base amount, and charged shield cycles preserve their zero capacitor cost. A failed heat write rolls back repair state, fuel, capacitor, cooldown changes and remote events together, preserving the previous reload deadline. A reopened local checkpoint retains its paid amount/deadline and heals once without another payment.

Mutadaptive repair uses the actual Rodiva fitting graph and completed paid chain. Overload amount and ramp multiply once; switching to a normal cycle preserves the chain while dropping the overload modifier, then a subsequent overloaded cycle uses its next ramp step. Remote cancellation now removes its matching paid heat source in the repair transaction at the host clock, preserving heat already generated and other funded sources. A failed cancellation preserves both the repair row and heat source. Ordinary shield assistance remains immediate; armor/hull assistance remains deferred to its paid completion. Cancelled deferred work cannot heal at its former deadline.

The calculation evidence remains the build-3662168 catalog programs and pinned client temperature function recorded in the [overheating foundation](#overheating-calculation-foundation-november-7-2026). Carbon Destiny's [ordered ticker at 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/python/destiny/net/server/_baseticker.py) remains the update-order reference. The [original EOS heat research](https://github.com/pyfa-org/eos/issues/12) was reviewed for the remaining damage/spread work; no stochastic damage formula or approximation is enabled by this producer checkpoint.

### Automated validation

Development began with exact filter `FullyQualifiedName=Eden.Protocol.Tests.Thermal.RepairHeatTests.LocalOverloadCommitsTheModifiedRepairAmountAndPaidDeadlineWithHeat&DisplayName~523`: **1 passed**, **8.54 seconds** (feature build **5.76 seconds**). The initial producer-class selection passed **19 cases** in **31.09 seconds**. The expanded selection initially passed **24 of 27 cases** in **35.57 seconds**; its three rollback assertions incorrectly expected no cooldown after a funded reload. The tests now verify that the original reload kind/deadline survive unchanged. Exact filter `FullyQualifiedName=Eden.Protocol.Tests.Thermal.RepairHeatTests.RejectedHeatPersistenceRollsBackRepairsFuelCapacitorAndEvents` passed all **3 cases** after correction (**12.45 seconds**, build **5.76 seconds**). The Rodiva ramp test and the three warmed-frame/checkpoint cases also passed before the final selection.

The final affected filter is:

```powershell
$filter = @(
  'FullyQualifiedName~Eden.Protocol.Tests.Thermal'
  'FullyQualifiedName~Eden.Protocol.Tests.Repair'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteRepairTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.AncillaryRemoteRepairTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.MutadaptiveRemoteRepairTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Hosting.ServerServicesTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.LiveWorld'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.ResidentRead'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitialization'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigration'
  'FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.CharacterLogoffTests'
) -join '|'
.\tools\Test-Feature.ps1 -Filter $filter
```

The final selection passed **667 cases**, with zero failed/skipped, in **221.66 seconds** (feature build **1.41 seconds**). It includes **31 new cases**: 30 repair producer/payment/runtime cases and the Rodiva normal/overload ramp case. Both warmed repair-producer variants assert **zero SQL commands, connection opens and fitting calculations across 100 active frames**. Reopen/checkpoint, rejected funding/skill, rollback, exact completion and multi-source cancellation outcomes are asserted against saved state and events. TRX: `artifacts/feature-tests/results/fef87f44b9f042d38439b5cc1eefff44/tests.trx`.

Pinned tool and solution restores passed. The final root build passed with zero warnings/errors in **7.86 seconds**. Both Python policy suites passed (**8 catalog**, **9 formatting** cases, **1.09 seconds** combined). Formatting verification passed across **1,132 files**, including the 140-character width check, in **18.25 seconds**. Documentation checks verified **519 local links and anchors**; whitespace verification passed. No full .NET suite was requested or run. Catalog payloads, fixture data and the production coverage inventory are unchanged.

The new cases exercise representative T1/T2 and capital remote profiles with explicit artificial corvette budgets, plus the actual-budget Rodiva. Artificial budgets establish calculation/payment integration rather than capital hull admission or real corvette fits. Existing catalog-wide overload checks retain coverage across all 1,826 admitted heatable profiles and 19 programs. Normal and overloaded paths, repair persistence/protocol boundaries, activation exclusion, session cleanup and immediate runtime dependencies belong to the final affected selection. The full 23-stage program remains active.

### Live acceptance

Not performed; agent client testing is disabled. These overload producer entry points remain internal; native overload presentation and burnout behavior are unverified and unfinished.

### Optional maintainer checks

None for the internal producer paths. Native overload acceptance belongs to the later command/damage integration. Other paid producer families, native module/rack controls, stochastic damage/spread, scoped burnout cancellation and resource resizing remain open in milestone 6.

## Paid propulsion and tackle overload cycles, November 8, 2026

Milestone 6's internal paid producer paths now include admitted afterburners, microwarpdrives, webifiers, warp scramblers and warp disruptors. The active pilot's earned module graph supplies the selected overload program. Propulsion retains the existing navigation-skill calculations, pays for the modified cycle and returns its effective speed/mass inputs; MWD signature bloom still follows the ordinary active marker. Tackle pays for the modified range and persists that same profile for pilot/NPC consumers, retaining ordinary strength, web percent and MWD blocking. Heat, payment, cooldowns, effects and aggression commit together, and heat is published only after commit. Production calls still select ordinary cycles; no player overload toggle, new admission or overheating coverage flag is enabled.

Propulsion stop now removes its current paid source with the active marker. Tackle stop, source disconnect, source/target travel and invalid-source/target sweep remove their matching heat source with the effect row. The host clock is captured once for bulk cancellation. Already-generated heat and paid cooldowns remain; stopped sources cool rather than continuing to heat. Incoming target travel can remove another pilot's outgoing source through the source row's actual ownership. An unrelated pilot's explicit stop cannot remove an owned source. Shared `ShipHeatPersistence.CancelSource` supports current-effect removal and exact paid-key removal; stale expected keys leave the current source intact. The preceding remote-repair stop uses that same exact-key helper without changing its payment contract.

Rejected heat insertion rolls back capacitor, active/tackle effects, cooldowns and aggression. Rejected effect removal preserves both the effect and its heat source. Nanite work on another fitted module excludes a mobility overload cycle for the ship, and missing Thermodynamics, a second active propulsion module and a non-heatable core stabilizer cannot pay for heat. Detached snapshots retain effect, cooldown and heat from the same generation even after a later live cancellation. Reopening clears connection-owned effects, retains the paid cooldown, and bounds heat by the captured paid deadline under the existing restore policy.

The build-3662168 catalog programs and pinned temperature function remain the [calculation evidence](#overheating-calculation-foundation-november-7-2026). Carbon Destiny's [ordered ticker at 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/python/destiny/net/server/_baseticker.py) was consulted for ordered authoritative updates. No movement packet, heat-damage approximation or client overload command is introduced.

### Automated validation

Development began with exact filter `FullyQualifiedName=Eden.Protocol.Tests.Thermal.MobilityHeatTests.OverloadedPropulsionPaysItsEarnedSpeedAndDurationAndRegistersTheSameHeatCycle&DisplayName~439`: **1 passed**, **6.27 seconds** (feature build **4.85 seconds**). The first producer-class selection passed **11 of 14 cases** in **13.85 seconds**; its fixture lowered a required heavy-scrambler skill after fitting and selected capital propulsion types **41239/41253**, both explicitly unadmitted in the production inventory. Skill preparation now precedes fitting, and the large-module cases use admitted 100MN/500MN profiles. The corrected **14-case** selection passed in **14.36 seconds**; the later **30-case** selection passed in **21.76 seconds**.

An expanded **40-case** development run passed **36 cases** and failed four fixture setups (**26.42 seconds**): two lacked NPC encounter seeds, and two older tier payloads overwrote complete native price records required for nanite quotes. The NPC cases now use the established encounter fixture, and native overload payloads load after older tier records. The exact NPC/unrelated-module nanite pair of method filters then passed all **4 cases** (**11.01 seconds**, build **2.82 seconds**). The three actual extended-range cases and stale-key case also passed (**4 cases**, **7.06 seconds**, build **2.94 seconds**). No production rule or admission was relaxed for these fixture corrections.

The final affected filter is:

```powershell
$filter = @(
  'FullyQualifiedName~Eden.Protocol.Tests.Thermal'
  'FullyQualifiedName~Eden.Protocol.Tests.Propulsion'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteRepairTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.MutadaptiveRemoteRepairTests.PaidMutadaptiveHeat'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.CrimewatchTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Flight.FlightSessionTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Hosting.ServerServicesTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.LiveWorld'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.ResidentRead'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitialization'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigration'
  'FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.CharacterLogoffTests'
) -join '|'
.\tools\Test-Feature.ps1 -Filter $filter
```

The final affected selection passed **552 cases**, with zero failed/skipped, in **183.62 seconds** (feature build **1.09 seconds**). It includes **44 new mobility cases**, covering the paid profiles and cleanup paths above, actual range rejection versus overloaded admission, NPC retirement, unchanged state after rejected payment/ownership, two 100-frame warmed read variants, and detached/reopened checkpoints. Warmed heat/incoming-effect reads assert **zero SQL commands, connection opens and fitting calculations**. Existing propulsion/tackle protocol lifecycles, travel, aggression, shared repair cancellation and immediate persistence/runtime dependencies are included. TRX: `artifacts/feature-tests/results/033c97e7fb1c48ef9340f59597f19925/tests.trx`.

Pinned tool and solution restores passed. The final root build passed with zero warnings/errors in **3.38 seconds**. Both Python policy suites passed (**8 catalog**, **9 formatting** cases, **0.92 seconds** combined). Formatting verification passed across **1,133 files**, including the 140-character width check, in **15.75 seconds**. Documentation checks verified **522 local links and anchors**; whitespace verification passed. No full .NET suite was requested or run. Catalog payloads, fixture data and the production coverage inventory are unchanged.

The added cases use representative admitted T1/T2 and heavy profiles with explicit artificial fitting budgets; they do not establish real corvette fits or capital admission. NPC and pilot targets, actual range rejection/payment, earned skills, signature restoration, cancellation/rollback, ownership, heat/repair exclusion, warmed reads and detached/reopened checkpoints are covered. Other paid producer families, native module/rack commands, stochastic heat damage/spread, scoped burnout cancellation and resource resizing remain open. The full 23-stage completion program remains active.

### Live acceptance

Not performed; agent client testing is disabled. These overload paths remain internal; native overload presentation, input, burnout and gameplay feel remain unverified.

### Optional maintainer checks

None for the internal producer paths. Native overload acceptance belongs to the later command/damage integration.

## Paid electronic and remote support overload cycles, November 8, 2026

Milestone 6's internal paid producers now include player ECM, dampeners, tracking/guidance disruption and target painting; remote tracking/sensor assistance; and capacitor transfers, neutralizers and nosferatu. Each selected module uses its earned overload graph for the funded cycle. EWAR and assistance persist that profile in their recipient contact, including compatible scripts. Capacitor modules use the modified duration while retaining their established payment, percentage, impedance and pool rules. Payment, effects, cooldowns, aggression and rack heat commit together; heat and capacitor events publish after commit. Normal calls still select ordinary cycles. No player overload control, new admission or production overheating flag is enabled.

Stop and travel remove stored effects and paid heat together, preserving spent resources, generated temperature and cooldowns. EWAR incoming cancellation and invalid-target sweep now also remove the corresponding source activation marker. Remote assistance retains its existing mutual deletion triggers between effect and marker; the store deletes the effect once rather than scheduling both deletions through EF. The heat owner observes assistance membership changes and validates its exact live source key against the remaining projected effect. Recipient docking/system transfer and source burnout therefore stop heat at the physical cleanup boundary, even when the next read arrives later. Ordinary coordinate changes do not add polling work. The existing cold restore policy for bounded paid heat remains unchanged.

The recipient receives the actual overloaded bonuses: sensor assistance changes targeting attributes, and a scripted tracking link changes the recipient's fitted weapon. Stop restores the weapon's baseline. Normal/overloaded repeat cycles select their respective profiles without accumulating an overlay. Capacitor transfers/drains update both pilot pools once; rejected duplicate starts cannot repeat the transfer or publish another event. Rejected heat insertion rolls back pools, effects and cooldowns; rejected removal preserves the effect and heat source. Foreign stops and missing Thermodynamics leave paid state unchanged.

The [overheating foundation](#overheating-calculation-foundation-november-7-2026) remains the build-3662168 catalog and pinned temperature evidence. Carbon Destiny's [ordered ticker at 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/python/destiny/net/server/_baseticker.py) remains the authoritative-update ordering reference. No packet shape, movement arithmetic or stochastic damage approximation changes.

### Automated validation

Development started with exact filter `FullyQualifiedName=Eden.Protocol.Tests.Thermal.ElectronicSupportHeatTests.EwarCommitsTheSelectedNativeOverloadProfileWithItsPaidContactAndHeat&DisplayName~1948`: **1 passed**, **5.65 seconds** (feature build **2.89 seconds**). The initial **29-case** selection passed **23 cases** and failed six test expectations (**27.96 seconds**): optional sensor bonus attributes needed their catalog defaults, and an artificial targeting-range input exceeded the native boosted-range bound. With valid inputs and catalog-aware expectations, all **29 cases** passed (**23.04 seconds**, build **3.07 seconds**).

The **49-case** expansion passed **45 cases** and exposed four remote-assistance double-deletion failures (**64.68 seconds**, build **5.34 seconds**). The existing SQL trigger already removes the marker when its effect is deleted; cleanup now schedules only the effect deletion. Heat membership invalidation also follows those physical triggers. Exact stop/travel/recipient-weapon method filters then passed **8 cases** (**11.66 seconds**, build **3.71 seconds**). The subsequent repeat, warmed-read, NPC and checkpoint selection passed **13 of 14 cases** (**15.11 seconds**); its remaining fixture attempted ordinary offlining in space. The physical source-removal case now uses the existing burnout transition, and the exact physical-cleanup filter passed all **3 cases** (**7.15 seconds**, build **3.00 seconds**). No production fitting restriction was relaxed.

The final affected filter is:

```powershell
$filter = @(
  'FullyQualifiedName~Eden.Protocol.Tests.Thermal'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.PlayerEwar'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.CapacitorWarfare'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteAssistance'
  'FullyQualifiedName~Eden.Protocol.Tests.Combat.CrimewatchTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Hosting.ServerServicesTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.LiveWorld'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.ResidentRead'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitialization'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigration'
  'FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.CharacterLogoffTests'
) -join '|'
.\tools\Test-Feature.ps1 -Filter $filter
```

The final affected selection passed **738 cases**, with zero failed/skipped, in **257.06 seconds** (feature build **1.09 seconds**). It includes **63 new cases** covering native overload profiles and scripts, actual recipient weapon/targeting changes, both capacitor pools, repeated starts, normal/overloaded repeats, source/recipient cleanup, NPC retirement, ownership, skill rejection, insertion/removal rollback, delayed physical cleanup, and detached/reopened checkpoints. Three 100-frame variants assert **zero SQL commands, connection opens and fitting calculations** for warmed heat and recipient snapshots. Existing service/protocol and immediate runtime/persistence dependencies are included. TRX: `artifacts/feature-tests/results/156424f25de442eeb842c8deea6a8ed1/tests.trx`.

Pinned tool and solution restores passed. The final root build passed with zero warnings/errors in **3.47 seconds**. Both Python policy suites passed (**8 catalog**, **9 formatting** cases, **0.93 seconds** combined). Formatting verification passed across **1,134 files**, including the 140-character width check, in **15.86 seconds**. Documentation checks verified **525 local links and anchors**; whitespace verification passed. No full .NET suite was requested or run. Catalog payloads, fixture data and the production coverage inventory are unchanged.

The cases use representative T1/T2 profiles, declared script variants, pilot and NPC targets, explicit artificial fitting budgets and private test worlds. They do not establish real corvette fits or additional hull admission. Other producer families, native module/rack controls, stochastic heat damage/spread, scoped burnout orchestration and resource resizing remain open in milestone 6. NPC neutralizer repair suppression and reactive-hardener timing retain their separate evidence blockers. The full 23-stage program remains active.

### Live acceptance

Not performed; agent client testing is disabled. These overload paths remain internal; native overload presentation, input and gameplay feel remain unverified.

### Optional maintainer checks

None for the internal producer paths. Native overload acceptance belongs to the later command/damage integration.

## Paid missile launcher overload cycles, November 8, 2026

Milestone 6 now covers paid launches from a single missile launcher or a linked bank. Selecting either bank member resolves the same fitted items. The launch operation verifies each launcher and magazine, then reads one fitting graph for the volley. Every member spends its own rounds, creates its own projectile and heat source, and records its modified cooldown. These changes and aggression share one transaction. The world publishes the combined high-rack heat state after the entire volley commits.

The build-3662168 matrix contains 138 admitted heatable launchers across ten launcher groups. All use effect 3001, which modifies the firing interval (51) through the launcher's effective rate-of-fire bonus (1205). A two-launcher Ibis with Light Missile Launcher I uses its catalog budgets and hardpoints. In the tested fit each launcher cycles in 12.24 seconds overloaded and 14.4 seconds on the next ordinary launch. Each Mjolnir Light Missile deals the same 103.75 applied damage to the stationary test NPC at impact. Automatic acquisition, safety checks and the existing in-flight projectile lifecycle still apply. The saved heat deadline belongs to the launcher, so a missile arriving early does not stop the rack heating. See the [catalog and native temperature evidence](#overheating-calculation-foundation-november-7-2026) and the [pinned Carbon Destiny ballpark](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp) for the movement reference.

These producer calls are internal. The production coverage inventory continues to mark player overheating as unfinished. Turret volleys and other module families still need paid cycle integration. Native module and rack controls, the damage probability and propagation rules, and burnout during active cycles remain open.

Historical heat research describes a slot-distance probability for individual modules. The simultaneous case still needs build-specific evidence. When two launchers finish together and one burns out, the damage order can change whether its neighbor takes damage. The bank heat owner retains both funded deadlines at the same timestamp, leaving that decision to damage settlement. [Original heat research](https://github.com/pyfa-org/eos/issues/12)

### Automated validation

The exact existing grouped-missile test passed before the change. Development then used the exact new bank-payment method, which passed both resident and file-backed cases. The expanded 16 new cases cover T1, T2, named, faction, storyline, polarized and officer examples, normal and automatic pilot targeting, per-launcher payment, missing Thermodynamics, an empty magazine, a failed second heat write, a funded nanite repair on another rack, physical burnout and detached checkpoint recovery. The warmed test measures one fitting calculation for a two-launcher start and zero SQL commands, connection opens and fitting calculations over 100 subsequent paired heat and projectile-contact reads. These measurements cover reads between launch and impact.

The first exact filter was `FullyQualifiedName=Eden.Protocol.Tests.Combat.WeaponBankTests.GroupedMissileLaunchesPersistSeparateProjectilesAndRollbackOnAnEmptySlave` (one pass in 5.33 seconds). The first new exact filter was `FullyQualifiedName=Eden.Protocol.Tests.Thermal.MissileHeatTests.BankPaysOneRoundAndOneHighRackCyclePerLauncher` (two passes in 6.81 seconds). The affected gameplay selection passed 638 tests in 213.20 seconds with zero skipped:

```text
FullyQualifiedName~Eden.Protocol.Tests.Thermal|FullyQualifiedName~Missile|FullyQualifiedName~WeaponBank|FullyQualifiedName~Eden.Protocol.Tests.Combat.CrimewatchTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.LiveWorld|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ResidentRead
```

A subsequent exporter correction replaces stale heat and paste-repair evidence. Regeneration against the installed catalog updates 1,826 evidence descriptions, including specific launch evidence for all 138 heatable missile launchers. Comparison across all 6,079 entries verified every admission, support state, capability flag and other field. The new exact filter `FullyQualifiedName=Eden.Protocol.Tests.Persistence.ShipContentCoverageTests.MissileLaunchEvidenceKeepsNativeOverheatingPartialAndExcludesTheCivilianLauncher` passed. The final exporter selection `FullyQualifiedName~ShipContentCoverageTests|FullyQualifiedName~OverloadCatalogTests` passed 39 cases in 6.25 seconds with zero skipped. Tool and solution restores passed, and the final solution build took 0.70 seconds with zero warnings or errors. Both Python policy suites passed (8 catalog and 9 formatting cases in 0.95 seconds combined). Formatting verification passed for 1,135 files in 15.86 seconds. The full .NET suite was not requested.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None for the internal launch path.

## Remaining paid module overload cycles, November 8, 2026

The remaining 916 admitted heatable profiles in build 3662168 now have internal paid cycles. The catalog groups comprise 580 hybrid, projectile and energy turrets, 251 armor and shield hardeners, 43 capacitor boosters and 42 local support modules. Local support includes sensor boosters, tracking computers, missile guidance computers and omnidirectional tracking links. Together with the preceding producer checkpoints, these groups cover the paid-cycle portion of milestone 6 for all 1,826 admitted profiles.

A turret bank resolves its catalog damage or firing-rate program on the earned fit. Each member pays its own ammunition, crystal wear, capacitor and cooldown, and contributes heat for its funded interval. Resident nonfatal NPC volleys reuse the calculated weapon profiles across shots within one fitting generation. Fatal settlement records heat alongside the payment and destruction transaction. Pilot-target volleys use the existing aggression and damage settlement. Local hardeners and support modules project their overload modifiers through the active fitting graph until stop or paid expiry. Capacitor boosters spend their usual charge on the shortened cycle.

The tests use representative fits with explicit fixture budgets for turrets. They exercise nonfatal NPC fire, fatal NPC settlement, pilot targets, grouped payment, repeated commands and detached heat/cooldown snapshots. Warm repeats with each resident turret family incurred zero SQL commands, connection opens and fitting calculations. These counts describe the volley operation. Local activation cases cover stop and deadline expiry, including module fields with catalog defaults. The build-specific source remains the [native heat and overload calculation record](#overheating-calculation-foundation-november-7-2026). This checkpoint reuses the existing Destiny movement and Blue wire behavior.

Native overload controls, notifications, stochastic damage to nearby modules and the resulting burnout during active cycles remain unfinished. The inventory retains the partial overheating state for all 1,826 profiles. The 916 updated entries describe their paid cycle owners. No additional module or hull admission is implied.

### Automated validation

Development began with the exact existing method `FullyQualifiedName=Eden.Protocol.Tests.Combat.WeaponBankTests.EnergyAndProjectileBanksUseTheirExistingChargeRules`. The expanded turret cases initially advanced the clock after seeding a nearly destroyed NPC, allowing shield recharge, and later changed a catalog security row after opening the read cache. Final fixtures set security before the first catalog read and seed the fatal target at the firing timestamp. The six-case turret filter passed in 9.21 seconds after these corrections.

```text
FullyQualifiedName~Thermal|FullyQualifiedName~WeaponBank|FullyQualifiedName~PilotTurret|FullyQualifiedName~PilotCombatTests|FullyQualifiedName~LiveCombat|FullyQualifiedName~HybridTier|FullyQualifiedName~EnergyTier|FullyQualifiedName~ProjectileTier|FullyQualifiedName~Hardener|FullyQualifiedName~CapacitorBooster|FullyQualifiedName~SupportModule|FullyQualifiedName~OverloadFitting|FullyQualifiedName~ShipContentCoverage|FullyQualifiedName~LiveWorld|FullyQualifiedName~ResidentRead
```

The first broad run passed 697 of 711 cases. All 14 failures came from the existing projectile-tier restart test calling startup reconciliation on its running world. The fixture now stops and saves that world before reopening it. The exact failing method plus the new overload class passed all 27 cases in 17.82 seconds. The final affected selection above passed **711 cases** with zero skipped in **268.25 seconds**. Tool and solution restores passed. The final build took 0.86 seconds with zero warnings or errors. Both Python policy suites passed (8 catalog and 9 formatting tests), and formatting verification passed across 1,136 files. Document checks verified 513 distinct local references. Regeneration against the installed catalog changed exactly 916 evidence descriptions across 6,079 entries. All admission decisions and capability flags were preserved.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None for these internal overload operations.

## Burnout and charged ship resources, November 8, 2026

When damage takes an online module offline, the owning transaction advances shield or capacitor charge to the burnout time using the old fitting and recharge duration. It then carries the charged fraction to the new capacity. A recharge-duration change alone also starts a new interval. Other resource timestamps and raw armor and structure damage survive the transition. An absent balance represents a full resource under both fits. Rolling back restores condition, online state and charge together. Reopening an older save with a burned-out module still marked online applies the same transition at reconciliation time.

The staged build-3662168 archive matched SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. Inert inspection of `dogma/attributes/chargedAttribute.pyj` confirmed that `ChargedAttribute.Update` rescales the stored charge by its previous capacity and uses the exponential recharge curve. Eden uses its existing fitting mutation boundary to settle elapsed time. [Pinned Carbon Destiny movement ticker](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)

A scan of all 12,809 archive bytecode entries found the heat attenuation attribute name in dogma constants and QA type validation. It supplied no server damage roll or simultaneous-burnout ordering. The historical experiments describe end-of-cycle heat, physical slot distance and rack occupancy, with uncertainty around offline slots. Damage propagation remains evidence-blocked. The next independent work in milestone 6 is cancelling active controllers for the affected module or weapon bank and sending native overload notifications. [Historical heat experiments](https://github.com/pyfa-org/eos/issues/12)

The coverage ledger now credits Nanite Repair Paste for both ancillary armor fuel and cargo-funded module repairs. The paid repair check requires the production paste type and its valid catalog price. Module overheating remains partial.

### Automated validation

The exact filter `FullyQualifiedName=Eden.Protocol.Tests.Thermal.ModuleConditionTests.BurnoutSettlesChargeAtTheOldRateAndPreservesTheFractionAcrossReopen` reproduced the original issue on all four cases. After the fix, all four passed in 6.77 seconds. The module-condition class passed 22 cases in 14.98 seconds, including rolled-back battery burnout and two successive startup reconciliations. The four module variants cover capacity decreases, a capacity increase and a recharge-only change. Each reads the new charge from the running world and from the reopened database.

The first broader selection passed 448 of 450 in 137.23 seconds. Both failures reproduced in an isolated checkout of `6bb3352`. Reading condition alongside pilot membership now meets the original nine-command budget for two warmed module reads and one skill-bonus read. The passive-tier audit checks the six admitted active assault damage controls separately from the 862 passives. Both exact baseline failures passed after correction. The paste coverage test passed its two catalog-price cases in 6.61 seconds. An overlapping development build encountered a Windows file lock before executing that test. The subsequent builds used the shared output sequentially.

The final affected filter was

```text
FullyQualifiedName~Eden.Protocol.Tests.Thermal|FullyQualifiedName~PassiveFittingTests|FullyQualifiedName~PassiveTierTests|FullyQualifiedName~FittingResource|FullyQualifiedName~FittingSnapshotTests|FullyQualifiedName~ResidentReadTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~DetachedCheckpointTests|FullyQualifiedName~ShipContentCoverageTests|FullyQualifiedName~AssaultDamageControlTests
```

All 489 selected cases passed with zero skipped in 156.57 seconds. Tool and solution restores passed. The final solution build completed in 1.57 seconds with zero warnings or errors. Both Python policy suites passed (8 catalog and 9 formatting cases), and formatting verification passed across 1,136 files. Regeneration against the installed catalog preserved the source fingerprint, classified all 6,079 entries and changed only type 28668. All 1,826 admitted heatable profiles retain their partial overheating check. The full .NET suite was outside this focused run.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None for the internal burnout transition.

## Scoped burnout cancellation and overload notifications, November 8, 2026

The selected pilot's update coordinator now checks committed module condition before controllers can repeat a paid activation. Every module effect controller implements a scoped stop through its existing cancellation path. A burned-out turret or launcher member stops the containing bank. Other fitted modules retain their running cycles. Already launched missiles keep their paid projectile lifecycle. Damage, capacitor, ammunition and cooldown settlement continue under their existing world owners.

A resident, ownership-checked module view caches condition, online state and the catalog overload effect. Condition and membership commits invalidate it. Quantity-only ammunition writes and position coordinates do not invalidate that view. Cold reads batch condition rows for the requested ship. Unsupported definitions without module HP have no condition entry. A saved condition still requires a valid HP profile.

The native adapter emits damage changes, the online effect stopping, and overload start/stop through the existing named dogma notifications. Overload effects follow committed paid heat contributions and their exact cycle identities. Duplicate observations emit no repeat event. A natural expiry supplies the exact paid stop deadline, including late observations. Session cleanup resets the monitor before a fresh prime.

Inert inspection verified the staged build-3662168 archive SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. `godma.StateManager.OnGodmaShipEffect` takes item/effect IDs, event time, start/active flags, environment, start time, duration, repeat and actual stop time. Category-5 starts clear pending-overload state. Category-5 stops clear pending-stop-overload state. `ProcessPendingOverloadUpdate` is a client-local scatter event. The existing `ShipEffectChanged` wire model supplies the remote notification. Carbon's pinned movement implementation remains the reference for flight simulation. [Carbon Destiny revision 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)

Native overload commands and stochastic heat damage remain open. These notifications observe the internal funded producer paths. Production overheating coverage remains partial for all 1,826 admitted heatable profiles.

### Automated validation

Development started with the exact filter `FullyQualifiedName=Eden.Protocol.Tests.Thermal.ModuleConditionTests.BurnoutCancelsThePaidLocalRepairWithoutRefundingCapacitorOrCooldown`. The first build identified a missing inventory namespace import. The new controller cases initially required their flight snapshot before activation. The bank fixture also needed its native 40 module HP. Those fixture inputs are now explicit. All eight new cases passed in the affected selections.

The broad affected filter was

```text
FullyQualifiedName~Thermal|FullyQualifiedName~WeaponBankTests|FullyQualifiedName~ShieldBoostTests|FullyQualifiedName~ArmorRepairTests|FullyQualifiedName~LocalRepairTests|FullyQualifiedName~HardenerTests|FullyQualifiedName~SupportModuleTests|FullyQualifiedName~RemoteRepairTests|FullyQualifiedName~CapacitorWarfareTests|FullyQualifiedName~RemoteAssistanceTests|FullyQualifiedName~PlayerEwarTests|FullyQualifiedName~PropulsionTests|FullyQualifiedName~TackleTests|FullyQualifiedName~ResidentReadTests|FullyQualifiedName~PilotSessionTickTests
```

All **963 cases** passed with zero skipped in **499.91 seconds**. Final corrections batch condition reads for the owning ship, preserve the exact paid stop key and leave healing notices with their existing repair owner. Final verification against `main` at `66877a4`, including the concurrent combat-anomaly session changes, used

```text
FullyQualifiedName~ModuleConditionTests|FullyQualifiedName~BurnoutOfEitherBankMember|FullyQualifiedName~MissileBankBurnout|FullyQualifiedName~CombatAnomalyTests|FullyQualifiedName~NaniteRepairProtocolTests
```

All **40 selected cases** passed with zero skipped in **27.20 seconds**. The new cases exercise independent local shield/armor cycles, both turret-bank members, both missile-bank members, paid projectile retention, native overload start/expiry/burnout notices and duplicate observation. Each active overload and post-burnout 100-frame monitor case asserts **zero SQL commands, connection opens and fitting calculations**. The final solution build passed in **6.94 seconds** with zero warnings or errors. Tool/solution restores, both Python policy suites (8 catalog and 9 formatting cases), formatting verification across 1,146 files and 536 documentation references passed. The full .NET suite was outside these focused selections. Production overheating capability flags retain their partial state.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None for the internal paid producer boundary. Native module presentation remains unverified.


## Complete overheating and native controls, November 8, 2026

Milestone 6 is implemented for the existing admitted content. All **1,826 admitted heatable profiles** now connect native module/rack selection to the previously verified paid producers, earned overload modifiers, resident rack heat, adjacent damage, burnout, native notifications and saved condition. Station repair and cargo-funded nanite repair complete the condition lifecycle. This closes the earlier checkpoint limitations in this topic. Other milestones and hull admission remain separately tracked.

### Evidence and explicit ordering policy

The user supplied [EVE University's Overheating guide](https://wiki.eveuniversity.org/Overheating). Its controls, end-of-cycle damage model, occupancy, slot distance and repair behavior provide the remaining gameplay reference. The [original heat experiments mirrored by EOS](https://github.com/pyfa-org/eos/issues/12) independently describe the probability factors. The implementation uses those measured rules with the pinned catalog's values. It does not claim exact CCP random draws or undocumented event ordering.

For each completed paid source cycle, the target damage probability is `rackHeat / 100 * onlineModules / totalSlots * attenuation^distance`. The numerator counts online, unburnt high/medium/low modules across the ship. The denominator includes all high/medium/low slots and rig slots. Distance is the absolute physical slot difference in the same rack, with no wrapping. Offline modules remain damage targets and are excluded from the numerator. Each successful trial applies the source's effective heat damage from the earned fitting graph, so Thermodynamics is applied once. Raw rack temperature retains the pinned native calculation and is not rounded for display or shared observation.

Sources at a shared completion deadline resolve in ascending module item ID, with targets in physical slot order. A source burnt by an earlier completion cannot contribute later damage. This deterministic ordering is an Eden policy where the evidence is silent. A persisted random seed and paid cycle/target identity derive stable SplitMix64 trials. Duplicate observers, late frames and retries cannot reroll a paid interval. The persisted trial identity makes stochastic gameplay reproducible.

The native evidence remains build **3662168**, archive SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**. Inert inspection of `slotsContainer.pyj.CheckOverloadRackBtnState` confirms that a rack command's anchor is its first module, which can be passive. `PilotOverloadStore` therefore validates the anchor's physical rack, then selects its eligible heatable members. `StateManager.Overload` ignores the single-call return and tracks a local pending flag. Rack replies preserve the native Python list of module IDs. Category-5 `OnGodmaShipEffect` events clear pending start/stop flags. `ProcessPendingOverloadUpdate` remains a local client event and is not invented as a network notification. The prior [native overload record](#scoped-burnout-cancellation-and-overload-notifications-november-8-2026) retains the source files and field evidence. The Carbon organization was consulted again and supplies no authoritative server heat-damage implementation. The existing Destiny reference remains revision `27ee40b38a563d29054b32f64c3ebc87fabaec1f`.

### Native controls and authoritative settlement

`Overload`, `StopOverload`, `OverloadRack` and `StopOverloadRack` validate active ship ownership, fitted membership, native effect identity, online/condition state, Thermodynamics and paste-repair exclusion. Single selection expands an existing weapon bank. Rack selection handles each eligible physical member, including a passive anchor. Invalid commands preserve requests, resources and inventory.

Preheating affects the next paid activation. A running ordinary cycle retains its original payment and bonuses until its next cycle. Stop-overload retains an already funded hot cycle through its deadline. If an ordinary cycle ends without repeating, a pending hot selection becomes inactive preheat and receives the native acknowledgement. Ship primes include effective online state, current module damage, selected overload effects and unrounded rack heat/absorption. Repeated commands and observation preserve funded cycle identity.

The world owner advances damage without a connected observer. Nonfatal trials remain resident and warm observation incurs zero SQL commands, connection opens and fitting calculations. Burnout atomically commits damage, offline state, heat and activity removal, then clears the overload request. Controller cancellation stops the affected active module or the whole turret/missile bank before repetition. Paid capacitor, fuel, cooldown and launched projectiles retain their established ownership. Shield/capacitor capacity changes settle at the exact burnout deadline and preserve charge fractions. Native damage, offline and overload-stop notices carry the resulting state and funded stop time.

Ordinary position updates preserve preheat, including warp movement. Docking, system transitions, developer translocation and session cleanup clear selection. Travel clears paid sources in its own transaction, with registry cleanup after commit. A rejected travel transaction preserves preheat. Moving or repairing an item invalidates the resident profile without erasing condition.

Heat JSON now includes module profiles and the damage seed, with compatible defaults for old records. Checkpoints capture temperature and condition from one generation. A detached earlier checkpoint retains the earlier online/undamaged state even if the running world later burns out a module. Cold reopen settles retained temperature and paid deadlines without retroactively running combat controllers or drawing damage for offline elapsed time. Saved damage survives independently of charge/crystal wear. A rejected burnout write rolls back condition, online state and heat together, leaving the same paid trial available for retry.

### Partial nanite material settlement

Paste is reserved from owned cargo at repair start. Cancellation repairs the earned HP and charges the ceiling of earned HP times the saved unrounded material rate, returning the unused reservation once. New material rates are frozen with the repair, so later catalog/skill changes cannot alter that reservation. Completion consumes the quoted total. Returned cargo uses existing stack capacity or creates owned stacks, and emits native inventory changes. Travel, disconnect and restart use the same settlement. The source ship receives the return while owned, with the pilot's active ship as fallback after ownership loss. Returning reserved assets can exceed the current cargo capacity.

World schema **112** adds `PasteUnitsPerDamage` to paid repair rows. Legacy rows default to zero and retain their original prepaid contract because their unrounded start-time rate cannot be reconstructed reliably. This avoids a migration-created grant. A failed paste return rolls back repair progress, material changes and schedule removal, and retry settles once. Stale generation keys cannot stop replacement repairs.

The regenerated production ledger preserves the source fingerprint, all **6,079 entries**, all admitted IDs and every capability other than heating. Exactly **1,826 overheating checks** become implemented and **1,762 records** become Complete. The other heatable entries retain separate missing capabilities. Totals remain **235 admitted hulls**, **3,408 modules/rigs**, **801 charges** and **76 combat drones**.

### Automated validation

Development began with exact control and damage cases. The initial 408-case thermal selection passed 405 and exposed three issues: idle invalidation causing SQL, metadata-only idle projection and an outdated schema assertion. Those were corrected and the exact eight-case selection passed in 6.62 seconds. Twelve new control/damage cases then passed in 11.94 seconds. Partial-refund rejection tests were corrected to assert the existing current-condition return and EF exception wrapper.

Three subsequent broad selections were interrupted after detecting historical prepaid-material and unfinished-heating assertions, including the remote-assistance coverage test. Those runs are incomplete and excluded from completion totals. The same-tick refund expectation now includes the returned reservation, and all 19 native program checks assert implemented heating. A repository-wide search found the remaining cross-feature assertions in remote assistance, mutadaptive repair admission and the ancillary paste fixture. Their exact three-case selection passed in 6.35 seconds after loading the verified thermal/price fixture where needed. Additional fixtures were corrected to use the intended price and to install the rollback trigger before publishing the test profile. The exact filter `FullyQualifiedName~EachDistinctProductionProgramHasAValidatedDefinitionAndImplementedHeat|FullyQualifiedName~HeatDamageRuleTests|FullyQualifiedName~PaidDamageAndBurnoutAdvance` passed **25 cases**, zero skipped, in **9.27 seconds**. These include same/different completion deadlines, offline adjacent targets, rack isolation, unobserved nonfatal damage, atomic burnout rejection/retry and detached checkpoint generations.

The final affected filter, built against the combined anomaly changes at `cd817d3` and schema 112, is

```text
FullyQualifiedName~Thermal|FullyQualifiedName~WeaponBankTests|FullyQualifiedName~ShieldBoostTests|FullyQualifiedName~ArmorRepairTests|FullyQualifiedName~LocalRepairTests|FullyQualifiedName~HardenerTests|FullyQualifiedName~SupportModuleTests|FullyQualifiedName~RemoteRepairTests|FullyQualifiedName~CapacitorWarfareTests|FullyQualifiedName~RemoteAssistanceTests|FullyQualifiedName~PlayerEwarTests|FullyQualifiedName~PropulsionTests|FullyQualifiedName~TackleTests|FullyQualifiedName~ResidentReadTests|FullyQualifiedName~PilotSessionTickTests|FullyQualifiedName~FittingSnapshotTests|FullyQualifiedName~ShipContentCoverageTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~Translocation|FullyQualifiedName~Stargate|FullyQualifiedName~DogmaGraphTests|FullyQualifiedName~ModuleFittingTests|FullyQualifiedName~PassiveFittingTests|FullyQualifiedName~DetachedCheckpointTests|FullyQualifiedName~CombatAnomalyTests|FullyQualifiedName~AllFiveStaticProfilesHaveImplementedHeat|FullyQualifiedName~StaticAdmissionRejectsAllEightMutationTemplatesAndPricedPaste
```

All **1,082 selected cases passed**, zero skipped, in **508.25 seconds**. The final selection includes the corrected cross-feature assertions, serialized condition overlay and schema-112 integration. Tool and solution restores passed. The final solution build completed in **0.92 seconds** with zero warnings or errors. Both Python policy suites passed (**8 catalog**, **9 formatting** cases in **1.02 seconds** combined). Formatting verification passed across **1,158 files**, including the 140-character width policy. Documentation links/anchors and `git diff --check` passed. Coverage regeneration and comparison preserved the catalog fingerprint and admissions and established the 1,826 implemented heating checks described above. The full .NET suite was not requested or run. Automated protocol assertions establish replies, primes, effect/attribute events and material updates, while native presentation remains unverified.

A concurrent NPC notification correction landed at `fbbbe5d` while the long run was finishing. Final integration against that revision used `FullyQualifiedName~OverloadControlTests|FullyQualifiedName~ModuleConditionTests|FullyQualifiedName~NaniteRepairProtocolTests|FullyQualifiedName~CombatMessageTests|FullyQualifiedName~DroneAnomalyProtocolTests`. All **45 selected cases passed**, zero skipped, in **23.09 seconds**. This verifies shared protocol composition without repeating the successful broader selection.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

Observe module/rack pending lights and heat gauges through a normal cycle, a hot cycle and burnout. Confirm the repaired cargo quantity after stopping a partial nanite repair. Native rendering, input and gameplay feel remain unverified by automation.

## CPU and power-grid skill budgets, November 9, 2026

The reported Catalyst fit showed **49.5 / 222.5 CPU remaining**, while the online rejection used **5 / 178** and required **15 CPU** for a 1MN Afterburner II. Both views imply 173 CPU already used. The missing 44.5 CPU is precisely CPU Management V's 25% bonus on 178. This screenshot is user-provided evidence, not agent live acceptance.

Eden applied CPU Management and Power Grid Management in its authoritative `FittingRules.Apply` and sent the resulting absolute output attributes to Godma, but omitted those skills from `PilotBrain` ship effects. Static inspection confirms that `clientDogmaLocation.OnlineModule` calls local `Activate` before remote `SetModuleOnline`. The local graph therefore rejected a legal fit before the request reached Eden. `ClientDogmaInstanceManager.GetFittingDogmaLocation` supplies `_GetBrainForGhostFitting` to the simulator; that method reuses the current character brain or reads `GetAllInfo.charInfo`. Simulation had the same missing budgets.

The two resource-output skills now share named Gameplay definitions between authoritative calculations and native brain generation. Earned levels emit one ship item modifier (`M`, post-percent operation 6, no extras, source skill ID) per trained skill, at 5% per level. Zero-level skills emit no bonus. Existing `GetAllInfo` and versioned `OnServerBrainUpdated` paths carry these effects. No saved skills, module costs or resource limits are changed, and genuine overload remains rejected.

Pinned catalog types **3426 / CPU Management** and **3413 / Power Grid Management** supply 5 through attributes **424 / 313**; effects **368 / 218** multiply those sources by skill level, and effects **397 / 490** apply ship item post-percent modifiers to output attributes **48 / 11**.

Sources: inert inspection of staged build-3662168 `code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, specifically `clientDogmaLocation.OnlineModule` / `Activate`, `baseDogmaLocation._StartModuleOnlineEffect`, and `clientDogmaIM.GetFittingDogmaLocation` / `_GetBrainForGhostFitting`. The [EVE University fitting guide](https://wiki.eveuniversity.org/Fitting_ships) and [support skills reference](https://wiki.eveuniversity.org/Support_skills) confirm whole-ship CPU and power-grid bonuses; the pinned implementation remains the build-specific reference. Consulted [Carbon Blue Marshal.cpp at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) for the existing NEWOBJ/dictionary representation. This fix reuses that adapter and changes no codec or movement behavior.

**Automated validation.** The exact-method filter `FullyQualifiedName=Eden.Protocol.Tests.Persistence.PilotBrainTests.EarnedFittingOutputSkillsMatchTheAuthoritativeBudget|FullyQualifiedName=Eden.Protocol.Tests.Persistence.PilotFittingTests.NativeFittingBudgetAllowsEarnedCapacityAndRejectsRealOverload` passed all **12 cases** (4.23 seconds build, 9.17 seconds test command). Coverage includes earned levels 0 through V, encoded gray-matter round trips, real-world GetAllInfo budgets, successful online notifications, true CPU/power-grid rejection without state changes, and reopened online state. An initial test assertion used CLR integer/string types for decoded Blue values; it was corrected to assert their actual wire representations before the passing run. Final affected validation passed **74 cases** in 32.33 seconds. The OR-combined filter selected `FullyQualifiedName~Eden.Protocol.Tests.Persistence.` with each of `PilotBrainTests`, `PilotFittingTests`, `PassiveFittingTests`, `EquipmentBonusTests`, `ModuleFittingTests`, `CatalogFittingReadTests`, `ShipRigTests`, and `FittingConstraintTests`, plus `FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.FreeSkillPointServiceTests`. Tool restore (0.25 seconds), solution restore (0.68 seconds), build (5.26 seconds, zero warnings/errors), catalog policy (8 cases, 1.42 seconds), formatting policy (9 cases, 0.19 seconds), and direct `Format.ps1 -Check` (28.35 seconds) passed. The first formatting wrapper passed its switch as a positional string and did not execute verification; the direct invocation above completed it. The full .NET suite was not run.

**Live acceptance.** Not performed; agent client testing is disabled. Native fitting and simulation presentation remain unverified.

**Optional maintainer checks.** After updating the server and reconnecting, online the reported afterburner and reopen the same simulated fit to compare CPU/power-grid budgets.

## Heat during resident ship transitions

A committed ship transfer can enter the heat owner again while clearing the previous overload selection.
Deadline advancement now waits for the surrounding resident action to release its scope so the heat loader
cannot read a completed transaction. Existing coverage exercises both leaving space with a paid cycle
and leaving after burnout. It checks cycle cancellation, retained rack heat and the paid capacitor and cooldown.

[EVE University's overheating reference](https://wiki.eveuniversity.org/Overheating) describes continued
rack cooling while docked. The local EveJS 261108.1 `moduleHeat.js`, SHA-256 prefix `C5C30F1133BEF594`,
also tracks rack cooling and burnout as separate effects.

**Live acceptance.** Not performed. Agent client testing is disabled.

## Published hull completion

The build 3662168 exporter evaluates every published ship type against its assembly or capsule recovery path and its
catalog roles. A hull with a fleet hangar uses the same capacity and permission rules regardless of ship class. Freighter,
industrial-command and subcapital maintenance bays supply the same mobile fitting service as capital maintenance bays.
The Orca has its own compact industrial core cycle. Barges and exhumers check the fitted Modulated Strip Miner II
and Modulated Deep Core Strip Miner II, compatible crystals and the Mercoxit cloud profile.
[Fleet hangars](capital-logistics.md#shared-fleet-hangars) · [Mobile refitting](capital-logistics.md#mobile-refitting) ·
[Porpoise and Orca fleet compression](capital-logistics.md#porpoise-and-orca-fleet-compression)

Zephyr type **2078** fits Prototype Iris Probe Launcher **2083**. Passive acquisition by Sleeper drones in wormhole
systems skips the Zephyr. Echelon type **3532** fits Purloined Sansha Data Analyzer **3581** and can use it on data
containers. The native type-bonus records and the fitting selectors in `client/typedogma` identify both exclusive fits.
[CCP Zephyr announcement](https://www.eveonline.com/news/view/holiday-gift-for-all-capsuleers-the-zephyr) ·
[CCP September 24, 2026 notes](https://www.eveonline.com/news/view/patch-notes-version-24-01#patch-notes-for-2026-09-24.1)

The Covert Ops survey bonus reads the fitted charge's flight delay using effects **4479** and **4480**. The Entosis
fitting graph applies the interceptor CPU penalty from effect **6170** through fitted effect **6171** and the existing
activation restriction still applies. Effect **6993** reduces the Virtuoso and Victor's active booster penalty magnitudes
and preserves the saved side-effect draws. The Geri and Bestla use effect **11518** for the maximum velocity of their
webification drones.
[CCP survey probe notes](https://www.eveonline.com/de/news/view/patch-notes-for-119.5-release) ·
[CCP Virtuoso and Victor roles](https://www.eveonline.com/news/view/at-xv-prizes) ·
[CCP Geri and Bestla roles](https://www.eveonline.com/fr/news/view/alliance-tournament-xviii-wrap-up)

Capsule types **670** and **33328** enter the world through boarding and recovery. The active clone's **33329** AU-79
implant selects the Auroral variant. Capsule assembly and module fitting remain disallowed. The implant and capsule
type follow clone changes, and the implant survives capsule destruction as specified by its pinned non-destructible
attribute. In space, Eden publishes the new slim item for the existing Destiny ball ID.
[Golden Pod implant record](characters.md#auroral-capsule-and-clone-implant) ·
[Carbon Destiny ballpark at 27ee40b](https://raw.githubusercontent.com/carbonengine/destiny/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp)

The catalog source fingerprint is `45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA`. The comparison used
EVE.js 261108.1 `shipService.js` (`C34C3573C11C`), `shipServiceAccess.js` (`376873BFABED`), `moduleOperation.js`
(`C27F281DEB63`), `dogmaService.js` (`2D54D3DB0E48`), `surveyProbeRuntime.js` (`0A9EA2C4CA85`),
`boosterRuntime.js` (`CC232B05E67C`), `entosisLinkRuntime.js` (`AFE03A1E9E0F`) and `droneDogma.js` (`8334D41D1F95`).
[Exported coverage](../ship-content-coverage.json) ·
[Regeneration commands](../feature-notes.md#ship-and-module-completion-program) ·
[Validation results](../feature-audit-3662168.md#ships-marked-complete-update-december-2-2026)

## Published module eligibility

The module inventory counts every category 7 entry whose `client/types` record is published for build 3662168.
Ship equipment passes production fitting and operation checks. For retired links, the operation is save conversion
to a working replacement. For Lux turrets, the operation is firing through a supported NPC host. The `admitted` field
records direct fitting admission for modules.

| Catalog records | Build 3662168 evidence |
| --- | --- |
| Mining Foreman Links `4274`, `4276`, `4278`, `22553`, `22555`, `22557` | The group 316 records declare the high-slot, online and `warfareLinkCPUAddition` effects. Their saved assets and unfinished jobs convert to the corresponding tier of Mining Foreman Burst. |
| Lux Kontos `34580`, Lux Xiphos `47446`, Lux Ballistra `88348`, Lux Kopis `88349` | Build 3662168 NPC Dogma attribute `gfxTurretID` binds each of these group 53 records to an NPC attack profile. The host supplies the weapon's damage and cycle, and the turret record supplies its identity and graphic. |

[Mining Foreman Link conversion](#mining-foreman-link-conversion) ·
[Integrated Drifter weapons](combat.md#integrated-drifter-weapons) ·
[CCP Mining Foreman Revolution](https://www.eveonline.com/fr/news/view/mining-foreman-revolution) ·
[Energy weapon milestone](#fitting-expansion-milestone-16-energy-turrets-and-persistent-frequency-crystals) ·
[Generated inventory](../ship-content-coverage.json)

### Mining Foreman Link conversion

CCP's Ascension release converted both tiers of Mining Foreman Links into their matching Mining Foreman Bursts. The conversion
included blueprints and in-flight industry work, and refunded active market and contract escrow. Build 3662168 retains the retired
module IDs with only fitted high-slot, online, and `warfareLinkCPUAddition` effects. Their successor modules have effect `6736` and
use the existing paid fleet boost cycle with Mining Foreman Burst Charges. [CCP Ascension release notes](https://www.eveonline.com/news/view/patch-notes-for-eve-online-ascension)

| Tier | Retired module IDs | Retired blueprint IDs | Burst module and blueprint |
| --- | --- | --- | --- |
| I | `22553`, `22555`, `22557` | `22554`, `22556`, `22558` | `42528`, `43544` |
| II | `4274`, `4276`, `4278` | `4275`, `4277`, `4279` | `43551`, `43609` |

World migration 282 applies the same-tier conversions in one startup transaction. Item identities, owners, locations, quantities,
fitting positions, blueprint runs and research levels carry over. Fitted replacements start offline so the normal fitting owner
can check the new burst prerequisites. Installed jobs retain their deadlines and prepaid work. The migration cancels open
market orders and unsettled contracts containing retired IDs and returns their escrow before converting the assets. For an
auction whose issuer has been paid, the migration converts the remaining goods or parcel contents and preserves the winner's claim.
It expires open Eden HyperNet offers with ticket refunds and converts paid, unclaimed prizes and pending account grants to
the matching tier. An intact redeemed stack remains reversible after conversion. [World migration](../../src/Eden.World/Storage/Migrations/RetiredMiningForemanLinkMigration.cs)

### Capital Emergency Hull Energizers

All five variants `40714`–`40718` use effect 6484, `emergencyHullEnergizer`. The fitting layer applies each module's
catalog hull restrictions and the damage-control group limit. One paid cycle multiplies the ship's four structure
resonances by 0.05. The effect ends at its paid deadline and immediately records damage equal to the module's hit points.
A burned-out module requires repair before another activation. Build 3662168 sets the capacitor costs to 8,000–12,000 GJ
and the durations to 14–19 seconds, according to type.

EVE.js 261108.1 follows the native `emergencyHullEnergizer.py` damage assignment and post-multiply bindings. The local
comparison used `space/runtime/scene/modules.js` SHA-256 `9DECE322A0410FE8A9E5EEDEB853C5E24C9CCC929938F55BCFC8E597042FDC61`
and `services/fitting/liveFittingState.js` SHA-256 `604FC96B1E57271FF184DCB096B60CB6E5F9A29B7DB77B7AE0B0A6F404003440`.
[Capital Ship Modules](https://wiki.eveuniversity.org/Capital_Ship_Modules#Capital_Emergency_Hull_Energizer)

### Citizen Miner

Type `48780` in group 2004 declares the same targeted mining effect 67 as other mining lasers. It occupies a high slot
and a turret hardpoint. Its pinned base cycle costs 5 GJ and takes 10 seconds, with 10 km range and 6 m³ ore yield.
Eden uses the normal asteroid mining path, including fitted bonuses and ore-hold delivery. The catalog has no market group.
[Mining fixture generator](../../tools/Export-MiningCatalog.py)

### Module consumer coverage

The inventory checks production fitting before recording the behavior of each published module. The former partial or
external classifications for the following families predated their runtime support.

| Family | Build 3662168 evidence |
| --- | --- |
| Fighter equipment and rigs | The 68 enhancement modules and rigs use owner-skill selector `23069` to modify the deployed fighter's fitted weapon, speed, shield capacity or recharge attributes. Five turret attributes referenced by these modifiers have no values on the pinned published fighter profiles. |
| Capital tractor beams | Types `4252`, `24644` and `81949` restrict fitting to the capital industrial hull group `883`. The Rorqual is admitted and uses the normal paid tractor cycle with each beam's pinned range and velocity. The inventory requires an eligible admitted hull. |
| Mining rigs | The Medium Deep Core Mining Optimization I effect `5069` selects Deep Core Mining and raises fitted yield. The Medium Ice Harvester Accelerator I effect `1190` selects Ice Harvesting and shortens fitted cycle duration. Paid mining reads both values from the same graph. |
| Signal Focusing Kits | The eight kit profiles use effect `744` to shorten duration for modules requiring CPU Management, which includes the cargo and ship scanners. Paid scanning reads the fitted duration. |
| Survey probe launchers | Types `33270` and `33272` use the production probe validator and native `UseMissiles` activation with fitted survey probes. |
| Entosis links | The six published links pass the production validator and use their pinned cycle, range, fuel and capacitor costs during territorial capture. |

The pinned type, effect and attribute records use source fingerprint
`45BBDCA5C79ECA0353BF05854CDE25042DA02CA3D4607C34BAFE10693C33B2EA`. EVE.js 261108.1 corroborates the fighter fitting,
tractor range and velocity, survey charge activation and Entosis cycles through `fighterRuntime.js` (`7E3048354260`),
`tractorBeamRuntime.js` (`F04058F4D7EE`), `surveyProbeRuntime.js` (`0A9EA2C4CA85`) and `entosisLinkRuntime.js` (`AFE03A1E9E0F`).
[Fighters](capital-logistics.md#tech-ii-command-carriers) ·
[Moon survey](information.md#moon-survey-probe-results) ·
[Sovereignty](sovereignty.md) ·
[Generated inventory](../ship-content-coverage.json)

**Automated validation.** The 19-case module filter passed in 14.36 seconds after a 16.09-second feature build
with zero warnings or errors. It covered rig, tractor and Entosis inventory checks, the paid cargo and ship scanner
deadlines, the six Entosis variant cycles, native survey results and the fitted fighter support mutation across a
checkpoint. The final 17-case survey and protection filter passed in 29.54 seconds after an 18.95-second feature build
with zero warnings or errors. It verified the paid flight time of both launchers at two Covert Ops skill levels, the
native survey results, the visible replacement capsule's protection deadline, and the existing gate-cloak lifecycle.
[Validation filters](../feature-audit-3662168.md#modules-marked-complete-update-december-2-2026)
## Published charge coverage

Build 3662168 has **1,017** published charge types. The generated ship content inventory checks ordinary ship charges
through their ammunition owners. It verifies each of the three moon survey probes against the published survey launchers
and the paid survey launch profile. The three probes share group 492 and have distinct flight times. Each accepted launch
spends one loaded probe and resolves through the survey result and removal events.
[Moon survey protocol](information.md#moon-survey-probe-results)

The 15 published Standup charges use the structure ammunition and activation paths. The audit builds a loaded fit for
each charge using a Fortizar in low security and a compatible published Standup defense. It checks magazine capacity,
reload timing, the default module effect and the applicable launch or electronic-warfare profile against the pinned Dogma
data. EVE.js 261108.1 `weaponDogma.js` (`7346a3718ace`) recognizes the same three Standup missile and bomb launcher groups.
The charge roster follows the catalog fingerprint in the generated inventory.

| Family | Published types | Consumer |
| --- | --- | --- |
| Anti-capital missiles | 37843, 37844 | Anticapital Missile Launcher |
| Anti-subcapital missiles | 37846–37848 | Multirole Missile Launcher |
| Guided bombs | 37849, 37850 | Guided Bomb Launcher |
| Variable Spectrum ECM scripts | 37821–37824 | Variable Spectrum ECM |
| Focused warp scrambling script | 47336 | Focused Warp Disruptor |
| Large fireworks | 47300, 47301 | Large Festival Launcher |
| Flak | 63195 | Point Defense Battery |

[Generated inventory](../ship-content-coverage.json) ·
[Structure ammunition and reloads](structures.md#resident-structure-ammunition-and-reloads) ·
[Standup area weapons and fireworks](structures.md#standup-area-weapons-and-fireworks) ·
[Point defense batteries](structures.md#standup-point-defense-batteries)
