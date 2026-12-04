# Startup and authentication

[Documentation](../README.md) / [Protocol index](../protocol.md)

Handshake, encryption, launcher accounts, character selection and initial sessions.

These records preserve milestone evidence and historical observations. Dates, schema versions, test results and live acceptance apply to the recorded change; they do not establish acceptance of later changes.

## Contents

- [Launcher account management](#launcher-account-management)
- [Grouped Alpha login admission](#grouped-alpha-login-admission)
- [Timed Omega at character selection](#timed-omega-at-character-selection)
- [Client session language](#client-session-language)
- [Location priming before character selection (November 15, 2026)](#location-priming-before-character-selection-november-15-2026)
- [Startup reconciliation and catalog warm-up (November 15, 2026)](#startup-reconciliation-and-catalog-warm-up-november-15-2026)
- [Launcher CA certificate downloads](#launcher-ca-certificate-downloads)
- [Orderly host shutdown](#orderly-host-shutdown)
- [Gateway stream shutdown (November 15, 2026)](#gateway-stream-shutdown-november-15-2026)
- [Chat listener and log output failures](#chat-listener-and-log-output-failures)
- [Encrypted reply size limits](#encrypted-reply-size-limits)

- [Concurrent account login (November 12, 2026)](#concurrent-account-login-november-12-2026)
- [Launcher Omega account default (November 4, 2026)](#launcher-omega-account-default-november-4-2026)
- [Launcher accounts and developer roles](#launcher-accounts-and-developer-roles)
- [Startup exchange](#startup-exchange)
- [Acceptance record](#acceptance-record)
- [Encrypted local authentication](#encrypted-local-authentication)
- [Character selection](#character-selection)
- [Docked session and inventory](#docked-session-and-inventory)
- [First flight](#first-flight)
- [Two pilots in Jita, November 2, 2026](#two-pilots-in-jita-november-2-2026)
- [Character logoff to selection, November 4, 2026](#character-logoff-to-selection-november-4-2026)
- [Character logoff reset sequencing follow-up, November 29, 2026](#character-logoff-reset-sequencing-follow-up-november-29-2026)
- [Login-time gateway reads and station ballpark timeout](#login-time-gateway-reads-november-29-2026)
- [Definition and Neocom startup diagnostics](#definition-and-neocom-startup-diagnostics)
- [Safe logoff in space](#safe-logoff-in-space)
- [Client-requested exit logging, November 4, 2026](#client-requested-exit-logging-november-4-2026)

## Launcher account management

Launcher API v1 exposes the signed-in account, live launcher session families, targeted and account-wide revocation,
and password changes. The bearer token identifies the account on every operation. Session listings contain an independent
ID for revocation and omit credential material. A missing, expired, revoked or foreign session ID returns the same result.
Password verification and hashing run outside the resident world owner. On reentry the owner checks the bearer and saved
credential again before committing the new hash and revoking all launcher sessions in the same change. The existing
operator reset uses the same revocation rule. Successful mutations wait for the durable checkpoint.

Build 3662168's `eve/common/script/util/urlUtil.pyj` uses `userSvc.GetUserToken` when constructing a retail web URL.
Eden account management uses the launcher bearer contract. The native game handshake still consumes its own one-use
launcher ticket, and the connection gate admits one game connection per account. The EVE.js 261108.1 reference places
MachoNet login/logout in `services/login/authenticationService.js` and treats device-based Alpha multibox enforcement
as an opt-in policy in `services/login/multiLoginBlockerService.js` (`3c352873cc77`).
[Account management API](../launcher.md#account-management-api) · [CCP account recovery](https://support.eveonline.com/hc/en-us/articles/204217361-Account-Recovery)

**Automated validation.** The exact account API and revocation-race filters passed both cases in 10.85 seconds,
with a 17.37-second build and zero warnings or errors. They cover access-token ownership, selective and account-wide
sign-out, unused ticket and refresh rejection, password checks, persistence after shutdown, and revocation during hashing.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Grouped Alpha login admission

Hosts can configure `"AlphaLoginGroups": [[1000001, 1000002]]` in the JSON file passed to the server's `--config` option.
Use existing account IDs and put each account in at most one group. A grouped account can enter character creation or selection
while another member holds admission only if both have effective Omega. The admission check uses saved clone entitlements at
the current clock, including the exact expiry of timed Omega. A disconnected account releases its reservation, including from
the selector. An Omega expiry can deny another entry to character creation or selection while the competing session remains active.
Sessions already in flight continue until normal logout.

Build **3662168** `characterSelection.pyj` calls `multiLoginBlocker.Login(computerHash)` before creating or selecting a
character. `carbon/client/script/remote/connectionService.pyj` reads `computer_hash` from the server's encrypted login
reply. Eden places a per-session server challenge in this field for configured accounts, using account and admission identity.
The value contains no device data. Ungrouped accounts keep the original empty handshake value. The empty roster path in `gameui.pyj`
and startup selection by character ID skip the preflight call. Their authenticated creation and selection requests apply the same
admission rule directly. EVE.js **261130.2** `services/login/multiLoginBlockerService.js` corroborates the call and Alpha policy.
[Pinned archive](../client-routes/README.md) · [EVE University clone states](https://wiki.eveuniversity.org/Clone_states)

**Automated validation.** The two exact `GroupedLoginTests` methods passed in 14.37 seconds after a 34.56-second build.
They verify the wire challenge, authenticated admission across two accounts, exact Omega expiry, direct selection after reconnect,
disconnect release and creation on an empty roster. The result is `artifacts/feature-tests/results/c7a539f0d078400abd8d1afe388aa17e/tests.trx`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Timed Omega at character selection

Build 3662168's `characterSelection.pyj` calls `charUnboundMgr.GetCharOmegaDowngradeStatus` with no arguments in
`CharacterSelection._HandleSubscriptionDowngradeStatus` at offset 9. The selector uses the reply's truthiness to show its
lapsed-time banner. Eden reports true when the authenticated account reaches a saved Omega deadline. Alpha accounts
without an Omega purchase and accounts with effective Omega report false.

The public `eve_public.user.license.api.GetRequest` exposes the same timed entitlement and returns its exact expiry and
last-change timestamps. Connected gateway consumers receive the pinned `CreatedNotice`, `ActivatedNotice`,
`ExpiryDateExtendedNotice` and `ExpiredNotice`. The original archive's `eve_public/user/license/api/notices.proto`
descriptor gives each notice an identifier at field 1 and license attributes at field 2. `UserLicenseSvc` in
`user_licenses/client/user_license_svc.pyj` refreshes its account cache from the corresponding notice signals. Each
authenticated notice stream has its own baseline and emits committed changes once per observed state transition.
[In-game account offers](characters.md#in-game-new-eden-store-account-offers)

**Automated validation.** `GatewayRequestsTests.TimedOmegaLicenseAndDowngradeWarningChangeAtTheSameDeadline` passed in
6.58 seconds after a 1.28-second build. It covers purchase, renewal, expiry, reactivation, isolated account state, and
agreement between the gateway license and native selector at the exact expiry tick.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Confirm the lapsed-time warning when reopening the selector on a timed account after expiry.

## Client session language

Build **3662168** sends `user_languageid` from client preferences in the encrypted login request.
`carbon/common/script/net/GPS.py` lines 558–572 supplies the field with an `EN` default. Eden carries the chosen
language into both the handshake acknowledgement and the account state sent after `machoNet.GetServiceInfo`.
An absent or unrecognized login language uses English.

`GameUI.SetLanguage` in `eve/client/script/parklife/gameui.py` lines 766–786 calls `authentication.SetLanguageID`
with one uppercase MLS language code while logged in. Eden accepts the call before and after character selection and
returns Python None. The client updates its session and preferences after the acknowledgement. The server's value
belongs to the connection and survives character logoff and reselection. The same account can use different languages
on different connections. The DED Agents Report receives the session language from the client.

The pinned archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
`langutils/comfylang.py` lines 56–57 define the uppercase MLS form and `langutils/langconst.py` lines 17–49 list the codes.
EVE.js 261108.1 `network/tcp/handshake.js` lines 608–614 and 819–825 (SHA-256 prefix `204fb9808bbf`) confirms
the login field and acknowledgement. Its `authenticationService.js` lines 252–266 (SHA-256 prefix `14a2076d1f73`)
confirms the connection update and None reply. [EVE University language settings](https://wiki.eveuniversity.org/Game_Settings#Language)

**Automated validation.** `NegotiatedLanguageAppearsInEncryptedHandshakeAndInitialAccountNotification` and
`AccountLanguageRemainsConnectionLocalAcrossPilotSelectionAndLogoff` passed four cases in 15.38 seconds. They cover the
encrypted login and account snapshots, missing and unknown login languages, changes before and after selection,
malformed calls, independent connections on one account, and language retention across character logoff.
The combined login, localization, typed wire models, pilot sessions, developer accounts, host registration, map
startup, and DED Agents Report filter passed 75 cases in 55.69 seconds.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Choose a non-English language in the client, reconnect, and open the DED Agents Report.

## Location priming before character selection (November 15, 2026)

The first login after Regional Express activation reported `Unsupported local call config.GetMultiLocationsEx`.
The method previously belonged only to the selected-pilot phase, so an authenticated client priming names while
loading the character selector received an Invalid Packet Destination error.

Inert inspection of pinned build 3662168's `carbon/common/script/sys/cfg.pyj`, `Recordset._Prime`, confirms its
local-name fetch runs first and its remaining IDs are sent as one Python list to the remote multi-fetch method.
The existing seven-column location reply is preserved: `locationID`, `locationName`, `solarSystemID`, XYZ and
`locationNameID`. No Blue encoding or transport behavior changes; the existing Carbon Blue reference applies.

The account-phase handler now accepts that request before selection and resolves the account roster's own ship
names plus public catalog systems, constellations, regions, stations and stargates. Stargate names use the real
destination and catalog position, including the active mod catalog. Unknown IDs and other accounts' ships are
omitted. Malformed requests return a named validation error; empty requests return the normal empty table.
The selected-pilot handler remains authoritative after selection and adds public catalog names without widening
its existing inventory, container, structure, wreck, trade and scanner visibility rules. Reads use the resident
roster and shared catalog provider, with no saved-world SQL fallback or client package change.

### Automated validation

Initial exact filter:
`FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.PilotServicesTests.NativeLocationPrimingResolvesExpressGatesBeforeAndAfterSelection`.
Both cases passed in 6.43 seconds including runner startup (8.61-second development build). They exercise actual
simulated protocol sessions before/after selection, projected gate names and positions, the exact reply header,
duplicate IDs, unknown IDs and rejection of another account's ship. A separate simulated-session case covers
malformed calls and empty lists. The full .NET suite was not requested or run.

Final tool/solution restore, zero-warning solution build, **187 affected .NET cases with no failures/skips**,
both Python policy suites (8 catalog and 9 formatting cases) and formatting verification passed in **134.09 seconds**.
The .NET runner reported 1 minute 34 seconds (97.58 seconds including setup). Final filter:

```text
FullyQualifiedName~PilotServicesTests|FullyQualifiedName~PersonalAssetServiceTests|FullyQualifiedName~DirectionalScanningTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~PilotFleetTests|FullyQualifiedName~PlayerTradeTests|FullyQualifiedName~CargoContainerTests|FullyQualifiedName~StructureTests|FullyQualifiedName~TravelRouteModTests|FullyQualifiedName~GameplayDependenciesTests
```

Live acceptance: Not performed; agent client testing is disabled. The reported popup is a user observation;
successful native login after this correction remains unverified until the user reconnects.

Optional maintainer checks: reconnect through the launcher and confirm the character selector and selected pilot load.

## Startup reconciliation and catalog warm-up (November 15, 2026)

The supplied production log reported 57.83 seconds until listeners were ready: 16.28 seconds reconciling the save,
18.58 seconds creating the host (including a 13.11-second world constructor), then approximately 23 seconds before
readiness. The separate 0.15-second resident message measured a later, already-hydrated read. It did not measure
the constructor's saved-world copy and typed table loading.

Startup now shares one catalog generation and read connection after mod/skill activation. Overdue belt renewal
looks up just the requested celestial IDs in batches, caching both found and absent IDs alongside ordinary
single-object lookups. It no longer loads every celestial in each belt's system. All startup renewal batches use
one transaction and the existing world context. Generation remains bounded to 32 belts at a time; deadlines and
ore commit together after all overdue batches finish. A failed later batch rolls back earlier batches too.
Ordinary resident renewal continues through the resident owner and checkpoint mechanism.

Catalog warm-up shares one catalog read scope across core definitions, market supply, public prices and NPC
profiles. Information logs now time host creation, resident readiness, account maintenance, mod activation and
each catalog warm-up separately. `EDEN_TRACE_PERFORMANCE=1` additionally reports saved-world copying, owner
directory loading, heat initialization, projection dependency discovery and individual resident table hydration.

The gameplay reference is [EVE University mining](https://wiki.eveuniversity.org/Mining), which describes depleted
belt replenishment at downtime. Eden retains its existing scheduled renewal policy, pinned catalog generation,
deterministic deposit identities/geometry, preservation of above-baseline quantities and next future deadlines.
The local `evejs/server/bootstrap.js` was consulted for startup organization; no reference code was copied, and
its optional belt-reset policy was not adopted.

### Automated validation

The automated replay copies a frozen saved world and its effective catalog using read-only SQLite backups, then
measures reconciliation, population readiness, host construction, accounts and the same catalog warm-up used by
the server. Copying and final disposal are outside the reported readiness interval. It uses a fixed test clock
and opens no listeners. Set `EDEN_STARTUP_REPLAY_SOURCE` to the directory containing `world.sqlite` to run
`Eden.Protocol.Tests.Hosting.StartupPerformanceTests.ReplaySavedWorldReadinessWithoutListeners`.

The measured fixture contains a 396,730,368-byte save and a roughly 2.31 GB catalog. The replay intentionally
omits mod/skill package activation, package/editor sidecar metadata, HTTP/TLS/game listeners and background
maintenance. It is a local Windows Debug comparison, not a prediction of the production machine's startup time.

Three separate-process runs per version used the same frozen source and fixed clock. The baseline was
`05a66e75` with the replay and phase instrumentation added. Results:

| Measurement | Baseline | Optimized |
| --- | ---: | ---: |
| Median readiness without listeners/mod activation | 33.139 s | 20.218 s |
| Readiness range | 28.229–37.110 s | 16.910–20.533 s |
| Median overdue belt renewal | 17.715 s | 5.408 s |
| Renewal database connections | 3,404–3,511 | 1 |
| Median total startup database connections | 4,081 | 38 |
| Renewal commands | 5,321–5,431 | 3,243 |
| NPC warm-up connections | 542 | 0 additional (shared with core warm-up) |

Median measured readiness improved by 39%; this does not imply that the supplied production log's 57.83 seconds
will improve by the same percentage. Saved-world copying itself took about 0.3 seconds locally. Typed hydration
still dominates host creation: asteroid and pilot-skill tables were the largest measured loads. Account maintenance
also includes a durable checkpoint. Those existing costs remain visible in the new diagnostics.

Focused regressions cover batched geometry reads, missing-ID caching, duplicate IDs, shared object identity,
catalog-edit invalidation, stale system membership, non-belt celestials, rollback across multiple batches,
retry/reopen, future deadlines and preservation of deposit contents. Existing resident renewal tests retain
their world-SQL, connection and fitting-count checks.

The initial method filters selected `ResourceRenewalTests.ColdRenewalBatchesOnlyRequestedBeltGeometryAndSkipsMismatchedSystems`,
`CatalogGeographyTests.CelestialBatchesShareCachedIdentityAndMissingEntriesWithSingleLookups`,
`ResourceRenewalTests.StartupRenewsOverdueBeltsOnceAndLeavesLaterDeadlinesAlone` and
`ResourceRenewalTests.StartupRenewalRollsBackEarlierBatchesWhenALaterDeadlineFails` by exact fully qualified name.
Fixture-ID and reused-connection assertions were corrected during test development before the final run.

The final OR-combined `FullyQualifiedName~Eden.Protocol.Tests.` filter selected `Hosting`,
`Persistence.WorldInitializationTests`, `Persistence.LiveWorldTests`, `Persistence.CatalogGeographyTests`,
`Persistence.CatalogProviderTests`, `Mining.ResourceRenewalTests`, `Mining.AsteroidFieldTests`,
`Economy.EconomicLifecycleTests`, `Capsuleers.CapsuleerStartupPerformanceTests`, `Administration.SkillEditorTests`,
`Administration.ModRuntimeTests` and `Administration.ModFoundationTests`. It passed 125 tests in 29.60 seconds of
command wall time (27 seconds runner duration), with three pinned-client package tests skipped because
`EDEN_TEST_CLIENT_ROOT` was not configured. The optional replay was exercised separately against the full fixture.
Tool and solution restore and the solution build passed with zero warnings/errors; solution restore/build took
9.05 seconds. Both Python policy suites passed (8 catalog tests and 9 formatting tests) in 1.95 seconds.
`tools/Format.ps1 -Check` passed, including C# style, CSharpier and the 140-character code-width policy.
The full .NET suite was not run.

### Live acceptance

Not performed; agent client testing is disabled. Production readiness after this change remains unmeasured.

### Optional maintainer checks

Compare the next normal production boot's per-phase timings and final listener readiness with the supplied log.

## Orderly host shutdown

Eden drains the game listener, HTTP services and chat, then stops maintenance and mods before the final resident
checkpoint. Shutdown collects failures across those steps and reports them after attempting the checkpoint.
One failed mod stop callback does not prevent later callbacks from running. An automated test injects listener
and mod failures and reopens the saved world to verify that the later callback's position change survived.

**Automated validation.** The exact shutdown regression passed in 6.30 seconds of test wall time. The focused
hosting, `LiveWorldTests` and `ModRuntimeTests` selection passed 49 tests in 7 seconds of runner-reported duration.
The optional mod packaging test passed separately with the pinned client data configured.
Restore, build, both Python policy suites and formatting verification passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Gateway stream shutdown (November 15, 2026)

The public gateway's `Requests.Send`, `Notices.Consume` and `Events.Publish` methods keep duplex HTTP/2 streams open.
Previously their read loops watched only request cancellation, so a connected subscription could keep `StopAsync`
waiting until the host's default 30-second shutdown deadline. This is the streaming shutdown case described by
the [gRPC .NET maintainers](https://github.com/grpc/grpc-dotnet/issues/2357).

Gateway middleware now closes active gateway transports on `ApplicationStopping`, waking the real gRPC request
cancellation token. Simply replacing `HttpContext.RequestAborted` did not release the transport in the regression.
This closes idle streams as soon as graceful shutdown begins. It preserves ordinary client cancellation and the
existing game/chat drain, maintenance stop, mod callbacks and final resident checkpoint. Each registered shutdown
step logs its name and elapsed seconds, including a failed step, so host logs can distinguish listener drains from
checkpoint cost. The game listener reports its own completion instead of reporting that all of Eden has stopped.

### Automated validation

The regression opens a real HTTP/2 connection, flushes a protobuf message, keeps the request body open, confirms the
response headers, and requires `StopAsync` to finish within five seconds. Against the original gateway, all three
stream methods exceeded that bound. Initial test-harness attempts buffered the request and failed before establishing
the stream; they were corrected before the baseline comparison. The final fix passed all three cases in a
7.41-second test command. The initial exact filter was
`FullyQualifiedName=Eden.Protocol.Tests.Gateway.GatewayTransportTests.ShutdownCompletesWithAnOpenClientStream`.
The combined filter selected `Eden.Protocol.Tests.Gateway`, `Eden.Protocol.Tests.Hosting`,
`Eden.Protocol.Tests.Persistence.LiveWorldTests` and `Eden.Protocol.Tests.Administration.ModRuntimeTests`.
All 84 available tests passed in 9 seconds of runner-reported duration on the final revision; the optional pinned-client plugin packaging
test was skipped because its client fixture was not configured. The existing shutdown-failure regression still
reopened the world and verified the mod callback's final saved position. Tool and solution restore and the solution
build passed in 6.27 seconds with zero warnings and errors; both Python policy suites passed (8 catalog and 9 formatting tests).
The first formatting check identified one layout correction in the new test, which was applied with `tools/Format.ps1`.
The final `tools/Format.ps1 -Check` passed. The full .NET suite was not run.

### Live acceptance

Not performed; agent client testing is disabled. Remote shutdown duration remains unmeasured.

### Optional maintainer checks

After deploying, compare timestamped shutdown steps in `docker compose logs --timestamps eden` during the next stop.

## Chat listener and log output failures

The host monitors native chat alongside the game listener. An unexpected chat accept failure is logged and triggers
orderly shutdown. Chat disposal still closes and joins accepted sessions after a fault. Normal cancellation completes
the accept loop successfully. Chat retains build 3662168's direct TLS connection on port 5222.

Standard output and error each have a bounded queue. A full queue drops new entries, counts them, and reports losses
when the writer can make progress. Host shutdown waits up to two seconds for the writers. A stalled-stream test checks
that world work and checkpointing can still finish with a saturated queue.

**Automated validation.** The exact stalled-output and chat accept regressions passed in 5.98 seconds of test
wall time. The focused hosting, chat, `LiveWorldTests` and `TranslocationTests` selection passed 153 tests
in 58 seconds of runner-reported duration. Restore, build, both Python policy suites and formatting verification passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Verify chat reconnection after an orderly server restart.

## Encrypted reply size limits

Static inspection of the pinned build 3662168 archive (SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`) found that
`SocketGPS.pyj` sets `MaxPacketSize` to 10,485,760 and applies it to the native socket during connect.
The older evejs transport also budgets the four-byte prefix within that setting.
[Carbon IO's frame header at 8d8f339f](https://github.com/carbonengine/io/blob/8d8f339fd19f2e8095fcd90ad5415cb4ca00c331/src/protocol.h)
defines the length and flag bits.

Eden budgets 10 MiB including the header and AES padding for outgoing frames and retains a separate 16 MiB
encoded reply budget. Incoming frames and decompressed requests retain their 1 MiB limits. Replies that exceed
either outgoing limit are rejected before the first byte is written. A successful RPC result that cannot fit
is replaced with a native `CustomInfo` error, and the session can process the next call. An unrepresentable
server notification still ends its session so the client can resynchronize on reconnect.

**Automated validation.** The final selection passed 79 tests in 23 seconds of runner-reported duration.
It covered transport, `PilotServicesTests`, `PilotLoginTests`, `TargetLockSessionTests`, `PersonalAssetServiceTests`,
`MarketCatalogPerformanceTests`, `MarketReadCompatibilityTests` and `ConnectionOwnershipTests`. It included the
installed catalog valuation feed, ciphertext padding boundaries, the exact encoded limit and a second encrypted
call after an oversized reply. A wider pilot-session run was stopped after two asset tests failed at fixture setup
because the shared catalog already seeded their group. Both cases passed in the final selection after removing
the duplicate insert. Restore, build, both Python policy suites and formatting verification passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Verify a large reply and the oversized-reply error in build 3662168.

## Concurrent account login (November 12, 2026)

Character-roster snapshots identify the pilot whose state they read. Previously each snapshot acquired the world
persistence owner and then waited for every resident system. One unrelated system could hold up concurrent rosters
and other persistence work. A paused system reproduced the roster timeout before the change. Both accounts loaded
their own pilots while that same system remained paused after the change.

Launcher ticket issuance and redemption release SQLite ownership before asynchronously waiting for the world checkpoint.
The HTTP response and encrypted login still require durable ticket changes. A test pauses the first checkpoint write,
consumes tickets for two accounts, rejects both replays immediately, and verifies both deletions on disk after release.

**Automated validation.** The solution built in 27.69 seconds with zero warnings or errors. The two exact regressions
passed in 3.85 seconds. Direct invocation of the affected launcher, login, hosting and persistence tests passed 69 cases
in a 21.98-second run. Seven socket cases were blocked by Windows permissions. VSTest could not connect to its host.
The catalog and formatting policy suites passed eight and nine cases. CSharpier and the line-width check passed.
The .NET style command could not open its build-host named pipe. Restore used cached packages with NuGet audit disabled.

After rebasing onto `76fdd8df`, the solution built in 26.86 seconds with zero warnings or errors. A direct run passed
73 cases in 22.79 seconds. The selection included `ClientManifestTests`, `DeveloperAccountTests`, `LauncherAccountTests`,
`LauncherCleanupTests`, `PasswordConcurrencyTests`, `LiveWorldTests`, and `SystemRuntimeIsolationTests`, plus
`AccountRemainsOccupiedThroughoutScopeCleanup`, `LauncherTicketsUseTheHostClockAndIdentity`,
`SharesWorldAndGateButIsolatesPilotSessions`, `AsyncTransactionProjectsNewResidentPilotBeforeRoutineRows`, and
`RoutineProjectionPersistsNewResidentFounderBeforeItsDependents`.

**Live acceptance.** Not performed. Agent client testing is disabled.

**Optional maintainer checks.** Launch two different accounts together and verify both reach character selection.

## Launcher Omega account default (November 4, 2026)

Launcher API registration now explicitly saves `AccountCloneGrade.Omega` in the same transaction as the new account and credentials. Both standard and invitation-authorized developer registrations receive Omega; role assignment is independent. Existing launcher builds use the updated server behavior. The general database Alpha default and the existing native clone-grade adapters remain unchanged, and registration does not upgrade unrelated accounts. This is Eden's account-registration policy; no Carbon serialization, transport or simulation behavior changes.

The active local development world was backed up before a one-time conversion of all four existing accounts to Omega. Reopening the database and restarting the development server confirmed all four saved grades remained Omega. This conversion is local runtime data, not a migration that upgrades other worlds.

**Automated validation.** Tool and solution restores, solution build (zero warnings/errors), focused .NET filter `FullyQualifiedName~Eden.Protocol.Tests.Launcher|FullyQualifiedName~CloneGradeTests|FullyQualifiedName~PilotLoginTests` with `xUnit.MaxParallelThreads=4` (**29 passed**, **9 seconds**), catalog setup policy (**3 passed**), formatting policy (**9 passed**), formatting verification (**567 files**) and diff checks passed. Coverage includes actual HTTP registration, standard/developer roles, persisted Omega after world reopen, existing Alpha isolation, and native clone-grade/login/training behavior. No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Reconnect an existing pilot and inspect the native Omega status; its rendering remains unverified.

## Launcher accounts and developer roles

API v1 adds registration, launcher sessions, rotating remembered sessions, logout and single-use 180-second game tickets. Credentials and token hashes use additive Launcher tables; account/pilot identities and gameplay schema versions are preserved. The RSA/AES/challenge exchange remains unchanged. Manifest signing accepts only the exact fingerprinted 17,769-byte build 3662168 prefix. Private keys never leave the host.

Consulted [Carbon Blue crypto.cpp at af0d65b](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/crypto.cpp) for manifest-backed RSA and SHA-256 behavior. Pinned publicGateway/grpc/connectionConfig.pyj confirms that EVE_PUBLIC_GATEWAY_ADDRESS selects cleartext. The launcher uses a loopback relay with certificate-validated HTTP/2 TLS upstream for remote gateways.

Pinned carbon/common/script/sys/serviceConst.pyj gives WORLDMOD at bit 12, PROGRAMMER at bit 51, QA at bit 52, GMH at bit 53, GML at bit 54, and PLAYER at bit 61. Developer accounts receive those six roles; QA satisfies the Insider elevated-player mask and GML enables GM/WM Extras. The stored mask is sent in both login session_init and SessionInitialStateNotification. Standard accounts receive PLAYER. Developer registration requires a server-controlled invitation. Missing slash commands and privileged services remain unsupported.

Historical automated validation on the launcher branch: all 501 tests passed after integration with the committed hardener release, including launcher accounts, developer roles, HTTP throttling and the QA starter-system compatibility response.

After Computer Use was stopped, subsequent maintainer input produced server records confirming successful CreateCharacterWithDoll and selection of pilot test (90000003), at station 60015154 in ship 2000000000005. The final station scene and Insider/GM menus were not visually observed by the agent.

Historical live observations on the launcher branch: the Avalonia launcher created an invitation-protected developer account over the same PC's LAN HTTPS endpoint. Its prepared client connected on TCP 26200, verified build 3662168 and completed encrypted login/challenge verification. The client displayed character creation. The maintainer advanced to naming, where QA-only GetQAStarterSystemIDs was exposed. Pinned ccSvc._QAPickStarterSystem returns None for an empty system list, preserving normal school allocation; QA callers now receive that empty list, while standard callers remain unsupported. The underlying CreateCharacterWithDoll call retains ten arguments with a None override. Computer Use was stopped by the user with Escape after the fix was rebuilt. Subsequent maintainer input confirmed creation and selection server-side as recorded above; the final station scene, Insider/GM menus and the remaining native acceptance checks were not visually verified. The test topology used a non-loopback address and TLS on one machine, not a second-machine deployment.

### Main integration and test performance (November 4, 2026)

Integrated launcher branch `73da857` into main while retaining the hull audit export and the host's injectable clock. A production-service integration test checks single-use launcher tickets, account roles and expiry at the exact clock boundary. Fixture changes cache immutable base catalog bytes and parsed definitions while preserving independent writable databases and real world initialization. Identity helpers read only the required fields. The test runner now permits twelve conservative workers for the development machine's 14 cores / 20 hardware threads. Scratch databases use `artifacts/test-data` on the repository drive, with `EDEN_TEST_TEMP_DIRECTORY` available as an override, rather than the Windows temporary folder on C:.

**Automated validation:** tool and package restore passed; the final build passed with zero warnings/errors. The final focused run passed 34 tests in four seconds using `FullyQualifiedName~Eden.Protocol.Tests.Fixtures.TestCatalogTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Launcher|FullyQualifiedName~Eden.Protocol.Tests.Hosting`. This covers fixture isolation, initialization/migrations, accounts, developer roles, API throttling and host composition. Both Python policy suites passed (three catalog setup cases and nine formatting cases), and formatting verification passed across 394 files at the 140-character limit. A representative pair of Caracal cases, selected with `FullyQualifiedName~Eden.Protocol.Tests.Persistence.CombatHullTests&DisplayName~type: 621`, passed before and after the fixture optimizations: aggregate case duration fell from 14.69 to 6.17 seconds (about 2.4 times faster). That comparison preceded the scratch-directory move and is not a measurement of full-suite runtime. Two earlier full runs were interrupted at the maintainer's request, first to improve performance and then after C: disk saturation; neither is a pass. The maintainer then changed policy: full .NET runs require an explicit regression-check request. Repository instructions and GitHub validation now honor that opt-in; no full run covers this final integration.

**Live acceptance:** Not performed; agent client testing is disabled. Native rendering, input and gameplay feel remain unverified for this integration.

**Optional maintainer checks:** Sign in and launch through the desktop launcher; check remembered sign-in and tray/relay behavior with a running client.

### Six-character launcher passwords (November 4, 2026)

Launcher registration and the account-password command now accept 6–128 characters. The launcher password hint and hosting guides use the same range. Boundary coverage checks empty, five-, six-, 128- and 129-character passwords for both registration and password changes. Accepted credentials survive reopening; rejected changes preserve the prior password and active session and create no account. The HTTP registration/sign-in flow also uses a six-character password.

**Automated validation:** restore/build, 21 focused server tests (`FullyQualifiedName~Eden.Protocol.Tests.Launcher`, six seconds), both Python policy suites (three catalog and nine formatting cases), and formatting verification passed; the server validation sequence took approximately 32 seconds. Four launcher view-model tests (`FullyQualifiedName~Eden.Launcher.Tests.ViewModelTests`) passed in under one second using a clean Release build. The initial launcher Debug build was blocked by the open desktop executable; Release validation avoided that lock. No full regression suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Restart the server to apply the new password policy and use six characters in launcher account creation.

## Deferred client mod registration

The build-3662168 client stayed running without a window after receiving the Docker-published AutoMining 1.2.0
archive. The local archive matched the advertised hash. A read-only process sample showed the client frame clock
running. It did not identify the task that stalled startup.

AutoMining 1.2.1 restores the original Neocom startup method byte-for-byte. The mod loader is first imported by
the context-menu hook, and individual client modules register when the player opens Eden Mods. A mod that raises
during registration has its partially registered menu entries removed, and other installed mods can still register.
The original context menu remains available if the hook cannot load. The composed set identity includes the
compiler revision so rebuilding a selection publishes the corrected archive.

The pinned original archive was verified as SHA-256
`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`.
Four headless tests cover native menu fallback, deferred and isolated registration, and the existing mod command
and session adapters. A pinned archive comparison verified that the Neocom Run code object is unchanged.

### Automated validation

Forty focused .NET tests passed in 11.10 seconds, using the standalone Python compiler. The exact AutoMining package
test also passed with the pinned Windows DLL. The four client-mod tests, native skill-adapter test, both Python policy
suites, solution build, and formatting check passed.

### Live acceptance

The reported hang was observed before the change. No game client was launched to accept the changed archive.

### Optional maintainer check

Launch through Eden Launcher and open Eden Mods from the Neocom after reaching space.

## Startup exchange

The startup configuration identifies release 24.01, codename `V24.01`, region `ccp`, and port 26000. The client's packaged MachoNet version module specifies **496**. The installed GPS transport and the build-matched Blue marshaller supplied the message order, field types, and serialization rules. [Blue marshal implementation](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp)

Each startup frame begins with a four-byte little-endian payload length. Blue marshal version 0 starts with `7e` and a four-byte shared-object count. The verified startup frames use zero shared objects. Eden accepts unflagged frames up to 16 KiB during this phase and reads each frame to completion before processing it. [Carbon transport flags](https://github.com/carbonengine/io/blob/8d8f339fd19f2e8095fcd90ad5415cb4ca00c331/src/protocol.h)

| Order | Sender | Payload |
| --- | --- | --- |
| 1 | Eden | Seven-field tuple containing marker 170472, protocol 496, pilot count 0, version 24.01 as a double, build 3662168, byte string `V24.01@ccp`, and update status `Unknown`. |
| 2 | Client | Six-field compatibility tuple with the same first six values. |
| 3 | Client | The tuple `(None, b'QC')` requests queue status. |
| 4 | Eden | Integer zero reports an empty login queue. |

The implementation compares the observed client messages byte for byte. A status request ends the probe. A login request continues into the encrypted account session. The host logs progress without recording arbitrary payloads.

## Acceptance record

On November 1, 2026, two fresh Windows client processes sent the compatibility reply and queue check to the C# listener after receiving its greeting. Each used the isolated installation with the stock executable and script archive. The tests preserve the matching bytes and check a different build, an unsupported command, short reads, and invalid frame headers.

## Encrypted local authentication

The development account uses the client's SSO launch path. After its version reply the client sends a VIP-key request and a pair of RSA-encrypted AES parameters. Eden acknowledges key negotiation, decrypts the local ticket with the session cipher, and validates its signature and expiry. Each side proves receipt of the other's random challenge before the server issues the account session. Two fresh client processes reported `LLV Succeeded` and sent the authenticated `machoNet.GetServiceInfo` call.

The client uses AES-256-CBC with per-packet padding. Challenge hashes cover a Blue-marshaled one-element tuple. The signed client expression returns an empty dictionary; since November 9 it also installs the [native portrait adapter](characters.md#character-portraits-across-the-client--november-9-2026) before character selection. The outer MachoNet envelope may be zlib-compressed and contains another Blue stream for service arguments. The built-in string table comes from MIT-licensed Carbon Blue. [Carbon crypto](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/crypto.cpp) · [Carbon license](../carbon-license.md)

## Character selection

After authentication Eden returns service information and an initial player session. The client requests `charUnboundMgr.GetCharacterSelectionData`, primes its owner cache, then builds the pilot card. The original seeded roster contained one player account and one pilot with ID 90000001, an Ibis, and the Caldari Navy Assembly Plant at Jita IV – Moon 4. Historically the portrait used the client silhouette; [native portrait rendering](characters.md#character-portraits-across-the-client--november-9-2026) now supplies saved appearances or catalog defaults.

Selecting the card checks the single-login policy, resolves the population service and its load-slot request, checks character lock status, and sends `SelectCharacterID`. Eden loads the account’s docked pilot from SQLite and validates the selected ID before sending the world-session transition. Unsupported service calls receive a MachoNet error.

### Live verification

On November 1, 2026, the staged build 3662168 client displayed the account's pilot name, ship, and Jita station. A click on the card sent the selection request, and the C# host accepted character 90000001. A second login to the same running host fetched the same pilot in a fresh session. The character-selection tests cover the roster, valid and invalid selections, and unsupported methods.

### Character selection population relocation

`populationCap.GetCharacterLoadSlot(charID)` can offer nearby destinations to the authenticated owner of an eligible
ship docked at an NPC station. The configured hub threshold counts connected players who have selected a character,
including docked pilots. The client presents the alternatives when it receives at least two available systems. Each
offer lasts two minutes on its connection and keeps the same keys when the eligible pilot asks again with unchanged
options.

The bound `MoveCharacterToNewSystem(charID, systemID, slotKey)` rechecks the offer, the pilot's active ship and current
station, current occupancy, and station docking access. It moves that ship to the configured NPC station in one
resident commit. The ship keeps its contents and the account keeps its hangars and home station. Active PvP timers,
other selected pilots of the account, pending biomass, and restricted capital hulls block relocation. The chosen
destination is counted against capacity until the pilot selects or the arrival reservation expires. The normal
selection flow reads the new location. This opt-in applies at character selection and serves as a relocation offer.

Set `EDEN_LOGIN_POPULATION_RELOCATION` to a JSON object with an origin system, a positive pilot threshold and two or
more approved NPC station IDs. The stations must be in distinct high-security systems linked to the origin by
reciprocal gates. For example, these mounted catalog IDs select Jita, Perimeter and New Caldari.

```json
{"OriginSystemId":30000142,"MaximumPilots":4,"DestinationStationIds":[60000358,60000682]}
```

Build **3662168** `characterSelection.pyj` (`604398849adf`) passes the chosen system and its issued key, then sends the
ordinary `SelectCharacterID`. Carbon `moniker.pyj` (`866c8761ce41`) supplies the nested load-slot request and the
connection-bound follow-up. EVE.js **261130.2** `populationCapService.js` (`ecb86ee0a956`) supplies the system-key
dictionary shape. CCP documented the original Jita login relocation, and EVE University describes the hub's load.
[CCP character nodes](https://www.eveonline.com/ru/news/view/fixing-lag-character-nodes) ·
[EVE University trade hubs](https://wiki.eveuniversity.org/Jita)

**Automated validation.** `NativePopulationCapRelocatesOnlyTheOfferedDockedHullAndKeepsSelectionUsable` passed in
13.20 seconds after a 14.64-second build. It covers the native moniker and slot dictionary, duplicate reads, expiry,
connection and account isolation, capacity changes after a quote, PvP timers, move retry, selection, and checkpoint
reopening with the same hull and cargo. The focused `PopulationRelocationTests`, `PilotLoginTests`, `PilotBindingsTests`,
`TypedCallResultTests`, and `ConnectionOwnershipTests` run passed 20 cases in 19.56 seconds after a 1.27-second build
with `RouterReportsKnownClientRoutesWhenNoHandlerAcceptsThem` excluded. A clean **8a3d08e3** baseline reproduced that
case failing at its Dogma inspection assertion in 30.18 seconds after a 48.92-second build. Both feature builds had
zero warnings and errors. All 21 route classifier cases passed and recognize the four population methods.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Enable the relocation option with two qualifying neighbors, fill the configured hub
threshold, and select an eligible docked character. Choose an offered system and check that the same ship and cargo
appear at the configured station.

## Docked session and inventory

Build 3662168 accepts a command-16 `SessionChangeNotification` before the successful `SelectCharacterID` reply. Its body is `(sessionID, (0, changedFields), nodesOfInterest)`. Each changed field contains its previous and new values. A docked session sets `stationid`, `stationid2`, `locationid` and `solarsystemid2`. The in-space `solarsystemid` stays unset. An invalid selection returns only the call error.

The client binds `dogmaIM.GetAllInfo` to prime pilot and ship state. It uses `stationSvc.GetStationItemBits` for the station model and `map.GetStationInfo` for the station row. The station inventory broker binds to `(60003760, 15)`. Its first call can be nested in the bind request. `GetInventory(10004, None)` returns the hangar handle, while `GetInventoryFromId(shipID, 1)` returns the ship handle. The hangar lists the assembled ship with hangar flag 4. The ship's own hold starts empty. Inventory rows use native `blue.DBRow` and `blue.DBRowDescriptor`. `config.GetMultiLocationsEx` supplies the owned ship's name. All handles are scoped to the authenticated connection.

### Static data provenance

The SQL seed contains extracted values from the staged Windows client build 3662168. Resource names refer to entries in its `resfileindex.txt`. The following SHA-256 digests cover the uncompressed source files.

| Source | Extracted values | SHA-256 |
| --- | --- | --- |
| `bin64/staticdata/mapObjects.db` | `npcStations` row 60003760, station type, owner, orbit, operation, system and coordinates | `2E04B4162CB4E80097A6A304DDD471FA1E8ED1E78B4E62F9310810877277467D` |
| `staticdata/starmapcache.pickle` | Jita 30000142 belongs to constellation 20000020 and region 10000002 | `726B2735F60BC9098CB76D8FA5147A42A146E87188F7896B39B905B33171B4A4` |
| `staticdata/types.fsdbinary` | Ibis 601, group 237, cargo capacity 125 m³, station type 52678, group 15 | `16D778CBD9ABCF9FEE988DF84DB7B21B00E7D7C578371849351AB2F41B2CBF0A` |
| `staticdata/groups.fsdbinary` | Ship category 6 and station category 3 | `9EFD21D6219802B4D980E475A186B0B3C2A3DC56BF6BBBA1EC3314F3295113CA` |
| `staticdata/typedogma.fsdbinary` | Ibis attribute 102, two turret slots | `39D13BB393A7A28B7C2365319A5CE359EB8B5C61D556B17F321E9ABCE4DAFD93` |

### Docked acceptance record

The staged client rendered the Ibis inside Jita IV – Moon 4 and opened its native Inventory window. After restarting the server and client, the active inventory entry read **Ibis (Ibis)**. The host reported ship `1000000000001` at station `60003760`. SQLite contained one ship owned by pilot `90000001` and passed its integrity and foreign-key checks. Ancillary services including bookmarks, contracts, and the separate public gateway are incomplete.

## First flight

Undocking the owned Ibis changes `locationid` from the station to Jita, clears both station fields, and sets `solarsystemid`. Docking reverses those changes. The pilot and ship IDs stay the same. In space the client binds its inventory broker to the system with group 5 and binds `beyonce` to the system ID.

Eden sends `DoDestinyUpdate` after the ballpark bind. Its `SetState` carries a full-state stream with the simulation tick, a rigid station and a free ship, plus the corresponding slim items. Jita's station radius is 100,000 m. The Ibis has a radius of 47 m, mass of 1,163,000 kg, agility of 4.5, and base speed of 295 m/s. These values come from the pinned types and typedogma resources listed above. [Destiny stream implementation](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp) · [Destiny motion integration](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)

A direction or speed command changes the local course. Stop commits the current position and sends the ship's position and zero velocity back to the client. When Dock is selected outside interaction range, the client first follows the station and requests docking on arrival. Eden checks the ship, station and surface distance before accepting the request.

SQLite world version 4 adds a flight row keyed by ship ID. The station on the ship identifies its home port and system. A flight row supplies the active space position. Eden checkpoints moving ships about once a second and removes the row on docking. Login starts the ship at rest at the last committed position.

### First-flight acceptance, November 2, 2026

Using staged Windows build 3662168, Eden Pilot undocked the Ibis and double-clicked open space. In one run the station range increased from 453 m to 1,699 m. After **Stop My Ship** and a restart of both processes, Overview still showed 1,699 m and the HUD showed 0.0 m/s. A separate Dock request from 7,394 m completed the approach and opened the hangar.

On the final build the HUD showed 224 m/s during flight and 0.0 m/s after **Stop My Ship**, with the station 2,254 m away. Selecting **Dock** returned the Ibis to the Caldari Navy Assembly Plant. After another server and client restart, the character card showed the Ibis in Jita. Selecting Eden Pilot opened the station with **Ibis (Ibis)** active in Inventory. The host loaded ship `1000000000001` at station `60003760`. SQLite passed integrity and foreign-key checks.

Automated checks passed separately. Restore and build succeeded without warnings, all 29 tests passed, and formatting verification passed. The tests cover movement with a controlled clock, restart in space and in station, approach, docking range, ship identity and the snapshot layout.

## Two pilots in Jita, November 2, 2026

World version 5 adds a second local account, Eden Wing, with its own pilot and Ibis. The signed ticket identifies the account. Both accounts can connect concurrently, and a second session for the same account is rejected.

Each client receives its own ship as the ballpark ego. The initial snapshot includes other connected ships in the same system. Once the observer has bound the ballpark, Eden sends `AddBalls` when another ship appears and `RemoveBall` when it docks or disconnects. Movement and stop commands use the observing client's simulation tick.

**Live observations on earlier revisions.** Both staged clients selected their own pilot and undocked in Jita. With Wing stopped, its Overview showed Eden Pilot moving from 1,687 m to 2,144 m. With Pilot stopped, its Overview showed Wing moving from 11 km to 12 km. That run exposed a speed discrepancy near the station hull. After correcting station contact and course updates, Wing observed Pilot at 294 m/s and later at rest 23 km away. Disconnecting Wing removed it from Pilot's Overview, but the displayed station range jumped. That prompted the switch to individual ship arrival and departure messages.

**Automated checks on the committed revision.** Restore and build passed with zero warnings or errors, all 34 tests passed, and formatting verification passed. The flight tests cover peer arrival, course changes in both directions, departure, and stopping at the station surface.

**Maintainer live verification on `64360ce`.** The maintainer confirmed that each pilot saw the other Ibis move and stop in Overview. When one pilot disconnected, only that ship disappeared. The stationary observer's range to Jita Trade Hub stayed steady.

## Character logoff to selection, November 4, 2026

The user reported an **Invalid Packet Destination** dialog for `userSvc.UserLogOffCharacter` when choosing Log Off. In build 3662168's `eve/client/script/parklife/gameui.py`, `GameUI.LogOffCharacter` passes the no-argument remote method to `sessionMgr.PerformSessionChange('logoff', ...)`. A truthy result invokes `DoCharacterLogoff`, which chains `ProcessSessionReset`, closes character windows, broadcasts `OnSessionReset` and activates `charsel` on the existing connection. Python None would deny the transition. The inspected `code.ccp` SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

`CharacterLogoffHandler` now owns this account-phase call. For a selected pilot it checkpoints motion, cancels connection-owned module repeats and NPC combat, removes shared target locks, resets industry monitoring and deferred inventory primes, and disposes the flight using the existing disconnect save/removal behavior. It clears pilot/location bindings, queued old-pilot notifications, the active pilot and the session's next skill deadline. Account bindings, authentication and the monotonically allocated binding IDs remain. The roster is reloaded from persistence so reselection sees the saved ship/location. Saved training is neither paused nor deleted and continues by UTC deadlines.

The initial implementation sent the existing Macho session-change envelope before replying True, clearing the previous character/ship/location fields. The supplied November 29 client log showed this preempted the client's own `DoCharacterLogoff` reset; the follow-up below supersedes that packet behavior. Selected-pilot calls are gated until a new owned pilot is selected; old bound references remain invalid even after reselection. A logoff request without a selected pilot returns False, and malformed arguments are rejected without deselecting the pilot.

**Automated validation.** Tool restore, solution restore, Release build (zero warnings/errors), 175 focused .NET tests (29 seconds), both Python policy suites (3 catalog and 9 formatting cases), and `Format.ps1 -Check` passed in 41.65 seconds overall. Focused simulated-session tests cover docked/in-space logoff, session-field clearing before the True reply, repeated logoff/reselection and switching to another owned pilot on the same connection, malformed requests, stale binding rejection, observer ship removal, target-lock cleanup, pending notification cleanup, saved positions, continued training and stopping an active afterburner's repeats across reselection. Development checks initially caught incomplete test setup (targeting attributes, a dock-only inventory request and a baseline-versus-active-speed assertion); the corrected cases pass. Release output avoids the running Debug server's locked files; that process remains on its existing binaries. No full .NET regression run was requested or performed. The final filter was:

```powershell
dotnet test --no-build -c Release --filter 'FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~TargetingTests|FullyQualifiedName~PropulsionTests|FullyQualifiedName~TackleTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~IndustryTests|FullyQualifiedName~PilotTrainingTests|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting' -- xUnit.MaxParallelThreads=4
```

**Live acceptance.** Not performed; agent client testing is disabled. The user's screenshot establishes the original error, not acceptance of this implementation. Native session reset, rendering and return to character selection remain unverified.

**Optional maintainer checks.** Rebuild/restart the server; choose Log Off while docked and select another owned character; repeat from space and confirm the old ship disappears for an observer and the next selection has no old module/target state.

## Character logoff reset sequencing follow-up, November 29, 2026

The supplied `session.lsw` shows the server's pre-reply `SessionChangeNotification` clearing location fields before the
pinned client's `DoCharacterLogoff` runs. `crimewatchSvc.ProcessSessionChange` and `clientDogmaIM.ProcessSessionChange`
then fail while looking up the now-cleared location, and `sessionMgr.ProcessSessionReset` reports a subsequent reset
error. Successful `userSvc.UserLogOffCharacter` now clears server-side pilot state and returns True without sending
that redundant notification; the pinned client performs its own reset after the reply. Server-driven pilot loss still
uses the remote notification. Those remote exits clear corporation role masks to integer zero, avoiding the earlier
`None | None` failure.

Build 3662168 `code.ccp` (SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`) confirms
the sequencing in `eve/client/script/parklife/gameui.pyj`. `LogOffCharacter` passes `UserLogOffCharacter` to
`PerformSessionChange` before calling `DoCharacterLogoff` (offsets 115–145). `DoCharacterLogoff` then chains
`ProcessSessionReset` (offsets 60–63).

The log also showed the character selector calling `shipCosmeticsMgr.GetEnabledCosmetics(None)` after deselection.
The [ship emblem fitting handler](inventory.md#ship-emblem-fitting) returns an empty fitting for the selector's cleared
ship ID and reads the saved fitting for an active hull on the account roster.

**Automated validation.** Three focused cases passed: both station/space
`CharacterLogoffUsesClientSessionResetAndAllowsAnotherOwnedPilotOnTheSameConnection` cases and
`ServerInitiatedSessionExitClearsCorporationRoleMasksToZero`. They verify the redundant notification is absent during
explicit logoff, account selection continues on the same connection, and role masks remain valid for server-driven
exits.

**Unresolved log entries.** The capture also reports a `set object doesn't support item deletion` error in the
client's `ProcessSessionReset`; the server-side regression cannot confirm whether avoiding the duplicate delta removes
it, so native acceptance is still needed. XMPP close/lost-connection exceptions originate in client packages not
present in this repository.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Restart the server and verify logout reaches character selection without remote
session-change callbacks; separately validate chat shutdown.

## Login-time gateway reads, November 29, 2026

The first login capture showed 501 responses for active payment schedules, career-goal definitions, daily goals and
unclaimed achievement rewards. Eden has no payment schedules, daily-goal state or newer achievement reward ledger,
so those reads receive their native empty protobuf responses. Career-goal definitions are excluded because the client
requires real definitions and progress, as detailed below. The achievement reward handler uses the pinned build's
exact `eve_public.achievement.reward.api.GetUnclaimedRequest` route.

The follow-up login capture confirms the daily goals and active-schedule lookup now return successfully. It exposed
unhandled payment-schedule detail (`eve_public.payment.schedule.api.GetRequest`) and campaign-list
(`eve_public.campaign.api.GetAllRequest`) reads; those stateless reads now also receive empty responses.

The capture also shows that empty career-goal definitions and progress are not valid substitutes for service data.
The client assumes a career-path goal definition exists for path 4, then dereferences its `goal_id`; an empty
definitions response therefore produces an `AttributeError`. Both career-goal reads now remain explicitly
unsupported until Eden can provide native definitions and per-character progress.

The November 29 LogLite export (rows 7873 and 7877) traces the definition request from the Opportunities board's
login-time `PlayerRelevanceProfile._build_profile` through `_get_score_from_acp`. The December 4 screenshot shows the
same career-goals error. Eden's signed login adapter supplies the native default score of one for each of the four
career tags to that Opportunities function. The board still builds and updates its profile through native code.
Career Portal requests remain explicitly unsupported. Build **3662168** `jobboard/client/relevance_profile.pyj`
(`7cae5e93b2c6`) supplies the default and confirms the dependency. EVE.js **261130.2** retired its 24.01 career-goal
service after moving career progression into the 24.02 achievement system.
[AIR Career Program](https://wiki.eveuniversity.org/AIR_Career_Program)

The December 4 LogLite screenshot shows the same ballpark timeout for process 19860. The matching
`eden-presence-19860.log` records a successful `StationSvc.GetGuests` call and the docked guest panel listing the
selected character. Eden supplies a nonempty station guest list only for a docked pilot. In build **3662168**,
`eve/client/script/remote/michelle.pyj` creates a local ballpark in the `inflight` or `structure` primary view when
`session.solarsystemid` is set and removes it in other views. `GetBallpark(doWait=True)` polls local readiness for
30 one-second simulation intervals and reports the timeout through `clientStatLogger.LogString`. In the November 29
LogLite export, row 3581 logs the first wait after bracket service startup and before character selection at
row 4507. The station guest reply is at row 7120 and the timeout is at row 20404. The pinned `bracketMgr.pyj`
startup schedules `SoftReload`, which waits for a park and returns if none appears. Station login requires no
server Destiny state. The December 4 screenshot's exception #10 shows only the generic tasklet header, so its
cause remains undetermined without the stack trace. The offline inspection used the original `code.ccp`
(SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`).

Separate flatbuffer CDN requests for achievement definitions, character-title definitions and space content-map tags
remain unsupported. Those responses require valid version checkpoints and downloadable, checksummed flatbuffer
content; returning a default protobuf or fabricated checkpoint would make the client fail later while fetching or
decoding the content. A preceding capture also reported ship-SKIN gateway 401s; authorization is required for these
reads and must not be bypassed with unauthenticated state. The skill-plan 401 is intentionally deferred as requested.

Two startup localization exceptions arise while the pinned client's freelance-project mock definitions validate
localized text with a missing `min_value` argument. Their stack traces stay inside client package initialization and
do not represent failed Eden requests.

**Automated validation.** `FullyQualifiedName~GatewayRequestsTests` passed all 30 cases after the follow-up route
fixes. Focused gateway tests cover the native achievement reward route, empty responses and malformed protobuf
rejection. The exact `ConcordOverviewTests.NativeNpcOverviewKeepsConcordBlueAndUsesAdvertisedNpcBounties` filter
passed in 3.05 seconds after a 1.49-second build. Its pinned Python 2 harness runs the native job-board profile
builder after installing the signed adapter and checks the four baseline scores, existing activity scores, and
repeated installation without any career-goal request.

The December 4 integrated run passed all 66 cases in 26.07 seconds, including the pinned Python 2 tests.
The filter combined the `CharacterPortraitTests`, `PilotLoginTests`, `ConcordOverviewTests`,
`InformationGatheringTests` and `GatewayRequestsTests` classes with the two exact
[recommendation tests](operations.md#recommendation-tree-state-december-4-2026).

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Restart the server and check Neocom rewards, daily goals, payment schedules and
campaigns. Career goals require real definitions and progress before client acceptance.

## Definition and Neocom startup diagnostics

The December 4, 2026 LogLite capture shows achievement and character title definition errors. The saved November 29
capture has both full `Not Implemented(501)` messages. Build **3662168** initializes both repositories unconditionally
in `gameui.py` lines 711–712 (`fda542c00fd5`). Eden returns 501
for `eve_public.achievement.definition.api.cdn.GetLatestRequest` and
`eve_public.cosmetic.character.title.definition.api.GetLatestRequest`. Each client provider logs the failed request
and rethrows when the local cache has no version. The pinned `content/client/flatbuffer/provider.py` lines 39–112
(`40df0c949a8c`) require a successful checkpoint with a version, checksum and HTTPS download on port 443 for a
fresh cache. The pinned resource manifests contain no `.achv` or `.chti` assets. EVE.js **261130.2**
`achievementGatewayService.js` (`44af17325ef4`) uses its own HTTPS content server and definition files sourced from
client build **3693310**. Serving definitions for Eden requires compatible assets and a download endpoint.

The Bounty Office and Aura Guidance label messages originate in the pinned Neocom. In `eveCommands.py` lines
752–757 (`387ec97d6f21`), Aura Guidance is conditional on a feature flag that defaults to disabled, and Bounty Office
is conditional on the host's player bounty policy. The client still reads the button entries and tries their label
fallbacks before checking window visibility. `btnDataRaw.py` lines 73–76 (`f7d21747a075`) give Bounty Office no
fallback label and give Aura Guidance the key `AuraGuidanceWnd`, which is absent from the stock
`localization_fsd_main.pickle` (`61f854588cc2`). Both diagnostics originate in `btnDataFactory.py` lines 53–71
(`5968beb00625`). Eden's `hide_player_bounties` setting follows the [host's bounty policy](combat.md#historical-player-bounties).

**Automated validation.** Compared the saved LogLite messages with the pinned client code, localization resource,
resource manifests, and Eden and EVE.js gateway routes.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Safe logoff in space

The `ship` moniker accepts `SafeLogoff()` and `AbortSafeLogoff()` with no arguments. Start returns a Python list of
localized condition paths. An empty list admits the request and is sent before `OnSafeLogoffTimerStarted`, which
carries a 64-bit FILETIME 30 seconds ahead. The manual abort returns Python None and the native button closes the
timer. Changes during the countdown send `OnSafeLogoffAborted` with one localized cause or `OnSafeLogoffFailed`
with a list of conditions. Duplicate requests report the existing countdown without restarting it.

Eden checks the active ship's combat timers, warp, movement, cloak, arrival protection, Abyssal space, fleet, modules,
probes, controlled drones and fighters, and incoming and outgoing targeting. A target lock attempt can cancel the
countdown even if the lock clears between session updates. Accepted jettison, cargo scooping, structure recovery, and
deployable launches also cancel the countdown. Directional scanning remains available. The countdown belongs to the
selected connection and ship. A transport loss before activation follows the ordinary timed logoff rules.

At the deadline, Eden rechecks the selected ship, eligibility, and resident Crimewatch state before withdrawing the ship.
Completion keeps the ship withdrawn across a clock rewind. The active ship, saved position, and skill training remain
available on reselection. `OnSafeLogoffActivated()` invokes the client's own character reset or quit action. The
authenticated session can select a character again.

Build **3662168** evidence comes from `eveMoniker.py` lines 43–50 (`8176db461f99`), `menuFunctions.py` lines 223–229
(`a9c1c4c49984`), `safeLogoffTimer.py` lines 47–75 and 137–175 (`8bbf6d236798`), `gameui.py` lines 945–987
(`fda542c00fd5`), and `eveSessions.py` lines 287–291. Carbon's pinned `moniker.py` lines 138–153 (`b1dc7e49c533`)
shows the nested binding call. Localization paths were checked in the stock
`localization_fsd_main.pickle` (`61f854588cc2`). EVE.js **261108.1** `shipService.js` and `safeLogoffRuntime.js`
(`c34c3573c11c`, `d1d6b2071400`) corroborate the bound-call result and countdown behavior.
[CCP Safe Logoff](https://support.eveonline.com/hc/en-us/articles/115001018305-Safe-Logoff) · [EVE University timers](https://wiki.eveuniversity.org/Timers#Log_Off_Safely)

**Automated validation.** Six exact `SafeLogoffTests` cases passed in 15.68 seconds. They cover the native bound reply,
duplicate and docked requests, the exact deadline and clock rewind, observer removal, reselection, manual abort, movement,
a peer lock that clears between frames, NPC aggression at the deadline, and ordinary disconnect before activation.

The affected filter passed 221 cases in 114.28 seconds with zero failures or skips. It covered Safe Logoff and ordinary
character logoff, pilot sessions, Crimewatch, targeting and lock replies, gate cloaks, flight sessions, tethering,
propulsion, jettison, wrecks, and exact structure and capital deployable cases. The solution built in 0.68 seconds
without warnings or errors. The Python catalog and formatting policy suites (8 and 9 cases), catalog runtime policy,
.NET style, scoped CSharpier, line width, and documentation links passed. The repository-wide formatter flagged six
ignored NuGet XML files under `.artifacts`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** With a second pilot observing, complete **Log Off Safely** and reselect your character.
Start it again and use the native Abort button to confirm the ship stays in space.

## Client-requested exit logging, November 4, 2026

The user reported an **Invalid Packet Destination** dialog while exiting the client: `Unsupported local call eventLog.LogPlayerRequestedDisconnect`. Build 3662168's `eve/client/script/sys/clientStatsSvc.py` confirms that `ClientStatsSvc.OnProcessExit` calls `sm.ProxySvc('eventLog').LogPlayerRequestedDisconnect()` with no arguments whenever MachoNet is connected, regardless of whether a character has been selected. The preceding `LogClientStats(session.sid, session.locationid, [finalPackage], isShutdown=True)` is only sent with a selected character and was already acknowledged. The inspected script archive has SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. This is a client service compatibility contract; no Carbon transport or serialization change is needed.

The account-phase compatibility handler now acknowledges the exact no-argument disconnect-log call with Python None, before and after selection. Retries also succeed. This acknowledges exit intent without prematurely closing the connection; ordinary transport teardown continues to own session cleanup. No gameplay or world state is changed. Malformed calls and other event-log methods retain their unsupported-call response.

**Automated validation.** Tool restore, solution restore, Release build (zero warnings/errors), 32 focused .NET tests (4 seconds), both Python policy suites (3 catalog and 9 formatting cases), and `Format.ps1 -Check` passed in 17.22 seconds overall. Simulated-session regression tests assert successful None replies before/after selection, repeated exit reports, a successful subsequent time query, unchanged saved pilot state, and rejection of extra arguments/unknown methods. The filter was `FullyQualifiedName~PilotServicesTests|FullyQualifiedName~PilotLoginTests|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, run with `dotnet test --no-build -c Release` and `-- xUnit.MaxParallelThreads=4`. Release output avoided the running Debug server's locked files; that process remains on its existing binaries. No full .NET regression run was requested or performed.

**Live acceptance.** Not performed; agent client testing is disabled. The user's screenshot establishes the original failure, not acceptance of the fix.

**Optional maintainer checks.** Rebuild/restart the server, then exit the client from character selection and from a selected pilot to check that the reported dialog no longer appears.

## Connection admission and stalled transport recovery (November 6, 2026)

Pending native logins now have separate global/per-address admission from authenticated accounts. Defaults are eight active sessions, sixteen pending logins, and four pending logins per remote IP; loopback can use all sixteen pending slots. IPv4-mapped addresses share the IPv4 allowance. Promotion and cleanup release pending capacity exactly once; account admission remains held until scoped cleanup finishes. Excess connections close promptly while the accept loop continues.

Native frames receive a fixed thirty-second completion deadline after their first byte, and native/chat writes have a thirty-second deadline. Idle frame readers remain quiet until data or shutdown. These are host recovery limits: build 3662168 packet formats and payload bounds are preserved. Consulted Carbon IO `protocol.h` at `8d8f339fd19f2e8095fcd90ad5415cb4ca00c331` (https://github.com/carbonengine/io/blob/8d8f339fd19f2e8095fcd90ad5415cb4ca00c331/src/protocol.h).

Automated validation is recorded below. Live acceptance: Not performed; agent client testing is disabled. Optional maintainer check: reconnect after a network interruption; native presentation remains unverified.

Automated validation: pinned tool/solution restore and build passed (zero warnings/errors; final build 7.77 seconds). Filter: FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~Eden.Protocol.Tests.Transport|FullyQualifiedName~Eden.Protocol.Tests.Chat|FullyQualifiedName~Eden.Protocol.Tests.Launcher. All 98 cases passed in 10 seconds, including deterministic deadlines and the sixteen-pending-connection socket regression. Both Python suites passed (3 catalog, 9 formatting); formatting and diff checks passed. No full .NET suite was requested or run.

## Password verification outside world ownership (November 6, 2026)

Sign-in now reads an immutable credential snapshot and closes its world connection before password verification or rehashing. A short transaction rechecks the stored hash before issuing a session, so a password changed during verification cannot create a session with obsolete credentials. Password changes also calculate their hash before opening the transaction. Real and unknown-account dummy hashes use the same 210,000-iteration policy through a narrow injectable server dependency. Existing password limits, token formats and durable authentication commits remain in effect.

Live acceptance: Not performed; agent client testing is disabled. Optional maintainer checks: none; this milestone changes server-side synchronization only.

The first focused run passed 56 cases and exposed a rehash-path SQLite table lock: session creation queried roles through a second connection after modifying credentials. Roles now use the existing transaction. The corrected run below covers that fix as well.

Automated validation: pinned tool/solution restore and build passed (zero warnings/errors; corrected build 1.65 seconds). Filter: FullyQualifiedName~Eden.Protocol.Tests.Launcher|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~Eden.Protocol.Tests.Persistence.LiveWorldTests. All 57 cases passed in 11 seconds after the correction, including paused verification/password-change/rehash work, stale credential rejection and durable authentication. Both Python suites passed (3 catalog, 9 formatting), and formatting/diff checks passed. No full .NET suite was requested or run.

## Bounded authentication retention (November 6, 2026)

Authentication initialization and a clock-driven fifteen-minute host worker now retire expired tickets and expired/revoked session families. Each transaction examines at most 256 candidate families and deletes at most 256 rows per deletion phase; each maintenance run performs at most eight transactions and releases world ownership between them. Parent sessions are removed only after their ticket and refresh children are gone. Active families retain used refresh-token hashes, so replay still revokes the entire family. Indexes cover family expiry/revocation, child session references and ticket expiry, through the existing additive launcher initializer.

Cleanup commits remain durable before returning. Background failures are logged and retried on the next interval; resident pending changes retain the checkpoint retry behavior. Host shutdown stops scheduling and awaits any admitted cleanup before resident-world disposal. Large backlogs drain over multiple intervals rather than taking an unbounded startup or world transaction.

Automated validation: pinned tool/solution restore and build passed (zero warnings/errors; final build 2.58 seconds). Filter: FullyQualifiedName~Eden.Protocol.Tests.Launcher|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~Eden.Protocol.Tests.Persistence.LiveWorldTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests. All 67 cases passed in 10 seconds, including active refresh replay, child deletion bounds, expired/active reopen behavior, simulated periodic scheduling/shutdown and failed-checkpoint recovery. Python policy and formatting checks are recorded below. No full .NET suite was requested or run.

Live acceptance: Not performed; agent client testing is disabled. Optional maintainer checks: none; this milestone changes server-side retention only.

Both Python policy suites passed (3 catalog cases in 0.23 seconds, 9 formatting cases in 0.02 seconds). Formatting verification checked 798 files; line-width and diff checks passed.
## Launcher CA certificate downloads

The optional launcher endpoint `GET /api/v1/ca-certificate` returns a DER certificate loaded from the operator's configured public
CA file. It is available over HTTPS before sign-in and returns HTTP 404 when unconfigured. Existing metadata and API versions
stay compatible. The server logs the SHA-256 fingerprint of the DER certificate. The launcher compares it with the value the player
received independently, then validates the API connection with the matched CA before saving it to the selected server profile.
See [launcher hosting](../launcher.md#ca-certificate-downloads).

Automated validation exercised the configured and unconfigured HTTPS endpoint, checked the returned bytes and content type, and
covered rejection of a mismatched fingerprint and a matching fingerprint for an unrelated CA in the launcher. The launcher
test verified a successful download, profile-local persistence, and connection after reopening.

Live game acceptance was not performed. On a deployed host, verify that a fresh launcher profile can connect using only the
API address and the fingerprint from the server log.

## Resident launcher authentication (November 14, 2026)

Launcher registration, password verification, session rotation, replay revocation, roles, ticket creation and single-use ticket
consumption use indexed resident records. Authentication mutations wait for their detached checkpoint before returning. Expired
sessions and their child tokens are removed in bounded resident batches. Existing launcher tables and token hashes are loaded when
the world starts. The existing launcher protocol and cryptographic verification are shared across saved worlds and resident sessions.

## Launcher credential deadlines

Refreshing a remembered session caps the access token at the session's original 30-day deadline. A game ticket expires at the
earlier of its 180-second lifetime and the parent session deadline. The launch response returns the expiry recorded by the
issuing transaction. Both credentials are rejected at the exact advertised deadline. The API v1 response fields are unchanged.

`LauncherAccountTests.RefreshedAccessExpiresAtTheRememberedSessionDeadline` checks the final second of a remembered session.
`LauncherApiTests.LaunchReplyReportsTheExactTicketDeadlineNearSessionExpiry` submits an original build 3662168 manifest prefix
and checks ticket consumption on either side of the deadline.
