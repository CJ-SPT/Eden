# Planetary industry

- [Corporation customs offices, deployment and taxes](#corporation-customs-offices)
- [Stranded customs office recovery](#stranded-customs-office-recovery)
- [Orbital combat, reinforcement and repair](planetary-customs-combat.md#pinned-combat-and-presentation)
- [Native colony templates](planetary-templates.md#native-colony-templates)
- [Shared resource depletion and recovery](planetary-resources.md#shared-depletion-and-recovery)

## Corporation customs offices

Corporations can launch a gantry for an eligible planet with a vacant orbit. A managing pilot needs Anchoring I and
must launch from the active ship near the planet. The owning corporation anchors the gantry, fills its shared
material bay and starts onlining. Anchoring takes 30 seconds and onlining takes 15 minutes. The upgrade consumes
eight units each of Broadcast Node, Recursive Computing Module, Self-Harmonizing Power Core and Wetware Mainframe.
The orbit reserves one slot throughout construction. Unanchoring and scooping can recover an empty gantry.

The owner can set a reinforcement hour and seven tax rates for corporation, alliance and standing-based access.
The office derives standing from the owning corporation's contacts for the visiting corporation or its alliance.
It quotes the player's current rate, or Python `None` for denied access. Surface imports and exports require the
quoted rate to still match the authoritative tariff at settlement. The owning corporation receives its share in
the master wallet, while high-security transfers separately charge CONCORD at 10% less one percentage point per
level of Customs Code Expertise. Imports charge half the export rate. Existing Interbus offices use the operator's
configured NPC rate. Ship cargo remains compartmentalized by pilot, so an office owner cannot access visitors'
stock. A nearby CEO or director can transfer an online office to another eligible corporation. Corporation closure
removes its orbitals as part of the closure transaction.

The build **3662168** record uses the original archive SHA-256 prefix `37fb2af4fa0ec5c8`. The native
`eveMisc.LaunchFromShip` sends `ship.Drop(items, corporationID, ignoreWarning)` and reads the per-item list of
launched IDs. `menusvc.AnchorOrbital` and `OrbitalMaterialUI.InitiateUpgrade` use the system-bound `posMgr`;
the material window deposits using `MultiAdd` with specialized material bay flag **151**.
`OrbitalConfigurationWindow` reads a six-field settings tuple with tax rates in a KeyVal and submits those
fields together with the orbital ID. The ownership menu calls `beyonce.CmdTransferCorpAssetOwnership` with the
office ID and both owners. Category, types, and orbital states follow the pinned catalog and client constants.

The EVE.js comparison used `planetOrbitalRegistryBrokerService.js` (`9f587fc20393e568`),
`planetOrbitalState.js` (`e14ab4eb7c5ec6f3`) and `posMgrService.js` (`53b9b6fdbfd2e2cb`). The
native signatures, fixed IDs and visible states come from Eden's pinned build. Eden uses a vacant slot near the
nearest valid planetary surface, with a maximum deployment altitude of 10,000 km. A vacated orbital stays open
for player corporations. [CCP Customs Offices](https://support.eveonline.com/hc/en-us/articles/203269921-Customs-Offices) ·
[EVE University POCO](https://wiki.eveuniversity.org/POCO)

[Documentation index](../README.md) / [Protocol index](../protocol.md)

### Stranded customs office recovery

`planetOrbitalRegistryBroker.RevertOrbitalsToInterBus({solarSystemID: [officeID, ...]})` restores service to an online
office left behind by a corporation closed under older world behavior. The selected session needs the Programmer
capability. The resident operation verifies the saved corporation closure, the office's ownership start and its exact
solar system. Each batch accepts up to 32 systems and 128 distinct offices, and a missing, destroyed, unfinished or
actively owned office rejects the entire batch.

The change uses Eden's existing InterBus owner and NPC tariff, and clears the previous corporation's tax and
reinforcement preferences. The physical office, any existing reinforcement deadline and damage, and all private cargo
retain their saved identities and contents. The next tariff settlement records InterBus as counterparty. Repeating a completed
batch returns Python `None` without changing the resulting office. New corporation closures continue to retire the
corporation's orbitals through the existing closure transaction.

Build **3662168** `eveplanet/orbital.pyj` `OrbitalOwnershipChanger.ChangeOwnerToInterBus` collects offices for a
single corporation, groups their `itemID` values by system and node, sends the nonempty numeric map through
`ConnectToRemoteService`, then deletes the prior orbital settings. The caller is part of internal ownership cleanup.
EVE.js **261130.2** `planetOrbitalState.js` (`b0f5cf45947a`) identifies InterBus as the fallback after corporation
closure, and `planetOrbitalRegistryBrokerService.js` (`9f587fc20393`) leaves the entry point unimplemented. CCP's public
customs office guide describes the eventual removal after a corporation disbands. Eden uses the internal wire shape
for explicit recovery of legacy resident offices. [CCP Customs Offices](https://support.eveonline.com/hc/en-us/articles/203269921-Customs-Offices) ·
[EVE University POCO](https://wiki.eveuniversity.org/POCO)

**Automated validation.** The exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Planetary.OrbitalReversionTests.ProgrammerRestoresOnlyStrandedOfficesWithPrivateCargoAndInterBusTariffsAcrossCheckpoint`
passed one case on `a0e2b7b4` with the orbital changes applied (15.40-second build and 18.15-second test invocation).
It exercised authorization, native map decoding, atomic rejection, the warmed orbital scene, private cargo, an
InterBus tax debit, replay, and checkpoint reopen.
The affected `OrbitalReversionTests`, `PlayerCustomsOfficeTests`, `PlanetaryOfficeCombatTests`,
`PlanetaryProtocolTests`, and `CorporationClosureTests` filter passed **46 cases** (1.36-second build and
35.80-second test invocation). Catalog policy, scoped CSharpier, line-width, and Git diff checks passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** On a restored world with a stranded online office, verify the overview owner and the
customs quote after a Programmer reverts it.

## QA planetary simulation verification

The bound `planetMgr.GMGetSynchedServerState(characterID)` call advances the selected pilot's colony on that planet
through the resident planetary simulation. It returns a tuple containing the elapsed 100 ns ticks for the
synchronization and the standard colony `KeyVal`. The call requires the account's QA role and the selected
character's ID. A bound planet without a colony returns a request failure.

Build 3662168 `eve/client/script/environment/planet/clientPlanet.pyj`
(SHA-256 `9ef4ad5d728aa85daa6d5745ab876adcac005fceaeaffcdd0dbd26d54aa6958d`) calls the bound handler with
`session.charid` at offsets 19–28. The verifier unpacks two values at offset 31, uses `currentSimTime` to advance
its local simulation, and compares the returned `pins`. EVE.js 261108.1 `planetMgrService.js` (SHA-256 prefix
`726ee5e88e5b`) likewise returns elapsed ticks and serialized colony data.
[EVE University colony management](https://wiki.eveuniversity.org/Colony_management)

## Staff planetary administration

`planetMgr.GMAddCommodity(pinID, typeID, quantity)` adds real commodities to a pin in the selected pilot's bound colony.
The current simulation settles before the addition. Storage volume and factory input limits apply to the entire
quantity. A successful addition can start a factory cycle using the same logic as other colony inputs.

`planetMgr.GMForceInstallProgram(pinID, typeID, cycleTime, lifetimeHours, qtyPerCycle, headRadius)` installs a custom
extractor program on an owned ECU. Eden uses the requested cycle in 100 ns ticks and lifetime in hours. The designer
uses cycles of at least ten seconds, a lifetime of up to fourteen days, and the native one-radian preview radius.
The simulation checks routing bandwidth and removes routes for the previous resource when the type changes. The
program uses the ordinary production and depletion models. Depletion caps its modeled footprint at the widest
ordinary extractor head. Both mutations commit to the resident colony before notifying the client to refresh it.

`planetMgr.GMGetLocalDistributionReport(planetID, (theta, phi))` reads the local harmonic resource field at full
resolution. The outer dictionary contains five maps keyed by resource type ID. The base is the stable density before
the security multiplier. Quality is that multiplier. Depletion is the change from active and recovering extraction.
Raw is the current density before clamping, and final is the value used by the ordinary extraction calculation.
The server requires the low game master account role for all three commands.

Pinned build **3662168** `clientPlanet.pyj` (`9ef4ad5d728a`) supplies the call arguments and designer defaults.
`planetUISvc.pyj` (`d3c2e8a2a602`) reads the five distribution maps. `planetNavigation.pyj` (`d07c7fc63290`),
`planetUIPins.pyj` (`932343dfcaf0`), and `ProcessorContainer.pyj` (`84fb7eed4036`) gate the menu items on `ROLE_GML`.
Local EVE.js **261130.2** `planetMgrService.js` and `planetRuntimeStore.js` provide comparison for pin additions
and point sampling. [EVE University planetary buildings](https://wiki.eveuniversity.org/Planetary_Buildings)

**Automated validation.** Both staff cases passed. `NativeGmCommodityAdditionUsesOnlyOwnedPinCapacityAndPersists`
checks account roles, pin and colony ownership, capacity, the client refresh, and saved contents.
`NativeGmDepositDesignRunsAndReportsTheResidentDistribution` exercises custom extractor deadlines, production,
the client reply dictionaries, depletion against the same-time resource field, and checkpoint reopening. The
filter `PlanetaryAdministrationTests|PlanetaryResourceTests|PlanetaryRulesTests` passed **26 cases** in 26.18 seconds
after a 50.44-second build with zero warnings or errors. The route classifier passed all 21 cases and recognizes
the three methods as ordinary handler candidates.

### Staff depletion forecast

The bound `planetMgr.GMRunDepletionSim(typeID, info)` powers the Depletion Manager in the planet view. A low game
master can select a resource on that planet and submit one to ten points for a one- to twenty-eight-day forecast.
Eden reads the resident extraction history at one world timestamp, then evaluates the existing extraction cycles,
harmonic footprint and recovery model. It repeats each hypothetical program at its entered duration and scales
its pressure relative to the ordinary base yield at that point. The report compares each point's projected raw
density with the baseline at the same future timestamp. Raw values retain changes outside the survey and production
range. The forecast leaves colony and resource records unchanged.

Build **3662168** `depletionPinManager.pyj` (`01fceb353f49`) sends `totalDuration` in 100 ns ticks and uses a fourteen-day
default. `myPinManager.pyj` (`7f2443a78fb5`) assembles the `utillib.KeyVal` with a list of KeyVal points. `longitude` and
`latitude` contain theta and phi, `amount` is a base extraction quantity, `duration` is in minutes, and `headRadius`
sets the footprint. `planetUIPins.pyj` (`932343dfcaf0`) defaults a point to 500 units, 1,440 minutes and radius 0.05.
`planetCommon.pyj` (`06d367dabb75`) supplies the cycle-length formula for a program duration.
`clientPlanet.pyj` (`9ef4ad5d728a`) discards the remote return, so Eden acknowledges with Python `None` and displays the
report through `gameui.pyj` (`40274aaed925`) `OnRemoteMessage` with `CustomInfo` and the requesting pilot's report text.
EVE.js **261130.2** `planetMgrService.js` (`726ee5e88e5b`) provides point sampling. The forecast uses Eden's existing
resource model. [EVE University planetary industry](https://wiki.eveuniversity.org/Planetary_Industry)

**Automated validation.** The exact
`Eden.Protocol.Tests.Planetary.PlanetaryAdministrationTests.NativeGmDepletionManagerDisplaysAReadOnlyForecastOfTheResidentResourceField`
passed in 31.24 seconds after a 28.32-second build with zero warnings or errors. It covers native argument and notification
encoding, staff and binding requirements, invalid inputs, a forecast using the recorded extraction history, zero hypothetical
extraction and unchanged checkpoint records. The follow-up filter selected `PlanetaryAdministrationTests`,
`PlanetaryResourceTests`, `PlanetaryRulesTests`, `PlanetarySkillExtractionTests`, and `PlanetaryProtocolTests`. All 66 cases
passed in 36.68 seconds after a 5.84-second build. The route classifier recognizes `GMRunDepletionSim` and all 21 classifier
cases passed with xdis 6.3.0.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** As a low game master, select a resource, add a depletion point, open the Depletion Manager by
clicking the point, and submit its defaults. The server message should show the fourteen-day baseline and forecast.

### Staff legacy command center conversion

The bound `planetMgr.GMConvertCommandCenter(pinID)` repairs an already deployed retired command center in the selected
low game master's own restored colony. It changes the existing pin to the published center for that planet and carries
over the retired model's CPU and power level. Pin identity, stored commodities, links, routes, production schedules and
wallet balances are preserved. The resident owner validates the complete colony before persistence. The first conversion
returns Python `None` and sends `OnMajorPlanetStateUpdate` to refresh the current view. A repeat on the converted pin
returns `None` without sending another update. Retired models remain unavailable for new placement.

In build **3662168**, archive members `planetUIPins.pyj` (`d94135c133dd`) and `clientPlanet.pyj` (`39ee1991a78c`)
expose the GML menu outside edit mode and send only the bound pin ID. `planetSvc.pyj` (`c69233df64f7`) reloads the
planet and pin data on the state update. The pinned catalog has 40 unpublished command centers across eight planet
types. Each records `metaLevelOld` (633), the matching Command Center Upgrades requirement, `planetRestriction` (1632),
`cpuOutput` (48) and `powerOutput` (11). All pairs match the modern upgrade table. EVE.js **261130.2**
`planetMgrService.js` (`726ee5e88e5b`) provides a comparison for current center placement. CCP introduced the upgradable
model in Incursion 1.1.0.
[CCP Incursion planetary changes](https://www.eveonline.com/news/view/planetary-interaction-changes-brought-with-incursion-1.1.0-1) ·
[EVE University planetary buildings](https://wiki.eveuniversity.org/Planetary_Buildings)

**Automated validation.** `NativeGmConvertsAnOwnedLegacyCommandCenterWithoutReplacingTheColony` passed in 33.82 seconds
after a 29.10-second build. The `PlanetaryAdministrationTests`, `PlanetaryIndustryTests`, `PlanetaryProtocolTests`,
`PlanetaryRulesTests` and `PlanetarySkillExtractionTests` filter passed 80 cases in 62.07 seconds after an 8.15-second
build. Both builds completed with zero warnings and errors. The exact case covers the native read and role, invalid
arguments, a wrong planet variant and cross-pilot requests, ordinary placement refusal, a single update on repeat,
unchanged resources and wallet, and checkpoint reopening. All 21 route classifier cases passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open an owned restored colony with a retired command center as a low game master.
Use Convert Command Center and verify the same links and contents appear at the matching upgrade level.

## Customs access, tax quotes and transit routes

An undocked, uncloaked pilot in the customs office's solar system can open their compartment and transfer commodities
between it and the launchpad from elsewhere in the system. Moving goods between the office and the ship adds a 2,500 m
proximity requirement. Planetary launch containers retain their nearby access requirement.
[EVE University planetary buildings](https://wiki.eveuniversity.org/Planetary_buildings)

The native `ImportExportWithPlanet` request now rejects an outdated tax quote with `TaxChanged` before it alters inventory,
wallet or colony state. The active tax policy still sets the actual charge. Existing unquoted requests use that same policy.
Changing a processor schematic removes its prior input and output routes while preserving unrelated routes that use the
processor as a waypoint. Those routes continue to transport goods through the existing links.

Build 3662168's pinned `PlanetaryImportExportUI.ConfirmCommodityTransfer` sends the quoted rate as its fourth argument,
as described in the [native transfer record](#one-way-customs-transfer-dictionaries--november-16-2026). EVE.js 261108.1
separates office presence from ship-to-office transfer range in `invBrokerService.js` (`8cec4112de1b`), checks the supplied
rate in `planetaryImportExport.js` (`b267d900cdb1`), and installs schematics independently of transit routes in
`planetRuntimeStore.js` (`cb74256d55a9`).

The resident regressions cover native office binding and launchpad settlement at a distance, cargo range, stale-quote
rejection and retry, and continued production through preserved routes across a checkpoint.


## Customs quantity parsing and staged transfer refresh — November 16, 2026

The maintainer's Ipref VII screenshot shows 244,000 Biomass queued on the office side with
**Expected a planetary integer**. The maintainer separately reports goods returning from the left pane after
clicking Transfer without an error. These are treated as separate request-parsing and native refresh failures.

`PlanetaryRequestWire.Cargo` now converts finite, exactly integral Python float quantities to bounded Int32 units.
It accepts `244000.0` just as it accepts `244000`; it never rounds fractional quantities. NaN, infinities, fractional
values, strings, booleans and overflows remain rejected before mutation. IDs retain strict integer parsing.
The shared quantity adapter also covers command launches and expedited transfers. Resident authority, capacity,
commodity ownership, availability, taxes and checkpoint persistence continue through the existing operations.

Build 3662168 `PlanetaryImportExportUI.OnRefreshPins` calls `ResetContents`, which clears both `importContents`
and `exportContents`. A local production refresh can therefore discard the player's queued transfer. The signed
`customs_transfer_client.py` adapter suppresses that local callback while either map contains a selection or a
confirmation is in flight. It leaves authoritative planet-change and inventory callbacks active. Its confirmation
guard also prevents a second click from submitting the same batch while the first RPC yields. The guard releases
in `finally`, including after rejection, and repeated installation unwraps the original methods.

Customs completion now queues `OnMajorPlanetStateUpdate(planetID, false)` before inventory changes. This starts
the authoritative colony reload before inventory callbacks rebuild the panes using the cached launchpad.
The false flag correctly describes unchanged command-center membership. This adapter is included in signed
logins for both default and modified worlds; the existing policy adapter still keeps default colony tuning lazy.
Updating the server and fully reconnecting the client is required to install the new signed callback wrappers.

### Reference evidence

[UniWiki colony management](https://wiki.eveuniversity.org/Colony_management) describes staging exports from the
right launchpad pane into the left customs pane, then confirming Transfer. Inert inspection of original pinned
build-3662168 `eve/client/script/ui/shared/planet/importExportUI.pyj` (decompressed SHA-256
`cdad9058b4f4bbf873ce26e9a9383115d6360fa11bf6d7b5172159d11cb9eb26`) confirms unchanged dictionary quantity
values in `ConfirmCommodityTransfer`, the map-clearing `ResetContents`, and its `OnRefreshPins`, `OnItemChange`
and `OnPlanetPinsChanged` callers. `planetSvc.pyj` SHA-256
`fc0c6624a87083ab816231662f5135277204cf57b9821f0f96297fb5d6b89550` confirms that major-state notification
reloads the planet through `Init` before scattering `OnPlanetPinsChanged`. The float request reproduces the
reported parser error automatically; the screenshot alone does not identify which client calculation produced it.

The local reference engine's `planetaryImportExport.js` snapshot SHA-256 is
`b267d900cdb14b90fb4e8d677820079c013dd67e782559c7b49597765c44ff97`; its settlement helper snapshot
`ef4520de3ce4e1a135ccf204a24eca51662fcb785385c8697dc2e35327ee8abb` sends major planet updates before item
changes. The reference checkout has no Git metadata, so these file hashes identify the inspected revision.
No reference implementation was copied; no Carbon-owned codec, transport or simulation code changed.

### Automated validation

The initial exact filter through `tools/Test-Feature.ps1 -Filter` was
`FullyQualifiedName=Eden.Protocol.Tests.Planetary.PlanetaryProtocolTests.CustomsWireTransfersAcceptEmptyOppositeMapsAndPreserveGoodsTaxesAndRejections`.
The integer case passed and the new float case failed with the screenshot's exact error (build **12.62 s**,
tests **10.28 s**). Both cases then passed after the quantity correction. An initial adapter run caught a missing
embedded-resource registration; after registration its exact test
`FullyQualifiedName=Eden.Protocol.Tests.Planetary.PlanetaryClientTests.CustomsRefreshPreservesPendingTransfersAndPreventsReentrantConfirmation`
passed (build **2.18 s**, tests **2.25 s**).

The resident protocol regression marshals real request maps, imports goods, exports twice into the same stack,
checks immediate refreshed contents and authoritative taxes, verifies notification order and unchanged-state
rejection, then reopens the checkpoint to verify colony, orbital cargo and wallet. The headless signed-adapter
regression exercises repeated local refreshes, import/export/mixed selections, a callback during confirmation,
a second confirmation while pending, authoritative completion, rejection/retry and repeated installation.

Final validation passed **197 focused tests**, none failed/skipped, in **40.13 s** (feature build **1.12 s**):
`FullyQualifiedName~Eden.Protocol.Tests.Planetary|FullyQualifiedName~Eden.Protocol.Tests.Serialization.BlueMarshalTests|FullyQualifiedName~Eden.Protocol.Tests.Loot.WreckTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotLoginTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.ConcordOverviewTests`.
`EDEN_TEST_CLIENT_ROOT=E:/EdenDev/3662168` enabled the existing inert Python 2.7 full signed-login check with a
customs-window stub, in addition to the Python 3 callback harness. Tool/solution restore and solution build passed
with zero warnings/errors (solution build **4.86 s**). Both Python policy suites passed **8 + 9** checks
(**1.152 + 0.013 s**). Formatting verification, `git diff --check` and PI documentation links passed. The full .NET suite was
not requested or run.

### Live acceptance

Not performed; agent client testing is disabled. The reported silent snap-back is addressed at the observed native
reset path and notification ordering; final rendering and interactive behavior remain unverified.

### Optional maintainer checks

After deployment, fully restart/reconnect the client. Queue Biomass for export, let a production refresh pass,
then confirm Transfer and reopen the office to check both sides. Try a partial import and one repeated export.

## Customs storage and tax configuration — November 16, 2026

The existing `StorageCapacityMultiplier` now covers each pilot's private customs-office hold as well as
planetary storage. The base office capacity remains 35,000 m³; 100× supplies 3,500,000 m³. Authoritative ship
deposits and launchpad exports share the same admission rule. Rejected transfers roll back goods and taxes;
lowering capacity preserves overfilled holds and permits withdrawals. The orbital inventory's `GetCapacity`
reply exposes the scaled value and that pilot's used volume.

`PlanetaryPolicy.CustomsTaxPercent` defaults to 17 and accepts 0–100, including fractional percentages.
Administration exposes it under Planetary industry, with normal pending/restart activation, revision comparison
and JSON import/export. Both `GetTaxRate` and settlement use the active policy; imports cost half the export
rate. Command-center launch fees remain 15%. Missing legacy fields retain 17%.

Gameplay reference: [UniWiki colony management](https://wiki.eveuniversity.org/Colony_management) describes the
ordinary 35,000 m³ customs hold and import/export logistics. The larger hold and configurable Interbus rate are
Eden world settings. The pinned build 3662168 `invCacheContainer.GetCapacity` computes office capacity locally
and `PlanetaryImportExportUI.GetCustomsCapacityTotal` reads that result. The signed adapter wraps only customs
office type 2233, retains native used volume, returns a fresh capacity record, and restores the original method
at 1×. It never changes shared catalog values or non-customs inventory capacities. This is required in addition
to server admission and `GetCapacity` replies.

Automated coverage exercises 0.1×, 1× and 100× admission, overflow rejection without goods/wallet changes,
checkpoint reopening, withdrawals after lowering capacity, pending activation, zero/fractional/default/maximum
tax settlement, form and legacy import behavior, and repeated signed-adapter installation/default restoration.
Native rendering and in-game transfers remain maintainer acceptance.

Automated validation: pinned tool/solution restore passed; solution build passed with zero warnings/errors
(11.94 s). Filter `FullyQualifiedName~Eden.Protocol.Tests.Planetary` combined with
`FullyQualifiedName~Eden.Protocol.Tests.Administration.WorldSettingsPageTests` and
`FullyQualifiedName~Eden.Protocol.Tests.Administration.WorldConfigurationTests` passed 121 tests (54.14 s).
The subsequently added exact method filter
`FullyQualifiedName~WorldSettingsPageTests.CustomsTaxControlAcceptsZeroAndFractionalPercentagesAndReportsRevisionChanges`
passed one test (3.28 s). Both Python policy suites passed (8 + 9 cases), and the pinned interpreter's inert
inventory/customs/factory function checks passed. Formatting verification passed. The full .NET suite was not run.
Live acceptance: Not performed; agent client testing is disabled. Optional maintainer check: update/reconnect,
confirm the office capacity at the active storage multiplier, and choose a customs percentage under PI settings
for restart activation. No live configuration value was changed and no server restart was performed for this milestone.

| Pinned module | Decompressed SHA-256 |
| --- | --- |
| `eve/client/script/environment/invCache.pyj` | `0a8e0dc64921c75f095a0b61eea9319eee24fa61b2024256b3247a3bc147cda8` |
| `eve/client/script/ui/shared/planet/importExportUI.pyj` | `cdad9058b4f4bbf873ce26e9a9383115d6360fa11bf6d7b5172159d11cb9eb26` |

## Storage capacity and factory speed — November 16, 2026

Planetary industry settings now include independent **Storage capacity** and **Factory speed** multipliers,
both validated at **0.1–100×** and defaulting to **1×** in new worlds and older configuration documents.
Administration form round-trips, comparisons, imports and restart activation use the existing world configuration
path. No database migration, catalog rewrite or alternative persistence path was added.

Capacity scales command centers, storage facilities and launchpads at production delivery, customs import and
expedited-transfer admission. Factory ingredient buffers retain one batch; customs offices now scale as recorded above.
Reducing capacity preserves existing goods; additional delivery is refused while the building is over capacity.
At 10×, a launchpad holds **100,000 m³**. At 100× it holds **1,000,000 m³**.

Factory speed divides nominal recipe duration and rounds up to a whole server tick, with a one-second minimum.
All 68 recipes share that rule. At 10×, basic cycles take **3 minutes**, while advanced/high-tech cycles take
**6 minutes**. Ingredients and product quantities per batch retain their existing meanings; output still has its
separate multiplier. Extractor periods/expiry and expedited-transfer cooldowns stay unchanged.

Advancement retimes a running factory cycle from its saved start using active policy. If that deadline is already
due, completion is clamped to the last committed simulation time; completed history is never replayed. Subsequent
cycles and offline catch-up use the active speed. Slowing factories can extend a running cycle. Inputs are consumed
once, and repeated reads at the same timestamp preserve the same goods and deadlines.

The signed client prelude now appends capacity and speed to its existing policy tuple. The idempotent adapter scales
`StoragePin.GetCapacity` and each processor's own `cycleTime` after native `SetSchematic`, without changing shared
recipes. These values feed native storage/transfer admission, customs-window launchpad capacity, cycle gauges and
volume-per-hour calculations. Reconnecting to 1× restores normal capacity and timing; untuned initial logins stay lazy.

### Links and material supply

Storage increases need no link changes. Factory input/output bandwidth reservations use the effective cycle duration,
so faster factories can require higher link upgrades. Existing route quantities and link levels are preserved.
For example, the bandwidth regression admits a 100× Water-output route at normal speed, rejects it on the same link
at 2× speed, then admits it after a link upgrade. The user must upgrade insufficient links before submitting edits.
Extractor output routes also need sufficient raw quantities to sustain faster basic processors; factory speed does
not increase their saved route amounts or accelerate the extractor itself.

### Reference evidence

[UniWiki planetary buildings](https://wiki.eveuniversity.org/Planetary_buildings) and
[colony setup](https://wiki.eveuniversity.org/Setting_up_a_planetary_colony) were checked for normal storage,
one-cycle processor buffers and routing constraints. These multipliers are Eden operator policy. The local EveJs
`planet/planetRuntimeStore.js` snapshot, SHA-256
`cb74256d55a9add0fa5fedd022362118a1fe0d67b27caaff302f30a7a8ce45da`, was consulted for recipe-cycle and routed-output
boundaries; no implementation was copied. No Carbon-owned behavior changed.

Inert inspection used original client build 3662168 at archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`:

| Module | Decompressed SHA-256 |
| --- | --- |
| `eve/common/script/planet/entities/storagePin.pyj` | `264888ddbdac3834c817f0ab2fd38edd7f40a30fd22f03639094cdf1c945d7e9` |
| `eve/common/script/planet/entities/processPin.pyj` | `28ecf66858b621a831a8c40ec3e4014ef731efa232a5f6c8836d183f209922a1` |
| `eve/common/script/planet/entities/basePin.pyj` | `00c1a9ed66cc83162db177cd0b930f7d525de05f605384f7889127ab97a00e0d` |
| `eve/client/script/ui/shared/planet/importExportUI.pyj` | `cdad9058b4f4bbf873ce26e9a9383115d6360fa11bf6d7b5172159d11cb9eb26` |

Actual native `GetCapacity`, `GetSpaceportCapacityTotal`, `GetCycleTime`, `GetOutputVolumePerHour`, commodity-volume,
bandwidth and processor-panel update functions passed under the pinned Python 2.7 runtime with inert data/UI stubs.
An initial native harness comparison was too strict about floating-point volume grouping; it was corrected to a
relative tolerance below displayed precision. No native module body, renderer or game session was started.

### Automated validation

The first exact filter through `tools/Test-Feature.ps1 -Filter` was
`FullyQualifiedName=Eden.Protocol.Tests.Planetary.PlanetaryConfigurationTests.FactorySpeedChangesAllRecipeDeadlinesWithoutChangingIngredientsOrOutput`.
It demonstrated unchanged deadlines before implementation: three non-1× cases failed and the 1× case passed.
The completed focused feature checks passed **24 tests** in **18.36 seconds**. An intermediate fixture build omitted
the qualification on `PlanetaryIndustryTests.Industry`; correcting that import ambiguity preceded the passing runs.

Final affected validation passed **142 tests**, with **one optional browser check skipped**, in **32.87 seconds**.
The filter joined these class selections with `|`:

```text
FullyQualifiedName~Eden.Protocol.Tests.Planetary
FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldConfigurationTests
FullyQualifiedName~Eden.Protocol.Tests.Administration.WorldSettingsPageTests
FullyQualifiedName~Eden.Protocol.Tests.Administration.AdministrationTests
FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotLoginTests
FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.ConcordOverviewTests
```

Coverage includes all recipes at four speeds, exact storage limits for all storage kinds, unchanged processor buffers,
shrinking capacity without loss, speed restoration, already-due cycles, same-tick repetition, one-second minimum,
bandwidth upgrades, customs import of 60,000 P1 units, expanded-capacity expedited transfers, checkpoint reopening,
legacy imports, invalid ranges and native signed-adapter repetition/default restoration. Tool/solution restore and
solution build passed with zero warnings/errors (**1.65 seconds**). Python policy suites passed **8 + 9** tests
(**0.998 + 0.015 seconds**); formatting verification, documentation links and `git diff --check` passed.
The full .NET suite was not requested or run.

### Live acceptance

Not performed; agent client testing is disabled. The user retains control of the server update/rebuild and restart.
Neither live configuration values nor the active save were changed by this feature.

### Optional maintainer checks

After updating, save the desired capacity/speed values for restart, restart and reconnect. Check launchpad capacity
in both its pin window and customs window; compare one basic factory's timer/volume; upgrade links or raw feed routes
where the faster production requires them. See [operator examples and limits](../world-configuration.md#planetary-industry).

## Processor output-per-cycle display — November 16, 2026

A maintainer screenshot showed Biomass **20 units** per cycle alongside **760 m³/hour** under a 100× factory
policy. Native `ProcessorContainer._UpdateInfoCont` reads the unit count from the shared, unmodified schematic,
but calculates volume through the processor pin's scaled products. Authoritative factory completion already uses
the active multiplier. A read-only snapshot of Mythic's Oceanic launchpad contained **32,000 Biomass** during this
investigation. No gameplay quantities, settings or saved-world state were edited.

The signed planetary adapter now lets the original panel update finish, then sets its localized unit count from
that pin's `GetProducts()` when a schematic is assigned. This covers P1, P2, P3 and P4 processors, preserving the
native status, cycle gauge, inputs and volume display. The original function and return value are retained;
reinstallation does not stack wrappers, and 1× factory policy restores the native method. Untuned initial logins
still avoid importing planetary UI modules. Shared catalog recipe rows remain unchanged.

At 100×, the Biomass panel should show **2,000 units per 30-minute cycle**; `2,000 * 0.19 m³ * 2 = 760 m³/hour`.
Ordinary P2/P3/P4 batch counts under that policy are **500 / 300 / 100**.

### Reference evidence

[UniWiki planetary commodities](https://wiki.eveuniversity.org/Planetary_Commodities) describes nominal P1 batches
of 20 units, 0.19 m³ per unit, every 30 minutes. The multiplier is Eden policy. Inert inspection of the unchanged
original build-3662168 archive, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, confirmed the two different display sources.
Decompressed `eve/client/script/ui/shared/planet/pinContainers/ProcessorContainer.pyj` SHA-256 is
`84fb7eed403640f3c9ff5f90625f47ed2565dae916389f7d1e83e21a4c082c60`.
No Carbon-owned codec, transport or Destiny behavior changed.

### Automated validation

The exact initial filter through `tools/Test-Feature.ps1 -Filter` was
`FullyQualifiedName=Eden.Protocol.Tests.Planetary.PlanetaryClientTests.SignedAdapterScalesFittingAndProductsWithoutCompoundingAndRestoresDefaults`.
The added panel assertions reproduced the nominal-count failure, then passed after the correction (build
**2.76 seconds**, tests **2.96 seconds**). They cover all four tiers at 0.1×, 1×, 2.5× and 100×, repeated installation,
repeated panel updates, absent schematics, untouched volume/input/cycle data and restoration of default behavior.
The actual pinned `_UpdateInfoCont` bytecode also passed the same policy checks under the pinned Python 2.7 runtime
with inert caption, gauge, recipe and clock stubs. No native module body, renderer or game session was started.

Final validation passed **82 focused tests**, none failed/skipped, in **29.06 seconds**, using
`FullyQualifiedName~Eden.Protocol.Tests.Planetary|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotLoginTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.ConcordOverviewTests`.
This includes authoritative output checks for all 68 schematics. Tool/solution restore and solution build passed
with zero warnings/errors (solution build **1.06 seconds**). Both Python policy suites passed **8 + 9** checks
(**1.355 + 0.023 seconds**). Formatting verification, `git diff --check` and local documentation links passed.
The full .NET suite was not requested or run.

### Live acceptance

Not performed; agent client testing is disabled. The maintainer requested that the server remain running and owns
the later update/rebuild and restart. This change has not been deployed to the running process.

### Optional maintainer checks

After updating/rebuilding and restarting the server, reconnect and open the Biomass processor. Confirm the panel
shows 2,000 units per cycle with the existing 760 m³/hour volume under 100× factory policy.

## One-way customs transfer dictionaries — November 16, 2026

A maintainer screenshot showed 30,000 Biomass queued for export from Khanid Prime IV, with the server error
**Expected planetary cargo quantities** when pressing Transfer. Native build 3662168
`importExportUI.ConfirmCommodityTransfer` sends `(spaceportPinID, importData, exportData, taxRate)` to the bound
customs-office inventory. Imports map inventory item IDs to quantities; exports map commodity type IDs to quantities.
An export-only request contains an empty import dictionary, while an import-only request contains an empty export
dictionary. Those empty dictionaries carry no key type and the existing inert Blue decoder represents them as
empty string-keyed maps. The planetary adapter previously required integer-keyed dictionaries even when empty.

`PlanetaryRequestWire.Cargo` now accepts that specific empty map as an empty typed request list. Nonempty maps still
require integer keys and integer quantities, retaining the 128-entry and Int32 bounds. No Blue codec, gameplay,
authorization or tax calculation changed. The existing resident customs operation still rejects unavailable goods,
invalid quantities, inadequate funds, invalid ownership/location and requests with both sides empty. Parsing failure
occurs before entering that operation, so this failure does not move goods or charge tax.

The shared adapter also serves planetary launch and expedited-transfer quantities. Their existing Gameplay checks
continue to decide whether an empty commodity list is valid for the requested operation.

### Reference evidence

[UniWiki colony management](https://wiki.eveuniversity.org/Colony_management) confirms launchpad-to-customs-office
export and the reverse import action. Inert inspection of the original build-3662168 archive, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, confirmed the two dictionary comprehensions
and their distinct key meanings. Decompressed `eve/client/script/ui/shared/planet/importExportUI.pyj` SHA-256 is
`cdad9058b4f4bbf873ce26e9a9383115d6360fa11bf6d7b5172159d11cb9eb26`.
The local EveJs `inventory/invBroker/planetaryImportExport.js` independently treats either missing side as `{}`;
snapshot SHA-256 is `b267d900cdb14b90fb4e8d677820079c013dd67e782559c7b49597765c44ff97`.
No reference implementation was copied and no Carbon-owned behavior changed.

### Automated validation

The exact initial filter through `tools/Test-Feature.ps1 -Filter` was
`FullyQualifiedName=Eden.Protocol.Tests.Planetary.PlanetaryProtocolTests.CustomsWireTransfersAcceptEmptyOppositeMapsAndPreserveGoodsTaxesAndRejections`.
After correcting fixture imports and ballpark priming, it reproduced the screenshot's exact error. With the adapter
correction it passed in **9.75 seconds** (build **11.78 seconds**). It marshals and decodes actual request tuples,
performs import-only and export-only calls against a resident world, checks quantities, authoritative tax despite a
zero client quote, inventory/wallet/planet notifications, and reopens the checkpoint to verify goods and balances.
Over-export, unavailable imports, negative quantities, malformed keys and empty two-sided requests leave goods,
wallet and notifications unchanged. A separate adapter check covers non-map values, entry limits and integer bounds.

Final validation passed **165 focused tests**, none failed/skipped, in **49.33 seconds** with filter
`FullyQualifiedName~Eden.Protocol.Tests.Planetary|FullyQualifiedName~Eden.Protocol.Tests.Serialization.BlueMarshalTests|FullyQualifiedName~Eden.Protocol.Tests.Loot.WreckTests`.
Tool/solution restore and solution build passed with zero warnings/errors (solution build **8.57 seconds**).
Both Python policy suites passed **8 + 9** checks (**1.056 + 0.016 seconds**); formatting verification,
`git diff --check` and local documentation links passed. The full .NET suite was not requested or run.

### Live acceptance

Not performed; agent client testing is disabled. The screenshot records the failure before this correction.

### Optional maintainer checks

After deployment, reopen the customs-office window and retry a small export, move it into ship cargo, then import
the required input quantity at Kihtaled II. Check the displayed tax before confirming each transfer.

## Saved Omega license and generated colony repair — November 16, 2026

Mythic's generated Athanor supply colonies exposed two separate failures. The native planet view divided by zero
in `planetUILinks.LinkBase.__init__` when an extractor head occupied exactly the same coordinates as its control
unit. The operator repair moved only the 15 ECU anchor latitudes by 0.003 radians, through the resident world owner
and checkpoint. Resource-head positions, yields, installed programs, deadlines, routes, links, goods and wallet
balances were preserved. The repaired checkpoint was reopened and validated before installation, with a fresh
backup and an audit proving that only this pilot's five colony rows changed. This corrects the generated layout;
it does not establish native rendering acceptance or alter ordinary player placement rules.

The yellow **All Exporting Disabled / Upgrade** prompt had another cause. The saved account was already Omega,
but build 3662168 now checks `PublicUserLicenseRequestMessenger.get_user_license_request` through its public
license API, which Eden's gateway does not implement. Client diagnostics recorded HTTP 501 on that request.
The host-signed login adapter now handles only `UserLicenseType.OMEGA` by reading the existing authenticated
`subscriptionMgr.GetCloneGrade` operation. Saved grade 1 becomes a native permanent `UserLicense` with no expiry;
Alpha and unknown grades return no license. Other license types retain their original handlers. Installation is
idempotent and performs no RPC. No account entitlement, public gateway authorization, database schema or gameplay
permission changes were added. The public envelope's client-supplied identity is not treated as a credential.

The red **One or more facility requires attention** indicator is separate again. Native
`ColonyData.IsSomeProductUnrouted` compares routed quantities with the pin's complete output. All 15 generated
ECUs were active and produced base batches of 727,700–900,800 raw units at 100×, while deliberately routing only
1,500 units per 15-minute cycle to feed one basic processor. The unused output therefore triggers the native
warning on every colony. These routes are sufficient for the planned chain; the compatibility adapter does not
suppress that warning. Cross-planet P1 hauling and storage capacity still constrain production.

### Reference evidence

[UniWiki Planetary Industry](https://wiki.eveuniversity.org/Planetary_Industry) and
[colony setup](https://wiki.eveuniversity.org/Setting_up_a_planetary_colony) were checked for Omega restrictions,
routing and factory inputs. The local EveJs license lifecycle also keeps entitlement authority in saved account
state, with a different expiry policy; it was consulted without copying implementation. Its snapshot has no Git
metadata; `newEdenStore/licenseLifecycle.js` SHA-256 is
`533160b8868f35b91811afec1a46a945c4463382fc49c95947ec3ba44c4c5c8e`.
No Carbon-owned codec, transport or Destiny behavior changed.

Inert inspection used the original build-3662168 archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. Relevant decompressed module hashes:

| Module | SHA-256 |
| --- | --- |
| `eve/client/script/ui/shared/planet/planetUILinks.pyj` | `867a5a83333df3e4ea900073f9d9f5910c4231f9afa1337ac899a597c224f6bf` |
| `user_licenses/client/messenger/request_messenger.pyj` | `df08b00c4937d1e242b20febf374aa71866d2cb69d8a127e2a70408caf9737f7` |
| `user_licenses/client/user_license_svc.pyj` | `aa5d43068a34e74ebe21ad1d660b0c49777f5c7d9631f2856ccce0160b1935ec` |
| `omega/client/clone_grade_svc.pyj` | `e82fa0f2a7205cadeff3a6498c12887e8759ae2aa2e03c699e1fa44a6c249c2b` |

### Automated validation

The initial exact filter through `tools/Test-Feature.ps1 -Filter` was
`FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.CloneLicenseClientTests.NativeOmegaLicenseUsesAuthenticatedCloneGradeWithoutGrantingOtherLicenses`.
The isolated adapter checks permanent Omega, Alpha/unknown rejection, repeated installation and unchanged non-Omega
delegation. The pinned Python 2 fixture also executes the actual native license constructor, `has_license` and
`is_omega_without_grace_period` with inert services, exercising Alpha/Omega transitions without a game session.
Affected planetary, saved clone-grade, pilot-login, license-adapter and overview tests passed **86 checks**, no
failures/skips, in **33.75 seconds**; the strengthened native fixture then passed separately in **2.68 seconds**.
Tool/solution restore and solution build passed with zero warnings/errors. Both Python policy suites passed
**8 + 9** checks. The full .NET suite was not requested or run.
Final solution build, formatting verification, `git diff --check` and local documentation links passed.

### Live acceptance

Not performed; agent client testing is disabled. The repaired save restarted successfully and the launcher API
returned HTTP 200. Native rendering and the removal of the Upgrade prompt require maintainer acceptance.

### Optional maintainer checks

After deploying the adapter, fully reconnect Mythic and open a repaired colony to check the planet surface and
Omega export controls. Inspect an ECU's product routes to distinguish unused extraction output from a stopped
program. Haul the source planets' P1 products to the Kihtaled II factory as described in the operator receipt.

## Resource scan intensity and extraction previews — November 16, 2026

User screenshots showed effectively empty resource bars, a missing selected-resource heat map, and an extraction
preview totaling **37 units** with **100×** extraction settings. A further screenshot showed ordinary level-V
capacity of **25,415 CPU / 19,000 MW** with 100× fitting settings. These are reports of the preceding behavior,
not live acceptance of this correction.

`GetPlanetResourceInfo` previously returned the integer **1** for every available resource. The pinned
`ResourceController.CreateLayout` divides quality by `appConst.MAX_DISPLAY_QUALITY`, which is
`1.21 * 255 * 0.5 = 154.275`; every bar consequently represented about **0.65%** abundance. Replies now derive
quality from the existing deterministic field's surface mean, in the native half-byte-intensity scale. Its
constant spherical-harmonic term supplies this mean; the directional terms integrate to zero.

`GetResourceData` now converts normalized authoritative coefficients to **255×** float32 intensities at the wire
boundary. Native `GetResourceAndRender` first scales the harmonic by `1 / 1.21`, then `ChartResourceLayer` derives
texture alpha from the maximum sample divided by **255**. Sending normalized coefficients into that path made
the heat map nearly transparent. Resource geography and authoritative extraction rules retain their existing
meanings. This correction adds no saved-world data or SQL path.

The signed adapter now makes `ClientColony.CreateProgram` reuse the existing `GetProgramResultInfo` quote for
tuned worlds, matching the authoritative path already used by native installation. Edited heads, resource type,
head radius and temporary ECU IDs reach that quote unchanged. Quantity, cycle time and cycle count come from
the server; native overlap hints remain. Empty-head previews retain native behavior. Extraction-only tuning now
also activates the adapter, and reconnecting to ordinary policy restores the original method. Untuned first
logins remain lazy. Each preview calculation with heads adds one quote RPC; interactive latency is unverified.
Existing programs retain their saved yield; installing a new program uses the active extraction multiplier.

The [adapter import correction](#planetary-adapter-import-correction--november-16-2026) at `476621e7` separately
fixes initialization of native CPU/power and factory output. With the supplied **100×** policy, expected level-V
capacity is **2,541,500 CPU / 1,900,000 MW**; ordinary P1/P2/P3/P4 factory batches produce **2,000 / 500 / 300 / 100**
units. Factory ingredients/cycles, storage capacity and existing route quantities retain their ordinary meanings.

### Reference evidence

Consulted [UniWiki Planetary Industry](https://wiki.eveuniversity.org/Planetary_Industry) on November 16, 2026 for
abundance bars, scan selection and contrast controls. Eden's resource geography remains simulation policy.
The local EveJs `planetMgrService.js` and `planetRuntimeStore.js` were checked for resource qualities and float32
buffer serialization; their SHA-256 identities remain those in the historical reference table below. No reference
implementation was copied.

Inert inspection used the unchanged build-3662168 archive at SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`:

| Module | Decompressed SHA-256 |
| --- | --- |
| `eve/common/lib/appConst.pyj` | `91fcb869cb6c9ef98ff32d807b947ccb6348b154f1a127239f273806cd3ae60e` |
| `eve/client/script/ui/shared/planet/resourceController.pyj` | `726b3ca0e60f6719c150ae09e0fa6eab97dfa0d48000bbaaf7894bdff5254702` |
| `eve/client/script/ui/shared/planet/planetUISvc.pyj` | `d3c2e8a2a6029391727dcfa5ebfecf93e4cf177620e7c0846737fad925e81171` |
| `eve/common/script/planet/entities/commandPin.pyj` | `c4fc616d4bbc4e45949aa429856b4603ddd2c1b36c879d7bc517de7ec0817ccb` |

The actual native command-pin output functions and `ChartResourceLayer` were also executed under the pinned
Python 2.7 runtime with inert service/buffer stubs. No native module body, renderer, network connection or game
session was started. These checks establish configured fitting values and the bitmap-intensity correction,
not live rendering. Native `SurveyWindow.GetProgramParameters` and `BaseColony.CreateProgram` were inspected as
bytecode to verify the preview boundary and preserved four-value return shape.

### Automated validation

The initial exact filter through `tools/Test-Feature.ps1 -Filter` was
`FullyQualifiedName=Eden.Protocol.Tests.Planetary.PlanetaryProtocolTests.ResourceAbundanceUsesNativeQualityScaleAndMatchesTheSurveyedField`.
It reproduced the **0.65%** abundance failure for all eight planet types. Additional exact-method checks cover
the float32 intensity boundary, signed-adapter previews and equality between temporary quotes, saved ECU quotes
and newly installed 100× programs.

- Tool/solution restore and final solution build passed with zero warnings/errors (**1.68 seconds** combined).
- Final affected tests below passed **79 checks**, none failed/skipped (**34.00 seconds** wall time).
- Both Python policy suites passed: **8 catalog/setup + 9 formatting-policy checks**, **1.35 seconds** combined.
- Inert pinned Python 2.7 command-pin/bitmap checks passed, including repeated tuning and default restoration.
- Formatting verification passed (**30.87 seconds**), along with `git diff --check` and local documentation links.
- The full .NET suite was not run.

Final affected filter, joined with `|`:

```text
FullyQualifiedName~Eden.Protocol.Tests.Planetary
FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotLoginTests
FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.ConcordOverviewTests.SignedLoginExpressionIncludesPortraitsAndConcordColorWithAnEmptyChallengeResult
```

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Update/restart the server and reconnect; reopen planet mode and inspect abundance bars and the selected heat map.
- Confirm the level-V 100× command-center capacities above and a newly selected factory's scaled output route.
- Compare the preview and installed yield for a new extraction program; observe response time while moving a head.

## Planetary adapter import correction — November 16, 2026

The next client report still showed six empty colony slots. Read-only verification found the running server at
`b342d418`, with active configuration revision **51**, no pending revision, and `maximumPlanets: 100`.
The clients had authenticated after that server started, ruling out an older deployment or pending setting.

The adapter imported top-level `planetCommon`, which is absent from the pinned stock archive. Build **3662168**
instead provides `eve.common.script.util.planetCommon`; the native `CommandPin` imports this exact module.
The headless scaffolding had supplied a synthetic top-level module, concealing the import mismatch.
The adapter and its default-restoration lookup now use the real fully qualified module name.

Pinned `GPS.__Execute` catches signed-expression exceptions and returns their traceback in the login proof's output
buffer; Eden's existing proof parser reads only the response hash. This explains why an adapter import failure
could leave login successful and the native directory unchanged without appearing in the ordinary client exception
log. Adapter failures now also use the existing bounded local error logger with stage `planetary-tuning`, retaining
the configured maximum and original exception. A separate helper frame preserves the original exception under
Python 2.7 even if the diagnostic logger is unavailable.

### Automated validation

No regression tests or new cases/assertions were added. Existing adapter scaffolding was corrected to expose only
the real namespaced module; its existing lazy-login assertion now checks that same module name.

An isolated headless evaluation used the stock **3662168** `ColoniesPanel.ConstructEmptyEntries` code object under
the pinned Python 2.7 runtime, with inert UI/service stubs. The corrected adapter produced **100 slots**, each with
`slotsTotal = 100`; seven owned colonies left **93 placeholders**. Shared Interplanetary Consolidation stayed at
level V. Reinstalling the default policy restored **six placeholders**. These are native method results, not rendered
UI or deployment acceptance. No game session or client module body was executed.

Existing-check results:

- Initial exact method filter through `tools/Test-Feature.ps1 -Filter`:
  `FullyQualifiedName=Eden.Protocol.Tests.Planetary.PlanetaryClientTests.SignedAdapterScalesFittingAndProductsWithoutCompoundingAndRestoresDefaults`;
  **1 passed**, **18.30 seconds** build and **4.67 seconds** test-command wall time.
- Final tool/solution restore and build passed with zero warnings/errors (**5.76 seconds** combined).
- The [four-part existing affected filter](#planet-limit-directory-and-build-button-correction--november-16-2026)
  passed **5 checks**, none skipped (**9.62 seconds** wall time).
- Both Python policy suites passed: **8 catalog/setup + 9 formatting-policy checks**, **1.54 seconds** combined.
- Formatting verification passed (**31.34 seconds**), along with `git diff --check`.
- The full .NET suite was not run.

### Live acceptance

Not performed; agent client testing is disabled. The running server and saved active configuration were inspected
read-only. This correction was not deployed during that inspection. The user screenshots show the preceding failure;
rendering and deployment beyond six colonies remain unverified until the updated server is installed and reconnected.

### Optional maintainer checks

- Update/restart the server, reconnect, reopen the directory and verify 100 slots and placement beyond six colonies.
- If initialization fails, inspect `%LOCALAPPDATA%/Eden/ClientErrors/character-selection-<pid>.log` for `planetary-tuning`.

## Planet-limit directory and build-button correction — November 16, 2026

A client screenshot after the configurable-limit change showed the native Planetary Industry directory retaining
six **Unestablished Colony** entries. Inert inspection of the pinned build **3662168** identified two additional
client checks that the original Submit-only adapter did not cover:

- `ColoniesPanel.ConstructEmptyEntries` uses the module constant `MAX_NUM_COLONIES = 6` for placeholder rows and
  `skills.GetMyLevel(typeInterplanetaryConsolidation)` for their unlocked count.
- `PlanetEditModeContainer.GetBuildEntryDisabledHint` separately uses effective Interplanetary Consolidation to
  disable command-center construction before Submit, even when the server and Submit validator allow more colonies.

The signed adapter now supplies the active count to all three native functions through private function namespaces.
The directory's placeholder bound and unlocked count follow the explicit setting, including **100 total colonies**.
The build button uses the same count while preserving location, required-building-skill and command-center cargo
checks. Existing owned-colony rows remain unchanged. Repeated logins unwrap earlier adapters; reconnecting to a
skill-based world restores the original functions and six-slot directory behavior.

The reference source is the verified stock archive at SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
Decompressed module SHA-256 values:

| Module under `eve/client/script/ui/shared/planet/` | SHA-256 |
| --- | --- |
| `planetEditModeContainer.pyj` | `1649d89d432233d9be2f6bdc56c1040eb93bd813c2ae3833628e17f194c6f102` |
| `planetsWindow/coloniesPanel.pyj` | `307ada918ede2326c3da56bf32ef7b0e599675544c2d61837ea44fb9deb5f89f` |

The [UniWiki Planetary Industry reference](https://wiki.eveuniversity.org/Planetary_Industry) was consulted again;
its ordinary skill-based limit remains the default. EveJs's count validation remains reference evidence as described
below; this correction changes Eden's pinned native UI adapter, with no copied reference implementation.

### Automated validation

No regression tests were added, at the user's request. The existing signed-adapter test's import scaffolding was
updated for the additional native UI classes; its test cases and assertions remain unchanged. Native directory and
build-button behavior was investigated through inert bytecode inspection, without executing game modules.

Validation on the correction:

- Initial exact existing filter through `tools/Test-Feature.ps1 -Filter`:
  `FullyQualifiedName=Eden.Protocol.Tests.Planetary.PlanetaryClientTests.SignedAdapterScalesFittingAndProductsWithoutCompoundingAndRestoresDefaults`;
  **1 passed**, **4.50 seconds** test-command wall time, **74.44 seconds** initial build.
- Tool/solution restore and final solution build passed with zero warnings/errors (**7.06 seconds** combined).
- Existing affected checks below: **5 passed**, none skipped (**9.35 seconds** wall time).
- Python policy suites: **8 catalog/setup + 9 formatting-policy checks passed**, **2.47 seconds** combined.
- Formatting verification passed (**36.49 seconds**); `git diff --check` passed.
- The full .NET suite was not run.

Affected filter, joined with `|`:

```text
FullyQualifiedName~Eden.Protocol.Tests.Planetary.PlanetaryClientTests
FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotLoginTests
FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.ConcordOverviewTests.SignedLoginExpressionIncludesPortraitsAndConcordColorWithAnEmptyChallengeResult
FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.CorporationClientDiagnosticsTests
```

### Live acceptance

Not performed; agent client testing is disabled. The supplied screenshot is user evidence of the previous behavior,
not verification of the correction. Native rendering, input and placement beyond six colonies remain unverified.

### Optional maintainer checks

- With the setting at 100, restart/reconnect, reopen the directory and verify more than six available colony slots
  and command-center deployment beyond the sixth colony.

## Configurable planet limit — November 16, 2026

**Settings → Planetary industry → Maximum planets (0 = skill-based)** saves
`settings.planetaryIndustry.maximumPlanets`. The default **0** retains one planet plus Interplanetary Consolidation
level. An explicit **1–100** replaces that count with a total per pilot. Missing fields in older exports default to 0;
negative values and values over 100 fail form and imported-policy validation. Changes activate on server restart,
with the signed login adapter supplying the active limit on reconnect.

Admission counts authoritative resident colonies under the existing world owner, before consuming command-center
cargo, charging the wallet or allocating pin identities. Abandoning a colony frees a slot. Lowering the setting or
restoring skill-based limits preserves existing colonies, including production and edits. Omega status, planet
eligibility, cargo, wallet and building/upgrade requirements remain enforced. Checkpoints retain colonies and active
configuration. An explicit count removes the Interplanetary Consolidation extraction floor; Command Center Upgrades
protection remains. Returning to skill-based mode caps the consolidation floor at its real maximum of level V even
when more than six grandfathered colonies exist.

### Reference evidence

Consulted [UniWiki Planetary Industry](https://wiki.eveuniversity.org/Planetary_Industry) and
[Planet Management skills](https://wiki.eveuniversity.org/Skills:Planet_Management) on November 16, 2026:
ordinary gameplay permits one initial planet plus one per Interplanetary Consolidation level, up to six.
The optional count override and 100-planet configuration bound are Eden policies.
The local EveJs reference `planetRuntimeStore.js`, identified by the SHA-256 in the historical record below, also
checks one plus this skill's level; it is reference evidence only, with no implementation copied.

Inert inspection of build **3662168** confirmed that
`eve/client/script/environment/planet/clientColony.pyj` / `ClientColony.PostValidateCreatePin` checks `GetMyPlanets`
and effective Interplanetary Consolidation before Submit. Its decompressed bytecode SHA-256 is
`80198cc84f980a7ee1b866f99515650cc5f793677e3d66a5cd8b21b83e9b7758`.
The initial signed adapter gave only that native function a private skills-service view with the configured
count; the directory/build-button correction above extends this coverage. It preserves native wallet and
required-building-skill validation, leaves shared skill data untouched,
unwraps previous tuning on reconnect, and restores the original function for default worlds. Default first logins
still leave planetary modules unloaded. No separate client package or transport/Blue change is required.

### Automated validation

Focused tests cover typed count rules, form/import validation, old-export defaults, pending activation, resident
admission/rejection, unchanged rejected cargo/wallet/identities, abandonment, lower-limit edits, reopened checkpoints,
skill-extraction floors, and signed-adapter repeated tuning/reset with preserved wallet and building requirements.
An additional headless check ran the actual pinned native validation code object under the client Python 2.7 runtime
against inert service stubs for limits 1, 8, 100 and skill-based defaults, including wallet/skill rejection and resets.
No client module body, rendering, network connection or game session was started by that check.

The initial exact filter was
`FullyQualifiedName=Eden.Protocol.Tests.Planetary.PlanetaryConfigurationTests.ResidentPlanetLimitEnforcesAdmissionWithoutChangingRejectedState`
through `tools/Test-Feature.ps1 -Filter`: **4 passed**. The exact signed-adapter and resident-extraction methods
then passed **4 tests**. Final validation incorporated main's NPC-supply update at `e043aa92`:

- Tool/solution restore and solution build passed, with zero warnings/errors; build **12.50 seconds**.
- The final affected filter below passed **166 tests**, none skipped, in **83.20 seconds** wall time.
- Both Python policy suites passed (**8 catalog/setup + 9 formatting-policy tests**, **1.75 seconds** combined).
- Formatting verification passed (**64.03 seconds**), as did `git diff --check` and added local documentation links.
  The full .NET suite was not run.

Final test filter, joined with `|`:

```text
FullyQualifiedName~Eden.Protocol.Tests.Planetary
FullyQualifiedName~Eden.Protocol.Tests.Administration.WorldSettingsPageTests
FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldConfigurationTests
FullyQualifiedName~Eden.Protocol.Tests.Persistence.SkillExtraction
FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.SkillExtractionServiceTests
FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotLoginTests
FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.ConcordOverviewTests.SignedLoginExpressionIncludesPortraitsAndConcordColorWithAnEmptyChallengeResult
FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.CorporationClientDiagnosticsTests
```

### Live acceptance

Not performed; agent client testing is disabled. Native rendering, input and gameplay feel remain unverified.

### Optional maintainer checks

- After saving an override and restarting/reconnecting, verify native placement and Submit at the chosen limit.

## Persistent colonies and production — November 11, 2026

Planetary industry now supplies a personal, persistent production loop across the eight ordinary planet types.
It uses all **68 pinned planetary schematics**, producing P1 through P4 from the **15 raw resources**. Actual catalog
inputs, quantities, cycles, building restrictions, volumes and dogma defaults determine production. The fixture
export contains 144 types and 359 source records and is reproducible with
`python tools/Export-PlanetaryCatalog.py --catalog <catalog.sqlite>`.

### Player behavior

- An Omega pilot carries the matching published command center in ordinary cargo or the specialized command-center
  hold and deploys it while undocked in that planet's system. A basic colony needs no scanning skill. The saved
  colony count is limited to one plus Interplanetary Consolidation. The pinned ordinary planet types and UniWiki's
  restricted system list govern colonization; shattered/scorched planets have no admitted building/resource profile.
- Native Submit supports all 13 ordinary command-stream operations: build/remove pins, create/remove/upgrade links,
  create/remove routes, assign schematics, upgrade the command center, edit extractor heads and install/stop programs.
  CPU/power include buildings, heads, spherical link distance and link upgrades. Building and command upgrades charge
  the wallet. Demolition destroys the building's contents; abandoning removes the complete surface colony.
- Extractors support up to ten heads within the catalog area of influence, overlap penalties, native one-hour to
  fourteen-day programs, cycle intervals and the client's decay/noise output formula. Quotes also accept temporary
  extractor identities before Submit; actual construction and program yield are validated against the final layout.
- Connected, non-repeating routes reserve link bandwidth and feed only valid products/ingredients. Processors consume
  complete catalog batches and retain at most one additional input batch. Producers discard unrouted/overflow output.
  Storage and launchpad capacity use actual commodity volumes. Expedited transfers validate the entire path and
  impose a source cooldown of at least five minutes, increased by volume and bottleneck bandwidth.
- Colonies advance by saved deadlines on access. Offline progress uses the same chronological events as stepped
  simulation, stops at extraction expiry and preserves pending processor cycles. Repeated reads at one timestamp
  cannot start additional production or pull another batch. Ordinary flight frames do not run colony simulation.
- Command-center launches remove real goods, charge the 15% export tariff and create owned orbital containers with
  five-day expiry. The journal lists their coordinates and supports the native `launch` warp selector. Containers
  use ordinary nearby cargo collection, including specialized hold restrictions. Launch deletion removes its cargo.
- The first colony creates a shared Interbus customs office around that planet. Each pilot has a private 35,000 m³
  compartment. Ship transfers require an uncloaked ship within 2,500 m in the same system. Launchpad import/export can run
  elsewhere in the same system. It consumes actual compartment and surface inventory, checks the quoted rate and charges
  the active Interbus tariff (17% by default). Imports cost half exports. Customs Code Expertise does not reduce Interbus tariffs.
- Survey scans require Remote Sensing. Colonized planets and the current system get local proximity; other scans
  enforce the 1/3/5/7/9-light-year ranges and known-space restrictions. Planetology and Advanced Planetology bound
  the returned harmonic bands using the pinned proximity table. Client skill/proximity claims are not authoritative.
- Skill extraction protects Interplanetary Consolidation levels needed by current colonies and Command Center
  Upgrades levels needed by existing command centers. Surface edits, wallet charges, cargo consumption, identity
  allocation and colony saves share one transaction. Recent duplicate Submit requests reuse the committed result.

### Protocol and persistence

Gameplay owns typed colony state, commands, geometry, routing, capacities, taxes and event advancement. World loads
the immutable catalog definition and persists named colony state, global pin allocation, launch records and offices.
Data owns saved entities. Protocol parses inert Blue values and emits explicit models; no client code is executed.

`planetMgr` binds by planet ID, with pilot-lifetime references retained across docking. The router validates binding
shape, gates selection and preserves nested first-call failures. Native replies include KeyVals, CRowset colony and
launch directories, integer commodity dictionary keys, list/tuple distinctions, float coordinates/radius, raw
float32 harmonic coefficients and FILETIME cycle/deadline values. Public colony overlays expose positions and links
without inventory, program or production information. GM mutation routes remain unsupported.

Orbital contacts reuse the existing stationary contact and inventory boundaries, retaining the actual orbital
category, planet identity and idle state. Customs offices remain visible throughout their system for the native
launchpad's `planetInfo.GetFunctionalCustomOfficeOrbitalsForPlanet` lookup. Warmed observer reads use the existing
resident snapshot; office/launch commits, inventory membership and exact launch expiry invalidate that snapshot.
Checkpoint capture includes all planetary tables. Schema 139 preserves the preceding coarse-population upgrade;
planetary schema creation is idempotent for existing and newly created saves.

### Reference evidence and intentional approximations

Gameplay references consulted on November 11, 2026:
[Planetary Industry](https://wiki.eveuniversity.org/Planetary_Industry),
[Planetary buildings](https://wiki.eveuniversity.org/Planetary_buildings),
[Colony management](https://wiki.eveuniversity.org/Colony_management),
[Planet Management skills](https://wiki.eveuniversity.org/Skills:Planet_Management), and
[Customs Code Expertise](https://wiki.eveuniversity.org/Skills:Trade#Customs_Code_Expertise).
The pinned catalog and client resolve build-specific wire behavior and values.

The local EveJs reference at `F:\Git Repos\evejs` identifies client build **3396210**, whereas Eden uses **3662168**.
The supplied source snapshot has no Git metadata, so its reference identity is recorded by SHA-256:

| Reference file under `server/src/services/` | SHA-256 |
| --- | --- |
| `planet/planetMgrService.js` | `726ee5e88e5b7009ace10b535bef39057ec761846984bd3c37df456c47912151` |
| `planet/planetRuntimeStore.js` | `cb74256d55a9add0fa5fedd022362118a1fe0d67b27caaff302f30a7a8ce45da` |
| `planet/planetStaticData.js` | `3cca293b7a98bfe4c4a9559ec3b109d0a661652ab441d8b005cef3751b3ebbc9` |
| `inventory/invBroker/planetaryImportExport.js` | `b267d900cdb14b90fb4e8d677820079c013dd67e782559c7b49597765c44ff97` |

The comparison informed service coverage, explicit reply fields, temporary identities, construction settlement,
orbital cargo and lazy production. Eden's implementation is independently authored against typed gameplay rules
and the pinned client/catalog, without copying EveJs implementation code.

Inert inspection of build 3662168's `code.ccp` covered `clientPlanet`, `planetSvc`, `colonyData`, `commandStream`,
`ecuPin`, `processPin`, `planetCommon`, `planetInfoSvc`, launchpad/import-export UI and the planetary journal.
The stock archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
The staged client includes Eden's skill overlay and has archive SHA-256
`051a2f027309aa9e806273200c9f5e969cad8675f49ef97313ff57a6b4549bb9`; all **27** selected planetary/client modules
were compared against the stock backup and are byte-identical. The stock archive identity therefore covers the
inspected native behavior despite the staged archive's additional overlay.
Evidence includes the temporary-pin survey call, FILETIME program parameters, `launch` warp selector, actual
orbital idle state, 0.3-radian default head range, commodity tiers and native band-resolution tables.
The customs contact also supplies the `level` attribute required by `CustomsOffice.LoadModel`; None selects the
type's ordinary catalog graphic rather than a special upgrade graphic.
Existing Blue and Destiny codecs are reused; no serialization or movement algorithm is replaced.

Resource geography and extraction base yield are explicit **Eden simulation policy**: a reproducible real spherical
harmonic field shared by scan bytes and authoritative yield, footprint scaling and symmetric head-overlap penalties.
This November 11 milestone used static resource geography and Interbus ownership. Subsequent updates add
[shared resource depletion and recovery](planetary-resources.md#shared-depletion-and-recovery),
[corporation customs offices](#corporation-customs-offices), and
[native colony templates](planetary-templates.md#native-colony-templates). Skyhooks are covered by the
[sovereignty protocol](sovereignty.md). Native presentation, rendering and input remain unverified.

### Automated validation

Development began with the exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Planetary.PlanetaryIndustryTests.ExtractsProcessesAndPersistsWithoutReplayingCycles`.
Coverage includes all 68 recipes, all eight planet profiles, expiry boundaries, stepped versus offline production,
same-timestamp idempotence, atomic rejection, Submit retry, real customs cargo/taxes, command launches, collection,
restart/checkpoint persistence, skill extraction floors, inert wire shapes, temporary ECU quotes and warmed empty
and populated observer reads with zero SQL commands, connections and fitting calculations.

Validation incorporates main's `36f4e2e611316c414efd043ba3e3c45389cbf773` coarse-population changes, the
subsequent `aeb1fc357bd5070663a1b1b82889ccce7d8b3045` mining-reward changes, and the idempotent migration
from schema 138 to 139:

| Automated check | Result | Elapsed |
| --- | --- | ---: |
| Pinned tool restore, solution restore and merged solution build | Passed; zero warnings/errors | 10.51 s |
| Affected .NET tests and immediate dependencies | 190 passed; none failed/skipped | 83.95 s |
| Final incremental solution build after the customs model-level correction | Passed; zero warnings/errors | 1.16 s |
| Final planetary/orbital tests after that correction | 50 passed, including all 37 planetary cases and 13 wreck cases | 42.29 s |
| Latest main integration restore/build | Passed; zero warnings/errors | 23.82 s |
| Latest main integration: planetary, mining rewards and world tuning | 114 passed; none failed/skipped | 54.77 s |
| Catalog policy and formatting policy Python suites | 8 + 9 passed | 5.89 s |
| `tools/Format.ps1 -Check` | Passed, including 140-column verification | 21.59 s |
| Stock/staged module comparison and `git diff --check` | Passed | — |

The 190-test filter combined these exact prefixes with `|`:

```text
FullyQualifiedName~Eden.Protocol.Tests.Planetary
FullyQualifiedName~Eden.Protocol.Tests.Loot.WreckTests
FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotBindingsTests
FullyQualifiedName~Eden.Protocol.Tests.Persistence.SkillExtraction
FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests
FullyQualifiedName~Eden.Protocol.Tests.Hosting
FullyQualifiedName~Eden.Protocol.Tests.Capsuleers.CapsuleerCoarseTests
```

The final 50-test filter combined the first two prefixes. An exact method run first established the new
`PlanetaryProtocolTests.CustomsContactSuppliesTheRequiredNativeModelLevelAndOrbitalCategory` regression.
After the mining-reward merge, the 114-test filter combined `FullyQualifiedName~Eden.Protocol.Tests.Planetary`,
`FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningSkillPointRewardTests`, and
`FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldTuningTests` with `|`.
The catalog policy's initial direct-read rejection was corrected through `FindCelestial`, `RequireSystem` and
the shared type-group index, retaining the existing policy. The final planetary tests exercised that correction.
The full .NET suite was not requested and was not run. Automated checks establish protocol values and saved
outcomes; they do not establish native rendering, input or gameplay feel.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

1. Deploy a command center, build an extractor/basic-processing layout and verify scan, Submit and production visuals.
2. Import/export through a launchpad and collect a command-center launch through its journal warp destination.
3. Reconnect after an extraction cycle and inspect retained layout, goods, timers and the Planets directory.

## Resident planetary industry

Colony edits and advancement, skill checks, taxes, customs storage and launch cargo use resident state.
Colony advancement, commodity changes, wallet fees, launch IDs and pin IDs commit in the same action.
Office and launch publication includes the affected system, so a previously empty orbital view refreshes
as soon as the action commits. The orbital view uses the next saved launch expiry and includes resident
cargo changes. Existing saves retain the same tables and identity sequences.

Reference checks covered saved colony state in the local EveJS `261108.1` `planetRuntimeStore.js`
(SHA-256 prefix `CB74256D55A9ADD0`) and its separate customs settlement operation.
[EVE University planetary industry](https://wiki.eveuniversity.org/Planetary_Industry)

### Automated validation

The focused cases cover resident and file-backed customs import/export and taxation, launch collection
and expiry, same-tick orbital publication, and colony production after reopening a checkpoint. Warmed
empty and populated orbital reads assert zero SQL commands, connection opens and fitting calculations.
[Combined validation](social.md#resident-mail-inbox-and-calendar)

### Live acceptance

Not performed. Agent client testing is disabled.

### Optional maintainer checks

None.

## Command-center market supply — November 14, 2026

Regional hubs now include the pinned catalog's NPC command-center sell assortment alongside blueprint originals.
Previously, hub expansion included only blueprints; command centers appeared only when their original supplier's
station was prepared, leaving ordinary regional market browsing without the items needed to begin PI. The existing
resident institutional seeder adds the missing offers on market preparation, including for existing saves.
No manufacturing unlock, database reset or catalog rebuild is required.

Build 3662168 has eight published market types in group 1027: Temperate 2254, Barren 2524, Oceanic 2525,
Ice 2533, Gas 2534, Lava 2549, Storm 2550 and Plasma 2551. Their catalog NPC sellers are corporations
1000010, 1000054, 1000065 and 1000109, with positive fractional `corporationTrades` values of 0.333.
Each already has a sell quote in Eden's embedded market snapshot. The fix preserves those prices, configured
institutional stock, replenishment and original supplier stations. Buy-only, unlisted, unpublished and
non-market types remain ineligible for hub sell supply; other planetary buildings are not added.

[EVE University: setting up a planetary colony](https://wiki.eveuniversity.org/Setting_up_a_planetary_colony)
confirms that the matching command center is purchased from NPC merchants before deployment. The local EveJS
`261108.1` reference's `tools/market-seederv3/src/overlay.rs` identifies all eight command centers as NPC overlay
goods (SHA-256 prefix `BD03B18F186AECC6`). This source snapshot has no Git metadata; no code was copied.
The hub distribution is Eden policy, rather than a claim about retail station distribution.

### Automated validation

The exact initial filter was
`FullyQualifiedName=Eden.Protocol.Tests.Market.PlanetaryMarketTests.HubCommandCentersCanBePurchasedAndSurviveCheckpointReopen`.
All eight cases passed after correcting the test's stock expectation to match existing immediate institutional
replenishment (build 5.52 s, tests 7.98 s). The first run failed only that incorrect stock assertion.
The resident tests exercise regional discovery from a non-supplier station, snapshot prices, rejected underpriced
purchases with unchanged balances/history/orders, hangar delivery, wallet charges, stable order identity and
inventory/history after checkpoint reopen. Additional cases cover original suppliers and eligibility rejection.

Final validation used the following combined filter:

```text
FullyQualifiedName~Eden.Protocol.Tests.Market.PlanetaryMarketTests|FullyQualifiedName~Eden.Protocol.Tests.Market.BlueprintMarketTests|FullyQualifiedName~Eden.Protocol.Tests.Market.NpcSupplyTests|FullyQualifiedName~Eden.Protocol.Tests.Planetary
```

All 70 tests passed in 30.23 s. The earlier combined run passed 69 cases and exposed a missing NPC corporation row
in the new supplier-station fixture; after supplying that catalog row, the exact supplier test passed (build 5.08 s,
tests 6.44 s) before the final combined run. Tool/solution restore and solution build passed in 1.84 s with zero
warnings/errors; both Python policy suites passed (8 + 9 tests, 1.30 s), and `tools/Format.ps1 -Check` passed in
27.65 s. `git diff --check` passed. The full .NET suite was not requested or run.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

After deploying and restarting the updated server, browse Command Centers with regional market range and buy the
type matching the intended planet. Native market presentation and deployment remain unverified by this change.

## World configuration — November 14, 2026

The administration page now has a **Planetary industry** category with independently validated 0.1–100× extraction,
factory product, command-center CPU and command-center powergrid multipliers. All default to 1×; older configuration
revisions without the group deserialize to those defaults. Draft activation remains restart-only.
See [operator settings and route limitations](../world-configuration.md#planetary-industry).

Typed Gameplay rules scale new extraction base quantities before saving the program and scale factory products when
advancing deadlines. World passes the active saved policy through every colony advancement, edit and quote boundary.
Program base quantities already serialize as `qtyPerCycle`; program deadlines and previously installed yields remain
unchanged. Factory multipliers affect all subsequently simulated completions, including offline catch-up. Configured
CPU and power affect final-layout admission. Colony state remains under the resident owner and existing checkpoint;
no second persistence implementation or SQL fallback was introduced.

Factory routes may carry up to the greater of original and configured product output, retaining ordinary input limits
and bandwidth accounting. Existing routes are never silently increased; users resize them and upgrade links to carry
additional output. Overflow and storage limits still apply. Reducing capacity preserves existing buildings but requires
a fitting final layout on the next edit.

The existing host-signed login expression supplies the active capacity and factory policies. Its planetary adapter
wraps `planetCommon.GetCPUOutput`, `GetPowerOutput` and `ProcessPin.SetSchematic`; the latter scales each pin's own
products so native simulation, output previews and route creation use the same quantity. Catalog recipes, ingredients
and cycle times are untouched. Reinstallation retains the original functions and reconnecting to default settings
restores 1× behavior. Default logins avoid eagerly loading planetary modules.

References rechecked: [UniWiki colony setup](https://wiki.eveuniversity.org/Setting_up_a_planetary_colony) and
[planetary buildings](https://wiki.eveuniversity.org/Planetary_buildings) explain command-center supply and building,
head and link constraints. These multipliers are Eden operator policy. The local EveJs files and SHA-256 identities
listed above remain the reference snapshot; its factory-output routing and capacity behavior were consulted without
copying implementation. No Carbon-owned codec, transport or Destiny behavior changed.

Inert inspection of the installed build-3662168 archive (SHA-256
`2dbc29987d01515f4f40c319f89f0276f05ac3d175d79776a03f1f8e2bab5c6a`) confirmed the command-pin calls into
`planetCommon` and `ProcessPin.SetSchematic`'s per-pin product dictionary, consumed by `Run` and `GetProducts`.
This archive is a locally prepared client, not the stock archive recorded earlier.

**Automated validation:** Tool/solution restore and isolated solution build passed (23.85 seconds, zero warnings).
Focused .NET validation passed 84 tests in 18 seconds; three optional native-client/browser checks were skipped because
their opt-in environments were unset. The catalog and formatting Python policy suites passed 8 and 9 tests respectively
(0.993 and 0.017 seconds). Formatting verification passed. Full .NET regression was not requested.

Coverage includes all 68 schematics at 0.1×, 1×, 2.5× and 100×, independent capacity rejection, legacy imports,
draft activation, resident rollback/checkpoint/reopen, and isolated signed adapter scaling, repeated installation and
default restoration. The initial exact-method filter through `tools/Test-Feature.ps1` was
`FullyQualifiedName=Eden.Protocol.Tests.Planetary.PlanetaryConfigurationTests.CapacityMultipliersIndependentlyAdmitAndRejectColonyLayouts`.
The final focused filter was:

```text
FullyQualifiedName~Eden.Protocol.Tests.Planetary|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldConfigurationTests|FullyQualifiedName~Eden.Protocol.Tests.Administration.WorldSettingsPageTests|FullyQualifiedName~Eden.Protocol.Tests.Administration.AdministrationTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotLoginTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.ConcordOverviewTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.FreePointClientTests
```

A preceding shared-output run failed before executing tests with a test-assembly version/loading mismatch. Validation
then used `--artifacts-path artifacts/planetary-configuration` for an isolated restore/build and the successful run above.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** After restart and reconnect, compare a tuned colony's CPU/power display and factory
output preview, then resize a factory route and confirm Submit accepts a layout within the configured capacity.
