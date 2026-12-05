# Mining, industry and markets

[Documentation](../README.md) / [Protocol index](../protocol.md)

Asteroids, mining, reprocessing, manufacturing, markets, loyalty balances and LP stores.

[Planetary industry](planetary.md) now covers surface colonies, extraction, all 68 processing schematics,
command launches and NPC customs import/export. Earlier milestone scope statements below remain historical.

## Industry job monitor and location recovery

Build 3662168 `IndustryService.ConnectJob` assigns the returned monitor ID to each preview.
`DisconnectJob` at offsets 30–63 forwards that ID during cleanup. An older preview now tears down
successfully after a replacement connects. The replacement keeps receiving material updates on its own ID.
EVE.js 261130.2 `industryRuntimeState.js` similarly consumes a disconnect by ID and permits an absent monitor.

`IndustryService.RecreateJob` at offsets 130–163 restores the prior output through
`industryCommon.MatchLocation`, which compares both the location ID and its listed hangar flag.
A corporation job's output now identifies the container and the container's division. Delivery
continues to use the configured item flag inside that container. A personal job now snapshots the
blueprint's installation location so the job history retains that location after the blueprint moves.
Existing saves with an available corporation container derive its division from the saved container.
Existing personal jobs with no location snapshot retain the previous item lookup.

REA extracted the original `industrySvc.pyj` in record
`ev_31342fcbd1193bf4ac153c4c408e3058712e517bb9560eed31d2a537ad98bf34`
and `industryCommon.pyj` in
`ev_263e738298c800b4b43d47e82f26323cdb884670da4c05ab95f5b11910dad9a3`.
The archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
Static comparison base `965f9313`. [EVE University industry overview](https://wiki.eveuniversity.org/Industry_Overview)

`NativeJobRequestsValidateLocationsAndRefreshMonitoredMaterials`,
`NativeCorporationJobsRequireCurrentRolesAndDeliverToTheSelectedDivisionAfterRestart`
and `IndustryDiscoversContainerBlueprintsMonitorsInputsAndDeliversToSavedContainerAfterRestart`
cover these behaviors through native reply objects and saved resident state.

## Market transaction completeness and delivery badging

Build 3662168 `Market.GetPersonalMarketTransactions` sends one `CharGetTransactions(fromDate)` call
and iterates every returned row at offsets 44–87. The Wallet receives the complete requested date
window, including its own character's executions on behalf of a corporation. The Wallet derives
the corporation badge from the difference between the personal account and the executing side's account
at offsets 33–84 in `Market._GetPersonalTransactionKeyVal`. Replies therefore carry the pilot's
account ID and the actual buyer or seller account owner separately. Corporate division queries keep
their own authorization and personal journal queries retain their personal settlement scope.
EVE.js 261130.2 likewise returns the entire requested date window. Its recorded actor history currently
filters corporate-wallet executions in the transaction writer.

`MarketQuote.OnMarketItemReceived` forwards the item and delivery location at offsets 0–21.
`NeocomInventoryBadging.OnClientEvent_MarketItemReceived` uses the delivered item ID to mark a remote
hangar entry unseen. A purchase that grows an existing stack now sends the delivery notification
for that stack. Purchase badges apply to buyer deliveries. EVE.js 261130.2 sends the delivery event
for each visible buyer inventory change in `notifyBuyerDelivery`.

REA extraction records
`ev_31342fcbd1193bf4ac153c4c408e3058712e517bb9560eed31d2a537ad98bf34` and
`ev_f528875ddda72696ec10422a1b7ad7655b1c45281f612e047c09533c5263769b`
identify the original `marketSvc.pyj`, `marketsvc.pyj` and `neocomInventoryBadging.pyj` members.
The archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
Static comparison base `965f9313`. [EVE University trading](https://wiki.eveuniversity.org/Trading)

`NativePersonalMarketTransactionsReturnTheWholeWindowWithoutInternalPaging`,
`NativeCorporationPurchasesUseTheSelectedDivisionAndMarketDeliveriesAcrossCheckpoint`
and `ImmediatePurchaseRefreshesTheVisibleBookBeforeBuyingAgain` cover the selected-pilot routes.

## Partial crate stack opening

Build 3662168 `FixedCrateStackController.OpenMultipleCrates` separately records the number opened
and the requested count at bytecode offsets 91–109, then subtracts only the quantity opened.
A batch against a stack that has shrunk opens its remaining crates. Consumption and reward delivery
commit together. The response reports both counts, and a repeat after exhaustion leaves the
delivered loot intact. EVE.js 261130.2 clamps the opened count to the current stack
in `crateService.js`.

REA record `ev_a610f181910f78c80d22f6ed820cf97579173b80a2c6276d754e716b17d8ac14` identifies
`eve/client/script/ui/crate/controller.pyj` in the original build 3662168 archive,
SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
Static comparison base `965f9313`. `NavyCratesConsumeLogsAndDeliverDistinctCopiesAcrossCheckpoint`
checks a request to open three after one of a three-crate stack was already opened, plus a repeat and a save reopen.

## Mixed reprocessing selections

The build 3662168 reprocessing window enables the action when it has output to show and submits the selected input rows
for their source location. The response contains the IDs actually processed. Eden now leaves incomplete or unsupported
stacks untouched while processing eligible stacks from the same validated selection. Input consumption, mineral output,
tax and progress record together. A missing input, a stack outside the authorized source, an entirely ineligible selection
or a destination failure rejects before committing changes.

REA 6.10.1 extracted `reprocessing/ui/controller.pyj`, `reprocessing/ui/inputItemAdder.pyj` and
`reprocessing/ui/reprocessingWnd.pyj` in record `ev_b86e2b5a1a8088638a026d0643f2fd12e9b1a74b115018812ceee79361aecd99`.
`Controller.IsValid` admits ordinary hangar modules even when their type has no reprocessing materials.
Civilian Miner (type 3651) is a Mining Laser in the pinned catalog with no `client/typematerials` entry.
`InputItemAdder.GetItems` returns all selected rows. `Controller.Reprocess` at offsets 0–51 sends them to the reprocessor,
then uses the returned IDs at offsets 54–91 to identify the remaining rows. `ItemReprocessor._LockItems` confirms the IDs
are forwarded for each source location, in REA record `ev_efa77d3b8c87ecb9286ecce6c8a9a253a863b7317d50c4a262e20b31ed90e162`.
The archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. EVE.js 261130.2
`miningIndustry.js` corroborates skipping a stack that has no complete portion. Eden comparison base `36ebd6a4`.
[EVE University reprocessing](https://wiki.eveuniversity.org/Refining)

`ReprocessingTests.NativeReprocessingReturnsOnlyTheIdsOfEligibleStacksInAMixedSelection` checks the native result,
unchanged incomplete and unsupported stacks, rejection of a missing input and a repeat after the eligible stack is exhausted.

## Corporation jobs, facility pricing and production inputs

Eden's Industry window supports personal and corporation jobs through the same six activity routes. Members with Rent
Factory or Rent Research can see blueprints in divisions they have permission to query. Factory Managers can see all
divisions, list corporation jobs, and cancel or deliver another member's work. Installation requires Factory Manager,
the activity's Rent Factory or Rent Research role, input Take or Container Take when the job consumes materials, and
Take on the selected corporation wallet division. The office, blueprint, input and output all resolve to the
same facility and owner. Output can go to an office division, an eligible container, or Corporation Deliveries. Each job
retains its installer, owning corporation and final actor, and still occupies the installer's activity slots. Successful
installations, cancellation and delivery queue native job and inventory updates. Other authorized managers observing the
corporation receive the native job event after the transaction commits.

Pinned `industrySvc.pyj` calls the owner-based job and blueprint services with the corporation ID, sends the selected wallet
account tuple and resolves facility locations by owner. `industryCommon.pyj` separates blueprint visibility and permission to
take inputs. Eden compared EVE.js 261108.1 `industryAccess.js` (`abc08423de1b`), `industryRuntimeState.js` (`bf6ab290bd62`)
and `industryManagerService.js` (`07f55314ec86`). The published role descriptions distinguish management, activity rental,
division Take and wallet access. [CCP corporation roles](https://support.eveonline.com/hc/en-us/articles/203217712-Roles-Listing) ·
[EVE University corporation role reference](https://wiki.eveuniversity.org/Managing_corporation_members)

System indices now use 28 days of committed job starts weighted by recorded duration, with separate totals for each of the
six activities. Eden takes the square root of each system's share of hosted activity, applies the saved default as a floor,
and honors explicit per-system overrides for all activities. Jobs contribute through cancellation and delivery until their
original start expires. Player, corporation and bot jobs share the index. The same rates feed the native map and facility
gauges, server quotes and installation debits. Free-service worlds display zero. Restart rebuilds the index from saved jobs,
and quotes reuse the indexed resident totals. Eden follows the public CCP formula as a hosted policy. CCP announced a later
volatility adjustment without publishing its formula in the patch notes. [CCP's published formula](https://www.eveonline.com/news/view/eve-industry-all-you-want-to-know) ·
[CCP's later cost-index patch note](https://www.eveonline.com/news/view/patch-notes-version-21-05-2)

The unchanged build 3662168 archive has SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`.
Inert inspection verified `FacilityService.OnSystemActivityUpdated` in `facilitySvc.pyj` (`945bde60e9b8`) and
`FacilityMixin.GetCostIndexByActivityID` in `mixins.pyj` (`a326966ff2c3`). Clients that opened a facility receive
`OnSystemActivityUpdated()` after system rates, structure profile rates, fitting or service availability change. The client
reloads its cached regional facilities and gauge bounds.
`industryCommon.pyj` (`e15dd8b647e3`) ignores 0 and 1 in the global table, so Eden also sends an explicit system modifier at
those endpoints. `industry/job.pyj` (`a27a8d4a7a24`) applies cost factors to the unrounded value before adding the Alpha
component and derives tax separately. `industry/activity.pyj` (`7688d660dc5c`) selects the Upwell tax from the service map
when the global tax is None. Local EVE.js `industrySystemCostIndex.js` (`aac9a2d045a0`) corroborates the per-activity lookup
boundary and uses a static approximation in that release.

Industry and refinery bonuses use the pinned modifier sources and target filters. The facility reply carries the same
activity, product filter and security-band factors used by the resident installation and refining rules. The native
structure profile accepts setting 3 for reprocessing and settings 26–33 for the three reactor types, three manufacturing
classes, research/copying, and invention. An access list selects the applicable rate. Quote and settlement enforce that
service's access. In paid worlds, the customer's charge and the owning corporation's facility credit commit with the job
or refining operation. Industry facility receipts use journal entry 120, reactions use 135, and reprocessing uses 127.
NPC station tax and standings behavior follow their existing rules. The pinned `structures/settings.py` and
`structures/services.py` supply the settings and service IDs. The catalog includes 220 `sde/industryModifierSources`
records and 18 `sde/industryTargetFilters` records. EVE.js 261108.1 `industryFacilityModifiers.js` (`36b8785be2bc`) and
`reprocessingRuntime.js` (`5dc0522d36b9`) provide comparison vectors for structure bonuses. The older Configure Facility
menu is limited by the pinned client to POS assembly arrays and mobile laboratories. Eden's hosted facilities comprise
NPC stations and Upwell structures. [Structure profile configuration](structures.md) ·
[CCP industry taxes](https://www.eveonline.com/news/view/viridian-expansion-notes)

The production input model admits all 119 published formulas in the supported reaction families. It includes 58 moon
composites, 8 Unrefined Mineral formulas, 9 fullerene hybrids, 32 booster formulas, and 12 molecular-forged formulas.
Chemical Labs supply booster formulas and licensed copies. Ghost Sites, Sleeper records and pirate data sites contribute
specialist manufacturing inputs. Rogue drone wrecks and drone research sites supply components and licensed mining
drone copies, and high-class Drifter response battleships can supply Antikythera Elements.

Low- and null-security space can host the probe-scannable Phased Asteroid Field identity 13447. The resident site
renews its deposits and supports the 10% breached-asteroid yield, which supplies raw Prismaticite. The current field
uses that yield throughout its lifetime. Compressed Prismaticite and atmospheric gases feed the eight composite
reactions. Raw ore, compressed ore and the Unrefined Mineral outputs use catalog-defined erratic refining. Quotes show
the possible output ranges and expected tax. A successful refine samples once per complete batch and commits the output,
remaining ore and charge together. The source uses the existing scanning and ore extraction loop.
[CCP Catalyst resource and refining notes](https://www.eveonline.com/news/view/catalyst-expansion-notes)

The refreshed Tech II model closes **1,100 of 1,185** published product paths across supported acquisition routes.
The other 85 product rows record their specific unresolved source IDs, including seasonal
and retired rewards and inputs governed by the Agents and missions, Pochven, and live-event categories. World versions
271 and 272 add corporation job attribution, reconcile production prices for existing economy worlds, and persist Upwell
industry profile rates. The manufacturing export admits **4,047** recipes, including **4,043** with published source and
output types and four unpublished Civilian Shuttle recipes used by the Producer career workflow.
[Tech II source audit](../tech-two-supply-audit.json) · [Manufacturing admission audit](../production-catalog.json)

The feature audit records the focused filters, fixture reproduction and live-acceptance scope.
[Industry and reprocessing validation](../feature-audit-3662168.md#industry-and-reprocessing-update-december-2-2026)

### Retired Mining Foreman production

Ascension replaced the three Mining Foreman Links in each tech tier with the matching Mining Foreman Burst. CCP applied the
same conversion to their blueprints and installed jobs. The pinned catalog still carries six published legacy manufacturing
definitions and three Tech I invention activities that output the corresponding Tech II blueprints. The manufacturing index
excludes each legacy blueprint and product, and science rejects a legacy blueprint as either a job input or an invention
output. Both Mining Foreman Burst recipes remain admitted. The audit retains the six excluded definitions with the retirement
reason. [CCP Ascension patch notes](https://www.eveonline.com/es/news/view/patch-notes-for-eve-online-ascension) ·
[Manufacturing admission audit](../production-catalog.json)

The twelve retired types have no positive market group. The regional market requires one when accepting any personal or
corporation order, including immediate transactions and orders submitted directly through the native calls.
No retired type appears in `client/npccorporations` corporation trades or `loyalty-offers.json`. The
`client/typematerials` and `sde/typeMaterials` tables contain no retired refining outputs.
Hosted loot pools and the captured `client/seasonalcampaignsloginrewards` likewise contain no retired items. Developer
item grants and world-moderator fitting tools can grant these items through their privileged routes.

## Facility tax reads

Build 3662168's `eve/client/script/industry/facilitySvc.pyj` calls
`facilityManager.GetFacilityTaxes(facilityID, session.corpid)` in `FacilityService.GetFacilityTaxes` at offset 6.
`FacilityTaxWindow.ApplyAttributes` reads `taxCorporation` at offset 82 as a fractional rate and presents it as a
percentage. Eden validates the selected pilot's corporation and uses the resident facility ID lookup, which applies
structure access and excludes destroyed facilities. The returned rate comes from existing industry facility pricing.
The `KeyVal` carries `taxCorporation` and Python None for `taxAlliance` and the five standings-specific rate fields.
See the [pinned archive hash and route inventory](../client-routes/README.md).

EVE.js 261108.1 reads the same pair in `facilityManagerService.js` (SHA-256 prefix `0bc9e82c2384`) and projects the
seven fields from `industryPayloads.js` (SHA-256 prefix `8b150a61632f`). See
[EVE University facility tax and manufacturing costs](https://wiki.eveuniversity.org/Manufacturing#Total_job_cost).

Validation covers the fractional rate under the committed policy, the native reply shape and rejection of malformed
requests, another corporation's ID and unavailable structures. See the
[route implementation validation](compatibility.md#fleet-facility-and-qa-state-reads).

## Legacy ammunition assembly array

`EDEN_LEGACY_STARBASES=1` enables the Ammunition Assembly Array, type **24658**, for a corporation with an online
control tower. The owner can launch a packaged array, anchor it inside the shield and bring it online. Anchoring and
unanchoring take five seconds each. Onlining takes three seconds and reserves **150 tf** and **50,000 MW** of tower
capacity. The stock corporate hangar uses division **1**, flag **115**, and a **1,000,000 m³** capacity. Eden checks
division access on binding and transfer. The accepted stock covers the Antimatter Charge S blueprint **1137**, its
recipe inputs and its finished ammunition **222**.

The native Configure Facility window sends `facilityManager.SetFacilityTaxes(facilityID, corporationID, rates)`.
The owner corporation's Station Manager can submit `taxCorporation` as a fraction with Python `None` for the six other
rates. The industry browser receives the array's scalar rate and whether it is online. Pilots who have primed the
facility browser receive `OnFacilitiesUpdated` for changed array IDs in their corporation and region.

One corporate manufacturing recipe uses the array's own division for its blueprint, inputs and output. Installation
requires the existing Factory Manager and factory rental permissions and a corporation wallet division the installer
can withdraw from. Eden recalculates the job time, materials and current tax within the installation transaction.
A stale quote leaves the blueprint, materials and wallet untouched. A valid installation charges the selected wallet
division and credits the facility tax to the owner corporation's master division in the same transaction.

Fuel exhaustion suspends a running job at the first unpaid cycle. Completing the array's next online transition
continues the remaining time without charging again. An owner can unanchor the array after the jobs have been
delivered or cancelled and the hangar is empty. A recovered array keeps the facility identity for its completed
jobs while leaving active discovery. When legacy starbases are disabled, the owner can still read completed job history.

Build **3662168** `facilitySvc.pyj` calls `SetFacilityTaxes` at bytecode offset **6**. `facilityTaxWindow.pyj` sends the
named rate dictionary and `menucheckers/celestialCheckers.pyj` exposes the menu to Station Managers on listed arrays
and mobile laboratories. Mounted `sde/industryInstallationTypes[24658]` references `sde/industryAssemblyLines[25]`,
which enables ammunition manufacturing at multipliers of **1.0**. The mounted blueprint supplies the recipe. EVE.js
**261130.2** `starbaseAssemblyProfiles.json` (SHA-256 prefix `ffbd6297d275`) corroborates the installation profile.
[Pinned facility prerequisites](ordinary-handler-blockers.md#legacy-pos-facility-taxes)

### Automated validation

`StarbaseTowerTests.NativeAssemblyTaxSettlesCorporateAmmunitionAndPausesAtFuelExpiry` passed in **10.59 seconds**
after a **16.38-second** build. It exercises the native tax and inventory calls, owner and role checks, stale-quote
rollback, wallet settlement, fuel expiry across the original job deadline, and recovery after restart. It also
checks new-job and tax rejection on a disabled host, one-time output delivery, and completed history after scoop.

The combined `StarbaseTowerTests`, `IndustryFacilityLookupTests`, `CorporationIndustryTests` and
`BulkIndustryDeliveryTests` filter passed **34 tests** in **37.16 seconds** after an **8.82-second** build.
CSharpier checked 25 changed files, and the repository line-width and diff whitespace checks passed.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Market Order History status and dates

In build **3662168**, `eve/client/script/ui/shared/market/marketHistory.py` lines 226–256 read
`orderState` and `lastStateChange` for the Status and Updated columns. Bytecode in
`GetEntryDataForOrder` confirms that state **2** with zero remaining volume displays Completed,
state **2** with remaining volume displays Expired, and state **3** displays Cancelled. For an expired
row with no timestamp, the client derives the deadline from the issue date and duration.

Eden now returns these fields on `marketProxy.GetMarketOrderHistory`. It records the fill or cancellation
time at settlement and uses the saved expiration deadline for expired orders. Schema version **244**
preserves existing rows with an unknown closure time. The tested resident checkpoint writes the timestamp
alongside the order state. The active order book retains its existing row format.

The original script archive SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
EVE.js **261108.1** `marketProxyService.js`, SHA-256 prefix `f457cb1b181c`, supplies both fields but
uses state 1 for Filled. Eden uses the build 3662168 bytecode's state mapping.
[EVE University trading reference](https://wiki.eveuniversity.org/Trading)

`NativeOrderHistoryShowsCompletedCancelledAndExpiredOrdersWithTheirClosureTimes` checks the wire
descriptor, status codes, exact expiry and persisted timestamps. `OrderHistoryMigrationPreservesLegacyRowsWithUnknownClosureTimes`
checks the schema 243 upgrade and resident load.

## Personal market transaction date bounds

The build 3662168 Wallet refresh passes `None` from `MarketTransactionsPanel.UpdateTransactions`
through `PersonalMarketTransactionsPanel._GetTransactions` to `Market.GetPersonalMarketTransactions`.
That method forwards its `fromDate` parameter in the sole argument to `marketProxy.CharGetTransactions`
at bytecode offsets 44–50 in `eve/client/script/ui/shared/marketSvc.pyj`.

Eden applies an inclusive lower bound before limiting the result. A Wallet refresh with `None`
uses the latest 30 days. An explicit zero requests all available history up to the existing result limit.
Internal market readers can still use an exclusive upper bound. EVE.js uses the same inclusive comparison
and 30-day default in `marketProxyService.js` (SHA-256
`e0b38655a757e4a2cebb2934ad16ca7c7a2f21b670f5e4bfafdaa016172b03e4`).
[EVE University trading](https://wiki.eveuniversity.org/Trading)

REA extraction records `ev_d19f0b928dc258c90a4d75fffae581fcadcf75d9dd28088e9d600f2c77850ffd`
and `ev_7c09b6a936a3948c59e95a2395b97cb4e05b3ca0577a099ccedddc395c74cf5d` identify those
members in the original archive (SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`).
The comparison uses static Python 2.7 bytecode against Eden revision `36ebd6a4`.
`NativePersonalMarketTransactionsUseAnInclusiveStartDateAndRecentDefault` exercises the selected-pilot call
with resident execution rows and checks the explicit cutoff, the default, and a zero cutoff through Blue.

## Station and system market ask tuples

Build 3662168 routes the Station and System market ranges through `marketProxy.GetStationAsks` and `GetSystemAsks`.
`marketbase.py` lines 649–668 (in `eve/client/script/ui/shared/market`) passes each map value to
`marketutil/__init__.py` lines 10–13, where `BestByOrder(*order)` expects four positional values. Eden now sends
`(price, volRemaining, typeID, stationID)` for these two routes. The Region market reads named attributes, as the
group page shows at `marketbase.py` lines 2071–2077. Both reply representations use the resident summary snapshot.

The local decompilation report identifies the stock `code.ccp` SHA-256 as
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368` and the decompiler as uncompyle6 3.9.3.
EVE.js 261108.1 confirms the local tuple field order in `marketProxyService.js` lines 342–349 and 6349–6428
(SHA-256 `f457cb1b181ceb570a5fa346c718d71a7ce7b84b8734c88cee7f2546a8ce175b`). The tuple uses the existing
Carbon Blue representation. [EVE University trading](https://wiki.eveuniversity.org/Trading) ·
[Carbon Blue Marshal.cpp](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp#L1255-L1270)

`StationAndSystemMarketSummariesReturnNativeAskTuples` exercises selected-pilot routing and round-trips populated
station and system replies through Blue. The two scopes use different station and price values for the same type.

## Market delivery and industry job corrections

- Station ask summaries now use the current NPC station while docked. Undocking clears the station summary while
  keeping the system and region summaries available. This applies to the Standard market and development supply.
- The corporation wallet journal identifies the Secure Commerce Commission as the transaction-tax recipient for
  immediate corporation sales, including older saved entries that recorded the station owner.
  [EVE University trading](https://wiki.eveuniversity.org/Trading)
- Market and production deliveries skip stacks that cannot hold the full incoming quantity. When every compatible
  stack is full, delivery creates a separate stack and preserves the existing quantities.
- Cancelling a job while a structure service is offline clears the pause markers, releases the blueprint reservation,
  and reports the job as cancelled. Older saves that retain a pause marker also report the terminal status.
  [EVE University Upwell structures](https://wiki.eveuniversity.org/Upwell_structures)

The build 3662168 [route inventory](../client-routes/routes.csv) locates `MarketQuote.GetStationAsks` in `marketsvc.pyj`
and `IndustryService.CancelJob` in `industrySvc.pyj`. The stock `code.ccp` SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. EVE.js 261108.1 checks current docking for
station asks in `marketProxyService.js` (SHA-256 `f457cb1b181ceb570a5fa346c718d71a7ce7b84b8734c88cee7f2546a8ce175b`)
and clears `pauseDate` on cancellation in `industryRuntimeState.js` (SHA-256
`bf6ab290bd622ed029fd8ed6e2214b4604ff874f6becd585842ffe4eac01d63c`).

## Packaged equipment and Metal Scraps reprocessing

The native Reprocessing window can quote and process personal packaged ships, packaged modules, and Metal Scraps
with fixed material recipes at NPC stations and Upwell structures with reprocessing service. The same transaction
consumes the inputs, delivers their recovered materials, and settles applicable tax. The base NPC yield comes from
the station. Upwell service modules use their catalog scrapmetal yield. Scrapmetal Processing and the saved world
reprocessing multiplier determine the final yield. The existing inventory checks require accessible packaged stacks.

REA extracted `reprocessing/util.pyj` and `reprocessing/ui/quotes.pyj` from pinned client build 3662168
`code.ccp` (SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, extraction evidence
`ev_4a5fec2512bac87d3f579b4e576ce1a506263f141664d6fb3a36f3d114f257d2`). Static Python 2.7 bytecode shows
`GetRefiningYieldPercentageForType` selecting Scrapmetal Processing for types without specialized ore skill bonuses,
`_GetRecoverablesFromFixedMaterials` flooring output, and `Quotes.GetStationEfficiencyForType` reading a type-specific
base yield with a `None` fallback. The catalog supplies skill 12196, the 2% bonus per level, and general structure
service yield attribute 717. The corresponding EVE.js 261108.1 reference is `reprocessingRuntime.js` (SHA-256
`5dc0522d36b9ba0499fb6ed2142e6a5d18ab7c90a1301af5f48581a653d0e4fa`).
[EVE University reprocessing](https://wiki.eveuniversity.org/Reprocessing#Scrapmetal_reprocessing) ·
[CCP reprocessing yield examples](https://www.eveonline.com/ru/news/view/reprocess-all-the-things)

### Automated validation

`PackagedEquipmentQuotesAndProcessesThroughTheNativeServiceAcrossCheckpoint` first reproduced the zero-quantity
quote. Its two final cases use 30% and 50% NPC stations, verify the separate skill yields and native inventory
notifications, and reopen the checkpoint. `RefineryReprocessingUsesOnlineServiceAndCatalogHullYield` checks a
mixed ore and module quote, the separate base yields in the native reply, and offline service rejection. All three
cases passed in 9.99 seconds after a 12.93-second build. The report is
`artifacts/feature-tests/results/8fb08e939a4e44038f05683c4e2053e8/tests.trx`.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Quote ore and a packaged Miner I together at an Athanor. The item tooltip should display the respective base yield
  for each.

## Market and industry output stack condition

Fresh packaged inventory output now merges only into a compatible stack with default condition and volume. A saved
non-singleton crystal stack with wear could previously absorb new units and apply its damage to the entire stack,
making the new crystals unavailable for resale. A custom-volume stack could likewise apply its volume to fresh stock.
Market purchases and escrow returns, manufacturing deliveries, and other users of the same inventory helper retain
the condition and quantity of those existing stacks. Compatible undamaged output still stacks across deliveries.

The change uses Eden's existing crystal wear fields for pinned build 3662168. EVE.js 261108.1 also excludes damaged
charges from stack candidates in `isStackableInventoryItem` in `server/src/services/inventory/itemStore.js`
(SHA-256 `87d5030dce9cd9d8d8ecf6c21759e54f435f006f73761e2e5ea43944a43c6691`).
[Pinned crystal wear evidence](fitting.md#fitting-expansion-milestone-16-energy-turrets-and-persistent-frequency-crystals) ·
[EVE University crystal damage](https://wiki.eveuniversity.org/Crystal_damage)

### Automated validation

`PurchasedCrystalsKeepTheirDefaultConditionBesideExistingNonstandardStacks` exercises two purchases from a personal
listing in the resident world and verifies the worn, custom-volume, and fresh stacks in the checkpoint.
The focused personal market, corporation market, inventory merge and industry container classes passed 81 cases.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Buy fresh crystals and confirm their quantity and wear in the Item Hangar.

## Immediate corporation market purchases

The native Regional Market and Multibuy can purchase available NPC-station listings through the buyer's selected
corporation wallet division. The buyer needs the Trader role and withdrawal access to that division. Purchases use the
existing same-region quote and matching rules. Items enter the corporation's Market Deliveries at each seller's station,
including at stations where the corporation has no office. Eligible members can dock there and deliver purchases to a
corporation member's personal hangar. Later work added [corporation resting orders](corporation-market.md) and
[Upwell order books](upwell-markets.md).
[Market Deliveries withdrawal](inventory.md#corporation-market-delivery-withdrawal) ·
[Immediate corporation market sales](#immediate-corporation-market-sales)

The resident market commits fills, wallet entries, and deliveries together. The account update identifies the division,
and the order notifications identify the corporation scope. `CorpGetTransactions(fromDate, accountKey)` uses an
inclusive date filter. Accountants and Junior Accountants can view any division or combine divisions. Traders can view a
specific division they can access. Execution history stores the buyer pilot and
division separately, and personal history excludes these rows. World schema 239 retains all earlier trades as personal
history and checkpoints the new scope on corporate executions.

Build 3662168 `code.ccp` (SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`) passes the
corporation flag as argument eight of `PlaceBuyOrder` in `marketsvc.MarketQuote.BuyStuff` and argument three of
`BuyMultipleItems` in `MarketQuote.BuyMulti`. The Wallet's `marketSvc.Market.GetCorpMarketTransactions` consumes an
iterable of dictionaries and reads `accountID`, `buyerAccountID`, `buyerID`, and `sellerID`.
`marketTransactionsPanel.MarketTransaction` uses `keyID` to display the wallet division. The pinned corporation
transactions panel offers the combined division filter to accountants and only lists divisions the trader can access.
EVE.js revision
`261108.1`, `server/src/services/market/marketProxyService.js` (SHA-256
`f457cb1b181ceb570a5fa346c718d71a7ce7f2546a8ce175b`), corroborates the wallet authority, division, and ownership
on the Multibuy order event. [EVE University corporation roles](https://wiki.eveuniversity.org/Managing_corporation_members) ·
[CCP corporation orders and deliveries](https://support.eveonline.com/hc/en-us/articles/203280351-Corporation-Orders-and-Market-Deliveries) ·
[CCP corporation wallets](https://support.eveonline.com/hc/en-us/articles/203209582-Corporation-Wallet-and-Corporation-Taxes)

### Automated validation

The exact market filters were `NativeCorporationPurchasesUseTheSelectedDivisionAndMarketDeliveriesAcrossCheckpoint`,
`CorporationPurchasesRequireTraderAndRollBackTheWholeBatch`, and `Version238TradesRemainPersonalAfterCorporationMarketUpgrade`.
The combined exact selection also covered Market Deliveries pickup, office asset search, remote science, and courier cargo
scanning. All 15 cases passed. The build took 5.90 seconds with zero warnings or errors, and the test runner took 15.84 seconds.

The affected selection covered the market, corporation wallets and hangars, contracts, industry, information modules, and
world initialization and migration. All 406 cases passed in 149.84 seconds. The broader run also verified the corrected
market information-dialog assertion against the existing order-quantity validation. Both reports are under
`artifacts/feature-tests/results/`, with run directories `4e6332e06abc4e9cb2465920dcc7e056` and `5f70887a5eb348d3a0d0184b5b156e2a`.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Buy a single item and a Multibuy basket through the second corporation wallet division. Check the Wallet and the seller
  station's Market Deliveries folder.

## Immediate corporation market sales

Native Sell This Item and Multisell can fill existing market bids at an NPC station and credit the selected
corporation wallet division. The actor needs Trader and withdrawal access for the wallet division. Goods may come
from the pilot's Item Hangar or a corporation office division at the station. A sale from a corporation office also
requires that division's location-specific take authority. Unsold units stay in their original hangar. Remote sales
use the same Marketing range as personal station sales.

The resident transaction commits custody, volume, and wallet entries together. The gross proceeds and transaction tax
appear as separate entries in the selected wallet journal. The division's market history records the sale with the pilot
who placed it and the buyer, while any personal buyer gets their item and ordinary market receipt. The existing
corporate execution fields carry the receipt through checkpoint without a schema change. Resting corporation orders
and corporation PLEX sales are outside this implementation.

Build 3662168 `code.ccp` (SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`) forwards
`(itemList, useCorp, duration, expectedBrokersFee)` from `marketsvc.MarketQuote.SellMulti` to `PlaceMultiSellOrder`.
The Wallet tests `accountID == buyerAccountID` to classify a purchase and uses the corresponding actor field.
Corporation sell receipts use the selling division for `accountID`, zero for the undisclosed buyer account, and the
placing character for `sellerID`.
EVE.js revision `261108.1` `marketProxyService.js` (SHA-256
`f457cb1b181ceb570a5fa346c718d71a7ce7f2546a8ce175b`) confirms the wallet division and station office custody checks.
[CCP corporation roles](https://support.eveonline.com/hc/en-us/articles/203217712-Roles-Listing) ·
[EVE University tax](https://wiki.eveuniversity.org/Tax)

### Automated validation

The five cases selected by the exact methods
`NativeCorporationSaleCreditsTheDivisionAndPreservesTheUnsoldStockAcrossCheckpoint`,
`CorporationSaleEnforcesSourcePermissionsAndRollsBackTheWholeBatch`, and
`CorporationSaleFillsAPersonalBidAndDeliversToTheBuyerHangar` passed. They cover both native checkbox types,
partial NPC fills, player bids, wallet journal and transaction history on the master and second divisions,
permission failures, rollback and checkpoint reopen. The integrated exact selection passed all 12 cases in
15.68 seconds after an 11.95-second build with zero warnings or errors. See
`artifacts/feature-tests/results/49fc5bd845c346dfb3398758369412c6/tests.trx`.

The broader selection passed 658 of 659 cases in 254.80 seconds. The remaining test failed with a locked world
owner file during teardown. The same failure occurred with the prior market code. The replacement resident test
uses an underfunded basket that can pay for its first item, checks rollback of both stock entries, goods, wallet,
and history, then funds the retry and checks both receipts after checkpoint reopen. The repaired exact case passed
in 7.24 seconds. The broader and repaired exact reports use run directories `d721dead277c400ca7b9eac97c076319`
and `c129fe92082447feb82e5bb295301b80` under `artifacts/feature-tests/results/`.
The final targeted rerun passed all 22 cases in 19.18 seconds, including the four new features, corporate purchases,
and adjacent regional and wire market cases. Its run directory is `0380b2c3167c4cddb6da12d06bee17b3`.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Sell part of a stack from a corporation office through the second wallet division. Check the remaining stack,
  the division's transaction receipt, and both wallet journal entries.

## PLEX Vault transaction history

Each successful physical PLEX deposit, inventory withdrawal, or market withdrawal adds one account history row alongside
the inventory and vault balance changes. Wallet Transactions shows the latest 2,000 entries across all pilots on the account.
Details include the recorded pilot, the signed transfer, timestamp, and resulting balance. Wallet Overview uses the same
window for its categorized income, expenses, counts, and earliest transaction date. A market withdrawal records the move
out of the vault, with order settlement recorded by the existing market service. Schema 237 preserves older balances and
starts the ledger with the next transfer. The checkpoint retains the complete ledger.
[Vault-to-vault direct trades](inventory.md#plex-vault-offers-in-direct-trades) record both sides and their counterparties.

Build **3662168** `plex/client/message_bus/request_messenger.pyj` calls `GetAllLoggedForUser`, `GetLog`, and `GetStatistics`
on `eve_public.plex.vault.transaction.api`. The pinned `requests_pb2.pyj`, `invoice_pb2.pyj`, and localization descriptors
define the identifier, invoice oneof, and formatted message parameters. Pinned English localization identifies Inventory
**1021278**, Trading **1021780**, and the movement summaries **1021300** and **1021301**. Their `characterID` parameter
resolves the acting pilot through the client, including in exported rows. The authenticated account owns every read.
Unknown and foreign entry IDs both return the native unavailable response.

The stock `code.ccp` SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. EVE.js **261108.1**
`plexVaultLogState.js` (SHA-256 `bf0c8b1770a374f260c7668ba4df26a30ab58cb31a89f3a980e987a4c4676cc5`) and
`plexVaultGatewayService.js` (SHA-256 `344df02d6756b1771fa62af7976cadcc71a7af1533266bd6fb48a2c80d05cb0d`) provide the
reference response shapes and 2,000-entry window.
[CCP PLEX Vault Logs](https://support.eveonline.com/hc/en-us/articles/115003168285-PLEX-Vault) ·
[CCP Catalyst notes](https://www.eveonline.com/news/view/catalyst-expansion-notes) ·
[EVE University PLEX Vault](https://wiki.eveuniversity.org/PLEX_Vault)

**Automated validation.** The integrated exact selection passed nine cases in 13.33 seconds. The two PLEX history cases
exercise the gateway list, details, and statistics calls across two pilots on one account, foreign and unauthenticated
requests, rejected movements, checkpoint reopen, and migration from schema 236.
The affected market, gateway, fleet, industry, combat, and persistence selection passed 292 cases in 122.42 seconds.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Deposit PLEX on one pilot and withdraw it on another pilot on the same account. Check both
rows and the income and expense totals in Wallet → PLEX.

## Account PLEX Vault and market sale

The vault is shared by pilots on an account. `invbroker.DepositPlexToVault` moves whole units of physical PLEX **44992**
from an owned stack in an NPC station hangar, a current docked Upwell hangar, or the active ship's cargo. Withdrawals
deliver to the current docked Item Hangar or active ship's cargo, checking ownership, location, quantity, and cargo capacity.
The inventory mutation and account balance commit together in the resident world. Save version 236 initializes existing
accounts at zero and uses the account and inventory checkpoint projections to retain both sides of each transfer.

The public gateway serves `BalanceRequest` from the authenticated account in hundredths of a PLEX and publishes balance
changes to that account's notice stream. Build **3662168** `vgs/client/vgsClient.pyj`, `VgsClient.get_plex_account_balance`
at offset 12, passes the single currency code `PLX` to `vaultManager.get_account_balance` and returns the numeric result.
Eden serves this MachoNet read in whole PLEX from the authenticated account, including during character selection.
EVE.js 261108.1 `account/vaultManagerService.js` (SHA-256 prefix `36b1ee401322`) confirms the scalar reply.
Build **3662168** `invControllers.pyj`, `inventory/plexVault.pyj` and
`market/sellMulti.pyj` use `InventoryToVault`, `VaultToInventory` and `VaultToMarket`. The stock listeners in
`vgs/common/listeners.pyj` register after the broker replies, so the session queues the matching reference in a later
`OnPlexDeposited`, `OnPlexItemAddedToInventory`, `OnPlexDepositFailed` or `OnPlexWithdrawFailed` notification.
`marketsvc.pyj` sends `PlacePlexSellOrder` with one sell entry and uses the ordinary quote fields for `ModifyPlexCharOrder`.

**Sell PLEX** withdraws to the current docked location and submits to Eden's regional PLEX book where the market service is
available, with normal settlement, taxes and expiry. Build 3662168's packaged `global_plex_market_experiment_enabled` flag
defaults to false. Eden follows the regional physical-delivery workflow, with transfers between purchased stacks and the
vault available from inventory. The hosted [New Eden Store](characters.md#timed-omega-and-multiple-character-training)
spends vault balances. See [PLEX Vault transaction history](#plex-vault-transaction-history).

The stock `code.ccp` SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
EVE.js **261108.1** `invBroker/plexVault.js` (SHA-256 `10a36dd41c2645b56e3ee017f4baec29f75e4642f87750ddbb81a95ee8b21c46`)
and `marketProxyService.js` (SHA-256 `f457cb1b181ceb570a5fa346c718d71a7ce7b84b8734c88cee7f2546a8ce175b`) provide the
reference transfer and sale wire shapes.
[EVE University PLEX Vault](https://wiki.eveuniversity.org/PLEX_Vault) ·
[CCP PLEX Vault](https://support.eveonline.com/hc/en-us/articles/115003168285-PLEX-Vault) ·
[CCP Global PLEX Market](https://www.eveonline.com/news/view/global-plex-market-now-live)

**Automated validation.** The shared exact filter passed all 10 new cases in 13.74 seconds, including all three
`PlexVaultTests` cases. The cases check stock transfer and sale signatures, acknowledgement after the reference, failed
transfers, gateway account isolation and balance updates, repricing, checkpoint reopen, and migration from version 235.
The affected market, gateway, home station, contacts, combat, and persistence selection passed 268 cases in 112.87 seconds.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Move part of a PLEX stack into the vault and use Sell PLEX from an NPC station.

## Ranged personal buy orders

Personal buy listings at NPC stations support station, solar-system, 1–5, 10, 20, 30 and 40 jumps, and region fulfillment
ranges. A pilot docked at the order's station can select any range. Procurement governs remote placement, and Visibility
limits the fulfillment range of an order placed remotely. Matching stays within the origin region and uses the pinned
stargate graph for finite distances. See [Ranged immediate market purchases](#ranged-immediate-market-purchases).

An incoming ranged bid can fill from existing asks within reach. A later sale can fill a bid from another station within
its range. Both paths deliver goods to the seller's station and record that location in the wallet history. Buy orders
retain their origin, range, residual volume, escrow and expiration. Repricing preserves the selected range and checks it
with the other quoted order fields. Schema 234 brings forward existing orders with station fulfillment range.

Build **3662168** `buyThisTypeWindow.pyj` lists the range values and `marketutil/skilllimits.pyj` maps Visibility to `vis`.
The stock `code.ccp` SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
EVE.js **261108.1** `marketRules.js` supplies the same choices and `marketProxyService.js` matches in-range asks and
delivers purchases at the source station. [EVE University Visibility](https://wiki.eveuniversity.org/Skills:Trade#Visibility) ·
[CCP brokerage rules](https://support.eveonline.com/hc/en-us/articles/203218932-Buy-and-Sell-Orders)

**Automated validation.** The three exact `RangedMarketTests` cases passed in a 13-case run that took 16.09 seconds.
They cover filling from the seller's station, checkpoint round-trip and repricing, Visibility on a remote order, and
upgrading version 233 orders to the station range. The affected market, calendar, mail, structure, electronic warfare,
and persistence selection passed 275 cases in 121.84 seconds. `PersonalMarketRulesTests` passed five in 2.38 seconds.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Place a one-jump buy order and sell to it from a neighboring system. Confirm delivery
at the seller's station and check the order's remaining escrow.

## Ranged immediate market purchases

Advanced buy requests with duration **Immediate** can match asks at NPC market stations within the selected station,
solar-system, jump, or regional range. The selected NPC station anchors the range and must be in the pilot's current
region. Immediate buys use the existing regional purchase authorization. Procurement and Visibility apply to placing
remote listings. Both personal and corporation-funded buys match eligible asks in price and time order. Each fill
delivers at its selling station, into the pilot's Item Hangar or the corporation's Market Deliveries, and uses that
station and system in the completion notification. The buyer pays only for fills, with no escrow or broker fee.

Build **3662168** `buyThisTypeWindow.py` lines 111–143, 243–264, and 648–703 sends the chosen range and minimum with
duration zero. `marketsvc.py` lines 257–269 forwards all nine arguments. The minimum must be between one and the
entered quantity. The client uses it in its best-ask preview. Settlement uses the existing rule that applies the
submitted minimum to a resting bid, so an immediate purchase may cross smaller eligible asks. EVE.js **261108.1**
`marketProxyService.js` lines 5486–5566, 5620–5630, and 7000–7048 follows the same distinction (SHA-256 prefix
`f457cb1b181c`). `marketTopology.js` lines 215–258 (`9323d4c4cbe1`) checks the range from the selected station.
The pinned `code.ccp` archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
[CCP brokerage rules](https://support.eveonline.com/hc/en-us/articles/203218932-Buy-and-Sell-Orders) ·
[EVE University Procurement](https://wiki.eveuniversity.org/Skills:Trade#Procurement)

**Automated validation.** `NativeImmediateRangedPurchasesFillInPriceOrderAndDeliverAtEachStation` and
`NativeImmediateRangedCorporationPurchaseUsesTheSelectedDivisionAndSellerStation` passed all five cases in
21.62 seconds. Coverage includes range boundaries, price ordering, per-fill system IDs, personal and corporation
deliveries, invalid ranges and minimums, a partial buy with no resting bid, and rollback when funds run short partway
through matching. The first build exposed existing consumers of the market result's anchor location. The result now
retains the anchor and carries each fill's geography alongside it. Both Python policy suites (8 catalog and 9 formatting
tests), catalog runtime policy, .NET style, scoped CSharpier, line width, and documentation link checks passed. The final
solution build took 15.17 seconds with zero warnings or errors.

The broader Market namespace, PersonalAssetServiceTests, and CorporationDeliveriesTests filter passed 380 of 382 cases in
239.04 seconds. Inventory merging has used a new stack for a purchase into a full stack since `7efbc04d`. The corrected
test passed and checks both stacks, the successful purchase, and sale rollback on wallet overflow. At the starting
revision, `cb512dc5`, the resident schema audit found that `SavedActivityRewardTick` lacked a `WorldDbContext` mapping.
The [bounty notice follow-up](combat.md#native-bounty-combat-log-notices) added the missing mapping.

The final selection passed **117 cases** in **95.30 seconds**, with zero failures or skips. It covered `MarketTests`,
`PersonalMarketTests`, `RemoteMarketTests`, `RangedMarketTests`, `RegionalMarketTests`, `CorporationMarketPurchaseTests`,
and `CorporationMarketSaleTests`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Submit a one-jump **Immediate** buy with asks in two systems. Check the wallet entries
and the delivered stacks at their selling stations.

## Procurement and Marketing at remote stations

Procurement lets pilots place a personal buy order at another NPC market station in the current region.
Marketing lets pilots list or immediately sell their own Item Hangar stacks at another NPC market station. Orders, escrow,
deliveries and returned items use the station where the order was placed or the item was sold. Each sell request uses one
station. Ship cargo remains eligible when the ship is docked at the selling station.

From the authoritative ship location the two skills allow the current station, the current system, 5 jumps, 10 jumps,
20 jumps and the current region at levels 0 to V. The four pinned Alpha grade records cap Marketing at II and omit
Procurement. Immediate purchases still use the regional purchase flow. See [ranged personal buy orders](#ranged-personal-buy-orders)
for the Visibility follow-up.

In build **3662168**, `marketutil/skilllimits.pyj` uses **16598** (Marketing) and **16594** (Procurement) for `ask` and `bid`
with `JUMPS_PER_SKILL_LEVEL`. `marketsvc.pyj` forwards the selected station and range from `BuyStuff` to `PlaceBuyOrder`,
and item station IDs from `SellMulti` to `PlaceMultiSellOrder`. The stock `code.ccp` SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. EVE.js **261108.1** `marketProxyService.js`
(SHA-256 `f457cb1b181ceb570a5fa346c718d71a7ce7b84b8734c88cee7f2546a8ce175b`) also validates Procurement for
resting buy orders and Marketing for sell requests. [EVE University trade skills](https://wiki.eveuniversity.org/Skills:Trade#Procurement) ·
[CCP brokerage rules](https://support.eveonline.com/hc/en-us/articles/203218932-Buy-and-Sell-Orders)

**Automated validation.** `ProcurementPlacesNativeBuyOrderAndDeliversAtTheOriginStation` and
`MarketingSellsOnlyOwnedHangarStockAtTheRemoteStation` passed three cases in 8.50 seconds. The affected selection passed
85 tests in 34 seconds across `RemoteOrderManagementTests`, `RemoteMarketTests`, `PersonalMarketRulesTests`,
`PersonalMarketTests`, `StandardMarketTests` and `NpcRestingOrderTests`. Cases exercise exact origin delivery, clone-grade
limits, range and region checks, rejection of cargo from an undocked ship, and both immediate sales and listings.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Use a nearby station's remote buy and sell controls, then confirm delivery at the order station.

## Remote personal order management

Pilots can reprice their own NPC-station buy and sell orders across the current region. Without effective Daytrading,
the pilot must be docked at the order's station. Levels I through V allow the same system, 5 jumps, 10 jumps, 20 jumps,
and anywhere in the region respectively. The resident world reads the ship's current system or docked location, the
pilot's clone grade and trained skill, and the pinned stargate graph. Alpha pilots use the station limit.

The owner can cancel from another region. Cancellation validates the order's saved region from the native request and
returns remaining sell inventory to the originating station or refunds buy escrow. The five-minute reprice delay, stale
quote checks, relist fees, price priority and owner notifications use the existing settlement transaction.

In build **3662168**, `marketutil/skilllimits.pyj` reads Daytrading **16595** and supplies the `mod` range from
`JUMPS_PER_SKILL_LEVEL`. `market/quote.pyj` sends the order's region for cancellation. `marketsvc.pyj` uses the existing
`CancelCharOrder` and `ModifyCharOrder` shapes. The stock archive SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. EVE.js **261108.1**
`marketProxyService.js` (SHA-256 `f457cb1b181ceb570a5fa346c718d71a7ce7b84b8734c88cee7f2546a8ce175b`)
also applies Daytrading to repricing and authorizes cancellation with the saved owner's order.
[EVE University trade skills](https://wiki.eveuniversity.org/Skills:Trade#Daytrading) ·
[CCP brokerage rules](https://support.eveonline.com/hc/en-us/articles/203218932-Buy-and-Sell-Orders)

**Automated validation.** `NativeModificationUsesEffectiveDaytradingAndCurrentSystem` and
`NativeCancellationFromAnotherRegionRestoresInventoryAndEscrowOnce` passed in 0.90 seconds of combined case time.
They cover clone grade, same-system and gate range, cross-region limits, order ownership, returned assets, wallet escrow,
owner notifications and checkpoint reopen.

The milestone's affected market, fitting, ammunition, map, NPC population, Incursion, and wreck selections passed
295 tests in 127.50 seconds. Two test methods were excluded from this run after their failures reproduced on `d958de15`.
`ModuleAndBrainReadsShareTheCommittedGraphAndReturnIndependentAttributes` measured 10 warm SQL commands with a limit
of nine. The resident pirate case in `KillRewardsUseRoleAndActualCorporation` expected an immediate payout.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Reprice from a nearby system with Daytrading, then cancel an order while in another region.

## Browsing industry facilities from any station

`facilityManager.GetFacilities` now resolves the browsing region from the pilot's in-space system or dock location.
Pilots docked at an NPC station without a factory or laboratory can browse available facilities in their region.
The inventory-location and job installation calls still enforce their own facility, access and docking rules.

Inert inspection of build **3662168** `code.ccp` (SHA-256 `849e408861af5d85bd09d69e440d97fe06d021f306530b4abbe328180df57e31`)
showed that `facilitySvc.pyj` calls `GetFacilities()` without a station argument and keys the list by session region.
Local EVE.js 261108.1 `industryStaticData.js` (SHA-256 `19d0d5692f68d6e19570174f79ac2b81feec24b2305d93dab19f7a90d0f1b567`)
also lists facilities from the session region without requiring the current station to provide industry.
See [CCP's Industry UI notes](https://www.eveonline.com/news/view/industry-ui), the
[YC119.1 fix for current-location limits](https://www.eveonline.com/news/view/patch-notes-for-yc119.1-release), and
[EVE University's Industry guide](https://wiki.eveuniversity.org/Industry#Industry_window).

### Automated validation

`IndustryFacilityLookupTests.RegionalFacilityBrowserWorksFromAnNpcStationWithoutIndustry` reproduced the native call
failure and passed after the fix in 17.27 seconds of test command time. It checks the facility row and product list,
local and remote inventory-location rejections, and zero world SQL during browsing. The combined facility lookup,
manufacturing, production catalog facility list and reactor family filters passed 34 cases in 46.03 seconds.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

Open the Industry window from the Neocom while docked at an NPC station without a factory or lab and inspect the
Facilities tab for other stations in the region.

## Regional market location while docked at Upwell structures

Resident order books, system and region best asks, and regional price history now use the docked structure's actual
system and region. Immediate purchase validation uses the same location. Station best asks return an empty summary
when the pilot is docked at an Upwell structure because Eden currently stores orders at NPC stations. This prevents
old NPC station asks from resurfacing through the summary cache even for a structure in the same system.

Inert inspection of build 3662168 `code.ccp` (SHA-256 `849e408861af5d85bd09d69e440d97fe06d021f306530b4abbe328180df57e31`)
confirmed the related market calls and location fields in `eve/client/script/ui/services/marketsvc.pyj`.
Local EVE.js 261108.1 `marketProxyService.js` (SHA-256 `f457cb1b181ceb570a5fa346c718d71a7ce7b84b8734c88cee7f2546a8ce175b`)
uses the session region for type books and region bests, the current system for system asks, and the station or structure
for location-scoped asks. The native regional context and activity are also described by
[CCP's Trading for Profit guide](https://www.eveonline.com/news/view/eve-academy-trading-for-profit) and
[EVE University’s Upwell structure guide](https://wiki.eveuniversity.org/Upwell_structure).

### Automated validation

The exact `StandardMarketTests.StructureDockingUsesCurrentMarketRegionSystemAndHistory` filter reproduced the wrong
book in both market paths before the fix. The final two cases passed in 16.95 seconds of test command time. The
`StandardMarketTests`, `RemoteMarketTests`, `ResidentMarketHistoryTests` and `MarketSummaryPerformanceTests` filters
passed 59 cases in 26.30 seconds, including warmed cache behavior. A broader run passed 83 of 84 cases. The
`RegionalMarketTests.FailedPaymentRollsBackStockGoodsAndHistoryAndRetrySettlesOnce` fixture failed while removing its
locked `world.sqlite.owner` file on both this change and the unchanged `89065bd6` baseline.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

Open the market after docking at an Upwell structure in another region and compare regional orders and price history
with the NPC station market in that region.

## Star map Industry filters, November 20, 2026

The native Industry menu shows starts over the last 24 hours for all jobs and for manufacturing,
time efficiency research, material efficiency research, copying and invention. Installed reactions also
contribute to the all-jobs total. The map counts each start once regardless of runs, and keeps the start
through delivery or cancellation until it expires. Player and bot starts share the same resident job
index, including bot work in offscreen systems and jobs installed at structures. Eden counts committed
records and rebuilds the recent window from the saved job rows on reopen. Existing saves can therefore
show recent work immediately after updating.

All six cost overlays show Eden's configured system index. Per-system overrides and the saved default
match the system rates used for paid installation by players and bots. Eden applies this rate across
manufacturing, both research activities, copying, invention and reactions. Free-service worlds show
zero. Job activity affects the start counts. Pricing continues to follow the saved economy policy.

Pinned build 3662168's `mapFilterJobs24Hours.pyj` calls `map.GetIndustryJobsOverLast24Hours` with None
for all activities and IDs 1, 3, 4, 5 or 8 for the five specialized overlays. The call also accepts the
legacy zero selector and reaction ID 9. Its native rowset uses `solarSystemID` and `noOfJobs`.
`mapFilterCostIndex.pyj` calls `map.GetIndustryCostModifier` with IDs 1, 3, 4, 5, 8 or 9 and consumes
a known-space system-ID dictionary of fractional indices. The tooltip multiplies the index by 100.
Both calls use the existing selected-character router and ordinary Blue serialization.

The staged client archive inspected for these calls has SHA-256
`238ef5811fcecd77db8ecdb8f143f0e74bbd337d225a2582ed25132def900d8c`. The local evejs 261108.1
`mapService.js` (SHA-256 `6c06a8e47c57e514381da2d0b35cc7aad6fbf39c3da480fa6d2b1baa90fafbb1`)
and `industrySystemCostIndex.js` (SHA-256 `aac9a2d045a07438405a83a3bb47dbfdcb57b78d2239a3fa202a9f851e6534d1`)
confirmed the two wire shapes and offered a comparable configured-index policy. The gameplay reference
describes the role of system costs in choosing a facility. [EVE University Industry](https://wiki.eveuniversity.org/Industry)
[CCP's industry installation cost reference](https://www.eveonline.com/news/view/industry-3rd-party-developers)

### Automated validation

The exact development filter
`FullyQualifiedName=Eden.Protocol.Tests.Maps.IndustryMapTests.InstalledJobCountsOnceAfterCommitAndSurvivesCancellationAndRestartUntilExpiry`
passed in 6.98 seconds of test command time. It checks rollback, one count for a multi-run install,
cancellation, reopen and expiry at exactly 24 hours. Warmed reads use zero SQL commands, connections
and fitting calculations.

On base `002e999d`, tool and solution restore took 0.19 and 0.93 seconds. The solution built
in 24.44 seconds with zero warnings and errors. The focused run passed 183 tests in 320.75 seconds
of command time with zero failures and two opt-in installed-catalog tests skipped. Native replies
covered all six cost requests, the activity selectors, default and overridden rates, and startup
calls from docked and in-space sessions. Offscreen factory and Athanor reaction scenarios verified
bot starts after checkpoint reopen.

The filter used these `FullyQualifiedName~` clauses joined by `|`.

```text
Eden.Protocol.Tests.Maps, Eden.Protocol.Tests.Industry,
ManufacturingValidatesQuoteAndFundsThenPersistsPaidJobWithoutCancellationRefund,
PriceInputsRoundTripThroughNativeReplyAndSavedWorld,
NativeInstallAcceptsThePricedQuoteAndNotifiesWalletAndJobChanges,
FreshEconomySavesExplicitInputsWhileExistingWorldRejectsCreationOverrides,
UnobservedMinerAndPaidFactoryPauseAndResumeAcrossRestart,
BotMinesAnOwnedFractureAndHaulsReprocessedFeedForOnePaidReaction
```

Both Python policy suites passed all 17 cases in 1.89 seconds combined. Style, CSharpier and the
140-character width check passed in 33.87 seconds. Git whitespace and documentation-link checks passed.

After integrating the offscreen mining scheduler change from `ecb980ec`, the solution rebuilt in
23.44 seconds with zero warnings and errors. The focused integration run passed all 47 cases in
24.73 seconds. It selected `Eden.Protocol.Tests.Maps`, `ScienceJobTests`, `ReactionJobTests`,
`UnobservedMinerAndPaidFactoryPauseAndResumeAcrossRestart` and
`BotMinesAnOwnedFractureAndHaulsReprocessedFeedForOnePaidReaction` using the same filter syntax.
Both policy suites, formatting verification (31.03 seconds) and Git whitespace checks passed again.

### Live acceptance

Not performed. Agent client testing is disabled.

### Optional maintainer checks

Start a job on the updated host and check its system in the all-jobs and matching activity overlays.
Open a cost overlay and compare the tooltip with that system's configured index.

## Standard market preparation during bot jobs

On build 3662168 at revision `2628decf`, a mining `Prepare` job in The Forge held the world owner for 23.87 seconds
and allocated 32.49 GiB. The next measured player tick spent 23.72 seconds waiting for that owner. A private replay
used the incident checkpoint and the same market snapshot, with The Forge's Standard orders and station markers reset.
A single skillbook quote returned six offers after attempting to seed all 374,083 regional orders. Allocation samples
attributed virtually all managed allocation to `SeedStandardRegion`. Its per-station LINQ queries repeatedly enumerated
the growing set of private market rows and allocated expression interpreter frames, boxed keys and temporary arrays.

Standard quotes and matching now load only the requested types across the region. Region coverage keeps ranged bids
eligible. Docked bot preparation validates and indexes the immutable snapshot before entering the world owner. A bot
trade commits its type markers with the stock and uses world schema 218 to checkpoint them. Full regional summaries
use one indexed pass over saved stock and skip types already imported for the snapshot. They also honor complete
station markers written by earlier builds. Failed orders leave the stock and type marker private to the attempted
transaction. Checkpoint reopen and a later full summary preserve local depletion.

The market behavior reference was EVE.js `doc/MARKET_SETUP.md` and UniWiki's station sale flow. Eden uses its own
captured regional orders and pinned catalog. [UniWiki mining and ore sales](https://wiki.eveuniversity.org/Mining)

### Automated validation

The matched Forge quote returned the same six offers. Quote and commit under the owner fell from 82.44 seconds
and 32.89 GiB allocated to 111 ms and 193 KiB allocated with the snapshot prepared outside the owner. A separate
75-second scheduler replay used the incident save with a cold Standard market. It reached 797 scheduled bots,
completed 14,675 actions with zero failures and ended with zero jobs due. Peak sampled queue age was 2.36 seconds
during cold startup. The save had 6,000 enabled bots, with admission still underway at the end of this short run.
Replay evidence is under `artifacts/bot-prepare-20261122/`.

The focused filter for `StandardMarketTests`, `TrafficPreparationTests`, `CapsuleerAmmunitionSupplyTests` and
`WorldMigrationTests` passed all 91 tests in 145.05 seconds. The solution built with zero warnings or errors
in 32.42 seconds. Catalog setup and formatting policy tests passed 17 cases.

### Live acceptance

Not performed. Agent client testing is disabled.

### Optional maintainer checks

None.

## Standard live order market and unified economy settings (November 16, 2026)

The administration **Economy & market** section replaces the separate Economy and Development supply cards.
Standard, Progressive, Testing, NPC-only and Custom presets share one selector, with explanations and relevant
stock/price controls. Existing mixed settings remain Custom; presets preserve unrelated economic policies and
initial-wallet grants. The Standard option reports snapshot capture time and admitted/excluded coverage.

Standard uses `tools/Import-LiveMarket.py` and a separate `market-orders/` runtime artifact beside the saved world.
The importer reads an [EVE Ref full public order snapshot](https://docs.everef.net/datasets/market-orders.html),
which preserves public ESI order fields. It retains individual orders and price levels, original supported station
locations, buy/sell sides, remaining and entered quantities, prices, issue dates, durations, minimum volumes and
buy ranges. Compatible published market types are eligible without progression, blueprint-tech or player-input
supply restrictions. Unsupported types and locations, expired rows and unsupported numeric values are counted
with explicit exclusion reasons. No order is relocated to a regional hub. Public data omits trader identity;
local station corporations supply the counterparties. Player structures and private orders are outside this import.

The local automated import captured **1,470,856 compatible orders across 38 regions**, source timestamp
**2026-11-17 03:16:15 UTC** (November 16 in the maintainer's local time). It excluded 27,190 unsupported-item rows,
106,863 unsupported-location rows, 617 location mismatches and 100 expired rows. This runtime payload is excluded
from Git and has not been deployed to another server or activated in the existing local save.

Regional immutable files are checksummed and catalog-fingerprinted. Failed exports preserve the prior manifest.
Servers hold their current snapshot until restart. Resident transactions seed a region once, retain independent
live-order source identities and preserve local execution identities across newer captures. A checkpointed station
capture marker prevents consumed orders from refilling on restart or repeated reads. Newer captures replace stock
once and retire removed orders. Imported asks and bids deplete, preserve price/time priority and expire at their
original deadlines. Minimum volumes allow the final smaller remainder; station, system, jump and region buy ranges
are enforced against the shared pinned stargate graph. No live network requests or SQL gameplay implementation
were added. Standard reads and player trades require the resident world owner; checkpoint projection carries the
new metadata and station markers through world schema **184**.

The existing native `blue.DBRow` order descriptor remains unchanged. `range`, `minVolume` and `duration` now carry
explicit typed order values, with the prior station/one/year defaults for existing modes. Inert inspection of build
**3662168** `marketutil/const.pyj` confirmed `rangeStation=-1`, `rangeSolarSystem=0` and `rangeRegion=32767`;
extracted bytecode SHA-256 `BC513BAF70D72532CD4152D1D63C1C98CE29421AA1E6E2566E39CF19337A156B`.
No game process or interactive acceptance was used.

References consulted November 16, 2026: [EVE University trading](https://wiki.eveuniversity.org/Trading),
[CCP market pagination](https://developers.eveonline.com/docs/services/esi/pagination/x-pages/) and
[EVE Ref's dataset format](https://docs.everef.net/datasets/market-orders.html). Local evejs
`server/src/services/market/marketRules.js` was inspected as a behavioral reference
(SHA-256 `3891FEDB315D5FF92E841F85458D3362F7631894E2000D2F8F658A40A145905D`;
checkout revision metadata unavailable). No reference implementation code was copied.

**Automated validation:** Tool and solution restore passed. The final incremental solution build passed with
zero warnings/errors in **0.70 seconds**. The affected filter below passed **384 tests**, with **one disabled browser
acceptance test skipped**, in **95.19 seconds** (feature build **1.19 seconds**). Both Python policy suites passed
(**8 catalog setup**, **9 formatting**) and all **4 offline importer checks** passed. Formatting verification,
140-column coverage, documentation anchors, UTF-8, final-newline, trailing-whitespace and diff checks passed.

Initial exact filters covered preset persistence, checkpointed depth matching and the unified component. One
broader run was interrupted after finding a missing admin-host dependency registration; the registration was
corrected and the exact authenticated settings-page check passed. Another affected run was interrupted when two
existing SQL-trigger rollback fixtures failed. Both failures reproduced on unchanged baseline **89d8be84** in a
separate clean checkout (**2/2 failed**, **7.21 seconds**); that checkout was removed after verification. They remain
excluded from the final affected filter: `NpcRestingOrderTests.MaintenanceUsesPricePriorityAndRejectsDuplicateConsumptionAfterRollback`
leaves its deliberate settlement trigger in place under resident semantics, and
`RegionalMarketTests.FailedPaymentRollsBackStockGoodsAndHistoryAndRetrySettlesOnce` fails with a retained world-owner
file during fixture disposal. Neither baseline fixture was changed as part of this market preset implementation.

The 2,500-order warmed scenario asserts zero SQL commands, connections and fitting calculations across reads,
depletion and immediate same-tick summaries. The new resident tests cover failed purchase/sale unchanged state,
multiple live price levels, source identity, minimum volumes, buy-range boundaries, expiry, corrupt regional data,
new capture replacement and checkpoint reopen without replenishment. Offline importer checks cover sides, exact
prices/quantities, range translation, exclusion reasons and preservation of the old manifest on failure.
No full .NET suite was requested or run. Cold first access seeds the region; latency for the complete live-size
regional payload and native rendering remain unverified.

```text
(FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~Eden.Protocol.Tests.Administration.AdministrationTests|FullyQualifiedName~Eden.Protocol.Tests.Administration.AdministrationComponentTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldConfigurationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.DetachedCheckpointTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.IncrementalCheckpointTests|FullyQualifiedName~Eden.Protocol.Tests.Economy.EconomicLifecycleTests)&FullyQualifiedName!~MaintenanceUsesPricePriorityAndRejectsDuplicateConsumptionAfterRollback&FullyQualifiedName!~FailedPaymentRollsBackStockGoodsAndHistoryAndRetrySettlesOnce
```

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** After installing the snapshot beside the intended server world, select Standard
and restart; inspect a regional multi-price book and trade a small quantity from the native market window.

See [market-preset setup and refresh behavior](../world-configuration.md#market-presets).

## Container industry workflows, November 15, 2026

Personal assembled containers in the current station or structure Item Hangar now appear in
`facilityManager.GetFacilityLocations`. Blueprint owner searches and individual blueprint reads resolve
container ancestry to the facility while retaining the container ID and type. Manufacturing, science
and reaction installation accept container blueprints and selected container input/output locations.
Ship-held, nested, remote and foreign containers remain unavailable as industry locations.

Industry locations use the parent Item Hangar flag, separately from the physical contents' None,
Unlocked or Locked flags. This matters to the native `industryCommon.MatchLocation` selection and
`ItemLocationFlag`/`ItemOutputFlag` helpers. Material monitoring reads only the selected inventory's
unlocked stacks and clears its subscription when the container or password authorization becomes
unavailable. Blueprint, input and output access are checked independently at installation; locked
blueprints and locked material stacks cannot be consumed. Failed quotes, missing materials and invalid
output choices roll back all mutations. Installed blueprints cannot be withdrawn through container moves.

World version **168** adds the output location and physical output flag to industry jobs, including
resident immutable capture, checkpoint projection and reload. Existing jobs default to Item Hangar.
Delivery checks the container's current owner, facility, assembly and remaining capacity, and only
completes the job after output is committed. Research without new output requires no additional space.
A moved or full destination leaves the ready job unchanged for a later retry; duplicate delivery adds nothing.
Personal container ownership and native UI rendering remain subject to the acceptance limits below.

Inert inspection used build **3662168** archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, specifically
`industrySvc.LoadLocations`, `industryCommon.MatchLocation`, `ItemLocationFlag` and `ItemOutputFlag`.
The local EveJS package **261108.1**, targeting an older client, was compared for parent location flags
and locked-content exclusion. Its `industryRuntimeState.js` snapshot SHA-256 is
`BF6AB290BD622ED029FD8ED6E2214B4604FF874F6BECD585842FFE4EAC01D63C`; no Git revision metadata
was available and no implementation was copied. The existing Blue model codec is reused.
Gameplay references: [EVE University manufacturing](https://wiki.eveuniversity.org/Manufacturing),
[containers](https://wiki.eveuniversity.org/Containers), and
[copying from industry hangars](https://wiki.eveuniversity.org/Copying_from_Industry_Hangars).

**Automated validation.** The final affected run passed **263/263 cases**, with no skips, in **134.33 seconds**
including runner startup. All **12 new container regression cases** passed. Tool and solution restore passed;
the final solution build passed in **5.06 seconds** with zero warnings/errors. The Python catalog suite passed
8 cases in 1.482 seconds and the formatting-policy suite passed 9 cases in 0.019 seconds. Formatting verification
checked 2,261 files and the 140-character limit in **51.08 seconds**. Documentation links/anchors, UTF-8,
final newlines, whitespace and `git diff --check` passed.

New resident tests exercise native location and
blueprint replies, monitor notifications, manufacturing and copying, password/session changes,
locked materials and blueprints, atomic rejection, exact delivery capacity, installed-blueprint withdrawal,
version-167 migration and delivery after reopening a checkpoint. A measured install and monitor cycle
asserts no saved-world SQL commands. Initial exact filters selected
`IndustryContainerTests.IndustryDiscoversContainerBlueprintsMonitorsInputsAndDeliversToSavedContainerAfterRestart`
and `CargoContainerAssemblyTests.FittingFromAContainerSplitsTheStackAndRefreshesShipAttributes`
with the `FullyQualifiedName=Eden.Protocol.Tests.` prefix. Initial development failures exposed an overly
broad SQL assertion counting catalog reads and missing fitting-slot metadata in the test fixture; those
fixtures were corrected. The initial expanded run was deliberately stopped after **225 passes / one failure**
(226 completed cases; 2 minutes 9 seconds of completed-test time) when the version-26 migration recreated an
industry table without the new columns before market-progression reconciliation read it. The container schema
upgrade now precedes those historical reads. The exact
`FullyQualifiedName=Eden.Protocol.Tests.Industry.IndustryTests.SchemaTwentySixMigrationRetainsEveryItemAndCreatesNoJobsOrGrants`
regression passed after correction (6.63 seconds including startup), and passes in the final run.
The full .NET suite was not requested or run.

The final focused filter was:

```text
FullyQualifiedName~IndustryContainerTests|FullyQualifiedName~CargoContainerAssemblyTests|FullyQualifiedName~Eden.Protocol.Tests.Industry.IndustryTests|FullyQualifiedName~IndustryFacilityLookupTests|FullyQualifiedName~ScienceJobTests|FullyQualifiedName~ReactionJobTests|FullyQualifiedName~BulkIndustryDeliveryTests|FullyQualifiedName~ProductionInventoryTests|FullyQualifiedName~ManufacturingRulesTests|FullyQualifiedName~ScienceRulesTests|FullyQualifiedName~InventoryStackMergeTests|FullyQualifiedName~ModuleFittingTests|FullyQualifiedName~PilotFittingTests|FullyQualifiedName~FittingConstraintTests|FullyQualifiedName~InventoryOwnershipTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~TypedInventoryTests|FullyQualifiedName~TypedServiceModelsTests|FullyQualifiedName~Hosting.ServerServicesTests|FullyQualifiedName~Hosting.GameplayDependenciesTests|FullyQualifiedName~Hosting.DataModelOwnershipTests
```

Integration with main `c1205a1a` preserved both protocol-index records. The affected feature build passed
with zero warnings/errors in 11.30 seconds, and **57/57 integration cases** passed in 25.89 seconds including
runner startup. The filter was
`FullyQualifiedName~CargoContainerAssemblyTests|FullyQualifiedName~IndustryContainerTests|FullyQualifiedName~ChatMotdTests|FullyQualifiedName~Hosting.ServerServicesTests`.
The merged index links/anchors, text hygiene and `git diff --check` passed. The full .NET suite was not rerun.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Select a container blueprint in Industry, choose container inputs and
outputs, start a job and verify native selections and notifications after reconnecting.

## Job facility batch lookups, November 15, 2026

The supplied Industry job-window screenshot reported unsupported `facilityManager.GetFacilitiesByID`
while displaying a completed manufacturing job. In build **3662168**,
`eve/client/script/industry/facilitySvc.FacilityService.GetFacilities` fetches a collection of facility IDs
missing from its cache and primes every returned facility. Eden supplied single-facility and regional
browser calls but had no owner for this batch method. The new wire regression reproduced the unsupported call.

The handler accepts native lists, sets and tuples of positive facility IDs, deduplicates them, and returns
the existing named facility models as a Python list. Invalid request shapes return an ordinary validation
error; unknown facilities are omitted. A typed `IPilotIndustry.FacilitiesById` operation resolves the batch
in one resident inspection, sharing the catalog context and current economic inputs. NPC facilities can be
looked up outside the pilot's current regional browser. Structure access, destruction and active service
capabilities are checked against resident state on every read. An accessible structure retains its job
metadata when an industry service goes offline, with that activity removed from the reply.

The reference is [EVE University Industry](https://wiki.eveuniversity.org/Industry).
Inert inspection used pinned client archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
The local EveJS `facilityManagerService.js` (SHA-256 prefix `0BC9E82C23845780`, no Git metadata)
was compared for the list reply and missing-ID behavior. No implementation was copied.
The existing facility reply schema and Blue codec are reused.

**Automated validation.** All five new facility lookup cases passed in the final **220-test affected run**
(1 minute 46 seconds). See the [shared validation record](inventory.md#container-item-context-menus-november-15-2026)
for the final filter and the separately reproduced baseline session-fixture failures.
The exact initial filter was
`FullyQualifiedName=Eden.Protocol.Tests.Industry.IndustryFacilityLookupTests.JobWindowBatchPrimesRequestedFacilitiesAndStillDeliversReadyJobs`.
The regression checks serialized facility fields, manufacturing product data, duplicate and unknown IDs,
out-of-region lookup, unchanged ready-job state, actual delivery and its notification. Additional cases
cover malformed and empty batches and immediate resident structure access, offline-service and destruction
changes. New lookup tests use resident worlds; a warmed batch asserts zero saved-world SQL commands.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Reopen the completed job in the updated server's Industry window and deliver it.

## Refreshing market quotes after an immediate fill

The November 13 client log reported repeated stale-price rejections following a Venture purchase at Kihtaled VIII.
The server checkpoint recorded the first unit at 227,392.88 ISK. The same regional order had 19 units remaining at
229,098.33 ISK after the fill.

In build **3662168**, `marketsvc.OnOwnOrdersChanged` invalidates the order RPC cache, while `marketbase.OnOwnOrdersChanged`
skips visible market reloads on `Expiry`. Eden had sent `Expiry` for all immediate fills. Immediate executions now
send `Filled` to refresh the price and remaining volume. MultiBuy also receives `Expiry` for the same execution IDs
because `buyMultiFromBase.OnOwnOrdersChanged` uses those IDs to clear the pending purchases. `objectCaching` compares
the checksum in the version pair, so market book replies now include the native payload Adler-32 in place of a fixed
zero. Price limits still apply to each trade.

Inert inspection used the original build archive, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**.
EVE.js **261108.1** was checked for order-change reason handling. [CCP order matching](https://support.eveonline.com/hc/en-us/articles/203218932-Buy-and-Sell-Orders) ·
[EVE University trading guide](https://wiki.eveuniversity.org/Trading)

**Automated validation.** The targeted test reproduced the missing fill notification for both single buys and
MultiBuy. It checks a repeat purchase against the updated quote for the same finite regional order, unchanged book
checksums on repeated reads, and atomic rejection of the old quote.

**Live acceptance.** Not performed because agent client testing is disabled.

**Optional maintainer checks.** With market auto-refresh enabled, buy one Venture and then buy another from the same
listing at the updated price. Check the seller's remaining volume after each fill.

## Tech II supply audit and refinery bootstrap

The [build-3662168 audit](../tech-two-supply-audit.json) traces the admitted Tech II manufacturing catalog and the first refinery's
equipment to catalog recipes and acquisition paths. It checks material dependencies, reachable NPC suppliers, ore and ice sources,
planetary schematics, R&D fields, and racial invention skillbooks. Regenerate it from the pinned catalog with
`python tools/Audit-TechTwoSupply.py --catalog <catalog.sqlite>`. Future moon extraction, composite reactions, Mercoxit and
Fullerite sources are marked with their planned milestone. The reported closure counts describe the modeled graph and require
end-to-end gameplay verification. Missing loot, LP and other unmodeled sources are listed as unresolved.

The pinned corporate offers include the originals for the Athanor, Tatara, their reprocessing facility, Moon Drill and both
reactors, the Deep Core Mining Laser I original, and the Deep Core Mining skillbook. Eden uses the catalog base price as a fallback
for these items when the saved market snapshot lacks a sell quote. A published type, a market group and a positive corporate sell
offer are still required. The audit traces all four fuel blocks to ice and planetary commodities and the refinery and service
modules to ordinary ore and P4 planetary goods. Pirate data containers can award one racial encryption skillbook from their saved
loot seed. Eden uses one chance in twelve, with the Amarr book available from both Blood Raider and Sansha sites.

NPC sells and production unlocks exclude moon ore and materials, Mercoxit and Morphite, raw reaction gases, reaction outputs and
advanced construction components. Existing player orders and NPC buy eligibility use the ordinary market rules. The catalog has
58 moon composite formulas, eight Prismaticite formulas in the same group, and nine hybrid formulas. The four jump freighters
need both hybrid polymers and racial molecular-forged outputs through their T1 freighters. The latter require Mykoserocin,
Cytoserocin and molecular condensers. Fullerite access alone leaves those chains open.

Reference: EVE University [moon mining](https://wiki.eveuniversity.org/Moon_mining),
[reactions](https://wiki.eveuniversity.org/Reactions) and [data site rewards](https://wiki.eveuniversity.org/Data_site), and CCP
[Quantum Cores](https://support.eveonline.com/hc/en-us/articles/208289605-Structure-Management). Reviewed the local evejs
build-3396210 `moonExtractionsService.js` (SHA-256 `B1661BE2D68E60DA6F2701A46D04D807A6D050A276E96B200CEACB7589479393`)
and `industryRestrictions.js` (SHA-256 `35CE309015A6CC17368CC636AD151BE774BC5F8AAFE560AE75F910AABC0375EC`) as behavioral
references for subsequent milestones.

**Automated validation.** The exact-method filter for industrial originals, NPC material exclusion and encryption skillbook
rolls passed 11 cases in 6.07 seconds. Tool and solution restore, solution build (zero warnings/errors), both Python policy
suites (8 catalog and 9 formatting cases), format and width verification for 1,980 files, and byte-for-byte audit reproduction
passed. A follow-up filter covering the affected market, hacking, production-catalog and starter-supply checks passed
135 cases in 49 seconds. The broader follow-up, including all three starter mine-to-replacement cases, passed
138 cases in 471.98 seconds. Both follow-ups excluded the existing rollback test.
The first broader run hit a checkpoint failure in `FailedPaymentRollsBackStockGoodsAndHistoryAndRetrySettlesOnce`.
The same payment-trigger failure and retained `world.sqlite.owner` handle reproduced on the unchanged parent checkout.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None.

## Composite reaction jobs

The build-3662168 composite catalog admits the 58 published moon-material formulas. They use activity 9 in a low- or
null-security refinery with an online Standup Composite Reactor. The native facility and blueprint replies advertise
reaction outputs. Reactions have their own slot pool, skills and hull time multiplier. Install verifies the quoted materials,
duration and charge. It reserves one reusable formula and consumes recipe fuel from Item Hangar. The existing Upwell
fuel bay pays for onlining and hourly operation. Jobs pause at the saved service outage and resume when it returns.
Delivery moves the exact output to the personal hangar once and releases the formula. Reaction delivery creates no
NPC supply unlock. Fixed moon-alchemy outputs can be reprocessed to their catalog yields.

World version 149 backfills missing adjusted prices for formulas with existing catalog references. The pinned
`industry/activities/reaction.pyj` values each reaction run using the formula's adjusted price. The local evejs
`industryRestrictions.js` and `structureIndustryJobs.js` informed slot separation and suspension behavior.
See [CCP reactions](https://support.eveonline.com/hc/en-us/articles/115005405785-Reactions).

**Automated validation.** The exact composite reaction lifecycle test passed in 12.51 seconds. The final affected filter
covered ReactionJobTests, ScienceJobTests, BulkIndustryDeliveryTests, ProductionCatalogTests, StructureRulesTests,
StructureFuelRulesTests, MoonExtractionTests and ReprocessingTests. All 101 cases passed in 52.07 seconds.
Tool and solution restore, the solution build and both Python policy suites passed.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** In the native Industry window, quote and deliver a composite job at a fueled refinery.

## AutoMining the current grid

Hosts activate the bundled AutoMining package through [Eden Mods](../modding.md#automining). The pinned build-3662168
panel uses the selected-pilot `edenAutoMining` service for Start, Stop, GetStatus and SaveFilter. The session publishes
status changes with `OnEdenAutoMiningStatus`. Settings use an existing per-character setting row. The active run belongs
to the selected connection, ship and system. Departing the grid through warp, docking or translocation ends the run,
as do ship loss, disconnection and loss of targeting capability.

The controller considers published public ore contacts by surface distance, with object ID breaking ties. It checks the
fit's range, ore family, deep-core capability and loaded crystal type list, and uses the usual lock and mining cycle
paths. Native lock time, capacitor payment, yield, cargo, crystal wear and ledger rules apply. Automatic Stop settles a
cycle already due and cancels unfinished automatic cycles. Manual cycles and manually requested locks remain under pilot
control. A manually stopped module stays paused until Start, and unlocking an automation-owned target skips that rock
until Start or until the pilot requests that lock again. A full hold leaves the run waiting for space.

EveJS-Automining v1.2.27 at `0986770cbc186287e9e72c0eb2377fcf1c670c89` supplied the targeting and filter behavior
reference. The local EveJS 261108.1 mining runtime was consulted for native cargo and cycle boundaries. Eden keeps the
existing build-3662168 motion, serialization and signed mod-archive paths.
[AutoMining source](https://github.com/V0nCleef/EveJS-Automining/tree/v1.2.27) ·
[EVE University mining mechanics](https://wiki.eveuniversity.org/Mining#Mining_mechanics)

### Automated validation

Tool and solution restore passed. The solution built with zero warnings or errors in 1.74 seconds. The focused run
completed 314 cases in 2 minutes 36 seconds, with 312 passing and two failing. The two resident
`ResourceRenewalTests.OverdueRenewalUsesBatchSqlAndPreservesDepositsAcrossCheckpointAndRestart` variants counted
seven and eight SQL commands against the maximum of six. An isolated build of base commit `6056c7a4` reproduced
both counts. All five new cases passed, including two-pilot ore conservation and retargeting, exact-deadline stop,
manual control, filter isolation after reopening, and inert package composition with the pinned client archive.
The warmed pending-lock decision used zero SQL commands, connection opens or fitting calculations. Both Python
policy suites (8 and 9 tests), formatting and whitespace checks passed.

The focused filter selected `Eden.Protocol.Tests.Mining`, `MiningMissionTests`, `TargetingTests`,
`TargetLockSessionTests`, `CharacterSettingsTests`, `CharacterSettingsServiceTests`, `CharacterLogoffTests`,
`TypedFlightTests`, `ModuleBurnout`, `AutoMiningPackageTests`, `ModRuntimeTests`, `ModFoundationTests`,
`ModLauncherApiTests`, `ServerServicesTests` and `GameplayDependenciesTests` by fully qualified name substring.
The full .NET suite was not run.

### Live acceptance

Not performed; agent client testing is disabled. The pinned archive checks compile the panel without starting the game.

### Optional maintainer checks

Open AutoMining through Eden Mods, save a filter, and verify the status, beam and target change when the first rock depletes.

## AutoMining station hauling

The **Unload station** list contains NPC stations in the current system. **Save Hauling** stores that station and a
whole-number threshold from 1 to 100 percent on the selected character. The default is 95 percent. Selecting
**Keep ore on board** disables hauling. Changes saved during a trip apply to subsequent trips.

The live world uses the same ore-hold selection and capacity rules as manual mining. Reaching the threshold stops
automatic repeats after a paid cycle. A hold with ore aboard and too little room for the next eligible unit can also
trigger a trip below the threshold. The unload transaction moves only ore from the active mining destination hold into
the pilot's Item Hangar. The trip waits for an active manual mining cycle to stop before departing.

The session issues regular flight commands for warp, approach, dock, undock and return. It publishes the normal
session changes and waits for the native flight binding after undock before issuing the return order. It retains the
mining origin across trips. Manual movement during mining allows the next trip to choose a new origin, and accepted
manual navigation during hauling ends the run. Docking and transfer rejections pause the run and display the reason.
After returning, AutoMining checks for matching ore within mining range before resuming.

Hold observations, NPC-station docking, the undock position, character settings and inventory transfers use the
resident world during live sessions. SQLite receives detached checkpoint projections. The client panel is bundled as
AutoMining 1.1.0. Inert inspection of build 3662168 confirmed `GameUI.OnSessionChanged` activates the station and
inflight views, Michelle owns the ballpark, and the bundled station picker uses `carbonui.control.combo.Combo`.
Original archive SHA-256: `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`.

The fixed origin and resumed mining were compared with upstream v1.2.27 source at
`0986770cbc186287e9e72c0eb2377fcf1c670c89` and its earlier hauling release. Carbon Destiny remains the reference
for movement, and Eden retains its existing warp calculations.
[Upstream hauling](https://github.com/V0nCleef/EveJS-Automining/blob/v1.2.27/lib/hauling.js) ·
[Upstream return qualification](https://github.com/V0nCleef/EveJS-Automining/releases/tag/v1.2.23) ·
[EVE University mining](https://wiki.eveuniversity.org/Mining#Mining_mechanics) ·
[EVE University timers](https://wiki.eveuniversity.org/Timers#Session_Change_Timer) ·
[Carbon Destiny](https://github.com/carbonengine/destiny/tree/27ee40b38a563d29054b32f64c3ebc87fabaec1f)

### Automated validation

The final resident implementation built with zero warnings or errors in 6.54 seconds. The focused .NET run passed
223 cases in 2 minutes 45 seconds. Three two-trip cases exercise the threshold and the next-unit capacity boundary,
including the 100-percent setting. They verify station and space session changes, waiting for the native bind, ore and
ledger conservation, and reopened settings and inventory. Other cases cover manual navigation, a rejected transfer,
a depleted return site and resident character-setting projection and reopen. Warmed hold reads issued zero SQL commands,
opened zero connections and performed zero fit calculations. Both Python policy suites passed (8 and 9 tests).

The final filter matched these fully qualified name substrings: `MiningTests.AutoMining`,
`MiningTests.SkillPointCallWithDueMiningCycle`, `MiningMissionTests`, `AutoMiningPackageTests`,
`ModRuntimeTests`, `ModLauncherApiTests`, `FlightSessionTests`, `StationUndockTests`, `AutoNavigationTests`,
`TranslocationTests`, `PilotServicesTests`, `CharacterLogoffTests`, `CharacterSettingsTests`,
`CharacterSettingsServiceTests`, `PilotInventoryTests` and `GameplayDependenciesTests`.

### Live acceptance

Not performed; agent client testing is disabled. The pinned archive test compiles the panel without starting the game.

### Optional maintainer checks

Choose a station in the panel, then watch one unload and return cycle through the station and in-flight views.

## AutoMining approach, survey, and harvest handling

AutoMining 1.2.0 saves resource family, target order, approach, and jettison in the active character's settings.
Ore, nearest target, stationary operation, and jettison off are the defaults. Options can change while mining and
take effect on the next target selection. Finish the haul trip or stop the mod before changing options during a trip.

Approach uses the normal Destiny follow order against a visible target and stops following once it is in harvesting
and locking range. Choosing largest or smallest requires an integrated mining scanner and an online survey chipset.
The resident survey reads current quantities within 250 km and ranks visible, compatible deposits by remaining cubic
metres. Equal volumes sort by surface distance, then object ID.

Ore and ice use the native mining effect. Gas uses the native cloud-harvesting effect. Existing mining operations own
fitting, skills, range, cycle timing, target depletion, and resource-specific holds. The filter applies to ore only.

Jettison uses the saved unload threshold and takes priority over station hauling when enabled. The resident cargo
transaction uses the normal cargo container, loot rights, capacity, three-minute cooldown, and two-hour expiry. It
moves only the selected resource family from the active harvest hold and can split a stack to fit the can. The owner
receives inventory and ballpark updates at launch. Other pilots see the can on normal scene refresh. Contents and the
shared cooldown survive checkpoint and reopen.

Build 3662168 uses the native survey chipset attributes and gas harvesting effect. Original archive SHA-256:
`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. Upstream v1.2.27
(`0986770cbc186287e9e72c0eb2377fcf1c670c89`) informed the volume ordering. Carbon Destiny informed the approach
behavior. [Upstream target selection](https://github.com/V0nCleef/EveJS-Automining/blob/v1.2.27/lib/targets.js) ·
[Carbon Destiny](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp#L2549) ·
[EVE University mining](https://wiki.eveuniversity.org/Mining) ·
[EVE University ice harvesting](https://wiki.eveuniversity.org/Ice_harvesting) ·
[EVE University gas harvesting](https://wiki.eveuniversity.org/Gas_cloud_harvesting)

### Automated validation

The solution built with zero warnings or errors in 10.21 seconds. The focused .NET run passed 229 cases in
3 minutes 4 seconds, including the pinned client archive compilation, existing station hauling, native survey and
jettison calls, and the new approach, resource selection, and cooldown tests. The automated approach case reached
harvesting range and stopped after a manual navigation order. The jetcan split and expiry issued zero world SQL commands
and opened zero world SQL connections in the warmed resident tests. The catalog and formatting policy suites passed
8 and 9 Python tests respectively. Formatting verification passed.

The final filter selected `Eden.Protocol.Tests.Mining.MiningTests.`, `MiningCrystalTests`, `MiningMissionTests`,
`JettisonTests`, `InformationTests`, `AutoMiningPackageTests`, `ModRuntimeTests`, `FlightSessionTests`,
`StationUndockTests`, `AutoNavigationTests`, `CharacterSettingsTests`, `CharacterSettingsServiceTests`,
`GameplayDependenciesTests`, `PlanetaryIndustryTests`, and `PilotInventoryTests`.

### Live acceptance

Not performed. Agent client testing is disabled.

### Optional maintainer checks

Open the panel in space, save options, and check approach, survey order, and native effect display.
Jettison once and open the cargo container from the overview.

## AutoMining panel layout

A live screenshot of AutoMining 1.2.1 showed Start, Stop and Refresh Status below the window. The 1.2.2 panel
places run controls above a clipped scroll container and keeps Apply settings, Reload and Clear filter in the
footer. Searchable Available and Active lists use the same ore-group names as the filter parser. An empty selection
still allows all compatible ore. The panel uses the build-3662168 native button group, checkbox and scroll controls.

`edenAutoMining.GetStatus` supplies the supported ore groups. `SaveSettings` validates the filter, mining options and
hauling parameters, then saves all three existing character settings in one resident transaction. A previously saved
station outside the current system can be retained when applying unrelated edits. A newly selected station must belong
to the current system.

Automated validation covered 44 focused .NET cases in 21 seconds, including the pinned client archive, ore-group
reply, successful combined settings persistence across reconnects, and rejection of an invalid station without a
partial save. The inert panel test covers control placement, list filtering, add/remove, Apply settings and Reload.

The new panel's rendering and input still need a live client check at a small window size.

## AutoMining ore types and grades

AutoMining 1.2.3 uses the build 3662168 item names and type IDs for the ore picker. The list is built from positive
counts in real asteroid belts, Eden's mining mission deposits, and the mineable types in its moon composition rules.
This excludes internal group names and catalog entries without those spawn sources. The pinned belt data supplies
36 types, including base, II-Grade and III-Grade Veldspar. The older local EveJS `261108.1` mining anomaly provider
also records concrete ore type IDs from site contents (`miningAnomalyProvider.js`, SHA-256 prefix `EF6895CC753D3459`).
[EVE University ore variants](https://wiki.eveuniversity.org/Asteroids_and_ore#Ore_variants)

`GetStatus` supplies type-ID and name pairs and the selected IDs. `SaveSettings` takes an explicit list of ore type IDs,
with an empty list allowing all compatible ore. Existing group filters keep matching their full group. The panel displays
their available members and preserves the saved filter when applying changes to other settings. Editing the selection saves
the exact IDs, so choosing a grade excludes the other grades unless selected. Ice and gas use their resource mode.

### Automated validation

The grade-targeting regression exercises catalog membership, exact target selection, saved group compatibility, and
rejection of a type with no positive belt count. The inert panel test exercises search, selection, apply, clear and reload.

Tool and solution restore passed. The final solution build took 13.36 seconds with zero warnings or errors.
The focused run passed 65 tests in 60.24 seconds with the original pinned archive for headless packaging.
The Python catalog, formatting policy, and inert mod client suites passed 8, 9, and 5 tests. The focused run
selected the following `FullyQualifiedName~` filters.

```text
Eden.Protocol.Tests.Mining.MiningTests, AsteroidFieldTests, MiningMissionTests, MoonExtractionTests,
AutoMiningPackageTests, ModLauncherApiTests
```


### Live acceptance

Not performed. Agent client testing is disabled.

### Optional maintainer checks

With AutoMining 1.2.3 active, search the ore picker for `II-Grade` and save one matching type.

## Mercoxit mining pollution clouds

A paid deep-core cycle on any of the three Mercoxit grades can release a temporary cloud centered on the asteroid.
Build 3662168 gives those ores a base 5% spawn chance. Deep Core Mining reduces that chance by 10% of the base per
level, leaving 2.5% at level V. One cloud can occupy a deposit at a time. Another paid cycle leaves an existing
cloud's deadlines in place.

The native local non-solid ball uses Mining Pollution Cloud 11546, Temporary Cloud group 335, with a 5 km radius.
It appears and disappears through the existing local field stream. The first pulse is due at 30 seconds, followed
by pulses every 30 seconds until its 300-second expiry. Each pulse deals 50 raw damage of each type to eligible ships
and deployed drones within the radius. Players' fitted defenses apply. The cloud causes environmental damage,
and ship losses use the existing loss and capsule settlement. Protected ships and pilots whose combat logoff
presence has ended are outside the damage candidates.

The resident world commits spawning with the paid cycle and commits each pulse with its damage and next deadline.
Schema 232 checkpoints the cloud's center, asteroid identity and deadlines. After a late maintenance tick or restart,
one still-live due pulse uses current positions and advances to the next original interval. Missed intervals never
replay. Expiry takes precedence at the lifetime boundary, including after an offline interval. The scheduler checks a
resident deadline index and visits systems with due clouds. Ship discovery uses local presence and system-indexed
positions with the field cutoff. Deployed drones come from the same system index.

The pinned catalog provides type 11546, damage, radius, `cloudEffectDelay` (544), `cloudDuration` (545), ore spawn
chance (522), and skill modifier (543). A historical player account describes rolls at cycle start and recurring
30-second pulses. EVE.js 261108.1 `services/mining/miningDogma.js` was checked for cycle and effect handling,
SHA-256 `4EAEAEA3992DF767F7CD1E72346439691ABE933548A44777798C22DC9EED6EF9`. Its mining runtime has no pollution
cloud implementation. [EVE University Mercoxit mining](https://wiki.eveuniversity.org/Mining#Mercoxit_mining) ·
[Historical mining report](https://eve-search.com/thread/326065-0)

**Automated validation**

The shared exact filter passed 7 cases in 12.69 seconds, including both `MiningPollutionTests` methods
`PinnedMercoxitCloudProfileUsesTheTrainedSpawnChanceAndExactPulseBoundary` and
`PaidMercoxitMiningPublishesAndExpiresAResidentCloudWithScopedDamage`. Coverage exercises the pinned parameters,
native paid mining, local ball publication and removal, a 5,001 m miss, exact first pulse, duplicate callback,
checkpointed deadlines and exact expiry.

The broader mail, Incursion, mining, market and world migration selection passed 194 of 195 cases in 104.91 seconds.
The remaining test expected partial deep-core support. After updating its coverage assertion, the exact and mining
crystal rerun passed all 18 cases in 20.16 seconds. The mining fixture regenerated byte for byte from the pinned catalog.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

Mine Mercoxit within 5 km until a pollution cloud appears. Check that a ship inside the cloud takes damage and that
leaving its radius prevents the next pulse.

## Deep-core mining and Morphite

The three Mercoxit variants in the pinned belt catalog require a deep-core module. The static Deep Core Mining Laser I,
ORE Deep Core Mining Laser, ORE Deep Core Strip Miner, Modulated Deep Core Miner II and Modulated Deep Core Strip Miner II
can mine Mercoxit. The two modulated tools accept all six published Mercoxit crystals and check the fitted crystal's
target type list at activation and collection. Deep-core equipment retains its ordinary ore capability and its
catalog skill and hull requirements. Existing reprocessing uses the 100-unit ore portions and variant-specific Morphite
yields. Mercoxit and Morphite stay outside NPC sell supply.

Mercoxit cycles can release [mining pollution clouds](#mercoxit-mining-pollution-clouds).
The local evejs build-3396210 mining resource distribution was used as a behavioral reference
(`miningRuntimeState.js`, SHA-256 `613E77ACFCF7B3FBFB17551EBF35BCDC41DD9E612917CA2CF13DA5C8C863EC06`).
See [EVE University mining yield](https://wiki.eveuniversity.org/Mining_Yield).

**Automated validation.** The exact `DeepCoreMiningProducesOreThatRefinesToMorphite` test passed in 11.85 seconds and
exercised paid mining cycles, docking, unloading and reprocessing. The first affected run exposed obsolete assertions
that static ice and modulated ore equipment should be unavailable. Their positive coverage already exists in
`IceMiningTests` and `MiningCrystalTests`. The final affected filter passed 182 cases in 117.70 seconds and covered mining tiers, crystals, extraction, asteroid fields,
utility hull operations, ship content, reprocessing and reactions. Tool and solution restore, build, both Python policy
suites and formatting verification passed.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Mine a Mercoxit rock with a loaded deep-core tool and compare native cargo and reprocessing quotes.

## Racial molecular-forged reactions and Cytoserocin

Standup Biochemical Reactors run the four racial Neurolink Enhancer formulas and the four racial Neurolink Stabilizer
formulas. Standup Hybrid Reactors run the nine polymer formulas. The native facility lists the products supported by
its online services, and each job pauses on outage of its own reactor family. The Biochemical Reactor original is available
at its pinned NPC suppliers using catalog pricing when the snapshot has no quote. World version 150 adds adjusted prices for
the newly admitted formulas and preserves existing overrides.

Eight undefended Cytoserocin signatures rotate alongside existing Mykoserocin sites in the documented low-security regions.
Their cloud geometry and finite deposits come from the pinned dungeon templates. The Saintly Nebula has an unknown damage
profile in the gameplay reference. This cohort treats its pinned undefended layout as non-damaging pending hazard verification.
Pirate Info Shard data containers can drop one faction-appropriate stack of four to eight molecular condensers using the
saved loot seed. Eden uses one chance in eight. Gas, condensers and outputs remain excluded from NPC sell supply.

The local evejs build-3396210 loot and placement references were `containerLootTables.js`
(SHA-256 `342E97409455CB083FE4229F49B0FE4222470678C94B6FAC1A2FFEDA571513F3`) and `kspaceGasPlacementAuthority.js`
(SHA-256 `75914D7B6623D68F36399DC1BC099516908AFF952D24B0BF31E47D63057C2C6E`).
See [CCP reactions](https://support.eveonline.com/hc/en-us/articles/115005405785-Reactions) and
[EVE University gas cloud harvesting](https://wiki.eveuniversity.org/Gas_cloud_harvesting).

The audit projects all four jump-freighter supply paths once wormhole gas is accessible. Fullerite acquisition remains
pending at this checkpoint. The model still lists unrelated loot, LP and blueprint-price gaps across the wider Tech II catalog.

**Automated validation.** Exact filters passed for the three reactor families (10.69 seconds), condenser hacking and
looting across reopen (9.97 seconds), and regional gas placement and harvesting (three cases in 9.43 seconds).
The final affected filter passed 175 cases in 65.44 seconds across industry, structure services, gas and ice mining,
exploration loot, NPC supply and world migration. Tool and solution restore, build, both Python policy suites,
formatting and audit reproduction passed.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Probe a low-security Cytoserocin site and compare the native Hybrid and Biochemical product lists.

## Fullerite reservoirs and wormhole access

The permanent-connection behavior below is historical; [resident wormholes](wormholes.md) supersede it.

Three stable, two-way signatures connect Tama to J125227 (C2), Aunenen to J114342 (C3), and Old Man Star to J152820 (C5).
Players resolve the entrances with probes, warp to them, and use the native wormhole jump call. Eden checks the fitted ship mass,
range, travel permissions and five-minute per-direction polarization. The saved polarization and ship movement commit together.
The three connections use pinned wormhole types and jump mass limits. Stable connections provide repeatable access to the gas
supply. At this historical milestone, rolling connections, total-mass collapse and Sleeper reservoir waves remained
pending. [Resident wormholes](wormholes.md) now implement those behaviors and supersede the permanent-link policy.

The nine pinned reservoir templates supply all nine Fullerite gases through finite deposits. The template rotates after expiry
or depletion and follows the documented C1–C6 restrictions for perimeter, frontier and core sites. The audit follows the
implemented routes and reservoir templates. It models closed acquisition paths for 543 of 1,188 admitted Tech II recipes,
including the Ark, Anshar, Nomad and Rhea. Its 412 remaining distinct blockers include missing legitimate blueprint price
references and special loot or LP paths. Those items remain unavailable through NPC sell supply where no legitimate source
exists. The model establishes recipe reachability. End-to-end production of each jump freighter remains unverified.

The build-3662168 native routes were inspected in `movementFunctions.RealEnterWormhole`,
`jumpPolarization.UpdatePolarizationAndBroadcast`, and the wormhole space object's `Assemble`.
Local evejs build-3396210 references were `wormholeMgrService.js`
(SHA-256 `92F88B40BE233B2CCE7A73E51460981F65F003EEB14361E3D1DE511409CBB258`)
and `wormholeSignatureProvider.js`
(SHA-256 `9FA665CE37FA930E92EB4530163BB8F34401C36C387C7061F8367A12F93FA631`).
See [EVE University wormholes](https://wiki.eveuniversity.org/Wormholes) and
[wormhole gas sites](https://wiki.eveuniversity.org/Wormhole_Gas_Sites).

**Automated validation.** The exact saved-world scenario uses real probe launches and scan results, the wormhole RPC,
space travel, a finite gas deposit, return transit and reopen-persistent polarization (8.49 seconds). The final affected
filter passed 112 cases in 63.18 seconds across wormhole travel, probing, gas and ice mining, gate travel, anomalies,
reactions and world initialization and migration. Tool and solution restore, solution build, both Python policy suites,
formatting and audit reproduction passed.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Probe a wormhole, jump both ways and verify native effects and the polarization timer.

## Catalog original pricing and existing exploration supply

Published manufacturing originals with a positive catalog corporation sell offer can use their positive catalog base price
when the market snapshot lacks a sell quote. The fallback preserves the established hub assortment and the existing rejection
of Tech II blueprint sales. A published item or price alone cannot create a seller. Condensers and harvested or reacted inputs
retain the player-supply rules.

The audit now includes the existing published datacore pool in pirate data sites and common and advanced salvage pools in
pirate relic sites. The revised model covers 998 of 1,188 admitted Tech II recipes. It lists 218 distinct unresolved items
across the remaining 190 recipes, including special or retired blueprints, LP and exploration rewards, and uncommon
components. Those gaps retain their current availability. The four jump-freighter graphs still close under the modeled routes.

**Automated validation.** The exact original-supply test passed in 6.27 seconds. It checks pricing at an actual supplier and
rejects an unlisted blueprint and a catalog trade entry for an invented blueprint. The final affected filter passed
75 cases in 33.07 seconds across blueprint supply, NPC supply, pricing, production catalog and hacking rules.
Tool and solution restore, solution build, both Python policy suites, formatting and audit reproduction passed.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None.

## Tech II manufacturing integration

A saved-world fixture produces Crystallite Alloy and Carbon Polymers from moon materials, combines them into Crystalline
Carbonide, and transports the output from an Athanor to a station. The station consumes that carbonide to produce Photon
Microprocessors. A separate copying and invention sequence creates the licensed Miner II copy. A manufacturing install
with missing Morphite rejects without spending the copy's runs. The completed job consumes the microprocessors and one
licensed run and delivers one Miner II. The fixture supplies the remaining inputs, including Morphite, and controls the
invention roll. The separate deep-core scenario covers mining and reprocessing Morphite.

**Automated validation.** The exact manufacturing integration passed in 8.31 seconds. The final affected filter passed
97 cases in 46.82 seconds across reactions, science jobs, the production catalog, moon extraction, mining tiers and
reprocessing. Tool and solution restore, solution build, both Python policy suites and formatting verification passed.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Install the same chain from the native Industry window and compare its quotes and delivery.

## Player-supplied inputs in development worlds

The development market now applies the same player-input exclusion as institutional and regional markets. World version
152 retires existing NPC asks for those inputs by clearing their available stock and issued time. Their order IDs and
trade history remain intact. Both market refresh paths skip retired rows. Ordinary development stock and player orders
continue to use their existing rules.

**Automated validation.** Three exact cases passed in 6.82 seconds across fresh disk and resident development worlds and a
version-151 save with an existing Morphite ask. The upgrade scenario reopens twice and verifies that the ask cannot be
bought or refreshed. The final affected filter passed 68 cases in 26.18 seconds across development, institutional,
blueprint and personal markets and world migration and initialization. Tool and solution restore, solution build, both
Python policy suites and formatting verification passed.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None.

## Earned LP blueprint copies

Supported manufacturing blueprints in the saved LP offer catalog now deliver one singleton copy per purchase. The offer
quantity sets each copy's licensed runs. The existing transaction charges LP, ISK and required items and delivers those
copies together. Offers with missing manufacturing definitions remain unavailable. The Monitor uses the existing CONCORD
offer for a one-run copy. The audit includes offers whose corporation has a reachable LP station and basic agents, raising
the modeled coverage to 1,011 of 1,188 Tech II recipes. It still lists 136 distinct blockers across 177 recipes. Issuer
coverage in the audit is based on catalog agents and does not verify mission availability or standings for each issuer.

**Automated validation.** The exact Monitor offer test passed in 7.56 seconds. It verifies charges, distinct licensed
copies, insufficient-LP rejection and saved inventory after reopen. The final affected filter passed 89 cases in 44.38
seconds across LP stores, market supply, the production catalog and science jobs. Tool and solution restore, solution
build, both Python policy suites, formatting and audit reproduction passed.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Inspect the Monitor blueprint offer and its copy run count in the native CONCORD LP store.

## Jump-freighter manufacturing recipes

The pinned production fixture now includes Ark, Anshar, Nomad and Rhea. The automated test installs each recipe with a
licensed copy, verifies the exact material deductions, restarts the world, delivers one ship and rejects a duplicate
delivery. This scenario begins with fixture stock and a licensed copy for each hull. The supply audit separately traces
those materials and copies through reactions, exploration, and invention.

**Automated validation.** The exact pinned-catalog manufacturing filter passed all 19 cases in 24.83 seconds, including
the four jump freighters. The final affected filter passed 34 cases in 35.22 seconds across the manufacturing catalog,
reaction jobs and wormhole travel. Tool and solution restore, the solution build, both Python policy suites, format
verification and byte-for-byte reproduction of both catalog exports passed.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None.

## Main integration

Reaction skill bonuses use the shared resident-compatible industry reader on main. The reactor-family test checks that
Reactions I reduces a 3,600-second job to 3,456 seconds and that the undiscounted quote is rejected.

**Automated validation.** The exact reactor-family filter passed 3 cases in 10.11 seconds. The merged tree passed 499
focused cases in 602.86 seconds across industry, structures, mining, exploration, markets, world initialization and
migration, map navigation and the pilot brain. The known payment rollback failure recorded above was excluded.
The solution build, both Python policy suites, formatting and both catalog reproductions passed.

**Live acceptance.** Agent client testing was disabled.

**Optional maintainer checks.** None.

## Personal mining ledger — November 11, 2026

Milestone 5 implements `characterMiningLedger.GetCharacterLogs()` for the selected pilot. It returns a Python list of
`utillib.KeyVal` daily entries with native FILETIME `eventDate`, `characterID`, historical `corporationID`, `typeID`,
`quantity`, `quantityWasted`, and both `solarsystemID` (native ledger entries) and `solarSystemID` (discovery spelling).
Stable `entryID` and the critical subset `quantityCritical` are also included. Caller-supplied owners, date arguments
and keywords reject; another pilot's ledger is never part of the reply.

Ore, ice and gas collection update the ledger inside the existing paid-cycle transaction. Successful quantity includes
critical bonus **once**; waste remains separate and never becomes cargo. Partial ore/gas collection, completed ice,
critical cycles, waste-only depletion and coarse multi-cycle collection use the same boundary. Empty/failed collections
produce no history. If the ledger write fails, resource quantity, cargo, skill rewards and the paid-cycle marker roll back
with it; a retry records only the subsequently committed yield.

Typed Gameplay rules validate nonnegative totals, the critical subset and checked 64-bit sums. Schema **143** adds
`WorldPersonalMiningLog`, with one indexed bucket per pilot, UTC date, corporation-at-mining-time, system and resource.
Daily aggregation follows CCP's documented ledger design and bounds repeated-cycle storage. Reads show **90 UTC dates,
including today**, exclude future-dated rows and make no changes. Creating a new bucket prunes that pilot's older buckets;
dormant expired rows remain private and invisible until that pilot mines again. No monitor polls this table. New worlds
and upgrades begin with an empty ledger: existing inventory cannot establish past mining activity. Reopen/checkpoint
persistence uses the ordinary saved-world database, without adding transient history or per-cycle queues.

The server exposes committed data immediately on a native read. The pinned client owns its ledger-service memoization
and graph/table refresh. Corporation observer ledgers and moon-mining observers remain outside this personal-ledger
milestone.

References: [EVE University mining guide](https://wiki.eveuniversity.org/Mining) covers collection into ship holds and the
ledger entry point. CCP's [ledger guide](https://support.eveonline.com/hc/en-us/articles/115005402265-Mining-Ledger)
defines personal 90-day history. [Introducing the Mining Ledger](https://www.eveonline.com/news/view/introducing-the-mining-ledger-new-tools-for-miners-in-eve-online)
and [Mining Ledgers in ESI](https://developers.eveonline.com/blog/mining-ledgers-in-esi) describe daily aggregation by
resource and system. Historical corporation identity is retained for the pinned client's corporation filter.

Inert build **3662168** inspection covered `ledgerSvc.GetPersonalData`, `ledgerUtil.NUM_DAYS_BACK` and minimap grouping,
`ledgerPanel.IsFilteredOut`, and `ledgerEntry.GetLedgerEntriesPersonal`; no client code was executed. The unchanged
archive SHA-256 is `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. Existing native Blue list/KeyVal
adapters suffice; codec and transport are unchanged. EveJs installed source **261108.1**, without Git metadata, was
used as a behavioral reference and independently reconciled with these sources. SHA-256 source identifiers:

- `services/mining/characterMiningLedgerService.js`: `22B971613967BE014AFE1433FD40B8CE8268987E54ED48CAE2E7909B9E2C5E88`
- `services/mining/miningLedgerState.js`: `48029829136CF9C0983D3DE72BAB4FC10EC1CAD514A8D1D6049C0BB5C31CF440`

**Automated validation:** Tool/solution restore and solution build passed with zero warnings/errors. Final filter
`FullyQualifiedName~Eden.Protocol.Tests.Mining|FullyQualifiedName~CapsuleerMinerTests|FullyQualifiedName~CapsuleerCoarseTests|FullyQualifiedName~CapsuleerResidentRoutineTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~DetachedCheckpointTests|FullyQualifiedName~CharacterDeletionTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`
passed **387 cases**, zero failed/skipped, in **130.23 seconds** with four test workers. Both Python policy suites passed
(**8 catalog**, **9 formatting**), formatting verification checked **1,706 files**, and documentation text/link/anchor
and whitespace checks passed. Required checks took **153.18 seconds** on base `8eafac1d` plus this milestone. Coverage
includes disk/resident native reads, actual ore/ice/gas collection, critical bonus, crystal waste/waste-only depletion,
coarse multi-cycle mining, rollback/retry, UTC boundaries, privacy/owner rejection, corporation-at-mining-time, 64-bit
wire totals, retention, empty version-142 upgrades and reopen/checkpoint persistence. Development exact filters began
with the native read method (2 cases), followed by aggregation/waste and coarse/large-total methods. Early fixture errors
were corrected; final affected checks cover the resulting tree. The installed-save opt-in replay was not enabled, and
no capacity benchmark or full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Mine a small amount, open/refresh the personal ledger and compare the day's quantity,
waste, system and graph. Native rendering and memoized refresh timing remain unverified.

## Remote manufacturing installation at NPC stations

Pilots can start a personal manufacturing job from space or another station. Their hangar at the facility supplies the
blueprint and materials and receives the output. A pilot can reach factories in the current solar system at level zero.
Supply Chain Management adds five stargate jumps per level, up to 25 at level V. Routes can cross region boundaries.
The resident world uses the active ship's current system, validates the trained skill against the account's clone grade,
and uses the shortest path on the pinned stargate graph. [EVE University Manufacturing](https://wiki.eveuniversity.org/Manufacturing) ·
[CCP Manufacturing](https://support.eveonline.com/hc/en-us/articles/203210292-Manufacturing)

The native `GetFacilityLocations`, `ConnectJob`, and `InstallJob` calls use the same range rule for remote factories.
A connected material monitor reads committed changes at that factory. The install transaction checks ownership, prices,
job slots, the chosen blueprint, and input and output locations. It consumes materials and reserves the blueprint at the
facility. Checkpoints use the existing job, inventory, and wallet records.

Build **3662168** `industry/const.pyj` maps manufacturing to Supply Chain Management **24268** and defines
`DISTANCE_PER_LEVEL` as 0, 5, 10, 15, 20, and 25. `industry/job.pyj` compares `distance` with `max_distance` using
`FACILITY_DISTANCE` error **32**. The pinned catalog lists 24268 as Supply Chain Management and omits it from all four
Alpha skill lists. The stock `code.ccp` SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

EVE.js **261108.1** `industryRestrictions.js` also uses the current system, shortest stargate distance, and the same
skill table in `industryConstants.js`. Their SHA-256 hashes are
`35ce309015a6cc17368cc636ad151be774bc5f8aafe560ae75f910aabc0375ec` and
`ca3217d4f71251159ffe825f051af4fe68ce97d65be857739f46784c1b43df67` respectively. Eden shares the catalog distance cache
with existing market range checks.

**Automated validation.** `NativeRemoteManufacturingUsesEffectiveStargateRangeAndPersistsAtTheFacility` passed all six
cases in 9.19 seconds after a zero-warning feature build in 7.57 seconds. The exact cases cover untrained same-system
installation, an Alpha pilot with saved skill points, the five-jump boundary, a disconnected system, the native material
monitor, checkpoint reopen, and delivery to the original facility. The isolated results are in
`artifacts/remote-manufacturing-622fbe7f/source/artifacts/feature-tests/results/03df84b458b4434fb7c56853f84b5cae/tests.trx`.
The 56-case affected industry and market selection passed in 24.37 seconds, including the warm material monitor's zero
SQL checks and the personal and ranged market order tests that use the shared route graph.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Leave a manufacturing blueprint and materials at an NPC factory, travel to another
system within your skill range, and install the job from Industry. Check the product at the original factory after delivery.

## Remote science installation at NPC laboratories

Pilots can start personal material-efficiency research, time-efficiency research, copying, and invention jobs from space
or another station. The selected NPC laboratory holds the original, copy, or relic and any job materials. Installing from
the current system needs no range skill. Scientific Networking adds five stargate jumps per level, up to 25 at level V,
including routes across regions. Alpha pilots use the same-system range. The laboratory retains the inputs, blueprint
reservation, and output location through checkpoints. [EVE University Research](https://wiki.eveuniversity.org/Research) ·
[CCP Activities and Job Types](https://support.eveonline.com/hc/en-us/articles/203210272-Activities-and-Job-Types)

Build **3662168** `industry/const.pyj` maps the four science activities to Scientific Networking **24270**. The pinned
catalog omits it from all four Alpha skill lists. `industrySvc.pyj` sends `Job.dump()` to the native material monitor,
which carries the selected `activityID` through later material refreshes. `GetFacilityLocations` uses the skills for the
services offered at the station. Selecting an activity then checks that activity's skill and facility service on its own.
The stock `code.ccp` SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

EVE.js **261108.1** `industryConstants.js` maps ME, TE, copying, and invention to the same skill, and
`industryRestrictions.js` applies the corresponding distance to the selected facility. The source hashes are
`ca3217d4f71251159ffe825f051af4fe68ce97d65be857739f46784c1b43df67` and
`35ce309015a6cc17368cc636ad151be774bc5f8aafe560ae75f910aabc0375ec`, respectively.

**Automated validation.** `NativeRemoteScienceUsesScientificNetworkingAndPreservesLaboratoryOutputs` passed six cases
in 11.49 seconds after a zero-warning feature build in 14.16 seconds. The cases cover all four science activities,
same-system use at level zero, cross-region use, Alpha limits, the separate manufacturing skill, the native material
monitor, and checkpoint delivery at the original facility. The isolated results are in
`artifacts/remote-science-81a2764d/source/artifacts/feature-tests/results/6b8a1a8525574989adab549ea312c06d/tests.trx`.
The adjacent industry selection passed all 71 cases in 30.17 seconds, including remote manufacturing, facility lookup,
container custody, bulk delivery, reaction jobs, the warm material monitor, and Upwell manufacturing.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Leave a blueprint original at an NPC laboratory and start a copy job from a nearby
system with Scientific Networking. Deliver the finished job and check the licensed runs at the original laboratory.

## Remote personal refinery reaction jobs

Pilots can start, deliver, and cancel their own reaction jobs while away from an eligible refinery. Any location in the
refinery's solar system is in range. Remote Reactions adds five stargate jumps per level, up to 25. Alpha pilots use the
same-system range. The refinery holds the formula, inputs, and output. Installation checks refinery access, system security,
and the formula's online reactor. Settlement checks the saved facility and job status, including fuel-related pauses.
[EVE University Reactions](https://wiki.eveuniversity.org/Reactions) ·
[CCP Reactions](https://support.eveonline.com/hc/en-us/articles/115005405785-Reactions)

The native facility and material-monitor calls support in-range refinery hangars. Installation and settlement reserve the
refinery's system in the resident transaction before advancing its fuel or touching jobs. They reuse the existing inventory,
wallet, formula reservation, and job checkpoint records. Delivery places output at the original refinery, and cancellation
releases the formula and reaction slot.

Build **3662168** `industry/const.pyj` maps reaction activity **9** to Remote Reactions **45750**, with the
0–25-jump distance table. The pinned catalog supplies the reactor types and omits the skill from all four Alpha skill
lists. EVE.js **261108.1** `industryConstants.js` maps the same activity and skill, and `industryRestrictions.js` checks
the stargate distance to the selected facility on install. Their SHA-256 hashes are
`ca3217d4f71251159ffe825f051af4fe68ce97d65be857739f46784c1b43df67` and
`35ce309015a6cc17368cc636ad151be774bc5f8aafe560ae75f910aabc0375ec`, respectively. The stock `code.ccp` SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

**Automated validation.** `NativeRemoteReactionUsesRefineryAccessAndDeliversAfterCheckpoint` passed both cases in
11.17 seconds after a zero-warning build in 13.86 seconds. The cases cover same-system and cross-system installation,
untrained and Alpha range checks, the material monitor, refinery access revocation, checkpoint delivery, and cancellation.
The isolated results are in
`artifacts/remote-reactions-eab07a5c/source/artifacts/feature-tests/results/c2fb503f66f44d02a7de735c14f78229/tests.trx`.
All 73 neighboring industry cases passed in 34.63 seconds, including the local reaction supply chain, bulk job rollback,
remote manufacturing and science, the zero-SQL material monitor, and Upwell production pause and reopen.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** With a formula and materials in an accessible refinery, start a reaction from another
system within skill range. Deliver the job from there and check the formula and product at the refinery.

## Remote settlement of personal NPC station industry jobs

Pilots can deliver or cancel their own NPC-station jobs from another station or from space, including another region.
`CompleteJob`, `CompleteManyJobs`, and `CancelJob` use the saved facility's solar system to validate the request. Delivery
places production output at the job's saved destination. Cancellation releases the blueprint and job slot at the facility.
Materials used at installation are forfeited. Ownership, ready time, status, and output capacity are checked at settlement.
The resident transaction commits the inventory and job together and checkpoints them with the existing records.

In build **3662168**, `industrySvc.pyj` sends the saved job and solar-system IDs. `jobEntry.pyj` and `submitButton.pyj`
pass them directly from the selected job for delivery or cancellation, and `browserJobs.pyj` passes these pairs for a
batch. The stock archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
The pinned NPC station catalog provides the facility's system and operation services. [EVE University Industry](https://wiki.eveuniversity.org/Industry_Overview) ·
[CCP Industry UI](https://www.eveonline.com/news/view/industry-ui)

EVE.js **261108.1** settles jobs against their saved output locations. Its `industryManagerService.js` SHA-256 is
`07f55314ec86f3005b9ac2cbffd76ddb65f416ddf69f36e558ce0e9c3f135fe5`, and `industryRuntimeState.js` SHA-256 is
`bf6ab290bd622ed029fd8ed6e2214b4604ff874f6becd585842ffe4eac01d63c`. Eden reuses the native job, inventory, and blueprint
notifications.

**Automated validation.** `NativePersonalNpcJobsSettleAtTheirFacilityFromAnotherRegion` passed both docked and in-space
cases in 8.19 seconds, after a zero-warning feature build in 13.78 seconds. The cases verify native single and bulk
delivery, cancellation, facility-system and ready-time rejection, saved output location, blueprint release, notifications,
and repeat requests after a checkpoint reopen. The isolated results are in
`artifacts/industry-remote-b47b1de6/source/artifacts/feature-tests/results/df01f65a3b5c4d0a874508dce975c18d/tests.trx`.
The affected selection passed 54 cases in 24.27 seconds across `BulkIndustryDeliveryTests`, `ScienceJobTests`,
`IndustryContainerTests`, `IndustryFacilityLookupTests`, and `ManufacturingUsesEngineeringBonusesAndPausesAtTheExactFuelDeadlineAcrossReopen`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Start two jobs at an NPC station, travel to another region, cancel one, and deliver the
ready job. Check the original facility's Item Hangar for the product and released blueprints.

## Bulk industry-job delivery — November 11, 2026

The native Industry window can now deliver multiple selected personal jobs through
`industryManager.CompleteManyJobs([(jobID, solarSystemID), ...])`. The method accepts one Python list of two-value
tuples, returns None, and emits the same `OnIndustryJob`, inventory and blueprint-cache updates as individual delivery.
Empty batches succeed without changes. Duplicate jobs, malformed pairs, unexpected keywords, nonpositive/out-of-range
identities and batches above Eden's **1,000-job** bound reject before mutation.

Gameplay exposes named `IndustryDelivery` requests, pure batch validation and `IPilotIndustry.DeliverMany`.
World reuses the existing manufacturing/science completion path under one transaction for the entire batch.
Every job retains the individual call's owner, docked-facility, solar-system, ready-time, suspension and status checks.
If a later entry fails, earlier outputs, blueprint releases, progression claims and statuses roll back together;
Protocol queues notifications only after the batch commits. Retrying already delivered jobs cannot duplicate output,
blueprint copies or progression. This does not add remote or corporation job access, and needs no schema migration.
The [remote settlement update](#remote-settlement-of-personal-npc-station-industry-jobs) extends these calls to personal
NPC jobs when the pilot is elsewhere.

Reference: installed EveJs **261108.1**, `industry/industryManagerService.js` SHA-256
`07f55314ec86f3005b9ac2cbffd76ddb65f416ddf69f36e558ce0e9c3f135fe5` (the installation has no Git metadata).
EveJs supplies the multi-job completion reference; Eden retains the system identifier and makes the batch atomic.
Inert inspection of pinned build **3662168**, archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, checked
`eve/client/script/industry/industrySvc.pyj`, `IndustryService.CompleteJobs`: it builds a list of job/system tuples
and ignores the remote return. [EVE University manufacturing](https://wiki.eveuniversity.org/Manufacturing) and
[research](https://wiki.eveuniversity.org/Research) describe job completion and output delivery.
Existing Blue tuple/list handling is reused without codec or Destiny changes.

**Automated validation:** Tool/solution restore, solution build (zero warnings/errors), both Python policy suites
(8 catalog and 9 formatting cases), formatting verification (1,695 files and the 140-column check),
UTF-8/newline/trailing-whitespace checks, new documentation links/anchors and diff checks passed.
On base `44fc0db6`, filter `FullyQualifiedName~Eden.Protocol.Tests.Industry|FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`
passed **399 cases in 811.99 seconds**; the complete sequence took **868.62 seconds**.
After integrating current main `0d778f76`, final filter
`FullyQualifiedName~BulkIndustryDeliveryTests|FullyQualifiedName~ScienceJobTests|FullyQualifiedName~Eden.Protocol.Tests.Industry.IndustryTests|FullyQualifiedName~StructureTests.ManufacturingUsesEngineeringBonusesAndPausesAtTheExactFuelDeadlineAcrossReopen|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`
passed **125 cases in 51.39 seconds**; its complete sequence took **110.78 seconds**.
Both runs used `xUnit.MaxParallelThreads=4`. The exact development filter
`FullyQualifiedName=Eden.Protocol.Tests.Industry.BulkIndustryDeliveryTests.NativeBulkDeliveryMergesOutputsNotifiesEachJobAndCannotReplayAcrossReopen`
passed two disk/resident cases. The combined bulk/mixed-science filter passed **16 cases in 18.90 seconds** after
adding the new method's keyword-argument rejection. Coverage includes disk/resident rollback, malformed/duplicate
requests, unfinished/cancelled/foreign jobs, wrong systems, a later SQL failure, retry/reopen, mixed manufacturing/copying,
production progression, ordinary completion/cancellation and structure fuel deadlines.
No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Select two ready jobs in the native Industry window and deliver them together.

## Blueprint supply at every regional hub (November 11, 2026)

Every seeded regional hub now sells the combined assortment of blueprint originals offered for sale by NPC corporations
in the pinned build-3662168 catalog. Previously, institutional blueprint supply followed only the station owner's
`client/npccorporations.corporationTrades`, leaving regions without another corporation's blueprints. Hub selection is
unchanged: one market-capable high-security station per eligible region, preferring established trade hubs.

The shared assortment includes positive NPC sell offers only and is cached for the catalog generation. Each blueprint
still requires a published market type, a usable snapshot sell price and the existing blueprint/product tech-level
checks. Buy-only types, unquoted types and Tech II/III originals do not gain sell orders. Local NPC bids remain separate
from the new asks. Other institutional goods and non-hub suppliers retain their existing geography.

Hub orders use the existing institutional stock setting, price snapshots, replenishment, purchase transactions and
remote station pickup. Existing saves backfill missing orders on market access, including remote viewing of the region's
hub, without changing existing order identities. Restart the server after updating; no database reset or market export
is required. Regions without an eligible seeded hub retain their existing suppliers.

References consulted November 11, 2026: [EVE University blueprints](https://wiki.eveuniversity.org/Blueprint) describes
NPC originals and regional supplier gaps; [CCP blueprints](https://support.eveonline.com/hc/en-us/articles/203269951-Blueprints)
distinguishes ordinary market originals from invention/copy sources. Universal hub coverage is explicit Eden policy.
The local evejs `tools/market-seederv3/src/overlay.rs` was inspected as a reference for NPC blueprint sell supply
(SHA-256 `BD03B18F186AECC616D15E8A1DDB7E18D0FFC0854CEC1C5F23E2ADB725D9A13A`; checkout revision unavailable).
No reference code was copied. Native service replies and codecs are unchanged.

**Automated validation:** Tool restore and solution restore passed. Solution build passed with zero warnings/errors
in 17.18 seconds. The final affected filter below passed **208/208 tests** in **420.09 seconds** (feature build
6.31 seconds). Both Python policy suites passed (**8 catalog setup**, **9 formatting**); formatting verification,
documentation links/anchor, UTF-8, final-newline, trailing-whitespace and diff checks passed. No full .NET suite was run.

```text
FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~Eden.Protocol.Tests.Industry.StarterProductionTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests
```

Development began with the exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Market.BlueprintMarketTests.EveryRegionalHubStocksTheGlobalNpcBlueprintSellAssortment`
(final exact run: 2/2 cases, build 17.23 seconds, tests 26.77 seconds). Initial development runs found test-fixture
compile/schema/blueprint-key issues, followed by a missing purchase-volume definition; those fixtures were corrected.
The exact purchase/reopen regression then passed (1/1, build 7.98 seconds, tests 14.14 seconds), and the final combined
run above covers every correction. Coverage includes two regions, remote hub discovery, ordinary-station suppliers,
retained NPC bids, blueprint eligibility, existing-order backfill, rejected cross-region purchases, purchased originals
and wallet/history/order identities across reopen. A read-only installed-catalog audit found **1,791** NPC-offered
blueprint types, of which **1,437** pass the current eligibility and snapshot-price rules. This is catalog evidence;
the running server was not restarted or changed during validation.

Before pushing, main advanced with the independent bookmark update `2b785fe8`. Rebase preserved both protocol-index
entries; market implementation and tests were unchanged. The combined solution build passed in **12.85 seconds** with
zero warnings/errors, followed by **6/6 blueprint regressions** through
`FullyQualifiedName~Eden.Protocol.Tests.Market.BlueprintMarketTests` (build 3.32 seconds, tests 14.18 seconds).

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** After restart, inspect an original previously missing from your region at its seeded hub.

## Native licensed-run metadata outside copying (November 11, 2026)

The follow-up Miner I screenshots reported `Manufacturing does not accept licensed copy runs.` and
`The job exceeds the blueprint's research limit.` Both typed guards reject nonzero licensed runs outside copying.
Offline inspection of
the original build-3662168 archive identified above confirms that `industry/job.pyj`, `Job._get_licensed_runs`
lines 543–544, defaults to one and clamps to at least one. `Job.dump` lines 888–905 includes this field for every
activity. `industry/activities/copying.pyj` consumes it for copy duration, materials, cost and output runs; it is not
the manufacturing run count or the saved input blueprint's remaining runs.

The installation adapter now forwards `licensedRuns` only for copying and normalizes it to zero for manufacturing,
ME/TE research and invention. This preserves the existing typed rules, copying limits and authoritative input-copy
run accounting. It also prevents the same irrelevant native field from rejecting research and invention jobs.
The local evejs request and activity handling was consulted as a reference; no source was copied and no codec changed.
Gameplay reference: [UniWiki Manufacturing](https://wiki.eveuniversity.org/Manufacturing) and
[Blueprints](https://wiki.eveuniversity.org/Blueprint), consulted November 11, 2026.

**Automated validation:** No tests were added or changed, as requested. The initial exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Industry.IndustryTests.NativeJobRequestsValidateLocationsAndRefreshMonitoredMaterials`
passed 2/2 cases (build 11.45 seconds, tests 10.30 seconds). Tool restore, solution restore and solution build passed
(build 1.77 seconds, zero warnings/errors). The final affected filter passed 70/70 cases (build 4.37 seconds,
tests 63.87 seconds):

```text
FullyQualifiedName~Eden.Protocol.Tests.Industry.IndustryTests|FullyQualifiedName~Eden.Protocol.Tests.Industry.ScienceJobTests|FullyQualifiedName~Eden.Protocol.Tests.Industry.ManufacturingRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Industry.ScienceRulesTests
```

Both Python policy suites passed (8 catalog setup, 9 formatting); formatting application, verification and diff checks
passed. Existing native cases cover absent manufacturing metadata and positive copying metadata; the new non-copying
normalization is supported by offline client inspection and code review. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled. The screenshot records the reported failure.

**Optional maintainer checks:** Restart the server and retry the personal Miner I manufacturing job.

## Personal job installation corporation metadata (November 11, 2026)

The supplied Miner I manufacturing screenshot reported `Use personal industry with the current installation quote.`
The installation adapter incorrectly required `corporationID` to be absent or None. Offline inspection of the original
build-3662168 archive (`code.ccp` SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`) confirms that
`eve/common/script/util/industryCommon.pyj`, `AttachSessionToJob` lines 289–294, always copies `session.corpid` to
the job, including personal jobs. `industry/job.pyj`, `Job.dump` lines 888–905, includes that value in `InstallJob`.
The adapter now accepts the selected pilot's current corporation ID and retains compatibility with absent/None
metadata. A different corporation still rejects. Personal input/output ownership and the personal cash wallet remain
mandatory, and authoritative blueprint, material, skill, duration and price validation is unchanged.

Gameplay reference: [UniWiki Manufacturing](https://wiki.eveuniversity.org/Manufacturing), consulted November 11, 2026,
describes installation from the blueprint, material and output locations. The local evejs reference's
`server/src/services/industry/industryPayloads.js`, `parseIndustryRequest`, was inspected; it parses corporation metadata
separately from wallet ownership. That checkout has no Git metadata, so no source revision can be recorded. No source
was copied, and Blue serialization is unchanged.

**Automated validation:** No test was added, as requested. The existing exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Industry.IndustryTests.NativeJobRequestsValidateLocationsAndRefreshMonitoredMaterials`
passed both cases (build 3.10 seconds, tests 6.20 seconds). These existing cases cover location rejection, installation,
notifications, material monitoring and minimum duration; their requests omit corporation metadata. The new metadata
condition is supported by offline client inspection and code review. Final validation used an isolated checkout of
`9d930647` plus this fix because concurrent market edits in the primary checkout produced a nullable dictionary-key
build error in `RegionalMarketCatalog.cs`. The isolated tool restore, solution restore and solution build passed
(build 9.23 seconds, zero warnings/errors). The affected filter passed **70/70 cases** (build 1.61 seconds, tests
38.75 seconds):

```text
FullyQualifiedName~Eden.Protocol.Tests.Industry.IndustryTests|FullyQualifiedName~Eden.Protocol.Tests.Industry.ScienceJobTests|FullyQualifiedName~Eden.Protocol.Tests.Industry.ManufacturingRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Industry.ScienceRulesTests
```

Both Python policy suites passed (8 catalog setup, 9 formatting), formatting application and verification passed,
and the final diff/whitespace checks passed. No full .NET suite or interactive server session was run.

**Live acceptance:** Not performed; agent client testing is disabled. The supplied screenshot is the reported failure,
not verification of the fix.

**Optional maintainer checks:** After restarting the server, retry the personal Miner I job shown in the screenshot.

## Immediate regional purchases (November 11, 2026)

Immediate personal purchases now accept any market station in the pilot's current region, while docked or in space.
The purchase destination is the selling station: goods enter that station's personal hangar and require pickup.
The current station need not offer a market. Region validation uses the ship's current system in space or its docked
structure's system rather than its last NPC station, and rejects cross-region requests before seeding or matching orders.
Both `marketProxy.PlaceBuyOrder` with zero duration and `BuyMultipleItems` use this path. Persistent orders,
selling and order management retain their existing station restrictions. This change does not add remote-order skills.

NPC development, institutional and progressive supply and personal sell listings share the existing atomic matching,
wallet and inventory operations. Immediate execution notifications now use the destination's system and region;
item notifications identify the destination hangar. Failed multibuy transactions roll back their earlier fills.

References: [EVE University trade skills](https://wiki.eveuniversity.org/Skills:Trade) distinguishes skill-free direct
remote purchases from Procurement's persistent buy orders. Offline inspection of build 3662168's
`eve/client/script/ui/services/marketsvc.pyj` confirmed `MarketQuote.BuyStuff` forwards nine positional arguments,
including the requested station and duration, to `PlaceBuyOrder`; `BuyMulti` forwards station, item list and
corporation flag to `BuyMultipleItems` and returns its created order rows.
The local evejs reference (`package.json` version `261108.1`) was consulted for these service entry points;
its checkout has no Git metadata. The inspected `server/src/services/market/marketProxyService.js` SHA-256 was
`f457cb1b181ceb570a5fa346c718d71a7ce7b84b8734c88cee7f2546a8ce175b`. No reference implementation was copied.

Automated validation: tool restore and solution restore passed. The final solution build completed with zero warnings
and errors (5.35 seconds); 104 focused .NET cases passed (33 seconds). Both Python policy suites passed (8 catalog
setup and 9 formatting cases), and `tools/Format.ps1 -Check` passed for 1,667 files with the 140-character limit.
The final formatting/build/test/policy/verification sequence took 106.09 seconds. The full .NET suite was not run.
The final filter OR-combined `FullyQualifiedName~Eden.Protocol.Tests.Market.` with each of these class suffixes:
`RemoteMarketTests`, `MarketTests`, `PersonalMarketTests`, `PersonalMarketRulesTests`, `RegionalMarketTests`,
`TestingMarketTests`, `MarketReadCompatibilityTests` and `NpcSupplyTests`.
Development started with the exact method filter
`FullyQualifiedName=Eden.Protocol.Tests.Market.RemoteMarketTests.RegionalPurchasesDeliverToSellingStationAndNotifyItsLocation`
(8 cases), then the exact `DockedStructureUsesItsRegionInsteadOfLastStation` method (1 case).
An initial delivery assertion counted an existing starter stack; the isolated fixture now clears that type first.
The final 104-case run covers the corrected fixture and the later docked-structure region check.

Live acceptance: Not performed; agent client testing is disabled. The user-provided screenshot showed the prior
"Trade from your current station while docked" rejection when buying a regional Miner I Blueprint listing;
that observation identifies the original guard and does not establish acceptance of the correction.

Optional maintainer checks: After restarting with the update, buy a distant regional listing while docked and in space,
then confirm its station in Personal Assets and collect it at the selling station.

## Mining site distribution

The build 3662168 catalog supplies **54 public ore**, **17 ice** and **74 gas** layouts. Ordinary ore
uses separate high-, low- and null-security pools. Border sites use stargate neighbors and displayed
security, A0 sites use the small blue star type, and Pochven sites use home systems and constellation
links. Wormhole ore and Fullerite depend on class and the positive shattered-system roster.
Ordinary ore and sovereignty ore have independent resident views and keep their original saved identities.

Ice includes all four empire families across security bands, former empire systems in Pochven, and
the Shattered Ice Field. The reproducible input includes 117 high-security, 106 low-security,
596 nullsec and Pochven, and 100 shattered locations. Historical DOTLAN observations supply the nullsec
composition, with the original empire quarter as the Pochven fallback. Observations in all 383 reachable
DOTLAN region-list results were cross-checked against this ice roster. Ten ore and ice profiles use the
shared resident Sleeper defender owner and their pinned warp-start delay. Gas includes the 41 nullsec
Cytoserocin nebulae in their documented regions or constellations.

The exporter reads pinned dungeon archetypes, room-local deposit positions and whole resource units.
An eligible system has one ordinary site slot per family. Ore and gas retain a three-day lifetime and a
ten-minute replacement cooldown. Empire, nullsec and former empire ice remains until depletion and
returns six hours later. Shattered ice uses a finite lifetime with the same six-hour replacement cooldown.
Replacement, harvesting and defender retirement commit together. Remote Agency ore counts reveal the
availability of eligible systems without spawning their sites. The scanner publishes the local ore and
ice anomalies and probe-resolved gas signatures under their native archetypes.

On a full paid Cytoserocin cycle, a blast profile can damage nearby ships and drones through the same
resistance, loss settlement and notifications as other environmental damage. The blast and harvested
inventory settle together. Elemental damage values come from observed nebula behavior. Eden uses a 10%
roll and a 15 km reach from the cloud surface as local calibration. The larger two Spacious Nebula
clouds carry its reported hazardous variant. Thick, Vaporous, Small and Saintly lack a confirmed blast
profile. The catalog does not provide Tranquility's global spawn rates, exact blast geometry or proc
probabilities. Gated beginner mining layouts, phased fields and rare mining escalations remain separate
encounter mechanics.

[CCP Catalyst mining content](https://www.eveonline.com/news/view/catalyst-expansion-notes#Mining-Content) ·
[CCP resource realignment](https://www.eveonline.com/news/view/resources-realigned) ·
[UniWiki ore anomalies](https://wiki.eveuniversity.org/Asteroids_and_ore#Ore_anomalies) ·
[UniWiki ice distribution](https://wiki.eveuniversity.org/Ice_harvesting#Ice_distribution) ·
[DOTLAN systems](https://evemaps.dotlan.net/region) ·
[UniWiki shattered system roster](https://wiki.eveuniversity.org/List_of_Shattered_Systems) ·
[UniWiki wormhole sites](https://wiki.eveuniversity.org/Wormhole_sites) ·
[UniWiki Pochven](https://wiki.eveuniversity.org/Pochven#Mining_sites_in_Pochven) ·
[UniWiki Cytoserocin observations](https://wiki.eveuniversity.org/Gas_cloud_harvesting#Cytoserocin)

EVE.js 261108.1 supplied the behavioral comparison for ice, ore and gas admission. Reviewed
`iceSystemAuthority.js` SHA-256 prefix `9018F1373F6D6A5B`, `oreAnomalySecurityAuthority.js`
`BCA5D8C8F6FD390A`, and `kspaceGasPlacementAuthority.js` `75914D7B6623D68F`. The archived DOTLAN
ice roster SHA-256 prefix is `98A179602A4AFD2F`. Build 3662168
`evedungeons/client/anomalyTracker.py` SHA-256 prefix `92028E6EA8F86B72` confirms the local dungeon
archetype and the remote known-site versus count distinction. `tools/Export-MiningCatalog.py` reproduces
the site and fixture data from a read-only pinned SQLite catalog.

**Automated validation.** The exact border ore, ice catalog and paid gas blast cases passed. They exercise Agency
discovery and identity, resource geometry, depletion, restart, and explosion timing and damage. The build and test
details are recorded in the [feature audit](../feature-audit-3662168.md#mining-compression-and-salvage-update-december-2-2026).

### Warping to mining sites

`beyonce.CmdWarpToStuff("item", siteID)` resolves a saved mining-site ID against active sites in the
pilot's current system. The flight handler uses the same site position and landing obstacles as
`CmdWarpToStuff("scan", targetID)`. Both paths require a 100% result for signatures and reject sites
that are unavailable in the current system.

The failing build-3662168 request used a numeric mining-site ID and `minRange=0`, recorded in
Eden commit `97070231`. The pinned client inspection in the [Agency notes](agency.md#sovereignty-ore-discovery)
records the scanner target form. The local EVE.js `beyonceService.js` snapshot (SHA-256 prefix
`37c8064f988d`) also handles numeric instance targets and scanner targets.

**Automated validation.** The exact method filters below passed six cases in 14.99 seconds after a
warning-free 18.93-second solution build. The tests cover local mining sites by item and scan ID,
unknown targets, combat-anomaly routing, and per-pilot scan authorization. Before the fix, the mining
item route returned an unsupported call for an unknown site ID.

```text
FullyQualifiedName=Eden.Protocol.Tests.Exploration.AgencyTests.MiningSiteWarpResolvesLocalIceAndRejectsUnknownTargets
FullyQualifiedName=Eden.Protocol.Tests.Exploration.CombatAnomalyTests.WarpEntryPointsResolveCurrentSiteAndRejectStaleTargets
FullyQualifiedName=Eden.Protocol.Tests.Exploration.ProbeScanningTests.NativeLaunchScanNotificationsAndWarpRequireAPerPilotPerfectResult
```

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Warp to a local ore anomaly or ice field from its client listing.

## Known-space gas defenders

Twenty-three build-3662168 nebula layouts contain NPC entity anchors. Eden attaches their defenders to the saved gas
site using the same encounter owner as guarded wormhole reservoirs. The catalog supplies positions, acquisition ranges
and fixed sentry types. Crab Spider, Thick, Frosty, Snowy Owl, Moth and Arctic Fox use authored patrols assembled from
the pinned NPC types. The other layouts use faction patrols placed at the pinned anchors because their client records
give grouping IDs without the member tables.

The initial patrol appears on arrival where the encounter calls for a warp-in defense. The first paid harvest at
Frosty starts a fifteen-minute response deadline. Removing 500 units at Snowy Owl brings its patrol. Defenders and
pending responses retire with the last cloud or the site's expiry. Their internal encounter is excluded from remote
signature and combat site directories. The larger COSMOS layouts use their initial defense with Eden patrols;
scripted reinforcement thresholds belong to the individual encounters.
[Crab Spider](https://wiki.eveuniversity.org/Crab_Spider_Nebula) · [Thick](https://wiki.eveuniversity.org/Thick_Nebula) ·
[Frosty](https://wiki.eveuniversity.org/Frosty_Nebula) · [Snowy Owl](https://wiki.eveuniversity.org/Snowy_Owl_Nebula) ·
[Arctic Fox](https://wiki.eveuniversity.org/Arctic_Fox_Nebula)

**Automated validation.** `GasNebulaGuardTests.CrabSpiderDefendersSpawnOnceOnArrivalAndRetireWithTheLastCloud` passed in
14.73 seconds after a 13-second build. It verifies the reported transport and escort roster, once-only arrival,
parent deadline, checkpoint reopen and last-cloud retirement.

## Ice harvesting and public ice fields (November 9, 2026)

All **six static ice tools** in build 3662168 now fit and operate: Ice Harvester I/II/ORE
(16278, 22229, 28752) and Ice Mining Laser I/II/ORE (37450, 37451, 37452).
Native ship-group/type restrictions remain enforced, including barge harvesters and the
Perseverance's explicit laser allowance. Abyssal variants remain unavailable.
Ice tools accept raw group-465 blocks of 1,000 m³; ordinary ore tools reject ice, and ice tools
reject ore, gas and compressed ice. Collection chooses the dedicated ice hold, general mining
hold or cargo, where present. Activation requires space for at least one entire block.

A stopped partial cycle consumes its paid capacitor but extracts no ice, generates no critical
yield and removes no residue. Stopping at the completed deadline settles one completed cycle.
The base yield remains 1,000 m³; Mining/Astrogeology do not increase it. Native Ice Harvesting
skill effects 1190/1191 and applicable hull bonuses reduce duration. The pinned Precision and
Exploitation effects 12755/12757 explicitly select Ice Harvesting as well as Mining, so their
critical chance/bonus modifiers apply to completed ice cycles. Native critical output can add
blocks without removing extra stock, and still requires hold space. This follows the pinned
catalog where the older wiki's unconditional one-block wording differs.

The first location cohort contains **four high-security field layouts in 117 positively listed
ice systems**. Native dungeons 5496–5499 supply Blue Ice (21 rocks), White Glaze (19), Glacial
Mass (20) and Clear Icicle (19). Room-local positions come from the pinned catalog. Eden floors
the native fractional stock values to whole blocks and projects physical radius using its ore
geometry convention, square root of stock volume. These are explicit stock/geometry policies,
not a claim that client dungeon radius is measured retail reserve. Positive system lists come
from the corresponding UniWiki belt pages; Pochven entries are omitted. This is an admitted
subset, not complete low/null/wormhole distribution.

Ice fields appear in the onboard scanner and signal tracker as public anomalies with native
archetype 28. No probes are needed. They use the existing anomaly warp route and local solid,
lockable asteroid contacts; arriving does not create a combat encounter. The combat Agency
directory remains combat-only. Ice fields and gas signatures share saved site/deposit identity
in world version 132, but have separate resident views. Finite stock and depletion survive
restart/checkpoint. After the last block is collected, the site retires atomically and returns
**six hours later** with a fresh scanner identity and placement. Eden creates one field per
admitted system, retains unmined fields across restart without a downtime refill, and does not
expire them on a wall-clock lifetime. No ice-specific NPC waves, mining drones, compression,
boosts, low/null-security layouts or shattered-wormhole fields are supplied by this checkpoint.

References: [UniWiki Ice harvesting](https://wiki.eveuniversity.org/Ice_harvesting),
[Mining yield](https://wiki.eveuniversity.org/Mining_yield),
[Blue Ice Belt](https://wiki.eveuniversity.org/Blue_Ice_Belt),
[White Glaze Belt](https://wiki.eveuniversity.org/White_Glaze_Belt),
[Glacial Mass Belt](https://wiki.eveuniversity.org/Glacial_Mass_Belt), and
[Clear Icicle Belt](https://wiki.eveuniversity.org/Clear_Icicle_Belt), read November 9, 2026.
Build-specific tools, attributes and layouts are reproduced by `tools/Export-MiningCatalog.py`;
the fixture now contains 170 types and the resource file 20 layouts (16 gas, four ice).
The independently authored implementation reuses Eden's existing Blue/flight adapters;
[Carbon Blue af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp)
remains the serialization reference. No evejs source or content pack was imported.

**Automated validation:** Initial exact filter:
`FullyQualifiedName=Eden.Protocol.Tests.Mining.IceMiningTests.IceNeedsACompleteCycleAndUsesNativeCycleAndCriticalSkillsWithoutOreYieldBonuses`
passed one case in 6.11 seconds after correcting the expected Retriever role reduction.
The first field fixtures omitted non-starter geography, then incorrectly asserted gas contacts
were solid; both fixture assumptions were corrected. The warm-view fixture now warms both
families after initial site creation, which correctly invalidates the shared table dependency.
The corrected ice/cohort filter passed 8/8 cases in 10.00 seconds. All six actual tool/hull
pairs and both native deadline paths subsequently passed 8/8 in 9.14 seconds. Final stable
milestone checks and affected-test results are recorded below.

Tool and solution restore passed. The final solution build passed with zero warnings/errors in
0.87 seconds. An earlier overlapping build was blocked by the running test host's file locks;
it was rerun successfully after those tests completed. The affected filter below passed
**332/332 cases in 226.69 seconds**. It covers ore/crystals/gas/ice, activation and notifications,
resource rejection and holds, probe discovery, field identities, persistence/checkpoints,
small-hull bonuses, fitting/coverage and service registration. After replacing placement
literals with named constants, the exact four-layout field filter
`FullyQualifiedName=Eden.Protocol.Tests.Mining.IceMiningTests.PublicIceFieldsPersistFiniteSolidRocksAndRespawnOnlySixHoursAfterDepletion`
passed **4/4 in 6.88 seconds** on the final build.

```text
FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningCrystalTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTierTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.GasMiningTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.IceMiningTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.AsteroidFieldTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.NpcMiningTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.ResourceRenewalTests|FullyQualifiedName~Eden.Protocol.Tests.Exploration.ProbeScanningTests|FullyQualifiedName~Eden.Protocol.Tests.Exploration.CombatAnomalyTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SmallHullBonusTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipContentCoverageTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingConstraintTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting
```

Both Python policy suites passed (8 catalog checks in 0.974 seconds; 9 formatting checks in
0.029 seconds), and formatting/140-column verification passed for 1,458 files. The fixture and
resource-site export reproduced byte-for-byte; positive ice systems were checked against the
pinned security status. Coverage was regenerated: all six static tools and the Perseverance's
ice role are now recognized. Documentation targets/anchors, UTF-8, newlines and diff checks
passed. The full .NET suite was neither requested nor run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Inspect an ice field in the native onboard scanner; stop a
partial cycle, then complete one and inspect the mining hold; inspect crystal and gas tool
presentation if validating all three mining checkpoints. These are optional maintainer actions.

## Gas harvesting and Mykoserocin nebulae (November 9, 2026)

The five static gas scoops and three barge gas harvesters use their exact build-3662168 ranges,
capacitor costs, cycles, yields and residue. Scoops require turret hardpoints; harvesters enforce
their barge/exhumer restrictions. Gas Cloud Harvesting limits simultaneously active gas modules.
Catalog hull bonuses now feed gas operation, including the Venture's role yield and earned
Mining Frigate cycle reduction. Gas receives neither ordinary ore work-skill yield bonuses nor
critical ore. Full and manual partial cycles settle finite shared stock into a dedicated gas hold,
general mining hold or cargo, in that order where the hull supplies those holds.

The first resource-site cohort comprises all **16 unguarded Mykoserocin nebula templates** in the
pinned client, covering eight gas types. Clouds preserve native room-local positions and stock
(`dunRadius`, 1,000 or 2,000 units); physical radius comes from the gas type, not the stock value.
They are non-solid local contacts with target locks, native `miningClouds`/`effects.CloudMining`,
inventory changes and normal mining notifications. Gas has no dogma signature radius, so locking
uses its physical catalog radius. This fallback is an Eden compatibility policy, not a measured
retail lock-time assertion.

Known positive regional locations come from [UniWiki Gas cloud harvesting](https://wiki.eveuniversity.org/Gas_cloud_harvesting).
Its Mykoserocin location list is explicitly incomplete. Eden admits those positive regions only;
this does not claim the other regions are excluded on retail. One eligible signature per system,
three-day lifetime, deterministic template selection and ten-minute replacement after depletion
or expiry are explicit Eden scheduling policy. Core probes discover the normal gas/ladar signature;
resolution survives restart and expires with the site. Shared warmed site reads, including absent
results, do not issue SQL or calculate fittings. Paid collection and site depletion retire together;
saved deadlines and fresh scanner IDs prevent old resolution from revealing a replacement.

World version **132** adds mining-site and deposit-membership tables without changing belt rows,
owned items or existing production jobs. Mining sites do not become NPC ore-belt assignments.
Cytoserocin explosions, defended gas sites, wormhole fullerites, reactions and compression remain
unavailable. Gas tools reject the unsupported hazardous gas cohort. Adding gas does not supply
reaction facilities or grant industry inputs.

The read-only mining exporter now reproduces 158 fixture types and the 16 native templates.
Its positive-region table is independently authored from UniWiki; client geometry and stock come
from Eden's pinned catalog. No evejs code or content pack is imported. The evejs 261108.1 family,
target-signature fallback and native beam paths informed the investigation. Catalog effects 2726,
2727, 8313 and 8315 own the gas behavior. The older wiki's harvester timings yield to the pinned
catalog (for example, Gas Cloud Harvester I uses 100 seconds in this build). Existing Blue formats
remain checked against [Carbon Blue at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp).

**Automated validation:** Exact development filters:
`FullyQualifiedName=Eden.Protocol.Tests.Mining.GasMiningTests.GasHarvestingUsesItsOwnFamilyAndNeverReceivesOreSkillOrCriticalBonuses`,
`FullyQualifiedName=Eden.Protocol.Tests.Mining.MiningTests.NativeGasActivationTargetsNonSolidCloudAndUsesTheCloudBeam`,
and `FullyQualifiedName=Eden.Protocol.Tests.Mining.GasMiningTests.VentureUsesItsCatalogGasBonusesAndDepositsTheHarvestInItsMiningHold`.
All passed. The native fixture was corrected to place its cloud within the short gas range using
the authoritative movement checkpoint. A scan regression exposed the missing mining-site source
in completion/resolution reads; both now validate the saved mining site's lifetime and identity.
The earlier focused mining filter passed 65 cases in 21.55 seconds, before the final native,
scan, hazardous-gas rejection and checkpoint coverage. Final milestone results follow below.

Final tool/solution restores and solution builds passed with zero warnings/errors; the last build
took 4.12 seconds. The 346-case affected run completed in 226.80 seconds: **342 passed** and four
small-hull bonus cases failed because the generic test verifier had no gas-module probe. The
verifier now loads gas metadata only for affected hulls and tests their appropriate gas module.
The exact corrected case (`FullyQualifiedName=Eden.Protocol.Tests.Persistence.SmallHullBonusTests.EveryOperationalBonusChangesItsCatalogTargetByItsEarnedSkillAndRoleAmount&DisplayName~89648`)
passed in 8.75 seconds. The final filter below passed **23/23 cases in 14.90 seconds**, including
all four corrected hulls, gas-family rejection/holds, native site stock, expiry, replacements,
warmed SQL/connection/fitting counters, detached checkpoints and negative scanner identifiers:

```text
FullyQualifiedName~Eden.Protocol.Tests.Mining.GasMiningTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningRulesTests|(FullyQualifiedName=Eden.Protocol.Tests.Persistence.SmallHullBonusTests.EveryOperationalBonusChangesItsCatalogTargetByItsEarnedSkillAndRoleAmount&(DisplayName~89648|DisplayName~89647|DisplayName~89240|DisplayName~32880))
```

The earlier affected filter was:

```text
FullyQualifiedName~Eden.Protocol.Tests.Mining.GasMiningTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTierTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningCrystalTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.AsteroidFieldTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.NpcMiningTests|FullyQualifiedName~Eden.Protocol.Tests.Exploration.ProbeScanning|FullyQualifiedName~Eden.Protocol.Tests.Exploration.HackingWorldTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SmallHullBonusTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipContentCoverageTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingConstraintTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting
```

Both Python policy suites passed (8 catalog cases in 0.792 seconds; 9 formatting cases in 0.016
seconds). Formatting and the 140-column check passed for 1,457 files. The mining fixture and site
export reproduced byte-for-byte, the production coverage report was regenerated, and added
documentation links and diff whitespace checks passed. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Scan a gas signature and inspect its name; approach a cloud and
inspect its appearance and beam; inspect gas delivery and a short cycle on a legitimately fitted Venture.

## Modulated ore mining and crystals (November 9, 2026)

The three published static modulated miners (17912, 18068 and 24305) now fit and mine ordinary ore.
All **66 published ordinary mining crystals** in group 482 use their build-3662168 type lists and
fitted modifiers: yield, duration, capacitor cost and residue. A loaded crystal must match the
target's type list at activation and collection. A miner may operate without a crystal at its
lower base yield. Ship restrictions, skills, cargo capacity, shared finite deposits and safety
checks retain their owning operations.

Crystals use the existing real ammunition inventory and native sublocations. Loading consumes
one crystal from the selected owned stack; unloading preserves singleton identity and condition.
Successful full cycles and manual short cycles apply catalog volatility and damage. Shattering
removes the saved charge and sends its final damage before quantity zero. Mining information and
loaded-charge changes expose the modified attributes. Paid cycles reject duplicate starts,
collection replay and crystal changes during an active cycle or reload.

This checkpoint does not enable Mercoxit, its group-663 crystals, standalone deep-core lasers,
cloud hazards, mining drones, gas or ice. The two modulated deep-core tools can mine ordinary ore;
their Mercoxit role remains pending. Manufacturing admission does not grant materials or equipment.

References: [UniWiki Mining yield](https://wiki.eveuniversity.org/Mining_yield),
[Crystal damage](https://wiki.eveuniversity.org/Crystal_damage), pinned catalog effects 804/1200/1212/8206
and type-list attribute 3148. The local evejs 261108.1 mining-family, crystal-target and wear paths
informed the comparison; no evejs code or content is imported. Existing tuple, float and notification
encoding was checked against [Carbon Blue at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp).
The read-only `tools/Export-MiningCatalog.py` reproduces the 144-type automated fixture from the
pinned catalog, including required skills, crystal lists and exact effects.

**Automated validation:** Exact development filters were
`FullyQualifiedName=Eden.Protocol.Tests.Mining.MiningCrystalTests.MatchingCrystalChangesYieldAndPersistsWearAcrossShortCycleAndReload`
and `FullyQualifiedName=Eden.Protocol.Tests.Mining.MiningTests.ModulatedMiningManualStopPublishesNativeCrystalDamageAndRemovesShatteredCharge`.
Both passed. Development corrections addressed missing imports, the modulated miner's turret effect,
the distinction between volatility chance and damage, and an old capacitor test that started
overlapping cycles. The focused mining filter then passed 58 tests in 23 seconds, before the final
additional rejection and native notification coverage. Final milestone checks are recorded below.

Tool restore, solution restore and solution build passed with zero warnings/errors (build 6.07 seconds).
The affected mining, ammunition, asteroid renewal, catalog fitting, fitting constraints/capabilities,
ship coverage, small-hull bonuses, typed inventory and hosting filter passed **290/290 tests in
199.63 seconds**. This precedes the final audit-only correction marking the two modulated deep-core
tools partial; its focused follow-up is recorded with the remaining checks below. The regenerated
ship-content report also refreshes previously implemented probe and hacking coverage; those are not
new mining features.

Final audit follow-up filter:
`FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningCrystalTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipContentCoverageTests`.
It passed **18/18 tests in 11.55 seconds**, following a clean solution build in 4.76 seconds.
The broader filter was:

```text
FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningCrystalTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTierTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.AsteroidFieldTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.ResourceRenewalTests|FullyQualifiedName~Eden.Protocol.Tests.Ammunition|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogFittingReadTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingConstraintTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingCapabilityRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipContentCoverageTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SmallHullBonusTests|FullyQualifiedName~Eden.Protocol.Tests.Docking.TypedInventoryTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting
```

Both Python policy suites passed (8 catalog cases in 0.772 seconds and 9 formatting cases in
0.019 seconds). Formatting and the 140-column check passed for 1,450 files. The fixture and
production coverage exports were regenerated, added documentation targets and diff whitespace checks
passed. No full .NET regression suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Inspect loaded-crystal mining attributes; short-cycle a modulated
miner and inspect crystal condition; inspect the native charge removal after a crystal shatters.

These records preserve milestone evidence and historical observations. Dates, schema versions, test results and live acceptance apply to the recorded change; they do not establish acceptance of later changes.

## Contents

- [Catalog-wide station production (November 9, 2026)](#catalog-wide-station-production-november-9-2026)

- [Science integration on main (November 9, 2026)](#science-integration-on-main-november-9-2026)

- [LP-wallet nearest-station lookup (November 9, 2026)](#lp-wallet-nearest-station-lookup-november-9-2026)

- [Science jobs (November 8, 2026)](#science-jobs-november-8-2026)

- [LP-store Resource Wars presence read (November 8, 2026)](#lp-store-resource-wars-presence-read-november-8-2026)
- [Loyalty point stores (November 8, 2026)](#loyalty-point-stores-november-8-2026)
- [PLEX history and multibuy structure discovery (November 8, 2026)](#plex-history-and-multibuy-structure-discovery-november-8-2026)
- [Currency redemption and loyalty wallets](#currency-redemption-and-loyalty-wallets)
- [Mining-laser fitting, November 2, 2026](#mining-laser-fitting-november-2-2026)
- [Persistent asteroid fields, November 2, 2026](#persistent-asteroid-fields-november-2-2026)
- [Civilian mining cycles, November 2, 2026](#civilian-mining-cycles-november-2-2026)
- [Station ore reprocessing](#station-ore-reprocessing)
- [Immediate station market and personal wallet](#immediate-station-market-and-personal-wallet)
- [Mining upgrades and regional trade history, November 2, 2026](#mining-upgrades-and-regional-trade-history-november-2-2026)
- [Manufacturing from mined minerals, November 2, 2026](#manufacturing-from-mined-minerals-november-2-2026)
- [Tech I module manufacturing](#tech-i-module-manufacturing)
- [Full catalog testing market (world version 28)](#full-catalog-testing-market-world-version-28)

## Catalog-wide station production (November 9, 2026)

Personal station manufacturing now uses a shared immutable catalog recipe index instead of the starter hull, Tech I, small-hybrid and selected-module whitelists. Of **4,890 manufacturing definitions**, **4,049** have published blueprint/product types, one positive output, a positive duration, nonempty valid material inputs and valid required skills. Exclusions are **809 unpublished blueprints, 3 unpublished products, 24 invalid output/time definitions, 4 invalid skill definitions and 1 invalid material definition**. This is recipe admission before station restrictions, not a claim that every input can be acquired or every product can be flown/used. Every owned installation independently resolves the same indexed recipe and validates skills, quoted quantities/time/fees, blueprint location/ownership, available inputs, licensed runs and slots. Ordinary packaged outputs follow existing inventory, contracts, trade and production-claim market unlock behavior. Unlocking still occurs on successful claim, not installation or readiness.

The reproducible [production audit](../production-catalog.json) includes all manufacturing definitions and exclusions, source fingerprints, complete recipes and representative pinned metadata. Regenerate from the read-only build-3662168 catalog:

```powershell
python tools/Export-ProductionCatalog.py --catalog "$env:LOCALAPPDATA/Eden/catalog.sqlite"
```

Facility product filters and authoritative installation checks share typed station restrictions. Titans and supercarriers cannot be built in NPC stations. Carriers, dreadnoughts (including lancers), force auxiliaries, capital industrial ships and command carriers require low/null security; missing security rejects these capital jobs. The native security boundary is raw **0.45**, consistent with displayed high-security classification. Freighters, jump freighters and ordinary industrial command hulls retain high-security manufacturing. Originals use the client's ceil-of-30-days run limit; manufacturing copies use the lesser of licensed remaining runs and the hard cap, matching the pinned `Manufacturing.job_max_runs` override. The server retains checked output/inventory integer limits.

The Industry blueprint browser and individual reads now include ancient relics (category **34**). Native `industryCommon.BlueprintInstance` marks relics as non-original independently of the physical quantity sentinel; replies retain the actual stack quantity and expose it as available attempts. Invention reserves the relic stack through the existing installed-job guard, consumes catalog datacores/decryptors and skills, and saves selected output, probability, output ME/TE/runs and individual success outcomes once. Finish or cancellation consumes one physical relic per attempt, preserves unreserved units, removes exhausted stacks, releases the science slot and cannot reroll or duplicate output. Installed relics cannot move, merge, enter contracts or be trashed; Stack All leaves them untouched. Blueprint copies retain their separate licensed-run accounting.

World version **130** adds missing positive economic reference prices for valid manufacturing inputs while preserving every existing saved price override and service-cost policy. Defaults use the pinned catalog base price where positive, then the existing dated November-8 market snapshot's sell quote. These are explicit Eden installation-valuation defaults, not imported live adjusted-price claims. The same saved prices are sent to the native price adapter and used for component costs. This backfill creates no items, NPC offers, wallet credits or finished products. Priced science valuations now reject missing material prices rather than treating an absent component as free. Historical insurance policy and hull-admission scopes are unchanged.

Material-source gaps intentionally remain unobtainable by maintainer request. This milestone introduces no moon, gas, ice, planetary, wormhole, exploration-reward or alternate NPC input supply. Jobs remain personal and station-local; corporation jobs, remote jobs, reaction facilities and supercapital infrastructure are separate unimplemented systems. Manufacture does not grant assembly, fitting, flight or structure deployment support to its product. These boundaries prevent a broader recipe list from implying a complete acquisition or operational chain.

Gameplay references: [EVE University manufacturing](https://wiki.eveuniversity.org/Manufacturing), [Tech III production](https://wiki.eveuniversity.org/Tech_3_Production), [CCP manufacturing](https://support.eveonline.com/hc/en-us/articles/203210292-Manufacturing), [blueprints](https://support.eveonline.com/hc/en-us/articles/203269951-Blueprints), [invention](https://support.eveonline.com/hc/en-us/articles/203210642-Invention) and [ancient relics](https://support.eveonline.com/hc/en-us/articles/203210662-Ancient-Relics). Inert inspection used installed build-3662168 `code.ccp`, SHA-256 **76E969D2CDE0AC25359F0F9194725F741C5DB5D6C24F552B72B2184457DA6DC4**, especially `industry/activities/manufacturing.pyj`, `invention.pyj`, `reaction.pyj`, `industry/const.pyj`, `eve/client/script/industry/blueprintSvc.pyj` and `eve/common/script/util/industryCommon.pyj`. The earlier science record documents its comparison to the stock archive. Consulted [Carbon Blue Marshal.cpp at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp); native dictionary/tuple/KeyVal adapters and the codec are unchanged. No client Python code was executed.

**Automated validation:** Exact development filter `FullyQualifiedName=Eden.Protocol.Tests.Industry.IndustryTests.FacilityProductListRequiresPublishedRecipesAndRejectsUnpublishedProducts` passed one case in 6.67 seconds after a 6.05-second build. Before final additions, `FullyQualifiedName~Eden.Protocol.Tests.Industry.Production|FullyQualifiedName~Eden.Protocol.Tests.Industry.ManufacturingRulesTests` passed **49 cases in 19.82 seconds**. Development failures corrected nullable catalog-array handling and missing fixture data for invalid recipes, the invention probability type list and the selected advanced-price input. The final validation covers those corrections and subsequent exhausted-relic/locking coverage.

Final tool restore, solution restore and solution build passed with zero warnings/errors (build **3.65 seconds**). The affected filter below passed **392/392 tests in 4 minutes 35.63 seconds**, covering catalog admission, representative T1/T2/T3/components/structures, native facility and relic replies, capital rejection, quoted fees and rollback, unavailable inputs, blueprint/relic reservation, cancellation, exhaustion, exactly-once delivery/unlocks, current-save migrations, inventory/contracts, markets, explorer production, hosting and the existing mined-input trade/loss/replacement chains:

```text
FullyQualifiedName~Eden.Protocol.Tests.Industry|FullyQualifiedName~Eden.Protocol.Tests.Economy|FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.Inventory|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ContractTests|FullyQualifiedName~Eden.Protocol.Tests.Docking.TypedInventoryTests|FullyQualifiedName~Eden.Protocol.Tests.Exploration.ProbeScanningTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting
```

Both Python policy suites passed (**8 catalog cases in 0.789 seconds; 9 formatting cases in 0.016 seconds**). Formatting and the 140-column check passed for **1,418 files**. The production audit reproduced byte-for-byte; changed text encoding/newlines/whitespace, added documentation targets/anchors and diff checks passed. The full .NET suite was neither requested nor run; native rendering, gameplay feel, unobtainable inputs and unavailable facilities are outside automated acceptance.

**Live acceptance:** Not performed; agent client testing is disabled. Native Industry rendering, input and presentation remain unverified.

**Optional maintainer checks:** Inspect native manufacturing filters in a high-security and low-security factory; complete a copy-backed advanced job and inspect the delivered product; inspect an ancient-relic invention job's remaining units and result presentation. Use a copied save and existing legitimate inputs.

## Science integration on main (November 9, 2026)

The science implementation from `d02fadd2c5ab86386dfabb5401b3bc6a74497f2b` is integrated with newer inventory, market and exploration changes. World version **129** adds science metadata to version-128 saves without resetting inventory or paid manufacturing jobs; preexisting originals default to ME 0 / TE 0 and unlimited runs. The explorer production fixture supplies the new invention randomness dependency explicitly. The earlier [science record](#science-jobs-november-8-2026) retains its original branch validation and scope. Missing raw-material sources remain unobtainable by maintainer request; no NPC substitutes are introduced.

References: [EVE University Industry](https://wiki.eveuniversity.org/Industry), [CCP manufacturing](https://support.eveonline.com/hc/en-us/articles/203210292-Manufacturing), the pinned build-3662168 catalog/client, and unchanged native adapters checked against [Carbon Blue Marshal.cpp at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp). No client was launched.

**Automated validation:** The exact development filter `FullyQualifiedName=Eden.Protocol.Tests.Industry.ScienceJobTests.CopiesInheritResearchManufactureWithDiscountsAndExhaustExactlyOnce` passed one case in 6.86 seconds after a 4.10-second build. The science/rules filter `FullyQualifiedName~Eden.Protocol.Tests.Industry.Science|FullyQualifiedName~Eden.Protocol.Tests.Industry.ManufacturingRulesTests` passed 46 cases in 18.87 seconds. Tool/solution restores and the solution build passed with zero warnings/errors (build 1.02 seconds). The affected filter below passed **354 cases in 4 minutes 20 seconds**:

```text
FullyQualifiedName~Eden.Protocol.Tests.Industry|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ContractTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.Inventory|FullyQualifiedName~Eden.Protocol.Tests.Docking.TypedInventoryTests|FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~Eden.Protocol.Tests.Economy|FullyQualifiedName~Eden.Protocol.Tests.Exploration.ProbeScanningTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting
```

This run covered the integration on `563f0766`, before the incoming skill-bonus builder `454c20b8`. After merging that incoming commit, the solution build passed again (zero warnings/errors, 6.54 seconds) and `FullyQualifiedName~Eden.Protocol.Tests.Industry.Science|FullyQualifiedName~Eden.Protocol.Tests.Industry.ManufacturingRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Administration.SkillBonus|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **108 cases in 18 seconds**. The first integration build exposed the explorer fixture's missing randomness argument, corrected before successful runs. Both Python policy suites passed (8 catalog cases in 0.982 seconds; 9 formatting cases in 0.025 seconds), formatting/140-column verification passed for 1,412 files, and diff checks passed. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Inspect research, copying and invention in the native Industry window after upgrading a copied save.

## Personal LP balances across system jumps

The reported Wallet Overview showed 160,000 Caldari Navy LP in Jita. A resident regression warmed Jita's wallet view, doubled
the balance in Perimeter, and reproduced the 160,000 LP reply on returning to Jita. Wallet commits invalidated the current system's
cache, leaving older balances in systems the pilot had visited.

Eden now caches personal LP by pilot across all systems. The resident world invalidates that pilot's view on a committed balance change,
and the Wallet read and notification poll use the same snapshot. Travel preserves the issuer balances and emits no LP change by itself.

In pinned client build **3662168** (archive SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**),
`LoyaltyPointsWalletSvc._LoadCharacterLPData` reads the per-issuer tuples from `LPSvc.GetAllMyCharacterWalletLPBalances`.
`LPBalancePanel.GetScrollEntries` uses those amounts and resolves the nearest store independently. The local EVE.js **261108.1**
reference's `GetAllMyCharacterWalletLPBalances` also reads character-owned issuer balances without using system membership.
[EVE University Wallet and LP behavior](https://wiki.eveuniversity.org/Loyalty_Points)

### Automated validation

The exact `PersonalLpCreditStaysVisibleWhenReturningToJita` test reproduced the stale balance before the fix and passed
afterward in 18.77 seconds. It verifies both sides of the Jita–Perimeter gate, an LP credit notification, a second issuer's
unchanged points, and no travel-induced notification. The solution built in 10.59 seconds with zero warnings or errors.
The focused filter below passed 61 cases in 33.65 seconds. The catalog and formatting policy suites passed 8 and 9 cases,
respectively. Formatting verification and the line-width check also passed.

```text
FullyQualifiedName~LoyaltyWalletServiceTests|FullyQualifiedName~LoyaltyStoreTests|FullyQualifiedName~CorporationLoyaltyTests|FullyQualifiedName~StationDirectoryTests|FullyQualifiedName~GateActivityProtocolTests|FullyQualifiedName~PilotBindingsTests
```

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

Keep Wallet Overview open and compare the same issuer's LP before and after a gate jump into Jita.

## LP-wallet nearest-station lookup (November 9, 2026)

The maintainer supplied an LP-wallet screenshot showing `Unsupported local call stationSvc.GetStationsForOwner`. Inert inspection of the pinned build-3662168 archive (SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**) confirmed that `LPStoreSvc.GetNearestDockableWithLPStoreForCorp(corpID)` calls this method with one corporation ID, iterates attribute-bearing rows, groups `stationID` values by `solarSystemID`, and chooses a destination through the client's existing jump-count logic. The [EVE University LP guide](https://wiki.eveuniversity.org/Loyalty_Points) also describes the wallet's nearest-station display. Consulted [Carbon Blue Marshal.cpp at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) for native value preservation; no codec changed.

The selected-pilot station-directory handler now returns matching catalog stations as a native `eve.common.script.sys.rowset.Rowset` with the consumed `stationID` and `solarSystemID` columns in stable station order. This public owner lookup is independent of pilot location and LP balance. An owner without catalog stations receives an empty rowset. Malformed/nonpositive/out-of-range owners, extra arguments and unexpected keywords reject. Player structures, Resource Wars station selection and pirate forward-operating bases retain their separate owners.

### Automated validation

Exact development filter: `FullyQualifiedName=Eden.Protocol.Tests.Docking.StationDirectoryTests.LpWalletCanReadIssuerStationsForNativeNearestStoreLookupWithoutChangingBalances`. The first executable regression reproduced the unsupported route; the correction passed **2/2 docked/space cases in 7.61 seconds**. Coverage follows LP-balance retrieval with the issuer-station lookup, verifies rowset columns and integer values, includes remote stations, excludes another owner in the same system, covers unknown owners/malformed calls, preserves selection gating, and verifies unchanged balances with no notifications.

Final tool restore, solution restore and solution build passed with zero warnings/errors. The affected filter `FullyQualifiedName~StationDirectoryTests|FullyQualifiedName~LoyaltyWalletServiceTests|FullyQualifiedName~LoyaltyStoreTests|FullyQualifiedName~MarketReadCompatibilityTests|FullyQualifiedName~ContractServiceTests|FullyQualifiedName~PilotBindingsTests|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **96/96 tests in 32.84 seconds**. Both Python policy suites passed (**8/8** catalog and **9/9** formatting cases in **1.19 seconds** combined). Formatting verification, the 140-column check and `git diff --check` passed; policy plus formatting verification took **20.18 seconds**. No full .NET suite was requested or run.

### Live acceptance

Not performed; agent client testing is disabled. The screenshot records the original failure; native wallet rendering and destination actions remain unverified in a running client.

### Optional maintainer checks

Restart the server with the updated build and reopen the LP-wallet overview; verify the corporation balance and nearest station display without the unsupported-call dialog.

## Science jobs (November 8, 2026)

Personal industry now supports material-efficiency research (**4**), time-efficiency research (**3**), copying (**5**) and Tech II invention (**8**) at the pilot's current NPC station when its catalog operation supplies laboratory service **15**. Manufacturing still requires service **14**. Facility replies advertise actual services and science product categories; empty category/type filters would otherwise produce an empty compatible-blueprint set in the native client. Both services can open the shared window, but each installation independently checks the requested service. Remote installation/delivery, corporation science, Upwell facilities, reactions, Tech III relic reverse engineering and R&D-agent datacore farming remain outside this milestone.

Research and copying require an owned original in personal Item Hangar; invention requires an owned copy with enough remaining runs and the catalog's trained science/encryption skills. ME research adds one percentage point per level up to **10**; TE research adds two up to **20**. Incremental research times use `industry.const.RESEARCH_TIMES` starting at the original's current level, including the native base-time run limit. Copy jobs multiply catalog copy time by copies and licensed runs, enforce `maxProductionLimit` per copy and the native **500-copy** limit, and inherit the original's ME/TE. Science, Research, Metallurgy and Advanced Industry apply their catalog bonuses. One base laboratory slot plus Laboratory Operation and Advanced Laboratory Operation bonuses is shared by all four science activities; ready, undelivered jobs retain their slot. Manufacturing has a separate slot pool.

Invention selects a catalog output, consumes the exact datacores and at most one owned generic decryptor per attempt, and limits attempts to the available copy runs and native **500-attempt** limit. Chance uses the catalog base probability multiplied by one plus required skill contributions: `level / 30`, or `level / 40` for skills in pinned type list **799**, then the decryptor probability multiplier, clamped to `[0,1]`. All 74 multi-output invention recipes in the pinned catalog have equal base probabilities across their outputs. Each successful attempt produces its own copy with catalog output runs plus the decryptor run modifier, base **ME 2 / TE 4** plus decryptor modifiers, independent of source research. Outcomes are chosen once during installation and saved transactionally. Changing skills, reconnecting, restarting or retrying delivery cannot reroll them. Public job replies disclose successful runs on delivery.

Installation atomically consumes materials, reserves one original/copy, validates native time/material/fee quotes and charges the personal wallet. Stacked originals split one item for the job. Delivery applies research or creates separate singleton copies exactly once. Copy runs stay reserved while installed and are consumed at delivery or cancellation; exhausted copies disappear. Cancellation releases the blueprint and slot, consumes reserved runs and retains paid materials/fees without producing output or partial research. The existing manufacturing path now accepts copies, applies inherited ME to the whole material batch with the native two-decimal rounding/minimum-per-run rule, and applies TE to duration. Half-second manufacturing durations now follow pinned Python rounding. Manufacturing product admission remains the existing starter hull/module/ammunition cohorts; possessing an invented Tech II copy does not enable a new manufacturing cohort or grant inputs.

World schema **114** adds saved blueprint ME/TE/remaining runs, science job activity/output/chance/outcome fields, and blueprint metadata in contract snapshots. Existing items default to unresearched originals and old jobs remain manufacturing. Inventory uses native quantity **-2** for copies, distinct from assembled originals (**-1**), and preserves metadata through movement and contract ownership transfers. Copies and researched originals remain singleton items and cannot merge into packaged originals or sell as ordinary market stacks. Job/blueprint notifications and the industry material monitor reuse existing named adapters.

Paid science follows Eden's saved service-cost policy. Valuation is **2%** of unresearched manufacturing input value, multiplied by incremental research units, copy licensed runs/copies, or invention attempts; invention values the selected output blueprint. Missing adjusted material prices contribute zero as in the client. The existing saved system manufacturing index is explicitly reused for every science activity as an offline-world policy, with **0.25%** NPC tax, pinned Alpha/security charges and **4%** SCC surcharge, discounted to **2%** for ME/TE research. Dynamic, separately measured activity indices remain pending. Development saves with service charges disabled retain zero fees. Science payments use native journal types **57–60**; paid jobs and cancellations are never billed twice.

References: [EVE University Research](https://wiki.eveuniversity.org/Research), [Invention](https://wiki.eveuniversity.org/Invention) and their supporting [CCP activity/job-type](https://support.eveonline.com/hc/en-us/articles/203210272-Activities-and-Job-Types), [copying](https://support.eveonline.com/hc/en-us/articles/203210602-Copying) and [invention](https://support.eveonline.com/hc/en-us/articles/203210642-Invention) guides. Inert inspection used build **3662168** stock `code.ccp`, SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`: `industry.const`, activity implementations, `job`, `blueprint`, `industryCommon` and `appConst`, reconciled with the typed blueprint/skill/decryptor/type-list/station catalog. The installed archive hashes to `76E969D2CDE0AC25359F0F9194725F741C5DB5D6C24F552B72B2184457DA6DC4`; recursive comparison confirmed equal bytecode, constants, symbols and argument metadata for the 28 inspected modules. The unchanged Blue dictionary/tuple/KeyVal adapters were checked against [Carbon Blue Marshal.cpp, revision af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp). No game or client Python code was executed and no installed runtime save was modified.

**Automated validation:** tool and solution restores passed; the final solution build passed with zero warnings/errors in **0.82 seconds**. The final focused selection passed **163 tests** in **47.10 seconds** (feature build **1.49 seconds**). Both Python policy suites passed (**8 catalog** and **9 formatting** tests); formatting verified **1,205 files**, line-width/diff checks passed, and a fresh catalog-access audit found zero violations. No full .NET suite was requested or run. Initial exact development filters selected `IndustryTests.MaterialsBecomeAReadyJobThenDeliverRealAmmunitionExactlyOnceAcrossRestart`, `ScienceJobTests.CopiesInheritResearchManufactureWithDiscountsAndExhaustExactlyOnce` and `ScienceJobTests.NativeScienceRequestsRepliesAndNotificationsRoundTripThroughBlue`. Coverage includes all eight generic decryptor profiles, deterministic invention success/failure, fees and rollback, native replies/notifications, independent slots, competing installs/deliveries, blueprint inventory/contracts, and legacy/version-113 migration/reopen. A migration ordering failure found during development was corrected; all four affected legacy cases and the final selection passed.

Final filter, run through `tools/Test-Feature.ps1 -Filter`:

```text
(FullyQualifiedName~Eden.Protocol.Tests.Industry|FullyQualifiedName~Eden.Protocol.Tests.Economy.EconomicLifecycleTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ContractTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.InventoryStackSplitTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.InventoryPersistenceTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotInventoryTests|FullyQualifiedName~Eden.Protocol.Tests.Docking.TypedInventoryTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting.ServerServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting.GameplayDependenciesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting.DataModelOwnershipTests)&FullyQualifiedName!~RenewalRunsWithoutPilotsIsBoundedAndIdempotentAndRefreshesResidentViews&FullyQualifiedName!~MinedInputsBuildTradeFitLoseAndReplaceEachStarterRoleWithoutDevelopmentPurchases
```

An earlier dependency run passed **121 of 122** tests in **258.88 seconds**, including the three long mining/production/trade/ship-loss cases; it preceded the final rounding and migration refinements. Its only failure, `EconomicLifecycleTests.RenewalRunsWithoutPilotsIsBoundedAndIdempotentAndRefreshesResidentViews`, also fails unchanged at baseline **0fd8ab1** because it invokes startup reconciliation on a running world. The exact baseline run failed in **6.86 seconds**. That unrelated failure is excluded from the final filter; the long cases were not repeated. Ignored `artifacts/feature-tests/results/ab4f212ad8334bc28cff3cca9e2a387f/tests.trx` records the final selection.

Live acceptance: **Not performed; agent client testing is disabled.** Native rendering, input and gameplay feel are unverified.

Optional maintainer checks: open Industry at a laboratory-only station; research/copy an owned original and manufacture from a copy; deliver a completed invention job and inspect its success/failure and decryptor output presentation.

## Nearest Resource Wars loyalty stores

`RWManager.get_closest_rw_stations(solarSystemID)` returns a dictionary of Resource Wars issuer corporation IDs to NPC
station IDs. The directory uses published station operations and the same system faction and security rules as
loyalty-store purchases. It selects the nearest eligible station by stargate jumps, using station ID to break ties.
Issuers with no reachable station are omitted. Catalog updates invalidate the cached directory.

Build **3662168** `resourcewars/client/iconlabelview.pyj` and `eve/client/script/ui/station/loyaltyPointStore/lpStoreSvc.pyj`
send the selected pilot's solar system ID. `resourcewars/common/const.pyj` defines the four issuer IDs. EVE.js
**261130.2** `rwManagerService.js` corroborates the integer-keyed dictionary.
[EVE University Resource Wars](https://wiki.eveuniversity.org/Resource_Wars) ·
[CCP Resource Wars introduction](https://www.eveonline.com/news/view/introducing-resource-wars)

`ResourceWarsStoresTests.ResourceWarsStoreDirectoryUsesReachableLoyaltyStationsWithDeterministicTies` passed in
19.60 seconds after a 41.14-second isolated build. The test covers local and neighboring issuers, a lower-ID station
without the right service, a disconnected system, tie-breaking and invalid arguments.

## LP-store Resource Wars presence read (November 8, 2026)

A user-provided native screenshot after the store implementation reported `Unsupported local call RWManager.solarsystem_contains_rw_instances`. Inert inspection of build **3662168** `EveCommandService.OpenLpstore` shows that, after the station-service check, the client calls `RWService.get_rw_corp_for_faction_and_system` before constructing the store tabs. Its `is_rw_system` helper invokes this remote method with **zero arguments** and consumes its truth value. `FirstCompletionTracker._should_highlight_lp_store` uses the same read. This prerequisite was missing from the initial automated opening sequence.

The original compatibility release returned native **False** for the exact zero-argument call. The [expedition](#resource-wars-expedition) now gives the same read a resident source. The selected-pilot route accepts omitted or empty keywords. Supplied arguments and nonempty keywords reject. Repeated reads while docked or in space leave gameplay state untouched.

References: the same pinned `code.ccp` hash and Carbon primitive-boolean adapter reference recorded in the store implementation below; inert inspection of `eve/client/script/ui/eveCommands.pyj`, `resourcewars/client/rwservice.pyj` and `resourcewars/client/firstcompletiontracker.pyj`; [EVE University Resource Wars](https://wiki.eveuniversity.org/Resource_Wars), whose historical description explains the additional faction store tab. The screenshot establishes the reported missing call; it does not establish agent client acceptance.

**Automated validation:** exact development filter `FullyQualifiedName=Eden.Protocol.Tests.Market.LoyaltyStoreTests.ResourceWarsPresenceReadReturnsNativeFalseWithoutChangingLoyaltyState` passed two docked/space cases in **3 seconds**. The native opening regression now exercises station binding, this presence probe, offer listing and a committed purchase in sequence. Coverage also checks preselection gating, native boolean type, repeated reads, empty/nonempty keywords, supplied system arguments, unknown methods, continued offer browsing and unchanged saved funds/items/receipts/notifications. Final filter `FullyQualifiedName~LoyaltyStoreTests|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~PilotBindingsTests|FullyQualifiedName~MarketReadCompatibilityTests|FullyQualifiedName~LoyaltyWalletServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, with `xUnit.MaxParallelThreads=4`, passed **68 cases in 8 seconds**. Tool/solution restores, solution build (zero warnings/errors), both Python suites (**8 catalog**, **9 formatting**), formatting (**1,199 files**), documentation links/anchors and diff checks passed. The required sequence took **32.81 seconds**; ignored `artifacts/loyalty-rw-validation/` retains the logs/TRX. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Reopen the station LP store and confirm it advances past this presence read into its offer tabs.

## Resource Wars expedition

`EDEN_RESOURCE_WARS_SYSTEM` enables one original expedition in the configured Caldari high-security system. Eden
publishes it as a Resource Wars anomaly through the normal signal tracker. Pilots warp to its acceleration gate and
activate it to reach an off-grid mining pocket. Arrival starts a shared twelve-minute timer. Up to three pilots can
mine two finite Polycrase rocks with fitted mining lasers while a Guristas frigate defends the field. The expedition's
Orca cargo bay takes Polycrase from an entrant's active hull and credits the shared 1,200-unit objective.

`RWManager.solarsystem_contains_rw_instances()` returns a Python Boolean for the selected pilot's current system.
`XmppChatMgr.EnsureResourceWarsChannelExists(instanceID)` creates the native `resourcewars_<instanceID>` channel
for an entrant. The XMPP server checks the same current membership for joins, messages and rosters. The server
revokes access on departure, completion and expiry. The entry notice starts the client timer and uses the native
hauler and asteroid state. The session emits native haul progress, completion and exit notices.

The resident transaction verifies ship ownership, range, cargo and units mined in this generation. It removes ore
and credits progress together. The closing deposit also grants each contributor 100,000 ISK, 100 loyalty points from
issuer 1000284, and a small issuer standing increase. The wallet and standing history use native references 131 and
448. Checkpoints preserve the run, its deadline and the atomic rewards. Completion or timeout retires the asteroids
and hostile, closes the room, and schedules a fresh site after two minutes. The anomaly, geometry and reward amounts
are Eden's local design.

Build **3662168** `resourcewars/client/rwservice.pyj` (`f0ca9153f275`) supplies the entry, progress, end and room calls.
`firstcompletiontracker.pyj` (`e611140cffa2`) reads the issuer standing transaction and `rewardsfeedback.pyj`
(`4c8e72da149f`) reads the reward dictionary. The mounted catalog supplies scanner archetype 47, generic name
531137, Polycrase type 46254 at 0.1 m³ per unit, and the Orca deposit component on type 46046 with 2,500 m access.
`cargobay.pyj` (`44a5f4e1cc58`) and `invCache.pyj` (`0a8e0dc64921`) confirm the native inventory flow. EVE.js
**261130.2** `rwManagerService.js` and `chatRuntime.js` corroborate the Boolean and room slug. The archived activity
description provides context for the cooperative mining and hauling objective.
[EVE University Resource Wars](https://wiki.eveuniversity.org/Resource_Wars) ·
[CCP Resource Wars introduction](https://www.eveonline.com/news/view/introducing-resource-wars)

**Automated validation**

The exact `ResourceWarsExpeditionTests` methods `NativeExpeditionMinesAndHaulsFreshOreIntoAnAuthorizedRoomAndPaysOnceAcrossCheckpoint`
and `ExpeditionTimeoutSurvivesRestartAndClosesTheOreAndRoomAtTheSimulationDeadline` cover native scanner and gate entry,
room membership, two pilots mining and hauling, rejection of old ore and unauthorized access, once-only payout,
and timeout at the recorded simulation tick after restart. The isolated project build passed with zero warnings and
errors in **33.10 seconds**. Those two methods, the two `ResourceWarsPresenceReadReturnsNativeFalseWithoutChangingLoyaltyState`
cases, and `ResourceWarsStoreDirectoryUsesReachableLoyaltyStationsWithDeterministicTies` passed **5/5 in 12 seconds**.
`artifacts/resource-wars-expedition/results/resource-wars-life-v3.trx` retains the result.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

Fly the configured signal through the acceleration gate and confirm the countdown, shared channel and cargo progress.

## Loyalty point stores (November 8, 2026)

The supplied native screenshot reported `Unsupported local call corpStationMgr.MachoBindObject` when opening the station LP store. The selected-pilot handler now owns the embedded `DoStandingCheckForStationService(25)` call, checks the authoritative docked station and its catalog operation, and uses the router's existing location-scoped binding. `LPStoreMgr.GetAvailableOffersFromCorp(corporationID)` returns a list of native `utillib.KeyVal` offers with `offerID`, `corpID`, `typeID`, `qty`, `lpCost`, `iskCost`, `akCost`, `reqItems` (a list of `(typeID, quantity)` tuples), and `requiredStandings`. Remote browsing is permitted; purchases require the selected pilot to be docked at an NPC station owned by the requested issuer with service 25 available. Public NPC LP stores have no additional Eden standing threshold.

`TakeOfferForCharacter(corporationID, offerID, numberOfOffers)` prices the server's offer, uses checked multiplication, and commits personal LP, cent-denominated ISK, required-item consumption, delivery and the wallet receipt together. Inputs are repackaged stacks in the actor's personal Item Hangar at that station, consumed in stable item-ID order across split stacks. Cargo, fitted/singleton items, another owner's assets and other stations cannot satisfy the exchange. Output merges into the personal station hangar. Purchase batches are bounded to 1,000 offers. Malformed/foreign offers, unavailable services, missing items, insufficient balances and arithmetic/stack overflow reject without spending or delivery. Receipt failures roll back the entire transaction. Independent requests serialize through the existing world transaction/owner, and a spent balance cannot pay a competing purchase.

`TakeOfferForCorporation` uses the same personal item inputs and delivery, with current CEO/Director authorization, corporate issuer LP, and the actor's authorized selected corporation ISK division. It records the debit in that division's existing ledger. Accountant-only and ordinary member access cannot spend corporate LP. Personal purchases use existing `WorldServicePayment` receipts and the pinned accounting type **26**, `refPaymentToLPStore`, with the offer ID as context; normal wallet date filters and restart persistence apply. No database schema change or free LP grant is introduced.

Committed personal purchases queue inventory changes, cash `OnAccountChange`, and `OnLPChange(None, issuer, before, after)`; corporate purchases queue the division cash and `OnCorpLPChange` updates. Both update their originating session's monitor snapshots to suppress duplicate polling notifications. The disabled Project Discovery integration returns zero Analysis Kredits for the balance read used while loading the native store. It supplies no spendable credits.

`LPSvc.ExchangeConcordLP(corporationID, desiredDestinationPoints)` exchanges personal CONCORD **1000125** LP while docked at an NPC station. Only destinations in the pinned CONCORD corporation's `exchangeRates` map are eligible. Single-precision noise in catalog decimal rates is normalized to seven decimal places, then required source LP is rounded upward. Both balances commit atomically and emit their respective LP updates; insufficient source LP, unsupported destinations, nonpositive amounts and overflow reject without a credit. Corporate CONCORD exchange remains unavailable, as in the native client.

The pinned 442-dataset catalog contains no LP offer inventory. `tools/Export-LoyaltyOffers.py` captures CCP's public [ESI loyalty offers](https://esi.evetech.net/latest/loyalty/stores/1000035/offers/) into the embedded `src/Eden.World/Market/loyalty-offers.json`. This **November 8, 2026** snapshot contains **3,222 unique offers across 181 corporations**. On the installed build-3662168 catalog, **1,626 unique physical offers** are eligible, comprising **27,898 corporation/offer rows** across those stores. At runtime the reader checks every reward and required type against the actual catalog and supports only the existing physical inventory categories. There is no runtime network dependency. These are explicitly dated ESI prices and availability, not a reconstruction of historical build-3662168 offers. Regenerate deliberately with `python tools/Export-LoyaltyOffers.py --output src/Eden.World/Market/loyalty-offers.json`; a failed export never overwrites the prior snapshot.

Blueprint rewards are excluded: their ESI quantity represents copy runs, and delivering them as ordinary blueprint originals would create incorrect assets. Blueprint-copy persistence/use, SKIN/cosmetic licenses, Analysis Kredit offers, event-specific station access, remote purchases, faction-war discounts and LP earning from missions remain separate work. Physical inventory delivery does not imply that every rewarded item has a supported gameplay consumer. Unsupported offer IDs reject rather than bypassing these exclusions.

Sources: inert inspection of build **3662168** `code.ccp` (SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`), especially `lpStoreSvc.GetOffers`/`AcceptOffer`/`CanCharacterUseCorpWallets`/`ConvertConcordLP`, `lpstoreRequirement`, the offer entries/panels, `npccorporations.get_corporation_exchange_rates`, `stationServiceConst` and `appConst`; pinned corporation/station/type/accounting records; [EVE University loyalty points](https://wiki.eveuniversity.org/Loyalty_points); [CCP's Viridian corporation LP rules](https://www.eveonline.com/news/view/viridian-expansion-notes). Consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), including its tuple/list/native-object handling. Existing Blue adapters and router binding behavior are reused; no transport or codec change was needed. No client code was executed and no installed runtime save was modified.

**Automated validation:** the exact development filter `FullyQualifiedName=Eden.Protocol.Tests.Market.LoyaltyStoreTests.NativeStationBindListsOffersAndPurchasesWithCommittedNotificationsAndReopenedState` passed its two disk/resident cases. The final loyalty-store class passed **22 cases in 9 seconds**, including native binding/field shapes, personal and corporate purchases, split-stack consumption, foreign/location/service/funds rejection, failed-write rollback, competing purchases, overflow, monitor deduplication, CONCORD conversion and shutdown/restart persistence. The first wider run stopped after **232 passes and one failure**: the existing testing-market grant test assumed character selection would return only one card after creating a second pilot. The unchanged selection implementation correctly refreshes the complete account roster. The test now asserts two cards and checks the newly created pilot's balance; its exact-method rerun passed. No selection behavior was changed.

The final required sequence passed tool/solution restore, a zero-warning/error solution build (**9.05 seconds**), **233 affected tests in 30 seconds**, both Python policy suites (**8 catalog**, **9 formatting**), formatting (**1,199 files**), documentation links/anchors, diff checks and exporter compilation, taking **69.07 seconds** overall. The filter was `FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~LoyaltyWalletServiceTests|FullyQualifiedName~CorporationLoyaltyTests|FullyQualifiedName~CorporationWalletTests|FullyQualifiedName~CorporationRoleTests|FullyQualifiedName~CurrencyRewardTests|FullyQualifiedName~InventoryTests|FullyQualifiedName~InventoryStackTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~PilotCallRouterTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~BlueMarshalTests`, with `xUnit.MaxParallelThreads=4`. The actual binding-class supplement `FullyQualifiedName~PilotBindingsTests` passed **two cases in 3 seconds**, for **235 affected cases** across the final checks. Snapshot integrity verified unique offers/store membership and positive item quantities. Ignored `artifacts/loyalty-validation-final/` and `artifacts/loyalty-binding-validation/` retain logs/TRX; the failed first wider sequence remains under `artifacts/loyalty-validation/`. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Open a station LP store, inspect its offers, and complete a funded personal/corporate exchange to check native layout, refresh and input behavior. Check CONCORD conversion presentation if that issuer has a saved balance.

## CONCORD exchange location

`LPSvc.ExchangeConcordLP` requires the pilot to be docked in an NPC station. Docking at an Upwell structure
can leave the last NPC station ID on the ship, so the resident eligibility check also verifies that the ship
has no active structure dock. The regression checks that the rejected exchange preserves both LP balances.
[EVE University CONCORD loyalty points](https://wiki.eveuniversity.org/Loyalty_Points#CONCORD_loyalty_points)

The pinned build 3662168 [route inventory](../client-routes/routes.csv) locates the conversion in
`lpStoreSvc.pyj`. The archive hash and conversion rules are recorded under
[loyalty point stores](#loyalty-point-stores-november-8-2026). EVE.js 261108.1 leaves `ExchangeConcordLP` as a
stub in `lpService.js` (SHA-256 `9ab88f62d9a7886317cd30869f08a8e3d72aa90fcb966798d76ba8169aab53ea`).

## Datacores in empire LP stores

Existing NPC LP stores for the Amarr, Caldari, Gallente and Minmatar empires also list their own militia's
published datacores from the embedded CCP ESI snapshot. Each bundle delivers **5 datacores for 250 LP and
250,000 ISK**, with no required items. The pinned client catalog supplies the issuer's faction and admits
published items in Datacore group 333. Stores retain any datacore offers already present in their inventory.
The same store list drives native browsing and purchases. Pilots spend the docked station owner's LP and
receive the datacores in their personal Item Hangar through the existing resident purchase transaction.

The pinned catalog and November 8 snapshot yield 786 additional listings across 131 issuers, 127 of which
own stations with an LP store. The local evejs 261108.1 reference also uses an offline CCP ESI offer catalog.
The ESI snapshot includes newer offers such as Upwell Starship Engineering. Retail pricing and the original faction
assortments are documented in [CCP's datacore guidance](https://support.eveonline.com/hc/en-us/articles/203210652-Datacores),
[Inferno patch notes](https://www.eveonline.com/news/view/patch-notes-for-inferno), and
[EVE University's datacore guide](https://wiki.eveuniversity.org/Datacore_farming).

**Automated validation** exercised the native offer list and a two-bundle purchase, LP and ISK charges, item
delivery and notifications, rejection of another issuer's offer, and checkpoint persistence after reopening.
The exact `RegularEmpireStoreSellsMilitiaDatacoresForMatchingLpAndIsk` test passed in 6 seconds.
The `FullyQualifiedName~LoyaltyStoreTests|FullyQualifiedName~LoyaltyWalletServiceTests|FullyQualifiedName~CorporationLoyaltyTests`
filter passed 37 cases in 19 seconds. Tool and solution restore, solution build, both Python policy suites, and
formatting verification passed. The full validation sequence took 87 seconds.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open the Caldari Navy LP store and check the Quantum Physics bundle.

## Ship SKIN licenses from NPC loyalty stores

The embedded November 8, 2026 CCP ESI offer snapshot and pinned build **3662168** catalog supply **112** physical
ship SKIN license offers across **10** NPC issuers. A listing needs a published category-91 item, a matching
`client/skinlicenses` record, and a ship skin in `client/skins` with supported hulls and a valid license duration.
The CONCORD Police Comet license costs 37,500 LP and 25 million ISK per item. DED's Algos Triglavian Twilight license
costs 10,000 LP, 25 million ISK, and 100 Triglavian Survey Databases per item.

The existing `LPStoreMgr` browse and purchase calls deliver the physical license to the selected pilot's station Item
Hangar. The docked ship must be at the issuer's NPC station with an LP store. The resident purchase settles any required
items, the LP and wallet debits, the resulting license stack, and the wallet receipt together. Pilots can then use the
existing `shipCosmeticsMgr.ActivateSkinLicense` and `ApplySkinToShip` calls. Activation consumes one physical license and
grants the entitlement used to apply the skin. The inventory, wallet, entitlement, and application persist through the
existing checkpoint records. [Pinned ship cosmetics calls](inventory.md#first-party-ship-skin-licenses) ·
[EVE University Loyalty Points](https://wiki.eveuniversity.org/Loyalty_Points) ·
[CCP Ship SKINs](https://support.eveonline.com/hc/en-us/articles/203280701-Ship-SKINs)

EVE.js **261108.1** uses the ordinary LP store purchase and item delivery path for static inventory offers. Its
`lpStoreMgrService.js` hashes to `c92159a9f99f847a8fb9378c668b13dbb5bb7d2beef8cc71625ead15fd742d` and
`lpStoreItemCustody.js` hashes to `3e44e0e333671ec0ce48951366904acec81d2fa805e1034c76c3829211df28ad`.
Paragon heraldry purchases use the emblem feature.
[CCP Heraldry and Emblems](https://support.eveonline.com/hc/en-us/articles/6807979979036-Heraldry-and-Emblems)

**Automated validation.** Both `NativeLoyaltyStoreLicensesCanBePurchasedActivatedAndAppliedAcrossCheckpoint`
cases passed in 1.27 seconds of combined case time. They cover CONCORD and DED offer and issuer eligibility, required
item rejection and consumption, two-license delivery, native activation and application, and wallet, inventory, and
entitlement state after checkpoint reopen. Results are in
`artifacts/feature-tests/results/9c823db5346a4959999788173cea5450/tests.trx`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Buy a funded physical license, activate it from the Item Hangar, and apply it to the matching hull.

## Currency redemption and loyalty wallets

Pinned `inventorycommon.const` identifies **52996** as `typeKredits` and **73277** as `typeLoyaltyPointsHeraldry`; the catalog names them **InterStellar Kredits (ISK)** and **EverMarks**. Both have zero volume and portion size one. ISK is in Money group **17**, category **4**, so the earlier broad material-delivery rule incorrectly allowed it to become an ordinary packaged item. Claims now classify these two currency types before inventory delivery. Quantity credits **one ISK** (100 saved cents) or **one EverMark** per unit, creates no inventory, and consumes the pending token atomically. Fixed-station issuance rejects these automatic rewards. They work in space and before selection, including alongside SP rewards; ordinary inventory failures retain their normal per-token errors. Expiry, authenticated-account/recipient checks and replay protection apply unchanged.

`LoyaltyWalletHandler` replaces the empty `LPSvc.GetAllMyCharacterWalletLPBalances()` compatibility reply. It requires a selected pilot, exactly zero arguments and no additional keywords. The native reply is a **list of `(issuerCorporationID, points)` tuples**, ordered by issuer, with positive balances only. The pinned `loyaltyPointsWalletSvc` reads `row[0]` and `row[1]`, separates Paragon **1000419** using `appConst.corpHeraldry`, and uses that issuer for the dedicated EverMarks balance. Saved LP balances are private to the selected pilot; a caller cannot supply another owner. Unknown/corrupt persistence rejects rather than inventing balances. EverMarks' association with Paragon is also described by [CCP's EverMarks guidance](https://support.eveonline.com/hc/en-us/articles/14178451504796-Evermarks).

The selected recipient receives one cash `OnAccountChange` with the final balance and one native **`OnLPChange(None, issuerCorporationID, before, after)`** for an EverMarks batch, followed by the existing queue refresh. Native inventory updates are absent for currency. Archive-wide inert inspection found one `OnLPChange` consumer: it ignores the first change-type argument, clears its character LP cache and emits the local balance event using the other three values. The adapter deliberately uses None for that unused parameter. A selected session polls its own LP snapshot once per second, detects a separate writer, reports decreases/removal to zero, and suppresses unchanged repeats. A separate cash-balance monitor also reaches external cash credits; it suppresses a duplicate when market/combat/contracts or redemption already queued the same committed balance. Before selection or for a different owned recipient, only persisted funds and the account queue change; that pilot's next selection reads its own balances.

ISK credits use the pinned catalog/accounting type **147**, **Redeemed ISK token**, with name message **552388**, in the existing personal wallet journal. Each token retains a receipt and its exact resulting cent balance. The Eden journal namespace is **13,000,000,000,000 + tokenID**; the administrator-issued source uses the existing SCC issuer policy and the token ID as the reference. Equal-time cash entries retain newest-token-first order. Normal last-30-day/month filters apply; balances and receipts survive restart. EverMarks receipts stay in currency accounting and are not fabricated as ISK journal entries.

World version **57** adds `WorldLoyaltyWallet` keyed by pilot and issuer, and `WorldRedeemedCurrency` keyed by consumed token with pilot/time indexing. Pilot/account token ownership remains enforced through the existing foreign keys and claim transaction. Currency quantities and balance arithmetic use typed checked rules, preserving the prior state on overflow. Receipt/token failures roll back cash, LP, SP, inventory and every consumed token in a mixed batch. Competing claims can credit a token once. A genuine version-56 migration retains SP and existing assets while initializing the new tables. It does not automatically credit old erroneous ISK stacks: an intact historically redeemed ISK stack can use the existing ownership/location/provenance-checked reversal, then its replacement token credits cash once; removal precedes that credit and replay cannot duplicate it. No installed runtime save was changed by agent validation.

References: inert inspection of build **3662168** `code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, including `redeem/data.pyj`, `inventorycommon/const.pyj`, `eve/common/lib/appConst.pyj` and `eve/client/script/ui/shared/neocom/wallet/loyaltyPointsWalletSvc.pyj`, plus the pinned type/group/accounting records. Consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), `ReadObjectNewobj`, alongside Eden's existing primitive, tuple/list and wallet adapters. No codec/transport change or gameplay Python execution was needed. The catalog contains no LP-offer dataset; this milestone does not invent offers, mission rewards, corporation wallets, donations or cosmetic purchases. Those systems remain pending under the broader route goal.

**Automated validation.** Development builds passed with zero warnings/errors. Initial persistence checks passed **15 cases** in **nine seconds** with `FullyQualifiedName~CurrencyRewardTests`; native wallet/reply checks passed **five cases** in **six seconds** with `FullyQualifiedName~LoyaltyWalletServiceTests`. Formatting initially found a 144-character migration line and a 141-character fixture JSON line; both were wrapped without exceptions. Adding external-cash notification/deduplication coverage passed **six native cases** in **six seconds**. The final required root sequence passed **482 affected tests**, including **21 new currency/wallet cases**, in **53 seconds**, with `FullyQualifiedName~CurrencyReward|FullyQualifiedName~LoyaltyWallet|FullyQualifiedName~Redemption|FullyQualifiedName~FreeSkillPoint|FullyQualifiedName~SkillPointReward|FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~Insurance|FullyQualifiedName~HomeStation|FullyQualifiedName~JumpClone|FullyQualifiedName~Contract|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~BlueMarshalTests` and `xUnit.MaxParallelThreads=4`. Tool/solution restores, build with zero warnings/errors, Python catalog (**3**) and formatting-policy (**9**) suites, formatting (**532 files**), diff verification and documentation links/unique anchor passed. The final sequence took **76.16 seconds** overall. Coverage includes one/int-max quantities and minor units, private wallet/journal persistence and restart, exact expiry, simultaneous claims, foreign/overflow/fixed-station rejection with unchanged state, mixed currency/SP/inventory receipt/token failure rollback, real version-56 migration and once-only recovery of an intact historical ISK stack, native tuple balances and cash journal category/ordering/date filters, before-selection/space claims, separate-writer LP/cash updates, zero-balance removal and notification suppression. Ignored TRX artifacts retain focused/final results. No full .NET suite was authorized or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Redeem ISK and EverMarks and inspect native wallet balances plus the ISK journal. Reconnect after a reward and compare the queue and wallet values. Native wallet rendering, local filtering and menu access remain unverified.

## Mining-laser fitting, November 2, 2026

World version 14 adds `Singleton` and `Online` to owned items, defaulting existing cargo and hangar stacks to false without repeating the grant. A docked pilot can fit one mining laser from each selected stack into the active ship's high slots. Fitting checks ownership, source location, the hull's high-slot and turret counts, and all six required-skill attribute pairs from the catalog. A split preserves the remainder and creates one assembled module in the same transaction. Unfitting moves that module to the station hangar or cargo, clears its online state, and checks cargo capacity when applicable. Other module families remain unavailable until their passive modifiers are implemented.

The pinned `inventorycommon.const` defines high slots 27 through 34, cargo 5, hangar 4, auto-fit 0, stack-size column 9 and singleton column 10. An assembled module has quantity -1, stack size 1 and singleton 1 on the wire. Catalog mining-laser group 54 includes Civilian Miner 3651, requiring Mining I and consuming 65 CPU and 2 power grid when online. CPU Management 3426 and Power Grid Management 3413 add five percent output per trained level. Eden validates those resource totals before `dogmaIM.SetModuleOnline(shipID, moduleID)` and persists online state; `TakeModuleOffline` releases the load. The new code groups these flags, attributes, effects, skills and service values in named enums and constants.

The station's circled ship icon calls the bound `corpStationMgr.DoStandingCheckForStationService(17)` before opening Fitting. Bindings require the current docked station and expire on departure. The fitting managers return empty saved/community fitting dictionaries; template writes remain unsupported. The pinned `godma`, `clientDogmaLocation`, fitting-window and inventory scripts supply these method signatures and field shapes. `UnloadAmmo` succeeds without changes for supported mining lasers, which have no charges.

`GetAllInfo` includes fitted modules in `shipInfo` and the instance cache. `ItemGetInfo` returns the owned module's inventory row, catalog attributes, online attribute and online effect. Inventory changes use `OnItemChange`; online toggles use `OnGodmaShipEffect`, followed by `OnModuleAttributeChanges` for ship CPU, power and turret availability. An early live refresh sent `OnGodmaPrimeItem`, whose godma row differs from the native inventory descriptor and caused `clientDogmaLocation.IsFitted` to remove the module. The corrected path lets the normal item change fetch module info and updates attributes/effects without replacing that row. Blue reductions reuse the existing codec checked against [Carbon Blue revision af0d65b](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp).

**Live Windows client.** On the isolated cargo test save, Eden Pilot's Inventory showed **Ibis (Ibis)**. Fitting a miner from the cargo stack left 24 miners in cargo and placed one in a high slot. After correcting the refresh path, **Put Offline** dimmed the module while retaining its slot and restored 162/162 CPU and 27.6/27.6 power grid. Its context menu then offered **Put Online**. **Unfit** cleared the slot and showed the assembled miner beside the five-miner stack in Item Hangar. Dragging that assembled miner onto the empty slot brought it online automatically; its tooltip showed 10 km range and 6 m³ per 10 seconds, and remaining resources read 97/162 CPU and 25.6/27.6 power grid. The maintainer confirmed that fitting works. After restarting both host and client on the final build, the circled ship button reopened Fitting with the online miner and the same resource totals. Mining activation and in-space online changes remain unimplemented.

**Automated checks.** Restore, build with zero warnings/errors, all 92 tests and formatting verification passed. Added checks cover stack splitting, slot limits, missing skills, foreign items, space fitting rejection, online resource rejection and idempotence, offline/unfit state, restart snapshots, native item/effect notifications without the damaging prime refresh, station binding validation/expiry, and version-13 migration preserving cargo without duplicate grants.

## Persistent asteroid fields, November 2, 2026

The pinned catalog's `client/asteroidcountbytypeidbeltid` supplies ore type/count pairs for each belt anchor. Perimeter has three belts containing 93, 123 and 135 rocks (351 total); Jita has none. The fields contain Veldspar, Scordite and their grade variants. `client/types` supplies ore volume. These exports do not supply individual rock IDs, positions or remaining quantities. Eden generates those once per belt and saves them in world version 15. Its local field policy uses a 6–18 km ring with 4 km thickness, 5,000–15,000 m³ deposits, radius proportional to the square root of initial deposit volume, and stable IDs above the 32-bit range. These dimensions and deposits are Eden policy, not asserted stock-server values. Migration preserves pilot and inventory data. Quantity-zero rows remain saved and are omitted from the visible field, preventing regeneration after depletion or restart; no mining operation reduces those quantities yet.

Asteroids use Destiny rigid mode 11 and the massive flag, with local rather than global coordinates. Catalog celestial markers keep their global flag. Both reconnect snapshots and streamed `AddBalls` carry the raw ball bytes, slim items and damage dictionary; `RemoveBall` unloads rocks outside Eden's 250 km visibility range. Streaming does not reset the rest of the ballpark. The coordinate and serialization behavior was checked against [Carbon Destiny Ball.cpp, revision 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ball.cpp), with the existing AddBalls path checked against Thunkers.cpp at the same revision. The pinned `asteroid.pyj` selects graphics and rotation from type, radius and item ID; `asteroidBelt.pyj` supplies the belt marker's ambient effects. Asteroid types lack an explicit signature-radius attribute, so targeting uses dogma attribute 552's catalog default of 100.

The first full-field arrival exposed an unrelated transport limit: encrypted gameplay packets still inherited the 16 KiB startup bound. Sending the field exceeded that bound and disconnected the session. Gameplay frames and decompressed packets now have a separate 1 MiB Eden limit; the startup exchange retains 16 KiB, and unsupported high header flags remain rejected before allocation. The pinned `SocketGPS.pyj` delegates frame I/O to native `recvpacketoob`/`sendpacket`, and `machoNetTransport.pyj` accepts Blue data with optional zlib compression. The larger bound is a local resource limit, not a claim about the native server's maximum. No transport flags or encryption format changed.

**Live Windows client.** Used an isolated copy of the fitting/targeting save, with Eden Pilot placed near Perimeter's Jita gate for this acceptance fixture only. Inventory showed **Ibis (Ibis)** and the saved cargo/miner fit. The Mining overview listed the three belts. After correcting the frame bound and restarting host/client, a full snapshot loaded the 135-rock Perimeter X field. Warping to zero rendered surrounding rocks and showed nearby ore rows. A Veldspar at **6,056 m** completed its native lock countdown and appeared in the target portrait. Warping **13.9 AU** to Perimeter II cleared the lock and streamed its 93-rock field without disconnecting. The Mining overview showed Scordite at about **5.7 km** and Veldspar at about **6.2 km**. Restarting both host and client restored the same visible rocks and ranges; a SHA-256 comparison of all 351 saved rock rows was unchanged. Mining cycles, laser effects and ore collection remain unimplemented.

**Automated checks.** Restore, build with zero warnings/errors, all 109 tests and formatting verification passed. New checks cover catalog counts, concurrent initialization, stable saved rocks, quantity-zero retention across reopening, default asteroid signature, local visibility and streamed removal/addition without SetState, long IDs and rigid-ball bytes, version-14 migration preserving pilot/cargo/grants, and encrypted snapshot/arrival packets for the catalog's largest 186-rock belt. Startup and gameplay limits also reject oversized or flagged frames before reading their bodies.

## Civilian mining cycles, November 2, 2026

Build 3662168's `godma` calls `dogmaIM.Activate(moduleItemID, "miningLaser", targetID, repeat)` and `Deactivate(moduleItemID, "miningLaser")`. A scoped handler owns each running cycle and uses monotonic elapsed time, so duplicate activation cannot pay capacitor twice or restart its timer. Activation requires the pilot's fitted, assembled, online Civilian Miner, a completed asteroid lock, a non-warping ballpark and a target inside the module's surface range. The persistence layer separately validates ownership, the active ship, system, range and deposit. Activation currently supports Civilian Miners on corvettes; other mining modules and hull modifiers require further work.

The pinned Civilian Miner has range attribute 54 = 10,000 m, duration 73 = 10,000 ms, mining amount 77 = 6 m³ and capacitor need 6 = 5 GJ. Mining and Astrogeology each apply a separate yield multiplier of `1 + 0.05 * trainedLevel`. Whole ore units are rounded down. Critical chance 5967 starts at 0.01; critical bonus yield 5969 starts at 2. Mining Precision increases chance by ten percent per level and Mining Exploitation increases bonus yield by five percent per level. A full-cycle success adds the bonus to normal yield without removing that bonus from the asteroid. These values and skill ranks were checked in `client/typedogma` and its effect modifiers; [CCP's Catalyst notes](https://www.eveonline.com/news/view/catalyst-expansion-notes) confirm that critical bonus ore does not consume the deposit. This milestone rolls critical successes only for completed cycles. Manual deactivation returns whole units for the elapsed portion without a critical roll; this partial-cycle policy still needs comparison with the native server.

Each collection transaction reads the remaining deposit and free cargo space, clips extraction to both limits, adds to an owned ore stack or creates one, and subtracts only the extracted base units from the saved asteroid. Concurrent pilots serialize their writes to the same deposit. Capacity failure and invalid state cannot leave an ore-only or depletion-only write. Quantity-zero rows remain saved and disappear through the existing local `RemoveBall` path. Repeating cycles stop on full cargo, depletion, insufficient capacitor or lost target. Warp, docking, system departure and disconnect do not leave an offline mining job. A delayed tick completes one paid cycle and starts any next cycle at the current time rather than awarding unobserved catch-up cycles.

World version 16 adds `WorldShipEnergy(ShipId, Charge, UpdatedAt)`, initially empty for an existing save. A ship without an entry starts fully charged. Each paid activation saves charge and its UTC timestamp. Passive regeneration uses the pinned `godma.CreateChargedAttribute` and `GetChargeValue` curve: `capacity * (1 + (sqrt(charge/capacity) - 1) * exp(-5 * elapsedMilliseconds/rechargeMilliseconds))^2`. Capacitor Management adds five percent capacity per level; Capacitor Systems Operation reduces recharge time by five percent per level. Login snapshots include the regenerated charge. This milestone charges mining activation; warp capacitor consumption and capacitor warfare remain separate work.

The native HUD receives `OnGodmaShipEffect` and `OnModuleAttributeChanges`. A live check found that the godma state manager accepts an optional trailing `stall`, while `PlayerShip.OnGodmaShipEffect` accepts only eleven external arguments; notifications now use their common eleven-argument shape. `clientDogmaLocation.OnModuleAttributeChanges` unpacks eight fields per change, including wallclock time, so both capacitor and fitting-resource notifications now include that eighth value. Module info snapshots preserve a running mining effect. The client receives `OnSpecialFX` with the module ID/type, asteroid ID and `effects.Laser`; fitted module triples in ship slim items let observers fit the correct turrets. Immutable mining contacts carry beam start/stop to other pilot connections through the existing Destiny updates, whose ballpark format follows [Carbon Destiny revision 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp). Effect method signatures and turret selection come from the pinned Python client.

Returning from the belt exposed the earlier restriction that `CmdDock` accepted only the ship's saved departure station. Docking now accepts a catalog station in the current system within 2,500 m of the station/ship surfaces. The server checks the active ship, current system and range again in a transaction before saving the destination station and removing the space position. The session releases location-bound references and refreshes station identity and launch coordinates. Reconnecting and undocking use the newly saved station. This supports unloading locally after a gate trip instead of requiring a return to the original station.

`OnOreMined` supplies the dictionary expected by `oreMinedNotificationAdapter`: `oreType`, `quantity_added`, `quantity_removed`, `hasRewards`, `amountWasted`, `amountCritBonus`, `itemID` and `moduleItemID`. It drives the native mining message and mining signals. The inventory notification reuses the Carbon Blue DBRow codec. A new stack must include old location/flag zero in `OnItemChange`: quantity-only changes updated the cargo meter but did not insert the unknown stack into the container cache. Existing stacks retain their previous quantity. The same corrected insertion path applies to split cargo stacks and newly assembled fitting items.

**Automated checks.** Restore, build with zero warnings/errors, all 117 tests and formatting verification passed. Mining tests cover cycle timing, duplicate activation, manual partial stops, auto-repeat, full cargo, depletion, lock loss, warp cancellation, unavailable modules, atomic extraction by competing pilots, critical bonus conservation, peer beam start/stop, active effect snapshots, native notification shapes, catalog skill modifiers, saved capacitor exhaustion/recharge and version-15 migration retaining the deposit. A further regression mines ore, docks in another system, unloads the same item ID, reopens the save and undocks at that station. Existing inventory and fitting tests continue to pass with the shared insertion correction.

**Live Windows client.** On an isolated copy of the field/fitting save, selected Eden Pilot and checked **Ibis (Ibis)** in Inventory. Locked Veldspar at **6,590 m** and pressed F1. The first cycle filled the remaining 5 m³ with **50 Veldspar** and stopped. After correcting new-stack insertion and making room in this fixture only, locked Scordite at **5,689 m**. The ship rendered its mining beam and the client displayed **You mined 46 units of Scordite**. Repeated cycles grew the stack to **133 Scordite** and stopped with less than one ore unit of space left. A host/client restart restored both ore stacks.

On the corrected notification build, prepared a nearby Veldspar deposit with ten remaining units in this isolated save only. Locking it at **6,195 m** and activating F1 lit the module's green active ring. Completion displayed **You mined 10 units of Veldspar**, grew cargo from 50 to **60 Veldspar**, stopped the beam and removed the depleted rock and target portrait. Its saved quantity remained zero after the next host/client restart. No mining effect-arity or module-attribute unpacking error recurred. Warped to **Perimeter II – Moon 1 – Caldari Navy Assembly Plant**, then docked through the native menu after extending station support. The station scene and location panel loaded correctly; Inventory retained **133 Scordite**, **60 Veldspar** and the fixture's 18 spare miners at **116.0/125.0 m³**.

**Live unloading and restart follow-up.** Selected the Scordite stack explicitly before starting the drag, then moved it from Ibis cargo onto Item Hangar. This resolved the earlier input problem: the host received `@hangar.Add`, Scordite disappeared from cargo, and used cargo dropped from 116.0 to **96.0/125.0 m³**. Item Hangar immediately showed **133 Scordite**, while cargo retained 60 Veldspar and 18 spare miners. After restarting both host and client, the pilot returned to the same Perimeter station; Inventory showed the active **Ibis (Ibis)** and Item Hangar still showed all 133 Scordite. SQLite retained the same ore item ID at station 60003754, hangar flag 4. This completes live acceptance of the mine/dock/unload/restart loop. Critical successes and another pilot's beam are covered by automated checks rather than live observations in this milestone.

## Station ore reprocessing

Build 3662168's `reprocessing/ui/quotes.pyj`, `inputItemAdder.pyj`, `itemReprocessor.pyj`, `controller.pyj`, `reprocessingWnd.pyj` and `reprocessing/util.pyj` define this exchange. `eveMoniker.GetReprocessingManagerEx` binds `reprocessingSvc` to the station ID. `appConst.stationServiceReprocessingPlant` is service **5**, checked through `corpStationMgr.DoStandingCheckForStationService`. Eden validates the current docked station and its catalog operation's service list, and releases the reprocessing binding on location changes.

`GetQuotes(itemsByID, activeShipID)` receives a dictionary of item IDs to packed inventory rows, rather than a list of IDs in the native window. Eden reads those rows as inert data and uses only the dictionary keys; quantities, types, ownership and locations come from SQLite. The reply is `(stationTax, stationEfficiencyByType, quotesByItemID)`. The efficiency dictionary needs a genuine Python `None` key for its default. Quote KeyVals contain item/type IDs, `quantityToProcess`, `leftOvers`, `portions`, `efficiency`, `recoverables` and `totalISKCost`. Each recoverable exposes `typeID`, `client`, `unrecoverable` and `iskCost`.

Blue decoding now recognizes allowlisted `blue.DBRowDescriptor` reductions and the packed DBRow token. Descriptors specify numeric data length, null/bool bits and separately marshaled object columns. The reader validates the packed zero/literal runs and preserves the data without executing Python globals. Dictionary encoding retains Carbon's value-before-key order, including `None` keys. Wire behavior was checked against [Carbon Blue revision af0d65b, PyRowSet.cpp](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/PyRowSet.cpp) and [Marshal.cpp](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp).

Recipes come from `client/typematerials`; batch size and volume come from `client/types`. The station's `sde/npcStations` record supplies base efficiency and station take. For ores, efficiency is the station value multiplied by the trained Reprocessing, Reprocessing Efficiency and ore-specific skill factors, capped at one. Dogma attribute 379 supplies each skill's percentage per level; ore attribute 790 identifies its specialized skill. Each output is floored after multiplying its catalog quantity by complete portions and efficiency. Leftovers stay in the source stack. At station 60003754, base efficiency is 0.5 and station take is 0.05; one 100-unit Scordite batch has base materials 150 Tritanium and 110 Pyerite, yielding 75 and 55 without reprocessing skills.

The pinned build charges station take in **ISK**, using adjusted average material prices; it does not subtract station tax from mineral quantities. Its fixed-material helper substitutes zero when a price is missing. Eden's existing average-price response is empty, so this milestone reports zero ISK costs and does not debit the prototype wallet. Market pricing, wallet transactions, standing discounts, implants, structure rigs, equipment recycling and randomized output recipes remain separate work. Fixed ore recipes and personal cargo/hangars are the supported scope.

`Reprocess(itemIDs, fromLocation, ownerID, outputLocationID, outputFlagID)` recalculates the quote in a SQLite transaction. It validates the docked station, ownership, active ship, source and output containers, distinct IDs, complete batches, output integer limits and cargo capacity after consuming input. The transaction consumes ore, retains remainders, merges or creates mineral stacks and saves everything together. A stale or repeated request cannot reprocess an incomplete remainder or missing stack. The reply is the processed-ID list paired with actual output quantities by type; the native controller uses this to display its results panel. Inventory changes update ore quantity and insert new mineral stacks through the existing three-argument `OnItemChange`. No world-schema migration or starter grant is needed.


**Automated checks.** Restore, build with zero warnings/errors, all **127 tests** and formatting verification passed. Added coverage checks packed-row and None-key wire fixtures, malformed runs and descriptors, native quote/bind/result shapes, ignored client-supplied row fields, catalog station services, skill multipliers, whole-batch flooring, multiple stacks, output merging, complete consumption, leftovers after reopening, retry rejection, atomic overflow rollback, cargo capacity after consumption, foreign/remote items and containers, duplicate IDs, unsupported inputs and undocked calls.

**Live Windows client.** Continued the isolated mining/unloading save at Perimeter station 60003754. Selected Eden Pilot and verified **Ibis (Ibis)** in Inventory. Opened Reprocessing Plant and added the previously mined **133 Scordite** through the native ore menu. The quote showed **50.0%** efficiency, **75 Tritanium**, **55 Pyerite**, **1.30 m³** of output and **0.00 ISK** fees. Pressed **Reprocess** with Item Hangar as the destination. The native **Output results** panel showed both mineral quantities, and Item Hangar immediately showed **33 Scordite**, **75 Tritanium** and **55 Pyerite** at **6.3 m³** total. No reprocessing decode or result-panel exception occurred on the corrected build. Restarted both host and client; the same station, active Ibis and all three quantities remained visible. SQLite retained the original Scordite ID at quantity 33 and the two new mineral IDs at quantities 75 and 55. Reopened Reprocess for the saved 33 Scordite remainder: the native window marked it restricted, showed no mineral output and disabled Reprocess. Skill-enhanced yields, cargo output, complete-stack removal and multi-stack batches are automated coverage rather than live observations for this milestone.

## Personal market corporation-wallet checkbox compatibility (November 6, 2026)

The maintainer reported that buying Hammerhead II at Amsen VI - AIR Laboratories returned `Eden currently supports immediate personal trades at your docked station.` The rejection originates in the market dispatch argument guard, before the wallet or inventory operation. The recent corporation-wallet history handler did not change the personal execution path; exposing the corporation-wallet checkbox reveals an existing request-type mismatch.

Inert inspection of pinned build **3662168** confirms `carbonui/control/checkbox.pyj` normalizes `SetChecked` through `int(isChecked)` and `GetValue` returns that integer. `buyThisTypeWindow.pyj` reads the corporation checkbox through `GetValue`, while `buySellMultiBase.pyj` reads `checked` for multibuy and multisell. Windows without the checkbox supply boolean `False`. `eve/client/script/ui/services/marketsvc.pyj` forwards `useCorp` unchanged to `PlaceBuyOrder`, `BuyMultipleItems` and `PlaceMultiSellOrder`. The pinned `code.ccp` SHA-256 remains **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Reference reviewed: [Carbon Blue af0d65b29f951260ea09140ca11adf5d40566997, Marshal.cpp](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp). The wire adapter preserves the distinct integer and boolean representations; no codec change is needed.

All three personal immediate-trade routes now accept exactly boolean `False` or integer `0` for `useCorp`. Boolean `True`, integer `1`, other integers, None, floating-point zero and strings remain rejected without changing personal assets. Existing station, price, duration, ownership and funds checks remain authoritative. Corporation execution remains unsupported; the fix neither chooses a corporation division nor changes corporation funds.

**Automated validation.** Before the fix, the six request-roundtrip regression cases passed for boolean `False` and failed for integer `0` on all three routes with the reported rejection. Coverage verifies successful personal balance changes, ledger prices/tax, hangar quantities, balance/inventory/order notifications, new-item receipt and persistence after reopening. Rejected flags preserve balances, inventory, order volume, ledger and notification queues. Tool/solution restore and build passed with zero warnings/errors (build **2.71 seconds**). Filter `FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~CorporationWallet|FullyQualifiedName~Eden.Protocol.Tests.Serialization.BlueMarshalTests` passed **88 tests in 14 seconds**. Both Python policy suites passed (**3 catalog setup**, **9 formatting**); formatting verification and `git diff --check` passed (**13.44 seconds** for policy/format checks). Validation ran in an isolated worktree without the unrelated NPC work in progress. The full .NET suite was not run.

**Live acceptance.** Not performed; agent client testing is disabled. The supplied screenshot is maintainer evidence of the failure, not acceptance of the correction.

**Optional maintainer checks.** Restart the rebuilt server, leave Use Corporation Account unchecked and buy Hammerhead II again; confirm the personal wallet decreases and the drones appear in Item Hangar.

## Immediate station market and personal wallet

World version 17 adds personal wallets in integer ISK cents, finite NPC station orders, a station-seeding marker and a durable trade ledger. Upgrading preserves existing inventory and skills and grants no money. `starter-market.json` is explicit Eden bootstrap policy, rather than a live Tranquility price feed or catalog base-price market. Each visited station with catalog market service 7 seeds once. Demand, stock, prices and issue dates persist; exhausted or expired orders do not regenerate. The Windows client guide lists the policy prices and quantities. A regional book includes seeded stations in that region; execution currently requires the pilot's docked station.

Build 3662168's `marketQuote.pyj`, `market.pyj`, `marketutil/const.pyj`, multi-sell window, buy window and personal wallet panels define the exchange. `marketProxy.GetOrders(typeID)` returns cached `(asks, bids)`, with genuine `carbon.common.script.sys.crowset.CRowset` reductions containing DBRows. The `dbutil.CRowset` GUID is not an importable constructor in this build: using it failed during native unmarshalling. The outer `carbon.common.script.net.objectCaching.CachedMethodCallResult` state is `(details, marshaledResult, version)`, with `versionCheck='always'`, `sessionInfo='regionid'` and a timestamp/version pair. A raw order pair leaves the native cache's version unset and prevents fresh quote selection. The order descriptor includes `issueDate`, duration, range, remaining/entered volume, region, system, station, owner, price and escrow fields. Existing Blue reductions and dictionary encoding follow [Carbon Blue revision af0d65b, Marshal.cpp](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp); the Python class names and state come from the pinned client's `crowset.pyj` and `objectCaching.pyj`.

Native **Sell This Item** sends `PlaceMultiSellOrder(itemKeyVals, False, 0, expectedBrokerFee)`. KeyVals carry item/type/station IDs, quantity and price, plus quote metadata. **Buy This Type** sends `PlaceBuyOrder(stationID, typeID, price, quantity, -1, 1, 0, False, expectedBrokerFee)`. Eden accepts immediate personal station trades, matches the saved NPC price against the client's limit, and validates ownership, type, source, quantity, available demand/stock and funds. Sales accept nonassembled stacks in the current hangar or active cargo; assembled and fitted items are rejected. Partial fills consume only available order volume. Multi-item operations, wallet updates, inventory changes, tax and ledger entries share one SQLite transaction. Invalid batches and integer overflow roll back all of them. Concurrent pilots cannot consume the same demand twice.

The packaged tax fallback is 8%, but this staged client's `market-transaction-tax` runtime flag evaluates to **7.5%**. Its native sell quote displayed 7.5% without Accounting trained. Eden pins this observed rate, with the packaged 11% reduction per Accounting level and cent rounding; local feature-flag hosting remains future work. External flag changes can require revisiting the pin. Immediate orders have no broker fee. The server rounds tax to cents before crediting the net amount. The stock preview rounds its unrounded tax and net independently, so a half-cent tax can make its displayed net one cent higher than the saved proceeds. Reprocessing's adjusted average-price feed is still absent, so introducing bid/ask orders does not change its documented zero-fee fallback.

Successful trades send `OnItemChange`, `OnAccountChange('cash', pilotID, balance)` and completed immediate `OnOwnOrdersChanged` rows to invalidate the native order/transaction caches. New purchased stacks also send `OnMarketItemReceived`. Fully consumed stacks are detached to the pinned `locationGraveyard=8`, retaining their last positive quantity in the notification. The native inventory service reconstructs old quantity but reads its separate stacksize to decide whether the old tile existed; zeroing both makes it skip removal. The database still deletes the consumed row. This correction is shared with complete ore consumption in reprocessing. The shared item-ID allocator now reads WorldItem's existing AUTOINCREMENT sequence instead of MAX(Id), including fitting splits; deleting the highest stack no longer permits a later purchase, split or extraction to reuse its ID. No additional schema change is needed.

`account.GetCashBalance(0)` returns the saved personal wallet. `GetEntryTypes` reads the pinned accounting-entry catalog, including localization IDs. `GetTransactions(1000, year, month, False)` accepts calendar months and `(None, None)` for the native Last 30 Days default. It derives gross market and separate tax journal entries from the durable ledger, retaining the balance after each entry. `marketProxy.CharGetTransactions(fromDate)` returns personal market trade dictionaries for the native Market Transactions panel. NPC-corporation pilots have no private player-corporation membership record, so `charMgr.GetPrivateInfoOnCorpChange` returns None; their currently unearned LP/EverMarks query returns an empty list. These lookups are required while constructing My Wallet. PLEX remains unavailable. Player listings, corporation trading, remote execution, price-history graphs and other market features remain unsupported.

**Automated checks.** Restore, build with zero warnings/errors, all **142 tests** and formatting verification passed. Market coverage checks buying with sale proceeds, saved stock and ledger balances, no repeated seeding or initial cash grant, Accounting skill reductions, authoritative prices, selection gating, native cache/notification/journal shapes, the Last 30 Days filter, invalid prices and batches, insufficient funds, ownership and station validation, assembled/fitted/space rejection, partial fills, expiry, concurrent demand, overflow rollback, never reusing consumed item IDs after restart, and version-16 migration preserving ore.

**Live Windows client.** Used the Computer Use skill on an isolated copy of the prior mining/reprocessing save, selected **Eden Pilot**, and verified **Ibis (Ibis)** at Perimeter station 60003754. The wallet started at zero. Sold **75 Tritanium at 2.00 ISK** through the native Immediate sale and confirmation: 150.00 gross, 11.25 tax, 138.75 proceeds. Sold **55 Pyerite at 8.00 ISK**: 440.00 gross, 33.00 tax, 407.00 proceeds. After correcting the wallet's membership/LP lookups and Last 30 Days request, My Wallet displayed the saved balance; its Overview showed **590.00 ISK income** and **44.25 ISK expenses**. Transactions displayed separate market and SCC tax rows. Market Transactions showed both types, quantities, prices, Caldari Navy and the correct station.

Opened **Buy This Type** on Civilian Miner. The native buy dialog showed **100.00 ISK**, quantity one and **100 available**. Confirmed its regional-average warning (history is currently absent); the wallet fell from 545.75 to **445.75 ISK**, and Item Hangar showed the new miner. Sold the remaining **33 Scordite at 5.00 ISK** to check complete-stack removal on the corrected build. Its icon disappeared immediately, leaving only the purchased miner and 5 m³ used. The ledger charged **12.38 ISK** tax, credited **152.62 ISK** and saved **598.37 ISK**. The stock preview independently displayed 152.63 net, exposing the documented half-cent display difference.

Used **Fit to Active Ship** on the purchased miner, then opened Fitting using the station's **circled ship** button. Both high slots showed Civilian Miners. Restarted host and client against the same save: Inventory still showed the active Ibis and empty local Item Hangar, Fitting retained both miners, My Wallet retained its balance, and Market Transactions listed all **four trades**, including the red 100 ISK purchase. SQLite independently confirmed **59,837 cents**, purchased item **2000000000007** in high slot 28 with online state true, **99** remaining Civilian Miners and the reduced mineral/ore demand. The sold rows remained absent; the station was not seeded again. No wallet, market or inventory exception appeared in the final client log. Open transaction panels refresh when reopened; live skill-modified tax, partial fills, competing pilots and multi-item batches remain automated coverage rather than observed UI actions.

**Item-ID follow-up.** Final review found that MAX(Id) could reuse a consumed stack's ID despite the table's saved sequence. After fixing the shared allocator and passing all 142 tests, reopened the native Civilian Miner buy dialog: it retained **99 available**. Bought a second miner for 100 ISK; Item Hangar showed it immediately and the wallet fell to **498.37 ISK**. SQLite assigned **2000000000009**, above the previously consumed high-water ID 2000000000008, and stock fell to **98**. Restarted both processes once more: the new miner remained visible in Item Hangar, My Wallet retained the balance, Market Transactions listed all five trades, and the saved item ID and stock remained unchanged.

## Mining upgrades and regional trade history, November 2, 2026

Regular mining lasers in catalog group 54 now use the same activation, partial-cycle, critical, capacitor and deposit rules as the civilian laser on corvettes. Skill requirements are checked at fitting, activation and collection through the shared saved-skill reader. No training or ISK is granted for an upgrade. Other hull modifiers, strip/deep-core miners and crystals remain unsupported.

The pinned build's Miner I (483) has 10,000 m range, 15,000 ms duration, 10 m³ base yield, 5 GJ capacitor cost, 60 CPU and 2 power grid, and requires Mining I. Miner II (482) has 12,000 m range, 15,000 ms duration, 15 m³ yield, 18 GJ cost, 80 CPU and 4 power grid, and requires Mining IV. These values were read from `client/types` and `TypeAttribute` in the verified build-3662168 catalog. They differ from older mining-cycle values. Eden's starter policy adds 100 units of each at 1,000 and 5,000 ISK respectively. Seeding now adds missing `(typeID, bid)` offers at visited stations, retaining existing empty or expired orders, quantities, prices and issue dates. World version remains 17.

Opening Regional Market exposed the native `marketProxy.GetHistoryForManyTypeIDs(set(typeIDs))` startup call. Build 3662168's `eve/client/script/ui/services/marketsvc.pyj` updates its history cache from a type-ID dictionary whose values are `(oldHistory, newHistory)`. Both are native CRowsets with `historyDate` I8, `lowPrice` R8, `highPrice` R8, `avgPrice` R8, `volume` I8 and `orders` I4. `GetOldPriceHistory(typeID)` returns completed UTC days; `GetNewPriceHistory(typeID)` returns today. `GetPlexHistory()` supplies the same pair for PLEX 44992 with no executions. The client constructs market groups/search from local static data through `eve/client/script/ui/shared/market/quote.pyj`; no fabricated group service is needed. Source is the pinned `code.ccp` SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. The existing Blue DBRow/CRowset codec is unchanged; its Carbon reference revision remains `af0d65b29f951260ea09140ca11adf5d40566997`.

History aggregates actual durable NPC executions for the pilot's current region over up to 365 completed UTC days plus today, excluding future timestamps. Each UTC day's low/high are execution prices, average is weighted by quantity using decimal cents before wire conversion, volume counts units, and orders counts executions. It includes other local pilots' trades in the region. Untraded types have empty rowsets; Eden does not invent market activity. The native UI supplies its own missing-day and initial-price fallback. Its first-trade warning can therefore compare a new 1,000 ISK laser offer against a 1 ISK fallback. This regional history is separate from the still-missing adjusted material-price feed used for reprocessing fees.

**Automated checks.** Restore, build with zero warnings/errors, all **147 tests**, and formatting verification passed. New coverage checks Miner I/II cycle times, skill-adjusted whole-unit yield, capacitor costs, saved ore, Miner II rejection below Mining IV at fitting and activation, adding offers without restocking existing orders, regional/day filtering, shared-pilot and quantity-weighted history, restart persistence, and native bulk/PLEX row shapes and encoding.

**Live Windows client.** Used the Computer Use skill with an isolated copy of the verified market save, selected **Eden Pilot**, and checked **Ibis (Ibis)**. The wallet began at **498.37 ISK**. Opened Regional Market, searched `miner`, expanded Ship Equipment and selected Miner I: the local offer showed **100 units at 1,000.00 ISK**. Undocked, warped to Perimeter II – Asteroid Belt 1, locked Veldspar at **6,107 m** and ran both civilian lasers. Cargo rose from 60 to **350 Veldspar**, filling the hold. Returned to station 60003754 and unloaded it to Item Hangar; the native Sell This Item menu was available there. Sold all 350 at **3.00 ISK**: **1,050.00** gross, **78.75** tax and **971.25** net, leaving **1,469.62 ISK**.

Double-clicked the Miner I station offer, bought one and confirmed its first-trade price warning. The new miner appeared immediately in Item Hangar. Price History rendered a graph and a table row for **2026.11.02**, **one order**, **quantity one**, and **1,000.00 ISK** low/high/average. Opened Fitting with the station's **circled ship** icon, unfitted the first civilian laser, and used Fit to Active Ship on Miner I. It occupied the first high slot and came online; remaining CPU changed from **32 to 37**. Its fitting tooltip showed the base **10 m³ per 15 seconds**. Fitting's skill-adjusted preview remains incomplete; the in-space HUD showed the server's effective yield rounded to **12 m³ per 15 seconds**.

Undocked again, returned to the same belt, locked Veldspar at **6,107 m** and activated only **F1 (Miner I)**. The mining beam appeared. Cargo, initially containing no ore, reached **345 Veldspar**, then **350** at capacity, and the laser stopped. Restarted host and client against the same isolated save: Inventory retained the active Ibis and 350 Veldspar, the HUD retained Miner I, the history table retained its single execution, and Market Data showed **99** Miner I remaining. SQLite confirmed **46,962 wallet cents**, purchased Miner I item **2000000000010** online in high slot **27**, new ore stack **2000000000011**, retained civilian stock **98**, and reduced Veldspar demand **999,650**. The restarted client's log contained no market, wallet, inventory, dogma or mining exception. Miner II activation and skill rejection, weighted multi-price history and older-day history remain automated coverage; this live run used Miner I and today's executions.

## Manufacturing from mined minerals, November 2, 2026

The native gameplay loop now connects ore → reprocessing → minerals → ammunition manufacturing → loading and firing the output. The implementation, automated coverage and Windows client observations are recorded separately below.

Checked build **3662168** and `code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. `blueprintSvc`, `facilitySvc`, `industrySvc`, `industryCommon` and `industry/job.py` use `blueprintManager.GetBlueprintData[ByOwner]`, `facilityManager.GetFacilities/GetFacility/GetFacilityLocations`, `industryManager.GetJobsByOwner/GetJob/GetJobCounts/InstallJob/CompleteJob/CancelJob`, and `industryMonitor.ConnectJob/DisconnectJob`. Install receives the native job dump: blueprint/type, activity, facility/system, character/account, runs, product, input/output locations, quoted materials, time, cost and tax. Blueprint and job results are native attribute records; facility results contain activity filters and modifiers. Hangar locations must be `industry.job.Location` new-style objects: a plain KeyVal passes material monitoring but fails the native output view's `GetInvController`. The existing Carbon NEWOBJ format carries this additional allowlisted class as inert dictionary state on Eden; incoming globals never invoke Python code. `OnIndustryJob`, `OnBlueprintsUpdated` and `OnIndustryMaterials` refresh the corresponding native views. Inventory changes invalidate the separately memoized blueprint list, including the empty list cached before a purchase.

`Job.dump` leaves `productTypeID` as Python None for a single-output blueprint. Eden resolves that selection from the owned blueprint's catalog recipe; an explicit different product is rejected. `Activity.job_max_runs` uses the ceiling of 30 days divided by modified single-run time, capped at **1,000,000 runs**. For the Industry I Iron original the native maximum is exactly **9,000 runs**; the exact boundary must not permit run 9,001. These findings came from disassembling the pinned scripts without executing them.

[CCP's manufacturing guide](https://support.eveonline.com/hc/en-us/articles/203210292-Manufacturing) describes blueprints, materials and facility requirements; [CCP's job-type guide](https://support.eveonline.com/hc/en-us/articles/203210272-Activities-and-Job-Types) identifies Industry, Mass Production and Advanced Mass Production for manufacturing slots. The pinned catalog supplies Iron Charge S Blueprint **1130**: **27 Tritanium + 21 Pyerite → 100 Iron Charge S**, base **300 seconds**, Industry I. Antimatter Charge S Blueprint **1137** uses **204 Tritanium + 17 Pyerite + 1 Nocxium → 100 Antimatter Charge S**, also 300 seconds and Industry I. The client-cache blueprint keys are JSON strings. Industry's attribute **440 = -4% per level** and Advanced Industry's **1961 = -3% per level** multiply manufacturing time; Mass Production and Advanced Mass Production use **450 = +1 slot per level**. Character brain item modifiers carry the same catalog bonuses to **219 / manufactureTimeMultiplier** and **196 / manufactureSlotLimit**, so native job previews can agree with server calculations. Required-skill time modifiers use attribute **1982** when present. The base character has one manufacturing slot.

The first manufacturing implementation supports original blueprints for small Tech I hybrid charges, with personal Item Hangar input/output at the pilot's current manufacturing station. It validates ownership, station services, skills, a free pilot slot, an unused blueprint, exact catalog materials and the current time quote. Installation atomically consumes real stacks, splits/assembles one original if necessary, reserves it and saves the paid job. World version **27** adds only `WorldIndustryJob`; migration grants no items, minerals, skills or ISK. Blueprint movement is rejected while installed. A saved finish time progresses while disconnected; output is created only by delivery, once. Cancellation releases the original and slot but does not refund consumed materials. Ready undelivered jobs retain their blueprint and slot in this initial policy. The historical job retains its material recipe, output quantity and original identity after completion.

The finite starter market adds Iron and Antimatter originals at **1,000 ISK each**, plus Nocxium at **100 ISK per unit** for the Antimatter recipe. These are Eden prices. Installation currently follows the existing missing-adjusted-price fallback: the client has no adjusted market-price feed, so displayed and charged installation fees are zero. Research, blueprint copies, invention, corporate/remote jobs, optional materials and other output families are separate work. Station factory service **14** is checked against the pinned station-operation catalog for every manufacturing job. `LobbyWnd.CheckCanAccessService` and `stationServiceConst` check both factory **14** and laboratory **15** before opening the shared Industry window, even at a factory-only station. The standing check permits the docked pilot to open that public NPC station window if either catalog service exists; it does not enable research or bypass manufacturing availability. Initial native observation before this implementation: choosing the station's Industry factory icon failed at its unsupported `corpStationMgr.DoStandingCheckForStationService` bind.

**Automated checks.** Restore, build with zero warnings/errors, all **314 tests**, and formatting verification passed. New coverage exercises exact material consumption and rollback, premature delivery rejection, delivery/retry/restart without duplicate output, cancellation without refund, original and slot reservation, physical blueprint stack splitting, ownership/current-station/service checks, required skills, stale or malformed quotes, explicit wrong products and the native None selection, competing installs/deliveries, catalog time/slot bonuses and character brain modifiers, the exact 30-day run boundary, native typed locations and monitored material changes, blueprint cache invalidation, shared station service checks, and schema-26 migration preserving prior inventory without grants. The Blue NEWOBJ checks also cover the additional inert class and reject unknown classes or malformed state. Cancellation, multiple manufacturing slots, concurrent callers and the empty-before-purchase blueprint cache have automated coverage; they were not repeated as native economic scenarios.

**Live Windows client, mining and materials.** Used the Computer Use skill on an isolated backup of the normal-damage ammunition save (`industry-20261102`), retaining Rookie multiplier **0.625**. Selected **Eden Pilot** and verified the recovered active Ibis in Inventory. Opened Industry, bought one Iron original through the native Regional Market for **1,000 ISK**, and opened its job preview. It showed **27 Tritanium / 21 Pyerite → 100 Iron**, **4m48s**, **0 ISK**, with absent Pyerite marked unavailable and Start disabled. No skills, currency or materials were injected into this acceptance save.

Flew to **Perimeter II - Asteroid Belt 1**, approached and locked normal Scordite, and activated the fitted Civilian Miner. Native beams and **You mined 46 units of Scordite** messages appeared. Stopped with **277 Scordite** in ordinary cargo, docked and unloaded it into Item Hangar. Temporarily moved the old 2,200 Tritanium hangar stack into the Ibis so that the job would consume the newly refined batch. The native Reprocess preview showed **50% efficiency**, **150 Tritanium + 110 Pyerite** and zero fees; processing consumed **200 Scordite**, leaving **77**. The old Venture ore and the recovered 100 Tritanium cargo stack were preserved.

**Live installation and restart.** Double-clicked the original in Inventory and chose Start in Industry. The original became reserved, the native count became **1/1**, and real hangar materials changed **150 → 123 Tritanium** and **110 → 89 Pyerite**. Job 1 started at **2026-11-03 00:17:07.4258326 UTC**, ending **00:21:55.4258326 UTC**, exactly 288 seconds later. No charge stack existed before delivery. Restarted the host and client during the countdown; a read-only comparison retained every saved world row, including those exact timestamps, consumed stacks, original, wallet and job. The native Jobs tab resumed with **24 seconds left**, then changed to **Deliver** at the original deadline. An attempted installed-original drag left it in the hangar; no server rejection dialog was observed, so the explicit reservation error is covered by the automated move test.

Chose **Deliver** in the native job view. Exactly **100 Iron Charge S** appeared in Item Hangar, the job showed **Succeeded**, and the slot count changed to **0/1**. Moved the released original into Ibis cargo and back, and returned the old 2,200 Tritanium stack to its hangar. Dragged the manufactured charge stack onto the fitted **75mm Gatling Rail I**: the native tooltip changed **16 → 116 rounds**, retaining **3.9 DPS**, **13 km optimal** and **150.15 tracking**. After reloading, undocked, disabled auto-repeat, returned to the belt, locked the Rookie at about **3.7 km** and fired one cycle. The magazine declined **116 → 115** and the target health ring lost shield. Retaliation, incoming damage messages and pursuit continued normally. Chose the Navy station's Dock action; the target portrait cleared and the encounter ended.

**Completed-job restart.** Restarted the same host/client save again after docking. Read-only comparison retained every world row across this restart. The native Industry **History** filter showed the single **Succeeded** Iron job and **0/1** occupied manufacturing slots. The saved job retained its original ID, recipe, output count, deadline and delivered status, with no second output. Wallet remained **19,944.01 ISK**, exactly the initial 20,944.01 less the blueprint purchase; no installation or delivery charge was added. The final economic result is one reusable original, **115 total Iron rounds**, **123 new Tritanium**, **89 Pyerite** and **77 leftover Scordite**, with the old minerals and hulls retained. Ordinary shield/capacitor, asteroid depletion, weapon cooldown and NPC encounter changes correspond to actual play. Two old wreck loot stacks reached their existing expiry during this longer test; they were not manufacturing inputs. World version **27**, SQLite integrity and foreign-key checks passed. Client exception inspection found no industry, typed-location or job-decoding failure in the successful install/delivery run; unrelated optional gateway, cosmetic and PLEX calls remain unsupported.

Undocked beside the station after the final restart and verified the native HUD still showed **115 rounds**. Restored auto-repeat without firing; the menu then offered **Set Auto-Repeat Off**. Redocked and selected the active Ibis in Inventory, showing the retained **Civilian Miner and 100 Tritanium / 6 of 125 m³**. A final read-only comparison retained every job, item, wallet and skill row through this station round trip. The normal-damage acceptance save is left running docked. Antimatter's catalog recipe and offer are implemented but its native manufacturing run was not repeated in this acceptance.

## Tech I module manufacturing

Manufacturing now accepts the gameplay-supported Tech I module families in addition to small hybrid charges: regular mining lasers, small hybrid turrets, shield boosters and afterburners. Both the facility product list and the authoritative installation check apply the same Tech I/group/weapon-size rules. The existing owned-original, catalog-recipe, trained-skill, station-service, material/quote and slot checks remain authoritative. Delivery creates ordinary packaged inventory, so fitting, online costs, ammunition and activation follow their existing handlers. No new industry RPC, wire object or table is introduced; world version stays **27**.

Pinned build **3662168**'s read-only `client/blueprints` records use these single-module recipes. Each has a **900-second** base duration and requires **Industry I**; its trained -4% time bonus gives **864 seconds / 14m24s**. These are catalog recipes rather than Eden substitutes. The same packaged client and industry protocol references documented under ammunition manufacturing apply; `code.ccp` SHA-256 remains **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**.

| Original blueprint → output type | Tritanium | Pyerite | Mexallon | Nocxium |
| --- | ---: | ---: | ---: | ---: |
| Miner I **785 → 483** | 1,324 | 481 | 119 | 0 |
| Small Shield Booster I **1032 → 399** | 1,327 | 481 | 113 | 0 |
| 1MN Afterburner I **1072 → 439** | 708 | 643 | 1 | 1 |
| 75mm Gatling Rail I **1112 → 561** | 231 | 220 | 0 | 0 |

Eden's finite starter market sells these four originals for **1,000 ISK each** and adds **Mexallon / 36** at **60 ISK/unit**, with 100 originals per type and 10,000 mineral units per visited market station. New offers preserve old consumed/expired orders, inventory and wallet balances. Existing Nocxium remains **100 ISK/unit**. These are explicit starter prices, with no claim of Tranquility pricing or industrial profitability. Installation retains the missing-adjusted-price zero-fee fallback. Tech II production, ships, other weapon families, research and copies remain outside this milestone.

**Automated checks.** Restore, build with **zero warnings/errors**, all **352 tests**, and formatting verification passed. Four new catalog-recipe cases consume the exact materials for two runs, preserve the job across reopening, reject early delivery, deliver two packaged modules exactly once and fit one while preserving the other. Additional coverage checks facility product visibility, unsupported Tech II/large weapons/other families, authoritative rejection without material loss, paid blueprint/Mexallon purchases and unchanged earlier orders through restart. The original ammunition, reservation, cancellation, concurrency and economic checks remain green.

**Native installation and restart, November 2 local / November 3 UTC.** Used the Computer Use skill on `module-industry-20261102`, a separate copy of the verified NPC Orbit save with normal damage. The first client stopped responding on a black station-loading screen; restarting that client loaded normally. Selected Eden Pilot, verified the active Ibis and retained cargo, and bought one **75mm Gatling Rail I Blueprint** through Regional Market for **1,000 ISK**. Double-clicking it in Item Hangar opened a native Industry preview showing **231 Tritanium / 220 Pyerite → one railgun**, **14m24s**, **0 ISK**. Pyerite showed **89/220** and Start was disabled. Used the preview's **Buy This Type** menu, which selected the exact **131-unit** shortfall at **9.60 ISK**, and paid **1,257.60 ISK**. Pyerite rose to **220** and Start became available.

Started one run. Native Industry showed **Job active**, **1/1** slots and a countdown. Read-only inspection confirmed job **2**, original **2000000000044**, product **561**, start **2026-11-03 02:41:31.1482555 UTC**, end **02:55:55.1482555 UTC**, and exact saved recipe. The old **2,200 Tritanium** stack became **1,969**; the separate **123 Tritanium** stack, recovered **100 Tritanium** cargo and Venture ore remained intact. All **220 Pyerite** were consumed. Wallet became **16,686.41 ISK**, exactly the starting balance minus those two purchases. The existing fitted railgun and **114 loaded rounds** were unchanged, and no new railgun existed before delivery.

Restarted both host and client during the countdown. Every world row matched the stopped snapshot, including exact job timestamps, consumed materials, the reserved original, fitting, ammunition, health, NPC state, skills, wallet and the earlier delivered ammunition job. Native Industry resumed with **10m42s** remaining. After the saved deadline, its **Deliver** control produced one packaged railgun **2000000000045**, marked the job **Succeeded** and freed the slot to **0/1**. Wallet remained unchanged. The original was released without creating a second product.

Unloaded the retained **114 Iron rounds**, returned the older railgun **2000000000028** to Item Hangar, fitted the newly delivered railgun and loaded those rounds through Fitting. An initial selection fitted the identical older gun; a read-only identity check caught this, and it was swapped before the flight test. The final fitting check confirmed manufactured item **2000000000045** in the Ibis's second high slot, online, with the older gun preserved in the hangar. Native Fitting showed **114 Iron Charge S**, **3.9 DPS**, **13 km** optimal range and **150.15** tracking.

Undocked, set the gun's auto-repeat off, warped to **Perimeter II - Asteroid Belt 1** and locked the circling Guristas Rookie. Pressed **F2** once. The native HUD count fell from **114 to 113** and stayed there after the cycle; the saved cooldown belonged to manufactured module **2000000000045**. Incoming NPC beams and damage messages continued normally. This observation verifies activation and ammunition consumption; the outgoing hit/miss message was not captured. Restored auto-repeat without firing again and chose **Dock** on the Navy Assembly Plant. The target portrait and incoming fire cleared during departure.

The Ibis docked at **Perimeter II - Moon 1 - Caldari Navy Assembly Plant**. Restarted both host and client again. **Every world row matched the stopped snapshot**, including the delivered gun online in its high slot, its **113 rounds**, the released original, completed job, exact wallet and mineral quantities, retained older gun and NPC state. Native Inventory showed the active **Ibis**, Civilian Miner and recovered **100 Tritanium / 6 of 125 m³**. Reopened Fitting: the gun tooltip showed **113 Iron Charge S**, **3.9 DPS** and the same range/tracking. No duplicate module or job output appeared. The isolated acceptance save is left running, docked with Inventory and Fitting open.

The comparison against the starting save accounted for the two paid purchases, their finite market-stock reductions, the exact recipe consumption, one new blueprint and delivered module, the gun swap and one consumed round. The earlier delivered ammunition job, all **121 skills**, history/queue, Venture ore, recovered cargo, other equipment and existing cooldowns were unchanged. Ordinary incoming damage, shield recharge, capacitor use and NPC movement were retained. No aggression remained after docking. World version **27**, SQLite integrity and foreign-key checks passed; all three host error logs were empty. The four module families have automated recipe/delivery/fitting coverage; this native run verified the railgun purchase-to-manufacture-to-flight path with real catalog timing and two full restarts.

## Full catalog testing market (world version 28)

This policy supersedes the finite starter sell offers and prices in earlier milestone notes. Gameplay owns typed market eligibility, one-ISK pricing, million-unit supply and the additive million-ISK grant. Server reads pinned `client/types` through `ClientTypes`, requiring publication, a positive market group and an existing ItemType. The installed catalog contains **19,727** eligible types, all with valid inventory volumes. No catalog migration or resource rebuild is needed. Unsupported gameplay remains unsupported even when its item can be purchased.

Each market station lazily upgrades its seed revision in the operation's SQLite transaction. Existing asks retain their IDs and historical ledger references; eligible sell orders receive one million units at 100 integer cents. Reads renew expired asks and restore supply, and successful purchases leave full supply. Existing NPC bids retain their demand, price and issue date, including depleted and expired bids. `IPilotMarket.Orders` accepts a type filter and `BestAsks` accepts typed station/system/region scopes. SQLite filters before materialization and selects best asks by price then order ID, using the regional/type/bid/price index. Purchases remain immediate, personal and local to the docked station. Wallet, delivery and ledger writes commit together.

Build 3662168's `MarketQuote.RefreshOrderCache` calls `GetPlexOrders()` for PLEX 44992 rather than `GetOrders(typeID)`; `marketbase._GetPlexAsks` expects the same type-keyed best-ask map from `GetPlexBest()`. Both now project the local test book. PLEX history uses saved executions. Cached result envelopes, native DBRow/CRowset descriptors and notifications retain their existing forms. The pinned `code.ccp` hash remains `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. Reference reviewed: [Carbon Blue af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp).

A representative full-catalog best-ask map encodes to **6,628,027 bytes** with existing native rows, versus **268,549 bytes** after fastest zlib compression. Outgoing session messages above 64 KiB now use a zlib envelope before AES-CBC when it reduces size, matching the client's post-decryption inflate path. Outgoing plaintext is bounded to 16 MiB and encrypted frames remain bounded to 1 MiB. Incoming frame and decompressed-message limits remain 1 MiB. No new row constructors or transport-header flags are introduced.

Migration 28 adds a station seed revision, query index and `WorldTestingGrant`, uniquely keyed by pilot. Existing balances receive 100,000,000 cents once within the migration transaction; new pilots receive the same grant with their character, ship and skills. The saved grant includes amount, balance and timestamp. Wallet journals expose catalog entry type **3 / GM Cash Transfer** with a separate ID range. Restarting a version-28 world never repeats funding, and overflow rolls back the migration.

**Automated checks.** Tool/solution restore, a build with zero warnings/errors, all **428 .NET tests**, the **3 catalog setup policy tests**, the **9 formatting policy tests**, and formatting verification passed. Coverage includes exact publication/market-group selection, unknown types, idempotent seeding, upgrading expired/depleted asks without refilling bids, local execution and scoped books, partial fills, concurrent purchases and sales, failed batches and overflow rollback, saved trade history, PLEX quote models, additive grants for old/new pilots, duplicate-grant prevention, character-card balances, native grant journals, migration rollback, and encrypted full-catalog compression with unchanged incoming limits.

**Native observations (2026-11-03).** Used the Computer Use skill with staged build 3662168. Selected Eden Pilot and verified the active Ibis in Inventory. At Jita IV - Moon 4 - Caldari Navy Assembly Plant, observed the maintainer's purchase of **Small Shield Booster II / 400**: one packaged booster appeared in Item Hangar, the market balance became **999,999 ISK**, and the offer retained **1,000,000 units at 1.00 ISK**. Wallet Transactions displayed one **GM Cash Transfer for 1,000,000 ISK**. After restarting host/client, the card displayed **999,999 ISK**, the same booster remained in Item Hangar, and the complete native market browser loaded without an oversized-packet failure.

On a copied save, explicitly selected an existing school pilot at **Amsen VI - AIR Laboratories / 60015159**. Opened Regional Market, browsed Ammunition & Charges > Hybrid Charges > Standard Charges > Small, double-clicked the **Iron Charge S / 215** offer, and bought one round. The native window quoted **1.00 ISK** and **1,000,000 available**. After Buy, Item Hangar showed one round, the balance became **999,999 ISK**, and the order still showed **1,000,000 units**. Read-only database checks found exactly **19,727 asks**, all at 100 cents, at each tested station; Jita's type set matched the eligible catalog set with no missing or extra types. The school's grant remained unique after its host restart.

The stopped normal save and previous lab-host save were backed up under `%LOCALAPPDATA%\Eden\Lab\testing-market-20261103` before migration. School testing used a separate copied save. The final host uses the normal save and the client is returned to Eden Pilot at Jita. Unsupported item use, PLEX redemption, and other ship assembly remain outside this acceptance.

## Wallet history filtering and indexes (November 6, 2026)

Personal and corporation wallet journal requests now pass typed file-time bounds into persistence. Every personal source filters its requested period in SQLite; transfer ledgers filter owner, division and date before their existing thousand-row limit. This fixes an older month disappearing behind a thousand newer transfers. Native market transaction cursors and limits also execute in SQLite. Existing wire reply shapes, ledger identities and balances remain unchanged. December 9999 has an open upper bound to avoid overflowing DateTime.

World schema 86 adds missing owner/division/time indexes for wallet transfers, insurance, home/jump clones, contract payments and corporation creation. Existing market, repair, bounty and redeemed-currency time indexes are reused. The upgrade is additive and idempotent; histories are retained.

Live acceptance: Not performed; agent client testing is disabled. Optional maintainer check: select an older wallet month in the native client; native presentation remains unverified.

Automated validation: tool/solution restore and builds passed with zero warnings/errors (final build 1.83 seconds). The affected filter was FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.CorporationWallet|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.LiveWorldTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CurrencyRewardTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.InsuranceTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcCombatTests|FullyQualifiedName~Eden.Protocol.Tests.Repair. That run passed 292 cases in 96 seconds and found one new fixture incorrectly relying on an unseeded market offer. Only the fixture changed afterward; the corrected FullyQualifiedName~Eden.Protocol.Tests.Market.HistoryQueryTests run passed all four cases in three seconds, covering the failure and its neighboring scenarios. Both Python suites passed (3 catalog, 9 formatting), and formatting/diff checks passed. No full .NET suite was requested or run.

## Persistent personal market orders (November 6, 2026)

World schema **87** adds separate personal orders, reserved buy ISK, order-change delivery, broker/escrow payment entries and saved economic settings. Existing NPC order identities, executions, balances and one-time grants are retained. Upgrade is idempotent; existing saves retain development supply/grants. A new world may opt out with `--economy-world` on its first launch; see [economy-world setup](../development-client.md#creating-an-economy-world-without-testing-supply). This does not yet supply ordinary NPC blueprints/skillbooks or complete the ship-production/resource loop.

`IPersonalMarket` exposes typed listing, modify/cancel, outstanding/history/escrow and expiry operations without a client connection. Sell listings remove the selected repackaged stack quantity from usable inventory and retain its unsold quantity in the order. Buy listings reserve their full value. Matching, inventory delivery, both wallets, seller tax, escrow adjustments, execution history and change delivery commit atomically. Insufficient funds, invalid ownership/location, stale modifications, unsupported durations and failed batches roll back. Finished orders remain historical; cancellation/expiry returns only the residual goods/escrow and never refunds broker fees.

Personal matching follows [CCP's brokerage rules](https://support.eveonline.com/hc/en-us/articles/203218932-Buy-and-Sell-Orders): best opposite price first, then modification time and order ID; personal fills execute at the incoming offer. A resting buyer receives any unused price difference back from escrow. Existing development NPC trades retain their saved-price semantics. Both pilots receive execution history, while regional volume includes each personal fill only once through its seller entry. Cash journal entries distinguish escrow deposits/refunds from funded executions so buyers are not charged twice. Market payment journal IDs use their own range above 18 trillion, separate from insurance and other ledgers.

Inert inspection of build **3662168** (`code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**) confirms:

- `marketsvc.pyj` sends `CancelCharOrder(orderID, regionID)` and `ModifyCharOrder(orderID, newPrice, bid, stationID, solarSystemID, oldPrice, range, volRemaining, issueDate)`. Client identity/quote fields are validated against the saved order. Modifications retain the original expiration deadline and reset matching priority.
- `marketutil/brokerFee.pyj`, `marketutil/skilllimits.pyj`, `marketutil/const.pyj`, `inventorycommon/const.pyj` and `appConst.pyj` define the NPC-station 3% base broker rate, 0.3 percentage-point Broker Relations reduction, faction/corporation standing factors 0.0003/0.0002, 100 ISK minimum fee, 300-second modification delay and relist discount `0.5 + 0.06 * AdvancedBrokerRelationsLevel`. Order slots are `5 + 4*Trade + 8*Retail + 16*Wholesale + 32*Tycoon`. Sales tax retains the existing observed 7.5% rate and Accounting reduction. Client-supplied fee amounts do not authorize a different charge. Faction-warfare/location discounts and player-structure fees remain outside this station-local milestone.
- `OnOwnOrdersChanged(orders, reason, False)` invalidates personal order, book, history and escrow caches. Native outstanding/history rows now carry each order's duration and remaining buy escrow. `GetCharEscrow` returns reserved ISK and the asking value of reserved items. Wire booleans and integer 0/1 corporation flags keep their existing distinctions.

Serialization reference reviewed: [Carbon Blue `Marshal.cpp`, af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp), including its distinct integer/boolean handlers and DBRow/reduction forms. Existing Blue adapters are reused without changing the codec.

Connection-scoped monitoring consumes saved, owner-filtered changes, including fills and returned assets caused by another pilot. Offline owners load current balances/orders/assets on reconnect. A host-owned worker expires bounded batches without connected pilots; startup drains overdue escrow before listeners start. The shared next-expiry deadline avoids SQL for unchanged idle expiry checks. This retains normal resident-world checkpoint durability, including its existing crash rollback window; trade settlement does not introduce a separate per-trade disk flush.

The original milestone admitted personal orders at the owner's docked NPC station, station range and durations of 1/3/7/14/30/90 days. Self-owned opposite orders are excluded from matching. The [minimum volume follow-up](#personal-buy-order-minimum-volume) extends the original one-unit minimum.

**Automated validation:** Tool restore, solution restore and isolated-output build passed with zero warnings/errors (4.70 seconds). The final affected filter passed **246 tests in 1 minute 22 seconds**:

```text
FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~Eden.Protocol.Tests.Industry|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~TypedSessionTests|FullyQualifiedName~PilotInventoryTests|FullyQualifiedName~TypedInventoryTests|FullyQualifiedName~ResidentReadTests|FullyQualifiedName~LiveWorldTests|FullyQualifiedName~CharacterCreationTests|FullyQualifiedName~Wallet
```

The native routing filter `FullyQualifiedName~DockedServicesTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~PilotBindingsTests` passed **35 tests in 14 seconds**. Catalog setup policy (3 tests), formatting policy (9 tests), formatting verification (805 files), local documentation link targets and diff checks passed. No full .NET suite was requested or run. Results are under ignored `artifacts/personal-market/results/`.

Coverage includes real manufacturing/listing/offline purchase/reopen, resident checkpoint file reopening, both sides of funded and immediate trades, partial and multi-order fills, competing buyers, tax/fee/escrow accounting, cancellation, stale and unaffordable modification, rollback of invalid batches, slot limits, startup and background expiry, native calls/notifications, economic creation and migration, and zero-SQL idle expiry. Earlier development runs exposed a root-resolved handler fixture, an outdated immediate-only rejection expectation and a pooled read-only checkpoint handle; those fixtures were corrected before the final filters. Outbound rows are checked through named fields and encoding, without treating the intentionally limited inbound codec as a DBRow round-trip decoder.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** On a copied world after a normal rebuild/restart, inspect native My Orders/escrow/history and a two-pilot partial fill; inspect modify/cancel and the recipient's Item Hangar refresh. Native rendering and input remain unverified.

### Personal buy order minimum volume

Pilots can set a minimum volume from one unit up to the entered quantity on a station-range personal buy listing. The resident matcher checks a resting bid against the seller's available quantity and the bid's remaining volume. Once fewer units remain than the original minimum, a seller can fill the entire remainder in one sale. The matcher skips bids that cannot accept the offered quantity and continues in price and time order. A new buy listing can immediately cross existing asks, including individual sell stacks smaller than its minimum. Any remainder becomes a resting bid subject to the saved threshold. Order fees and full escrow use the existing settlement rules.

Inert inspection of build **3662168** confirms that `buyThisTypeWindow.pyj` reads `quantityMin`, defaults to one, and passes it through `marketsvc.pyj` as the sixth argument of `PlaceBuyOrder`. The client rejects a minimum above the entered quantity. `marketsvc.GetSellCountEstimate` and `quote.GetMinVolume` use the lower of the saved minimum and remaining volume. The EVE.js `marketProxyService.js` reference applies that rule to seller fills and matches a newly placed bid against the existing asks before saving a remainder. [EVE University trading guide](https://wiki.eveuniversity.org/Trading)

World migration **229** gives saved personal orders a minimum of one and checkpoints each new listing's original threshold with the order. Market quotes, own-order change events, and current and historical order replies use the existing `minVolume` integer column.

**Automated validation.** The integrated build and exact filter `FullyQualifiedName=Eden.Protocol.Tests.Market.PersonalMarketTests.NativeBuyMinimumVolumeSurvivesCheckpointAndAllowsOnlyTheFullFinalRemainder` passed for the market regression in **0.97 seconds**. The case checks invalid requests, immediate crosses, quote and change fields, checkpoint and reload, rollback below the minimum, escrow, delivery and the complete final remainder.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer check.** Place a buy listing with a minimum above one and sell into it from a second pilot. After a partial fill below the original minimum, check the displayed threshold and sell the remaining quantity.

## Tech I starter production chain (November 6, 2026)

Manufacturing now admits three supported Tech I hulls (Merlin **603**, Venture **32880**, Badger **648**) and the starter fits' Damage Control I **2046** and Expanded Cargohold I **1317**. Existing supported ammunition, turret, mining-laser, shield-booster and afterburner cohorts are retained. Hull admission still requires the catalog's supported assembly policy; utilities require supported fitting definitions. Other ship blueprints remain rejected. Existing skill, ownership, quoted-time/material, slot, transaction, cancellation and exactly-once delivery behavior applies to hull jobs. Outputs are ordinary packaged inventory, using the same assembly, market and fitting operations as purchased stock.

The read-only build **3662168** catalog audit is [starter-production.json](../starter-production.json). Regenerate its exact recipes and the portable test definitions with:

```powershell
python tools/Export-StarterProduction.py --catalog "$env:LOCALAPPDATA\Eden\catalog.sqlite"
```

| Hull | Blueprint | Base manufacturing seconds | Materials per ME-zero run |
| --- | --- | --- | --- |
| Merlin | 950 | 6,000 | 32,000 Tritanium; 6,000 Pyerite; 2,500 Mexallon; 500 Isogen |
| Venture | 32881 | 6,000 | 22,400 Tritanium; 4,200 Pyerite; 1,750 Mexallon |
| Badger | 983 | 12,000 | 80,000 Tritanium; 15,000 Pyerite; 3,750 Mexallon; 2,000 Isogen; 750 Nocxium; 125 Zydrine; 70 Megacyte |

The selected fits use three 75mm Gatling Rail I / Iron Charge S, Small Shield Booster I, 1MN Afterburner I and Damage Control I for Merlin; two Miner I plus the small booster/afterburner and damage control for Venture; and Medium Shield Booster I, 10MN Afterburner I and two Expanded Cargohold I for Badger. This mining fit does not depend on combat drones. Exact recipes and recursive required skills are exported, rather than introducing substitute materials or shortening production times. This follows [CCP's manufacturing model](https://support.eveonline.com/hc/en-us/articles/203210292-Manufacturing).

Every required mineral has a fixed, supported ore recipe in a populated belt: Veldspar/Scordite in Tanoo, Plagioclase in Itamo, Kernite in Asabona, Hedbergite in Otosela, Bistot in G96R-F and Arkonor in PQRE-W. The audit preserves the exact belt/system IDs, positive catalog counts and material yields. It checks that no recipe material is unobtainable through those ores and rejects randomized material sources. This does not replenish depleted belts or prove a safe hauling route.

World schema **88** adds an NPC-order kind and saved institutional stock. Existing orders become development orders without changing IDs, prices, executions, money or grants. NPC institutional orders are separate from development orders. In economy worlds, the server reads the NPC station owner's positive `client/npccorporations.corporationTrades` offers and admits only published blueprint/skill types with positive `client/types.basePrice`. It never seeds finished ships/modules, ammunition or minerals. Corp/type membership and base prices come from the pinned catalog; dynamic live NPC price adjustments and quantities are not exported. Eden explicitly uses catalog base prices and configurable replenishing institutional stock (default 1,000, creation range 1–1,000,000 via `--npc-stock` with `--economy-world`). The value persists across reopen. Stock is created lazily at a visited market station and can be purchased through the existing station-local market operations. Ordinary development worlds retain their existing supply policy.

Catalog-defined suppliers for every selected blueprint and required skill are exported with market-capable station IDs. Skillbooks can be bought and injected through the normal skill-book operation. New NPC orders use the existing named market rows/notifications; no new wire format or Blue codec is introduced. Carbon reference reviewed: [Blue Marshal.cpp af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp). Portable fixtures contain only the relevant game definitions/offers, not a saved world or client installation.

The acceptance simulation starts with established trained pilots, existing capital and the ordinary corvette recovery kit. It mines real ore through paid cycles with catalog yields and cargo limits, consolidates/unloads it, reprocesses complete portions, buys original blueprints from institutionally supplied NPC counters, manufactures two complete fits/hulls, trades between pilots without a selected producer connection, fits the recipient's ship, settles a fatal loss and fits its replacement. Lifecycle reopen checks and expected output/ledger assertions cover the transitions. Controlled fixture movement and deposit positions isolate this workflow from travel; native hauling, combat feel and new-pilot time-to-capital are not established. Skill training, earned income balancing, resource renewal and adjusted installation/reprocessing prices remain their existing separate mechanics/work.

**Automated validation:** Tool restore, solution restore and the final isolated-output build passed with zero warnings/errors (14.35 seconds). The affected filter passed **392 tests in 11 minutes 51 seconds**:

```text
FullyQualifiedName~Eden.Protocol.Tests.Industry|FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~Eden.Protocol.Tests.Reprocessing|FullyQualifiedName~Eden.Protocol.Tests.Mining|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~PilotInventoryTests|FullyQualifiedName~TypedInventoryTests|FullyQualifiedName~FleetTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~InsuranceTests|FullyQualifiedName~ResidentFitTests|FullyQualifiedName~LiveWorldTests|FullyQualifiedName~DockedServicesTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~PilotBindingsTests|FullyQualifiedName~CharacterCreationTests
```

That run covers all three complete production/replacement replays. A subsequent correction keeps NPC entered/remaining quantities consistent when saved institutional stock changes; stack grouping also received a named identity record. After those changes, the final build and this focused filter passed **89 tests in 24 seconds**:

```text
(FullyQualifiedName~StarterProductionTests&FullyQualifiedName!~MinedInputs)|FullyQualifiedName~ProductionInventoryTests|FullyQualifiedName~Eden.Protocol.Tests.Market
```

Earlier development runs exposed fixture assumptions about the corvette recovery kit, market service/publication metadata, nullable test data and probabilistic sub-unit mining yields. Those fixtures were corrected. One initial long replay was stopped after 2 minutes 4 seconds (one test passed; the run was aborted) while the fixture was changed to batch cargo trips and enable the existing production fit cache. A later 12-pass/one-failure replay established the Merlin/Venture chains before the high-volume-ore fixture correction; the final 392-test run supersedes it. No production mining yields or material/time recipes were altered for these tests. Results are under ignored `artifacts/starter-production/results/`.

Catalog setup policy (3 tests), formatting policy (9 tests), formatting verification (817 files), UTF-8/whitespace checks, local documentation targets (443 links) and diff checks passed. The catalog exporter reproduced both checked-in JSON artifacts byte-for-byte. No full .NET suite was requested or run. Native rendering/input, actual travel and new-pilot capital acquisition remain outside automated acceptance.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Inspect the three hull blueprint quotes/delivery and assembled fits; inspect institutional NPC book/blueprint offers in a copied economy world; verify native Stack All/repackaging presentation as described in the [inventory record](inventory.md#production-stack-consolidation-and-repackaging-november-6-2026).

## Renewable belts and economic service charges (November 6, 2026)

World schema **89** adds saved belt deadlines, economic policy, adjusted material prices, system manufacturing indices, service payments and paid manufacturing-job costs. Upgrade preserves existing assets, wallets, executions, insurance contracts and jobs; old jobs retain their recorded zero charge. Existing saves retain their previous service-cost policy, including older economy worlds. Newly created `--economy-world` saves enable normal service charges. Resource renewal defaults to a daily **11:00 UTC** boundary in both modes. Creation overrides are explicit, validated and saved; see the [economy settings example](../economy-settings.example.json) and [creation instructions](../development-client.md#creating-an-economy-world-without-testing-supply). An existing world's saved policy is never replaced by passing creation options again.

### Resource lifecycle

`IResourceRenewal` restores catalog-backed belts independently of connected pilots or system visits. Existing and newly generated belts receive one saved deadline per belt. The host worker checks once per minute, processes at most 32 due belts per admitted batch and serializes batches with market maintenance. Startup drains overdue batches before opening listeners. Restoring a belt and moving its deadline commit together. Restart/repeated calls cannot replay the same boundary; a long absence restores one deposit capacity and schedules the next future boundary, rather than accumulating a stockpile for each missed day.

Renewal reuses the deterministic seeded field: catalog belt/type/count definitions, stable rock IDs, and the existing explicitly local 5,000-15,000 cubic metre deposit policy. Mined or partially depleted generated rocks return to that target. Existing positions, radii and quantities above the generated target are retained. Reconnecting or reading the field does not reset saved quantities. Resident asteroid views invalidate after committed changes, and the existing flight refresh streams restored rocks. Both pilot and faction-NPC miners consume those same saved rows. Unsupported synthetic/developer deposits without a catalog belt are not regenerated by this mechanism. Ice/gas/anomalies and global resource redistribution remain separate work.

CCP's [No Downtime discussion](https://forums.eveonline.com/t/no-downtime-vol-2-feedback-thread/326919?page=3) describes replenishment of ordinary belts as a downtime database activity. Exact resource allocation is unavailable in the client/catalog. Eden's daily full-capacity policy is explicit local configuration, not an implementation claim about Tranquility's undisclosed regeneration algorithm. Renewal continues with wall time while the host is stopped; no NPC activities or earned rewards are replayed for that absence.

The regenerated [starter audit](../starter-production.json) now includes deterministic stargate routes from Jita to each supplier and all seven mineral-source belts. This establishes catalog graph reachability, including low/null security destinations and special-system shortcuts. It does not establish a safe route, practical hauling duration or native travel acceptance.

### Valuation, quotes and settlement

Without an external live price feed, new economy worlds snapshot positive catalog base prices for material types as their explicit offline adjusted-price input. Optional per-type prices and per-system manufacturing indices override those creation defaults. The default manufacturing index is **1%**, a local setting rather than a live activity index. Inputs persist across reopen, are independent of development NPC prices, and never update implicitly from network or player transactions. A required missing/nonpositive material price rejects the operation instead of producing a free service. `config.GetAverageMarketPrices` now returns named type-keyed values with `adjustedPrice` and `averagePrice`; both fields use the saved valuation snapshot. They do not represent measured player-market averages.

Manufacturing charges use the unresearched recipe's material value times runs, system index, **0.25% NPC facility tax**, **4% SCC surcharge**, **0.25% additive Alpha charge** where applicable, and the pinned **5% industry security charge** in systems whose raw security is at least **0.95**. Facility replies carry the saved system index and NPC tax. The server validates the native request's cost/tax against its calculation, derives the other components itself and atomically debits the wallet with materials, blueprint reservation and the job. The saved job retains its total paid cost. Cancellation/delivery/reopen never bill again or refund installation costs.

Reprocessing retains the existing catalog yields, complete portions and leftover ore. Effective station tax is `clamp(baseTax * (1 - 0.15 * corporationStanding), 0, 1)`. Each mineral's charge is its recovered quantity times the effective tax and saved adjusted price. The native quote carries per-mineral `iskCost` and the summed `totalISKCost`. Committing ore consumption, output, wallet debit and the journal is one transaction. Rejections for ownership, capacity, missing inputs, insufficient ISK or overflow leave both money and items unchanged. Successful native operations notify the wallet as well as inventory/job changes. Personal wallet history includes manufacturing entry **56** and reprocessing tax **127**, with separate service journal IDs above 19 trillion and indexed period filtering.

Pinned build **3662168** was inspected inertly, using `code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Sources: `industry/activities/manufacturing.pyj`, `industry/job.pyj`, `industry/const.pyj`, `industryCommon.pyj`, `clonegrade`, `reprocessing/util.pyj`, `inventorycommon/typeHelpers.pyj`, `eveuniverse/security.pyj`, `security/common/const.pyj` and `appConst.pyj`. The request sends cost/tax, not SCC/security amounts. Job components round to whole ISK; reprocessing components round to cents. Inert execution of the pinned Python 2.7 rounding primitive confirmed `round(2.5) == 3`, `round(1.125, 2) == 1.13` and `round(2.675, 2) == 2.67`. Gameplay reproduces exact binary64 rounding and operation order, including Alpha's additive modifier, so half-unit quotes agree with the client. No game client was launched.

Official economic references: [Viridian's installation-fee model](https://www.eveonline.com/news/view/viridian-expansion-notes), [the SCC rate change](https://www.eveonline.com/news/view/patch-notes-version-21-06#patch-notes-for-2024-02-01.1), and [CCP insurance valuation](https://support.eveonline.com/hc/en-us/articles/212726885-Insurance). Wire conversion reuses Eden's existing dictionary, primitive and KeyVal forms; the [Carbon Blue reference af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) was consulted without changing serialization or Destiny formats.

### Money-source and replacement audit

New economy pilots retain ordinary starting skills/corvette/civilian equipment and corvette recovery. They receive no testing wallet grant or development market supply. Catalog NPC pirate bounties remain the existing earned ISK source, including their saved tax/reward rules; player trading transfers existing money, while NPC blueprint/books, broker/relist fees, sales taxes and service charges remove money. Faction NPC mining transfers actual harvested ore to cargo/loot and does not mint pilot wallets. The injected Rookie encounter's guaranteed 100-Tritanium development drop is disabled when testing supply is disabled. Ordinary configured pirate loot remains its existing explicitly local loot policy; paid redemption/admin grants still require their existing explicit operator actions.

When service costs are enabled, Merlin/Venture/Badger insurance uses the same saved ME-zero material valuation rather than the catalog's higher retail hull base value. At the default prices, insured values are **256,000 / 134,400 / 1,869,440 ISK** respectively. A Platinum premium is 30% and payout is 100% of that value; uninsured recovery is 40%. A deliberately destroyed manufactured hull cannot recover its material value plus production fees through insurance. Existing paid policies retain their saved value. Free corvettes/capsules receive no new economy insurance valuation, preventing repeated free-hull payouts. Other hull valuations retain their prior policy and are outside the manufactured cohort. These checks establish accounting consistency, not market profitability, travel safety or a balanced fresh-pilot progression curve.

**Automated validation:** Tool restore, solution restore and the final isolated-output build passed with zero warnings/errors (2.10 seconds). The final affected filter passed **525 tests in 13 minutes 10 seconds**:

```text
FullyQualifiedName~Eden.Protocol.Tests.Economy|FullyQualifiedName~Eden.Protocol.Tests.Industry|FullyQualifiedName~Eden.Protocol.Tests.Mining|FullyQualifiedName~Eden.Protocol.Tests.Reprocessing|FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~Eden.Protocol.Tests.Loot|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~InsuranceTests|FullyQualifiedName~InsuranceLossTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~ResidentReadTests|FullyQualifiedName~ResidentFitTests|FullyQualifiedName~LiveWorldTests|FullyQualifiedName~PilotInventoryTests|FullyQualifiedName~TypedInventoryTests|FullyQualifiedName~FleetTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~DockedServicesTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~PilotBindingsTests|FullyQualifiedName~CharacterCreationTests|FullyQualifiedName~Wallet
```

Coverage includes all three complete hull/fit production-and-replacement chains with charges enabled; three repeated paid ore/reprocessing/ammunition/trade cycles after depletion, renewal and reopen; exact money/fee accounting; insufficient-funds and quote rejection without asset changes; native prices, quotes, job/wallet notifications and journals; bounded background renewal without selected pilots; concurrent field loads, repeated renewal, disabled renewal, startup catch-up and resident checkpoint reopening; configuration persistence and legacy migration; all three material-based paid insurance/loss settlements; and exclusion of development loot in economy mode.

An earlier affected run was stopped after six reported NPC-mining reopen failures: those fixtures created deposits using `TestClock` and reopened with real wall time, legitimately crossing their new renewal deadline. Reopen checks now use their existing simulated clock. The corrected filter `FullyQualifiedName~EconomicLifecycleTests|FullyQualifiedName~NpcMiningTests|FullyQualifiedName~WreckTests` passed **76 tests in 43 seconds** before the final run. Earlier focused development runs also corrected a reply-unwrapping expectation and missing insurance service metadata in fixtures. The interrupted affected run has no completed result and is not counted as passing. The final result supersedes those development runs; results are under ignored `artifacts/resource-economy/results/`.

Both Python policy suites passed (3 catalog tests in 0.227 seconds; 9 formatting tests in 0.017 seconds), formatting verification passed for 824 files, and UTF-8/newline/whitespace, local documentation targets (448 links) and diff checks passed. The catalog exporter reproduced both JSON artifacts byte-for-byte. No full .NET suite was requested or run. Established pilots/capital, controlled fixture movement and deterministic local deposits bound this automated acceptance; native hauling, input/rendering, safety, profit and fresh-pilot time-to-capital remain unverified.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Inspect priced Industry/reprocessing quotes and resulting wallet entries; inspect belt removal/restoration across a renewal boundary; inspect the three hulls' native insurance quotes. Use an isolated economy world. Native rendering, input and economic pacing remain unverified.

## HostCram belt renewal identity repair

On December 2, 2026, HostCram logged `Duplicate resident WorldBeltRenewal identity` on `150561a7`. The saved world had 51
catalog belt IDs assigned to the wrong solar system and 104,064 renewal rows for IDs outside the belt catalog. Startup had
included mining-site deposits with `BeltId = 0` when creating deadlines. SQLite generated identities for those rows, including
IDs already reserved for real belts. The resident lookup introduced in `9ad486ef` looked up existing deadlines by system
before inserting by belt ID, so visiting a belt whose row held the wrong system could stop a capsuleer simulation pass.

Startup now matches saved renewal rows and populated deposits against belt identities and locations in the active catalog.
It removes rows outside the belt catalog and corrects the system of existing belts while preserving their deadlines. The
resident population path checks the primary key if the system lookup misses. Ordinary field population preserves saved ore
quantities, and startup still processes overdue catalog belts on their saved schedule.

### Automated validation

`ResourceRenewalTests.ResidentBeltPopulationRepairsSavedSystemWithoutRenewingOreEarly` reproduced the production exception
on the original code and passed after the repair. The affected selection passed all 73 tests in 46.36 seconds. The
solution build finished in 11.73 seconds with zero warnings or errors. Both Python policy suites passed nine cases each.
Formatting passed in an isolated checkout. The primary workspace's formatting run also picked up unrelated cached NuGet
files under `.artifacts`, so that run reported failures in those files.

```text
FullyQualifiedName~ResourceRenewalTests|FullyQualifiedName~WorldConfigurationTests|FullyQualifiedName~EconomicLifecycleTests|FullyQualifiedName~TrafficGeometryTests|FullyQualifiedName~TrafficPreparationTests|FullyQualifiedName~WorldInitializationTests
```

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## PLEX history and multibuy structure discovery (November 8, 2026)

The maintainer reported `Invalid Packet Destination` for `marketProxy.GetPlexOldPriceHistory` when viewing PLEX history, and `structureDirectory.GetMyCharacterStructures` when opening multibuy. Offline inspection of pinned build **3662168** confirms that `MarketQuote.GetPriceHistory` in `eve/client/script/ui/services/marketsvc.pyj` calls both `GetPlexOldPriceHistory()` and `GetPlexNewPriceHistory()` without arguments. Both now use the existing named history models and native CRowset descriptor, selecting PLEX **44992** and dividing actual saved executions into completed UTC days and the current UTC day. Empty history remains empty; testing-market PLEX executions appear through the existing ledger. This does not add PLEX vault services, account purchases or global trading.

`StructureDirectory.GetMarketDockableLocationsInRegion` in `eve/client/script/ui/services/structure/structureDirectory.pyj` calls `GetMyCharacterStructures()` without arguments and iterates the result with `iteritems()`, filtering each entry's `services` for market access. Eden has no player structures, so the selected-pilot handler returns an empty Python dictionary. NPC stations remain client static data. A list would break this consumer. Both services reject unexpected arguments and keywords and remain unavailable before pilot selection.

Source archive SHA-256: `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. Gameplay references: [EVE University PLEX Vault](https://wiki.eveuniversity.org/PLEX_Vault) and its linked [Trading guide](https://wiki.eveuniversity.org/Trading). Wire forms were reconciled against the pinned client; the unchanged Blue codec reference is [Carbon Blue `af0d65b29f951260ea09140ca11adf5d40566997`, Marshal.cpp](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp). No client code was executed.

**Automated validation:** Tool/solution restore and solution build passed (zero warnings/errors; final build 4.50 seconds). Filter `FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~Eden.Protocol.Tests.Hosting.ServerServicesTests` ran **84 tests in 16.89 seconds: 83 passed, one pre-existing failure**. `TestingMarketTests.GrantJournalUsesNativeCashTransferAndNewPilotsReceiveFundsWithinCreation` expects one selection card after creating a second character. The exact method also failed on unchanged baseline `df862df` in a separate worktree (8.08 seconds including runner startup). All three new regression cases passed in the affected run. No full .NET suite was requested or run.

New coverage exercises selected-pilot gating, docked and in-space empty collections, malformed arguments/keywords, no read notifications or trade seeding, a real multibuy purchase after structure discovery, saved wallet/executions after reopening, and exact UTC-midnight history separation matching the existing batch reply. Outbound CRowset constructors are inspected and encoded; Eden's inbound decoder does not implement those native reductions. Initial development runs exposed missing routes and test-fixture assumptions, which were corrected; they are not passing validation. Both Python policy suites passed (8 catalog checks in 1.806 seconds; 9 formatting checks in 0.044 seconds). Formatting verification passed for 1,176 files, including the 140-column policy; combined Python/format verification took 40.70 seconds. UTF-8, final-newline, trailing-whitespace, local documentation targets, new section anchors and diff checks passed.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Open the PLEX price-history view; open multibuy and purchase an available station item. Native rendering and input remain unverified.

## Complete NPC hub supply (November 16, 2026)

Regional hub supply now imports every eligible positive `corporationTrades` offer from the pinned build-3662168
NPC corporation catalog. The previous blueprint/command-center restriction omitted trade goods, many skillbooks,
quantum cores, and other NPC-seeded assortments from regions whose hub corporation did not supply them directly.
Positive fractional trade weights count as sell offers. Negative weights remain corporation-specific buy offers;
hub aggregation never turns them into sell offers. Ordinary stations keep their original corporation assortments.
The existing Regional hub supply switch controls this global assortment independently of beginner supply.

Missing player-market snapshot sell quotes now fall back to a positive catalog `basePrice` for every eligible NPC
sell offer. Previously only manufacturing originals and a small industrial allowlist received that fallback.
Existing snapshot sell prices and explicitly edited skillbook prices retain precedence. No player-production unlock
is needed to buy institutional supply. This does not add NPC supply for items without an NPC sell offer.
Existing publication, market membership, advanced-output blueprint and player-supplied industrial-input safeguards remain.
Manufacturing output tiers take precedence over a blueprint's own tech tag when every output is known Tech I.
This admits NPC-sold blueprint **37346**, Standup XL-Set Laboratory Optimization I Blueprint, whose own tech tag is
inconsistently Tech II while its product **37183** is Tech I. Unknown product tiers retain the blueprint-tier safeguard.

The complete portable [catalog fixture](../../tests/Eden.Protocol.Tests/Fixtures/NpcSupplyCatalog.json) records
2,394 distinct positive NPC sell types: all 2,308 published market offers and 86 unpublished/nonmarket entries.
It includes all offered type definitions, manufacturing output tech levels,
NPC trade weights, and an explicit excluded-type audit. Regenerate it from a read-only installed catalog with:

```powershell
python tools/Export-NpcSupplyCatalog.py --catalog path/to/catalog.sqlite
```

Of the published market types with positive NPC trade weights, 306 lack a snapshot sell quote: 287 blueprints,
17 skillbooks, Soil, and the Keepstar quantum core. Some blueprints and Deep Core Mining already used catalog-price
exceptions; the generalized fallback closes the remaining gaps. Electronic Parts already has a snapshot price;
its availability outside the original supplier regions is addressed by the full hub assortment.

Gameplay reference: [EVE University industry](https://wiki.eveuniversity.org/Industry) describes NPC commodities as
manufacturing/research inputs and distinguishes them from player-built goods. The installed `evejs` reference
`server/src/services/market/marketState.js` was also inspected; its synthetic ship seeding is not authoritative for
the pinned catalog NPC assortment. That local checkout has no Git revision metadata. No transport, Blue, or Destiny
behavior changed. Native market row shapes and notifications retain their existing adapters.

The fix reuses resident institutional order preparation, settlement, and checkpoints. Existing order identities,
purchases, inventories, balances, player orders, and transaction history are preserved. On an updated host, market
preparation adds missing offers lazily; deployment and restart of the remote host are separate from this change.

**Automated validation:** Development began with exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Market.NpcAssortmentTests.EveryPublishedNpcSellTypeIsAvailableWithoutProductionUnlocks`.
The expanded all-2,308-offer regression passed (build 20.88 seconds; test command 10.39 seconds). The initial affected
NPC supply, blueprint and planetary market filter passed 40 cases in 31.83 seconds. After rebasing onto main
`d44a154a`, tool/solution restores and the solution build passed with zero warnings/errors (build 11.72 seconds).
The final filter was:

```text
FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~Eden.Protocol.Tests.Administration.WorldSettingsPageTests
```

That affected check ran 300 cases in 101.68 seconds: 298 passed, including all 15 new assortment/tier cases.
Two existing SQLite-trigger rollback fixtures failed and were reproduced with exact method filters on unchanged
main `d44a154a`: `NpcRestingOrderTests.MaintenanceUsesPricePriorityAndRejectsDuplicateConsumptionAfterRollback`
failed during checkpoint disposal with SQLite `settlement failure` (12.83-second baseline command), and
`RegionalMarketTests.FailedPaymentRollsBackStockGoodsAndHistoryAndRetrySettlesOnce` failed during fixture cleanup
with a locked `world.sqlite.owner` (9.83-second baseline command). Those pre-existing failures remain unresolved;
the broader run is not reported as fully passing. Both Python policy suites passed (8 catalog checks in 0.982 seconds;
9 formatting checks in 0.017 seconds). Formatting verification passed for 2,361 files, including the 140-column
policy. UTF-8, final newlines, trailing whitespace, local documentation targets and `git diff --check` passed.
No full .NET regression suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** After updating/restarting the host with Regional hub supply enabled, inspect native
market categories and buy an NPC trade good at a regional hub. Native rendering and input remain unverified.

## Market preset changes and demand batching

Administrators stage market presets in **Economy & market** and activate them at restart. Standard requires a
compatible live order snapshot. NPC only uses the station corporation’s catalog assortment.
[Market settings](../world-configuration.md#market-presets) · [Earlier validation](https://github.com/CJ-SPT/Eden/blob/c31ac05af42c133567e203bb6859799c19af3852/docs/protocol/industry.md)

A follow-up server capture showed recurring market-demand owner holds of roughly 400–550 ms. The previous
change indexed recovery-deadline lookups. The maintenance turn could still prepare and settle a full page of
listings while holding the world owner. Each resident poll now visits up to eight station/item pairs and
settles up to 16 listings. It checks a 25 ms elapsed budget between pairs. A single pair and the commit can
overrun that budget. The poll advances regional stock directly for those pairs, and resumes at the first
unfinished listing or pair after commit. Existing price priority and recovery deadlines govern settlement.

### Automated validation

The solution built in 4.73 s with zero warnings or errors. The four exact cases passed in 9.29 s.
They staged NPC only, Standard and Testing in a test save, restarted with an existing player bid
and balance, and bought stock from the selected market. Standard rejected a missing snapshot before
the test installed its compatible fixture. The demand test resumed past 24 unfillable listings and
settled the later sale once. Revision `9ad486ef` rejected the preset changes and processed all 25
demand locations in the first poll.

A broader 96-case run passed 94 cases in 114.67 s. Both corvette industry replays failed while comparing
human and bot starter equipment. Both reproduced the same mismatch on `9ad486ef`, before any market
trading in those replays. The run omitted the previously documented SQL-trigger rollback fixture.

The market, configuration and administration filter passed 59 cases in 20.92 s. Both Python policy suites
passed all 17 checks. Formatting and the two new local documentation links passed verification.

```text
(FullyQualifiedName~StandardMarketTests|FullyQualifiedName~NpcRestingOrderTests|FullyQualifiedName~WorldConfigurationTests|FullyQualifiedName~AdministrationComponentTests)&FullyQualifiedName!~MaintenanceUsesPricePriorityAndRejectsDuplicateConsumptionAfterRollback
```

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Select **NPC only** on an existing save, save, and restart.
- Compare the server's market-demand owner holds during population growth.

## Progressive regional markets — November 8, 2026

Historical implementation: the production-driven policy recorded below supersedes the time-based unlocks and material-derived quotes in this section. Existing section anchors and validation evidence are retained.

Schema 119 adds `WorldRegionalMarketStock`, retaining an order's anchor and last economic replenishment boundary. A new regional NPC order kind uses the native market rows and existing transactional settlement. Economy worlds adopt this policy by default. The saved nullable `economy.progressiveMarkets` override supports switching an existing development save through the Economy card. Historical development/institutional order identities and the personal order lifecycle are retained.

The regional economy uses the existing persisted human-active clock. Material supply and ore demand start immediately. Equipment unlocks at four hours and the audited Venture/Merlin/Badger cohort at eight/sixteen/twenty-four hours. Targets grow at eight-hour boundaries up to four times the initial capacity. Every ten minutes, stock and demand recover one sixth of their target, capped at that target. Partial intervals survive market reopening and checkpoints. Prices respond to depletion by up to fifteen percent and retain a positive local spread. A hub's mineral bid can exceed a mining station's mineral ask after tax. Direct trades settle money, goods, fees, ledger and finite quantity together. Regional growth leaves resting player orders open and records only executed player trades in native history.

Immutable station/product profiles share the catalog lifetime. They reuse the manufacturing capability reader, product-to-blueprint relationship, material quantities, output portions and deterministic ore yields. Saved adjusted prices take precedence over pinned material reference prices. The current station and regional hub prepare lazily, with existing regional markets advanced when viewed. Ambient miners and haulers have their own finite encounter assets and share this economy through player intervention and ordinary loot/inventory rules.

References checked during design and implementation include [EVE University industry](https://wiki.eveuniversity.org/Industry), [manufacturing](https://wiki.eveuniversity.org/Manufacturing), and [trading](https://wiki.eveuniversity.org/Market). These describe the material, production and station-trading relationships. The progression rates and regional NPC supply are explicit Eden policy. Native market adapters retain the existing build-3662168 wire shapes.

**Automated validation** — Regional market cases cover finite stock, direct sales, gradual recovery, retained partial intervals, several weeks of shared playtime, simultaneous buyers for the last unit, rollback/retry, local resale loss, profitable transport after tax, the saved development-world switch, and persistent player listings and balances after reopen. Transport in the margin test uses controlled fixture relocation. Encounter integration tests separately exercise actual two-gate travel and cargo continuity. The resource-renewal fixture now advances its running resident world through its supported renewal operation; the starter-chain assertions admit regional orders while still rejecting development supply.

**Live acceptance** — Not performed; agent client testing is disabled.

**Optional maintainer checks** — Inspect native stock and price changes after a direct trade. Compare mineral prices between a mining station and its regional hub.

Final automated checks used the combined capsuleer/market/administration/institutional filter, passing 194 cases in 62 seconds (64.90 seconds including startup). Following the final queue and local-preparation corrections, the capsuleer/resident-world/simulation filter passed 99 cases in 40 seconds (42.31 seconds including startup). The final seven regional market cases, including all three remotely visible hub hulls, passed in six seconds (8.02 seconds including startup). Exact filters were recorded through `tools/Test-Feature.ps1`; the affected class filters were `FullyQualifiedName~Eden.Protocol.Tests.Capsuleers`, `FullyQualifiedName~Eden.Protocol.Tests.Market`, `FullyQualifiedName~AdministrationComponentTests`, `FullyQualifiedName~InstitutionalRestockingKeepsEnteredVolume`, `FullyQualifiedName~InstitutionalSupplySellsOnlyCatalogBlueprints`, `FullyQualifiedName~LiveWorldTests`, `FullyQualifiedName~LiveSimulationTests` and `FullyQualifiedName~RegionalMarketTests` in the combinations above.

An earlier broader 247-case run passed 245 and failed two institutional-only assertions that also included the new regional offers. Those assertions were corrected to check institutional orders specifically and passed the later affected checks. That broader run completed the three starter mining/production/trade/fitting/loss/replacement cases, plus economy lifecycle, migrations, world configuration, administration, architecture and login coverage. Development checks also corrected the renewal fixture's attempt to initialize a running world. Tool and solution restores, solution builds with zero warnings/errors, both Python policy suites (eight catalog and nine formatting cases), formatting verification, UTF-8 documentation checks, 460 local documentation targets and diff checks passed. No full .NET suite was requested or run.


## Beginner market supply — November 11, 2026

Production-driven progression previously required the first player to manufacture every ship and module before NPCs could sell it.
Ordinary career-agent ship/equipment rewards are not implemented. The beginner cohort now provides an earned-ISK purchasing route
out of the corvette, while later products keep their production unlocks.

Every market-capable, high-security character starting station and each existing regional hub supplies the Merlin, Rifter,
Punisher, Incursus and Venture immediately. Starting stations follow the same school-system mapping and single-station
starter-school rule as character creation; alternate stations in the school record do not become suppliers merely by appearing
in that list. Ordinary secondary stations retain their existing unlocked-product assortment.

Basic stock includes Miner I, 75mm Gatling Rail I, 125mm Gatling AutoCannon I, Gatling Pulse Laser I, Small Shield Booster I,
Small Armor Repairer I, 1MN Afterburner I and Damage Control I, plus Iron Charge S, Antimatter Charge S, EMP S and Standard S.
All direct and transitive prerequisite skillbooks for these hulls and items are resolved from the pinned catalog. Supply still
requires publication, a market group, Tech I eligibility and a positive embedded sell quote; faction/advanced variants and
blueprints are not bootstrap products. Missing quotes do not invent prices or goods.

Prices use the existing dated market snapshot, with the normal 5% secondary-station margin. Starter stations receive full initial
capacities of five hulls, 50 modules/books and 5,000 charges per type, sharing existing human-active capacity growth, ten-minute
finite recovery and scarcity pricing. Buying uses ordinary inventory, ownership, skill and wallet rules. Starter supply creates
no production audit unlock, grants no ISK or skills, and preserves player listings. Successful later manufacture still records its
normal exactly-once unlock. Existing saves adopt the cohort lazily on market access after updating/restarting; no schema change,
manual save edit or world reset is required. Testing-only market mode and the existing grant settings retain their own policy.

The ordinary Venture blueprint remains an ORE NPC offer in Outer Ring, not a beginner-stock original. Strip Miner I blueprints
retain their catalog suppliers. Their prices and the production inputs are unchanged; a Venture uses regular mining lasers,
not barge strip miners.

References: build **3662168** `client/types`, `client/requiredskillsfortypes`, dogma, race starting-skill bundles, schools and
school maps. [EVE University career agents](https://wiki.eveuniversity.org/Career_Agents) describe the usual early ship/equipment
bridge, and the [ORE ship guide](https://wiki.eveuniversity.org/ORE_Basic_Ship_and_Skill_Overview) distinguishes Venture lasers
from barge strip miners. These references guide the cohort; the local supplier/replenishment policy is explicitly Eden's.
The reference evejs `starterShipFittingState.js` was inspected for its starter-fitting boundary; no source was copied, and no
Carbon codec/transport/Destiny behavior changes. Native market order, inventory and skillbook wire forms are unchanged.

Reproduce the portable catalog evidence with:

```powershell
python tools/Export-StarterMarket.py --catalog "$env:LOCALAPPDATA/Eden/catalog.sqlite" --output tests/Eden.Protocol.Tests/Fixtures/StarterMarketCatalog.json
```

**Automated validation:** Tool/solution restore and the final solution build passed with zero warnings/errors (9.62 seconds).
The affected filter below passed **264 tests in 346.98 seconds**, including **18 new starter-market cases**, all three complete
mining/production/trade/fitting/loss/replacement paths, startup, migrations and character creation. The full-catalog cases ran
with `EDEN_MARKET_PERFORMANCE_CATALOG` pointing at the installed read-only catalog. Warm market profiles used **zero SQL
commands, connections and fitting calculations**; cold station profiles used six commands. Both Python policy suites passed
(eight catalog cases in 3.789 seconds; nine formatting cases in 0.103 seconds). The portable export reproduced byte for byte,
and changed-file UTF-8, newline, whitespace, new topic links/anchor and diff checks passed. Formatting verification passed for
1,676 files, including the 140-column check. No full .NET suite was requested or run.

```text
FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~Eden.Protocol.Tests.Industry.IndustryTests|FullyQualifiedName~Eden.Protocol.Tests.Industry.StarterProductionTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CharacterCreationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting.GameplayDependenciesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting.DataModelOwnershipTests
```

Coverage verifies fresh market supply, school mapping, finite stock and persisted settlement, catalog rejection variants, and
purchases/fitting/online checks for all four racial combat frigates plus the Venture. Each tested starter fit, ammunition and
needed skillbooks costs less than 750,000 ISK at its starting station. Additional training is applied explicitly by those tests;
books do not waive native training requirements. Development checks corrected fixture geography and protected bootstrap stock
from a synthetic Tech II catalog variant. Two broader development runs were interrupted after failures; the final affected run
supersedes them. The final correction updated an old one-fifth ammunition-stock assertion to the intended full starter capacity.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** After restarting, inspect starter-station stock and buy/assemble a first ship. Native presentation,
input, travel safety, combat difficulty and time spent training remain unverified.

## Production-driven market progression — November 8, 2026

A new server world starts with NPC supply only. The pinned catalog's signed `npccorporations.corporationTrades` entries identify the station owner's sell offers and buy demand. Published physical market types are eligible, including skillbooks, original blueprints, NPC shuttles and trade goods. Eden does not infer NPC supply from publication or a market group alone. Institutional sell stock replenishes to the saved `institutionalStock` setting; native buy demand remains finite. Supplier locations retain their catalog corporation geography and are materialized on market access; the regional hub is also materialized when its region is viewed. Ordinary personal orders remain available independently of progression unlocks.

Claiming a completed manufacturing job inserts one permanent `WorldMarketUnlock` row per product type, shared by all accounts and regions. The row records the originating account, pilot, job and claim time. It commits in the delivery transaction with inventory and task tracking. Installed/ready jobs, cancellations, rejected/rolled-back deliveries and autonomous negative-account pilots do not unlock supply. Repeated delivery and later builds retain the first claim. Unlock audit identities have no deletion cascade, so removing a character or industry history cannot relock its product. The catalog must identify a manufacturing blueprint for the product.

Blueprints are never progression products. Institutional blueprint offers also reject Tech II/III blueprints using blueprint/product tech-level attributes. Finished T2 products have no market tech-level restriction and can unlock on manufacturing delivery. Titan group **30** and supercarrier group **659** are excluded; ordinary carrier, dreadnought and other capital groups remain market-eligible. This does not expand the existing manufacturing/invention engine: invention, BPC production and capital manufacturing that Eden does not yet implement cannot generate a legitimate claim through this change. Existing supported industry cohorts use the complete delivery/unlock path now.

Each region with a market-capable high-security NPC station has one generated-supply hub station/system. Security uses the existing raw **0.45** high-security boundary. The five existing live-hub station identities are preferred when present; other regions choose deterministically by gate connections, station count and station ID. Regions with no such station receive no generated regional supply. Low-security/null-security NPC suppliers and personal listings retain their ordinary location rules. The hub carries every unlocked product with a usable snapshot quote. Secondary high-security factories carry the deterministic odd-type-ID half of non-ship products with one-fifth the hub capacity; other stations retain institutional supplies. Hub starting capacity is five ships, 5,000 charges or 50 other products. The existing shared human-active-time capacity growth (up to four times starting stock), finite ten-minute stock recovery and at-most-15% local scarcity response remain; elapsed time never unlocks a product. Secondary quotes use a 5% less favorable spread. Local price/stock differences support travel without guaranteeing hauling profit.

`src/Eden.World/Market/market-prices.json` is an embedded, offline snapshot of **19,425 types** captured November 8, 2026, **22:48:41–22:48:55 America/New_York** (November 9, **03:48:41–03:48:55 UTC**). Its source is [Fuzzwork's real-market aggregate API](https://market.fuzzwork.co.uk/api/), using volume-weighted best-5%-of-volume buy and sell quotes from Jita 4-4, station **60003760**. **481** types without a usable Jita quote use an observed global aggregate, location **0**; each quote records its source location. The retrieval window is recorded, rather than claiming every aggregate was sampled at one instant. Missing sides are left absent; missing/invalid/crossed books do not get fabricated prices or spreads. Institutional orders use the corresponding captured side directly. Generated regional orders use those sides as anchors, with the stated local modifiers. These are dated modern market values, not historical prices reconstructed for client build 3662168. Saved Eden execution history continues to contain real Eden trades only, not imported volumes.

Refresh deliberately with `python tools/Export-MarketSnapshot.py --catalog <catalog.sqlite> --output src/Eden.World/Market/market-prices.json`, rebuild, and restart. The exporter reads the catalog without writing, validates positive volume/prices and preserves the previous file on failed export. There is no runtime network dependency. Types without a usable snapshot stay unseeded until a later deliberate refresh. NPC eligibility is from the pinned catalog, not a claim of exact current Tranquility NPC quantities or supplier stock.

World schema **122** backfills unlocks from already-delivered player jobs, in claim-time/job order. It retires prior time-unlocked regional supply while retaining order identities, stock records, trades, personal orders, inventories and wallets. Eligible old order identities reactivate from the new snapshot on access. Existing development saves retain their configured market mode; enable **Progressive regional markets** in local administration and restart to adopt this policy. New server worlds use progression automatically while retaining the existing starting-wallet policy. `--testing-market` explicitly creates a new full testing-market world; it cannot be combined with `--economy-world`. `--economy-world` still disables testing wallet grants and enables economy service costs. No installed runtime save was edited during development.

References: [EVE University blueprints](https://wiki.eveuniversity.org/Blueprints), [manufacturing](https://wiki.eveuniversity.org/Manufacturing), [invention](https://wiki.eveuniversity.org/Invention), [trade hubs](https://wiki.eveuniversity.org/Trade_hubs), pinned build-3662168 corporation/type/blueprint/station/system records and the existing native market/industry adapters. [Carbon Blue Marshal.cpp, af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) was consulted; DBRow, cached market reply and industry-delivery wire forms are unchanged. Production-triggered global supply, secondary assortment and recovery are explicit Eden gameplay policy.

**Automated validation:** Tool restore and solution restore passed. Final solution build passed with zero warnings/errors in 8.60 seconds. The affected filter `FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~Eden.Protocol.Tests.Industry|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldConfigurationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.LiveWorldTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **224 cases in 3 minutes 23 seconds**. One additional cross-region fixture was then added and passed through `tools/Test-Feature.ps1 -Filter 'FullyQualifiedName=Eden.Protocol.Tests.Market.RegionalMarketTests.OneClaimStocksAnotherRegionAndARegionWithoutHighSecurityGetsNoGeneratedSupply'` (one case, build 6.62 seconds, tests 7.33 seconds). No implementation changed between these two runs. The initial exact development filter was `FullyQualifiedName=Eden.Protocol.Tests.Industry.IndustryTests.MaterialsBecomeAReadyJobThenDeliverRealAmmunitionExactlyOnceAcrossRestart` (one case, tests 5.58 seconds). Both Python policy suites passed (**8 catalog setup**, **9 formatting**); formatting, added documentation links/anchors, UTF-8/newline/trailing-whitespace and diff checks passed. Coverage includes actual delivery, early/ready/cancelled jobs, transaction rollback and retry, another account's quotes, restart/backfill idempotence, startup NPC shuttles/commodities/blueprints/books, T2 blueprint rejection, capital-group eligibility, high-security hubs, finite concurrent trades, stock recovery, personal counterparties and complete starter production/loss/replacement. Early development runs were interrupted on failures: missing Jita-only blueprint quotes prompted the global fallback, and the production fixture was updated to price personal listings competitively against newly unlocked NPC stock. The completed affected run covers both corrections. The full .NET suite was neither requested nor run. Native presentation and future unsupported production cohorts remain outside this automated acceptance.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** On a copied progression save, compare the native market before and after claiming a production job; inspect the hub and a secondary station to confirm presentation and travel choices. No agent gameplay acceptance was performed.

## Industrial NPC demand — November 9, 2026

Progression markets now separate NPC buying from production-unlocked selling. Published physical market resources
(ore, ice, gas, minerals, salvage and industrial materials) and all Tech I items
have buyers before any production claim. Supported Tech II/III products require a claimed production unlock for demand.
Faction items, blueprints, skills, nonphysical types, titans and supercarriers receive no generated demand. Eligible loot can sell without manufacturing provenance. Missing snapshot bids stay absent.

High-security regional hubs buy every eligible type. Mining stations buy raw resources; factories buy materials and
the existing odd-type-ID half of non-ship manufactured goods. Other institutional orders retain their catalog policy.
Hub quantities represent approximately 150 million ISK per type, growing at eight-hour active-play boundaries to
600 million after 24 hours. Specialists receive one fifth of the budget and a 5% lower anchor. Quantities round down,
with one unit minimum and an Int32 cap. Expensive single items can exceed the nominal budget. Demand recovers in
six ten-minute active-play steps and quotes fall by at most 15% as demand depletes. Offline wall time adds no demand.
NPC selling quantities, snapshot quotes and manufacturing-triggered global supply unlocks retain their existing rules.

Schema 133 adds a per-order demand-policy marker. Premature advanced-product bids retire until their production unlock;
faction meta-groups 4 and 52 remain excluded. Racial faction affiliation does not exclude ordinary Tech I ships such as
the Merlin. Existing bids preserve IDs, depleted proportions and partial recovery
boundaries when lazily upgraded once. Newly eligible bids start full. Repeated access/reopen does not reset depletion.
Market preparation caches immutable eligibility, filters requested types and inserts new station orders in a batch.
Best-ask calls never load or create buy demand. Station security, institution offers and blueprint attributes load in
batches rather than issuing thousands of catalog queries under the world owner; warmed catalog profiles use no SQL.
Existing saves retain their selected market mode; enable Progressive regional markets and restart to adopt progression.

Gameplay reference: [EVE University trading](https://wiki.eveuniversity.org/Market) and
[manufacturing](https://wiki.eveuniversity.org/Manufacturing). The demand budgets, recovery and NPC product buyers are
explicit Eden solo-economy policy. The pinned build-3662168 market wire forms are unchanged. Carbon Blue reference
reviewed: `fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae`, `src/Marshal.cpp` (inert source inspection).

**Automated validation:** Tool/solution restore and the solution build passed with zero warnings/errors (1.37 seconds).
The final affected run passed 221 cases in 5 minutes 5 seconds with two workers. Filter:
`FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~Eden.Protocol.Tests.Industry.IndustryTests|FullyQualifiedName~StarterProductionTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~WorldConfigurationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`.
Both Python policy suites passed (8 catalog and 9 formatting cases), as did formatting and line-width verification.
The final validation sequence took 337.45 seconds. A separate read-only full-catalog check passed:
cold station profiles used 8 SQL commands / 3.26 seconds, cold demand used 5 / 2.33 seconds, and warm profiles used
zero SQL commands, connections or fitting calculations / 1.18 ms. This measures catalog preparation, not a live
GetRegionBest frame or native acceptance. The focused best-ask test separately bounds SQL/connections and proves
that sell-price reads do not load or create demand. Full .NET regression was not requested or run. Exact initial filter:
`FullyQualifiedName=Eden.Protocol.Tests.Market.IndustrialDemandTests.ProgressiveMarketHasMaterialAndProductBuyersAndOnlyBootstrapProductSupply`.
It passed one case. The initial 65-case dependency run passed 62 and failed three new fixture cases because they
attempted cached reads through a writable catalog context. Those cases now close the editor before opening a reader.
A later broad dependency run was interrupted after the
user clarified that advanced-product demand must require a production claim; it is not counted as completed validation.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Compare material and unclaimed-product bids at a hub and a specialist station.

## NPC purchases from resting sell orders — November 9, 2026

Progression-market buyers now consume personal station sell listings priced at or below their advertised bid. NPC fills
pay that bid, including when the listing asks less. Existing sales tax and listing/relisting broker fees apply. Eligible
listings sort by lowest asking price, then modification time and order ID. Placement and modification match immediately;
older eligible listings settle before a new immediate sale can consume their demand. Personal buyers retain their existing
matching and escrow rules. NPC purchases consume escrowed goods rather than delivering them into NPC inventory.

`IMarketDemandMaintenance.AdvanceDemand` is a typed Gameplay boundary implemented by the existing market store and
scheduled by Server market maintenance. Each batch scans at most 100 open sell listings and commits at most 100 fills.
An indexed ID cursor moves past unfillable pages. Cached active-time deadlines avoid SQL, connections and fitting
calculations between due work. Other selected human pilots can keep demand recovering while the seller is offline;
no selected humans means no autonomous NPC purchases. Reopen uses saved demand and real listing expiry, without
replaying missed hypothetical trades. Late maintenance can consume only currently recovered capacity.

Wallet, tax, NPC quantity/quote, listing quantity/status, real execution, task tracking and durable own-order updates
commit together. Failed transactions leave the deadline/cursor unchanged and can retry without duplicate credit.
Cancellation and expiry return only unfilled escrow; already sold units never return. The new open-sell index is
idempotently reconciled during ordinary world opening. Native market and notification wire forms are unchanged.

**Automated validation:** The required tool/solution restores and build passed with zero warnings/errors (0.71 seconds).
The affected market, industry-operation, migration and hosting filter passed 207 cases in 37 seconds with four workers.
Filter: `FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~Eden.Protocol.Tests.Industry.IndustryTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`.
Both Python suites passed (8 catalog / 9 formatting cases), and formatting/width verification passed. That sequence
took 64.91 seconds. The exact initial filter
`FullyQualifiedName=Eden.Protocol.Tests.Market.NpcRestingOrderTests.PlacementCrossesAtAdvertisedNpcBidAndPaysTaxExactlyOnce`
passed one case. All five initial
resting-order scenarios passed after correcting the test helper to inspect exhausted bids in persistence rather than
the public book, which intentionally hides zero-volume bids. A real researched-ammunition job also passed the profit
check after valuing consumed materials at snapshot asks, paying actual enabled industry fees and trained sales tax.
The concurrency regression uses awaited tasks; an initial build caught and corrected a blocking test-result access.
A broader run was interrupted when the starter-chain fixture listed a product below its NPC bid: the new buyer
correctly consumed it before the second player could buy it. That player-to-player scenario now quotes between
the real bid and ask. The exact
`FullyQualifiedName=Eden.Protocol.Tests.Industry.StarterProductionTests.MinedInputsBuildTradeFitLoseAndReplaceEachStarterRoleWithoutDevelopmentPurchases`
filter then passed all three hull variants in 206.88 seconds (build 13.50 seconds). No full .NET regression was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Inspect native partial-listing updates and wallet credits while the selling pilot is offline.

## Inventory estimates and reference market history — November 9, 2026

`config.GetAverageMarketPrices` previously returned only the saved adjusted industrial inputs, and returned an empty map
when service costs were disabled. Most finished goods therefore lacked the `averagePrice` read by inventory and other
estimated-value views. `IMarketValuations` now supplies every published snapshot-priced catalog type independently of
service-cost settings and manufacturing unlocks. Inventory estimates use the existing snapshot's bid/ask midpoint or
its sole available quote side. Unknown/unquoted items stay unpriced. Saved adjusted prices and their service-cost gate
remain separate: inventory estimates and simulated history cannot change manufacturing fees or NPC trade quotes.

Pinned build-3662168 `invWindow.Inventory.UpdateIskPriceLabel` reads `eveFormat.GetAveragePrice(item)` and multiplies by
stack size. That helper returns None for blueprint copies and otherwise reads
`inventorycommon.typeHelpers.GetAveragePrice(typeID)` from `cfg._averageMarketPrice[typeID].averagePrice`. The server
supplies the map before pilot selection. Blueprint-copy exclusion is unchanged; no client archive patch is used.

The ticker's `TickerItem.LoadData` rejects fewer than seven daily entries, nonpositive prices and histories without
traded volume. It batches ordinary types through `GetHistoryForManyTypeIDs` and PLEX through `GetPlexHistory`.
The graph/table use individual old/new history routes with the same native `CRowset` descriptor. A new solo world has
too few actual local executions for these displays. Eden therefore creates **simulated reference history**, using the
existing embedded market price snapshot. This is generated NPC reference activity, not historical Tranquility trades
and not executed trades in the saved Eden world. No external history download or extra dataset is required.

`MarketReferenceHistoryRules` generates 30 consecutive UTC days on demand. Each item's midpoint/sole quote anchors the
series, with deterministic daily variation up to 3% and a 0.5% low/high band (rounded to representable cents). The last
reference day ends exactly at its snapshot anchor. Positive reference volumes vary from 75% to 125% of the existing
initial hub demand quantity; reference order counts are capped at 20 and cannot exceed units. Fixed integer mixing
keeps output stable across processes and runtime versions. `MarketHistorySource.SimulatedReference` marks these rows
internally; actual rows retain `LocalExecution`. These source labels do not change the pinned client wire descriptor.

The 30-day window ends on the completed UTC day before the price snapshot's recorded capture date. It does not slide
or reroll on server restart. Refreshing the existing price snapshot deliberately refreshes this dated baseline too.
The rule is cached per requested type, so the server does not construct a complete universe-sized history upfront.
Local regional executions replace simulated statistics completely for an overlapping type/day. Actual local averages
remain quantity-weighted, personal fills count once, future rows are excluded and the 365-day local window remains.
Individual, batched and PLEX routes share this merged result and the same old/new UTC boundary. Reference reads do
not create orders, ledger executions, wallet credits, inventory, manufacturing unlocks or demand replenishment.

Existing own-order/account notifications and native order-cache invalidation remain unchanged. The client retains its
native ticker cache behavior; restarting it refreshes a ticker already loaded in that session. Restart the server and
client after deployment to load the new price feed and baseline. Native rendering remains unverified by agent tests.

References: [EVE University market](https://wiki.eveuniversity.org/Market), pinned inventory/market/ticker bytecode read
inertly, and Carbon Blue `src/Marshal.cpp` at `fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae`. Existing row, integer-volume,
KeyVal and tuple/list wire forms are retained. The simulated baseline is explicit Eden policy requested for solo play.

**Automated validation:** The exact
`FullyQualifiedName=Eden.Protocol.Tests.Market.MarketReferenceHistoryTests.ReferenceGenerationIsStableBoundedAndAnchoredToItsQuote`
regression passed first, followed by all 11 valuation/reference/compatibility cases. Final tool restore, solution restore,
build, affected tests, both Python policy suites (8 catalog and 9 formatting cases) and formatting verification passed
in **494.97 seconds**. The affected filter
`FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~EconomicLifecycleTests|FullyQualifiedName~Eden.Protocol.Tests.Industry.IndustryTests|FullyQualifiedName~StarterProductionTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`
passed **236 tests in 458.58 seconds**, including all three starter-hull variants. This was a filtered run, not the full
.NET regression suite; no full regression was requested or run. Added documentation links and anchors also passed.

The exact
`FullyQualifiedName=Eden.Protocol.Tests.Market.MarketCatalogPerformanceTests.FullCatalogValuationFeedFitsTheTransportAndWarmReferenceReadsUseNoSql`
filter then passed against the installed read-only catalog with `EDEN_MARKET_PERFORMANCE_CATALOG`: build **1.45 seconds**,
runner **4.15 seconds**. All **19,425** average-price rows round-trip in **1,444,545 bytes**, below the transport budget.
The warmed reference lookup used **zero SQL commands, connections and fitting calculations** (0.47 ms). This measures
the cached catalog read, not a complete live session frame. Test results are under ignored `artifacts/market-improvements/`
and `artifacts/feature-tests/results/`. Typed-rule and automated-session coverage includes all priced types, native ticker
prerequisites, price independence, UTC boundaries, local-day replacement, restart persistence and unchanged ledgers.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Inspect native inventory estimates and ticker/graph/table data after a fresh client start.

## Mining skill point rewards (November 11, 2026)

Mining now credits the collecting pilot's unallocated SP pool silently, using the bounty progression rate:
`floor(reference unit value in ISK × delivered units × mining SP multiplier / 400)`.
The quote is the existing bundled market snapshot's buy/sell midpoint (one side if only one exists), as used for inventory
estimates. Personal orders, development testing prices and bounty multipliers do not alter it. Unpriced resources earn zero.
The current implemented ice/gas sites all have positive reference quotes. Fractional SP is discarded per collection,
matching bounty behavior. Bounties and mining share the typed Gameplay value-to-SP rule.

The shared paid-collection path covers ordinary lasers, strip miners, modulated and admitted deep-core tools, ice harvesters
and ice lasers, and gas scoops/harvesters. Existing unsupported tools and hazardous resources remain unsupported.
Resource yield multipliers apply before collection limits. Only the actual delivered base and critical units earn SP;
residue is excluded. Cargo capacity and deposit exhaustion can limit the reward even with high yield multipliers.
Ore/gas partial cycles earn on their delivered units. Interrupted ice cycles yield nothing and earn nothing.
An ice unit is one 1,000 m³ block; its full unit price is used, so one block can award hundreds of points. Increasing ice
block yield increases rewarded value without changing the cycle duration.

The credit shares the inventory/deposit transaction. Failed or duplicate collections cannot award extra points;
a rejected pool credit rolls back cargo, depletion and cycle consumption. The pool revision remains unchanged, preserving
silent bounty behavior: no SP popup, skill/brain update or training-queue refresh is emitted solely for a harvest.
Native free-point and skill-queue reads return the updated pool, including through resident observation and repeated cycles.

Settings → Progression exposes **Mining skill points**, including reset/example/range, changed values, and original/active/
pending comparisons. `progression.miningSkillPointMultiplier` defaults to 1, accepts 0–100, and is staged for restart.
Zero disables the reward. Existing saved configuration documents without the property load at 1×.

Gameplay references: [EVE University mining](https://wiki.eveuniversity.org/Mining) and
[mining yield](https://wiki.eveuniversity.org/Mining_Yield), checked November 11, 2026, establish ore/ice/gas families and
whole-block ice collection. Exact tools and yields use build 3662168 catalog data. The SP reward is Eden policy.
The local evejs `server/src/services/mining/miningCargoCommits.js` reference was consulted for its delivered-versus-wasted
settlement distinction; its checkout exposes no Git revision (SHA-256
`435179627c1ab3cbd91b98f8faee879d0cff3197abd4fdcff6b1c01ffeffb61b`). No source was copied. No new wire or Destiny behavior
is introduced; existing Eden bounty credit and native SP adapters are reused from baseline `7c1576fa`.

**Automated validation:** Development began with the exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Mining.MiningSkillPointRewardTests.HarvestCreditsTheScaledDeliveredValueAndPersists`:
16 cases passed (14.88 s build, 26.30 s test invocation). The subsequent reward/session selection passed 43 cases
(5.12 s build, 37.58 s test invocation), covering yield/SP combinations, whole ice blocks, critical/residue, partial cycles,
capacity/deposit clipping, duplicate collection, rollback, reopen and silent native reads with and without resident state.
After integrating main `36f4e2e6`, tool/solution restore passed and the final solution build passed with zero warnings/errors
(4.40 s). The final focused run passed all **282 cases** with no skips (95.06 s including test-host startup/teardown).
Both Python policy suites passed: 8 catalog cases (0.837 s) and 9 formatting-policy cases (0.020 s).
`tools/Format.ps1 -Check` passed across 1,647 files, including the 140-column policy; combined policy/format checks took
38.35 s. `git diff --check` and the new documentation links/anchor checks passed.
The final filter is reproduced below; it includes bounty/free-point dependencies, saved configuration, authenticated web
save/export/compare, and simulated miner/coarse settlement. The full .NET suite was not run.

```powershell
$classes = @(
    'Mining.MiningSkillPointRewardTests',
    'Mining.MiningTests',
    'Mining.MiningRulesTests',
    'Mining.MiningTierTests',
    'Mining.MiningCrystalTests',
    'Mining.IceMiningTests',
    'Mining.GasMiningTests',
    'Combat.NpcSkillPointRewardTests',
    'Persistence.WorldTuningTests',
    'Persistence.WorldConfigurationTests',
    'Persistence.FreeSkillPointTests',
    'PilotSessions.FreeSkillPointServiceTests',
    'Administration.WorldSettingsPageTests',
    'Administration.AdministrationTests',
    'Capsuleers.CapsuleerMinerTests',
    'Capsuleers.CapsuleerCoarseTests'
)
$filter = ($classes | ForEach-Object { "FullyQualifiedName~Eden.Protocol.Tests.$_" }) -join '|'
dotnet test tests/Eden.Protocol.Tests/Eden.Protocol.Tests.csproj --no-build `
    --artifacts-path artifacts/feature-tests --filter $filter
```

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** After saving and restarting, inspect the mining-SP control and refreshed skill-window pool
following an ore, ice or gas harvest. Native rendering remains unverified.

## Regional best-ask performance (November 12, 2026)

The resident market now selects the best ask per type in a single pass. It compares price first and order ID second,
then merges personal and NPC asks into the existing market reply. Stock refresh and recovery use direct lookups by
station ID for testing-market preparation and order ID for regional stock. Resident commit validation uses the same
station, type, side and kind key as the saved NPC order uniqueness constraint. Summary rebuilds acquire the requesting
pilot's simulation participants.

Resident market commits invalidate station, system and region summaries using the old and new order locations. A change
to a buy order or a sell order in another region keeps an otherwise valid regional summary warm. Committed sell changes
are visible on the next call, and summaries still expire at their wall-clock and active-play deadlines.

Regional market behavior is described in [EVE University trading](https://wiki.eveuniversity.org/Trading).

The matched automated workload used 1,500 NPC asks across three stations and 500 types, plus a cheaper personal listing.
With resident state loaded, the first regional summary took 585.52 ms and allocated 339.19 MB on `b0940ae7`. The
optimized build took 45.88 ms and allocated 4.93 MB. Both samples used one SQL command and one connection and performed
zero fitting calculations. The next read reused the summary with zero SQL commands, connections and fitting calculations.
The test also checks price and order-ID priority and encodes the `marketProxy.GetRegionBest` reply. Timing covers the
summary lookup and rebuild after world hydration.

**Automated validation**

Tool and solution restore succeeded using cached packages. NuGet audit was disabled for the local invocation after the
advisory feed was unreachable. The solution built with zero warnings and errors in 29.44 seconds. The exact development
filter was `FullyQualifiedName=Eden.Protocol.Tests.Market.MarketSummaryPerformanceTests.RegionalSummarySelectsBestAsksAcrossAPopulatedRegion`.
The isolated comparison used the in-process xUnit runner after VSTest could not connect to its test host. The optimized
case passed in 3.74 seconds. The focused market, resident economy and capsuleer hauler run passed 186 of 188 cases
in 85.65 seconds. `RegionalMarketTests.FailedPaymentRollsBackStockGoodsAndHistoryAndRetrySettlesOnce` and
`NpcRestingOrderTests.MaintenanceUsesPricePriorityAndRejectsDuplicateConsumptionAfterRollback` also failed on `b0940ae7`.
Both inject SQLite triggers that fail during resident checkpoint projection. The regional test then fails to delete
the fixture's open owner file. The focused run covers stock recovery deadlines, committed changes, rollback, unrelated
trades and native reply encoding.

The Python catalog and formatting policy suites passed all 8 and 9 cases, respectively, in 1.07 seconds combined.
CSharpier checked 1,953 files in 3.65 seconds. Line width, the protocol index link and `git diff --check` passed.
The sandbox denied the named-pipe connection used by the .NET style phase of `tools/Format.ps1 -Check`.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

After restarting with the updated build, compare the first and second market opens in the affected region on the same save.

## AutoMining player fleets and system routes

AutoMining **1.3.0**, November 14, 2026, adds per-character ordered system routes and explicit Solo / Lead / Follow
fleet modes. `edenAutoMining.SaveRoute(text, mode)` validates up to 32 comma-separated catalog system names or IDs
and connected reciprocal gate paths before saving a single character setting. It rejects edits during an active run.
All status replies add `routeSystems` (Unicode names) and `fleetMode` (integer). Existing settings calls remain compatible.
The bundled panel exposes route editing, stays open across system changes, and refreshes the local station picker on Reload.

Routes visit each selected system's catalog asteroid belts in order, moving on once no compatible target remains
within the ship's configured reach. Approach extends that reach using the existing harvesting controller.
Each listed system must contain belts. Routes are ore-only, single-pass, and use shortest stargate paths through all
security levels; native safer routing, avoidance preferences, wormholes, scanned gas sites and automatic looping are
not part of this route planner. Ice and gas remain supported on the current grid, including following a fleet boss's
starting position. Belts, ships, range checks, skills, targeting, capacitor, yield and inventory rules remain authoritative.

Only the current player fleet boss can publish a leading run. Other players must explicitly select Follow and Start.
The leader publishes the mining destination, rather than its transient gate/station position. Followers keep their own
harvesting and unload settings, finish their current journey/haul, and catch up to the latest destination. The boss
does not wait for every member. A stopped boss, changed boss, lost membership or expired 30-second leader heartbeat
ends following. Ordinary monitoring checks fleet identities without rebuilding a full roster per follower per tick.
No NPC ships, recruitment, shared holds, loot ownership changes or payout allocation are introduced.

Travel uses the existing point warp, follow, gate validation, departure publication, session change and destination
ballpark binding paths. Expected automatic gate transitions preserve the run without advancing the manual-navigation
revision. Unexpected system/ship changes, manual commands and failed/timed-out travel cancel it. Cancellation preserves
manual mining and locks; an already committed warp or jump can finish, with no subsequent automatic navigation.
Route runs are connection-local and never restart automatically after reconnecting.

The selected unload station can be in a previous system during route/fleet runs. The ship travels back through normal
gates, docks and atomically unloads its selected resource family into its personal hangar. Solo/leading ships return to
their saved mining position; followers rejoin the boss's latest mining destination. Depleted return sites advance an
active route rather than ending the hauling loop prematurely. Ordinary solo current-grid hauling retains its local-station
restriction. Settings and inventory survive checkpoint reopen; active routes and fleet destinations are intentionally transient.

Gameplay references: [EVE University mining](https://wiki.eveuniversity.org/Mining),
[public fleet control boundaries](https://wiki.eveuniversity.org/Public_fleets), and
[ordered route planning](https://wiki.eveuniversity.org/Star_Map#Autopilot_tab).
The local EveJS snapshot identifies itself as **261108.1** and has no Git metadata; its mining runtime and NPC command
service were checked as references, with no source copied. `miningRuntime.js` SHA-256:
`0A4A64EE74D915099DC268ACD4FF0CF6EEB5DE4E11011797AC04FD0372AA93B5`.
The unchanged Destiny motion/reference boundary was checked against
[Carbon Ballpark.cpp at 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp).
The new service is Eden-specific; it reuses the pinned build-3662168 panel controls and existing wire/session adapters.

### Automated validation

Tool/solution restore and solution build passed, with zero warnings/errors (final build 0.91 seconds). The final
focused run passed **140/140** cases with no skips in **76.57 seconds**, including inert signed mod-package compilation
against `E:/EdenDev/3662168`. The initial exact filter was
`FullyQualifiedName=Eden.Protocol.Tests.Mining.AutoMiningRouteRulesTests.ShortestPathIsStableAndRejectsDisconnectedSystems`.
New deterministic tests exercise route settings/reopen and malformed-input unchanged state, paired-gate solo/fleet
travel, shared-deposit conservation, route completion, opt-in, boss stop, membership changes, stale leader state,
manual navigation, and cross-system unloading/return through real session frames. Development failures in new fixture
assertions/catalog setup were corrected. The first broader run passed 139/140 cases and exposed a repeated-Start
regression for manually stopped modules; the controller now resets manual exclusions without restarting an active route.

The final filter ORs these fully qualified name substrings: `Eden.Protocol.Tests.Mining.MiningTests`,
`AutoMiningRouteRulesTests`, `CooperativeFleetTests`, `FleetRulesTests`, `FlightSessionTests`, `GateTravelRulesTests`,
`TypedFlightTests`, `AutoMiningPackageTests`, `ServerServicesTests`, and `GameplayDependenciesTests`.
The full .NET suite was not run. Python catalog/formatting policies passed **8 + 9** cases in **1.18 seconds**;
the client loader/panel tests passed **5** cases in **0.014 seconds**. Formatting and whitespace checks passed.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Export and activate 1.3.0, then check panel layout and status updates while crossing a gate.
- With two player clients, verify fleet catch-up and independent unloading on a short route.

## AutoMining searchable plans and rat avoidance

AutoMining **1.4.0**, November 14, 2026, replaces comma-separated route entry with a system search and ordered
selection list, and replaces the local-only station picker with a global station search. Search accepts 2-100
characters and returns at most 30 name matches, preferring prefixes. System results contain only catalog systems
with asteroid belts. Selected station and system names survive reloads and gate transitions.

`edenAutoMining.SavePlan` validates and saves the filter, options, hauling and route in one resident transaction.
Invalid systems, unreachable destinations and invalid stations leave all previous settings intact. Status adds
`routeStops` (ID/Unicode name pairs) and `unloadStationName`. Start saves the displayed form before starting;
there is no separate route-save button. Running plans must be stopped before editing. Existing RPCs remain available.
The screenshot's generic error came from reading only `UserError.dict.info`; normal server failures populate
`notify`. The panel now renders both forms without truncation, and fleet-boss/follower rejections explain which mode
to choose. The original rejected Start's precise server reason was not captured in remote logs.

Selected systems are visited in order and every belt is considered once per system visit. Matching ore is approached
automatically for routes/followers, even if the current-grid approach option is off. Module compatibility, selected ore
types and grades, surveying requirements, skills, inventory and capacitor remain authoritative. Global station selection
also enables gate-based unloading and return for solo current-grid runs.

Before resource selection or route advancement, the controller checks the existing visible NPC scene. Live pirates
and NPCs targeting the ship within the existing 250 km visibility bound are threats; benign navy, convoy and mining
contacts are not. It stops automatic cycles, remembers the unsafe grid for this run, and continues to the next route
stop outside that grid. A pending safe destination is retained when rats are encountered in transit. Fleeing commands
are not repeatedly restarted during approach/warp. With no further stop, while hauling, or while following another
pilot, the ship retreats to the nearest local station, docks and stops. Stationless systems use the nearest stargate.
Manual harvesting is preserved and produces an actionable request to stop it and escape. There is no remote belt
omniscience, combat capability, player-threat avoidance or immunity to normal warp disruption and docking rules.

Gameplay reference: [EVE University mining](https://wiki.eveuniversity.org/Mining), including belt rats and escape
preparation. Existing NPC visibility, gate, docking and Destiny movement implementations are reused. The reference
boundary remains [Carbon Ballpark.cpp at 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp).
The previously inspected EveJS mining reference above has no AutoMining implementation; no engine source was copied.

### Automated validation

Tool and solution restore, solution build (zero warnings/errors, 8.71 seconds), both Python policy suites
(8 catalog cases in 0.925 seconds; 9 formatting cases in 0.023 seconds), and formatting/140-character verification
passed. The panel/loader suite passed 5 cases in 0.016 seconds. The catalog policy initially rejected a direct
feature query; the query now lives in the shared catalog reader and the corrected suite passes.

The final focused run passed **145/145**, with no skips, in **59.55 seconds**, including inert pinned-client
compilation and mod activation. Its filter ORs `Eden.Protocol.Tests.Mining.MiningTests`, `AutoMiningRouteRulesTests`,
`CooperativeFleetTests`, `FleetRulesTests`, `FlightSessionTests`, `GateTravelRulesTests`, `TypedFlightTests`,
`AutoMiningPackageTests`, `ServerServicesTests`, and `GameplayDependenciesTests` as fully qualified name substrings.
The full .NET suite was not run. Exact development filters used the `Eden.Protocol.Tests.Mining.MiningTests` methods
`AutoMiningAvoidsRatsAndEitherMinesNextBeltOrDocks`, `AutoMiningSearchAndPlanSaveAreAtomicAndSurviveReopen`,
`AutoMiningThreatDetectionIgnoresBenignDeadAndDistantNpcs`, and
`AutoMiningRouteHaulsAcrossSystemsAndReturnsThroughSessionFrames`.

Deterministic scenarios cover rats appearing during a paid cycle, unchanged unsafe-belt ore, escape to another belt,
forced approach with the approach option off, exhaustion and station refuge, benign/dead/distant contact rejection,
search wire types, failed-plan unchanged state, checkpoint reopen, and cross-system unloading/return without a route.
Panel tests cover searches, adding/removing systems, saving before Start, full `notify`/`info` messages, and reloads.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Relaunch through Eden Launcher, search for a mining system and unload station, then verify the native panel layout.
- Check visible rat escape and fleet following with player clients; native presentation and gameplay feel remain unverified.

## Development market supply for bots

The resident development market seeds individual types for bot shopping, resupply and purchases. It shares the
catalog eligibility, pricing, stock refresh and order identity rules with ordinary development-market seeding.
Opening the player market still prepares the local catalog. Finite NPC bids and regional and Standard market policies
keep their existing behavior.

On the dedicated 8 GB host, one checkpoint interval added 2,337,236 development orders at 121 stations. Market
tables and indexes gained 263 MiB. Projecting that checkpoint took 38.51 seconds and allocated about 2.08 GiB.
Hauler progress was 32.6 MiB, with the largest saved record at 2,451 bytes after the earlier navigation migration.

Schema 191 deletes untouched development asks that can be reconstructed from catalog defaults. It preserves executed
order IDs and history, depleted orders, finite bids and regional stock records. Startup compacts the database before
copying it into RAM. Stations previously marked complete can rebuild the full catalog when a player opens the market.

### Automated validation

The focused regression quotes one catalog type and buys another as a saved bot, verifies that the third type never
seeds, replenishes the bought order, and reopens schema 190 through migration. The bought order and its ledger entry
retain their ID after migration.

The matched Release probe requested four item types at each of four previously unprepared stations in a copied
23,323-bot world. It seeded 77,264 orders and allocated 361.3 MiB before the change. It seeded 20 orders, including
configured bids, and allocated 2.2 MiB after the change. Checkpoint projection allocation fell from 69.3 MiB to 0.3 MiB.
The updated 121-station probe seeded 605 orders, allocated 45.8 MiB during shopping, and retained 1.9 MiB after
collection. Its checkpoint projection allocated 0.9 MiB.

The solution built with zero warnings. The affected run passed 205 of 206 cases in 146 seconds. The only failure,
`RegionalMarketTests.FailedPaymentRollsBackStockGoodsAndHistoryAndRetrySettlesOnce`, reproduced on unchanged
`3343af3c` with the same Windows fixture cleanup error on the world owner file. The filter was:

```text
FullyQualifiedName~TestingMarketTests|FullyQualifiedName~Market.MarketTests|FullyQualifiedName~MarketReadCompatibilityTests|FullyQualifiedName~MarketSummaryPerformanceTests|FullyQualifiedName~PersonalMarketTests|FullyQualifiedName~StandardMarketTests|FullyQualifiedName~RegionalMarketTests|FullyQualifiedName~NpcSupplyTests|FullyQualifiedName~CapsuleerSupplyTests|FullyQualifiedName~CapsuleerAmmunitionSupplyTests|FullyQualifiedName~ResidentBotEconomyTests|FullyQualifiedName~CapsuleerTrafficNavigationTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests
```

A final focused run passed 55 cases in 39 seconds. Both Python policy suites and formatting passed.

```text
FullyQualifiedName~TestingMarketTests|FullyQualifiedName~MarketReadCompatibilityTests|FullyQualifiedName~CapsuleerAmmunitionSupplyTests|FullyQualifiedName~ResidentBotEconomyTests|FullyQualifiedName~CapsuleerTrafficNavigationTests|FullyQualifiedName~WorldInitializationTests
```

### Live acceptance

Not performed. Agent client testing is disabled.

### Optional maintainer checks

Check checkpoint size and process memory after several minutes of normal bot activity at the current traffic multiplier.
