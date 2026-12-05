# Contracts

[Documentation](../README.md) / [Protocol index](../protocol.md)

Personal and corporate item exchanges, courier contracts, auctions, bulk offers and direct-trade handoffs.

These records preserve milestone evidence and historical observations. Dates, schema versions, test results and live acceptance apply to the recorded change; they do not establish acceptance of later changes.

## Contents

- [Blueprint searches](#blueprint-searches)
- [NPC station contract hull location](#npc-station-contract-hull-location)
- [Capsule selection during creation](#capsule-selection-during-creation)
- [Courier package subcontracting](#courier-package-subcontracting)
- [Courier package Show Info volume](#courier-package-show-info-volume--november-9-2026)
- [Contract search endpoint access](#contract-search-endpoint-access)
- [Contract search endpoint metadata](#contract-search-endpoint-metadata)
- [Contract submission optional identifiers](#contract-submission-optional-identifiers)
- [Contract submission confirmation default](#contract-submission-confirmation-default)
- [Contract confirmation station lookup](#contract-confirmation-station-lookup)
- [Contract wizard global inventory binding](#contract-wizard-global-inventory-binding)
- [Personal contract asset preparation](#personal-contract-asset-preparation)
- [Personal item-exchange contracts](#personal-item-exchange-contracts)
- [Personal courier contracts](#personal-courier-contracts)
- [Personal auction contracts](#personal-auction-contracts)
- [Game master contract expiration](#game-master-contract-expiration)
- [Bulk fitted-ship contract creation](#bulk-fitted-ship-contract-creation)
- [Bulk personal contract cancellation](#bulk-personal-contract-cancellation)
- [Corporation contracts and private assignments](#corporation-contracts-and-private-assignments)
- [Upwell contract locations and structure departures](#upwell-contract-locations-and-structure-departures)

## Blueprint searches

The build 3662168 contract browser lists separate filters for blueprint originals and copies.
`ContractSearchPanel.GetContractCategoryOptions` assigns `SEARCHHINT_BPO` at offset 264
and `SEARCHHINT_BPC` at offset 307. `contractscommon.pyj` defines those values as 1 and 2.
Eden uses the saved offered item's licensed run count to distinguish copies from originals.
The originals filter selects only originals. The copies filter now selects eligible copies.
The filters apply to items offered in exchanges and auctions.

REA extraction records `ev_31342fcbd1193bf4ac153c4c408e3058712e517bb9560eed31d2a537ad98bf34`
and `ev_6af977ec96648eadfe94e3a0d894bf11ed70df290a3a208a9872a00acf7ad7f9` identify
`contractsearch.pyj` and `contractscommon.pyj` in the original archive, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. Static comparison base
`965f9313`. EVE.js 261130.2 `contractProxyService.js` supplies exchange contract context.
[EVE University contracts](https://wiki.eveuniversity.org/Contract)

`NativeBlueprintSearchSeparatesOriginalsFromCopiesOfTheSameType` creates both listings and checks
the category-wide search and both native hint values in the resident world.

## NPC station contract hull location

The personal contract picker and creation action use the assembled hull's current docked location. A hull docked at an
Upwell structure still stores its last NPC station ID. The NPC station's asset rows and escrow validation now exclude that
hull. An assembled spare hull actually docked at the selected NPC station remains available.

Build 3662168 uses `contractProxy.GetItemsInDockableLocation` for this selection, as recorded in the
[route inventory](../client-routes/routes.csv). The original `code.ccp` SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. EVE.js 261108.1 reads items at the exact
selected `locationID` in `contractProxyService.js` (`add4a4c3e5e2`). [EVE University contracts](https://wiki.eveuniversity.org/Contracts)

`ContractServiceTests.NpcStationContractsExcludeHullsDockedAtUpwellStructures` checks the resident asset picker, rejects
native creation and reads the checkpoint to verify the hull, wallet and contract state.

## Capsule selection during creation

Build **3662168** `CreateContractWnd.FinishStep1` rejects an offered root in `const.groupCapsule` (**29**) with
`ConIllegalType`. The check covers both the regular path and the fitted-ship batch path. Eden previously enforced it
only for the fitted-ship batch. `contractProxy.CreateContract` now validates each offered root before splitting its stack
or reserving that item's escrow. A later rejected selection rolls back earlier splits and reservations in the same resident action.

REA extraction `ev_bd5916e305ccc3057bdfed2043aad806aea3dd122f6acd0cfbc7366137f656bb` identified
`eve/client/script/ui/shared/neocom/contracts/createContractWnd.pyj` in the pinned archive (SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`). The extracted member matches the staged client's copy.
Inert Python 2.7 disassembly of `FinishStep1`, line 1646, anchors the group list at offsets 0–9 and the two checks at
323–344 and 669–690. The catalog maps both Capsule (**670**) and Capsule - Genolution 'Auroral' 197-variant (**33328**)
to group 29. Local EveJS 261108.1 `contractRuntimeState.js` (`CB0A86AB657EDCAE` SHA-256 prefix) provided
a comparison of creation-time asset and escrow validation through `validateCreationItems`.
See [EVE University's Contracts guide](https://wiki.eveuniversity.org/Contracts) for the contract item-selection flow.

**Automated validation.** The `tools/Test-Feature.ps1` exact method filter
`FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.ContractServiceTests.NativeCreationRejectsCapsuleRootsAndRollsBackEarlierOffers`
first reproduced three successful capsule submissions through the native creation RPC. All three cases passed after the
fix in the combined 11-case run (13.34 seconds to build and 16.68 seconds to test). The cases cover packaged and assembled
capsule roots in item exchanges, auctions and couriers. They check that rejecting a mixed offer leaves the balance,
inventory, available contracts, contract revision and client notifications unchanged.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Courier package subcontracting

An intact Plastic Wrap can be forwarded inside a new courier contract, handed off through item exchange, or transferred
in a docked direct trade. These transfers preserve its item ID, volume and original contract. The original acceptor
remains responsible for the delivery and collateral. The accepting pilot or a member of the accepting corporation
can complete it with the unopened package in their custody at the destination. A forwarded package can be delivered to the issuer's remote
hangar, where the original acceptor can finish the first contract without making a second trip.

Each accepted courier contract holds one physical package. A forwarding contract escrows the earlier package as an
ordinary reserved item. It returns the same package on cancellation and releases it intact at the new destination on
successful delivery. The outer package's saved volume includes the inner package's real volume. The outer manifest can
identify the inner wrapper without reading the inner manifest, and cargo scans reveal only the outer package's first
layer. Breaking a package fails its in-progress contract and releases its contents to the current holder. When a lost
outer package makes an inner package unrecoverable, the lost goods are removed and each contract keeps its own
settlement and collateral. The custody links use the existing unique package ID and escrow item ID.

Build **3662168** `CreateContractWnd.BuildPage2_AddCourierOptions` reads `GetCourierContractFromItemID` and `GetContract`
to fill the destination when the only selected item is a Plastic Wrap. `FinishStep1` obtains the container preview and
calculates volume through `inventorycommon.util.GetItemVolume`. `ContractsSvc.CompleteContract` sends the ID and native
finished status to the same proxy for independent completion. The pinned archive SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. Pinned client restriction lists **36**, **142** and
**337** permit Plastic Wrap type **3468** for contract and trade selection. EVE.js **261108.1**
`contractRuntimeState.js` (`CB0A86AB657EDCAE`) checks the selected inventory item and includes its saved volume in the
courier validation. [CCP's forwarding patch notes](https://www.eveonline.com/news/view/patch-notes-for-incursion-1.2-1) ·
[EVE University item-exchange handoff](https://wiki.eveuniversity.org/Moving_your_items#Accepting_&_Completing_a_Corporation_Courier_Contract) ·
[EVE University cargo scanning](https://wiki.eveuniversity.org/Cargo_scanning)

**Automated validation.** Seven cases passed in 23.55 seconds after a 27.01-second build. The exact method filter selected
`NativeCourierForwardingReturnsTheOriginalSealedPackageAndSettlesBothContracts`,
`NativeItemExchangesHandOffAnIntactWrapAndReturnItAtTheDestination`, `NativeTradeTransfersSealedCourierPackageAndHolderCanBreakIt`,
`LostForwardingWrapRemovesBothManifestsWithoutSettlingTheOriginalContract` and `NativeCargoScanShowsOnlyImmediateCourierEscrowAssets`.
These cases exercise cancellation, custody and payout authorization, one-layer scans, lost escrow, checkpoint reopening
and negative native volume encoding in direct trade.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Use the native wizard to forward a sole Plastic Wrap and verify the filled destination.
Complete the forwarding contract and then settle the original from the contracts window.

## Courier package Show Info volume — November 9, 2026

Comparison with local **evejs 261108.1** exposed another missing Show Info request. In pinned build **3662168**,
`Info.GetDataForAttribute` handles a Plastic Wrap's volume through `inventorycommon.util.GetVolumeForPlasticItem`.
That helper calls `invCache.GetInventoryFromId(packageID).GetCapacity().used`. Eden could bind an owned courier
package but handled only `GetSelfInvItem` and `BreakPlasticWrap`, so the volume read returned Unsupported.

The existing bound package handler now accepts zero-argument `GetCapacity` and returns a named `utillib.KeyVal`
with floating `used` and `capacity`, both equal to the sealed package's persisted volume. The manifest lives in
contract escrow and is not opened or revealed. Reads preserve ownership validation, selection/binding lifetime,
contract status and notifications, reject extra arguments/options, and refuse unavailable or broken packages.
The existing package volume override remains authoritative after server reopen; no schema or gameplay changes
are required. The enclosing package's quantity encoding is unchanged.

Reference source: `server/src/services/inventory/invBrokerService.js`, SHA-256
**8CEC4112DE1B312B547E39B789391B0D8E18DFCA95AA61170F82AEFADC1E9651**, particularly `Handle_GetCapacity`'s sealed-wrap
volume handling. Eden does not copy evejs's generic container-capacity default. Preserved pinned client archive
`E:/EdenDev/3662168/.eden-original-code.ccp` SHA-256:
**37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**; inspected modules are byte-identical in the
staged archive. This reuses the unchanged KeyVal/numeric
encoding checked against [Carbon Blue Marshal.cpp revision fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp).
[EVE University's Show Info guide](https://wiki.eveuniversity.org/Show_Info_and_Compare) describes inventory entry
points and the Attributes tab; the pinned helper supplies the build-specific package behavior.

**Automated validation:** The exact regression
`FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.CourierServiceTests.PackageShowInfoReadsItsSavedVolumeWithoutOpeningTheManifest`
first reproduced Unsupported for both hangar and cargo packages (build **6.56s**, tests **6.57s**).
After the correction, both cases and the agent-header regression passed **3/3** (build **5.82s**, tests **8.35s**).
Coverage includes native binding/serialization, repeated reads, forged owner/options, malformed arguments,
unchanged contracts/notifications, hidden manifests, service reopen and refusal after breaking the package.
Final combined validation is recorded with the [agent-header correction](agents.md#corporation-to-agent-show-info-header--november-9-2026).

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Inspect an intact courier package's Attributes tab in a hangar and ship cargo;
confirm its volume displays without a packet error. Native layout remains unverified.

## Contract search endpoint access

The next user screenshot shows **Invalid Packet Destination: Unsupported local call structureSettings.CharacterHasService** while opening/rendering Contract Search. Inert inspection of pinned build **3662168** `ContractSearchPanel.RenderPage` confirms its default **Exclude unreachable** filter calls `ContractsSvc.IsStationInaccessible` for both `startStationID` and `endStationID`. That helper returns False for **None**, NPC stations and the pilot's current structure. Other values trigger `structureSettings.CharacterHasService(locationID, structures.SERVICE_DOCKING)`; zero is an ordinary non-None integer and takes this structure path. Returning False for that bogus zero request alone would avoid the packet exception while still filtering out the entire non-courier offer.

The shared `ContractRow` adapter now returns **None** for the unused `endStationID` of exchanges and auctions, preserving a real positive courier delivery station. Endpoint solar-system, constellation and region values retain the pickup geography needed by the preceding name-resolution correction. Saved unused destination columns remain zero; no migration or offer recreation is needed. Search, details, lists and native contract notifications share this correction through the same named adapter.

`StationDirectoryHandler` now owns the selected-pilot `structureSettings.CharacterHasService` read. It validates two positional integer arguments and rejects extra keywords, negative locations and nonpositive services. Native **SERVICE_DOCKING = 1**, from `structures/services.pyj`, is a structure-service identifier rather than an NPC station-service number. Known catalog NPC stations return True for docking; legacy zero endpoints, unknown IDs, player structures and other unavailable services return False. This does not add player structures, ACL management or structure services. Account-level requests remain gated before pilot selection. Every handled success uses a native boolean scalar.

References: staged `E:/EdenDev/3662168/tq/code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**; inert inspection of `contractsearch.pyj` `RenderPage`, `contracts.pyj` `IsStationInaccessible`, `structureSettings.pyj` `CharacterHasService` and `structures/services.pyj`. Rechecked the saved [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), especially `Py_None`/`TY_NONE`; existing None and boolean adapters suffice. No codec changes, client launch, gameplay Python execution or normal-save writes occurred.

**Automated validation.** Final filter `FullyQualifiedName~StructureServiceTests|FullyQualifiedName~ContractServiceTests|FullyQualifiedName~ContractSearchSessionTests|FullyQualifiedName~StationDirectoryTests|FullyQualifiedName~CourierServiceTests|FullyQualifiedName~AuctionServiceTests|FullyQualifiedName~ContractSearchTests` passed **41 tests** (zero failed/skipped) in **12 seconds**. Tool/solution restores, solution build (zero warnings/errors), both Python policy suites (**3 catalog**, **9 formatting**), formatting and diff checks passed. Final validation took **27 seconds** combined. Initial filter `FullyQualifiedName~StructureServiceTests|FullyQualifiedName~ContractServiceTests|FullyQualifiedName~ContractSearchSessionTests|FullyQualifiedName~StationDirectoryTests` passed **30 tests** in **9 seconds**. Coverage checks non-courier None endpoints after native proxy search, both exchange and auction rows, public creation/details, real courier destinations, selected-pilot gating, docking from station/space, remote catalog stations, zero/unknown/large structure IDs, unavailable services, malformed requests, unchanged pilot/notification state, and full simulated local-service packets with boolean replies and no ErrorResponse. No full .NET suite was run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Rebuild/restart the server, reopen Contract Search and search Current Region with Exclude unreachable enabled. Check the existing public offer and a courier destination. Native search rendering and click-to-results acceptance remain unverified.

## Contract search endpoint metadata

The maintainer reported successfully creating a public item-exchange offer but seeing no result in Contract Search. The original screenshot shows **Search not started**; the maintainer confirmed that this status remains after clicking Search and reported no corresponding `contractProxy.SearchContracts` console message. A read-only inspection of the normal save found the public, outstanding, unexpired offer at Amsen in Lonetrek with its expected price and goods. No normal-save writes were made. These observations establish that creation persisted; they do not by themselves establish where the native click path stops.

Inert inspection of pinned build **3662168** `ContractSearchPanel.SearchContracts` identifies a definite reply mismatch. After receiving the result bundles it unconditionally reads both `cfg.evelocations.Get(c.startSolarSystemID).name` and `cfg.evelocations.Get(c.endSolarSystemID).name`, including for item exchanges and auctions. Only after constructing those rows does it assign `self.numFound` and call `RenderPage`. `cfg.Recordset.Get` raises `KeyError('RecordNotFound', key)` for an unresolved key. Eden returned zero for the latter system on contracts without courier delivery, which cannot resolve as a catalog solar system. A newly created/searchable offer can therefore fail while constructing its native row instead of displaying it.

The shared contract row adapter now projects the pickup/settlement system, constellation and region into the endpoint geography for item exchanges and auctions. This milestone initially kept `endStationID` at zero; the [subsequent endpoint-access correction](#contract-search-endpoint-access) changes that wire field to None. The saved contract's unused destination columns remain zero. Courier rows still carry their actual delivery destination. Search eligibility, current-region filtering, ordering, prices, escrow, ownership and save schema are unchanged; existing contracts use the corrected reply immediately after the updated host is loaded, without migration or recreation.

The proxy routing investigation found that both native creation (`ContractsSvc.GetContractProxySvc`) and native search use `sm.ProxySvc('contractProxy')`, which connects to the advertised proxy node. A new simulated-session test round-trips that explicit node/service address through the normal call parser, confirms the handler report and inspects the encoded search reply. It proves the server path accepts such a request; it does not prove the maintainer's current click sends one or explain the reported absent console line. If that observation persists after updating, native diagnostics are still needed before claiming full click-to-results acceptance.

Source: `E:\EdenDev\3662168\tq\code.ccp`, SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**; inert code objects/disassembly and decompiled text for `contractsearch.pyj`, `cfg.pyj`, `contracts.pyj` and `serviceManager.pyj`. Game Python was not imported or executed. Existing Blue carriers and the previously recorded Carbon references remain unchanged.

**Automated validation.** Final filter `FullyQualifiedName~Contract|FullyQualifiedName~Courier|FullyQualifiedName~Auction|FullyQualifiedName~StationDirectoryTests|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~DockedServicesTests|FullyQualifiedName~BookmarkServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, run with `dotnet test --no-build` and `-- xUnit.MaxParallelThreads=4`, passed **218 tests** in approximately **21 seconds**. Tool/solution restore, build (zero warnings/errors), both Python suites (3 catalog and 9 formatting tests), formatting across 555 files and diff checks passed in **36.77 seconds** combined. No full .NET suite was requested or run. The default 26-keyword Current Region regression creates and searches public item exchanges and auctions, verifies the offer and every endpoint geography, resolves both system IDs against the test catalog, and rejects an unrelated region. It reproduced the zero-system mismatch for both contract types before the adapter fix; initial fixture setup was corrected to meet the public auction's existing 1-million-ISK minimum. Development filter `FullyQualifiedName~ContractServiceTests|FullyQualifiedName~AuctionServiceTests|FullyQualifiedName~CourierServiceTests` passed **31 tests** in approximately **nine seconds** after the fix. Filter `FullyQualifiedName~ContractSearchSessionTests|FullyQualifiedName~NativeCurrentRegionSearchProvidesResolvableEndpointSystemsForContractsWithoutDelivery` then passed **three cases** in approximately **three seconds**.

**Live acceptance.** Not performed; agent client testing is disabled. No client input, server stop/start, client-file mutation or normal-save mutation occurred. Native rendering and the reported click path remain unverified.

**Optional maintainer checks.** Load the updated server, reopen Contract Search and click Search for Current Region; the existing Amsen offer should be eligible. If the status remains Search not started with no search call, capture the client exception rather than recreating the offer or changing its saved rows.

## Contract submission optional identifiers

The next maintainer screenshot again reaches a populated public item-exchange confirmation page and reports **Expected a contract number** after Finish. The remaining parser mismatch affects two independent native None values. Pinned build **3662168** `createContractWnd.ResetWizard` explicitly sets `data.endStation=None`; an item exchange or auction never selects a delivery destination. `FinishPage0` starts `ownerID=None` and saves it as `data.assigneeID` for public availability. `CreateContract` forwards both present attributes unchanged. Its `getattr(..., 0)` defaults apply only to missing attributes, so they do not convert these values to zero.

The draft adapter now normalizes None to the existing no-destination sentinel for item exchanges and auctions, and to the existing unassigned/public sentinel for assignees. It still rejects private availability without a positive assignee and courier creation without a numeric destination. Legacy integer-zero requests remain accepted. Required IDs, expiry/duration numbers, quantities, currency amounts, flags and all 17 required request fields retain their existing validation. No global number parser, gameplay rule, fee, escrow transaction, persistence schema or notification changes were made.

The remaining submission fields were checked against `ResetWizard`, `FinishPage0`, `GetDurationAndExpireTimes` and `CreateContract`: personal hangar division is explicitly set to integer 4; expiry uses the selected integer-minute option; non-courier duration defaults to zero; the three draft flags are Boolean expressions; item/request pairs are lists containing integer IDs and quantities; monetary inputs use the existing integer/double amount adapter; empty title/body values remain valid strings. The client wrapper's separate `confirm=None` remains supported by the preceding fix.

Source: inert code-object inspection of `E:\EdenDev\3662168\tq\code.ccp`, SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**. No game Python was imported or executed. Existing None and integer Blue encodings and the recorded Carbon references are unchanged.

**Automated validation.** Before changing the parser, the new four-case creation/settlement regression reproduced three failures when either or both optional IDs were None; the legacy case with both zero IDs passed. After the fix, development filter `FullyQualifiedName~ContractServiceTests|FullyQualifiedName~CourierServiceTests|FullyQualifiedName~AuctionServiceTests` passed **29 tests** in approximately **11 seconds**. Final filter `FullyQualifiedName~Contract|FullyQualifiedName~Courier|FullyQualifiedName~Auction|FullyQualifiedName~StationDirectoryTests|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~DockedServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, run with `dotnet test --no-build` and `-- xUnit.MaxParallelThreads=4`, passed **200 tests** in approximately **17 seconds**. Tool/solution restore, build (zero warnings/errors), both Python suites (3 catalog and 9 formatting tests), formatting across 547 files and diff checks passed in **33.66 seconds** combined. No full .NET suite was requested or run. Shared native request fixtures retain the client's None destination and public assignee instead of replacing them with synthetic zeros. This exercises item exchanges, auctions, public couriers and public/private bulk fitted-ship creation with the actual native defaults together. The new public-exchange cases include `confirm=None`, empty title/body, five offered units, reply fields, acceptance and exact remaining quantities. Invalid required numeric fields, private None assignees, courier None destinations and None item IDs/quantities reject without changing items, contracts, wallets or notifications.

**Main integration.** Main advanced to personal-bookmark fix `4c50598` during validation. After merging that revision into the isolated contract checkout, the final filter above plus `FullyQualifiedName~BookmarkServiceTests` passed **215 tests** in approximately **16 seconds**. Tool/solution restore, build (zero warnings/errors), both Python suites and formatting verification passed in **32.03 seconds** combined. This verification includes both committed fixes and excludes the shared checkout's unrelated in-progress injector changes.

**Live acceptance.** Not performed; agent client testing is disabled. The screenshot establishes the reported submission failure; post-fix native creation and settlement remain unverified. No game or server process was started, stopped or restarted.

**Optional maintainer checks.** With the updated server, finish the public item-exchange offer and verify the listing and five-unit transfer.

## Contract submission confirmation default

The next maintainer screenshot reaches the populated **Confirm (4/4)** page for a public personal item exchange at Amsen VI - AIR Laboratories, then reports **Invalid contract flag** on submission. Inert inspection of pinned build **3662168** `contracts.pyj` shows `ContractsSvc.CreateContract(self, contractInfo, confirm=None)`. The wrapper always sends `contractProxy.CreateContract(contractInfo, confirm=confirm)`, including its default Python None. Eden previously validated every present `confirm` value with the strict Boolean/zero/one flag parser, rejecting this normal native request before parsing the draft or changing assets.

The CreateContract dispatch boundary now treats `confirm=None` like an omitted optional confirmation. Explicit confirmation values retain strict Boolean/zero/one validation. The required draft flags `forCorp`, `isPrivate` and `multiContract` still reject None, and unsupported values or unknown keywords remain errors. Contract rules, fees, escrow, persistence, settlement and notifications are unchanged.

Source: pinned `E:\EdenDev\3662168\tq\code.ccp`, SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**. The `ContractsSvc` class body loads None before constructing CreateContract with one default parameter, and the function always forwards that parameter as a keyword. `createContractWnd.CreateContract` calls the wrapper without specifying confirm for normal submission. No game Python was imported or executed; no Blue codec or Carbon simulation format changes were needed.

**Automated validation.** Development filter `FullyQualifiedName~ContractServiceTests|FullyQualifiedName~CourierServiceTests|FullyQualifiedName~AuctionServiceTests` passed **24 tests** in approximately **8 seconds**. Final filter `FullyQualifiedName~Contract|FullyQualifiedName~Courier|FullyQualifiedName~Auction|FullyQualifiedName~StationDirectoryTests|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~DockedServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, run with `dotnet test --no-build` and `-- xUnit.MaxParallelThreads=4`, passed **195 tests** in approximately **15 seconds**. Tool/solution restore, build (zero warnings/errors), both Python suites (3 catalog and 9 formatting tests), formatting across 547 files and diff checks passed in **29.67 seconds** combined. No full .NET suite was requested or run. The private item-exchange creation/acceptance/settlement regression covers None, False, True, integer zero and integer one after native Blue round trips. Public item-exchange confirmation/search, auctions, courier creation/delivery and public/private bulk fitted-ship creation/settlement send the stock client's `confirm=None`. Existing omitted-keyword cases remain. Invalid explicit confirmations and None in required draft flags reject without changing contracts, items, wallets or notifications.

**Live acceptance.** Not performed; agent client testing is disabled. The screenshot establishes progress through station/region confirmation and the reported submission failure; completed native contract creation remains unverified. No game or server process was started, stopped or restarted.

**Optional maintainer checks.** With the updated server, finish the public item-exchange contract and check its listing and offered stack quantity.

## Contract confirmation station lookup

The maintainer's next 2026-11-04 screenshot reaches **Confirm (4/4)** and reports **Invalid Packet Destination: Unsupported local call stationSvc.GetStation**. Inert inspection of pinned build **3662168** `createContractWnd.BuildPage3` shows that the public-availability branch calls `cfg.evelocations.Get(startStation).Station().regionID`. The location row's `Station` method in `eveCfg.pyj` calls `stationSvc.GetStation(stationID)` directly. `mapSvc.GetStation` also consumes the reply as an attribute-bearing object and can update its `stationName`. Private-assignment creation tests had bypassed this public-confirmation dependency.

The selected-pilot station directory handler now owns `stationSvc.GetStation`. It reads the requested catalog station independently of the pilot's location and returns a named immutable model converted to native `utillib.KeyVal`. The fields match the existing station directory: station/type/name, solar system, constellation, region, corporation/owner, operation, orbit, coordinates and service mask. Names use Unicode. The two replies share service-mask construction, including sorted/gapped service IDs and the signed-width limit. Unknown positive station IDs return None, matching the native map consumer's optional-result check. Malformed IDs, extra arguments and unexpected service keywords reject without notifications or mutations. No world schema, station ownership or contract-settlement behavior changes.

Source: pinned `E:\EdenDev\3662168\tq\code.ccp`, SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**. Inspection used inert code objects; no game code ran. [Carbon Blue Marshal.cpp at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) was consulted again; this reuses existing class/dictionary conversion without a codec or simulation change.

**Automated validation.** Final filter FullyQualifiedName~StationDirectoryTests|FullyQualifiedName~Contract|FullyQualifiedName~Courier|FullyQualifiedName~Auction|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~DockedServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting, run with dotnet test --no-build and -- xUnit.MaxParallelThreads=4, passed **216 of 217 tests** in approximately **16 seconds**. The remaining HomeCloneTransferSendsInventoryAndStationSessionChangeBeforeItsSuccessfulReply test expects three notifications but receives nine; running that exact test against the pre-fix main snapshot reproduced the identical failure in approximately three seconds. It does not call the new station lookup. This existing failure remains outside this fix. Tool/solution restore, build (zero warnings/errors), both Python suites (3 catalog and 9 formatting tests), formatting across 547 files and diff checks passed. The resumed Python/style/format checks took **12.13 seconds**. No full .NET suite was requested or run. Development filter `FullyQualifiedName~StationDirectoryTests|FullyQualifiedName~ContractServiceTests` passed **15 tests** in approximately **6 seconds** after replacing a test helper's eagerly evaluated result `ToString()` with a typed success assertion. The initial run passed 13 and failed two public-contract cases because printing the new station model recursively printed `SpacePosition.Unit`; no production string-formatting behavior was changed. Coverage compares every single-station field against the complete directory for both docked and in-space callers, exercises remote and missing stations, selection gating and malformed requests, and performs public confirmation lookup before creating/searching the offer.

**Live acceptance.** Not performed; agent client testing is disabled. The new screenshot establishes progress past Pick Items and the reported confirmation failure; post-fix native rendering and interaction remain unverified. No game or server process was started, stopped or restarted for this fix.

**Optional maintainer checks.** With the updated server, create a public personal item-exchange contract and inspect its region and station on Confirm before submitting.

## Contract wizard global inventory binding

The maintainer's 2026-11-04 screenshot reports **Invalid Packet Destination: Unsupported local call charMgr.MachoResolveObject** on Create Contract's **Pick Items (2/4)** page. Contract preparation and settlement already existed, but the wizard's earlier global station lookup was missing.

Inert inspection of pinned build **3662168** `createContractWnd.WriteSelectItems`, `invCache.GetInventory`, `inv5MinCacheContainer.ListStations` and Carbon's client `moniker.Bind`/`__ResolveImpl` confirms this sequence: `Moniker('charMgr', (session.charid, containerGlobal))`, `MachoResolveObject(bindParams)`, `MachoBindObject(bindParams, firstCall)`, then bound `ListStations()`. `inventorycommon.const.containerGlobal` is **10002**. The first call may be embedded in binding or sent separately. The response exposes `stationID` and `itemCount`. The wizard subtracts one active ship from its current docked station's displayed count.

The router now accepts this binding only for the selected pilot and global container, returns the local node, and creates a pilot-lifetime reference to a dedicated global inventory handler. The reference survives station/location transitions and is released on logoff. Direct named requests cannot address its internal bound-service name. `ListStations` returns the existing native Rowset model with named station/count rows. Persistent station counts include personal hangar root stacks and docked root ships, including the active docked ship; counts represent rows rather than stack quantities. Foreign ownership, nested contents, ships in space, installed blueprints and escrowed assets do not appear. Only real NPC stations are listed. No world schema or asset mutation is added.

Reference inspection used pinned `E:\EdenDev\3662168\tq\code.ccp`, SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**, as inert Python code objects; no game code was imported or executed. The already documented [Carbon Blue Marshal.cpp revision af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) was consulted again. Existing rowset, binding and Blue encoding remain unchanged; the service sequence comes from the pinned client rather than the serialization engine.

**Automated validation.** Final filter `FullyQualifiedName~Contract|FullyQualifiedName~Courier|FullyQualifiedName~Auction|FullyQualifiedName~PilotBindingsTests|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~DockedServicesTests|FullyQualifiedName~CharacterSheetServiceTests`, run with `dotnet test --no-build` and `-- xUnit.MaxParallelThreads=4`: **187 passed** in approximately **15 seconds**. Tool/solution restores, build (zero warnings/errors), both Python suites (3 catalog and 9 formatting tests), and formatting verification across 538 files passed in **30.61 seconds** combined. No full .NET suite was requested or run. An earlier 38-case focused run passed 37 cases and found one assertion using the inert decoder on native inventory rows; the assertion was corrected to use the existing wire materializer before the final passing run. Coverage includes native resolve/bind/rowset and item-picker calls, embedded and deferred calls docked and in space, remote personal stations, malformed/foreign bindings, reference lifetime, active-ship count adjustment, escrow after reopen, and creation through settlement.

**Main integration (2026-11-04).** Merged the contract fix with main's cerebral-accelerator milestone `f6743ec`, retaining both status entries after resolving the README conflict. The focused filter above plus `FullyQualifiedName~Booster` passed **447 tests** in approximately **46 seconds**; tool/solution restores, the local Debug server build (zero warnings/errors), and both Python policy suites passed. Formatting/style verification passed for the staged merge snapshot across **547 files**. The first check in the shared checkout found an unrelated, newly created untracked skill-injector file that was not formatted; it was left untouched, and a clean index export was used for formatting verification. No full suite was requested or run. The updated Debug server binaries were built, but the user withdrew server-start authorization before any stop/start action; the server remains stopped.

**Live acceptance.** Not performed; agent client testing is disabled. The screenshot is the reported failure, not evidence of post-fix acceptance. Native presentation and interaction remain unverified.

**Optional maintainer checks.** After deploying the updated server, reopen Create Contract, select a personal station and complete a small item-exchange contract.

## Personal contract asset preparation

Implemented four previously unhandled preparation routes on `contractProxy`. Inert inspection of build **3662168** `contracts.pyj`, `createContractWnd.pyj` and `contractentry.pyj` confirms the calls `GetItemsInDockableLocation(stationID, forCorp)`, `GetItemsInContainer(stationID, itemID, forCorp, flag)`, `GetNumItemsInContainers(stationID, itemIDs, forCorp, flag)` and `SplitStack(stationID, itemID, quantity, forCorp, flag)`. The creation window consumes standard inventory rows, including virtual `singleton` and `stacksize`; container counts are an **integer-keyed dictionary**, and a truthy split reply triggers `OnItemSplit` and refresh. The handler uses the existing nine-column inventory DBRow adapter and returns Boolean True after a committed split. No codec change is needed.

Station reads contain owned personal hangar items and inactive assembled hulls. They exclude installed manufacturing blueprints, active ships, hulls in space and carried hulls. A selected pilot may inspect or split a remote personal station hangar, including from space. Container previews validate the root against the same station selection and traverse owned nested contents, retaining original item IDs, location IDs and flags. This includes fitted modules, loaded charges and carried ships; the count measures rows rather than summed stack quantities. Ordinary packaged items have zero contents. Reads use a world transaction so root validation and nested traversal see one snapshot. Foreign, missing and non-root selections fail rather than exposing another inventory. Corporation asset requests and non-personal-hangar flags are explicitly rejected.

`ContractAssetRules` owns the pinned `contractscommon.MAX_NUM_ITEMS` selection limit of **500**, distinct positive IDs and two-positive-part packaged-stack rules. Splitting requires an owned, available, offline, non-singleton stack directly in the specified hangar. It rejects installed items and items with nested contents, preserves per-stack damage metadata, allocates a durable inventory identity and commits the quantity reduction and separate new stack together. It deliberately does not merge the separated portion. Native `OnItemChange` notifications carry the original quantity for the old stack and an entering-container change for the new stack; blueprint splits invalidate the blueprint cache once. Existing world version **49** and inventory tables suffice; no schema migration or runtime database edit is needed.

This was the preparation milestone only. Its then-pending item-exchange lifecycle and compatibility replies are implemented in the following milestone, followed by courier and auction contracts below. Bulk fitted-ship creation is implemented below; corporation/structure contracts remain pending. These four preparation routes alone did not establish a usable client contract workflow.

References: unchanged build-3662168 `code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**; the three native modules above and `contractscommon.pyj`. Consulted [Carbon Blue PyRowSet.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/PyRowSet.cpp), `DBRow::_New` and `DBRow::InitSeq`, for descriptor/physical-value construction and virtual-column handling. Inspection was inert; no client or gameplay Python was executed.

**Automated validation.** Development filter `FullyQualifiedName~ContractAsset` initially passed 15 cases and exposed one invalid manufacturing-job fixture, which was corrected with required positive job values; all 16 then passed in approximately four seconds. After adding transaction-failure coverage, filter `FullyQualifiedName~ContractAsset|FullyQualifiedName~PilotInventoryTests|FullyQualifiedName~PilotFleetTests|FullyQualifiedName~ShipInventoryRulesTests|FullyQualifiedName~InventoryPersistenceTests|FullyQualifiedName~TypedInventoryTests|FullyQualifiedName~IndustryTests` passed **348 tests** in approximately **21 seconds**. The first required-validation attempt stopped at the new blueprint-cache test (387 passed, one failed) because its catalog fixture lacked volume data; policy and formatting checks were not reached. Adding the missing fixture data fixed its focused rerun. Final filter `FullyQualifiedName~ContractAsset|FullyQualifiedName~PilotInventoryTests|FullyQualifiedName~PilotFleetTests|FullyQualifiedName~ShipInventoryRulesTests|FullyQualifiedName~InventoryPersistenceTests|FullyQualifiedName~TypedInventoryTests|FullyQualifiedName~IndustryTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **388 tests**, including **18 new cases**, in approximately **23 seconds** using four workers. Tool/solution restores, build (zero warnings/errors), Python catalog (3) and formatting-policy (9) tests, formatting verification (471 files) and diff checks passed. The final required sequence took **41.03 seconds**. No full .NET suite was authorized or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None for this preparation milestone; native end-to-end contract acceptance awaits the lifecycle implementation.

## Personal item-exchange contracts

Implemented `contractProxy.CreateContract`, `GetContract`, `AcceptContract`, `CompleteContract` with rejected status, `DeleteContract`, `DeleteNotification`, `GetLoginInfo`, `GetMyContractEscrow`, `CollectMyPageInfo`, `NumOutstandingContracts`, `GetContractListForOwner`, `GetMyExpiredContractList`, `GetMyCurrentContractList`, `GetMyBids` and `SearchContracts`. Empty contract login and escrow compatibility responses now belong to the persistent feature handler. `corpmgr.GetCorporationIDForCharacter` resolves saved local pilots and catalog NPC characters; the native creation window uses it to determine which contract limit applies to a private assignee. NPC-corporation pilots do not receive the player-corporation limit exemption.

Build **3662168** sends a new-style `contracts.contractStruct.ContractStruct`, with exactly 17 fields: contract type, private flag, assignee, expiry minutes, duration, start station, destination, price, reward, collateral, title, description, offered item/quantity pairs, hangar division, requested type/quantity pairs, corporation flag and bulk flag. The wire adapter validates that inert state before invoking typed gameplay operations. It preserves native list-of-list item pairs and Unicode text; unexpected ownership fields, incomplete state and unsupported modes fail without mutation. The Blue decoder permits this exact class as inert data, using its existing NEWOBJ parser; it does not invoke a Python class, constructor or reduction. Private item exchange is type **1**; outstanding/finished/cancelled/rejected/deleted statuses are **0/4/5/6/8**. Offers accept private assignments to other local Eden pilots or public availability at catalog NPC stations. Remote creation and acceptance deliver into the specified station hangar; docking at that station is not required.

Gameplay validation bounds titles/descriptions to **50/4000** characters, selections to **500** offered-item/requested-type entries with distinct IDs per list, and the complete escrow graph to **2000** rows. Expiry options are **1, 3, 7, 14 and 28 days**; acceptance fails at the exact deadline. Requested items must be available packaged, offline stacks in the acceptor's personal hangar at the start station, and may be supplied from several stacks. Pinned `CanRequestType` excludes General, Frozen, Livestock, Miscellaneous and Commodities groups. Active/foreign ships, installed manufacturing blueprints, invalid locations, wrong quantities, duplicate requests, unknown assignees and foreign nested contents fail atomically. At this milestone, courier/auction/corporation, structure and bulk creation requests rejected explicitly; personal courier support follows below. The current inventory model represents unresearched original blueprints; research and blueprint copies remain pending.

World version **50** adds `WorldContract`, `WorldContractItem`, `WorldContractEscrow`, `WorldContractPayment` and `WorldContractChange`, with persistent identity, history, participant references, per-pilot journal/feed indexes and snapshot payloads for inventory changes. Escrow markers hide held items and ships through the owning world's EF query filters, covering ordinary inventory, fitting, market, industry, fleet and storage queries. The actual item/ship records remain intact, including fitted modules, loaded charges, nested containers, carried hulls, online flags, crystal damage and ship health. A partial offer gets a separate durable stack; whole items and hulls retain their IDs. Contract operations alone explicitly read escrow. Historical migrations create these tables before any item/ship query uses their filters. Fresh creation and version-49 upgrades preserve prior pilot state.

Acceptance validates and transfers requested goods, changes ownership of every held asset, credits/debits wallets, refunds the successful public deposit, charges the quoted sales tax, records journal entries, finishes the contract and releases escrow in one SQLite transaction. Hull ownership participates in Eden's active-ship alternate key, so transfer updates only a verified inactive hull within that same transaction and retains its primary identity. Ownership transfer voids its old insurance policy. Insufficient funds/items, a failed ledger insert, stale ownership and concurrent competing acceptors cannot partially deliver goods or charge twice. Rejection is available only to the private assignee and retains escrow for the issuer to collect. Cancellation or expired/rejected collection returns held assets and reward once; Eden retains the broker fee and the public deposit. Expired offers release a creation slot while retaining escrow until collection. Dismissal removes a settled contract's attention indicator without deleting its audit history.

Fee rules follow native `contractscommon.CalcContractFees` and the creation window's private branch. Private contracts cost **10,000 ISK**, with no deposit or sales tax. Public broker fees start at **0.4%**, reduced by **0.02 percentage points per Broker Relations level**, with a **10,000 ISK** minimum and skill-adjusted **100 million ISK** cap before the native **5% per additional day** duration multiplier. Public deposits are **1%**, bounded to **100,000–100 million ISK**. Public sales tax starts at **1%**, reduced by **0.1 percentage points per Accounting level**, with a **10,000 ISK** minimum and skill-adjusted **1 billion ISK** cap. Native whole-ISK truncation order is retained before the broker-duration multiplier. Contracting and Advanced Contracting provide **1 + 4 × each skill level** outstanding slots; Alpha caps use the pinned clone-grade catalog. ISK values use checked integer cents, reject nonfinite/fractional-cent values and respect the client's **10 trillion ISK** maximum. The ledger uses native contract entry types **66, 68, 71–74, 82 and 83**, with contract IDs as references and a separate journal-ID range beginning at **12 trillion**. Wallet escrow reports held reward/deposit and estimates held item value from catalog base prices, including nested contents once; testing-market prices are not substituted.

Creation returns a **list of contract IDs even for one contract**: native `ShowCreatedContracts` calls `len()` and indexes `[0]`. Details replies contain named `contract`, `items` and empty `bids` members. Owner lists return contract rows plus an ID-keyed item-list dictionary. Native issued-by filtering is **False**, issued-to is **True**, and **None** includes both. Login assignments contain contract/issuer fields; attention entries are native DBRows with `(contractID, forCorp)`, matching the client's simultaneous index and attribute access. Page/limit replies include the native personal/corporation count fields; courier-progress and auction-bid lists were empty at this milestone; courier progress and auction bids are implemented below. Search parses all 26 native keyword fields, including list/set type selections, location hierarchy, issuer, price/reward/collateral/volume ranges, category/group/name filters, security classes, public/private availability, trade/multiple-item exclusions, blueprint hints, sorting and offset. Replies contain detail bundles, found count, measured search time and the native **100-row page / 1000-result cap**. Security classes use the pinned **0 / 0.45 / 0.95** boundaries. Public search never exposes another pilot's private assignment; expired and settled offers are excluded.

Connected sessions receive persisted, ordered inventory changes, current wallet balance and native contract events after commit. Assignment history fetched before its pending event is not announced twice; assignments cancelled/rejected/expired before delivery are skipped while advancing the cursor. The bounded feed drains over repeated ticks without requiring another write. Accepted item exchanges notify the issuer of acceptance and completion, and the acceptor of completion, allowing native contract caches to refresh. Reclaim refreshes escrow; the initiating native window owns its normal cancellation refresh. Financial event delivery reads the current wallet once per batch, so a queued older contract event cannot rewind a later unrelated wallet transaction. Offline pilots recover contracts, goods, journals, assignments and attention state through normal reads after reconnect.

References: inert inspection of build-3662168 `code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, including `contracts.pyj`, `createContractWnd.pyj`, `contractsDetailsWnd.pyj`, `contractPanels.pyj`, `contractsearch.pyj`, `contracts/contractStruct.pyj`, `contractscommon.pyj`, `appConst.pyj` and `eveuniverse/security.pyj`; the installed pinned type, group and clone-grade catalog. Consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), `ReadObjectNewobj`, for NEWOBJ's class/argument/state envelope, alongside the existing DBRow construction noted above. No game client or gameplay Python was executed.

**Automated validation.** Development tests exposed the immutable hull-owner alternate-key failure and corrected it with a transaction-preserving ownership update plus packaged/hull rollback cases. The first expanded persistence run had 11 passes and two failures (the key update and a fixture expectation that omitted the receiver's starter stack); the corrected run passed 14 cases in approximately six seconds. The first seven-case wire run had five passes and two fixture failures (an unsupported CLR set encoder and an undrained station-guest notification); correcting the fixtures yielded seven passes in approximately six seconds. Later focused contract/rules/search/wire checks passed 42 cases in approximately seven seconds. Catalog-variant/search checks passed 22 cases in approximately seven seconds; Alpha/Omega fee and slot cases passed separately. The first required sequence passed **807 affected tests** in **2 minutes 28 seconds**, plus tool/solution restores, build (zero warnings/errors), Python catalog (3) and formatting-policy (9) suites, formatting (484 files) and diff checks, in **172.12 seconds**. Final client-source review then found the single-contract creation response must be a list rather than a scalar ID; the response and native-consumer regression were corrected, and all nine contract service cases passed in approximately seven seconds. The 807-test result covers the unchanged persistence/inventory implementation and the preceding wire version; final filter `FullyQualifiedName~Contract|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~TypedServiceModelsTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **187 tests** in approximately **19 seconds** with four workers. All required restore/build/Python-policy/format/diff checks passed again for the corrected code; that sequence took **39.80 seconds**. Coverage includes **51 new cases** across rules, catalog variants, transactions, migration, native replies, serialization and simulated sessions. No full .NET suite was authorized or run.

The affected-boundary filter for the 807-test run was `FullyQualifiedName~Contract|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~PilotInventoryTests|FullyQualifiedName~PilotFleetTests|FullyQualifiedName~PilotFittingTests|FullyQualifiedName~ModuleFittingTests|FullyQualifiedName~HullHoldTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~ShipInventoryRulesTests|FullyQualifiedName~InventoryPersistenceTests|FullyQualifiedName~InsuranceTests|FullyQualifiedName~MarketTests|FullyQualifiedName~ReprocessingTests|FullyQualifiedName~IndustryTests|FullyQualifiedName~PilotContactsTests|FullyQualifiedName~HomeStationTests|FullyQualifiedName~JumpCloneTests|FullyQualifiedName~CorvetteRecoveryTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, with `xUnit.MaxParallelThreads=4`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Create and accept a private sale or requested-item purchase between pilots, checking native details and wallet references. Offer a fitted hull/container, then accept or cancel and inspect its contents. Search public/assigned offers and collect expired escrow after reconnecting. Native rendering, input and contract-window behavior remain unverified.

## Personal courier contracts

Personal courier contracts extend the same persistent creation, cancellation, assignment, search and collection routes with type **3**, in-progress status **1** and failed status **7**. `contractProxy.CompleteContract(contractID, 4)` delivers; status **7** fails the shipment. `GetCourierContractFromItemID(itemID)` returns the owning hauler's package/contract reference. The existing `invbroker.GetInventoryFromId` owner binds an accessible package to its native inventory, providing `GetSelfInvItem` and zero-argument `BreakPlasticWrap`. Bindings expire with the location context; mutations recheck ownership and accessibility.

Creation accepts goods at a catalog NPC station, an NPC-station destination, **1–28 delivery days**, a reward and collateral. Requested goods, a sale price, structures, corporation/bulk contracts and wrapping another courier package reject atomically. The shared graph, selection, expiry, amount and ownership bounds still apply; shipments cannot exceed **1,200,000 m³**. Outstanding and accepted deliveries consume issuer contract slots. Remote acceptance is supported: it debits the hauler's collateral and creates the wrap in the origin station hangar, while the original goods remain hidden in escrow. Public courier broker/deposit rates use the native **0.1** cost multiplier; the broker minimum remains **10,000 ISK**, the public deposit minimum becomes **10,000 ISK**, and courier sales tax is zero. Private contracts retain their fixed **10,000 ISK** fee without a deposit.

The native Plastic Wrap is type **3468**, group **649**, category **2**. Its physical inventory quantity is **negative package volume × 100**: pinned `inventorycommon.util.GetItemVolume` divides that quantity by -100. Its native virtual stack size is one. Eden stores a normal singleton item with an explicit volume override, rounds volume upward to centi-cubic-metres with a positive minimum, and converts only at the wire boundary. Normal cargo capacity, movement, ship-loss persistence and wreck pickup use that actual volume. A surviving wrap can be recovered and delivered; destruction does not recreate its hidden contents.

Delivery requires the accepting pilot docked at the destination with the intact package in that station hangar or the active ship's ordinary cargo. One transaction removes the wrap, releases the original goods to the issuer's destination hangar, pays the hauler's reward and collateral refund, refunds the issuer's public deposit and records completion feeds/journals. Fitted hulls, nested contents, health and identities are preserved. A delivery may arrive late until either party actually marks it failed. The hauler can fail at any time; the issuer can fail only **strictly after** acceptance time plus the agreed days, matching the pinned client's overdue check.

Failure pays collateral and returns the held reward to the issuer, forfeiting the public deposit. If the actual wrap still exists, its goods become the hauler's property but stay sealed until unpacked; transferred hull insurance is voided. If the wrap is gone, held contents are destroyed rather than materialized elsewhere. Breaking an intact package fails an active contract and releases its goods at the package's current station hangar or active cargo location in that same transaction, including ordinary cargo in space. Assembled hulls require moving the wrap into a station hangar before unpacking. Repeated settlement cannot charge or pay twice; missing, foreign, inaccessible and wrong-destination packages reject without mutation.

Details return destination, duration, collateral and crate ID. Accepted courier lists, page counts, issuer outstanding slots, login progress and delivery deadlines now reflect persisted state. Acceptance emits `OnContractAccepted` without prematurely completing the delivery; settlement emits `OnContractCompleted` or `OnContractFailed` after commit. Search supports courier type, origin/destination hierarchy, collateral, reward and volume ranges, plus shared availability, issuer, text, sorting and pagination. Security filtering currently checks the origin system. Courier search and nonissuer details omit the sealed manifest; item/type/blueprint filters cannot discover hidden cargo, and item-exchange multiple-item exclusions do not inspect its contents. The issuer retains its own manifest for inspection/copying. This milestone left auctions and bids pending; they are implemented below. Bulk fitted-ship creation follows below; corporation/structure contracts and package subcontracting remain pending.

World version **51** adds contract type, destination hierarchy, delivery duration, collateral and unique nullable package identity, plus nullable owned-item volume overrides. Existing version-50 contracts default to item exchange and retain their escrow, wallets and history. New saves and older upgrade paths use the same resulting schema. Tests reopen actual SQLite worlds and exercise migration, ledger-insert rollback, deadline boundaries, capacity boundaries, native wire consumers, nested hull delivery and real simulated NPC destruction with both package survival outcomes.

References: inert inspection of the same build-3662168 `code.ccp` archive/hash recorded above, especially `contracts.pyj`, `contractsDetailsWnd.pyj`, `createContractWnd.pyj`, `contractscommon.pyj`, `inventorycommon/util.pyj` and `menuSvcExtras/invItemFunctions.pyj`. Consulted [Carbon Blue PyRowSet.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/PyRowSet.cpp), `_New` and `InitSeq`, for physical DBRow fields and virtual-column construction; existing wire adapters supply the pinned inventory row. No codec change, game launch or gameplay Python execution was needed.

**Automated validation.** Development checks covered courier rules, persistence, native calls and actual simulated NPC ship destruction. Two compile-time integration issues were corrected before validation: EF's raw-SQL analyzer required static migration statements, and the mining fixture needed the inventory handler's new contract dependency. After formatting, the required root sequence passed tool/solution restores, build with zero warnings/errors, **912 affected .NET cases** in **2 minutes 49 seconds**, Python catalog (**3**) and formatting-policy (**9**) suites, formatting (**491 files**), and diff checks in **192.70 seconds** overall. The final filter was `FullyQualifiedName~Contract|FullyQualifiedName~Courier|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~PilotInventoryTests|FullyQualifiedName~PilotFleetTests|FullyQualifiedName~PilotFittingTests|FullyQualifiedName~ModuleFittingTests|FullyQualifiedName~HullHoldTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~ShipInventoryRulesTests|FullyQualifiedName~InventoryPersistenceTests|FullyQualifiedName~Insurance|FullyQualifiedName~MarketTests|FullyQualifiedName~ReprocessingTests|FullyQualifiedName~IndustryTests|FullyQualifiedName~Mining|FullyQualifiedName~Wreck|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~CorvetteRecoveryTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, with `xUnit.MaxParallelThreads=4`; a TRX result was retained under ignored development artifacts. Contract documentation links and unique anchors also passed. No full .NET suite was authorized or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Create, accept and deliver a courier through native windows, checking the package's shown volume and progress. Break another package and inspect failure, goods and wallet references. Reconnect during an accepted delivery and check native progress, menus and search. Native rendering, input and contract-window behavior remain unverified.

## Personal auction contracts

Personal auction type **2** now supports native `contractProxy.PlaceBid(contractID, amount, forCorp)`, `FinishAuction(contractID, isIssuer)`, `GetMyBids(forCorp)` and `DeleteContractNotification(contractID, forCorp)`, alongside creation, details, assignment, search, owner lists and cancellation. The native request's `price` is the starting bid and `collateral` is the optional buyout. Auctions require offered goods without requested goods, reward or courier terms. Public auctions start at **1 million ISK**; private auctions have no public starting-price minimum. Auction expiries are **1, 3, 7 or 14 days**: the native auction form removes the final 28-day option. Starting bids and buyouts retain the creation form's two decimal places.

`ContractsSvc.PlaceBid` computes its next displayed minimum from the current bid plus **max(truncate(10% of starting bid), 1,000 ISK)**, caps that candidate to a nonzero buyout, takes the maximum with the starting price, and truncates the final result to whole ISK. Ordinary bid submissions use whole ISK; the buyout checkbox sends the exact buyout, including cents. Eden preserves that distinction, requires a strict increase over any current bid and rejects amounts above the buyout or shared monetary limit. Self-bidding, unauthorized private bidders, expired/closed auctions, insufficient funds and ordinary acceptance of an auction reject without partial changes. Auctions with bids cannot be cancelled or rejected. Unbid auctions use the existing cancellation/expired-escrow collection path.

A bid debits the bidder into contract escrow. A leading bidder increasing its own offer pays only the difference. A replacement bidder funds its complete bid and the previous leader receives its full held amount back in the same SQLite transaction. Immutable bid rows retain identity, bidder, amount and time, ordered highest/newest first; dismissing a losing or collected bidder's own list entry preserves the shared history and all financial records. The native bidder list is unpaged and includes every undismissed auction the pilot bid on. Wallet escrow reports only that pilot's actual outstanding winning hold, plus the existing issuer deposits and courier collateral. Native journal types **63/64/67** represent auction bids, refunds and sold proceeds.

An ordinary ended auction keeps its goods and proceeds held until their respective owners claim them. The winner's remote claim transfers the original goods into that winner's origin-station hangar, retaining nested items, fitted modules, loaded charges, carried hulls and health; hull ownership transfer voids the previous insurance. The issuer's independent claim pays the winning amount, refunds the successful public deposit and charges sales tax on the **final winning price**, using the issuer's effective Accounting level recorded at creation. Private auctions retain their fixed broker fee without public deposit or sales tax. Issuer-only and winner-only collection use native statuses **2** and **3**; both claimed becomes finished status **4**. Repeated claims are idempotent. A buyout immediately delivers goods and closes bidding, leaving only the issuer's money claim. Buyout, refund and delivery feeds commit together with the actual state, and forced ledger/feed failures roll back raw hull-owner updates as well as items, wallets and contract flags.

[CCP's auction guide](https://support.eveonline.com/hc/en-us/articles/203280371-Auction-Contracts), updated July 15, 2024, confirms separate ordinary claims, immediate buyout delivery and repeated late-bid extensions. It does not publish an exact extension window. Eden uses a documented **15-minute response window**: a successful nonbuyout bid sets the expiry to the later of its current expiry and 15 minutes after that bid. Repeated bids can extend it again. This interval is an Eden policy, not a verified pinned-server constant. Buyouts close immediately instead of extending the deadline.

Native `bids` detail rows expose `bidID`, `bidderID`, `amount` and `dateBid`. Auction search works for type **2**, combined auction/item-exchange type **10** and all type **11**. Price ranges and ordering use the current bid when one exists, otherwise the starting price; collateral ranges use buyout, and `excludeNoBuyout` removes only auctions without a buyout. The existing type/name, item multiplicity, location, availability, security and pagination filters remain available. Lists and page/login attention agree on the issuer's unpaid proceeds and the winner's unclaimed goods, rather than hiding a winner behind the issuer-only expired-list filter. Bid counts and bid-on-by filtering use durable bid participation. Connected pilots receive native `OnContractOutbid`, `OnContractBuyout`, escrow and final completion events; ordinary bids do not falsely complete the auction. Offline pilots reconstruct the same bid, claim, attention and wallet state from persistence.

World version **52** adds auction buyout/current-bid values, the saved Accounting level, independent issuer/winner collection flags and `WorldContractBid`, with participant and contract indexes. Genuine version-51 upgrade coverage removes those fields/table before reopening a courier world, then verifies unchanged packages, goods and held collateral. Existing item exchanges and couriers keep their types, state and feeds. Bulk fitted-ship creation follows below. Corporation/structure auctions, package subcontracting and blueprint research/copies remain pending.

References: inert inspection of build **3662168** `code.ccp`, with the archive/hash recorded above, including `contracts.pyj`, `contractsDetailsWnd.pyj`, `contractPanels.pyj`, `contractentry.pyj`, `contractsearch.pyj`, `createContractWnd.pyj`, `contractscommon.pyj` and `appConst.pyj`. Consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), `ReadObjectNewobj`, against the already-supported inert native creation envelope. Named bid rows use existing Blue lists and KeyVals; no codec or transport change is needed. No game client or gameplay Python was executed.

**Automated validation.** An initial development filter covering contracts, couriers and world migration passed **117 cases** and failed one historical test that hard-coded schema version 51; that assertion now uses the current migration version, and the corrected focused run passed **19 cases** in approximately four seconds. Auction development checks subsequently passed 27 and 30 cases as coverage grew. Final coverage includes **31 new auction cases**, with native form limits, fractional buyouts, actual bid/claim/search replies, outbid events, independent claim orders, restart/migration preservation, competing buyouts, fitted-hull ownership/insurance and forced ledger/feed rollback. The required affected-boundary sequence passed **379 tests** in **1 minute 4 seconds** with filter `FullyQualifiedName~Contract|FullyQualifiedName~Auction|FullyQualifiedName~Courier|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~PilotInventoryTests|FullyQualifiedName~PilotFleetTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~InventoryPersistenceTests|FullyQualifiedName~Insurance|FullyQualifiedName~MarketTests|FullyQualifiedName~ReprocessingTests|FullyQualifiedName~IndustryTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~Eden.Protocol.Tests.Hosting` and four workers; restore/build/Python-policy/format/diff checks also passed, taking **87.99 seconds** overall. The final cleanup replaced equivalent status/duration literals with named values; after applying formatting, the complete required check sequence passed again with filter `FullyQualifiedName~Contract|FullyQualifiedName~Auction|FullyQualifiedName~Courier|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~Eden.Protocol.Tests.Hosting`: **237 tests** in approximately **23 seconds**, **48.07 seconds** overall. Both sequences restored tools/solution, built with zero warnings/errors, passed Python catalog (**3**) and formatting-policy (**9**) suites, checked **497** C# files and passed diff verification. Contract status links and unique documentation anchors passed. Ignored TRX artifacts retain both results. No full .NET suite was authorized or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Create a public auction and bid from two pilots, checking native current-bid displays and outbid refunds. Take a buyout with cents and inspect immediate goods delivery. Let another auction expire, reconnect and collect goods/proceeds in either order. Native rendering, input and contract-window behavior remain unverified.

## Game master contract expiration

Build 3662168 `contractentry.pyj` calls `contractProxy.GM_ExpireContract(contractID)` from the `ROLE_GML`
contract menu. The selected game master can move an outstanding contract's deadline to the current server time.
The operation reuses Eden's resident contract state. It releases auction goods and proceeds for the existing
claims and leaves those claims to the bidder and issuer. Repeating expiry on an outstanding expired contract
returns success. Expiry returns false for completed contracts and callers without the required role.

EVE.js 261130.2 `contractProxyService.js` and `contractRuntimeState.js` confirm the boolean reply and its
deadline-based settlement. See [Auction Contracts](https://support.eveonline.com/hc/en-us/articles/203280371-Auction-Contracts)
and the [EVE University contract guide](https://wiki.eveuniversity.org/Contracts).
Evidence and test results are recorded in [Hosted catalog, reward and staff routes](compatibility.md#hosted-catalog-reward-and-staff-routes).

## Bulk fitted-ship contract creation

The existing `contractProxy.CreateContract` now implements the native 17-field request's **`multiContract=True`** mode, returning every created ID as a native list in selection order. Each selected assembled ship becomes its own personal **item-exchange** contract at the chosen NPC station, with the same price, title, description, availability, assignee and expiry. Its own fitted modules, loaded charges, nested containers and carried hulls stay in that child's escrow graph. A normal request still creates one contract; the typed single and batch operations reject the wrong mode instead of silently combining several hulls into one offer.

Pinned `globalConfig.const.BULK_CONTRACT_SHIPS_DEFAULT` is the string **'30'**, parsed by `GetMaxShipsToContract`; the optional override key is **`bulkContract_maxShips`**. The client already uses that default when Eden's login configuration has no override, so no handshake change is needed. Eden enforces the same **1–30** roots, further limited by the issuer's available effective Contracting/Advanced Contracting slots, including Alpha caps. Bulk roots must be distinct, whole, assembled ships in the issuer's available personal station hangar. Capsules, packaged hull stacks, modules, foreign/current ships, unavailable locations and overlapping selections reject. Native `FinishStep2_FittedShip` prohibits ISK rewards and requested items, and requires a public price of at least **1,000 ISK per ship**; private assignments can use a lower price. Auctions, couriers and corporation requests cannot use this bulk mode.

Single and batch creation share the same typed validation, catalog/ownership checks, escrow graph builder, fees, saved contract rows and after-commit feed. Each child consumes one slot and pays its own broker fee/public deposit; the price is per ship rather than divided among the children. All children share one SQLite transaction and timestamp. Saved earlier children participate in subsequent slot checks, while tracked wallet deductions participate in later fee checks. A later missing asset, foreign nested item, insufficient slot/funds or failed ledger write rolls back **all** contracts, fees, escrow and feed rows; the change signal advances only after the whole commit. Eden does not simulate the native time-dilation abort branch that can return a partial created prefix.

The native `ShowCreatedContracts` consumer receives the full list of IDs. Connected issuers receive one ordered creation event per child plus actual `OnItemChange` removals for the selected hulls and contents; those removals retain the native graveyard-location transition used by the progress window and inventory cache. Private assignees receive the separate assignments, with the existing login/feed deduplication. Each offer then supports independent acceptance, rejection, cancellation or expiry collection. Restart coverage accepts one child and cancels another, checking separate prices/fees and retention of health, loaded ammunition, fitted flags, nested hulls, identities and owners.

This milestone kept world schema **52**: bulk creation saves ordinary independent item exchanges using existing tables. Ship appearance below subsequently adds version 53. No batch metadata, new migration, catalog import or runtime-data change is required. Corporation/structure contracts and courier package subcontracting remain pending; the native bulk workflow implemented here is specifically fitted-ship sales.

References: inert inspection of the same build **3662168** `code.ccp` archive/hash recorded above, especially `CreateContractWnd.CreateContract`, `FinishStep1`, `FinishStep2_FittedShip`, `BuildPage2_AddFittedShipOptions` and `IsFittedShipContract`, plus `globalConfig/getFunctions.pyj` and `globalConfig/const.pyj`. Native `FinishStep1` checks the available skill slots, ship category, singleton state, capsule exclusion and current ship before creating the individual contracts. Consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), `ReadObjectNewobj`, against the unchanged inert creation envelope; the existing Blue list adapter carries every returned ID. No codec or transport behavior changes, game launch or gameplay Python execution were needed.

**Automated validation.** The shared creation extraction first passed **139 existing contract/auction/courier cases** in approximately **15 seconds**. The initial bulk run passed 16 of 19 cases; three fixture failures exposed missing capsule catalog data and missing skill training multipliers on reopen. A subsequent fixture build rejected a nonexistent normalized type-volume property; capsule volume now uses the actual client type-source record. Corrected focused checks passed **22 cases** in approximately **eight seconds**, followed by Alpha-cap and native inventory-notification coverage. One development build overlapped a running test host and recovered from three transient file-copy warnings; subsequent builds and tests ran sequentially. The final required root sequence passed **403 affected cases**, including **24 new bulk cases**, in **1 minute 9 seconds**, with filter `FullyQualifiedName~Contract|FullyQualifiedName~Auction|FullyQualifiedName~Courier|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~PilotInventoryTests|FullyQualifiedName~PilotFleetTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~InventoryPersistenceTests|FullyQualifiedName~Insurance|FullyQualifiedName~MarketTests|FullyQualifiedName~ReprocessingTests|FullyQualifiedName~IndustryTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~Eden.Protocol.Tests.Hosting` and `xUnit.MaxParallelThreads=4`. Tool/solution restores, build with zero warnings/errors, Python catalog (**3**) and formatting-policy (**9**) suites, formatting (**502 files**), diff verification and contract documentation links/unique anchors passed. That sequence took **93.67 seconds** overall; the ignored TRX artifact retains the result. Coverage includes public/private per-ship prices and fees, one/thirty/thirty-one boundaries, effective skill limits, restart, independent settlement, actual ordered replies/events/inventory rows, foreign and invalid roots, competing requests and late-child rollback of money, goods, rows and change signals. No full .NET suite was authorized or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Create contracts for two fitted ships and inspect progress, the returned contracts and each price. Accept one and cancel the other, then inspect native fitting/cargo displays after reconnecting. Native rendering, input and contract-window behavior remain unverified.


## Bulk personal contract cancellation

The Contracts window can cancel multiple personal offers in one action. Inert inspection of build **3662168** `contractentry.pyj` and `contracts.pyj` confirms that `contractProxy.DeleteMultipleContracts` takes one list of contract IDs and returns two lists, one for deleted IDs and one for failed IDs. The client reports both counts and updates its contract cache for the deleted IDs. The inspected archive's SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. EVE.js **261108.1** implements the same reply in `contractProxyService.js` and checks each contract in `contractRuntimeState.js`. [EVE University contract cancellation](https://wiki.eveuniversity.org/Contracts#Cancelling_a_Contract)

Eden validates positive, distinct IDs up to one 100-row contracts page before beginning. It applies the existing issuer cancellation and escrow reclaim rules to each selection. Outstanding or rejected personal contracts without an auction bid can be reclaimed. Unavailable or unauthorized contracts, already reclaimed contracts, auctions with bids, and contracts in other states appear in the failed list. The committed cancellations return escrow goods and reward ISK exactly once, update the saved contract states, and emit ordinary inventory, wallet and escrow changes. Both lists preserve the order of their entries in the submitted selection.

**Automated validation.** The exact test `FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.ContractServiceTests.NativeBulkCancellationReturnsPerContractResultsAndCheckpointsEscrowOnce` passed in **4.72 seconds**. It checks mixed deletion results, malformed and repeated IDs, inventory and wallet changes, checkpoint reopening, and retry without a second refund.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer check.** Select several of your own outstanding contracts in the native Contracts window, use the multi-delete action, and inspect the returned items and the contract status.

## Resident contract settlement and search

Contract creation, acceptance and reclamation, bulk offers, courier packages, and auction
settlement use resident actions. A contract commits its inventory custody, wallet postings,
and update cursor together. Escrowed items remain hidden from regular inventory queries.
Settlement accesses the reserved rows and preserves the identities of fitted hulls, their
modules and charges, and ships carried in bays.

Contract search reads committed resident headers, item summaries and bids. Cold and warmed
search can use the same state, and page details hydrate only the requested contracts. The
direct-file adapter retains the existing save format and its atomic updates to inactive hulls.

The gameplay reference was [Contracts](https://wiki.eveuniversity.org/Contracts). The local
EveJS 261108.1 comparison used `contractRuntimeState.js`, `contractAuctionRuntime.js` and
`contractItemCustody.js` (SHA-256 prefixes `CB0A86AB657EDCAE`, `518805F3EB316500` and
`902924C04DB501B5`).

**Automated validation.** The contract, account inventory, and character deletion filter
passed 183 cases in 59 seconds. Ten focused cases passed before the combined run, including
fitted-hull escrow and settlement in both persistence modes and zero world SQL commands or
connections in warmed searches over up to 2,000 contracts. Both Python policy suites and
formatting verification passed.

**Live acceptance.** Not performed. Agent client testing is disabled.

**Optional maintainer checks.** None.

## Corporation contracts and private assignments

The native creation wizard can issue an item exchange, auction or courier on behalf of a player corporation. Contract
Managers use a division whose assets they can withdraw, and fees, deposits and rewards settle against their selected
corporation wallet division. Read access to the asset picker follows division query authority. The saved wallet key
keeps payments and refunds tied to that division across changes to the acting pilot's role or wallet selection.
Corporate receipts go to Corporation Deliveries. Requested goods and reclaimed offers return to the issuer's original
division while its office is active, with Corporation Deliveries as the fallback.

Private contracts can be assigned to a local pilot, player corporation or the issuer's alliance. Members can accept a
contract assigned to their organization using a personal wallet. Corporate acceptance and bidding require Contract
Manager authority. Authorized managers can reclaim, reject, bid, collect or fail eligible corporate contracts for
their corporation. An ordinary member who receives the corporate courier wrap can complete delivery. Corporate and
personal limits, owner lists, bid and courier progress, attention rows and assignment notices follow the corresponding
owner. The courier manifest stays restricted to the issuer and authorized managers of the issuing corporation.
Eden requires unsettled corporate issues, acceptances and leading bids to resolve before the corporation can close.

Build **3662168** sets effective Corporation Contracting skill slots to **5, 26, 27, 28, 29, 30** and the organization
ceiling to **500**. The wizard's `CreateContractWnd` and `contracts.contractStruct` send a `forCorp` flag and inventory
division. `ContractsSvc.AcceptContract` and `DoPlaceBid` pass the acting scope, while `FinishAuction`, `DeleteContract`
and `CompleteContract` infer it from the saved owner. `ContractsSvc.CollectMyPageInfo` and `contractPanels.py` consume
separate corporate counts and assignment owner IDs. `contractscommon.IsPlayerAllowedToRejectContract` describes
corporation and alliance rejection rights. `base_corporation.py` takes the selected wallet key from the session.
The original client `code.ccp` SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
EVE.js **261108.1** `contractRuntimeState.js` (`cb0a86ab657e`) provides a comparison for role checks, corporate wallet
references and delivery flags. The pinned slot table takes precedence for this build.
[CCP corporation roles](https://support.eveonline.com/hc/en-us/articles/203217712-Roles-Listing) ·
[EVE University contracts](https://wiki.eveuniversity.org/Contracts) ·
[EVE University corporation logistics](https://wiki.eveuniversity.org/Corporation_logistics)

World version **274** adds organization assignments, issuer and acceptor wallet keys, source division and custody,
and the corporate bidder identity. Both old and new contracts use the resident transaction and checkpoint path.
[Integrated validation](../feature-audit-3662168.md#contracts-and-direct-trade-update-december-2-2026)

## Upwell contract locations and structure departures

The creation wizard uses the same dockable-location picker for NPC stations and Upwell structures. Eden retains full
64-bit Upwell IDs in the request, escrow, search endpoints, route geography, and replies. Personal pickers inspect items
in the selected hangar. An assembled hull docked in a structure belongs to that structure's inventory even when its
saved ship record preserves the last NPC station. The client uses the docking service check to filter unreachable offers
and can prompt before accepting or bidding at an Upwell endpoint.

An intact courier wrap can be completed in the destination hangar or in the hauler's active cargo while docked there.
At an Upwell destination the hauler can also use Cargo Deposit, then complete the contract from the deposited wrap
without docking. Delivery requires the destination's quantum core and online service power. Completion releases the
original shipment, including fitted hulls and contents, at the recorded delivery location.

Unanchoring and destruction reclaim outstanding contracts before the existing structure departure moves exposed goods
to Asset Safety or local loot. The current bidder's hold is refunded if an auction is still running. Ended auctions settle
any unclaimed goods and proceeds before custody moves. Accepted courier contracts keep their wrap and use the existing
default Asset Safety destination when the drop-off is removed. They fail where Asset Safety is unavailable. Structure
departure and contract settlement commit together. [CCP item exchange](https://support.eveonline.com/hc/en-us/articles/206758389-Item-Exchange-Contract) ·
[CCP auctions](https://support.eveonline.com/hc/en-us/articles/203280371-Auction-Contracts) ·
[CCP couriers](https://support.eveonline.com/hc/en-us/articles/203218982-Courier-Contracts) ·
[EVE University structure services](https://wiki.eveuniversity.org/Upwell_structures#Upwell_Structure_Services)

The preserved build **3662168** archive `.eden-original-code.ccp` has SHA-256
`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. Inert inspection covered
`createContractWnd`'s endpoint search, `structureDirectory.CanContractFrom`, `contracts.CheckEndpointAccess`,
`contracts.IsStationInaccessible`, and `contracts.CompleteContract`. Local EVE.js **261108.1** comparison used
`contractRuntimeState.js` (SHA-256 prefix `CB0A86AB657EDCAE`) for dockable endpoints, hangar custody, and the exact-location
wrap check. Eden uses the existing 64-bit integer wire adapter. [Carbon Blue `Marshal.cpp` at `fcbf0c2`](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp)

**Automated validation.** Six cases passed in 15 seconds using exact `FullyQualifiedName` filters for
`ContractServiceTests.NativeUpwellExchangeCarriesTheFullLocationThroughPickersSearchAndSettlement` and the three
`UpwellContractTests` methods. Coverage includes the native picker and exchange settlement, docking-access denial and
successful Cargo Deposit, rejection while the delivery hangar is offline, fitted hulls and checkpoint reopening,
outstanding escrow recovery and live bid refunds, and automatic reroute or settlement at structure departure.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Buy an exchange at an Upwell structure. Use Cargo Deposit to deliver a courier wrap to
an online Upwell structure without docking access.
