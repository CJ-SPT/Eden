# Compatibility and route audits

[Documentation](../README.md) / [Protocol index](../protocol.md)

RPC inventory, placeholder routes, localization settings and native rejection dialogs.

These records preserve milestone evidence and historical observations. Dates, schema versions, test results and live acceptance apply to the recorded change; they do not establish acceptance of later changes.

## Contents

- [Native client diagnostics](#native-client-diagnostics)
- [Opt-in HUD settings diagnostics](#opt-in-hud-settings-diagnostics)
- [Opt-in Information Gathering diagnostics](#opt-in-information-gathering-diagnostics)
- [Cluster, character and station route ownership](#cluster-character-and-station-route-ownership)
- [Standalone cluster connection and location reads](#standalone-cluster-connection-and-location-reads)
- [Standalone connection address policy](#standalone-connection-address-policy)
- [Standalone load benchmark](#standalone-load-benchmark)
- [Additional hosted MachoNet routes](#additional-hosted-machonet-routes)
- [Hosted petitions, player reports and client diagnostics](#hosted-petitions-player-reports-and-client-diagnostics)
- [Hosted catalog, reward and staff routes](#hosted-catalog-reward-and-staff-routes)
- [Hosted inspection, scanning and cosmetics routes](#hosted-inspection-scanning-and-cosmetics-routes)
- [Grouped login, QA presentation and tower sentries](#grouped-login-qa-presentation-and-tower-sentries)
- [Battery control, customs recovery and host diagnostics](#battery-control-customs-recovery-and-host-diagnostics)
- [Warpath enrollment, silo storage and dungeon playtests](#warpath-enrollment-silo-storage-and-dungeon-playtests)
- [QA graph execution and Abyssal spawn reports](#qa-graph-execution-and-abyssal-spawn-reports)
- [Abyssal geometry authoring and assembly taxes](#abyssal-geometry-authoring-and-assembly-taxes)
- [Mining fleet clusters and landmark observation](#mining-fleet-clusters-and-landmark-observation)
- [Native QA map onboarding messages](#native-qa-map-onboarding-messages)
- [Legacy directory, sovereignty and account reads](#legacy-directory-sovereignty-and-account-reads)
- [Fleet, facility and QA state reads](#fleet-facility-and-qa-state-reads)
- [Routes backed by existing Eden operations](#routes-backed-by-existing-eden-operations)
- [Pinned client route recognition, November 29, 2026](#pinned-client-route-recognition-november-29-2026)
- [Faction warfare map zone information, November 29, 2026](#faction-warfare-map-zone-information-november-29-2026)
- [Corporation goal creation and persistence, November 29, 2026](#corporation-goal-creation-and-persistence-november-29-2026)
- [Pirate suppression threshold reads, November 29, 2026](#pirate-suppression-threshold-reads-november-29-2026)
- [Structure paintwork solar-system read, November 29, 2026](#structure-paintwork-solar-system-read-november-29-2026)
- [Restricted stargate system list, November 29, 2026](#restricted-stargate-system-list-november-29-2026)
- [Ping service keepalive reply, November 29, 2026](#ping-service-keepalive-reply-november-29-2026)
- [Module, fitting and combat audit](#module-fitting-and-combat-audit)
- [Third emulator bug audit](#third-emulator-bug-audit)
- [Second emulator bug audit](#second-emulator-bug-audit)
- [Emulator bug audit](#emulator-bug-audit)
- [EVE.js comparison for account and station clone reads](#evejs-comparison-for-account-and-station-clone-reads)
- [EVE.js comparison for map, character and dungeon routes](#evejs-comparison-for-map-character-and-dungeon-routes)
- [In-game text for routine rejections](#in-game-text-for-routine-rejections)
- [Client RPC backlog inventory (November 5, 2026)](#client-rpc-backlog-inventory-november-5-2026)
- [Localization QA wrap compatibility (November 5, 2026)](#localization-qa-wrap-compatibility-november-5-2026)
- [Console logging cleanup (November 5, 2026)](#console-logging-cleanup-november-5-2026)
- [Placeholder route implementation (November 4, 2026)](#placeholder-route-implementation-november-4-2026)
- [Gameplay rejection dialogs, November 2, 2026](#gameplay-rejection-dialogs-november-2-2026)

## Native client diagnostics

| Pinned route | Hosted behavior |
| --- | --- |
| `eventLog.LogClientEvent` | Records the event category, name and field count in verbose host diagnostics. |
| `eventLog.LogClientStats` | Reads normal and `isShutdown` batches and logs the report and crash counts plus mean and peak frame times from recognized statistics rows. |
| `eventLog.LogPlayerRequestedDisconnect` | Records one exit intent per connection before or after pilot selection. Transport closure still owns cleanup. |
| `clientStatLogger.LogString` | Logs capped single-line jump and ballpark diagnostics for the selected pilot. |
| `charMgr.SetActivityStatus` | Records the selected connection's Active or Away state and last-interaction FILETIME. State transitions appear in verbose diagnostics. |
| `alert.BeanCount`, `SendClientStackTraceAlert` | Returns a native `(None, None)` for a new signature, then returns the registered error ID and batch mode `B`. |
| `alert.BeanDelivery`, `GroupBeanDelivery`, `GetLogModeForError` | Applies aggregate occurrences to known IDs, summarizes detailed groups separately, and returns changed modes and the flooding list in the native tuple. |

Successful telemetry writes return Python `None`. Session and pilot identifiers come from the authenticated connection.
Host output uses `EDEN_VERBOSE_LOGGING=1`. Event field values, crash bodies, full traces and grouped arguments stay out
of the log. Alert signatures and aggregate counts are bounded to the most recent 256 registered signatures in memory.
Detailed group payloads may arrive as dictionaries or zlib-compressed Blue dictionaries, with bounded expansion and row
counts. Group summaries are separate from occurrence totals because the client reports the same occurrences in both calls.

In pinned build **3662168**, `eve/client/script/sys/clientStatsSvc.pyj` submits normal and shutdown packages and
`eve/common/script/util/clientStatsCommon.pyj` fixes the ordered frame-time fields. The jump monitor and Michelle's
`GetBallpark` send the navigation messages. Carbon `carbon/common/script/sys/alert.pyj` controls report mode, batches and
group compression. `stdlogutils.GetStackID` supplies the signed Adler-32 signature key and the mini stack that omits locals.
`gameui.pyj` (`40274aaed925`) sends `SetActivityStatus(status=..., extraInfo=...)` from `_afk_timer_loop`.
The `appConst.pyj` states are **0** for Active and **1** for Away. The report stays on the selected connection and clears
when the pilot logs off. Server-side presence and simulation continue to follow the selected-session lifecycle.
The EVE.js **261130.2** comparison used `eventLogService.js` (`01060851b663`), `clientStatLoggerService.js`
(`72497ca9d6d3`), `alertService.js` (`fed5d1df8bd0`) and `infoGatheringMgrService.js` (`780df8aea5d8`), by SHA-256 prefix.
[Pinned archive and call sites](../client-routes/README.md) ·
[Carbon Blue Marshal.cpp, fcbf0c2e](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp) ·
[EVE University client-local logs](https://wiki.eveuniversity.org/EVE_logs)

The static inventory contains `alert.SendProxyStackTraceAlert`, whose pinned export requires `ROLE_SERVICE` and whose
caller runs in the cluster proxy branch. The native Information Gathering service uses an event registry and keyed
batches. Eden now serves a distinct [opt-in diagnostics category](#opt-in-information-gathering-diagnostics).

### Automated validation

The solution built in 71.27 seconds with zero warnings or errors. The two exact cases
`NativeClientAlertRegistersAndCountsBoundedReports` and `NativeEventLogWritesBoundedDiagnosticsAndKeepsExitIntentIdempotent`
passed in 14.63 seconds. They cover native shapes, registration and eviction, grouped limits, count validation, frame values,
single-line output and idempotent exit reporting. All 21 Python route-audit cases passed with xdis 6.3.0. Changed-file
CSharpier and documentation anchor checks passed.

A focused run of `ClientDiagnosticsTests`, the requested-disconnect and malformed-shutdown cases in `PilotServicesTests`,
`TypedCallResultTests`, and `ServerServicesTests` passed all 17 cases in 11.34 seconds. Including the full
`PilotServicesTests` class passed 52 of 53 cases in 25.11 seconds. `RoutesBoundInventoryAndOrdersFlightNotifications`
observed an extra notification before the park-bind reply. The same failure reproduced on the preceding fixed-crate
milestone's binaries in 10.22 seconds.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Opt-in HUD settings diagnostics

The launcher configuration field `ClientHudDiagnosticsAccounts` defaults to an empty array. Operators can list up to
64 distinct account IDs for participants who agree to the local diagnostics. Remove an account and restart the host
to withdraw enrollment.

Build **3662168** runs `SettingsSvc.UpdateSettingsStatistics` on initial character selection. It verifies the signed
`charMgr.GetSettingsInfo()` reply, installs the Python 2.7 function and sends its result to `charMgr.LogSettings` as one
positional argument when the dictionary has entries. Eden's fixed producer returns the native HUD settings
`showModuleTooltips` and `showEmptySlots` as booleans, using their pinned defaults of on and off respectively.
Accounts outside enrollment receive the established empty function. The handler reads the selected session's authenticated
account and requires exactly those two booleans. Successful reports return Python None.

`GET /api/admin/client-hud-diagnostics` requires the current administrator session and returns the number of reporting
accounts and counts with each option enabled. The response uses `Cache-Control: no-store`. The host keeps only the
latest accepted sample per enrolled account in memory. Samples age out after 24 hours and clear with the process.
The aggregate response carries counts only. The feature has no database, report log or external upload.

The pinned archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

| Member | SHA-256 |
| --- | --- |
| `carbonui/services/settingsSvc.pyj` | `bb8d6a55e7a24780724ba958cb5e170a9202ff783e1b181e1a7589a52bf8d99c` |
| `eve/client/script/ui/inflight/shipHud/shipUI.pyj` | `c665deb07eb3af9445f1ef303a8a89b17c69084b48960f0f4756a62ddbace341` |
| `eve/client/script/ui/inflight/shipHud/slotsContainer.pyj` | `b193edc3881b26f9d15fd7e45420397e64cb2ade0a9ea89a05f44cea8705f4d0` |

EVE.js **261130.2** `server/src/services/character/charMgrService.js:1205–1214` reads a positional settings object and
returns null. Its SHA-256 is `91e413dd9e7f019b0046f51f5b9fbaad774852d042873131d55b8200d691de29`.
EVE University describes the module HUD. The implementation follows the CPython 2.7 code object and operand order.
[Module interface](https://wiki.eveuniversity.org/Module) · [CPython 2.7.18 bytecode execution](https://github.com/python/cpython/blob/v2.7.18/Python/ceval.c)

**Automated validation.** The exact `NativeSignedSettingsReportsOnlyEnrolledHudOptionsAndExpiresTheSample` and
`ClientHudDiagnosticsExposeOnlyAggregateCountsToAdministrator` cases passed in 34.02 seconds after an 84.00-second build
with zero warnings or errors. The wire case checks the RSA signature and runs the emitted Python 2.7 instructions
through a bounded test verifier. It compares both function bodies with readable reference behavior over three mocked
settings objects. The cases also check enrollment, strict fields, retry replacement, expiry and the protected aggregate.
The affected login, character read/settings, launcher account and administration filter passed 28 of 29 cases in
51.13 seconds. The remaining login case timed out during the first handshake packet, before any settings code could run.
All six `PilotLoginTests` passed in 11.42 seconds on the serial retry. The tests used an isolated overlay of checkpoint
`5850232`. Targeted CSharpier and repository line-width checks passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Enroll a consenting test account, change a HUD option before selecting its pilot, then
check the counts in the protected administrator endpoint after session startup.

## Opt-in Information Gathering diagnostics

`ClientInformationDiagnosticsAccounts` in the launcher configuration accepts up to 64 distinct account IDs for
consenting participants. The list defaults to empty and is independent of HUD diagnostics enrollment. Remove an
account and restart the host to withdraw enrollment.

The pinned service `infoGatheringSvc` reads six fields from `infoGatheringMgr.GetStateAndConfig()`. Eden advertises its
local event `EdenSettingsStartupLatency` (**2103662168**) for enrolled accounts. The event is once per client-service run
and has no aggregation fields. The original Eden adapter times the native `SettingsSvc.UpdateSettingsStatistics` call
after the first character selection. It restores the wrapped method before invoking the original and restores the
method on session reset if the pilot never selects a character. Signed HUD settings still use their existing function
and response. A subsequent Eden login clears a stale adapter before applying the new account's enrollment.

The adapter schedules the native `LogInfoEvent` and `SendInfo` on a short-lived client task after the settings call
returns. It checks the selected client session before starting the native collector and again before sending. The
configuration leaves the native periodic worker disabled. Timing is limited to four buckets with cutoffs at
**100**, **500**, and **2,000 ms**. The client sends one keyed event row through
`infoGatheringMgr.LogInfoEventsFromClient(events)`. The native row carries its required FILETIME and the bucket in
`int_1`. Every other field is None. The server checks the authenticated selected session and the exact dictionary,
batch, row and integer shapes. It discards the client clock value after validation. Valid reports receive an empty
mapping. The account-phase configuration supports the native service startup. The selected report route returns
Carbon status **−2** for the Eden event when the account is outside enrollment.

`GET /api/admin/client-information-diagnostics` requires the current administrator session and returns the total
number of accounts with current samples and the four bucket counts. Responses use `Cache-Control: no-store`. Eden
retains the first sample from an enrolled session, replaces it when a newer session reports, and ages out samples
after 24 hours. The aggregate is process-local and the endpoint contains only counts.

The pinned **3662168** archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
Inert inspection verified the configuration fields, list-row layout, stop status and selected settings call.

| Member | SHA-256 |
| --- | --- |
| `carbon/client/script/sys/infoGatheringSvc.pyj` | `e03fd99f9c392b988464673f37243bbdb88e555e7a33602c604669e22e379845` |
| `carbon/common/script/util/igsUtil.pyj` | `abe77ae3ed92c8a563019fd177e3c9940a24cdf5a3dd1409c72ae17ba3ca3f61` |
| `carbon/common/lib/const.pyj` | `b1676151a5854bc6734121d817e3f372e6ef88018c38642e4cd19a3b744628b4` |
| `carbonui/services/settingsSvc.pyj` | `bb8d6a55e7a24780724ba958cb5e170a9202ff783e1b181e1a7589a52bf8d99c` |

EVE.js **261130.2** `infoGatheringMgrService.js` (SHA-256
`780df8aea5d88b397ade5efcbf7e9abe96a29a4562de8978a767c76b932b8af9`) corroborates the disabled configuration and empty
acknowledgment vocabulary. It does not advertise an event type. [Carbon Blue Marshal.cpp](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp) ·
[EVE University client-local logs](https://wiki.eveuniversity.org/EVE_logs)

**Automated validation.** The exact `PinnedInformationGatheringUsesSelectedSessionAndRetainsOneCoarseSample`,
`SignedInformationAdapterPreservesSettingsAndUsesPinnedGatheringTransport` and
`InformationGatheringDiagnosticsExposeOnlyAggregateCountsToAdministrator` cases passed in 14.02 seconds after a
20.79-second build with zero warnings or errors. The tests cover the native configuration, routing phases, strict
event schema, replay and expiry, protected aggregate, all timing thresholds and the original settings callback. The
producer test runs Eden's signed adapter against a local fixture for the native Carbon calls. The isolated overlay
used checkpoint `8a3d08e3`. A serial run of the affected pilot login, HUD diagnostics, character reads, launcher
account and administrator authentication cases passed all 29 tests in 30.47 seconds.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Enroll a consenting private test account, select a pilot in a fresh process, and read
the protected diagnostics aggregate. Sign in without enrollment to check that the count stays unchanged.

## Cluster, character and station route ownership

| Pinned route | Eden behavior |
| --- | --- |
| `machoNet.GetConnectedClusterName`, `GetConnectedClusterMode` | Return the Eden cluster name (`EDEN`) and the pinned Carbon standalone mode (`LOCAL`) in both authenticated session phases. |
| `machoNet.GetTime`, `cache.GetServerVersionAndBuild` | Return the current server FILETIME and the boot version/build tuple used by the login handshake. |
| `machoNet.GetGlobalConfig` | Returns the public feature flags supplied in the encrypted login challenge. |
| `charUnboundMgr.GetCharacterInfo` | Return the authenticated account's current roster at character selection as a list of objects with `characterID` and `characterName`. |
| `charMgr.GetSettingsInfo` | Return the signed settings expression from the established connection to the selected pilot. |
| `stationSvc.GetStationItemBits` | Return the docked NPC station's owner ID, station ID, operation ID and station type ID as a four-field tuple. |

The build 3662168 archive supplied the call sites and field consumers in `machoNet.pyj`, `connectionService.pyj`,
`bugReporting.pyj`, `petitionWindow.pyj`, `settingsSvc.pyj` and station `base.pyj`. The petition window iterates the roster
and reads both character fields directly. Settings statistics passes the signed expression to `Crypto.Verify`.

In Carbon `machoNet.pyj` (`977dcc2211f3`), the proxy invokes `GetGlobalConfig()` at offsets 89–113 and the client reads
`config_vals` in `ConnectToServer` at offsets 2233–2260. Both paths use Eden's fixed public flag `hide_player_bounties=1`.
`BountyWindow.ApplyAttributes` calls `CheckPlayerBountyEnabled` before creating the window. The dormant placement,
leaderboard, and GM calls remain in the pinned inventory. EVE.js **261130.2** `globalConfig.js` (`e176b10a1826`) supplies
the same dictionary at login and via the service. [CCP player-bounty suspension](https://support.eveonline.com/hc/en-us/articles/203207722--Wanted-Bounties)
The station service constructs its current station row immediately from the tuple.

The EVE.js 261130.2 comparison used `machoNetService.js` (`6f12949ada73`), `charService.js` (`ea6eb3d53d7d`),
`charMgrService.js` (`91e413dd9e7f`) and `stationService.js` (`85af44adb68c`), identified by SHA-256 prefix. The pinned
petition client supplies the roster contract. [MachoNet call sites and archive hash](../client-routes/README.md) ·
[EVE.js source](https://github.com/evejs-emu/evejs) ·
[Carbon Blue serialization reference](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp) ·
[EVE University Neocom context](https://wiki.eveuniversity.org/Neocom)

### MachoNet coverage

The pinned inventory contains **990 of 1,364** pairs with ordinary handler candidates (**72.6%**), up from **963** at
Eden `b16d5e67`. The scan records **22** compatibility-only pairs, **352** pairs without candidates, and **30**
unresolved selectors. Nine of the 27 additional candidates come from recognizing the existing Upwell structure profile
dispatcher. The rest have new or dedicated handlers. [Activity preferences](characters.md#activity-window-preferences) ·
[NPC faction standings](characters.md#npc-faction-relationship-standings) ·
[Direct trade merging](inventory.md#targeted-stack-merging-in-direct-trades)

The fixed inventory also records proxy and retail dependencies. In the pinned archive, `http.pyj` sends `DB2.CallProc`
to a Sol node to resolve Polaris. `ResolveGPCS.pyj` reads `machoNet.NoBlock` while forwarding an inter-proxy notice.
`fastCheckoutClientService.pyj` submits payment confirmation to `FastCheckoutService.BuyOffer`, and `help.pyj` opens
the retail URL from `petitioner.GetZendeskJwtLink`. Those pairs remain in the inventory with no ordinary candidate.

### Automated validation

The solution built in **34.98 seconds** with zero warnings or errors. The pinned archive scan took **153.80 seconds**.
All 12,789 modules decoded without failures. The existing call sites matched, and the registry and unresolved selector
list reproduced byte for byte. The Python route audit passed **21** tests, the catalog policy passed **9**, and the
formatting policy passed **9**. `tools/Format.ps1 -Check` passed in **70.03 seconds** in a clean source snapshot.

The final focused run passed **41 of 41** cases in **49.96 seconds**. `tools/Test-Feature.ps1` joined these selectors with
OR and prefixed each with `FullyQualifiedName~`.

| Area | Selectors |
| --- | --- |
| Session and character | `MachoNetReadTests`, `CharacterReadTests`, `ActivityPreferencesTests`, `CharacterSettingsServiceTests`, `AccountCompatibilityTests`, `LocalizationServiceTests`, `SubscriptionTimeMatchesSavedGradeBeforeAndAfterSelectionWithoutExpiring`, `PaperdollStateAndQaAccountNameUseTheirExistingSessionState`, `RouterReportsKnownClientRoutesWhenNoHandlerAcceptsThem` |
| Station, inventory and structures | `StationDirectoryTests`, `BoundDogmaAnchorEffectsChangeSlimAndBallFreedomInPlace`, `StructureAccessProfileTests`, `MixedOfficeAndCloneProfileSettingsSaveTogetherAndRejectInvalidGroups`, `PlayerTradeTests` |
| Faction standings | `NativeStartupAndAllTabReadsReturnExpectedShapesWithoutUnsupportedCalls`, `StorylineDerivedChangesUseTheIncomingRelationshipSizeRatioAndDirectionalCaps` |

The broader .NET selection passed 101 of 105 cases in 97.75 seconds. Four store-catalog cases from
`SubscriptionServiceTests` expected three offers where the store returns four. Running the two affected methods on
`b16d5e67` reproduced all four failures in 13.55 seconds.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Standalone cluster connection and location reads

`machoNet.GetConnectionProperties()` reads the game listener's pending handshakes and active authenticated admissions.
The public reply reports `limit`, `pendingConnections`, `clients`, `availableLoginSlots` and `vipMode`. The standalone cluster
is in public mode. Each authenticated client can query the aggregate totals before or after character selection.

`machoNet.GetNodeFromAddress(serviceID, address)` resolves hosted solar systems and NPC stations to the same logical node
ID used by the handshake. Build **3662168** `cluster/__init__.pyj` (`7fcea7cc3e00`) assigns service IDs **2** and **3**. The resolver also
accepts their native names `beyonce` and `station`. It checks that the address belongs to the requested mounted location
type. Eden makes the lookup available to developer accounts with the programmer role and the native administrator role.

Build **3662168** `carbon/common/script/net/machoNet.pyj` (`977dcc2211f3`) exports both methods. `GetRuntimeDetails` reads the
proxy's `vipMode`. `behaviortreemonitor.pyj` (`a6fcd3bfade3`) and `eveSessions.pyj` (`be13230110d8`) resolve a system or station
by address. EVE.js **261130.2** `machoNet/machoNetService.js` (`6f12949ada73`) corroborates the node ID reply.
[Carbon networking components](https://carbonengine.github.io/documentation/components.html) ·
[CCP MachoNet distributed application reference](https://content.eveonline.com/community/devblog/2010/Para%202010%20-%20Designing%20Distributed%20Applications.pdf) ·
[EVE University cluster context](https://wiki.eveuniversity.org/Tranquility)

The exact `NativeConnectionAndLocationReadsReflectTheLiveLocalHost` passed in **17.77 seconds** after a **45.69-second**
isolated build. It verifies real admission and release, before- and after-selection queries, developer lookup and invalid
location rejection. The focused `MachoNetReadTests`, `ConnectionLimitTests` and `ConnectionOwnershipTests` run passed
**12/12 in 10.11 seconds** after a **1.30-second** build. Reports are under
`artifacts/machonet-routing-sixteenth/source/artifacts/feature-tests/results/`.

## Standalone connection address policy

Hosts can set `"BlockedGameNetworks": ["203.0.113.0/24", "2001:db8:1234::/48"]` in their server JSON configuration.
The game listener checks the remote numeric address against those CIDR ranges before reserving a pending login slot.
An administrator can use `machoNet.CheckACL(address, espCheck=False)` to inspect the same rule. The request accepts a numeric
address or an address with a port. A match returns the native `(message, code, values)` tuple with `ACL_IPADDRESSBAN` and
the normalized `address` value. An allowed address returns Python None. IPv4-mapped addresses are normalized before matching.
The `espCheck=True` form reads status without evaluating a source address. Listener admission always evaluates the block rules.

Build **3662168** `carbon/common/script/net/machoNet.pyj` (`977dcc2211f3`) exports the call to service and administrator roles.
`GPS.pyj` (`85d9c13774f8`) and `SocketGPS.pyj` (`3deedc302b7c`) show the same address policy applied before returning
an accepted transport. EVE.js **261130.2** supplies no separate `CheckACL` handler. Eden's CIDR matcher follows the game
listener's normalized `IPAddress` values. [Carbon engine components](https://carbonengine.github.io/documentation/components.html) ·
[.NET CIDR membership](https://learn.microsoft.com/en-us/dotnet/api/system.net.ipnetwork.contains?view=net-10.0)

**Automated validation.** `MachoNetReadTests.NativeAdministratorAclAndGameAdmissionUseTheSameBlockedNetworks` and the
load benchmark exact case passed together in **14.37 seconds** after a **47.14-second** build. The address test compares
native administrator replies with actual pending-login admission, IPv4 and IPv6 range handling, both address formats, and
role checks. The report is `artifacts/machonet-load-benchmark-eighteenth/source/artifacts/feature-tests/results/0431951385714e22bd012e1079c5df57/tests.trx`.

## Standalone load benchmark

Set `"EnableLoadBenchmark": true` in the server's JSON configuration to use `loadService` with a Programmer account.
`SetConfig` accepts the pinned configuration dictionary and optional `updateOtherNodes` flag. It validates and applies all
provided settings together. A run uses the configuration captured at its start. `GetConfig` returns the pending settings.

`StartLoad` runs a timed, in-process CPU benchmark. Its duration is between 0.1 and 30 seconds and defaults to five seconds.
The worker schedules a bounded number of batches, skips missed intervals, and can be stopped while it is running. `GetTotalStats`
returns the native `cpu` and `net` dictionaries. The CPU fields report completed and late batches and actual local iterations
per second using the legacy `pyStonesPerSec` name. The standalone host has no Sol or proxy peers, so its network counters stay
at zero. Configured peer rates are retained in `GetConfig` for native tooling.

Build **3662168** `carbon/common/script/sys/loadService.pyj` (`26767b36c06e`) defines the Programmer and service roles, the
configuration arguments, and the CPU and network counter shapes. EVE.js **261130.2** `services/support/loadServiceService.js`
(`33814942d312`) corroborates the request and reply fields. Eden measures its own .NET workload through the host's monotonic
clock. [Carbon engine components](https://carbonengine.github.io/documentation/components.html) ·
[EVE University test clusters](https://wiki.eveuniversity.org/Singularity)

**Automated validation.** The benchmark exact case verifies permission and configuration, actual completed batches and
throughput, stable statistics after stopping, and restart after a deadline between two batch ticks. The **30/30** related
benchmark, MachoNet, connection admission and ownership, grouped login, pilot login and typed routing tests passed in
**10.98 seconds** after a **1.29-second** build. The report is
`artifacts/machonet-load-benchmark-eighteenth/source/artifacts/feature-tests/results/71188402a9d449089209b29863644893/tests.trx`.

## Additional hosted MachoNet routes

The pinned inventory records **995 of 1,364** ordinary handler candidates (**72.9%**), up five pairs from `4ecedc67`.
The added pairs cover catalog celestial search, corporation standing breakdowns, fixed crate previews, and both
rookie shipcaster calls. The classifier records **22** compatibility-only pairs and **347** pairs without candidates.
[Celestial search](characters.md#legacy-owner-and-solar-system-lookups) ·
[Corporation standings](corporations.md#npc-standings-and-member-contributions) ·
[Fixed crate previews](loyalty-market.md#fixed-cosmetic-crate-previews-and-delivery) ·
[Rookie shipcaster travel](navigation.md#exordium-rookie-shipcaster-travel)

### Automated validation

The solution built in **14.47 seconds** with zero warnings or errors. The focused run passed **20 of 20** cases in
**23.18 seconds**. `tools/Test-Feature.ps1` selected the following case and class names with `FullyQualifiedName~`.

| Area | Selectors |
| --- | --- |
| Travel and checkpoint | `StarterShipcasterTests`, `WarzoneShipcasterTests`, `Version230UpgradeLoadsAllThreeNewResidentTablesAndRetainsThePilot`, `Version185AddsAnInactiveGateCloakWithoutChangingExistingNavigationDeadlines` |
| Search and standings | `NativeKnownLocationsSearchUsesPinnedCelestialNamesGroupsAndBounds`, `NativeLegacyDirectoryLookupsUseCommittedNamesAndPinnedRowShapes`, `CorporationStandingServiceTests`, `NativeStartupAndAllTabReadsReturnExpectedShapesWithoutUnsupportedCalls`, `MatureMemberStandingsDriveTheSeparateOrganizationWarning` |
| Crates and loyalty | `LoyaltyStoreEntitlementTests` |

The pinned archive scan took **108.02 seconds** and decoded all 12,789 modules without failures. All client call sites
matched the archived inventory. The 30 unresolved selectors and embedded registry matched byte for byte. The Python
route audit passed **21** cases, the catalog policy passed **9**, and the formatting policy passed **9**.
Catalog runtime policy passed, and `tools/Format.ps1 -Check` passed in **74.11 seconds** in a clean source snapshot.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Hosted petitions, player reports and client diagnostics

Eden's Help window uses the native in-game petition flow. Players can file at character selection or while playing,
read their own tickets, reply, cancel unclaimed tickets, and rate or delete completed tickets. Support accounts can
claim, release, escalate, reply to, and close tickets. The server advertises the pinned `ROLE_PETITIONEE` bit to
authenticated game masters so the client shows the staff tabs. Senior game masters can access the escalation queue.
Only the assigned reviewer can change a claimed ticket.

The category screen reads numeric parent and child dictionaries with `(label, languageID)` tuples, descriptions,
and the billing redirect dictionary. Eden's Gameplay and Account categories use the stock Character picker and
UserCharacters selector. The English fallback uses `en-us`. Pinned `petitionWindow.pyj` (`ece028b53999`),
`petition.pyj` (`ed98e1ac5cff`), `help.pyj` (`ba5b38dbf6a0`), and Carbon `serviceConst.pyj` (`f672031c6123`)
establish the forms, message and audit rows, help fallback, and role mask. The EVE.js 261130.2 reference
`petitionerService.js` SHA-256 prefix is `fe73c6c73901`. [Pinned MachoNet sources](../client-routes/README.md) ·
[CCP support options](https://support.eveonline.com/hc/en-us/articles/360011834800-Contacting-Support)

World version **285** stores tickets, replies, ratings, and staff logs in the resident checkpoint. The host enforces
the pinned two-petition daily allowance per account, reuses identical open submissions, and protects internal staff
comments. Active owner sessions receive native assignment, reply, and close notices after commit. Unread replies are
available after reconnect. The form stores the submitted subject, description, and admitted character property.
Automatically attached chat and combat logs are discarded. Zendesk links remain on the external-service backlog.

The pinned scan now finds **1,047 of 1,364** ordinary candidates (**76.8%**), up **52** from `860c7e58`. The additions
cover 30 petition calls, 10 player-report calls, nine client-diagnostic calls, and activity, kill-mark and global
configuration reads. It reports **301** unmatched pairs, **16** compatibility-only pairs, and **30** unresolved
selectors. [Player reports](social.md#native-player-abuse-reports) · [Native client diagnostics](#native-client-diagnostics) ·
[Ship kill marks](combat.md#ship-kill-marks)

### Automated validation

The solution built in **31.41 seconds** with zero warnings or errors. The exact petition lifecycle passed in
**14.93 seconds**. The final 29-case selection passed in **24.28 seconds**, including the extended native form,
escalation and privacy checks. `tools/Test-Feature.ps1` used `FullyQualifiedName~` with the following selectors.

| Area | Selectors |
| --- | --- |
| Local support and abuse reports | `PetitionServiceTests`, `NativeReportsAuthenticateRateLimitAndExpireAcrossCheckpoints`, `PlayerReportContentRequiresAdministratorAuthenticationAndIsNotCached` |
| Wire types, connection state and login | `ClientDiagnosticsTests.Native`, `TypedCallResultTests`, `ClientActivityTests`, `MachoNetReadTests`, `PilotLoginTests`, `DeveloperAccountTests` |
| Ship losses and migration | `ShipKillMarkTests`, `Version230UpgradeLoadsAllThreeNewResidentTablesAndRetainsThePilot` |

The pinned scan took **105.21 seconds** and decoded 12,789 modules without failures. All pinned call sites matched.
The route registry and unresolved selector list matched byte for byte. The Python route audit passed **21** cases,
catalog setup and formatting policy each passed **9**, and catalog runtime policy passed. `tools/Format.ps1 -Check`
passed in **72.73 seconds** in a clean source snapshot. The broader diagnostics selection reproduced an existing flight
notification ordering failure on the previous milestone's binaries.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Hosted catalog, reward and staff routes

This checkpoint adds **20** ordinary MachoNet handler candidates to build **3662168**.

| Hosted operations | Added pairs |
| --- | ---: |
| [Dungeon editor catalog reads](catalog.md#dungeon-editor-catalog-reads) | 5 |
| [War administration and moniker release](corporations.md#war-administration-and-moniker-release) | 8 |
| [Game master contract expiration](contracts.md#game-master-contract-expiration) | 1 |
| [Game master SKIN license controls](inventory.md#game-master-skin-license-controls) | 2 |
| [Bonus Skill Point Weekend login campaign](characters.md#bonus-skill-point-weekend-login-campaign) | 3 |
| [Dynamic bounty payouts and map output](agency.md#dynamic-bounty-payouts-and-map-output) | 1 |

The original archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. The
scan used the working tree over `eaffb14a` and reported **1,067 of 1,364 pairs (78.2%)**, with **283 unmatched**,
**14 compatibility-only**, **30 unresolved selectors**, and zero decode failures. The scan covered 12,789 modules,
171,678 code objects and 1,929 resolved call sites. The resolved pairs and their caller evidence match the original
inventory, and the unresolved CSV and runtime route registry match byte for byte. This checkpoint reports source
coverage and focused automated validation. The feature audit still records its prior completed review.

### Automated validation

Seven exact method filters through `Test-Feature.ps1` passed eight cases with a warning-free build in 37.83 seconds
and 22.59 seconds of test runner time. The tests cover the dungeon palette and native collection shapes, role
checks, contract expiration, war admin lifecycle and scoped unbinding, SKIN invalidation, seasonal redemption and
bounty payout checkpoints.

The final affected filter passed **66 of 66** cases in 62.20 seconds after an 18.43-second build. Tool restore,
solution restore and solution build completed in 2.27 seconds with zero warnings and errors.

```text
FullyQualifiedName~DungeonEditorCatalogTests|FullyQualifiedName~ShipSkinLicenseTests|FullyQualifiedName~ShipCosmeticsServiceTests|FullyQualifiedName~AuctionServiceTests|FullyQualifiedName~CorporationWarAdministrationTests|FullyQualifiedName~CorporationWarNegotiationTests|FullyQualifiedName~CorporationWarNegotiationWireTests|FullyQualifiedName~SeasonalLoginCampaignTests|FullyQualifiedName~DynamicBountyTests|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~LoyaltyStoreSkinLicenseTests|FullyQualifiedName~DeveloperAccountTests|FullyQualifiedName~PilotLoginTests|FullyQualifiedName~PilotBindingsTests.CorporationRegistrySurvivesTravelAndReleasesWhenCorporationChanges|FullyQualifiedName~AgencyTests.ProvidersRequireSelectionRejectForgedFiltersAndPreserveNativeCollections|FullyQualifiedName~NpcBountyJournalTests.NativeBountyJournalPreservesVictimCountsAcrossBothCheckpoints
```

The route classifier passed 21 tests, catalog setup passed nine and formatting policy passed nine. Their combined
run with the runtime catalog boundary check took 6.37 seconds. `Format.ps1 -Check` checked 3,909 files and line
widths in a 76.48-second restore and formatting sequence. The seasonal validation excluded the pre-existing SKIN
eligibility expectation from its final focused run after reproducing the mismatch on the preceding milestone.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Hosted inspection, scanning and cosmetics routes

This checkpoint adds **10** ordinary MachoNet handler candidates to build **3662168**.

| Hosted operations | Added pairs |
| --- | ---: |
| [Attribute Inspector item binding](fitting.md#attribute-inspector-item-binding) | 4 |
| [Scanner quality assurance controls](information.md#scanner-quality-assurance-controls) | 2 |
| [Ship emblem fitting](inventory.md#ship-emblem-fitting) | 1 |
| [Staff charge disposal](inventory.md#staff-charge-disposal) | 1 |
| [Native ballpark relativity](navigation.md#native-ballpark-relativity) | 1 |
| [QA host performance metrics](performance.md#qa-host-performance-metrics) | 1 |

World version **287** adds persistent ship emblem slots. The scan controls reuse the resident signature and
probe state. Staff charge disposal validates the weapon bank before discarding loaded charges.

A 131.82-second scan used the build 3662168 archive, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, and the working tree over `0da4039c`.
It found **1,077 of 1,364 pairs (79.0%)**, with **274 unmatched**, **13 compatibility-only**,
**30 unresolved selectors**, and zero decode failures. All 1,929 caller sites agree with the original inventory.
The generated route registry and unresolved CSV match byte for byte.

### Automated validation

Exact route checks cover the native item row and rebind after departure, invariant role checks, probe expiry,
pinned scan results, charge disposal, emblem persistence and resident observer state, ballpark coordinates,
and the QA resource window. An initial scanner test exposed omitted phased mining signatures in the
availability check. The corrected scanner test checks that these signatures remain available while the
existing anomaly checks remain in use.

The final affected filter passed **205 of 205** cases in 204.13 seconds after a 23.77-second build. Tool restore,
solution restore and solution build completed in 1.82 seconds with zero warnings and errors.

```text
FullyQualifiedName~PerformanceMetricsTests|FullyQualifiedName~ServerPerformanceTests|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~DeveloperItemInspectorTests|FullyQualifiedName~ProbeScanningTests|FullyQualifiedName~AmmunitionTests|FullyQualifiedName~WeaponBankTests|FullyQualifiedName~ShipEmblemFittingTests|FullyQualifiedName~ShipCosmeticsServiceTests|FullyQualifiedName~ShipSkinLicenseTests|FullyQualifiedName~LoyaltyStoreSkinLicenseTests|FullyQualifiedName~LoyaltyStoreEntitlementTests|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~PilotServicesTests.CharacterLogoffUsesClientSessionResetAndAllowsAnotherOwnedPilotOnTheSameConnection
```

The route classifier passed 21 tests, catalog setup passed nine, and formatting policy passed nine.
The checks and the runtime catalog policy completed in 6.43 seconds. `Format.ps1 -Check` checked 3,929
files and line widths in an 83.22-second restore and formatting sequence.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Hosted challenge, encounter and administration routes

| Hosted operations | Added pairs |
| --- | ---: |
| [Warpath seasonal challenges](agency.md#warpath-security-mission-season) | 10 |
| [QA Abyssal content inspection](abyssal.md#qa-abyssal-content-inspection) | 3 |
| [Staff planetary administration](planetary.md#staff-planetary-administration) | 3 |
| [Sovereignty Hub fuel access group assignment](sovereignty.md#sovereignty-hub-fuel-access-group-assignment) | 1 |

World version **288** stores seasonal mission challenge progress and Sovereignty Hub fuel access groups. Planetary
administration uses the resident colony and resource simulation. The Abyssal inspection tool reads the location and
spawn plan of the QA pilot's current encounter.

A 181.98-second scan used the build 3662168 archive, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, and the working tree over `1857751e`.
It found **1,094 of 1,364 pairs (80.2%)**, with **258 unmatched**, **12 compatibility-only**,
**30 unresolved selectors**, and zero decode failures. All 1,929 caller sites agree with the original inventory.
The generated route registry and unresolved CSV match byte for byte.

### Automated validation

Exact checks cover the native Abyssal export and rebinding after travel, planetary pin cargo and extractor output,
Warpath mission turn-ins and duplicate claims, and fuel access delegation, revocation and migration from version 287.
The two final sovereignty exact filters passed after a 44.29-second build and an 18.36-second test invocation.
Tool restore, solution restore and solution build completed in 1.73 seconds with zero warnings and errors.

The final affected filter passed **237 of 237** tests in 196.87 seconds after a 31.01-second build.

```text
FullyQualifiedName~Eden.Protocol.Tests.Agents.WarpathChallengeTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionProtocolTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionPersistenceTests|FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionStorylineProgressTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.SharedBookmarkServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Serialization.BlueMarshalTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.RedemptionTests.GrantsArePrivatePersistentAndIdempotentEvenAfterClaimAndReopen|FullyQualifiedName~Eden.Protocol.Tests.Persistence.RedemptionTests.NativeBatchReportsUnavailableTokensWithoutLosingEligibleRewardsOrLeakingForeignRewards|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Exploration.AbyssalContentInspectionTests|FullyQualifiedName~Eden.Protocol.Tests.Exploration.AbyssalRoomContentTests|FullyQualifiedName~Eden.Protocol.Tests.Exploration.AbyssalCooperativeTests|FullyQualifiedName~Eden.Protocol.Tests.Planetary.PlanetaryAdministrationTests|FullyQualifiedName~Eden.Protocol.Tests.Planetary.PlanetaryResourceTests|FullyQualifiedName~Eden.Protocol.Tests.Planetary.PlanetaryRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Planetary.PlanetaryProtocolTests|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyProtocolTests|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyResourceProtocolTests|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyResourceBoundaryTests|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyUpgradeTests|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyClaimCustodyTests
```

The route classifier passed 21 tests, catalog setup passed nine, and formatting policy passed nine. The checks
and the runtime catalog policy completed in 6.20 seconds. `Format.ps1 -Check` checked 3,944 files and line widths
in a 79.43-second restore and formatting sequence.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Hosted player bounties, trade, fitting and Skyhook cleanup

| Hosted operations | Added pairs |
| --- | ---: |
| [Historical player bounties](combat.md#historical-player-bounties) | 11 |
| [Capacity and Stack All in direct trades](inventory.md#capacity-and-stack-all-in-direct-trades) | 2 |
| [Skyhook cleanup after a Sovereignty Hub claim](sovereignty.md#skyhook-cleanup-after-a-sovereignty-hub-claim) | 2 |
| [Attribute Inspector fitting graph](fitting.md#attribute-inspector-fitting-graph) | 1 |

World version **289** stores historical player bounty placements, funded pools and paid-hunter results, along with
Skyhook collection groups. Player bounties require an explicit server setting. Trade and fitting inspection use
the resident offer and fitting state.

A 160.21-second scan used the build 3662168 archive, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, and the working tree over `371ea5f6`.
It found **1,110 of 1,364 pairs (81.4%)**, with **242 unmatched**, **12 compatibility-only**,
**30 unresolved selectors**, and zero decode failures. All 1,929 caller sites agree with the original inventory.
The generated route registry and unresolved CSV match byte for byte.

### Automated validation

Exact checks cover bounty escrow and combat payouts, same-trade stack settlement, fitting graph values and
permissions, and Skyhook ownership, fees, retirement, access and migration. The route classifier passed
21 tests, catalog setup passed nine, and formatting policy passed nine. The checks and runtime catalog
policy completed in 6.05 seconds.

The initial affected run exposed an intermediate shield value in the inspector. The corrected reply uses
the final fitting projection and shows modifiers from the live graph. Tool restore, solution restore and
solution build completed in 2.97 seconds with zero warnings and errors.

The final affected filter passed **100 of 100** cases in 74.25 seconds after a 34.24-second build.

```text
FullyQualifiedName~Eden.Protocol.Tests.Combat.PlayerBountyTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.DynamicBountyTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.KillRightLifecycleTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.ShipKillMarkTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.FittingSnapshotTests|FullyQualifiedName~Eden.Protocol.Tests.Alliances.CorporationCombatReportTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.MachoNetReadTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotLoginTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PlayerTradeTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.DogmaInspectionTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.CharacterInteractionHistoryTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.DogmaGraphTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FittingConfigurationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.InteractionHistoryPersistenceTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntySkyhookCleanupTests|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyUpgradeTests|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyResourceProtocolTests|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyResourceBoundaryTests|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyProtocolTests
```

`Format.ps1 -Check` checked 3,958 files and line widths in a 92.40-second restore and formatting sequence.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Hosted Discovery, main-bank ESS, chat and Hub commands

| Hosted operations | Added pairs |
| --- | ---: |
| [Local Project Discovery training](project-discovery.md) | 16 |
| [Encounter Surveillance System main bank and regional key directory](agency.md#encounter-surveillance-system-main-bank) | 6 |
| [Native word policy checks](social.md#native-word-policy-checks) | 3 |
| [Staff chat mutes](social.md#staff-chat-mutes) | 2 |
| [Sovereignty hub self-destruct](sovereignty.md#sovereignty-hub-self-destruct) | 2 |

World version **290** saves Discovery task progress, main-bank ESS balances and actions, staff chat restrictions,
and claimed Hub self-destruct timers. The main bank uses the opt-in ESS setting, and Discovery uses original
locally generated samples. Configured term lists drive the native word checks.
The disabled reserve bank's empty theft history remains a compatibility response used by the main-bank history panel.

A 128.66-second scan used the build 3662168 archive, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, and the working tree over `50b0d031`.
It found **1,139 of 1,364 pairs (83.5%)**, with **213 unmatched**, **12 compatibility-only**,
**30 unresolved selectors**, and zero decode failures. All 1,929 caller sites agree with the original inventory.
The generated route registry and unresolved CSV match byte for byte.

### Automated validation

Exact checks cover Discovery assignment scoring and receipt replay, the synthetic PNG endpoint, main-bank ESS
funding and payouts, word policy and staff mutes, and the native Hub countdown and persistent destruction.
The route classifier passed 21 tests, catalog setup passed nine, and formatting policy passed nine. The checks
and the runtime catalog policy completed in 5.22 seconds.

The first affected run exposed an XMPP startup regression on hosts without resident player rooms. Staff mute
hydration now runs independently. The XMPP and staff mute filter passed 20 of 20 after the change. The two
`PilotServicesTests.CharacterLogoffUsesClientSessionResetAndAllowsAnotherOwnedPilotOnTheSameConnection`
cases passed in 20.87 seconds, covering the session lifecycle affected by ESS disconnect cleanup.
Tool restore, solution restore and solution build completed in 6.28 seconds with zero warnings and errors.
The final `Format.ps1 -Check` passed for 3,984 files and line widths in a 115.79-second snapshot check.

The first filter also saw a warp-landing range of 7,367.31 m against a 7,400 m lower bound. Running the same
test on `50b0d031` with a fixed random seed that samples near the inward edge reproduced the failure at 7,189.90 m.
The final affected filter passed **162 of 162** tests in 136.08 seconds after a 60.39-second build.

```text
FullyQualifiedName~Eden.Protocol.Tests.Chat.ChatModerationTests|FullyQualifiedName~Eden.Protocol.Tests.Chat.BannedWordsTests|FullyQualifiedName~Eden.Protocol.Tests.Chat.ChatWorldTests|FullyQualifiedName~Eden.Protocol.Tests.Chat.XmppChatTests|FullyQualifiedName~Eden.Protocol.Tests.Chat.PlayerChatRoomTests|FullyQualifiedName~Eden.Protocol.Tests.Chat.ChatHistoryTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.MachoNetReadTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotLoginTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.EssMainBankTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.DynamicBountyTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcBountyJournalTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcBountyOwnerTests|FullyQualifiedName~Eden.Protocol.Tests.Exploration.ProjectDiscoveryTests|FullyQualifiedName~Eden.Protocol.Tests.Exploration.AgencyTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.FlightSessionTests|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyHubSelfDestructTests|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyProtocolTests|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyCampaignTests|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyClaimCustodyTests|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyDissolutionNotificationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName=Eden.Protocol.Tests.Launcher.LauncherApiTests.PublicDiscoveryImagesAreBoundedAndCacheable
```

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Hosted reserve ESS, Keeper, login milestone and ballpark operations

| Hosted operations | Added pairs |
| --- | ---: |
| [Encounter Surveillance System reserve bank](agency.md#encounter-surveillance-system-reserve-bank) | 5 |
| [Keeper editor binding and room navigation](catalog.md#keeper-editor-binding-and-room-navigation) | 4 |
| [Native ballpark formations and staff operations](navigation.md#native-ballpark-formations-and-staff-operations) | 3 |
| [Login playtime milestone](characters.md#login-playtime-milestone) | 2 |
| [Native browser preferences](social.md#native-browser-preferences) | 2 |

World version **291** stores reserve funding, unlock windows, pulse history and account milestone progress.
The reserve bank has its own opt-in setting. Keeper uses the installed dungeon catalog and per-connection editor
state. Ballpark inspection uses the live sight partition and fleet layout, and fast docking uses resident station custody.

A 110.11-second scan used the build 3662168 archive, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, and the working tree over `4ccb76f3`.
It found **1,155 of 1,364 pairs (84.7%)**, with **200 unmatched**, **9 compatibility-only**,
**30 unresolved selectors**, and zero decode failures. All 1,929 caller sites agree with the original inventory.
The generated route registry and unresolved CSV match byte for byte.

### Automated validation

Exact checks cover reserve keys, timed payouts and checkpoint recovery, the private Keeper editor and catalog reads,
ballpark layouts and partition changes, fast NPC station docking, login milestone leases and payout, and host browser
configuration. The route classifier passed 21 tests, catalog setup passed nine, and formatting policy passed nine.
The checks and the runtime catalog policy completed in 5.15 seconds.

The affected filter passed **141 of 141** tests in 98.36 seconds after a 30.18-second build. The final ESS
position check also passed both main and reserve exact lifecycle cases, including a displacement immediately
before a key request and an unchanged cargo key count after the refusal. That final two-case run took 15.22 seconds
after a 10.25-second build. The final solution restore and build took 1.57 seconds with zero warnings and errors.

```text
FullyQualifiedName~Eden.Protocol.Tests.Chat.ChatStartupTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.BallparkStaffTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.FlightSessionTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.AutoNavigationTests|FullyQualifiedName~Eden.Protocol.Tests.Fleets.FleetRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.EssMainBankTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.DynamicBountyTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcBountyJournalTests|FullyQualifiedName~Eden.Protocol.Tests.Exploration.DungeonEditorHandlerTests|FullyQualifiedName~Eden.Protocol.Tests.Exploration.DungeonEditorCatalogTests|FullyQualifiedName~Eden.Protocol.Tests.Exploration.AgencyTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.LoginMilestoneTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotLoginTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.SeasonalLoginCampaignTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.CharacterLogoffTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.DetachedCheckpointTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.PilotServicesTests.CharacterLogoffUsesClientSessionResetAndAllowsAnotherOwnedPilotOnTheSameConnection
```

`Format.ps1 -Check` checked 4,000 files and line widths in a 73.91-second final snapshot check.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Hosted tournaments, login rewards and staff services

| Hosted operations | Added pairs |
| --- | ---: |
| [Tournament directory, referee lifecycle and camera roster](tournaments.md) | 23 |
| [Daily login campaign](characters.md#daily-login-campaign) | 2 |
| [Hosted localization text updates](#hosted-localization-text-updates) | 2 |
| [QA redemption tokens](characters.md#qa-redemption-tokens) | 1 |
| [Game master alliance application acceptance](alliances.md#game-master-application-acceptance) | 1 |
| [Private chat reminders](social.md#private-chat-reminders) | 1 |
| [Nearest Resource Wars loyalty stores](industry.md#nearest-resource-wars-loyalty-stores) | 1 |

World version **294** saves the daily login progress, tournament matches and QA redemption options. Hosts configure
their own tournament rosters and hull rules, regular login campaign start date and localization text patches.

The build **3662168** scan ran in **145.77 seconds** over `5b7e4b1e`, using archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. It found **1,186 of 1,364 pairs (87.0%)**,
with **170 unmatched**, **8 compatibility-only**, **30 unresolved selectors** outside the pair count and zero scan failures.
The 1,929 caller sites, generated registry and unresolved CSV match the previous snapshot.

### Automated validation

The route classifier passed 21 checks, catalog setup passed nine, and formatting policy passed nine. These checks and
the runtime catalog access policy completed in 6.97 seconds.

The combined run passed 403 of 404 cases in 312.98 seconds after a 44.12-second build. The blueprint test fixture
had stored a catalog string key without its JSON encoding. The final focused run uses the corrected fixture,
the exact pinned localization source name and a QA-only account for reload.
The final focused run passed all 11 cases in 23.51 seconds after a 33.97-second build. It covers the tournament
lifecycle, QA redemption, localization and the existing ship SKIN activation cases.
Solution restore and build passed in 40.81 seconds with zero warnings or errors. The final formatting and line-width
check covered 4,027 files in 95.64 seconds.

```text
FullyQualifiedName~Eden.Protocol.Tests.Tournaments.HostedTournamentTests|FullyQualifiedName~Eden.Protocol.Tests.Chat.StaffChatMailTests|FullyQualifiedName~Eden.Protocol.Tests.Chat.ChatModerationTests|FullyQualifiedName~Eden.Protocol.Tests.Chat.XmppChatTests|FullyQualifiedName~Eden.Protocol.Tests.Alliances.AllianceMembershipTests|FullyQualifiedName~Eden.Protocol.Tests.Market.ResourceWarsStoresTests|FullyQualifiedName~Eden.Protocol.Tests.Market.LoyaltyStoreTests|FullyQualifiedName~Eden.Protocol.Tests.Market.LoyaltyStoreSkinLicenseTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.DailyLoginCampaignTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.SeasonalLoginCampaignTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.LoginMilestoneTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.QaRedemptionTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.RedemptionServiceTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.BoosterServiceTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.LocalizationTextTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.LocalizationServiceTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.MailServiceTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.MailArrivalContractTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotLoginTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.DetachedCheckpointTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.MailTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SkillPointRewardTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.BoosterTests
```

```text
FullyQualifiedName~Eden.Protocol.Tests.Tournaments.HostedTournamentTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.QaRedemptionTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.LocalizationTextTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.LocalizationServiceTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.ShipSkinLicenseTests
```

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Hosted Resource Wars, tournament travel and control towers

| Hosted operations | Added pairs |
| --- | ---: |
| [Tournament arena travel and restoration](tournaments.md#arena-travel-and-restoration) | 6 |
| [Legacy control tower anchoring](structures.md#legacy-control-tower-anchoring) | 3 |
| [Resource Wars expedition](industry.md#resource-wars-expedition) | 2 |
| [Inventory-backed QA HyperNet seeding](hypernet.md#inventory-backed-qa-seeding) | 1 |
| [Career mission dialog setting](agents.md#career-mission-dialog-setting) | 1 |

World version **298** saves tournament return receipts, the Resource Wars expedition and its contributor state,
legacy control towers and the host's career mission dialog override. The affected gameplay paths use the resident owner for
custody, eligibility and rewards.

The build **3662168** scan ran in **210.63 seconds** over `8a9fb8d4`, using archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. It found **1,199 of 1,364 pairs (87.9%)**,
with **158 unmatched**, **7 compatibility-only**, **30 unresolved selectors** outside the pair count and zero scan failures.
The 1,929 caller sites, generated registry and unresolved CSV match the previous snapshot.

### Automated validation

Tool and solution restore took **0.88 seconds**. The solution build passed with zero warnings and errors in **36.37 seconds**.
The full formatting check passed, including CSharpier on 4,057 files in **18.31 seconds**, and the added protocol links resolved.

The [tournament travel](tournaments.md#arena-travel-and-restoration), [tower anchoring](structures.md#legacy-control-tower-anchoring),
[Resource Wars](industry.md#resource-wars-expedition), [HyperNet seeding](hypernet.md#inventory-backed-qa-seeding) and
[career dialog](agents.md#career-mission-dialog-setting) records list their exact method filters and native wire assertions.
The affected `Test-Feature.ps1` run passed **207/207** in **141.90 seconds** after a **14.60-second** build. It selected the
`HostedTournamentTests`, `TournamentTravelTests`, `ChatWorldTests`, `XmppChatTests`, `StarbaseTowerTests`,
`StructureAnchoringTests`, `MobileDisruptorProtocolTests`, `HypernetTests`, `ResourceWarsStoresTests`, `ResourceWarsExpeditionTests`,
`AgencyTests`, `MiningTests`, `MiningCrystalTests`, `PersonalMiningLedgerTests`, `MachoNetReadTests`, `MissionDialogStyleTests`,
`CorporationClosureTests`, `PilotLoginTests`, `CharacterLogoffTests` and `BallparkStaffTests` classes, plus
`WorldMigrationTests.Version269UpgradePreservesExistingSleeperProgress` and
`PilotServicesTests.CharacterLogoffUsesClientSessionResetAndAllowsAnotherOwnedPilotOnTheSameConnection`.
The final Resource Wars fixture places both ships within the hauler's interaction radius before binding so it can exercise
authorized cargo transfer across randomized landing positions. The full .NET suite was outside this validation.
The combined report is `artifacts/feature-tests/results/8e184866e071458a8665d53d8cd2b78d/tests.trx`.

The route classifier passed 21 checks, catalog setup passed nine, and formatting policy passed nine. These checks and
the runtime catalog policy completed in 7.22 seconds.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Tournament controls, tower fuel and player services

| Hosted operations | Added pairs |
| --- | ---: |
| [Tournament referee controls and participant prompts](tournaments.md#referee-controls-and-participant-prompts) | 10 |
| [Legacy control tower fuel and advisories](structures.md#legacy-control-tower-fuel-and-advisories) | 3 |
| [System menu account feedback](characters.md#system-menu-account-feedback) | 2 |
| [Encoded fragment decoding](inventory.md#decoding-inventory-fragments) | 1 |
| [Staff planetary depletion forecast](planetary.md#staff-depletion-forecast) | 1 |

World version **302** preserves the scheduled tower fuel deadline and advisories, plus the last authenticated feedback
response per account. Tournament offers and restrictions follow the current match owner and selected roster. The staff
depletion forecast samples the resident planet without changing its resources. Encoded fragments use authorized host media.

The build **3662168** archive scan ran in **191.06 seconds** over `b353734b` using archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. It found **1,216 of 1,364 pairs (89.1%)**,
with **141 unmatched**, **7 compatibility-only** and **30 unresolved selectors** outside the pair count. All 12,789 modules
and 171,678 code objects decoded without failures. The 1,929 caller sites, generated registry and unresolved CSV match
the previous snapshot.

### Automated validation

The affected `Test-Feature.ps1` run passed **190** cases in **139.79 seconds** after a **44.75-second** build. It selected
`HostedTournamentTests`, `TournamentTravelTests`, `StarbaseTowerTests`, `StructureAnchoringTests`, `MobileDisruptorProtocolTests`,
`CorporationClosureTests`, `CorporationCalendarTests`, `ContactNotificationCostTests`, `StructureOwnershipTransferTests`,
`MoonExtractionTests`, `PlanetaryAdministrationTests`, `PlanetaryResourceTests`, `PlanetaryRulesTests`,
`PlanetarySkillExtractionTests`, `PlanetaryProtocolTests`, `TargetingTests`, `EncodedFragmentTests`, `AccountFeedbackTests`,
`CorporationStorageTests`, `LauncherApiTests` and `GateCloakTests`, plus the account-feedback and player-report administrator
authentication checks and `WorldMigrationTests.Version269UpgradePreservesExistingSleeperProgress`. The run skipped the
launcher deadline case because the pinned source path was unset. The report is
`artifacts/feature-tests/results/87643de684364a2e9cf59d570cdf74f7/tests.trx`.

The final solution restore took **0.72 seconds**, and the build passed with zero warnings and errors in **33.95 seconds**.
After the authority and upgrade changes, `StarbaseTowerTests`, `AllianceMembershipTests`, `AllianceBillingTests`,
`EntosisCaptureTests`, `SovereigntyClaimCustodyTests` and the version 269 migration case passed **40/40 in 36.85 seconds**.
The report is `artifacts/machonet-twelfth-solution/results/authority.trx`.

The headless `LauncherApiTests.LaunchReplyReportsTheExactTicketDeadlineNearSessionExpiry` case passed against the pinned
manifest and certificate bundle in **12.97 seconds**. The report is
`artifacts/machonet-twelfth-solution/results/launcher-pinned.trx`. The full .NET suite was outside this validation.

The route classifier passed 21 checks using the pinned xdis decoder, catalog setup passed nine, formatting policy passed
nine, and the runtime catalog policy passed. The combined policy run took **6.01 seconds**. The full formatting check passed
in **77.55 seconds**, including CSharpier on 4,080 files, and the added protocol links resolved.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Force-field access, tournament telemetry and private notices

| Hosted operations | Added pairs |
| --- | ---: |
| [Legacy control tower force-field access](structures.md#legacy-control-tower-force-field-access) | 2 |
| [Staff cargo container locks](inventory.md#staff-cargo-container-locks) | 2 |
| [Fancy UI combat telemetry](tournaments.md#fancy-ui-combat-telemetry) | 1 |
| [Hosted server notices and open receipts](social.md#hosted-server-notices-and-open-receipts) | 1 |

World version **303** persists control-tower force-field identity and access. Cargo changes use bound audit-log container
custody, and private notices use the existing resident inbox. Tournament telemetry reads the actual arena roster and events
from the hosted match.

The build **3662168** archive scan ran in **220.82 seconds** over `18d2b33c` using archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. It found **1,222 of 1,364 pairs (89.6%)**,
including all **40 `tourneyMgr` pairs**. The inventory has **135 unmatched**, **7 compatibility-only** and **30 unresolved
selectors** outside the pair count. The 12,789 modules and 171,678 code objects decoded without failures. All 1,929 caller
sites, the generated registry and the unresolved CSV match the previous snapshot.

### Automated validation

The exact wire and gameplay cases are recorded on the [shield access](structures.md#legacy-control-tower-force-field-access),
[cargo locks](inventory.md#staff-cargo-container-locks), [tournament telemetry](tournaments.md#fancy-ui-combat-telemetry),
and [server notices](social.md#hosted-server-notices-and-open-receipts) topic pages.

Tool and solution restore took **3.80 seconds**. The final solution build passed with zero warnings and errors in
**41.21 seconds**. `StarbaseTowerTests`, `ShipCollisionTests` and `FlightBoundaryTests` passed **37/37 in 25.31 seconds**
after the boundary rules moved to Gameplay. The report is `artifacts/machonet-thirteenth-solution/results/shield-ownership.trx`.

The affected `Test-Feature.ps1` run passed **237/237 in 273.07 seconds** after a **33.13-second** build. It selected
`StarbaseTowerTests`, `StructureAnchoringTests`, `CorporationClosureTests`, `ShipCollisionTests`, `FlightBoundaryTests`,
`TargetingTests`, `SmartbombTests`, `AreaWeaponTests`, `AreaWeaponTetherTests`, `AreaWeaponBoundaryTests`, `PilotMissileTests`,
`HostedTournamentTests`, `TournamentTravelTests`, `TournamentTelemetryTests`, `CargoContainerAssemblyTests`, `ServerNoticeTests`,
`InboxServiceTests`, `InboxTests` and `ResidentSocialTests`. It also exercised the server notice administrator endpoint,
the version 269 migration, native corporate container transfers and deployed standard-container deposit ownership.
The report is `artifacts/feature-tests/results/5a340f2b687c4b93aa056d2b1ddf585b/tests.trx`. The full .NET suite was outside this validation.

The route classifier passed 21 checks using the pinned xdis decoder. Catalog setup and formatting policy each passed nine
checks, and the runtime catalog policy passed. The combined policy run took **6.86 seconds**. The final format check passed
on 4,096 files in **76.62 seconds**, and the nine added protocol links resolved.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Recommended operations, tower access and vector travel

| Hosted operations | Added pairs |
| --- | ---: |
| [Recommended operations](operations.md#recommended-operations) | 8 |
| [Legacy control tower permissions](structures.md#legacy-control-tower-permissions) | 2 |
| [Jovian Symbolic Navigator travel](navigation.md#jovian-symbolic-navigator-travel) | 1 |
| [Player bounty cache control](combat.md#player-bounty-cache-control) | 1 |
| [Opt-in HUD settings diagnostics](#opt-in-hud-settings-diagnostics) | 1 |

World version **308** persists recommended operation progress and control-tower deployment and fuel grants. Committed mining,
reprocessing and personal manufacturing deliveries advance operations. Navigator items use the mounted Dogma vector and the
resident flight rules. Staff cache clearing rebuilds live bounty reads. Enrolled HUD samples feed a short-lived host report.

The build **3662168** archive scan over `5850232` used SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. The result moved to **1,235 of 1,364 pairs (90.5%)**,
with **122 unmatched**, **7 compatibility-only** and **30 unresolved selectors** outside the pair count. All 12,789 modules
and 171,678 code objects decoded successfully. The generated registry, unresolved-selector CSV and all 1,929 caller sites
matched the previous snapshot. The final source classifications matched the scan for all 1,364 pairs.

### Automated validation

The solution and tool restore took **1.02 seconds**. The solution build passed in **66.15 seconds** with zero warnings and
errors. The tower, anchoring, structure control and corporation administration filter passed **30/30 in 110.88 seconds**
after a **64.22-second** build. [Tower permissions](structures.md#legacy-control-tower-permissions) records the exact case.

The [recommended operations](operations.md#recommended-operations) filter passed **4/4 in 30.88 seconds**, including the
native progress and checkpoint case and its mining, reprocessing and industry dependencies. The
[bounty cache](combat.md#player-bounty-cache-control) exact passed, and the immediate dependency filter passed **9/9**.
The [Navigator](navigation.md#jovian-symbolic-navigator-travel) exact passed, and its warp, cloak and inventory filter passed **52/52**.
Both [HUD diagnostics](#opt-in-hud-settings-diagnostics) exacts passed. All six login tests passed on serial retry after
an initial packet timeout during the affected run.

The integrated solution ran **41/41 cases in 39.52 seconds**, with zero skips. It selected `StarbaseTowerTests`,
`WarpVectorTests`, `PlayerBountyTests`, `KillRightLifecycleTests`, `ShipKillMarkTests`, `MachoNetReadTests`, HUD diagnostics,
`CharacterReadTests` and `ReprocessingTests`, plus the exact mining, bulk manufacturing delivery, version-269 migration
and launcher ticket deadline cases. The last case read the pinned manifest and certificate bundle without launching the
client. The report is `artifacts/machonet-fourteenth-solution/results/milestone.trx`.

The classifier passed 21 checks with the pinned xdis decoder. Catalog setup and formatting policy each passed nine checks,
and the runtime catalog policy passed. The combined policy run took **8.40 seconds**. The format check passed on 4,117 files
in **78.81 seconds**, and all 12 added internal documentation links resolved. A final build after formatting passed without
warnings or errors in **19.32 seconds**.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## System security, market recommendations and staff repairs

| Hosted operations | Added ordinary pairs |
| --- | ---: |
| [Hosted solar-system security changes](navigation.md#hosted-solar-system-security-changes) | 2 |
| [Market order recommendations](operations.md#market-order-recommendations) | 1 |
| [Staff reimbursement of retired character bounty pools](combat.md#staff-reimbursement-of-retired-character-bounty-pools) | 1 |
| [Staff legacy command center conversion](planetary.md#staff-legacy-command-center-conversion) | 1 |

Mod API **1.2.0** can publish system security changes for the active world. Recommended buy-order tasks advance from the
selected pilot's own committed orders. The legacy Operations reconnect call for recommendations without a site remains a
compatibility route. Staff reimbursements use verified funders and legacy command center repair preserves the live colony.
These changes use the existing world schema version **308**.

The build **3662168** archive scan over `b176539a` took **141.02 seconds** with SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. It found **1,240 of 1,364 ordinary pairs (90.9%)**,
with **118 unmatched**, **6 compatibility-only** and **30 unresolved selectors** outside the pair count. It decoded all
12,789 modules and 171,678 code objects without failures. All 1,929 caller sites, the generated registry and the unresolved
CSV matched the previous snapshot. The final source classifications also matched the scan for every pair.

### Automated validation

The two [system security and mod package](navigation.md#hosted-solar-system-security-changes) exacts passed in
**15.27 seconds** after a **15.37-second** build. They check native replies before and after selection, Crimewatch authority,
rollback on failed composition, and the offline publication, activation and removal of a set with travel and security changes.
The report is `artifacts/feature-tests/results/03e92758f8f8477bbe4d9043632e149a/tests.trx`.

The [market recommendation](operations.md#market-order-recommendations) exact passed in **24.75 seconds** after a
**64.65-second** build. Its affected market and operations filter passed **5/5 in 25.27 seconds**. Both
[reimbursement](combat.md#staff-reimbursement-of-retired-character-bounty-pools) exacts passed,
and all **28** affected cases passed in **47.24 seconds**. The
[planetary conversion](planetary.md#staff-legacy-command-center-conversion) exact passed, and **80/80** affected planetary
cases passed in **62.07 seconds**.

The route classifier passed 21 checks with pinned xdis. Catalog setup and formatting policy each passed nine checks,
and the runtime catalog policy passed. The combined run took **6.31 seconds**. The format check passed on 4,125 files in
**96.31 seconds**, and all 16 added internal links resolved.

The final solution restore took **1.39 seconds** and the build passed with zero warnings and errors in **34.52 seconds**.
The integrated feature filter passed **148/148 with no skips in 74.39 seconds**. It selected the system security and travel
mod, Crimewatch, CONCORD, dynamic and player bounty, staff reimbursement, planetary administration and protocol cases,
plus exact market funding, order recommendation and refinery recommendation cases. The report is
`artifacts/machonet-fifteenth-solution/results/milestone.trx`.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Cluster admissions, QA Void Space and opt-in diagnostics

| Hosted operations | Added ordinary pairs |
| --- | ---: |
| [Standalone cluster connection and location reads](#standalone-cluster-connection-and-location-reads) | 2 |
| [Opt-in Information Gathering diagnostics](#opt-in-information-gathering-diagnostics) | 2 |
| [Character selection population relocation](startup.md#character-selection-population-relocation) | 1 |
| [Hosted QA Void Space](abyssal.md#hosted-qa-void-space) | 3 |

World version **310** checkpoints the original hosted QA encounter, its return point and expiry. The standalone MachoNet
reads share admission counters and resolve mounted locations. The character selector can offer operator-configured population
relief to an authenticated roster. Separately enrolled accounts can report one coarse startup measurement per connection.

The build **3662168** archive scan over `8a3d08e3` took **129.51 seconds** with SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. It found **1,248 of 1,364 ordinary pairs (91.5%)**,
with **110 unmatched**, **6 compatibility-only** and **30 unresolved selectors** outside the pair count. The scanner
decoded all 12,789 modules and 171,678 code objects without failures. All 1,929 caller sites, the generated registry and
the unresolved CSV matched the previous snapshot. The final source classifications matched the scan for every pair.

### Automated validation

The [standalone cluster](#standalone-cluster-connection-and-location-reads) exact and all **12** focused admission and
MachoNet cases passed. The [Information Gathering](#opt-in-information-gathering-diagnostics) exacts passed **3/3** in
**14.02 seconds** after a **20.79-second** build, and all **29** immediate affected cases passed in **30.47 seconds**.

The [population relocation](startup.md#character-selection-population-relocation) exact passed in **13.20 seconds** after
a **14.64-second** build, and the 20 focused cases passed in **19.56 seconds**. One baseline router fixture expected an
unhandled route for the now-supported Dogma inspection. The corrected fixture exercises the permission denial on the
configured router and the diagnostic fallback on a router without handlers. Its exact rerun passed in **12.38 seconds**.

The [QA Void Space](abyssal.md#hosted-qa-void-space) exact passed in **20.63 seconds** after a **26.44-second** build. It
verifies the native cargo and event records, retries, a combat-gated exit, restart and exact expiry. The final focused
filter passed **15/15 in 18.40 seconds** after a **17.50-second** build.

The route classifier passed 21 checks with pinned xdis, catalog setup and formatting policy each passed nine checks, and
the runtime catalog policy passed. The combined policy run took **5.29 seconds**. Formatting passed on **4,145 files** in
**87.40 seconds**, and all ten added internal links resolved.

The tool and solution restore took **1.57 seconds**, and the final build passed in **20.85 seconds** with zero warnings and
errors. The integrated filter passed **48/48 in 40.29 seconds** with no skips. It exercised login admission and ownership,
MachoNet, typed routing, character reads and relocation, Information Gathering and HUD diagnostics, travel filaments, QA
Void Space, Abyssal travel and probe recovery, and the version-269 upgrade case. The report is
`artifacts/machonet-sixteenth-solution/results/milestone-final.trx`.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Grouped login, QA presentation and tower sentries

| Hosted operation | Added ordinary pairs |
| --- | ---: |
| [Grouped Alpha login admission](startup.md#grouped-alpha-login-admission) | 1 |
| [Character QA cohorts](characters.md#character-qa-cohorts) | 1 |
| [Warpath presentation reload](agency.md#warpath-presentation-reload) | 1 |
| [Legacy control tower sentry settings](structures.md#legacy-control-tower-sentry-settings) | 2 |

World version **312** adds the resident Energy Neutralizing Battery and tower sentry configuration records. The [battery
deployment](structures.md#legacy-energy-neutralizing-battery-deployment) uses existing stock cargo, anchoring, power and recovery
routes. It supplies the mounted defense behavior for two new settings calls. Operator-configured login groups use the native
selector's `multiLoginBlocker.Login`. Hosts can assign two pinned QA cohorts and let a Programmer refresh hosted Warpath labels.

The build **3662168** archive scan over `6bffcd16` took **96.08 seconds** with SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. It found **1,253 of 1,364 ordinary pairs (91.9%)**,
with **106 unmatched**, **5 compatibility-only** and **30 unresolved selectors** outside the pair count. It decoded all 12,789
modules and 171,678 code objects without failures. All 1,929 caller sites and the generated registry and unresolved CSV match the
previous snapshot. The final source classifications agree with the fresh scan for every pair.

### Automated validation

The two [grouped login](startup.md#grouped-alpha-login-admission) exact cases passed in **14.37 seconds**.
[QA cohorts](characters.md#character-qa-cohorts) passed its exact case and all **26** affected cases.
[Warpath](agency.md#warpath-presentation-reload) passed its exact case and all **19** affected cases. The [battery lifecycle
exact](structures.md#legacy-energy-neutralizing-battery-deployment) and its immediate neighbors passed **12/12** in **17.45 seconds**.
The [sentry settings and capacitor cycle](structures.md#legacy-control-tower-sentry-settings) exact passed in **39.36 seconds**
after a **21.25-second** build.

The pinned route classifier passed 21 checks, catalog setup and formatting policy each passed nine checks, and the runtime
catalog policy passed. The combined run took **5.93 seconds**. Formatting passed on **4,164 files** in **99.51 seconds**.

Tool and solution restore took **1.38 seconds**. The integrated build completed in **32.10 seconds** with zero warnings and
errors. The final focused filter passed **97/97 in 51.20 seconds** with no skips. It exercised grouped login, connection limits
and ownership, typed routing, selection and character creation, QA cohorts, Warpath, mission bonuses, localization, redemption,
starbase and mobile disruptor lifecycles, security status and the version-269 upgrade case. The report is
`artifacts/machonet-seventeenth-solution/results/milestone-final.trx`.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Battery control, customs recovery and host diagnostics

| Hosted operation | Added ordinary pairs |
| --- | ---: |
| [Manual Energy Neutralizing Battery control](structures.md#manual-energy-neutralizing-battery-control) | 4 |
| [Stranded customs office recovery](planetary.md#stranded-customs-office-recovery) | 1 |
| [Standalone load benchmark](#standalone-load-benchmark) | 2 |
| [Standalone connection address policy](#standalone-connection-address-policy) | 1 |
| [Character energy and Rogue Analysis Beacon](combat.md#concord-rogue-analysis-beacon) | 1 |

World version **313** retains the beacon's resident character energy, interference and encounter state across checkpoints.
Manual battery control gives a gunner exclusive control of a deployed battery, offers native target locks, and returns the
battery to its automatic sentry policy on release. Staff can recover stranded online customs offices from historical closures.
The machine benchmark and game listener address policy use explicit host configuration.

The build **3662168** archive scan over `a0e2b7b4` took **142.47 seconds** with SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. It found **1,262 of 1,364 ordinary pairs (92.5%)**,
with **97 unmatched**, **5 compatibility-only** and **30 unresolved selectors** outside the pair count. It decoded all 12,789
modules and 171,678 code objects without failures. All 1,929 caller sites, the route registry and the unresolved CSV matched the
previous snapshot. The final source classifications matched the scan for every pair.

### Automated validation

The [benchmark](#standalone-load-benchmark) and [address policy](#standalone-connection-address-policy) exact cases passed in
**14.37 seconds** after a **47.14-second** build. The related filter passed all **30** cases in **10.98 seconds**. The [orbital
recovery](planetary.md#stranded-customs-office-recovery) exact passed in **18.15 seconds**, and its related filter passed all
**46** cases in **35.80 seconds**.

The [manual battery](structures.md#manual-energy-neutralizing-battery-control) exact passed in **21.41 seconds** after a
**34.97-second** build. The focused tower and capacitor filter passed **18/18** in **31.58 seconds**. A wider capacitor sweep
found two existing hull theory failures for types **49710** and **47269**.
Both reproduce on `a0e2b7b4` in `SmallHullBonusTests.ProbeFor`, which has no operational probe for skill **3421**.

Both [beacon](combat.md#concord-rogue-analysis-beacon) exact cases passed in **25.40 seconds** after a **23.68-second** build.
They cover the atomic costs, the linked ship's travel and logoff restrictions, reward custody, and settlement after cold reopen.
The targeted safe-logoff, capital travel and loot neighbors passed **32/32** in **28.74 seconds**. The pinned route classifier
passed 21 cases, catalog and formatting policy each passed nine, and the runtime catalog policy passed in a combined **5.34 seconds**.
Formatting passed on **4,183 files** in **75.88 seconds**, and all 26 added internal links resolved.

Tool and solution restore took **2.38 seconds**. The final integrated build passed in **56.63 seconds** with zero warnings or
errors. The final focused filter passed **129/129** in **53.87 seconds** with no skips, covering the new routes and their
connection admission, capacitor, planetary, corporation, capital travel, safe logoff, loot and migration dependencies.
The report is `artifacts/machonet-eighteenth-solution/results/milestone-final.trx`.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Warpath enrollment, silo storage and dungeon playtests

| Hosted operation | Added ordinary pairs |
| --- | ---: |
| [Warpath enrollment](agency.md#warpath-enrollment) | 1 |
| [Legacy starbase silo storage](structures.md#legacy-starbase-silo-storage) | 1 |
| [Keeper private navigation playtest](catalog.md#keeper-private-navigation-playtest) | 1 |

World version **316** retains attached silo contents and the QA playtest's original ship location across checkpoints. The
Warpath offer uses the existing season progress record. The silo capacity call operates on the native anchored inventory.
The scoped QA dungeon call runs an Eden-authored exercise and returns its pilot to the saved location after the last checkpoint,
reset, or timeout.

The build **3662168** archive scan over `556ef38c` took **151.56 seconds** with SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. It found **1,265 of 1,364 ordinary pairs (92.7%)**,
with **94 unmatched**, **5 compatibility-only** and **30 unresolved selectors** outside the pair count. It decoded all 12,789
modules and 171,678 code objects without failures. All 1,929 caller sites, the route registry and the unresolved CSV matched the
previous snapshot. The final source classifications matched the scan for every pair.

### Automated validation

The [Warpath](agency.md#warpath-enrollment) exact case passed in **17.25 seconds** after a **20.05-second** build. The related
filter passed **20/20** in **37.49 seconds**. The [silo](structures.md#legacy-starbase-silo-storage) exact passed in
**34.71 seconds** after a **49.26-second** build. The related filter passed **15/15** in **23.24 seconds**.
Both [Keeper](catalog.md#keeper-private-navigation-playtest) exact cases passed in **29.91 seconds** after a **31.96-second**
build. They exercise native travel to the checkpoints, exclusive use, recovery after restart, role revocation, reset, expiry,
and regular travel task accounting.
The pinned route classifier passed 21 cases. Catalog and formatting policy each passed nine. The runtime catalog policy also
passed, and the combined policy run took **6.62 seconds**. Formatting passed on **4,196 files** in **128.93 seconds**.

Tool and solution restore took **1.16 seconds**. The integrated build passed in **35.82 seconds** with zero warnings and errors.
The focused run passed **101/101** in **95.54 seconds** with no skips. It covers all three new routes with the affected season,
silo, dungeon editor, pilot session, safe logoff, travel, task tracking and migration behavior. The report is
`artifacts/machonet-nineteenth-solution/results/milestone-final.trx`.
The final Keeper and pilot-session verification passed **13/13** in **13.48 seconds** after a **1.39-second** incremental
build. The report is `artifacts/machonet-nineteenth-solution/results/keeper-presence-final.trx`.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## QA graph execution and Abyssal spawn reports

The selected QA routes let the stock editor run and observe the mounted Dungeon Variants graph and let the Abyssal NPC
Spawn Tool report samples from Eden's production room planner.

| Service | Ordinary pairs added |
| --- | --- |
| `node_graph` | `qa_start_node`, `qa_stop_active_nodes`, `qa_stop_node`, `qa_stop_node_graph`, `qa_subscribe`, `qa_unsubscribe` |
| `abyssal_content_manager` | `generate_abyss_npc_spawn_report` |

The stock editor reaches graph creation through its indirect `qa_start_node_graph` call. That prerequisite is separate
from the pinned exact-pair inventory. [QA server node graph debugger](catalog.md#qa-server-node-graph-debugger) ·
[QA NPC spawn report](abyssal.md#qa-npc-spawn-report)

Build 3662168 continues to supply the same 1,364 exact pairs. The source comparison identifies **1,272 ordinary handler
candidates**, 87 without a candidate and five compatibility-only pairs. The 30 unresolved selectors remain separate.
Internal selectors, cluster-only calls and external-service dependencies retain their original classifications.
[Pinned MachoNet handler dependencies](ordinary-handler-blockers.md)

### Automated validation

- The pinned archive scan took 62.38 seconds. It decoded all 12,789 modules and 171,678 code objects without failures
  and reproduced all 1,929 call sites, the runtime registry and the unresolved selector list.
- The solution build passed in 25.31 seconds with zero warnings or errors. All three new exact cases passed. The
  Abyssal Breacher theory now checks shield depletion and damage carried into the lower layers for any sampled hull.
  Both corrected cases passed after a 7.65-second build and a 10.31-second run.
- The scoped filter covers the Abyssal classes, `QaNodeGraphTests`, `CatalogProviderTests`, `CatalogFittingReadTests`,
  `CharacterLogoffTests`, `MachoNetReadTests` and `DungeonEditor` classes. The isolated
  `HostOperationSharesFittingInputsAndOneConnectionAcrossAwaitAndNestedScopes` test reports three SQL commands
  where it expects two on both this revision and the verified `304f2ea5` baseline. The final scoped filter excludes that method.
  All 79 remaining cases passed in 31.51 seconds after the 7.19-second incremental build.
- The route, catalog and formatting policy suites passed 21, nine and nine checks. The catalog runtime policy passed.
  `Format.ps1 -Check` checked 4,205 files in 64.15 seconds, with a scoped check for the final Breacher test correction.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

Run graph 668 in the stock developer editor and export both CSVs from the Abyssal NPC Spawn Tool.

## Abyssal geometry authoring and assembly taxes

The stock QA tool can generate an original geometry preview in one reserved system and replay a plan that the host issued
to the selected account. The legacy industry editor can change the tax charged by an owned Ammunition Assembly Array.

| Service | Ordinary pairs added |
| --- | --- |
| `abyssal_content_manager` | `GenerateAbyssEncounterContent`, `GenerateContentFromExistingPlan` |
| `facilityManager` | `SetFacilityTaxes` |

Build 3662168 supplies **1,275 ordinary handler candidates** out of 1,364 exact pairs. There are 84 pairs without a
candidate and five compatibility-only pairs. The 30 unresolved selectors remain separate. The 54.82-second scan matched
all 1,929 original call sites, decoded 12,789 modules and 171,678 code objects without failures, and reproduced the
runtime registry and unresolved selector list byte for byte. [QA Abyssal geometry authoring](abyssal.md#qa-abyssal-geometry-authoring)
· [Legacy Ammunition Assembly Array](industry.md#legacy-ammunition-assembly-array)

### Automated validation

- The isolated allocator and migration filter passed three exact cases after a 22.23-second build and a 21.47-second run.
  It checks AD001 under both host configurations and the upgrade from schema 316 to 318.
- The native Abyssal tool and the ammunition array each passed their focused workflow test. Their topic records contain
  the exact filters, affected cases and elapsed times.
- The solution built in 19.06 seconds with zero warnings or errors. The final workflow filter passed all seven cases in
  12.80 seconds. It includes `AbyssalPlaytestTests`, `AbyssalPlaytestAllocationTests`, the schema 316 upgrade case and
  `NativeAssemblyTaxSettlesCorporateAmmunitionAndPausesAtFuelExpiry`.
- The wider Abyssal, dungeon, starbase, industry, translocation, host, logoff and catalog filter passed 177 of 179 cases
  in 170.51 seconds. Both variants of `RepeatedNativeTranslocationsKeepChatConnectedUntilActualPilotLogoff` timed out waiting
  for the initial Local chat join. Both timed out at the same step on verified baseline `5c181309` in 39.02 seconds.
- The route, catalog and formatting policy suites passed 21, nine and nine checks. The catalog runtime policy passed.
  `Format.ps1 -Check` checked 4,221 files and the 140-character limit in 60.84 seconds.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

Create and replay a geometry preview through the stock QA tool. Configure a legacy ammunition array's facility tax and
compare the quote and corporate journal for a completed Antimatter Charge S job.

## Mining fleet clusters and landmark observation

The stock Cluster Visualizer reads the active defenders and enemies of a resident mining fleet. The Warpath event
accepts a reported camera action after checking the selected ship's live position near the mounted Saisio memorial.
Mining fleet targeting and landmark observation each have a separate host option.

| Service | Ordinary pairs added |
| --- | --- |
| `entity` | `GetDebugSpawnPoolFleetEnemyClusters` |
| `seasonManager` | `process_client_event` |

The build 3662168 inventory keeps all 1,364 exact pairs. It has **1,277 ordinary handler candidates**, 82 pairs without
a candidate and five compatibility-only pairs. The 30 unresolved selectors remain separate.
[Resident mining fleet clusters](combat.md#resident-mining-fleet-clusters) ·
[Warpath landmark observation](agency.md#warpath-landmark-observation)

### Automated validation

- The solution built in 17.84 seconds with zero warnings or errors. The integrated filter passed all 171 cases in
  98.07 seconds. It covered Warpath, the landmark contact, NPC mining, combat, aggression, scene updates, bounty
  ownership, regional NPCs, host services, catalog reads and the schema 316 and 318 upgrade cases.
- The exact catalog and schema 318 cases passed in 18.34 seconds after a 27.58-second isolated build. The owning
  feature records list the native exact and neighbor filters.
- The pinned scan took 75.51 seconds. It reproduced all 1,929 caller sites, the runtime registry and the unresolved
  selector list byte for byte. It decoded 12,789 modules and 171,678 code objects without failures.
- The route, catalog and formatting policy suites passed 21, nine and nine checks. Catalog runtime policy passed.
  `Format.ps1 -Check` checked 4,230 files and the 140-character limit in 65.28 seconds.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

Open Cluster Visualizer after triggering an NPC mining response and verify the marked ships. Travel to the Abagawa gate
in Saisio during an enabled Warpath season and report an observation of the memorial.

## Native QA map onboarding messages

The stock QA graph editor can start the installed MAP Onboarding lessons. The server handles
`node_graph.process_client_graph_message` for that pilot's owned graph instance and accepts only messages from the installed
client lesson family. It saves each completed lesson before activating the next one and terminates the client graph on stop
or logoff. [QA map onboarding lesson](catalog.md#qa-map-onboarding-lesson)

Build 3662168 still supplies 1,364 exact pairs. The comparison identifies **1,278 ordinary handler candidates (93.7%)**,
81 pairs without a candidate and five compatibility-only pairs. The 30 unresolved selectors remain separate.

### Automated validation

- The exact `QaMapLessonTests.NativeMapLessonAdvancesOnlyExpectedMountedChildAndResumesAfterCharacterLogoff` test passed
  in 14.89 seconds after a 41.55-second isolated build. Its replay checks cover duplicate completion both after leaving
  the original station and after the last lesson closes. The focused map, QA graph, logoff, catalog and migration tests
  passed all 42 cases in 38.31 seconds.
- The exact schema 320 upgrade case passed in 15.25 seconds after a 58.21-second isolated build. It verifies the new map
  checkpoint table and preserves the previous Warpath observation.
- The isolated solution built in 27.28 seconds with zero warnings or errors. All 38 integration cases passed in 25.96
  seconds across NodeGraphs, character and safe logoff, MachoNet reads, server composition, catalog access, dungeon and
  Abyssal playtests, and the schema 318 and 320 upgrades.
- The pinned route scan took 118.54 seconds. It reproduced the original 1,929 call sites, runtime registry and unresolved
  selector list. All 12,789 modules and 171,678 code objects decoded without failures.
- The route, catalog and formatting policy suites passed 21, nine and nine checks. The catalog runtime policy passed.
  `Format.ps1 -Check` passed in 89.72 seconds across 4,237 files, including the line-width check.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

Start graph 976 from the stock QA editor while docked at an NPC station. Complete a lesson, log off and verify the next
lesson after selecting the same pilot again.

## Legacy directory, sovereignty and account reads

| Feature | Pinned routes |
| --- | --- |
| Legacy lookup | `lookupSvc.LookupOwners`, `LookupCorporations`, `LookupFactions` and the solar-system group of `LookupLocationsByGroup` |
| Sovereignty map | `map.GetCurrentSovData` and its `GetConstellationLPData` companion |
| Character appearance | `paperDollServer.GetMyPaperDollData` and `charMgr.GetPaperdollState` |
| Account and session | `vaultManager.get_account_balance`, `userSvc.GetSessionPlaytimeMinutes` and QA self-lookup through `userSvc.GetUserName` |

Build 3662168's `regionalui/utils.pyj`, `get_session_playtime` at offset 15, requests a scalar number of minutes and
passes it to the regional duration formatter. The reply now reports whole elapsed minutes since the authenticated
MachoNet session began. The clock is monotonic and scoped to the connection. Selecting or logging off a pilot keeps the
same account session, and reconnecting starts a new one. The EVE.js 261108.1 `userService.js` reference
(SHA-256 prefix `ef2e6cded872`) exposes the same zero-argument route.

The [legacy lookup notes](characters.md#legacy-owner-and-solar-system-lookups),
[sovereignty map notes](sovereignty.md#current-sovereignty-map-data),
[appearance and account notes](characters.md#own-appearance-and-qa-account-name), and
[vault notes](industry.md#account-plex-vault-and-market-sale) record the other wire contracts.
The [refreshed MachoNet comparison](../client-routes/README.md) records 902 handler candidates, 36 compatibility-only
candidates, and 426 pairs with no handler candidate. The QA account-name read is owned by the account compatibility handler.

**Automated validation**

- Tool and solution restore passed. The isolated solution build took 1.46 seconds with zero warnings or errors.
- Five exact regressions passed in the 20.87-second shared run. The legacy lookup regression then passed in 23.10 seconds
  after its ticker assertions were corrected for the native byte-string representation.
- The 119.02-second scan decoded all 12,789 modules without failures and reproduced the embedded route catalog byte for
  byte. All 20 route audit, eight catalog policy and nine formatting policy tests passed.
- The focused filter below ran in 81.42 seconds with **107 passed**, one skipped and zero failures. The optional
  headless portrait adapter test was skipped because `EDEN_TEST_CLIENT_ROOT` was unset.
- Style, CSharpier and line-width checks passed with the pre-existing `.artifacts` scratch tree excluded.

```text
FullyQualifiedName~PlexVaultTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~CharacterLogoffTests|FullyQualifiedName~UniversalSearchTests|FullyQualifiedName~CharacterSearchTests|FullyQualifiedName~CharacterSheetServiceTests|FullyQualifiedName~CharacterPortraitTests|FullyQualifiedName~Eden.Protocol.Tests.Maps.SovereigntyTests|FullyQualifiedName~SovereigntyProtocolTests
```

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

None.

## Fleet, facility and QA state reads

Four more pinned routes now use Eden's existing state and rules:

| Route | Existing state |
| --- | --- |
| `beyonce.GetFleetState` | Current target tags visible to the fleet member in space |
| `facilityManager.GetFacilityTaxes` | The effective tax rate for an accessible industry facility |
| `planetMgr.GMGetSynchedServerState` | The QA pilot's synchronized colony on the planet bound to that connection |
| `agentMgr.GetPlausibleMissionIDs` | Mission IDs from the existing offer catalog for the agent in the QA picker |

The mission picker lookup ends at the list of eligible templates. The separate offer command remains a follow-up.
The [refreshed route inventory](../client-routes/README.md) records 892 handler candidates, 35 compatibility-only candidates,
and 437 pairs without a handler candidate.

Build-specific wire evidence is in the [fleet tag notes](fleets.md#fleet-target-tags-november-14-2026),
[facility tax notes](industry.md#facility-tax-reads), [planetary QA notes](planetary.md#qa-planetary-simulation-verification),
and [mission picker notes](agents.md#qa-mission-picker).

**Automated validation**

- Tool and solution restore passed. The isolated solution build passed in 1.00 second with zero warnings and errors.
- The exact methods passed all six cases across three runs of 10.20, 10.03 and 10.04 seconds.
- The focused filter below passed all **120 tests** in **81.62 seconds**.
- The pinned client scan took 62.00 seconds, decoded all 12,789 modules without failures and reproduced the runtime
  route registry byte for byte. All 20 route audit, eight catalog policy and nine formatting policy tests passed.
  Style, CSharpier and line-width checks passed with the pre-existing `.artifacts` scratch tree excluded.

```text
FullyQualifiedName~CooperativeFleetTests|FullyQualifiedName~SpatialModuleOperationTests|FullyQualifiedName~IndustryFacilityLookupTests|FullyQualifiedName~PlanetaryProtocolTests|FullyQualifiedName~MissionCatalogLookupTests|FullyQualifiedName~AgencyAgentTests
```

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

None.

## Routes backed by existing Eden operations

The follow-up to the pinned client audit adds dispatch for eleven MachoNet calls and two public gateway request types:

| Existing capability | Routes |
| --- | --- |
| Flight and targeting | `beyonce.CmdSteerDirection`, `dogmaIM.RemoveTargets` |
| Fitting and inventory | `dogmaIM.GetRequiredSkillLevels`, `dogmaIM.ShipOnlineModules`, `invbroker.IsMyItemAtDockableLocation`, bound asset safety `GetPriceForItems` |
| Catalog geography | `stationSvc.GetSolarSystem` |
| Corporation and character lookup | `corpmgr.GetAggressionSettingsForCorps`, `lookupSvc.LookupCharacters`, `lookupSvc.LookupEvePlayerCharacters`, `lookupSvc.LookupNoneNPCAccountOwners` |
| Public gateway | `eve_public.achievement.reward.api.GetUnclaimedRequest`, `eve_public.user.license.api.GetRequest` |

The [refreshed MachoNet comparison](../client-routes/README.md) identifies 888 handler candidates, 35 compatibility-only
candidates and 441 pairs with no handler candidate. The [gateway comparison](../client-routes/gateway.md) identifies
57 handler candidates and 238 request types without one. The same pinned archive supplies both runtime registries.

**Automated validation**

- Tool and solution restores passed. The solution build passed in 7.95 seconds with zero warnings or errors.
- Exact route tests passed after correcting fixture assumptions about target limits, item ownership and starter fitting state.
  The combined filter below passed all **195 tests** in **53.43 seconds**, including the corrected cases.
- The 49.80-second MachoNet scan confirmed all eleven candidate changes, zero decode failures and an identical runtime
  route registry. The gateway scan confirmed both adapter matches. All 20 route audit, 8 catalog policy and 9 formatting
  policy tests passed. Style, CSharpier and line-width checks passed with the pre-existing `.artifacts` scratch tree excluded.

```text
FullyQualifiedName~FlightSessionTests|FullyQualifiedName~TargetingTests|FullyQualifiedName~PilotTrainingTests|FullyQualifiedName~GatewayRequestsTests|FullyQualifiedName~DockedServicesTests|FullyQualifiedName~StationDirectoryTests|FullyQualifiedName~CargoContainerAssemblyTests|FullyQualifiedName~AssetSafetyTests|FullyQualifiedName~CorporationMembershipTests|FullyQualifiedName~CharacterSearchTests|FullyQualifiedName~TypedCallResultTests
```

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

None.

## Pinned client route recognition, November 29, 2026

Eden embeds the audited MachoNet service/method pairs from pinned Windows build **3662168** in
[`PilotSessions/client-routes.tsv`](../../src/Eden.Protocol/PilotSessions/client-routes.tsv). If account or selected-pilot
dispatch falls through, an exact match produces a `Known client route not handled` diagnostic under `EDEN_VERBOSE_LOGGING=1`.
This applies to named calls and resolved object references, including first calls bundled into a bind request. The
placeholder ends the request with the native unsupported-destination error before issuing a binding.
Implemented handlers and existing compatibility replies retain precedence. Some handlers own validation for a whole service,
so a route rejected by an existing guard can still return that handler's usual error.

The [MachoNet inventory](../client-routes/README.md) covers 12,789 modules, 171,678 code objects and 1,364 route pairs.
The Eden source comparison found 452 pairs without a handler candidate and 35 pairs with compatibility-only candidates. The
[`routes.json`](../client-routes/routes.json) records client module, function and bytecode offsets for every discovered pair.
`no-handler-found` is a source comparison result. A handler candidate can still cover only some locations, arguments or pilot
roles. The audit includes QA, developer and feature-flagged call sites. The [unresolved selectors](../client-routes/unresolved.csv)
record 30 dynamic dispatch sites where the receiver or method could not be established statically.

The frozen scan records `machoNet.NoBlock` at bytecode offset 279 in `ResolveGPCS.NotifyUp` (`f276d3bd94ee`). The pinned
`ServiceCallGPCS.pyj` (`af589b61f050`) implements `NoBlock` as a local property that creates a nonblocking service proxy.
The call then invokes `ForwardNotificationToNode` on that proxy. This entry remains in the historical denominator for comparisons.

The [public gateway inventory](../client-routes/gateway.md) separately records 295 protobuf request types, with 240 lacking
a matching Eden adapter. The gateway logs a known unimplemented request when that type produces status 501. Native-only
callers and external HTTP services require separate evidence.

The existing compatibility replies include acknowledgments for activity status, milestone logon and client statistics.
Those routes already have dispatch owners. Their behavioral limits are tracked separately from missing dispatch entries.

The staged client copy contains Eden add-ons and module changes. The scanners use the original archive with SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. EVE.js **261108.1** service registration and bound object
dispatch were checked against the local `serviceManager.js` snapshot (SHA-256 prefix `7e4dbeeb079a`). The pinned client supplies
the route names. Carbon Blue remains the serialization reference for the existing native error response.
[EVE.js reference](https://github.com/evejs-emu/evejs) ·
[Carbon Blue Marshal.cpp, fcbf0c2e](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp) ·
[EVE University Neocom feature context](https://wiki.eveuniversity.org/Neocom)

Refresh the MachoNet evidence and runtime registry together from the repository root with xdis 6.3.0 installed:

```powershell
python tools/Audit-ClientRoutes.py `
  --archive 'E:\EdenDev\downpatch-3662168\tq\code.ccp' `
  --output docs/client-routes `
  --registry-output src/Eden.Protocol/PilotSessions/client-routes.tsv
```

**Automated validation**

- The pinned MachoNet scan completed in 60.43 seconds with zero decode or analysis failures. The gateway scan reproduced its
  CSV and runtime registry byte for byte in 6.37 seconds. All 20 Python audit tests and both Python policy suites passed.
- Tool and solution restore passed. The isolated solution build took 14.18 seconds with zero warnings or errors.
- Style, CSharpier and line-width checks passed with the pre-existing `.artifacts` scratch tree excluded. The standard
  formatting command also scans that scratch tree and reported unrelated generated files.
- The exact placeholder tests passed all 3 cases in 8.01 seconds. The focused filter
  `FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.TypedCallResultTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotServicesTests|FullyQualifiedName~PilotBindingsTests|FullyQualifiedName~CharacterLogoffTests|FullyQualifiedName~Eden.Protocol.Tests.Gateway`
  passed all 94 cases in 20.88 seconds. This covers exact matching, handler precedence, bound failures, selection and
  logoff, the native MachoNet destination error, and the gateway 501 envelope.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

None.

## Faction warfare map zone information, November 29, 2026

The factional warfare info panel calls `map.GetFacWarZoneInfo(factionID)` to look up `systemUpgradeLevel` by solar system ID.
The pinned client also reads `factionPoints` and `maxWarZonePoints` when calculating the LP donation tax. The map service
returns a `util.KeyVal` with the faction ID and zero upgrade levels for every system in its warzone. It counts one point per
occupied system toward the faction score and six possible points per warzone system.

**References.** Build 3662168 `code.ccp` (SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`)
reads the upgrade map in `facWarSvc.pyj` (`GetSolarSystemUpgradeLevel`, offset 86) and the points in
`facwarCommon.pyj` (`GetDonationTax`, offsets 64 and 73).
The point totals follow the EVE.js `buildZoneInfo` implementation in `fwQueryPayloads.js` (SHA-256 prefix `fb504cd7b163`).
The `util.KeyVal` map shape is also used by [EVE.rs `GetFacWarZoneInfo`](https://github.com/Fokiiiiiii/eve.rs/blob/b18848f1d55adbb80bd6733f5d5e71c5ef41c0fb/dotnet/src/Eve.Services.Station/StationService.cs#L372-L378).

**Automated validation.** `FactionWarzoneProtocolTests.MapFactionWarzoneInfoIncludesUpgradeLevelsAndDonationTaxInputs`
covers the map shape, both sides of the warzone, the point totals and malformed arguments.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open the factional-warfare info panel in an occupied warzone system and confirm its upgrade level loads.

## Corporation goal creation and persistence, November 29, 2026

The later [corporation projects record](corporations.md#corporation-projects-and-freelance-jobs) adds automatic
contributions, funded rewards and native claims to the original manual lifecycle below.

The pinned client sends `eve_public.goal.api.CreateRequest` when a Project Manager creates a corporation goal. Eden
now saves goal definitions, progress and lifecycle state in the resident world, with a ten-active-goal limit.
Authenticated corporation members can read their corporation's goals; active/inactive reads are paged, and goal
details survive checkpoints. A successful creation publishes the pinned `eve_public.goal.api.CreatedNotice` to the
creator's character with the committed goal snapshot. Project Managers can manually set progress, close goals and
delete them; committed changes publish the pinned `ProgressedNotice`, `CompletedNotice`, `ClosedNotice` and
`DeletedNotice` lifecycle messages so connected clients can refresh goal state. Unlimited `MineOre` and `HarvestGas`
goals advance atomically with mining settlement; collected yield includes critical bonus and excludes residue. Eden saves
per-character contribution totals and returns them through the corporation goal contributor summary requests. Mining
queues `ProgressedNotice`, `ContributedNotice`, and, on completion, `CompletedNotice` for the account's gateway notice
stream. The bounded transient queue delivers them on the existing one-second notice stream; goal reads remain the
recovery path after disconnect or notice-buffer overflow. `GetMineWithRewardsRequest` remains empty and requests that
include reward pools are rejected with 501 rather than silently discarding promised payouts.
Create requests require a contribution selector the pinned client can display. Goals saved with an empty or unreadable
selector appear as manual goals so members can still access them.

The pinned public-gateway client normally replaces its game-login ticket with a development token when the user
identity arrives. Eden's signed login adapter keeps the game-login ticket in use. Gateway access starts after the
game login challenge succeeds and ends with that game connection. The gateway derives account identity from the
registered ticket, and account-scoped handlers verify that the selected pilot belongs to the account. The gateway
envelope preserves the client's tenant, authenticated-user and active-pilot fields.
Goal-request 401 responses distinguish an unrecognized or missing bearer from a missing active character without
exposing token values.

**Reference.** [EVE.js `corpGoalsProto.js`](https://github.com/evejs-emu/evejs/blob/a57aa32437710af8e2eb2e1360fbc88b8b65c42f/server/src/_secondary/express/gatewayServices/corpGoalsProto.js). The create request, response, goal attributes, and `CreatedNotice` (`id=1`, `goal=2`), `DeletedNotice` (`goal=1`), `ClosedNotice` (`goal=1`, `closer=2`), `CompletedNotice` (`goal=1`) and `ProgressedNotice` (`goal=1`, `current_progress=2`) fields were verified against pinned client build **3662168**, including the `goalMessenger` subscription and corporation goal form.

**Automated validation.** `GatewayRequestsTests` covers creation and lifecycle notices, palette account ownership, malformed inactive timespans, manager authorization, native response shapes, state filters, checkpoint persistence, empty corporation reads, capacity and reward-request rejection. `GatewayTransportTests.LocalDevelopmentGatewayUsesBearerAccountForGoalAccess` covers the production HTTP/2 request and notice streams, including rejection of client context without a gateway credential; `ProofBoundGatewayCredentialExpiresWithItsGameConnectionLease` covers session expiry.

After syncing with `main`, the focused `GatewayRequestsTests` and `LocalDevelopmentGatewayUsesBearerAccountForGoalAccess` filter matched 43 tests; all passed. Build took 31.71 seconds and tests took 28.21 seconds. `Format.ps1 -Check` passed, including the 140-character line-width check.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Create a no-reward goal in Corporation Goals, verify it appears after relog, update its progress, and close it.

### Mining contribution notices, December 1, 2026

Mining settlement now queues gateway notices after the mining transaction commits. The existing gateway notice stream
delivers `ProgressedNotice` for the corporation-wide total and `ContributedNotice` for the miner's personal contribution;
completion also queues `CompletedNotice`. These notices target the corporation, not only the miner's character. Mining
captures distinct member account IDs in the same world transaction as the progress update, then queues the notice for the
contributing account and other corporation members with an active gateway notice stream. Stream registration is released
when the authenticated subscription ends. This keeps fan-out bounded to connected members; an offline member reads the
current saved contributor summaries when opening or refreshing the page. The bridge retains its per-account queue limits
and ordering, uses notice types handled by the pinned client, and avoids sending goal payloads over the game-connection
notification channel. Build **3662168**'s generated `eve_public.public.proto` descriptor defines
`Notice.TargetGroup.corporation` as field 5 (`uint32`), which is now represented in Eden's envelope schema.

**Automated validation (December 1 follow-up).** The solution built with zero warnings or errors in 32.49 seconds.
The filter `FullyQualifiedName~Eden.Protocol.Tests.Gateway.GatewayRequestsTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTests`
passed 106 cases in 66 seconds. The exact
`FullyQualifiedName=Eden.Protocol.Tests.Gateway.GatewayTransportTests.LocalDevelopmentGatewayUsesBearerAccountForGoalAccess`
test passed in 6 seconds. These verify the different-account mining notification, corporation audience, active-stream
filtering, progress payload, gateway registration lifecycle, existing notice behavior and mining persistence.
`Format.ps1 -Check` passed in 12.38 seconds.

**Automated validation (November 29 milestone).** The full solution build passed with zero warnings or errors. The exact focused selection
`FullyQualifiedName=Eden.Protocol.Tests.Gateway.GatewayRequestsTests.GameConnectionGoalNoticesReachTheAuthenticatedGatewayNoticeStream|FullyQualifiedName~Eden.Protocol.Tests.Sovereignty.SovereigntyActivityBoundaryTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTests`
passed 144 tests with zero skips. It verifies account-targeted notice enqueue/drain, payloads, ordering and queue clearing,
alongside the affected mining and corporation-goal behavior.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer check:** Open a corporation goal's Participants page in a second account with an active notice
stream, mine toward that goal from another member account, and verify that both the overall progress and participant
list update without reopening the page.

## Freelance project manager reads, November 29, 2026

The later [corporation projects and freelance jobs record](corporations.md#corporation-projects-and-freelance-jobs)
documents the persistent gameplay that superseded these compatibility replies.

The pinned client requests `GetAllActiveRequest`, `GetCreationLimitsRequest` and `GetCreationPricesRequest` while updating the corporation project manager. Eden does not persist freelance projects, so it returns an empty active-project list, typed zero-capacity limits and a typed empty prices message instead of 501. No project capacity or fee values are advertised; creation and other freelance mutations remain unsupported.

**Reference.** Build **3662168** `freelanceprojects.client.messenger.get_all_managed`, `get_creation_limits` and `get_creation_prices`; response fields are verified against `eve_public.freelance.project.api.requests_pb2` and `eve_public.freelance.project.project_pb2`.

**Automated validation.** `Eden.Protocol.Tests.Gateway.GatewayRequestsTests.FreelanceManagerReadsReturnEmptyProjectsAndDisabledCreationLimits` covers all three native response types and malformed limits requests.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open the Corporation Projects panel and verify its active count and capacity summary load without an exception.

## Pirate suppression threshold reads, November 29, 2026

The Insurgency client requests stage thresholds before reading suppression progress. Eden returns five thresholds
in equal fifths for both corruption and suppression, following the EVE.js `insurgencyGatewayService.js` baseline
(SHA-256 prefix `4af0d0c6798b`). In pinned build 3662168, `corruptionSuppressionSvc.pyj` compares the current stage
to `len(thresholds) - 1` in `IsCurrentSystemFullyCorrupted` (offsets 58–77), so an empty list marks stage zero
as fully corrupted. System-info reads return stage zero and zero progress. Eden does not simulate Insurgency progression.

**Automated validation.** `GatewayRequestsTests.CorruptionAndSuppressionThresholdRequestsReturnFiveStages`
and `SuppressionSystemInfoUsesTheZeroStageBaseline` cover response shapes and malformed input.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open a station in an insurgency region and confirm corruption/suppression state loads without an exception.

## Structure paintwork solar-system read, November 29, 2026

The client polls `eve_public.cosmetic.structure.paintwork.api.GetAllInSolarSystemRequest` and expects a
`GetAllInSolarSystemResponse` containing `paintworks`. Corporation structure-design panels also request
`GetAllOwnedByCorporationRequest` and expect a `GetAllOwnedByCorporationResponse` containing `licenses`.
Eden does not persist structure paintwork or corporation paintwork licenses, so both reads return correctly
typed empty collections instead of HTTP 501. License issue/revoke operations remain unsupported.

**Automated validation.** `Eden.Protocol.Tests.Gateway.GatewayRequestsTests.StructurePaintworkReadReturnsAnEmptySolarSystemCollection`
covers the solar-system response and `StructurePaintworkCorporationLicenseReadReturnsAnEmptyCollection` covers
the corporation response; both validate malformed payload handling.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open a structure in the client and confirm the cosmetic-state poll completes without an exception.

## Restricted stargate system list, November 29, 2026

The client's Emanation Lock read calls `eve_public.stargate.lock.api.GetRestrictedSystemsRequest` and expects
a response containing `solarsystems`. The unsupported gateway response left the client with `None`, causing
`get_restricted_systems_request` to fail when it accessed that field. Eden does not persist stargate locks, so
the gateway now returns a valid empty `GetRestrictedSystemsResponse`. Other stargate-lock operations remain
unsupported.

**Automated validation.** `Eden.Protocol.Tests.Gateway.GatewayRequestsTests.RestrictedStargateSystemsReadReturnsAnEmptyNativeList`
covers the empty response, malformed payload and unsupported sibling request.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open the Emanation Lock panel and confirm its restricted-system list loads without a client exception.

## Ping service keepalive reply, November 29, 2026

The client periodically calls `pingService.Ping` with no arguments to keep its MachoNet connection alive. The
account session handler answers this exact call with Python `None`. The router removes the native `machoVersion`
keyword before dispatch. Calls with arguments receive the native unsupported response.

**Automated validation.** `Eden.Protocol.Tests.PilotSessions.AccountCompatibilityTests.PingServiceAcceptsKeepaliveCallsBeforeAndAfterPilotSelection`
checks the native call shape both before and after pilot selection. The session-stall replay expects the ping to
complete with a normal call response.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Module, fitting and combat audit

The audit started at Eden `7ac09a13` and fixed 13 defects. The topic records include the client call sites and
reference implementation evidence.

- [Capacitor booster cycle and reload HUD](fitting.md#capacitor-booster-cycle-and-reload-hud)
- [Remote fit preview and fitting receipts](fitting.md#remote-fit-preview-and-fitting-receipts)
- [Weapon bank grouping and ammunition holds](fitting.md#weapon-bank-grouping-and-ammunition-holds)
- [Target cancellation, assistance and encounter damage accounting](combat.md#target-cancellation-assistance-and-encounter-damage-accounting)

### Automated validation

The focused selection matched 17 cases. On baseline `7ac09a13`, 16 cases reproduced the defects and the
unmatched-engagement control passed in 13.33 seconds. All 17 cases passed with the fixes in 18.16 seconds.
The adjacent selection recorded 447 passes in 299.23 seconds and exposed two outdated logistics-hull assertions.
Both assertions also failed at `7ac09a13`. They now check the current admission policy while retaining the
remote-assistance effect checks. The two corrected cases and 37 cargo-container cases passed in 20.50 seconds,
bringing the combined adjacent coverage to 486 passing cases. The full suite was outside the selected filters.

The final solution build took 51.32 seconds and finished with zero warnings or errors. `Format.ps1 -Check`
passed in 88.64 seconds in the isolated verification worktree. The catalog setup and formatting policies
passed 8 and 9 cases respectively.

<details>
<summary>Test filters</summary>

Prefix each suffix with `Eden.Protocol.Tests.` and join the `FullyQualifiedName` selectors with `|`.
The focused selection uses `=`.

```text
Ammunition.CapacitorBoosterTests.NativeBoosterReloadKeepsTheChargeHiddenUntilItsPaidWindowCompletes
Ammunition.CapacitorBoosterTests.NativeBoosterCyclePublishesThePaidDurationWhenOverloadChanges
Combat.WeaponBankTests.NativeWeaponGroupingChecksTheLoadedChargeTypeAndQuantity
Combat.WeaponBankTests.LinkAllRetainsTheExistingWeaponBankMaster
Combat.WeaponBankTests.NativePartialBankUnloadTreatsQuantityAsOneTotal
Ammunition.AmmunitionTests.NativeManualReloadUsesTheNamedAmmunitionHoldAndPreservesItsCapacity
Targeting.TargetingTests.RemovedSharedScanCannotTurnIntoALockWhileTheTargetIsStillVisible
Combat.RemoteAssistanceTests.HighSecurityAssistanceToASuspectAppliesTheCriminalTimerAndSchedulesConcord
Combat.RemoteAssistanceTests.OnlyLiveSharedEngagementsAllowAssistanceUnderFullSafety
Exploration.AbyssalTests.ThreeRoomsRequireKillsAndReturnWithCheckpointedRewards
Fittings.ApplyFittingTests.NativeGhostFittingReadsTheOwnedRemoteShipAndItsLoadedCharges
Fittings.ApplyFittingTests.AvailableTurretSlotsReflectOccupiedHardpointsEvenWhenTheTurretIsOffline
Fittings.ApplyFittingTests.FittingAUnitFromACustomVolumeStackPreservesItsVolumeAndReceipt
```

The adjacent selection uses `~`.

```text
Ammunition.
Combat.WeaponBankTests
Combat.PilotTurretTests
Combat.PilotMissileTests
Combat.PilotCombatTests
Combat.RemoteAssistanceTests
Combat.RemoteAssistanceRuleTests
Combat.ConcordTests
Targeting.TargetingTests
Exploration.AbyssalTests
Fittings.ApplyFittingTests
Persistence.InactiveShipInventoryTests
Thermal.RemainingModuleHeatTests
Thermal.OverloadFittingTests
Persistence.PassiveFittingTests
Thermal.MissileHeatTests
```

The follow-up filter uses `=Combat.RemoteAssistanceTests.AdmittedLogisticsHullsHaveOperationalRemoteAssistanceSelectors`
and `~Inventory.CargoContainerAssemblyTests`, with the same namespace prefix.

</details>

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

1. Overheat a repeating capacitor booster and toggle heat off while it is cycling.
2. Use the booster's last charge with auto-reload enabled. Watch the completed cycle, reload sweep, and new charge count.
3. Use Ghost Fitting on an owned ship with loaded charges at a remote station.

## Third emulator bug audit

The third audit started at Eden `0ae8c93f` and fixed 13 defects. The topic records describe the behavioral changes and the
related pinned-client, EVE.js and CCP evidence.

- [Militia membership statistics and navy pursuit recovery](faction-warfare.md#militia-membership-statistics-and-navy-pursuit-recovery)
- [Local Skyhook and resource system resolution](sovereignty.md#local-skyhook-and-resource-system-resolution)
- [Salvage targets and repair drone safety](drones.md#salvage-targets-and-repair-drone-safety)
- [Standup fighter tubes across operators](capital-logistics.md#standup-fighter-tubes-across-operators)
- [Docked progression items and skill queue refresh](characters.md#docked-progression-items-and-skill-queue-refresh)
- [CONCORD exchange location](industry.md#concord-exchange-location)
- [Station repair for carried hulls and fittings](fitting.md#station-repair-for-carried-hulls-and-fittings)
- [Fleet boosts during same-system translocation](navigation.md#fleet-boosts-during-same-system-translocation)

### Automated validation

The 13 exact-method selectors matched 17 cases. On baseline `0ae8c93f`, the 13 regressions failed and the four controls
passed in 15.45 seconds. All 17 cases passed with the fixes in 20.05 seconds. A pre-existing loyalty store fixture still expected
an overflow when an existing reward stack was full. The baseline reproduced that failure. The updated fixture verifies a separate
reward stack, the original stack, both balances, the required items and a single payment receipt. Together with the
`Market.LoyaltyStoreTests` class, the exact-method selection passed all 40 cases in 19.62 seconds.

The broader affected-feature selection ran 671 cases in 408.35 seconds. Its only failure was the old loyalty fixture.
The broader run passed all 644 cases outside that class, and the rerun passed all 27 cases in the updated loyalty class.

The solution built with zero warnings or errors. The catalog setup policy (8 tests) and formatting policy (9 tests) passed.
The full formatting check passed in an isolated checkout in 39.11 seconds, checking 3,342 files and the 140-column limit.

<details>
<summary>Test filters</summary>

Prefix each suffix with `Eden.Protocol.Tests.` and join the `FullyQualifiedName` selectors with `|`.
The exact-method selection uses `=`.

```text
Repair.RepairTests.StationRepairsUseTheLocationOfTheCarrierHoldingTheHull
Flight.TranslocationTests.SameSystemTranslocationPreservesCommandBurstsAfterNpcUndock
Sovereignty.SovereigntyResourceBoundaryTests.LocalSkyhooksUseTheDockedOrUndockSystemInsteadOfTheSavedNpcStation
FactionWarfare.MilitiaProgressionTests.BiomassDropsMilitiaHeadcountsAndKeepsHistoricalActivityAcrossCheckpoint
FactionWarfare.MilitiaNavyTests.PursuitWaitsAcrossReopenAndDeploysOnlyOneLiveWingPerGrid
Persistence.ImplantTests.ProgressionItemsUseTheCurrentUpwellHangarInsteadOfThePreviousNpcStation
PilotSessions.FreeSkillPointServiceTests.QueueSnapshotPublishesExternallyRemovedSkillsBeforeAcknowledgingTheRevision
Market.LoyaltyStoreTests.RejectedConcordExchangesPreserveBothIssuerBalances
FactionWarfare.MilitiaProgressionTests.DirectEnlistmentCountsThePilotWithoutEnlistingTheirCorporationInStatistics
Combat.UtilityDroneIntegrationTests.AutomaticSalvageKeepsItsCycleOnTheAssignedWreckUntilItDisappears
Combat.UtilityDroneIntegrationTests.SalvageDroneStartsWorkingAtTheResidentTractorPositionBeforeItIsCheckpointed
Combat.UtilityDroneIntegrationTests.RepairDroneCancelsCleanlyWhenTheTargetDroneOwnerBecomesCriminalBeforeFirstCycle
Structures.StandupFighterTests.ASecondStructureManagerCannotLoadAnOccupiedTubeUntilItsSquadronLands
```

The broader affected-feature selection uses `~`.

```text
Repair.RepairTests
Flight.TranslocationTests
Flight.TranslocationTargetTests
Flight.GateCloakTests
Sovereignty.SovereigntyResource
FactionWarfare.MilitiaProgressionTests
FactionWarfare.MilitiaNavyTests
FactionWarfare.MilitiaEnlistmentTests
FactionWarfare.MilitiaOrganizationTests
Combat.UtilityDrone
Combat.DroneEquipmentTests
Structures.StandupFighterTests
Flight.CapitalTravelTests.Archon
Persistence.ImplantTests
Persistence.PilotSkillBookTests
Persistence.BoosterTests
Persistence.BoosterTimingTests
PilotSessions.BoosterServiceTests
PilotSessions.FreeSkillPointServiceTests
Market.LoyaltyStoreTests
Market.LoyaltyStoreSkinLicenseTests
PilotSessions.LoyaltyWalletServiceTests
```

</details>

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Second emulator bug audit

The second audit began at Eden `7efbc04d` and fixed 15 defects. The topic records preserve the behavioral changes,
local EVE.js references and relevant pinned-client evidence for build 3662168.

- [Abyssal cooperative admission and trace expiry](abyssal.md#cooperative-admission-and-exact-trace-expiry)
- [Wormhole travel after NPC undock](wormholes.md#wormhole-travel-after-npc-undock)
- [Lost probe reconnection](information.md#lost-probe-reconnection)
- [NPC station contract hull location](contracts.md#npc-station-contract-hull-location)
- [Customs access, tax quotes and transit routes](planetary.md#customs-access-tax-quotes-and-transit-routes)
- [Calendar invite retention and retired mail participants](social.md#calendar-invite-retention-and-retired-mail-participants)
- [Clone jump station cache updates](characters.md#clone-jump-station-cache-updates)
- [Missile contact after undocking and disconnecting](combat.md#missile-contact-after-undocking-and-disconnecting)
- [Ship insurance cancellation deadline](inventory.md#ship-insurance-cancellation-deadline)
- [Interrupted checkpoint file recovery](performance.md#interrupted-checkpoint-file-recovery)

### Automated validation

The 16 exact-method selectors matched 18 cases. On baseline `7efbc04d`, 17 failed and the explicit-system
missile control passed in 15.67 seconds. On the corrected revision, all 18 passed in 17.93 seconds.
The solution built with zero warnings or errors. The 25 affected-feature selectors passed all 407 cases in 192.25 seconds.
The Python catalog and formatting policy suites passed all 17 cases. The complete formatting and line-width checks passed in
an isolated checkout in 37.66 seconds, including restore.

<details>
<summary>Test filters</summary>

Prefix each suffix with `Eden.Protocol.Tests.` and join the `FullyQualifiedName` selectors with `|`.
The exact-method selection uses `=`.

```text
Combat.PilotMissileTests.OfflineVictimRemainsHittableAndItsPvpDeadlineExtendsAtImpact
Persistence.IncrementalCheckpointTests.StartupReclaimsAbandonedCheckpointFilesRegardlessOfCaptureMode
Persistence.InsuranceTests.PolicyExpiresAtItsDeadlineEvenIfTheClientSendsACancelRequest
PilotSessions.CalendarContactPolicyTests.ExistingBlockedInviteeDoesNotPreventRemovingAnotherGuest
PilotSessions.JumpCloneServiceTests.NativeUnboardAndCloneJumpReplaceTheCapsuleAndReleaseOldStationReferencesBeforeTheSessionDelta
PilotSessions.MailContactPolicyTests.BiomassedRecipientCannotReceivePaidRepliesToHistoricalMail
PilotSessions.MailingListServiceTests.OwnerBiomassRetiresTheListAndPreservesHistoricalMessagesAcrossReopen
Persistence.MailingListLifecycleTests.StartupRetiresLegacyMailingListsOwnedByBiomassedPilots
Exploration.WormholeTravelTests.WormholeJumpAcceptsTheSystemInferredFromAnNpcStationUndock
Exploration.AbyssalCooperativeTests.TraceOwnerCanStillEnterAfterAMateStartsTheRunAndAnotherDeploymentIsRejected
Exploration.AbyssalTests.ExpiredAbyssalRunStopsAdvertisingItsTraceAndActiveStateBeforeSettlement
Exploration.ProbeScanningTests.ReconnectReplaysAlreadyPublishedProbesWithoutConsumingMoreCharges
PilotSessions.ContractServiceTests.NpcStationContractsExcludeHullsDockedAtUpwellStructures
Planetary.PlanetaryProtocolTests.CustomsOfficeWindowAndLaunchpadTransfersWorkAwayFromShipCargoRange
Planetary.PlanetaryProtocolTests.CustomsTransferWithAnOutdatedQuoteRequiresConfirmationAtTheNewRate
Planetary.PlanetaryIndustryTests.SchematicChangesPreservePlanetaryTransitRoutes
```

The affected class selection uses `~`.

```text
Combat.PilotMissileTests
Combat.CrimewatchTests
Persistence.IncrementalCheckpointTests
Persistence.LiveWorldTests
Persistence.InsuranceTests
PilotSessions.InsuranceServiceTests
PilotSessions.CalendarContactPolicyTests
PilotSessions.CalendarServiceTests
Persistence.CalendarTests
PilotSessions.JumpCloneServiceTests
PilotSessions.MailContactPolicyTests
PilotSessions.MailingListServiceTests
Persistence.MailingListLifecycleTests
Persistence.CharacterDeletionTests
Exploration.Abyssal
Exploration.WormholeTravelTests
Exploration.WormholeLifecycleTests
Exploration.ProbeScanningTests
PilotSessions.ContractServiceTests
PilotSessions.ContractAssetServiceTests
Persistence.ContractAssetTests
Planetary.PlanetaryProtocolTests
Planetary.PlanetaryIndustryTests
Planetary.CustomsConfigurationTests
Planetary.PlanetaryConfigurationTests
```

</details>

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

None.

## Emulator bug audit

The audit fixed 16 player-facing and host defects in Eden. The topic records explain the corrected behavior and preserve the
relevant build 3662168 and EVE.js evidence.

- [Launcher credential deadlines](startup.md#launcher-credential-deadlines)
- [Maintenance and checkpoint failure isolation](performance.md#maintenance-and-checkpoint-failure-isolation)
- [Market delivery and industry job corrections](industry.md#market-delivery-and-industry-job-corrections)
- [Live organization mail and mailbox selection](social.md#live-organization-mail-and-mailbox-selection)
- [Fleet departure and bridge notifications](fleets.md#fleet-departure-and-bridge-notifications)
- [Cynosural cycles and travel restrictions](navigation.md#cynosural-cycles-and-travel-restrictions)

### Automated validation

Against the original `63ec0c4f` server, 23 of the 25 focused cases failed in 16.73 seconds. The two industry resume
controls passed. All 25 cases passed against the corrected server in 22.48 seconds using the same exact-method selection.

The solution built with zero warnings or errors. The 22-class follow-up filter passed 406 cases in 385.42 seconds,
with one optional Rhea acquisition case skipped because `EDEN_CAPITAL_MARKET_CATALOG` was unset. This selection covered
launcher authentication, checkpointing, industry and markets, corporation wallets, mail, fleets, flight and structures.
The Python catalog and formatting policy suites passed all 17 cases.
The full formatting and line-width checks passed in a clean checkout in 38.81 seconds, including restore. The working checkout
contains a local `.artifacts` archive that CSharpier also scans.

<details>
<summary>Test filters</summary>

Prefix each suffix with `Eden.Protocol.Tests.` and join the `FullyQualifiedName` selectors with `|`.
The exact-method selection uses `=`.

```text
Launcher.LauncherAccountTests.RefreshedAccessExpiresAtTheRememberedSessionDeadline
Launcher.LauncherApiTests.LaunchReplyReportsTheExactTicketDeadlineNearSessionExpiry
Economy.EconomicLifecycleTests.FailedMarketDemandDoesNotBlockBeltRenewal
Persistence.LiveWorldTests.SlowCheckpointStaysSuccessfulWhenTheLogSinkThrows
Market.StandardMarketTests.StationAsksClearAfterUndockingWhileSystemAndRegionAsksRemain
Market.CorporationMarketSaleTests.NativeCorporationSaleCreditsTheDivisionAndPreservesTheUnsoldStockAcrossCheckpoint
Market.PersonalMarketTests.FullHangarStackDoesNotPreventDeliveryOfPurchasedItems
Structures.StructureTests.ManufacturingUsesEngineeringBonusesAndPausesAtTheExactFuelDeadlineAcrossReopen
PilotSessions.MailServiceTests.MissingReplacementMaskLeavesExistingMailLabelsIntact
Alliances.AllianceSocialTests.AllianceMailSnapshotsRecipientsAndCalendarChecksLiveMembershipAcrossReopen
PilotSessions.CooperativeFleetTests.FleetDepartureStillNotifiesClientAfterPendingEventsOverflow
Flight.CapitalTravelTests.CovertMobileBeaconSupportsFleetPortalWithHostFuel
Flight.CapitalTravelTests.JumpPortalPublishesAndRejectsRepeatActivationWithAnImplicitOriginSystem
Flight.CapitalTravelTests.CynosuralFieldRemainsActiveWhenItsEmitterUndocksFromTheLocalStation
Flight.CapitalTravelTests.MicroJumpSettlementHonorsPanicAppliedDuringSpool
Flight.GateCloakTests.DeveloperTranslocationEndsGateCloakInSpaceAndWhenDocking
```

The class selection uses `~`.

```text
Launcher.LauncherAccountTests
Launcher.LauncherApiTests
Launcher.LoginTicketCheckpointTests
Launcher.LauncherCleanupTests
Launcher.PasswordConcurrencyTests
Hosting.ServerServicesTests
Persistence.LiveWorldTests
Persistence.IncrementalCheckpointTests
Economy.EconomicLifecycleTests
Market.StandardMarketTests
Market.PersonalMarketTests
Market.CorporationMarketSaleTests
Structures.StructureTests
PilotSessions.CorporationWalletTests
Industry.StarterProductionTests
Alliances.AllianceSocialTests
PilotSessions.MailServiceTests
PilotSessions.MailArrivalContractTests
PilotSessions.CooperativeFleetTests
Flight.CapitalTravelTests
Flight.GateCloakTests
Flight.TypedFlightTests
```

</details>

### Live acceptance

Not performed; agent client testing is disabled.

## EVE.js comparison for account and station clone reads

On November 21, 2026, five routes were verified against Eden `83f8629a`, local EVE.js **261108.1** (client build **3396210**),
and the original build **3662168** client archive with SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. The client call sites were disassembled as data.

| Route | Pinned client call and Eden reply |
| --- | --- |
| `charUnboundMgr.GetNumCharacters()` | `CharacterCreationContainer.CheckSkipTutorial` compares the result to one. The resident roster returns only the authenticated account's character count. Prepared characters count until biomass completes. |
| `userSvc.GetCreateDate()` | `newFeatureNotify.UserIsTooNew` passes the result to `gametime.GetDaysSinceWallclockTime`. Eden returns the authenticated account's saved creation FILETIME. EVE.js derives this value from the current character when available. |
| `loginRewardFacilities.get_my_clone_grade()` | `SeasonalLoginCampaignService._get_my_clone_grade_from_sever` reads the same saved Alpha/Omega scalar as Eden's subscription service. |
| `cache.GetServerVersionAndBuild()` | `BugReportingService.CollectData` unpacks version and build. Eden returns the tuple `(24.01, 3662168)` from the boot metadata shared with the compatibility handshake and login challenge. |
| `jumpCloneSvc.GetStationCloneState()` | `CloneJump.GetStationClones` calls a location-bound moniker. The reply uses the existing jump-clone rowset (`jumpCloneID`, `locationID`, `cloneName`) filtered to the selected pilot's inactive clones at their current NPC station. Renaming a station clone invalidates the native station cache. In space or docked at an Upwell structure the rowset is empty. |

Reference files under `server/src/services` are `character/charService.js` (`5128a5ebd2f2`),
`user/userService.js` (`ef2e6cded872`), `campaign/loginRewardFacilitiesService.js` (`ecf0c54ea2fd`),
`cache/cacheService.js` (`3345cd30287f`), `station/jumpCloneService.js` (`340aba96bd46`), and
`station/jumpCloneRuntime.js` (`9a1082e0c456`). These are SHA-256 prefixes because the reference lacks Git metadata.
[EVE University jump clones](https://wiki.eveuniversity.org/Jump_clones) ·
[CCP daily login campaigns](https://support.eveonline.com/hc/en-us/articles/360007432240-Daily-Login-Campaigns)

The personal map visit filter requires checkpointed per-character travel history. The PLEX vault balance requires
authoritative account PLEX storage. These remain follow-up candidates.

**Automated validation.** The four exact method filters passed all seven cases in 9.37 seconds. The solution build passed
with zero warnings or errors. The adjacent filter covered `PilotServicesTests`, `SubscriptionServiceTests`,
`JumpCloneServiceTests`, `JumpCloneTests`, `CharacterCreationTests`, `CharacterDeletionTests`, `CloneGradeTests`,
`CompatibilityHandshakeTests` and `InstalledRorqualCloneSurvivesRestartUntilUsedOrHostDestroyed`. It passed 113 of 119
cases in 39.00 seconds. All six failures reproduced on baseline `83f8629a` in 14.70 seconds. Four were rejection-message
assertions in `GameplayRejectionShowsTextAndKeepsTheModuleAndSessionIntact`, and two were missing resident world fixtures
in `NativePilotServicesPacketsReturnSubscriptionTimeWithoutDestinationErrors`. With those two methods excluded, all 113
cases passed in 36.43 seconds. Both Python policy suites passed (8 catalog and 9 formatting cases), along with the
formatting and protocol link checks. The full .NET suite was outside this focused run.
After rebasing onto `df6aa8d1`, the solution build passed in 18.35 seconds with zero warnings or errors and all seven exact
cases passed again in 10.14 seconds.

**Live acceptance.** Not performed. Agent client testing is disabled.

**Optional maintainer checks.** Open the clone bay at an NPC station and verify the visible clone name after renaming it.

## EVE.js comparison for map, character and dungeon routes

The November 21, 2026 pass compared Eden `157c5190` with local EVE.js **261108.1** (client build **3396210**).
Eden's client audit used build **3662168** and archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
The scan decoded 12,789 modules and 171,678 code objects with zero failures after correcting xdis 6.3.0's read of the
signed Python 2 long digit count in the audit process. Client bytecode was inspected as data.

| Route | Pinned client and EVE.js behavior | Eden implementation |
| --- | --- | --- |
| `map.GetStationCount()` | `MapFilterStationCount` constructs a Python dictionary from the returned sequence. EVE.js returns pairs for all catalog systems. | Returns a list of `(solarSystemID, count)` tuples from the pinned catalog, including zero-count systems. Player structures are outside the NPC station count. |
| `charMgr.GetCharacterCreationDate()` | `CCSvc._GetCharacterCreationDate` calls with zero arguments. EVE.js returns a FILETIME. | Returns the selected character's saved creation FILETIME. |
| `charMgr.GetOrganizationInfoForCharacters(characterIDs)` | `LocalChatChannelController._update_member_list` requests a list of missing pilot IDs and reads `corporationID`, `allianceID` and `warFactionID` from each returned entry. EVE.js uses a dictionary keyed by character ID. | Batches one committed resident owner-directory snapshot with catalog NPC identities. Duplicate IDs coalesce and unknown identities carry zeroes. |
| `keeper.GetCurrentDungeonForCharacter()` | `DungeonTracking.OnCharacterSessionChanged` unpacks `(dungeonID, roomID, instanceID, values)` before ballpark binding. EVE.js answers with current room state or Python None. | Reads the active participant's Abyssal room or the saved Ghost Site at the ship's position. Ghost Site values include the active visible countdown, and the arrival notification can refresh it if the timer changes during reconnect. Other locations return Python None. |

The EVE.js source was available without Git metadata. Compared `map/mapService.js` (SHA-256 prefix `6c06a8e47c57`),
`character/charMgrService.js` (`82731fcebb67`), `dungeon/keeperService.js` (`46fe5bc9604e`) and
`dungeon/dungeonTrackingRuntime.js` (`c632edb39169`) under `server/src/services`. Eden's implementations use its own
catalog, resident snapshots and existing Blue adapters.
[Carbon Blue at fcbf0c2e](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp) ·
[EVE University Star Map](https://wiki.eveuniversity.org/Star_Map) ·
[Abyssal Deadspace](https://wiki.eveuniversity.org/Abyssal_Deadspace) · [Ghost Sites](https://wiki.eveuniversity.org/Ghost_Sites)

The literal service-name and handler comparison found 411 pinned client calls with an EVE.js method and no Eden source
candidate after this pass. It also found 34 with only Eden compatibility candidates. These counts include possible aliases,
disabled features and developer calls. EVE.js matches also include placeholder bodies. For example EVE.js's agent map
filter returns an empty rowset, while the system-visit filter reads persisted per-character travel history. Ship killmarks
require per-hull awards and updates to visible ship state. These are separate gaps from the four verified implementations.
The [previous inventory](../client-routes/README.md) preserves its November 5 source snapshot.

**Automated validation.** The four exact regression methods passed in 11.01 seconds through `Test-Feature.ps1`.
Tool and solution restores passed, and the solution built in 2.79 seconds with zero warnings or errors.
The following focused filter passed 118 tests (44.46 seconds including the test runner).

```text
FullyQualifiedName~StationDirectoryTests|FullyQualifiedName~CharacterSheetServiceTests|FullyQualifiedName~OwnerDirectoryTests|FullyQualifiedName~AbyssalTests|FullyQualifiedName~DedAndGhostSiteTests|FullyQualifiedName~HackingWorldTests|FullyQualifiedName~MapStartupTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting
```

The cases cover native serialization, argument rejection, selection gating, zero-count systems, committed affiliation
changes, Abyssal room changes, and reading a Ghost Site's timer without advancing its simulation. The full .NET suite
was out of scope for this focused run. The catalog and formatting policy suites passed 8 and 9 tests respectively.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open the star map's station-count filter and compare a system with NPC stations to one without.

### Follow-up candidates

The [Upwell repair shop](structures.md#native-upwell-repair-shop) was implemented from the next pass. The comparison also
confirmed these gaps against the pinned client and the same EVE.js version.

| Route | Client use and implementation dependency |
| --- | --- |
| `map.GetSolarSystemVisits` | The Personal map filter reads `lastDateTime`, `solarSystemID` and `visits` from each row. EVE.js increments on a return from another system, filters private Abyssal locations, and preserves history across reconnects. See [Eden's checkpointed visit history](navigation.md#personal-map-visit-history). |
| `allianceRegistry.GetDaysInAlliance`, `GetAllianceMembersOlderThan` | The corporation wallet calls these to check EverMark donation eligibility. EVE.js computes whole elapsed days from current membership. Eden already saves membership start times. The donation flow still needs alliance-aware EverMark settlement. |

## In-game text for routine rejections

Routine service rejections after pilot selection use the native `CustomNotify` message with a Unicode `notify` value.
This covers commonplace refusals in flight, module operation, targeting, inventory and station services, including failures
returned by the first call inside `MachoBindObject`. Both direct and bound callers still receive the Macho code-2
`UserError`, so a rejection follows the client's normal error-handling path. The reply precedes queued updates.

Build **3662168** gives `CustomNotify` the `notify` dialog type and body ID **259599** (`{notify}`). It gives `CustomInfo`
the `info` dialog type and body ID **259687** (`{info}`). The pinned client's
`player_messaging.client.dialog_handler._handle_player_fsd_dialog` routes `notify` through its text-message handler.
The original client archive has SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**.
See also [EVE University's Log and Messages reference](https://wiki.eveuniversity.org/Neocom#Log_and_Messages).

EveJs **261108.1** (client build **3396210**) was checked for module operation, station access and warp refusals. Its
`dogmaService.js`, `corpStationMgrService.js` and `warpFailureUserError.js` use `CustomNotify` for those routine cases.
The explicit Information paths cover character selection, market and contract errors that need a dialog, crimewatch warp
restrictions, the pending agent-dialog limit and oversized replies. Named client errors such as the cargo quantity retry
and targeting cleanup keep their message keys and parameters. Agent questions keep their client callbacks and redemption
keeps its per-token reports. The wire models use existing Carbon serialization support.
[Carbon Blue reference at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp)

**Automated validation** covers direct and nested module refusals, unavailable warp and station-market checks, Unicode
message text, notification order, the retained Information and named-error replies, and successful calls after a rejection.
All **334 focused .NET tests** passed in **3m 34s**. Tool restore, solution restore, the build, both Python policy suites
and formatting verification passed. The first exact-method run stopped during Windows test-seed publication with an
access-denied error. Using `EDEN_TEST_TEMP_DIRECTORY` on the repository drive resolved it, and all four cases passed.

**Live acceptance** was not performed. Agent client testing is disabled.

**Optional maintainer checks.** Try to take a module offline in space and confirm that the refusal appears as on-screen text.

## Client RPC backlog inventory (November 5, 2026)

The [original client route inventory](https://github.com/CJ-SPT/Eden/tree/4c1fe418fe557f481867be3c15688af41b866f58/docs/client-routes) compares pinned build **3662168** with Eden production source **01dea7b6a045afed1727a6eec842929ffbee044a**. Inert inspection decoded **12,789 modules** and visited **171,678 code objects**, finding **1,204 unique service/method pairs**: **835 no-handler-found**, **45 compatibility-review**, and **324 handler-candidate**. **39 dynamic selectors** remained unresolved; decoding and analysis reported **zero failures**. The CSV is sortable, the JSON retains all detected client module/function/bytecode-offset evidence and server source candidates, and the separate unresolved CSV identifies dynamic selectors. See the [current route recognition record](#pinned-client-route-recognition-november-29-2026) for the refreshed scan and runtime registry.

These are source candidates, not an exhaustive implementation checklist. The scanner follows literal remote/proxy selectors, moniker factories, aliases, self fields, local-service GUIDs, bounded remote-return summaries, CSPA string dispatch and remote method references passed to callbacks. Explicit bridges cover Michelle's remote ballpark and invCache's dynamic container wrappers; local inventory cache methods are excluded from automatic forwarding. Server matching conservatively combines dispatch-file literals and prefers exact tuple matches in its evidence. A handler candidate does not establish argument, role, location, persistence or gameplay support. Compatibility replies need semantic review: some intentionally represent valid empty state. Developer-only, deprecated, feature-flagged and unreachable client references remain in the backlog; dynamic dispatch, unknown wrappers, native binaries and HTTP/gateway APIs can escape it.

Useful player-feature entries include drone commands (`entity.CmdEngage`, `CmdReturnBay`), overheating (`dogmaIM.Overload`, `StopOverload`), fleet creation (`fleetObjectHandler.CreateFleet`), scan-result bookmarking (`beyonce.BookmarkScanResult`), planetary interaction, alliance operations and corporation voting. These are examples from the candidate backlog, not newly implemented features or priority commitments.

The tool refuses a client archive whose SHA-256 differs from **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. It uses **xdis 6.3.0** to decode Python 2 bytecode as data; no client module is imported or executed. No game, client UI or normal runtime save is used. The existing [Carbon Blue reference at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp) was consulted; this audit changes no Blue codec or Destiny behavior.

To refresh the snapshot from the repository root, supply an existing xdis installation with `--python-libs`, or install an isolated copy first:

```powershell
python -m pip install --target artifacts/client-route-libs xdis==6.3.0
python tools/Audit-ClientRoutes.py --archive 'E:\EdenDev\3662168\tq\code.ccp' --python-libs artifacts/client-route-libs --output docs/client-routes
```

**Automated validation.** The complete static scan passed in **49.92 seconds** with zero decode/analysis failures. Eleven focused Python audit regressions passed (**0.005 seconds**), including direct and callback RPCs, dynamic-name retention, local-service exclusion, bound references, cross-module wrapper summaries, inventory cache forwarding, private/data attributes, CSPA string dispatch and server guard matching. Tool/solution restores and an isolated solution build passed (**5.76 seconds**, zero warnings/errors); focused .NET filter `FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **9 tests** (**3 seconds**). Catalog policy passed **3 tests** (**0.233 seconds**) and formatting policy passed **9 tests** (**0.017 seconds**); formatting and snapshot integrity checks passed. The initial regular build was stopped after the running server locked its outputs; isolated outputs under `artifacts/client-route-validation` then passed without stopping that server. The earlier build preceded the concurrent corporation-share milestone; the final build and hosting results cover production revision `01dea7b`. No full .NET suite was requested or run. Static reachability and full feature semantics remain unverified.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None; this milestone delivers an offline audit and backlog.

## Hosted localization text updates

Configure `EDEN_LOCALIZATION_TEXT` with a host-local JSON file. Its `sources` object maps native localization archive
names such as `res:/localizationFSD/localization_fsd_main.pickle` to their 32-digit MD5 digests. Its `messages` object
maps native language IDs such as `en-us` or `fr` to dictionaries
of message ID and updated Unicode text. The `labels` object maps ASCII labels to message IDs. The source digests select
the client baseline for the patch. The file describes up to 2,048 messages and labels in 256 KiB.

`localizationServer.GetAllTextChanges(hashData)` checks the selected client's source digests and emits
`OnUpdateLocalizationTextCache` with the native tuple of messages, metadata and labels. Eden supplies text and label
updates. A QA, content or programmer account can use `ReloadFSDPickle()` to refresh the host's configured file. A malformed
refresh preserves the last published snapshot. Changes apply on the next matching client request.

Build **3662168** `carbon/client/script/localization/localizationClient.pyj` makes the request on its unpackaged client
path and consumes the callback. `localization/localizationBase.pyj` records the binary source digests and applies
the text and labels. `eve/devtools/script/insider.pyj` consumes the boolean reload result. EVE.js **261130.2**
`localizationServerService.js` corroborates the three-part cache shape and the boolean reload result.
[Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp)

`LocalizationTextTests.NativeTextCacheUsesMatchingSourcesAndRetainsTheLastValidStaffReload` passed in 28.88 seconds
after a 37.57-second isolated build. It exercises native Unicode text, the three-tuple notification, digest matching,
account role checks and retaining the current patch after an invalid reload.

## Localization QA wrap compatibility (November 5, 2026)

The reported **Invalid Packet Destination** dialog identified the missing `localizationServer.UpdateLocalizationQAWrap` route. The account-phase localization handler now accepts exactly one native boolean before or after pilot selection, records it on the connection context and returns Python **None**. Repeated updates replace the flag; other connections and saved pilot settings are unaffected. Character logoff retains the connection flag, and a new connection defaults to false. Invalid argument types/counts and unexpected service keywords fail without changing the flag; the router still removes transport-owned `machoVersion`. Unknown localization methods remain unsupported.

In build **3662168**, `localization.settings.qaSettings.UpdateAndSaveSettings` saves preferences locally, invalidates its cached QA-wrap decision and sends `LocWrapSettingsActive()` to this method. `carbon.client.script.localization.localizationClient.OnCharacterSessionChanged` also sends it on initial selection for `ROLE_QA`. Both callers discard the result. The server branch of `LocWrapSettingsActive` reads the connection session variable `localizationQAWrap`, default false. Eden retains the equivalent flag; it does not yet generate localized server text or QA markup from that flag. The client continues to own its localization display preferences. Live text-cache updates (`GetAllTextChanges`) remain outside this correction.

Sources: inert bytecode inspection of the pinned staged build **3662168** `code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. The same call sites and argument behavior were confirmed in `E:\Eve\tq\code.ccp`, SHA-256 **9EC838341FCDAAC99080BC849FAB47DBFABBA9EBF97A1AA0F2CBAE474265C6D3**. Consulted the public Carbon repository inventory and [Carbon Blue `Marshal.cpp` revision fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), including the existing boolean and `TY_NONE` adapters. No codec, Destiny, game launch, client-script execution or normal runtime database modification occurred. The screenshot establishes the original failure only.

**Automated validation:** tool/solution restore, build (zero warnings/errors), **40 focused .NET tests** (14 seconds), both Python policy suites (**3 catalog / 9 formatting tests**) and formatting verification (**729 files**, 140-column check) passed in **33.34 seconds** total. The recorded .NET filter was `FullyQualifiedName~LocalizationServiceTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~PilotBindingsTests|FullyQualifiedName~CharacterLogoffTests|FullyQualifiedName~TypedCallResultTests`. Focused regressions cover boolean updates before/after selection, repeated changes, connection isolation/reset, rejected requests preserving state, no notifications and successful native session replies without invalid-destination errors. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** after deploying the rebuilt server, repeat the action that produced the dialog and confirm it no longer appears.

## Console logging cleanup (November 5, 2026)

Routine handshake, RPC, notification, gateway, movement and successful checkpoint reports now use a quiet-by-default debug sink. Startup/shutdown and authenticated account/character lifecycle summaries remain visible. Invalid service calls, slow calls/updates, TLS negotiation problems, NPC seed warnings and failed checkpoints remain visible as warnings/errors. Ordinary socket closures are debug diagnostics; unexpected connection failures retain error reports. Console entries share a timestamp and severity label, with warnings/errors on standard error. Chat diagnostics continue to exclude stanzas and authentication tokens.

Set `EDEN_VERBOSE_LOGGING=1` before host startup for routine diagnostics. The existing opt-in performance and motion trace switches retain independent output. This change only routes diagnostics; it does not change Blue, transport, Destiny, gameplay or checkpoint/retry behavior, so no new Carbon behavior/revision comparison is required. Automated validation covers quiet/verbose output, explicit tracing, session warning/lifecycle routing and existing hosting/session/checkpoint behavior. Live acceptance: **Not performed; agent client testing is disabled.**

**Automated validation:** tool/solution restore and build passed (zero warnings/errors; final build 2.83 seconds). Filter `FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~PilotLoginTests|FullyQualifiedName~SessionPerformanceTests|FullyQualifiedName~LiveWorldTests|FullyQualifiedName~Eden.Protocol.Tests.Chat|FullyQualifiedName~GatewayRequestsTests`, with `xUnit.MaxParallelThreads=4`, passed **89 cases in 11 seconds**. The new quiet/verbose, explicit trace and session-routing regressions also passed an initial four-case development run. Both Python policy suites passed (3 catalog and 9 formatting cases). Formatting verification initially caught the checkpoint trace sink's layout; it was formatted before the final verification, which passed (710 files and the 140-column check). No full .NET suite was requested or run. Optional maintainer checks: none.

## Placeholder route implementation (November 4, 2026)

The route audit starts with `DockedCompatibilityHandler` and `AccountCompatibilityHandler`. Empty replies are valid for features with no earned or configured state, but these handlers also conceal missing persistence and feature operations. Work proceeds by client feature, with a single handler owning each implemented service/method pair.

| Feature | Audited routes | State |
| --- | --- | --- |
| Character settings | `charMgr.GetCharacterSettings`, `SaveCharacterSetting`, `DeleteCharacterSetting` | Implemented with private persistent values |
| Station directory | `map.GetStationInfo`, `stationSvc.GetStation` | Implemented for every catalog station, including service masks |
| Personal contacts | `charMgr.GetContactList`, add/edit/delete, block/unblock, labels; `onlineStatus.GetInitialState`, `GetOnlineStatus` | Implemented for local pilots and saved NPC agents, including optional notification messages; organization contacts pending |
| Personal locations | `accessGroupBookmarkMgr.GetMyActiveBookmarks` and private folder/bookmark operations; `beyonce.BookmarkLocation` and bookmark warp | Implemented for personal folders; shared ACLs and scan-result bookmarks pending |
| Ship insurance | `insuranceSvc` quotes, contracts, purchase/replacement and cancellation | Implemented for personal station-owned hulls and NPC-loss payouts; corporation policies pending |
| Task tracking | `monolithTaskTrackerMgr.HasEverWarped`, `GetCompletedAchievementsAndClientEventCount`, `UpdateClientAchievmentsAndCounters` | Implemented with persistent client snapshots and supported server activities; pinned legacy UI is disabled |
| Home station | `home_station` read, candidates, selection, remote-change time and docked clone destruction | Implemented for current NPC station and school HQ; player-corporation remote offices pending |
| Agent directory | `agentMgr.GetAgents`, NPC owner/profile lookups and scalar `charMgr.AddContact` for agents | Implemented from pinned catalog with persistent private agent bookmarks; mission gameplay pending |
| Jump clones | `jumpCloneSvc` state, quote, preflight, install, rename, destroy and jump; `ship.LeaveShip` | Implemented for personal bodies and learning implants in NPC stations; structure/capital bays and Pochven installation pending |
| Personal calendar | `calendarProxy.GetEventList`, details; `calendarMgr` create, edit, invitations, responses and cancellation | Implemented for personal events and local Eden pilot invitees; corporation/alliance and official events pending |
| Notification inbox | `notificationMgr` history, unread/group reads, processed state and deletion | Implemented with durable contact-add/edit messages and native delivery; other gameplay producers pending |
| Personal EVE Mail | `mailMgr` send, synchronization, headers/bodies, read/unread, trash/restore/delete and label operations | Persistent local-pilot mail, private mailbox state, reply/forward flags, block/rate checks and native events implemented; mailing lists implemented below; organization mail and paid CSPA pending |
| Mailing lists | `mailingListsMgr` membership, role/access management and welcome mail; `mailMgr` list delivery and selectors | Persistent zero-fee local lists, private broadcasts, owner/operator/muted roles and welcome messages implemented; alliance access and paid CSPA pending |
| Contract preparation | `contractProxy.GetItemsInDockableLocation`, `GetItemsInContainer`, `GetNumItemsInContainers`, `SplitStack` | Implemented for personal station assets; escrowed assets hidden; corporation assets pending |
| Personal contracts | `contractProxy` create, details, login, escrow, lists, search, acceptance, rejection, cancellation, collection, courier delivery/failure, package inventory, auction bidding/buyouts, claims and bulk fitted-ship creation | Personal item exchange, couriers, auctions and bulk fitted-ship creation implemented at NPC stations; corporation/structure contracts and package subcontracting pending |
| Ship appearance | `ship.GetDirtTimestamp`, `ResetDirtTimestamp` and player-ship `dirtTime` metadata | Implemented with per-hull persistence, ownership/location checks and owner/observer updates; hull rendering unverified |
| Personal security status | `crimewatch.GetMySecurityStatus`, `GetCharacterSecurityStatus`, `GetSecurityStatusTransactions` | Implemented for credited pirate NPC kills, persistent five-minute windows, private history and owner updates; PvP penalties and tags pending |
| Account redemption | `userSvc.GetRedeemTokens`, `ClaimRedeemTokens`, `TrashRedeemTokens`, `ReverseRedeem` | Persistent ordinary inventory, fixed SP and ISK/EverMarks rewards, administrator issuance, expiry, home/fixed station delivery and account updates implemented; other special activation and blueprint rewards pending |
| Unallocated skill points | Bound `@skills` reads, queue/free-point snapshot, direct/selected-level/queue previews and applications | Persistent pool, all 59 fixed redeem rewards, transactional spending, training/Alpha rules and native notifications implemented; injector activation/conversion and extraction implemented below |
| Loyalty wallets and stores | `LPSvc.GetAllMyCharacterWalletLPBalances`, `LPStoreMgr` | Saved personal/corporate issuer balances, donations, supported physical LP-store purchases and personal CONCORD conversion; blueprint copies, cosmetic/Analysis Kredit offers and mission LP payouts remain pending. See [store scope](industry.md#loyalty-point-stores-november-8-2026). |
| Implants | Bound `@skills.GetImplants`, `dogmaIM.InjectImplant`, `DestroyImplant` and effective character attributes | All 25 published learning implants, catalog-supported hardwirings/set modifiers, physical clone ownership, destructive unplugging, training bonuses and active-clone fitting effects implemented; unsupported dogma profiles and native presentation unverified |
| Cerebral accelerators | Bound `@skills.GetBoosters`, `dogmaIM.UseBooster(itemID, locationID)` and effective character attributes | All 186 published pure learning profiles, timed/age expiry, Biology, clone persistence and expiry-aware skill queues implemented; combat/side-effect boosters pending |
| Skill injectors | Bound `@skills` allocated-SP read, injector preview/preflight/activation and split/combine; Alpha cooldown and non-diminishing allowance reads | All five published injector profiles, persistent daily timers, capacity-preserving conversion and historical Absolute augmentor implemented; extraction implemented below |
| Skill extraction | Bound `@skills.ExtractSkills` with points-to-remove selections | Atomic removal/output, allocated minimum, capsule/Alpha/queue/prerequisite/clone/implant restrictions, receipts, history and session notifications implemented |
| Larger feature systems | Agent missions/journal, standings, drones/fighters and player corporations | Compatibility states; gameplay pending |

## Gameplay rejection dialogs, November 2, 2026

The missing-skill fitting rejection above exposed a response classification issue: a handled gameplay validation failure used Macho error code **0 / UnMachoDestination**, giving it the native title **Invalid Packet Destination**. Checked the same pinned client build/hash. `fittingSvc.CheckBusyFittingAndRaiseIfNeeded` raises `UserError('CustomInfo', {'info': text})` for its readable fitting rejection; `searchUtil._ValidateSearchInput` uses the same message shape. The session now sends handled `PilotCallRouter.Error` reasons through this native **Information** dialog using the already supported code-2 nested `exceptions.UserError` encoding. Existing named errors, including cargo-capacity quantity retry and targeting failures, keep their names and values. Unsupported calls and invalid bindings retain their destination-error classification. There is no new codec, Carbon revision, world migration or gameplay permission change.

The first native online-state check also exposed an unhandled call shape: Godma's `EffectWrapper.Deactivate` sends `dogmaIM.Deactivate(moduleID, 'online')`, sometimes as the first call in a new binding, rather than `TakeModuleOffline(shipID, moduleID)`. `StateManager.Activate` sends the corresponding four-argument activation with target/repeat. The single module-activation dispatcher now routes effect **16 / online** to the existing fitting operation, validating the self target and repeat shape. The same ownership, active hull, docking, skill and resource checks apply; the existing explicit online/offline methods remain supported. It emits the same online-effect and ship-resource notifications as those methods.

**Automated checks.** Restore, build with zero warnings/errors, all **270 tests**, and formatting verification passed. Wire regression cases reject taking a module offline in space through both a direct call and a nested first bound call, using both native effect and explicit method shapes. They verify the exact CustomInfo reason, retain the fitted online module, and read the wallet successfully on the same connection. Docked fitting coverage cycles native and explicit online/offline calls and verifies online-state primes and notifications. The unavailable station-market bound call now checks its exact CustomInfo payload. Existing capacity-error coverage checks the original NotEnoughCargoSpace payload, and unsupported methods still check code 0.

**Live Windows client.** Used the Computer Use skill on the same normal-damage `shield-boost-20261102` save. Selected **Eden Pilot**, verified the recovered Ibis and its **100 Tritanium / Civilian Miner / 6 of 125 m³** cargo outside Perimeter II - Moon 1, and right-clicked the online booster's HUD button. Chose **Put Offline**, accepted the local module prompt, and observed **Information — Change module online state on your docked active ship.** Dismissed it and successfully docked on the same connection. The captured client log records the expected CustomInfo UserError from `_ChangeOnline`; optional gateway and unsupported ping-service errors still occur. This native run accepted the validation dialog and continued gameplay; successful docked native-effect toggles were automated coverage.

Independent comparison with the prior shield-cycle audit retained every item/slot/online row, skill, queue, wallet, loss, wreck, health, capacitor and cooldown row after rejection. Booster **2000000000027** remained singleton, online and fitted at flag **19**. The normal-damage host/client are left running docked at the same station with the recovered Ibis active.

## December 5 pinned-client REA audit

The audit compared Eden at `965f9313` with client build **3662168**. REA 6.10.1 verified and extracted selected
members from the original script archive, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. Static bytecode inspection
identified the call sites and response consumers. Each topic records its REA evidence references and regressions.

| Area | Bugs fixed | Protocol records |
| --- | ---: | --- |
| Fleet and mail | 10 | [Fleet Finder](fleets.md#fleet-finder-invitations-and-application-feedback), [mail](social.md#mail-body-recovery-and-label-selection) |
| Bookmarks, scanning and targeting | 9 | [Locations](navigation.md#locations-window-and-scanner-bookmark-parity), [probe scanning](information.md#probe-scan-requests-and-ship-changes), [target cancellation](combat.md#target-scan-cancellation-after-completion) |
| Industry, market, crates and contracts | 8 | [Industry jobs](industry.md#industry-job-monitor-and-location-recovery), [wallet and delivery](industry.md#market-transaction-completeness-and-delivery-badging), [crates](industry.md#partial-crate-stack-opening), [blueprints](contracts.md#blueprint-searches) |
| Character services, skills, clones and missions | 6 | [Character services](characters.md#pinned-character-search-cohort-clone-and-ship-tree-fixes), [mission cargo](agents.md#returning-recovered-combat-mission-cargo) |

Both blueprint search categories share one filtering defect and count once.

**Automated validation.** The solution built with zero warnings and errors. The first wider feature filter
ran 716 cases in 441.15 seconds, with 712 passing, one skipped and three failing. The bookmark-store
exception compatibility and blueprint fixture failures passed in the 64-case rerun in 31.42 seconds.
`CapitalTravelTests.VentureStoresAndBoardsTheSameHullAtSharedRorqualAfterRestart` also fails on base
`965f9313` with the same maintenance-bay boarding assertion. On the final solution build, the affected
character, mission-tracker, jump-clone, industry, contract-search, market, mail and bookmark filter passed
211 cases in 147.77 seconds. The character-settings filter passed all five cases in 8.02 seconds.
Both Python policy suites passed, with nine cases each. CSharpier and the width
policy passed for all changed C# files. The repository-wide formatting check reported existing violations
in unrelated source files and local NuGet artifacts. The full .NET suite was outside this filter.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.
