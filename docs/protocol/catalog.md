# Catalog and provenance

[Documentation](../README.md) / [Protocol index](../protocol.md)

Pinned-build data, export inputs and catalog verification.

These records preserve milestone evidence and historical observations. Dates, schema versions, test results and live acceptance apply to the recorded change; they do not establish acceptance of later changes.





## Dungeon editor catalog reads

Build 3662168 `eveCommands.pyj` exposes the Dungeon Editor to `ROLE_CONTENT`. Eden advertises that role at login
for existing launcher developer accounts. In the pinned `dungeoneditor.pyj`,
the five `DEGet*` calls load dungeon metadata, archetype labels, faction IDs, room IDs and the object palette.
`DEGetDungeons` accepts optional `dungeonID`, `archetypeID` and `factionID` keyword filters. `DEGetRooms` takes
`dungeonID` and returns a list of `(roomID, name)` tuples. The palette returns a dictionary with
`(groupID, name)` tuple keys and lists of `(typeID, name)` tuple values.

Eden caches scalar summaries of installed `client/dungeons` and loads room records by dungeon ID. It builds the
palette from the installed item and group catalog using the scene-object categories in EVE.js 261130.2
`dungeonEditorAuthority.js`. The local snapshot has 5,516 client dungeon records, including definitions with
multiple pockets. Archetype labels use the meanings exposed by the pinned `appConst.pyj`, with numbered labels
for additional IDs. Room traversal, spawning and publishing are separate operations.
[Deadspace in the EVE University Wiki](https://wiki.eveuniversity.org/Deadspace)

Evidence and test results are recorded in [Hosted catalog, reward and staff routes](compatibility.md#hosted-catalog-reward-and-staff-routes).

### Keeper editor binding and room navigation

The pinned scenario manager calls `keeper.GetLevelEditor()` and binds the returned moniker. The stock `/dgoto` path constructs
the same service moniker with `session.userid` as its bind parameter. Eden authorizes selected pilots with the authenticated
content account role. The returned moniker checks the owning account. A fresh binding can be requested after pilot selection.
Bound references and room selections belong to the current connection and end when the pilot logs off.

| Call | Request and result |
| --- | --- |
| `keeper.GetLevelEditor` | No arguments. Returns the native Carbon moniker with the service, node, account bind parameter and session check. |
| `keeper.MachoResolveObject` | Own account ID. Returns the hosting node ID. |
| `keeper.MachoBindObject` | Own account ID and a pending first call or Python None. Returns the bound reference and the first result. |
| Bound `EditDungeon` | Installed dungeon ID and optional `roomID` keyword. Opens the requested room or the first indexed room. |
| Bound `GotoRoom` | Room ID in the selected dungeon. Updates the editor cursor and returns Python None. Selects by installed room identity. |
| Bound `GetCurrentlyEditedRoomID`, `Reset` | Read the current room ID or clear the editor selection. An empty selection reads as Python None. |

Room navigation uses the cached room metadata shared with `DEGetRooms`. The owner receives `OnDungeonEdit(dungeonID, roomID, roomPos)`
with the installed room origin after a successful selection. The earlier cursor work preceded the
[private navigation playtest](#keeper-private-navigation-playtest). AIR Operations presence and spawnpoint reads still need their
own assignment authority.

The original build 3662168 archive hash is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. EVE.js 261130.2 corroborates a
connection-owned editor context, installed room selection and Reset.

| Evidence file | SHA-256 |
| --- | --- |
| `eve/client/script/parklife/scenarioMgr.pyj` | `7ac1c53343ddef7ef2bc06d29f79ea5c919ce008410d8f0d48b7f164932c70f9` |
| `eve/client/script/ui/inflight/dungeoneditor.pyj` | `e89611d2baea9bda0b094b1fa109473350ad82508762bcfd025f044a8b7a078d` |
| `eve/devtools/script/svc_slash.pyj` | `c1dedbceb6272261fdb36b3f39e0480141db941ea87d27232248e6b88e12e1e4` |
| `carbon/common/script/net/moniker.pyj` | `bda452c5bb916d27bbafa8421b38589b0fe09363647c600d0639acd071ec7464` |
| EVE.js `server/src/services/dungeon/dungeonLevelEditorService.js` | `94599b5375a5d5246b8cd94dd38a03496f1d812b7c197061b8b95b3b4b0e0a53` |
| EVE.js `server/src/services/dungeon/dungeonEditorAuthority.js` | `9560cde057452307c37f3ddc3b1d6f240da9747bca34c0e7075ca73ef7ad41cc` |

**Automated validation.** `Test-Feature.ps1 -Filter` matched and passed the two cases below in an isolated checkout of
`4ccb76f3` plus the editor changes. The build took 25.38 s and the test runner took 37.21 s. Checks covered the moniker wire data,
permission and session boundaries, default and cross-dungeon selection, room state and notices, and the existing catalog palette.

- `Eden.Protocol.Tests.Exploration.DungeonEditorHandlerTests.NativeEditorMonikerNavigatesOnlyInstalledRoomsForItsOwnContentSession`
- `Eden.Protocol.Tests.Exploration.DungeonEditorCatalogTests.ContentRoleReadsPinnedLayoutAndPaletteWithNativeCollections`

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

### Keeper private navigation playtest

Enable `EDEN_QA_DUNGEON_PLAYTEST=1` on a resident host. The session needs both Programmer and Content roles. Use
`/dplay 9060 0` or `/dplay 9222 0` while flying in known space, or pass one of those dungeons and `roomID` through the
account-bound editor with `godmode=0`. Omit `coords` or pass Python None. The first installed room is used when `roomID`
is absent. The mounted `client/dungeons` records define these two test sites under archetype 19. Each installed room
selects the orientation of an original Eden navigation course.

Approach the two named beacons in order. The world checks each crossing against the resident ship position. The second
checkpoint returns the same ship to its saved system and coordinates. Editor `Reset` returns it early. The single sector
is reserved for the occupying pilot for up to 15 minutes. A checkpoint stores the exercise, arrival, departure and first
checkpoint. On expiry, host maintenance restores an offline ship. Online exercise processing restores the ship at expiry
or during authenticated selection if an author role has since been revoked. Transit requires normal flight readiness and
grants no travel task credit, loot, or other rewards.

The pinned `svc_slash.pyj` constructs the `keeper` moniker with `session.userid`. `scenarioMgr.pyj` passes `dungeonID`,
`roomID` and `godmode` and exposes editor `Reset`. The installed client recognizes hidden map sectors. Mounted system
`36000001` (`GPMS-01`) has no gates, stations or celestials, and native beacon type `10124` supplies the bracket. Archive
and source hashes appear in the preceding keeper record. EVE.js 261130.2 uses the same editor binding but has no hosted
`PlayDungeon` implementation. Eden's exercise uses normal flight movement and its own beacon placements.
[EVE University Deadspace](https://wiki.eveuniversity.org/Deadspace)

**Automated validation.** `Test-Feature.ps1 -Filter` matched the two fully qualified methods below. Both passed after a 31.96-second
build and a 29.91-second test run. They cover the native bind and first-call reply, room selection, denied coordinates and godmode,
exclusive occupancy, navigation through the two checkpoints, persistence, Reset, role revocation, exact offline expiry and zero
recorded stargate jumps.

- `Eden.Protocol.Tests.Exploration.DungeonPlaytestTests.NativeKeeperExerciseIsExclusiveAndDurablyReturnsAfterTheObjectives`
- `Eden.Protocol.Tests.Exploration.DungeonPlaytestTests.ResetAndDeadlineRestoreTheOriginalShip`

The isolated dependency build took 66.66 seconds. All 21 tests passed in 29.54 seconds, covering these two methods,
`DungeonEditorHandlerTests`, `DungeonEditorCatalogTests`, `VoidSpaceTests`, `WarzoneShipcasterTests`, the catalog destination and
native role-gate cases in `TranslocationTests`, and the covert fleet portal and Rhea cyno cases in `CapitalTravelTests`.
The pinned route classifier passed 21 Python cases. Catalog runtime policy, nine catalog setup cases, changed-file
CSharpier and the repository line-width check passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Launch `/dplay 9222 0`, approach both beacons, and verify the original ship and coordinates on return.

## QA server node graph debugger

Set `EDEN_QA_NODE_GRAPH=1` on a resident host and use a selected pilot with the QA role. Open the Node Graph Editor from
Insider, turn on Server Logs, and start **Test - Dungeon Variants** from FSD Graphs. The stock editor recognizes server
graphs by their installed metadata and enables Server Logs on Eden's `LOCAL` cluster mode.

Mounted graph **668** starts a **Root**, follows its output to **Delay**, and then calls **Blackboard Write**. Node type 17
supplies the one-second default. The final node gets an integer from atom **379** with the mounted inclusive bounds **1–2**
and records it under `VARIANT_ID`. This value belongs to the test graph. The world validates the four mounted nodes and their
connections. The graph has no child graph, player reward, external message or shared world mutation.

| Native `node_graph` method | Arguments and reply |
| --- | --- |
| `qa_start_node_graph` | Graph ID `668`, with optional Python None or an empty blackboard dictionary. Returns the connection's graph instance UUID. |
| `qa_start_node` | Owned graph instance UUID and mounted node UUID. Starts that node and returns Python None. |
| `qa_stop_node` | Owned graph instance UUID and mounted node UUID. Stops that node and returns Python None. |
| `qa_stop_active_nodes` | Owned graph instance UUID. Cancels the active delay and leaves the graph open. Returns Python None. |
| `qa_stop_node_graph` | Owned graph instance UUID. Stops the instance and its pending work. Returns Python None. |
| `qa_subscribe` | No arguments. Returns a dictionary keyed by instance UUID whose values are ordered Python lists of log dictionaries. |
| `qa_unsubscribe` | No arguments. Removes the connection's log subscription. Returns Python None. |

`OnNodeGraphLog(log)` carries the same dictionary shape as a snapshot entry. It includes `node_graph_id`,
`node_graph_instance_id`, `type`, `event`, `info` and an ISO timestamp. Node activity, connections, getter evaluation and
blackboard changes reflect the current execution. Stopping a delay suppresses its output. Unsubscribed graphs keep
running. Resubscribing replays bounded history with the startup and current node and blackboard state. Logoff or disconnect
releases the connection's graph and subscription. No graph execution state survives a restart.

Pinned archive build 3662168 SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
`nodegraph/client/ui/controllers/graph_controller.pyj` calls `service.qa_start_node_graph`. `nodegraph/client/service.pyj`
forwards to the remote service via `_manager`. `nodegraph/client/log_graph.pyj` consumes the stop, control and subscription
calls and their typed log dictionaries. `nodegraph/common/log.pyj` defines the log dictionary and timestamp. EVE.js
261130.2 `server/src/services/nodegraph/nodeGraphService.js` (`8ba796a2cd0d55b765eaf12429b23650a5782d7a4b4ac4bbf6e2c8e30e907098`)
corroborates the selected staff gate, request shapes and native notifications.

**Automated validation.** `Test-Feature.ps1 -Filter` passed both exact cases after a 20.63-second build and a 9.56-second run.
The cases cover native start and log payloads, a one-second deadline, manual control and cancellation, private subscriptions,
bounded replay, and logoff cleanup.

- `Eden.Protocol.Tests.NodeGraphs.QaNodeGraphTests.NativeEditorStartsMountedVariantGraphAndReceivesDelayedLogs`
- `Eden.Protocol.Tests.NodeGraphs.QaNodeGraphTests.NativeGraphControlsCancelOnlyOwnedWorkAndSubscriptionsReset`

The scoped dependency run passed all 22 cases after a 24.52-second build and a 14.44-second run. It repeated both exacts
alongside `CatalogProviderTests`, `CharacterLogoffTests`, `MachoNetReadTests` and `DungeonEditorHandlerTests`.
The route classifier passed 21 checks with xdis 6.3.0. Catalog runtime policy, nine catalog setup checks, changed-file
CSharpier and the repository line-width check passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Subscribe in the stock editor, start graph 668 and verify the `VARIANT_ID` write. Start its
Delay manually and use Stop Active Nodes before the deadline to check the cancelled output.

## QA Map Onboarding lesson

On a resident host with `EDEN_QA_NODE_GRAPH=1`, dock a selected QA pilot at a mounted NPC station. Open the Node Graph
Editor from Insider and start **[MAP Onboarding] Server Graph** (`976`) from FSD Graphs. Eden starts the linked installed
client graph `977` for that pilot. Open the primary map and follow the installed prompts for basic navigation, filters,
the 2D map, layouts and the final recap. The stock lesson uses local conversations `4056`–`4071` and observes actual map
actions such as focusing systems, setting a waypoint and changing the layout. [EVE University Map Beta](https://wiki.eveuniversity.org/Map_Beta)

`qa_start_node_graph(976)` returns the private server instance UUID. The character-addressed
`OnStartClientNodeGraph(977, clientInstanceId, blackboard)` uses its own client UUID. The initial blackboard contains the
authenticated `character_id`, the starting station `location_id`, the `server_graph_instance_id` and the numeric
`active_task_from_server`. `OnClientNodeGraphMessage(clientInstanceId, "server_on_activate_task", task)` sends the
numeric task to the same client graph. The seeded task lets the client initialize even when it starts processing after
the first activation arrives.

| Native `process_client_graph_message(graphId, serverInstanceId, key, value)` | Effect |
| --- | --- |
| Child `979`–`983`, `client_complete_task`, string `"1"`–`"5"` | Advances only the expected child and step while the pilot is docked at the starting station. The reply is Python None. An exact retry of the last accepted step also replies None and emits no repeated notice. |
| Root `977`, `client_off_path`, string `"0"` or `"1"` | Confirms return to the starting station or departure according to resident ship custody. The reply is Python None. |
| Root `977`, `client_disabled`, Python None | Closes the lesson and preserves its checkpoint. The reply is Python None. |

The resident world stores one checkpoint per pilot in `WorldQaMapCheckpoint` as of migration 321. It begins at `101`,
advances once per accepted step, and closes at `106`. Concurrent sessions must still match the saved checkpoint to
advance it. A fresh start after logoff or disconnection creates new paired UUIDs and resumes the saved step at the
pilot's current NPC station. Finishing, disabling, stopping from the editor or logging off sends
`OnStopClientNodeGraph(clientInstanceId)` for the paired client. Role loss closes the active lesson. The QA editor
receives scoped start and stop logs. Ordinary gameplay rewards and progress are outside this flow.

Build 3662168 archive SHA-256 is recorded in the [QA server graph debugger](#qa-server-node-graph-debugger).
`nodegraph/client/service.pyj` defines the three character notifications and the remote request.
`nodegraph/client/graph.pyj`, `nodegraph/common/graph.pyj` and `nodegraph/client/nodes/node_graph.pyj` show that a child
inherits the paired server UUID and sends its own graph ID and literal values. The mounted `client/nodegraphs`
records contain the character-scoped reciprocal 976/977 pair, five step children and Opportunities Sync child `987`.
EVE.js 261130.2 `server/src/services/nodegraph/nodeGraphService.js` and `nodeGraphRuntime.js` corroborate the native
four-argument request, paired instance ownership and `charid` notifications.

**Automated validation.** The exact `Eden.Protocol.Tests.NodeGraphs.QaMapLessonTests.NativeMapLessonAdvancesOnlyExpectedMountedChildAndResumesAfterCharacterLogoff`
passed after a 41.55-second build and a 14.89-second run. It covers all five native steps, type and owner checks,
duplicate receipts, station departure and return, stale sessions, ordered logoff packets, checkpoint persistence and
unaffected reward state. The affected run passed 42 tests in 38.31 seconds. It repeated the exact alongside
`QaNodeGraphTests`, `CharacterLogoffTests`, `SafeLogoffTests`, `MapNavigationTests`, `CatalogProviderTests` and
`WorldMigrationTests.Version320UpgradePreservesPriorObservationAndAddsTheMapCheckpoint`. The production catalog
validator accepted all eight graph records in the actual build 3662168 mount in 1.27 seconds. Catalog runtime policy
and source formatting checks passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Start the lesson at an NPC station, complete Basic Navigation in the primary map, and
log off. Reopen the same pilot and start the graph to confirm it resumes at Filters.

## Completed catalog adoption and access guard, November 7, 2026

The final access policy reports zero ordinary catalog bypasses and accounts for all 442 datasets and 4,913,627 records. The coverage report includes 522 generated payload classes, 27 named union types, zero unresolved fields, explicit storage/verification boundaries and 140 classified identifier/selection entries. [Adoption and remaining constants](../catalog-adoption.md) documents each category and the procedure for extending it.

Enabled hull/drone cohorts, manufacturing/insurance sets, starter equipment, NPC guard rosters, special exclusions, regional pirate selection and development loot pools now share Gameplay's immutable build-specific policy. Native identifiers and typed mechanical rules remain named code. Existing cohorts, probabilities and outcomes are preserved. Ordinary features consume shared typed definitions; the retired raw reader and its source-record cache are deleted. The renamed catalog connection scope retains transport reuse without opening warm feature connections. Schema collections are immutable and each field exposes its compatibility restriction.

String keys now match the importer's Unicode, HTML-character and control-escape spelling across direct, bulk and browser access. A focused regression checks these distinctions. A startup regression also proves that newly reconciled belt deadlines use the activated revision while saved deadlines remain unchanged; resource reconciliation now follows activation and clears stale migration tracking first.

**Automated validation:** exact admission, startup-ordering and key-encoding regressions passed during development. Final tool/solution restore, warning-free build (5.38 seconds), 41 focused tests (15.21 seconds wall time), eight catalog Python policy tests (0.615 seconds), nine formatting Python tests (0.016 seconds), the access guard, regenerated coverage report and formatting verification passed. The focused filter was:

```text
FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogAdoptionTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogFittingReadTests|FullyQualifiedName~Eden.Protocol.Tests.Administration.AdministrationComponentTests|FullyQualifiedName=Eden.Protocol.Tests.Persistence.WorldConfigurationTests.NewlyReconciledBeltDeadlinesUseTheActivatedPolicyAndSavedDeadlinesRemainUnchanged|FullyQualifiedName=Eden.Protocol.Tests.Persistence.TechOneHullTests.HullRuleRejectsUnpublishedHigherTechAndNonShips|FullyQualifiedName=Eden.Protocol.Tests.Combat.RegionalNpcTests.RegionMappingCoversOrdinarySpaceAndExcludesSpecialRegions|FullyQualifiedName=Eden.Protocol.Tests.Combat.RegionalNpcTests.LootUsesFactionPoolsAndProbabilityBoundaries|FullyQualifiedName=Eden.Protocol.Tests.Combat.NpcGuardTests.EmpireSystemsHaveThreeGateGuardsAndTwoStationGuards|FullyQualifiedName=Eden.Protocol.Tests.Combat.CombatDroneTests.BrutixVariantsLaunchFiveIndividualOwnedDronesWithRealBandwidth|FullyQualifiedName=Eden.Protocol.Tests.Combat.NpcConvoyTests.PinnedCatalogAdmitsAllTwentyFourHaulersAndNoEscortTypes|FullyQualifiedName=Eden.Protocol.Tests.Combat.NpcRepairTests.ProfilesUseSizeSpecificProbabilitiesMultipliersAndPinnedDefaults|FullyQualifiedName=Eden.Protocol.Tests.Combat.RemoteRepairTests.CatalogPaymentAndRepairTimingAreExactAndCompletionsCannotReplay
```

Coverage includes source order, immutable/shared definitions, negative caching, scoped connections, fixture invalidation, schema display, key identity, enabled/rejected hulls, all regional mappings and loot probability boundaries, four empire rosters, both admitted drone hulls, convoy and repair profiles, remote repair timing, and restart deadline ordering. Earlier milestones contain the full installed-record verification and performance comparisons. The catalog payloads themselves are unchanged in this slice. No optional benchmarks or full .NET suite were run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None. The requested catalog/configuration/editor adoption is complete under the automated validation policy; native-client acceptance remains unperformed.

## Local Blazor catalog and configuration editor, November 7, 2026

Eden.Server now includes a separate loopback-only Blazor administration listener. A local command provisions its administrator independently of game accounts. Cookie authentication, administrator authorization, antiforgery checks, credential-stamp revalidation and local Host/Origin checks protect HTTP and interactive operations. Password rotation revokes both kinds of access. Inherited web-host endpoints cannot add administration listeners. Blazor framework assets are served through the standard static asset pipeline.

The editor offers typed settings forms, economic override forms, original/active/pending comparisons, validation messages, reset, immutable revision history, comparison, restore and import/export. Saved changes remain pending restart and use the existing durable revision operations. Catalog pages cover all 442 generated datasets, typed keys/fields, original presence and exact numeric spelling, searchable bounded pages, paged nested values and declared relationship links. Native fields remain read-only. The installed catalog and gameplay rules have no editor write operations. See [local setup and administration](../world-configuration.md#local-graphical-editor) and the revised [sandbox sequencing decision](../sandbox-vision.md#4-configuration-persistence-and-hosting).

**Automated validation:** exact authentication and all-dataset browser checks passed during development. Final tool/solution restore, warning-free build (4.27 seconds), eight focused tests (4.71 seconds wall time), six catalog Python tests (0.265 seconds), nine formatting Python tests (0.015 seconds) and formatting verification passed. The filter was `FullyQualifiedName~Eden.Protocol.Tests.Administration|FullyQualifiedName~Eden.Protocol.Tests.Hosting.DataModelOwnershipTests`. Checks include real HTTP login/authorization, missing antiforgery, local host/origin enforcement, framework script delivery, typed browsing through every adapter, missing/null/wide-integer component rendering, exact money inputs, validation, pending presentation, stale saves, comparison, restore/export, rejection of unknown fields and password-rotation revocation. Earlier development checks caught and corrected a login route collision and missing framework asset delivery. No optional benchmarks or full .NET suite were run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None. The final architectural access guard and content-decision disposition remain the last adoption slice.

## Versioned world configuration, November 7, 2026

World schema 99 captures existing policies and economic projections in an immutable baseline revision. Typed groups cover economy, development supply, resources, NPC population, progression and simulation. Staged revisions retain active behavior until startup validates and activates them before gameplay reconciliation and resident service construction. The startup ownership lease excludes an existing server during this phase. Invalid pending revisions retain the previous active configuration and record a readable failure; history remains immutable and restorable.

World-specific adjusted prices and manufacturing indices are supported economic overrides for existing catalog IDs. Their current client synchronization paths already exist; native-client payload fields remain read-only. Original source definitions and provider caches remain shared and unchanged. Save/import/restore use the same validation, generation conflict checks, existing world transactions and durable checkpoint boundary. Settings affect future operations without replaying grants, rewriting paid jobs/balances or rescheduling saved deadlines. New population switches retain living residents. See [configuration setup, compatibility and commands](../world-configuration.md).

**Automated validation:** the exact staged/restart/world-isolation test passed during development. Tool/solution restore, warning-free build (final incremental build 3.86 seconds), 19 targeted tests (12.76 seconds total wall time), six catalog Python tests (0.286 seconds), nine formatting Python tests (0.016 seconds) and formatting verification passed. Checks cover migration/default retention, decimal persistence, invalid inputs, immutable history, stale writes, import/export/restore, activation rejection, state-write rollback, interrupted checkpoint retry, new-pilot policy effects, resident preservation, startup reconciliation, dependency ownership and an existing paid manufacturing lifecycle. No optional benchmarks or full .NET suite were run. Filters:

```text
FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldConfigurationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting.DataModelOwnershipTests|FullyQualifiedName=Eden.Protocol.Tests.Economy.EconomicLifecycleTests.ManufacturingValidatesQuoteAndFundsThenPersistsPaidJobWithoutCancellationRefund|FullyQualifiedName=Eden.Protocol.Tests.Persistence.CharacterCreationTests.FailureAfterShipInsertRollsBackEntireCreation
FullyQualifiedName=Eden.Protocol.Tests.Combat.NpcGuardTests.RestartPopulationPolicyStopsNewGuardsAndPreservesLivingResidents
```

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None. The authenticated local editor and final architectural adoption guard remain subsequent milestones.

## Shared location and directory consumers, November 7, 2026

Docking snapshots, character creation, home and jump clones, market regions, contracts, corporation locations and simulation readers now consume immutable station/system definitions. NPC seeding and asteroid population use indexed station/gate collections and bounded per-system celestial pages. No ordinary feature reader queries the relational catalog directly; the hull support audit remains an explicit verification boundary. Source import, migration and verification retain their own database access.

Station, agent and NPC corporation directories use provider-owned immutable definitions rather than per-world caches. Bulk typed lookup fetches only requested keys using one collection parameter, shares decoded instances and caches absent records. Localization does not materialize the full dataset. Sanctioned writable fixture edits replace the directory generation while previously returned snapshots remain unchanged; replacing an installed production catalog still requires restart. The original catalog, saved transactions and enabled gameplay are unchanged.

**Automated validation:** exact station-directory and new bulk-lookup method checks passed during development. Final tool/solution restore, warning-free solution build (5.50 seconds), 20 targeted tests (13.66 seconds wall time), six catalog Python tests (0.305 seconds), nine formatting Python tests (0.015 seconds) and formatting verification passed. These checks cover shared identity, missing results, fixture invalidation, requested-name batching, wire fields, clone and character rollback, courier rejection, NPC placement and asteroid persistence. No optional benchmarks or full .NET suite were run. The final filters were:

```text
FullyQualifiedName=Eden.Protocol.Tests.Persistence.CatalogProviderTests.BulkLookupsShareInstancesAndCacheAbsentRecordsWithoutLoadingUnrequestedPayloads|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogGeographyTests|FullyQualifiedName=Eden.Protocol.Tests.Docking.StationDirectoryTests.NativeDirectoryIncludesRemoteStationsAndCatalogServiceMasksFromAnyPilotLocation|FullyQualifiedName=Eden.Protocol.Tests.Persistence.AgentDirectoryTests.LiveHostBuildWarmsDirectoryBeforePilotRequests|FullyQualifiedName=Eden.Protocol.Tests.Persistence.AgentDirectoryTests.SpaceLocationFallbackAndNoFactionPreserveNoneRatherThanInventingStationOrFactionIds|FullyQualifiedName=Eden.Protocol.Tests.Persistence.AgentDirectoryTests.FixtureEditsReplaceDirectoryWithoutMutatingSnapshotsAndWorldVersion45AddsPrivateAgentContacts|FullyQualifiedName=Eden.Protocol.Tests.Persistence.HomeStationTests.TravelNeverChangesSavedHomeAndPaidSelectionsPersistIndependentlyOfTheActiveShip|FullyQualifiedName=Eden.Protocol.Tests.Persistence.JumpCloneTests.InvalidOrFailedJumpsLeaveBodiesWalletTimerAndInventoryUnchanged|FullyQualifiedName=Eden.Protocol.Tests.Combat.NpcGuardTests.EmpireSystemsHaveThreeGateGuardsAndTwoStationGuards|FullyQualifiedName=Eden.Protocol.Tests.Mining.AsteroidFieldTests.CatalogCountsCreateOnePersistentFieldAcrossConcurrentLoadsAndRestarts|FullyQualifiedName=Eden.Protocol.Tests.Persistence.CharacterCreationTests.FailureAfterShipInsertRollsBackEntireCreation
FullyQualifiedName=Eden.Protocol.Tests.Persistence.AgentDirectoryTests.ColdDirectoryBindsNameCollectionsOnceRegardlessOfNpcCount|FullyQualifiedName=Eden.Protocol.Tests.Persistence.CourierContractTests.InvalidDestinationOverlargeShipmentsAndInsufficientCollateralLeaveUnchangedState
```

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None. Saved configuration, world-specific overrides, local administration and the final architectural guard remain subsequent milestones.

## Contents

- [Shared item facts in reference services, November 7, 2026](#shared-item-facts-in-reference-services-november-7-2026)
- [Typed geography access, November 7, 2026](#typed-geography-access-november-7-2026)
- [Combat and simulation catalog adoption, November 7, 2026](#combat-and-simulation-catalog-adoption-november-7-2026)
- [Fitting, inventory and skill catalog adoption, November 7, 2026](#fitting-inventory-and-skill-catalog-adoption-november-7-2026)
- [Industry and economic catalog adoption, November 7, 2026](#industry-and-economic-catalog-adoption-november-7-2026)
- [Shared catalog provider, November 7, 2026](#shared-catalog-provider-november-7-2026)
- [Immutable catalog collections and world namespaces, November 7, 2026](#immutable-catalog-collections-and-world-namespaces-november-7-2026)
- [Complete typed catalog schemas, November 7, 2026](#complete-typed-catalog-schemas-november-7-2026)
- [Build 3662168 game catalog](#build-3662168-game-catalog)

## Shared item facts in reference services, November 7, 2026

Ammunition magazines, fleet assembly/recovery, market supply, contracts, loot, redemption, corporation identity/membership, wallet/billing definitions and resident loading now reuse shared item/attribute inputs and generated typed source records. Repeated source JSON decoding and full item-table membership reads are removed from these paths. NPC corporation name comparisons retain ASCII NOCASE semantics. Catalog source-key ordering remains inside the access adapter so development-market seed identities retain their legacy allocation order; institutional offers remain ordered by type ID.

Repeated corvette recovery exposed an existing nested pilot-snapshot transaction. `SqliteWorld` now offers an internal snapshot reader requiring the caller's existing transaction; the repeated recovery return uses it. Ordinary snapshot calls still own their transaction, including rollback for a missing pilot. A loot fixture had the same setup error and now captures the pilot ID before its write transaction; existing assertions are unchanged. Neither correction changes asset, money or settlement rules.

**Automated validation:** the exact corvette-recovery regression passed after the snapshot correction. The exact loot-persistence and institutional-supply methods also passed. Final tool/solution restore, warning-free build (5.43 seconds), eight targeted tests (5.43 seconds including runner overhead), both Python policy suites and formatting verification passed. The final filter was `FullyQualifiedName=Eden.Protocol.Tests.Persistence.CorvetteRecoveryTests.RecoveryAtZeroIskBoardsAnEquippedCorvetteAndPreservesThePreviousShip|FullyQualifiedName=Eden.Protocol.Tests.Ammunition.AmmunitionTests.MarketMagazineReloadAndUnloadingPreserveRealRoundsAndRestartDeadlines|FullyQualifiedName=Eden.Protocol.Tests.Industry.StarterProductionTests.InstitutionalSupplySellsOnlyCatalogBlueprintsAndSkillbooksAndSkillsCanBeInjected|FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.PlayerCorporationTests.DuplicateNamesTickersAndRepeatedCreationCannotChargeOrMoveEitherPilot|FullyQualifiedName=Eden.Protocol.Tests.Persistence.ContractTests.BuyingRequestedItemsConsumesMultipleStacksAndPaysOnlyTheReservedReward|FullyQualifiedName=Eden.Protocol.Tests.Persistence.ContractTests.FailedCreationAndAcceptanceRollBackEveryAssetWalletLedgerAndFeedChange|FullyQualifiedName=Eden.Protocol.Tests.Loot.WreckTests.CatalogWreckAndItsSingleLootStackSurviveRestartAndKeepTheKillersRights|FullyQualifiedName=Eden.Protocol.Tests.Loot.WreckTests.CapacityFailurePreservesContentsAndAnExactFittingPartialQuantitySucceeds`. The earlier eight-case attempt was stopped on the loot fixture's inherited nested read and is not counted as completed validation. Optional benchmarks, broad cohort sweeps and the full .NET suite were not run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None for these catalog-access and transaction-read corrections. Remaining geographic/reference queries, configuration revisions and local administration are still pending.

## Typed geography access, November 7, 2026

Shared immutable geography access now covers systems, station/region membership, gates and destination systems, constellation/region identity, station names and celestial records. Celestials load by ID or system through the bounded cache; the complete location table is not preloaded. Individual lookups and system pages share record instances, including cached absences. Writable fixture invalidation retires both paths together while earlier snapshots remain unchanged.

Static scene construction, bookmark destination resolution, GM translocation and station undock metadata use typed shared inputs. Static scene definitions and locator profiles are cached per source generation. World-specific asteroid state is appended through its existing world reader, preserving depletion and renewal ownership. Coordinates, radius fallback, gate destinations, native location types, missing-location rejection and restart persistence retain their existing behavior. Remaining reference consumers migrate in subsequent slices; this is not a claim that all feature adoption is finished.

**Automated validation:** the exact `CatalogGeographyTests.GeographySnapshotsShareIdentityAndCacheMissingLocationsAcrossOperations` regression passed. Final tool/solution restore, warning-free build (2.75 seconds), 17 focused tests (9.42 seconds including runner overhead), six catalog Python tests (0.283 seconds), nine formatting policy tests (0.018 seconds) and formatting verification passed. The filter was `FullyQualifiedName~CatalogGeographyTests|FullyQualifiedName=Eden.Protocol.Tests.Persistence.PilotBookmarksTests.StaticMapDestinationsRetainTheirNativeTypeAndLocation|FullyQualifiedName=Eden.Protocol.Tests.Flight.TranslocationTests.CatalogDestinationsMoveTheSameHullAndPreserveContentsWalletHomeAndRestartState|FullyQualifiedName=Eden.Protocol.Tests.Flight.StationUndockTests.AirUndockSnapshotAndImmediateWarpKeepTheNativeLaunchMotionAndPersistArrival`. Coverage includes shared/absent location snapshots, fixture invalidation, native bookmark type identity, translocation persistence and undock motion. Optional benchmarks, broad cohort sweeps and the full .NET suite were not run, following the revised instruction to keep validation focused.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None for this access migration.

## Combat and simulation catalog adoption, November 7, 2026

Weapons, ammunition, repair, propulsion, mining, drones and NPC readers now use shared typed catalog inputs. Item metadata and required attributes come from immutable definitions; generated source keys replace raw row lookup/JSON decoding in these features. A shared typed-rule adapter caches canonical item/group support decisions, including rejections. Explicit probes with another group retain their original validation path. All existing cohort restrictions, supported effects, native operation identifiers and mechanical formulas remain unchanged; imported data does not automatically enable content.

NPC hull profiles use immutable item metadata, attribute maps and electronic-warfare lists rather than cached mutable EF entities. Pirate spawn definitions and faction/hull pools, convoy and guard definitions, mining owners and mining hulls share the provider's bounded derived cache. The old per-service/profile dictionaries and lazy aggregate copies are removed. Guard definitions retain separate faction identities in their shared cache registrations. Lazy collection entries account for their estimated size in the shared budget. NPC corporation identity/name metadata is a small pinned core index. Fixture writes invalidate derived profiles; older immutable snapshots remain unchanged. The live world still owns movement, health, aggression, repairs, mining cargo, resident membership and checkpoint projection.

The mining-owner component reader now consumes the generated space-component map and named variants; the duplicate partial JSON storage models are removed. Source numeric/key distinctions remain intact. Geographic obstacle queries still belong to the later reference-data slice, but use shared item physics. Existing concurrent remote-repair behavior is included in affected validation; this slice does not change its transaction or scheduling owners.

The affected run also exposed an existing offline-missile contact lock. The same exact regression failed in the preceding verified build. Missile mutation now requests live-only presence and reads offline contacts from its already-loaded transactional pilot/logoff state, avoiding a second pilot/fitting transaction. Automatic retaliation validates and loads the candidate before contact lookup; a new online/offline theory verifies target choice and expired hostility rejection. Existing observer presence, damage application and PvP deadline rules are retained. See [offline missile contact reads](combat.md#offline-missile-contact-reads-november-7-2026).

Matched Debug replays compare the preceding verified `1a0af35` fitting binaries with this milestone's final code, using disabled tiered compilation and thirty measured frames. All six replays retain zero SQL commands, connection opens and fitting calculations in warmed full frames and isolated probes. They pass checkpoint reopen and no-frame-projection assertions. Reports are in ignored `artifacts/catalog-combat-final/performance/{baseline,shared-combat}`.

| Workload | Fixture setup ms, baseline / shared | Frame median ms, baseline / shared | Frame p95 ms, baseline / shared | Process working set MiB, baseline / shared |
| --- | ---: | ---: | ---: | ---: |
| One player, empty system | 3,950.60 / 3,941.97 | 0.1430 / 0.1519 | 0.2650 / 0.2893 | 233.11 / 233.68 |
| Two players, eight idle NPCs | 4,042.97 / 4,005.52 | 0.3816 / 0.3809 | 0.7188 / 0.6919 | 234.48 / 236.43 |
| Ten players, one fighting NPC | 4,597.83 / 4,567.60 | 2.6987 / 2.7822 | 4.1530 / 4.3398 | 238.27 / 238.15 |

Median checkpoint capture / detached projection / file-writing times (ms) were 1.867 / 1.089 / 10.870 versus 1.841 / 1.112 / 10.972 for the empty case (one sample each); 0.262 / 1.473 / 9.152 versus 0.267 / 1.730 / 8.841 for the eight-NPC case (three samples each); and 0.311 / 2.691 / 9.896 versus 0.353 / 2.679 / 9.678 for the ten-player case (four samples each). Fixture setup is not standalone catalog startup. Small checkpoint samples, synthetic workloads and ordinary timing noise limit these comparisons; no overall frame-speed improvement is claimed. Combat encoding averaged 35,533.40 versus 35,563.23 bytes per frame, so these replays are not byte-for-byte protocol proofs. Expected native replies, effects, notifications and persistence are covered by the affected behavioral tests.

A read-only installed-catalog profile, after warming EF metadata, preloaded 125,681 records and 53,299 item definitions in 1,327.93 ms. Retained managed memory increased by 70,108,296 bytes (66.86 MiB), compared with the previous recorded core measurement of 66.72 MiB; the core now includes 283 NPC corporation identities/names. Working set increased by 92,844,032 bytes (88.54 MiB). The same sixty source lookups took 132.28 ms / sixty commands / sixty opens directly and 0.73 ms / zero commands / zero opens through shared definitions. The lazy-cache estimate remained within its configured 64 MiB budget. Core retained memory is a separate measurement from process working set and does not materialize every dataset or NPC profile.

**Automated validation:** exact shared/missing-NPC-profile, fixture-invalidation and mining-roster methods passed. The offline-missile regression failed in the previous verified build and passed after correction; all 27 pilot-missile tests then passed in 21.64 seconds, including online/offline automatic-retaliation variants. Final tool/solution restore, warning-free build (2.95 seconds), 1,561 affected tests (11 minutes 36 seconds; 698.59 seconds including runner overhead), six catalog Python tests (0.334 seconds), nine formatting policy tests (0.026 seconds), formatting verification, six matched session/checkpoint replays and the read-only installed-catalog profile passed. The full .NET suite was not run.

The first broad combat run was stopped when it exposed the inherited offline-contact lock. A subsequent run was canceled without accepting results while completing the automatic-target regression and final guard/station metadata migration. Neither interrupted run counts as completed validation. The final affected filter was:

`FullyQualifiedName~Eden.Protocol.Tests.Ammunition.AmmunitionTests|FullyQualifiedName~Eden.Protocol.Tests.Ammunition.CapacitorBoosterTests|FullyQualifiedName~Eden.Protocol.Tests.Ammunition.CapacitorBoosterTierTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.CombatContributionTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.CombatDamageTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.CombatDroneTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.CrimewatchTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.DroneRecoveryTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.DroneSynchronizationTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.EnergyTierTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.FittingSnapshotTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.HybridTierTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.InsuranceLossTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.LiveCombatObjectTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.LiveDroneRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.LiveSimulationTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.MissileCombatTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.MissileFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.MissileFlightTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.MissileRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcAggressionTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcCatalogSharingTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcCombatTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcConvoyTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcEncounterTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcEwarTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcGuardTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcMissileTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcOrbitTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcPopulationTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcPursuitTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcSceneUpdateTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.PilotCombatTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.PilotHealthTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.PilotMissileTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.PilotTurretTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.PlayerEwarTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.PlayerFrameWorkTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.ProjectileTierTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.RegionalNpcTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.RemoteRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.ResidentCombatMonitoringTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.ResidentDroneTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.ResidentFitFleetTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.ResidentFitTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.ShipSafetyTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.WeaponBankTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~Eden.Protocol.Tests.Mining.AsteroidFieldTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTierTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.NpcMiningTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogFittingReadTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogProviderTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ModuleFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PassiveFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ShipRigTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SupportModuleTests|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.AfterburnerTierTests|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.MicrowarpdriveTests|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.PropulsionTests|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.TackleTests|FullyQualifiedName~Eden.Protocol.Tests.Repair.ArmorRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Repair.HardenerTests|FullyQualifiedName~Eden.Protocol.Tests.Repair.HullRepairTests|FullyQualifiedName~Eden.Protocol.Tests.Repair.RepairTests|FullyQualifiedName~Eden.Protocol.Tests.Repair.RepairTierTests|FullyQualifiedName~Eden.Protocol.Tests.Repair.ShieldBoostTests|FullyQualifiedName~Eden.Protocol.Tests.Repair.ShieldBoosterTierTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.ShipCollisionTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.CollisionIndexTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.FlightBoundaryTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.OrbitTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.StationUndockTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.FlightSessionTests`


**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None for this catalog-access migration. Geographic/reference adoption, configuration revisions and local administration remain subsequent milestones.

## Fitting, inventory and skill catalog adoption, November 7, 2026

Fitting, inventory and skill operations now obtain typed catalog inputs through the shared provider. Module eligibility, default effects, effect sets, passive/hull/rig/script modifiers and hull bonus skills have immutable derived definitions in the same bounded cache as lazy source records. Missing module definitions are cached too. Effect-definition lists retain source insertion order after repeated-ID removal, preserving assignment-modifier evaluation order. The old operation-local item/attribute dictionaries are removed. Generated keys replace string-encoded source lookups, and the provider owns source decoding. Small achievement and school-map datasets use typed indexed snapshots. Existing hull/item eligibility checks, unsupported-effect rejections, packaged volumes, training calculations and native replies remain in their existing rule owners.

Writable fixtures and import contexts use typed uncached reads; disposal invalidates the shared generation and existing resident fit caches. Tests cover a warmed fitting profile changing after a source edit. Personal fitted graphs remain keyed by committed world revisions, including pending/rolled-back isolation and cooldown freshness. The per-operation connection remains for reference/combat readers that have not yet migrated. World transactions, checkpoints and saved model mappings are unchanged. Native effect operations and build-specific support checks remain explicit rules; typing a source record does not enable it.

Matched Debug replays use the preceding verified `eefa183` adoption binaries and this milestone's final code, disabled tiered compilation and thirty measured frames. Reports are in ignored `artifacts/catalog-fitting/performance/{baseline,shared-fitting}`. Both builds retain zero commands, connection opens and fitting rebuilds in every warmed full frame and the isolated warmed probes; checkpoint reopen and no-frame-projection assertions pass. Fixture setup includes EF startup and world preparation, not just catalog loading.

| Workload | Fixture setup ms, baseline / shared | Frame median ms, baseline / shared | Frame p95 ms, baseline / shared | Process working set MiB, baseline / shared |
| --- | ---: | ---: | ---: | ---: |
| One player, empty system | 6,144.66 / 6,284.29 | 0.5014 / 0.4365 | 3.4479 / 0.6170 | 220.19 / 222.07 |
| Two players, eight idle NPCs | 6,322.79 / 6,388.23 | 1.0889 / 1.1014 | 1.6477 / 2.0497 | 221.09 / 222.53 |
| Ten players, one fighting NPC | 7,418.84 / 7,526.14 | 8.6422 / 8.7019 | 10.7627 / 10.5879 | 222.59 / 222.53 |

Median checkpoint capture / detached projection / file-writing times (ms) were 3.504 / 2.096 / 16.265 versus 3.630 / 1.897 / 13.181 for the empty case (one sample each); 0.514 / 2.834 / 11.840 versus 0.655 / 3.067 / 13.212 for the eight-NPC case (three samples each); and 0.660 / 6.175 / 13.210 versus 0.511 / 6.016 / 12.293 for the ten-player case (four samples each). Small checkpoint samples, synthetic fixtures and ordinary timing noise limit these comparisons. Working set is not a retained-heap measurement, and these runs do not establish full installed-catalog memory or native-client behavior. No overall frame-speed improvement is claimed.

**Automated validation:** exact methods covered shared and missing fitting definitions, writable invalidation, preserved effect order and inventory transaction primitives. Tool/solution restore and a warning-free build passed. The broad affected run passed 1,786 tests in 18 minutes 40 seconds (1,122.83 seconds including runner overhead; build 5.77 seconds), using the filter below. It covers the adoption code before the final source-order correction. After that correction, another tool/solution restore, warning-free build (11.37 seconds) and 72 immediate-dependency tests passed in 41.53 seconds, using `FullyQualifiedName~CatalogFittingReadTests|FullyQualifiedName~PassiveFittingTests|FullyQualifiedName~ShipRigTests|FullyQualifiedName~SupportModuleTests`. The new ordering regression first reproduced the reordered IDs and then passed with the fix. Six catalog Python tests (0.269 seconds), nine formatting policy tests (0.019 seconds), formatting verification and all six matched session/checkpoint replays passed. The full .NET suite was not run.

The first broad run was stopped after an inventory fixture attempted a pilot lookup inside its already-open write transaction. The identical exact test reproduced the lock in the previous verified build. Reading the pilot before that transaction corrects the test arrangement; all existing inventory assertions are unchanged and pass. The interrupted run is not counted as completed validation.

Broad affected filter:

`FullyQualifiedName~CatalogProviderTests|FullyQualifiedName~CatalogFittingReadTests|FullyQualifiedName~PilotFittingTests|FullyQualifiedName~ModuleFittingTests|FullyQualifiedName~PassiveFittingTests|FullyQualifiedName~PassiveTierTests|FullyQualifiedName~ShipRigTests|FullyQualifiedName~RigRulesTests|FullyQualifiedName~SavedFittingsTests|FullyQualifiedName~HullHoldTests|FullyQualifiedName~TechOneHullTests|FullyQualifiedName~SmallHull|FullyQualifiedName~CombatHull|FullyQualifiedName~UtilityHull|FullyQualifiedName~PilotInventoryTests|FullyQualifiedName~InventoryOwnershipTests|FullyQualifiedName~InventoryStackSplitTests|FullyQualifiedName~InventoryPersistenceTests|FullyQualifiedName~ShipInventoryRulesTests|FullyQualifiedName~ProductionInventoryTests|FullyQualifiedName~PilotTrainingTests|FullyQualifiedName~TrainingRulesTests|FullyQualifiedName~PilotSkillBookTests|FullyQualifiedName~SkillInjector|FullyQualifiedName~SkillExtraction|FullyQualifiedName~FreeSkillPoint|FullyQualifiedName~Implant|FullyQualifiedName~Booster|FullyQualifiedName~JumpClone|FullyQualifiedName~HomeStation|FullyQualifiedName~TaskTracking|FullyQualifiedName~CharacterCreationTests|FullyQualifiedName~CharacterSheetTests|FullyQualifiedName~FittingSnapshotTests|FullyQualifiedName~SlowCallReplayTests|FullyQualifiedName~SupportModuleTests|FullyQualifiedName~PropulsionTests|FullyQualifiedName~RemoteRepairTests|FullyQualifiedName~Hosting`


**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None for this catalog-access migration. Combat/reference adoption, configuration revisions and local administration remain subsequent milestones.

## Industry and economic catalog adoption, November 7, 2026

Industry, insurance, ore reprocessing and economic-price setup now use the shared catalog boundary for their catalog inputs. Immutable station/system indexes supply facility location, ownership and region membership. Manufacturing recipes and attributes are shared definitions; installation still validates ownership, skills, quoted materials/time/cost, blueprint availability and supported products inside the existing world transaction. Saved jobs, inventory changes, money movements, cancellation and delivery retain their existing owners.

`content-support-3662168.json` separates the enabled manufacturing hull/utility sets from implemented module/ship mechanics. Its defaults preserve Merlin, Venture, Badger, Damage Control I and Expanded Cargohold I alongside the existing module/ammunition cohorts. Material-valued insurance has a separate explicit policy set with the same historical three hulls; it discovers their recipes through product-to-blueprint relationships instead of a hand-written hull/blueprint switch. Missing or ambiguous replacement recipes produce no material-based insurance value. Named item/blueprint IDs used only by tests now belong to test fixtures rather than Gameplay.

`CatalogLifetime` retains the latest catalog generation for each active host, including replacement generations after sanctioned fixture writes. This closes a gap in which direct service calls could lose their shared provider between garbage collections. Source registrations become weak again after the final host releases them. Core preload now includes the small station/system indexes; it still leaves the large celestial/localization datasets on demand.

The updated read-only catalog profile, after EF warmup, preloaded 125,398 records in 1,633.32 ms with a 69,964,672-byte managed-memory increase (66.72 MiB). The same 60 source lookups took 158.58 ms / 60 commands / 60 connections through direct readers and 1.79 ms / zero commands / zero connections through warmed shared readers. These measurements establish catalog behavior only, not a whole-gameplay frame improvement.

**Automated validation:** the exact `EconomicLifecycleTests.ReplacementInsuranceUsesTheCatalogProductRelationshipAfterABlueprintKeyChanges` regression passed, as did the host-retention/GC regression. Tool/solution restore, warning-free isolated build (22.09 seconds), 126 affected tests (10 minutes 32 seconds), six catalog Python tests, nine formatting policy tests and formatting verification passed. The final filter was `FullyQualifiedName~Eden.Protocol.Tests.Industry|FullyQualifiedName~Eden.Protocol.Tests.Economy.EconomicLifecycleTests|FullyQualifiedName~Eden.Protocol.Tests.Reprocessing|FullyQualifiedName~Eden.Protocol.Tests.Persistence.Insurance|FullyQualifiedName~Eden.Protocol.Tests.Combat.InsuranceLossTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.InsuranceServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogProviderTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, using isolated output under `artifacts/catalog-adoption`. This includes mine/refine/manufacture/trade/loss/replacement cycles for all three historical starter hulls and persistence/rejection cases. An earlier adoption run was deliberately interrupted after 111 completed tests when lifetime corrections were made; it is not counted as a completed validation. An overlapping intermediate build hit test-held file locks; isolated build/test output resolved that failure. The full .NET suite was not run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None for this catalog-input migration. Native rendering and gameplay feel remain unverified. Fitting/ship/skill adoption, combat/resource adoption, remaining reference-data consumers, saved overrides and the local editor remain subsequent milestones.

Before publication, remote `main` advanced to `298f917` with slow-call fitting-snapshot and shared-connection fixes. The adoption commit was rebased onto that revision, preserving both documentation records and the incoming catalog invalidation/scope behavior. A warning-free isolated integration build (4.77 seconds) and 43 overlapping tests (approximately 3 seconds) passed with filter `FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogProviderTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogFittingReadTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~Eden.Protocol.Tests.Combat.FittingSnapshotTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.SlowCallReplayTests`. The successful 126-test adoption run covers the pre-rebase adoption changes; the 43-test integration run covers the merged catalog/scope/fitting boundaries.

## Shared catalog provider, November 7, 2026

`CatalogProvider` supplies generated typed source lookup, stable source-key paging, shared item/group/product indexes, immutable attributes, effects and required skills. Concurrent requests share in-flight loads and completed definitions, including missing results. Core item metadata, client types and manufacturing blueprint relationships are pinned at startup; other records use a cache with a default **64 MiB estimated-size limit**. Pinned definitions are additional to that limit. Estimates describe retained payload cost rather than an exact process-RAM quota. Paging is capped at 500 rows. Cache and generation diagnostics are available through typed properties.

Catalog identity combines canonical path, pinned build and ordered source provenance fingerprints. A scoped operation captures one provider generation. Sanctioned fixture/tooling writes invalidate future resolution; a captured generation retains immutable values and refuses uncached reads after invalidation. Unexpected installed-file replacement requires a server restart. Separate catalog paths remain isolated. The provider accepts generated source objects only, avoiding an alternate decoder under an existing dataset/cache key. Saved-world overrides are not part of the shared base cache and remain a subsequent milestone.

**Read-only full-catalog profile:** after warming EF metadata, core preload took **1,000.85 ms** for **53,299 item definitions** and **111,698 pinned records**. Retained managed memory increased by **67,191,512 bytes** (64.08 MiB); working set increased by **85,553,152 bytes** (81.59 MiB). These are one local measurement, not a fixed memory requirement. For the same 60 lookups (20 cycles over type IDs 601, 3638 and 3651), direct readers took **127.80 ms / 60 SQL commands / 60 connections**; warmed shared readers took **0.73 ms / zero SQL commands / zero connections**. Gameplay frame and checkpoint improvements are not claimed before feature adoption.

**Automated validation:** the exact `CatalogProviderTests.ConcurrentReadersShareDefinitionsAndWarmReadsPerformNoSql` method passed. Final tool/solution restore, warning-free build (0.93 seconds), 46 focused tests (6.19 seconds plus 1.79 seconds build), six catalog Python tests, nine formatting policy tests and formatting verification passed. The focused filter was `FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogProviderTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogSchemaTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests`. Coverage includes concurrent first loads, warmed SQL/connection/fitting counts, negative caching, cache bounds, source paging, namespace/DI ownership, isolated source files, writable invalidation and product indexes. The full .NET suite was not run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None for this infrastructure milestone. Feature migration, saved configuration/overrides and the local editor remain subsequent milestones.

## Immutable catalog collections and world namespaces, November 7, 2026

Catalog payload arrays and maps now use immutable collections, including nested values and union alternatives. Nullable collection consumers explicitly unwrap validated present values; the existing rejection and missing-value behavior is retained. This prepares definitions for shared caching without allowing one caller to mutate another caller's inputs. Catalog payloads remain under `Eden.Data.Catalog`; all saved-world models and the launcher credential projection are grouped under `Eden.Data.World.<Feature>` and `src/Eden.Data/World`.

**Automated validation:** the exact `CatalogSchemaTests.ParsedCatalogCollectionsCannotBeMutatedThroughAnotherReference` method passed. Tool/solution restore, warning-free build (2.94 seconds), 435 affected tests (94.79 seconds plus 1.11 seconds build), six catalog Python tests, nine formatting policy tests and formatting verification passed. The focused filter was `FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogSchemaTests|FullyQualifiedName~Eden.Protocol.Tests.Fixtures.TestCatalogTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogFittingReadTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.StationUndockTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ImplantTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.JumpCloneTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotTrainingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.BoosterTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.ContractTests|FullyQualifiedName~Eden.Protocol.Tests.Industry.IndustryTests|FullyQualifiedName~Eden.Protocol.Tests.Reprocessing.ReprocessingTests|FullyQualifiedName~Eden.Protocol.Tests.Repair.HardenerTests|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.PropulsionTests`. Full-catalog key/payload verification passed in 17.03 seconds, and the 146 persisted entity mappings still match the original baseline after accounting for CLR namespace changes. The full .NET suite was not run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None for model organization and collection immutability. Shared runtime caching remains the next catalog milestone.

## Complete typed catalog schemas, November 7, 2026

The generator now emits typed keys and payloads for all 442 pinned datasets into `Eden.Data`, including 522 payload classes and 27 named union types for heterogeneous values. Numeric union converters select an exact Int64 representation before floating-point. Map promotion merges earlier observations instead of discarding their types. Known record types reject unknown fields. Fields or datasets that are entirely empty/null in this exact source inventory use `CatalogAbsent`: the marker rejects non-null invented payloads rather than guessing an unobserved structure. The original source JSON remains intact, including missing versus explicit null fields.

The [generated schema report](../../src/Eden.Data/Catalog/CatalogSchema.g.json) covers all 4,913,627 records with source URI/hash, typed keys, value shape and explicitly declared relationships. Relationship paths are checked against inferred schemas during generation; no relationship is inferred solely from an ID-like name. `--verify-catalog` checks descriptor provenance/counts and deserializes every original key and payload through its typed mapping. Runtime behavior, wire shapes and enabled content are unchanged; no new Blue/transport/Destiny implementation is introduced.

Regenerate using `python tools/catalog/generate_models.py "$env:LOCALAPPDATA/Eden/catalog.sqlite" src/Eden.World/Catalog/CatalogData.g.cs --models-output src/Eden.Data/Catalog/CatalogModels.g.cs`. Models and the schema report are emitted together. Optional `--schema-output` selects a report destination; `--schema-cache` reuses observed shapes only when dataset provenance/counts match. Empty markers describe the pinned corpus, not a promise to accept populated fields from a future build. The [runtime inventory](../catalog-runtime-audit.json) records remaining direct reads and content decisions for the later migration milestones; it is an inventory, not an instruction to remove protocol identifiers or gameplay rules.

**Automated validation:** all 442 datasets and 4,913,627 keys/payloads passed strict full-catalog verification in 27.70 seconds. Warning-free build, 309 affected .NET tests (47.70 seconds plus 2.06 seconds build), six catalog Python tests, nine formatting Python tests and formatting verification passed. The .NET filter was `FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogSchemaTests|FullyQualifiedName~Eden.Protocol.Tests.Fixtures.TestCatalogTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogFittingReadTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.StationUndockTests|FullyQualifiedName~Eden.Protocol.Tests.Industry.IndustryTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.BoosterTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, following the exact `CatalogSchemaTests.MixedCatalogValuesRoundTripWithoutLosingIntegerPrecision` method filter. A subsequent metadata-only relationship addition is covered by another focused `CatalogSchemaTests` run. The full .NET suite was not run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None for this schema-only change. Shared runtime access, feature adoption, saved settings and the graphical editor remain subsequent milestones.

## Build 3662168 game catalog

The import inventory contains **4,913,627 source records across 442 datasets and supporting indexes, schemas, and metadata entries**. The total includes both representations when the client and export describe the same object. The universe projection includes 114 regions, 1,184 constellations, 8,490 systems, 5,210 NPC stations, and 53,299 item types.

| Source family | Entries | Records |
| --- | ---: | ---: |
| CCP JSON Lines export, including build metadata | 102 | 676,965 |
| Client definitions, localization, and loose game-data files | 211 | 3,244,505 |
| Client cache indexes | 14 | 55,478 |
| Client map database | 2 | 481,069 |
| Regional planet attribute files | 97 | 409,423 |
| External FSD schema descriptors | 6 | 6 |
| Exoplanet sample light curves | 10 | 46,181 |

Setup verifies the archive and client resource index against pinned SHA-256 digests. It resolves indexed files from the local cache, checks their content hashes, and uses the staged client's loaders for binary definitions. The [source inventory](../../tools/catalog/build-3662168.json) records the source, content hash, row count, and ordered key digest for every catalog entry. Models, textures, audio, navigation meshes, and other engine assets remain in the staged installation.

`SourceDataset` identifies each source inside the catalog. `SourceOverlap` counts matching record keys for paired datasets. `SourceDifference` identifies the keys and shared fields with different values. Both representations are available from `SourceRecord`. Client values supply positions, item physics, and gate destinations for gameplay. The export also supplies data absent from the client.

`CatalogDbContext` maps the universe and item relationships and exposes typed views of the decoded datasets. For example, an importer or server service can read a blueprint's manufacturing materials with the following query.

```csharp
using CatalogDbContext catalog = new(catalogPath);
var blueprint = CatalogData.Sde.Blueprints.Get(catalog, 681);
var materials = blueprint.Activities?.Manufacturing?.Materials;
```

The source models are generated from the pinned record shapes. Scalar fields, arrays, nested objects, and language variants retain their types. Heterogeneous source fields use `JsonElement`. To reproduce the model file after verifying the catalog, run `python tools/catalog/generate_models.py "$env:LOCALAPPDATA\Eden\catalog.sqlite" src/Eden.World/Catalog/CatalogData.g.cs` from the repository root.

World schema version 6 stores each owned ship's catalog type and home station by ID. Opening the save verifies its ship types, stations, and pilot corporations. The protocol receives a pilot snapshot with flight and hull attributes, the station designation, and the saved location. The host creates a short-lived EF context for each save operation.

### Catalog acceptance, November 2, 2026

**Automated checks.** Restore, build, and formatting verification passed with zero build warnings or errors. All 41 .NET tests and all three catalog setup tests passed. The documented setup command built and activated the local catalog after its verifier read all 4,913,627 records through their typed mappings.

**Live client.** Eden Pilot and Eden Wing each saw the other Ibis in Overview. Pilot docked at the Caldari Navy Assembly Plant, where Inventory showed **Ibis (Ibis)** with 125 m³ capacity. After undocking, Overview showed the station at 453 m. The maintainer confirmed the final restart check with Pilot docked and Wing in space.
