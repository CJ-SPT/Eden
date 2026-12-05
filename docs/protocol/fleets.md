# Cooperative fleets

[Documentation index](../README.md) / [Protocol index](../protocol.md)

## Fleet persistence and reconnect

Schema **283** adds `WorldFleetState` to the resident world checkpoint. It saves the fleet and group ID sequence, members,
command roles, member opt-outs, wings and squads, free movement, roster limits, default squads, MOTD, Fleet Finder adverts,
pending applications and unexpired invitations. Checkpoint capture takes the fleet lock while the persistence owner excludes
economic writers. The detached image writes the captured state alongside wallet journals and character settings in the same
transaction. Fleet monitoring and writes use resident state. Startup restores the named hierarchy and recruitment data before
admitting sessions. Transient state includes live ship presence, travel orders, tags, broadcast queues and damage subscriptions.

The pinned client's `fleetSvc.ProcessShutdown` records a fleet ID and wall-clock timestamp. `AttemptReconnectLazy` waits ten
simulated seconds before calling the bound `Reconnect()` if the session has no fleet. The client's `evefleet.RECONNECT_TIMEOUT`
is two minutes. Eden attaches retained membership on selection and sends the session change and a single self-join refresh.
A bound `Reconnect()` for the current member acknowledges the restored session. Leaving the fleet, being kicked or disbanding
revokes the slot and its binding immediately. A replacement session takes ownership from the previous connection.

A disconnected pilot has two minutes to return to the same role and opt-outs. The disconnected pilot releases live travel,
loot and reward eligibility immediately. Each slot expires at its own deadline, including when every fleet member has
logged off. Boss succession prefers online members by command rank, then character ID. Adverts honor their boss-change
setting. The last expired slot removes the fleet and its remaining advert and invitations. Slots saved as connected
receive two minutes from startup. Existing disconnect and invitation deadlines use the saved wall clock.

The pinned client clears its fleet moniker on session reset. Its self-join handler calls `InitFleet`, which otherwise skips
the roster fetch when the moniker is missing. The Eden client package uses the native `GetFleet(session.fleetid)` in
`InitFleet` to restore the moniker and read the roster, wings, options and MOTD through `GetInitState`. The client
composition version was advanced to 10 so rebuilding an existing package includes the fix.

Pinned build **3662168**, original `code.ccp` SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, `fleetSvc.pyj` `AttemptReconnectLazy`, and
`evefleet/const.pyj` `RECONNECT_TIMEOUT` establish the wire and time window. Inert inspection of `fleetSvc.pyj` member
SHA-256 `2a6923c0ae6aa7872e03b15eee3c8010954440f088ee7ff6f5b9b97b9f1329c6` confirms the reset and initialization
paths at `Clear` (186), `InitFleet` (298) and `OnFleetJoin` (1358). EVE.js **261130.2** `fleetObjectHandlerService.js`
forwards argument-free `Reconnect` to `fleetRuntime.reconnectCharacter` (SHA-256
`ba51d3e7513477c93659e67b8584d855c7115c45b7571131395e070a02b61bd4` for `fleetRuntime.js`), which reapplies member session fields.
EVE.js removes membership immediately on disconnect. Eden reserves each slot through its reconnect window and checkpoints
that deadline. [Fleet interface](https://wiki.eveuniversity.org/Fleet_interface)

**Automated validation**

On `042e0a16`, the three-pilot logout reproduction restored an expired member as boss both before and after restarting.
On `3605fbc6` with the fleet fix, the exact filter for `FullyLoggedOffFleetExpiresWithoutResurrectingOnSelection`,
`DormantFleetExpiresEachSlotAtItsOwnDeadline`, and `VentureStoresAndBoardsTheSameHullAtSharedRorqualAfterRestart`
passed all four cases. The build took 7.44 seconds and the tests took 10.18 seconds. The restart case spends half the
reconnect window offline and still expires at the saved deadline. Both inert pinned fleet replays passed in 0.55 seconds.
The self-join replay confirmed that stock bytecode skipped initialization and the rebuilt package loaded all three pilots,
the wing and squad hierarchy, fleet options and MOTD.

The filter for `CooperativeFleetTests`, `FleetRulesTests`, character logoff, and fleet hangar and maintenance-bay access
passed all 95 cases in 27.76 seconds. Changed C# files passed CSharpier. Repository-wide formatting and line-width checks
reported existing issues in untouched files.

**Live acceptance**

Not performed; agent client testing is disabled.

## Saved fleet setups

Build **3662168** stores each pilot's fleet setups through `charMgr` in the `fleetSetups` character setting as a PyYAML
sequence. `fleetSvc.FetchFleetSetupsFromServer`, `StoreFleetSetup`, `SaveSetupOnServer` and `LoadSetup` establish the format
and workflow in `fleetSvc.pyj` (SHA-256 `f540170dea73f072c6445060bc4d667cc5a53b959e1a485d8991d88b378a2b22`). The setup names
its wings and squads, MOTD, free-move setting, maximum size and default squad. The default squad is a wing name, saved squad
ordinal and squad name. `GetWings` sends `wingID` and `squadID` at both levels for the client's Store Fleet Setup operation.

A boss or fleet commander can load a saved setup with bound `LoadFleetSetup(setupName)`. The client can also select a saved
setup in Create Fleet and pass its name to `Init(shipTypeID, setupName)`. Eden reads from the caller's own resident character
settings and validates the fixed YAML shape before making fleet changes. Matching named wings and existing squads are kept.
New groups use fresh IDs, existing named and occupied groups are preserved, and unnamed empty wings are cleared. If the
desired groups exceed the fleet's capacity, the client receives the names that could not be added. MOTD, recruitment size,
free movement and the mapped default squad update with the resulting hierarchy. Fleet Up can supply `adInfoData` on `Init`
to register its advert through the existing Fleet Finder workflow.

EVE.js **261130.2** `fleetSetupRuntime.js` (SHA-256
`8d261d5e082e2d2cc1722c0320b6e77877772d3cde9d0ee1c8802556e7d44462`) confirms both setup routes and the stored format.
[CCP fleet setup behavior](https://www.eveonline.com/news/view/fleetchanges_ui) ·
[UniWiki Fleet interface](https://wiki.eveuniversity.org/Fleet_interface)

## Squad deletion notification

Pinned build **3662168** `eve/client/script/parklife/fleetSvc.pyj` lines 1487–1494 has distinct hierarchy callbacks.
`OnFleetSquadAdded(wingID, squadID)` receives both IDs, and `OnFleetSquadDeleted(squadID)` receives the deleted ID.
The deletion callback refreshes `GetWings()` and dispatches `OnFleetSquadDeleted_Local(squadID)`. Eden previously sent
two IDs to both callbacks, so the client could not run the deletion handler. The server now sends one argument for
deletion, and the regression checks both notifications as received by a fleet peer and reads back the updated wing.
[Fleet interface](https://wiki.eveuniversity.org/Fleet_interface)

REA extraction evidence `ev_d59b01a3d91ed22e4b6d52dfac82f65b3d14ea1fbe108c8d8597484e0281a7ad` identifies the archived
member with SHA-256 `2a6923c0ae6aa7872e03b15eee3c8010954440f088ee7ff6f5b9b97b9f1329c6` in the original `code.ccp`.
Inert disassembly establishes the client arity. EVE.js **261130.2** `fleetRuntime.js` (SHA-256 prefix `ba51d3e75134`)
sends the same deletion and creation payloads.

## Fleet Finder invitations and application feedback

Pinned build **3662168** `fleetSvc.pyj` passes the Finder's `autoAccept` argument to the proxy at lines 2139–2151.
`OnFleetInvite` reads that flag at lines 1326–1353 to decide whether to show a confirmation. Eden now preserves the
flag on open Finder invitations, including across a checkpoint. Direct invitations and applications that require
approval keep their confirmation dialog. An open advert can issue the invitation under its boss's identity during
the boss's reconnect grace. EVE.js **261130.2** `fleetRuntime.js` (`ba51d3e75134`) corroborates both the flag and
offline boss behavior.

The same client code sends `RejectInvite()` when the pilot declines and `RejectInvite(True)` when already in a
fleet. `OnFleetJoinReject(memberID, reasonCode)` at line 1375 selects the message, using timeout and already-in-fleet
values 1 and 2 from `evefleet/const.pyj` lines 21–25. Eden now notifies the inviter on explicit rejection, and sends
the timeout code when a pending invitation reaches its existing deadline. A plain decline uses Python None, which
selects the client's generic refusal message. EVE.js corroborates the explicit-decline payload.

The applicant can receive `OnFleetJoinRejected(charID)` at line 1539 without a fleet session. Recruiters receive
`OnJoinRequestUpdate(joinRequests)` at line 1543 to replace the client cache that `GetJoinRequests` reuses at line 524.
Eden now sends both callbacks on rejection and refreshes the recruiting cache when inviting a pending applicant,
when the applicant joins a fleet, or when the advert is removed. EVE.js corroborates the character identifier and
the replacement dictionary.

`OnFleetDisbanded(charIDs)` at line 1417 runs the client's leave cleanup for each former member. Eden sends one
roster notification to each former member when the boss disbands the fleet. When destruction removes a published advert,
including on the last member's departure, Eden also sends `OnMemberlessFleetUnregistered()` to connected pilots.
The Finder service uses that callback at line 1515 to clear its memoized advert list. EVE.js `destroyFleet`
corroborates both notifications.

REA extracted the members from original archive SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
Evidence `ev_8c016587219c4e7c44a27143fd53726a313680c38359714d27828e1af3eea3f3` covers `fleetSvc.pyj`
(`2a6923c0ae6a`), and `ev_df27857b7c4ccc27950fbff230db95e8ab1616b00b37ee797c1f9b428e18af5a` covers
`evefleet/const.pyj` (`0117bd4545b2`). The observations come from inert disassembly. [Fleet interface](https://wiki.eveuniversity.org/Fleet_interface)

**Automated validation**

The exact-method filter covered Finder application handling, invite refusal and expiry, an offline boss, and two
mail cases. All 9 cases passed. The feature build took 18.11 seconds and testing took 10.42 seconds.
The exact-method filter for `NativeFleetDisbandSendsTheRosterOnceToEveryFormerMember` and
`DestroyedAdvertisedFleetInvalidatesAnUnrelatedFinderCache` passed all 3 cases.
The feature build took 27.56 seconds and testing took 9.29 seconds.
The immediate-dependency filter for `CooperativeFleetTests`, `FleetRulesTests`, the mail service and persistence
classes, `ResidentSocialTests` and `StaffChatMailTests` passed all 193 tests in 1 minute 10 seconds before the
disband and advert invalidation changes. `CooperativeFleetTests` and `FleetRulesTests` then passed all 84 cases
in 33 seconds on the final fleet build.

## Fleet departure and bridge notifications

After a character returns to a fleet, the pinned fleet window can receive a menu request before its roster is ready.
`FleetWindow.GetFleetMenuTop` adds Leave Fleet and then calls the opt-out getters, which read the pilot's member row.
If the row is missing, the menu fails to open. Client composition 11 keeps the native Leave Fleet action available while
that row is loading and uses the full native menu once it arrives.

The client uses bound `LeaveFleet()` when it holds a fleet moniker and calls `fleetMgr.ForceLeaveFleet()` when it
only has a fleet session ID. The fallback now checks and removes the caller's current membership under the fleet owner
and acknowledges a repeated request after the slot is gone. Bound calls still require a valid membership. If the creator
leaves within the reconnect window, the remaining roster retains the fleet and the usual boss succession applies.

Inert inspection of build **3662168** confirms the menu and fallback at `FleetWindow.GetFleetMenuTop` (201),
`FleetSvc.LeaveFleet` (431) and `FleetSvc.TakesFleetWarp` (495). The `fleetwindow.pyj` member SHA-256 is
`696b561b7d94352a7a7389ee511c97273382dd34082350dc9033f69f89750633`. EVE.js **261130.2** also accepts the fallback
when membership has already ended in `fleetMgrService.js` and `fleetRuntime.forceLeaveFleet`.
[Fleet interface](https://wiki.eveuniversity.org/Fleet_interface)

On `42f81384`, both cases of `CreatorCanLeaveRetainedFleetAfterEveryoneLogsOff` could leave on the first request but
failed the repeated fallback request. With the fix, both cases passed in 8.87 seconds after the 16.51-second feature
build. They cover logout, bound and fallback leave, revoked access, boss succession and forming a new fleet. The fleet,
character logoff and shared ship access filter passed all 97 cases in 27.23 seconds. All three pinned fleet replays
passed in 0.55 seconds. The menu replay reproduces the stock exception and exercises both leave calls through the
patched menu.

When an observer's departure is followed by enough pending events to overflow its queue, the fleet owner
replaces the queued leave with a resync for a pilot who is no longer in a fleet. The adapter now accepts that
resync when the client's prior session still shows membership and sends `OnFleetLeave(pilotID)`. A pilot who
was already outside a fleet receives no leave from an unrelated resync.

Character logoff now clears the previous pilot's observed jump portals along with the other fleet snapshots.
This prevents a later selection in the same connection from receiving a stale bridge removal.

Inert inspection of build **3662168** `fleetSvc.pyj` lines 250 and 1385 confirms
`OnBridgeModeChange(shipID, solarsystemID, itemID, active)` and `OnFleetLeave(charID)`. EVE.js `fleetRuntime.js`
uses these event names and arguments. The original archive SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
The regressions exercise the bounded fleet queue and same-connection character reselection with a live portal.
[EVE University Fleet interface](https://wiki.eveuniversity.org/Fleet_interface) ·
[EVE University Jump drives](https://wiki.eveuniversity.org/Jump_drives#Bridging)

## Individual fleet invitation CSPA

An individual fleet invitation respects the recipient's Mail & Communications settings. A charge prompts the
sender to approve the current ISK amount. Existing contacts of the recipient and pilots in their corporation
qualify for the usual exceptions. A communications block prevents delivery. Changed fees or insufficient funds
leave the sender's wallet and the invitation unchanged. A retry for the same pending invitation does not send
another prompt or charge again. Each approved debit is recorded in the sender's wallet journal and checkpointed.

Inert inspection of build **3662168**, archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, confirms that
`fleetSvc.Invite` calls `CSPAChargedAction('CSPAFleetCheck', fleet, 'Invite', charID, wingID, squadID, role)`.
The helper reads `totalCost` and `totalCostISK` from `ContactCostNotApproved` and retries with `approvedCost`.
EVE.js **261108.1** confirms the bound invitation arguments in
`server/src/services/fleets/fleetObjectHandlerService.js` (SHA-256
`87115f9522803bd4d6803329a8e17b6f92fa5df9f5ea044a901bbdf92a13cbc1`). Eden follows the pinned client
for the approval exchange. [EVE University incursion checklist](https://wiki.eveuniversity.org/Incursions_checklist)

**Automated validation.** On `622fbe7f` plus the invitation change, the exact
`CooperativeFleetTests.NativeSingleInviteRequotesAndChargesOnceAcrossCheckpoint` and
`CooperativeFleetTests.NativeSingleInviteHonorsKnownSenderPolicyAndBlocksWithoutDebiting` cases passed
in 5.20 seconds of combined case time (7.96 seconds for the runner). They cover price changes, insufficient
funds, known-sender exceptions, blocks, duplicate approval, invitation acceptance and a checkpointed debit.
The affected selection for `CooperativeFleetTests`, `FleetRulesTests`, `ContactNotificationCostTests`,
`CalendarContactPolicyTests` and `MailContactPolicyTests` passed all 64 cases in 22.01 seconds of runner time.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Invite a pilot with a configured communications fee, approve the prompt,
and confirm delivery and one CSPA wallet entry.

## Fleet group invitations

The fleet boss and eligible command roles can invite a selection of pilots from the fleet menu. Group invitations
use the same hierarchy, placement, two-minute expiry and recipient prompt as individual invitations. Duplicate
selections and invitations already pending for the same placement do not send a second prompt. An unavailable or
blocked recipient produces no prompt. A partial rejection reports the affected pilot IDs to the client, while
eligible recipients can accept their invitations in the chosen squad.

The group route uses the resident communications fee settings and sender wallet. It quotes the current fee per
eligible recipient and commits the approved wallet entries before sending invitations. A changed price requires
approval again. The CSPA journal persists through standard checkpoints. Current invitation delivery and persistence
are described under [offline fleet invitations](#offline-fleet-invitations).

Inert inspection of build **3662168**, archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, confirms that
`fleetSvc.MassInvite` calls the bound object with `MassInvite(characterIDs, wingID, squadID, role)`.
The client reads `notInvited` from the native fleet batch errors. `eveMisc.CSPAChargedActionForMany` reads
`costNotApprovedFor` from `ContactCostNotApprovedForMany` and retries with the sum in `approvedCost`.
EVE.js **261108.1** exposes the same call and returns the invited IDs from
`server/src/services/fleets/fleetRuntime.js` (SHA-256
`494727d0f0793202bd9195c417fffc63cce499ea157890fc12981919be521b8f`).
[CCP 23.02 fleet menu changes](https://www.eveonline.com/news/view/patch-notes-version-23-02) ·
[EVE University fleet formation](https://wiki.eveuniversity.org/How_to_Properly_Form_a_Fleet)

**Automated validation.** The exact `CooperativeFleetTests.NativeMassInviteDeliversEligiblePilotsAndReportsPartialFailure`
and `CooperativeFleetTests.NativeMassInviteRequotesAndCommitsTheWalletOnceAcrossReopen` methods passed in 0.94 seconds
of combined case time. They cover command authority, duplicate selection, partial rejection, invitation delivery and
squad placement, updated fee quotes, repeat approval, and the checkpointed CSPA debit.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Select multiple pilots from chat, invite them to a fleet and confirm that
recipients can accept into the requested squad. Repeat with paid contact settings and confirm the grouped fee dialog.

## Offline fleet invitations

Individual and group invitations can target a known pilot whose character is offline. Eden retains the same
recipient, command placement and two-minute deadline through a checkpoint. The recipient gets the usual fleet
invitation prompt on character selection, once per selected session while the invitation is pending. A repeated
send for the same pending invitation keeps its original deadline and communications charge. Leaving the fleet or
disbanding clears invitations issued by the departing member. Acceptance rechecks the issuer's authority, fleet
space and the chosen position.

Inert disassembly of build **3662168**, archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, traces
`FleetSvc.Invite` at line 413 and `FleetSvc.MassInvite` at line 618 in
`eve/client/script/parklife/fleetSvc.pyj`. Both send the existing CSPA-protected bound call without checking
online presence. `menucheckers/characterCheckers.pyj` lines 185 and 196 likewise offer the character-menu
actions without an online check. `FleetSvc.OnFleetInvite` at line 1326 displays the question and binds the invited fleet to
accept or reject. The pinned `client/dialogs` records identify `AskJoinFleet` as dialog 82 and
`FleetCandidateOffline` as dialog 1801. EVE.js **261108.1** rejects offline individual recipients in
`server/src/services/fleets/fleetObjectHandlerService.js` (SHA-256
`87115f9522803bd4d6803329a8e17b6f92fa5df9f5ea044a901bbdf92a13cbc1`). Delivering the native prompt on a
later selection is Eden's offline invitation behavior.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Invite an offline contact and select that pilot within two minutes to confirm
that the ordinary fleet prompt appears and joins the requested fleet.

## Fleet group moves

Fleet bosses and commanders can drag a selection of fleet members into a squad. Eden checks each pilot
against the original command hierarchy before applying the permitted moves together. Moving the issuing
commander as part of the selection does not affect the other checks. Pilots outside the command scope
stay in their current positions, and the requester receives the native move failure for those pilots.
The client receives the pilots who actually changed position. A group move assigns ordinary member
positions. Use the existing single-member move for command appointments.

Inert inspection of build **3662168**, archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, confirms that
`fleetSvc.MassMove` sends `MassMoveMembers(characterIDs, wingID, squadID, role)` on the bound fleet.
It passes the returned list of changed IDs to `OnManyFleetMembersChanging`, while the native roster
still consumes the individual `OnFleetMemberChanged` events. Eden queues one roster batch per observer
and emits the existing per-member wire events. The EVE.js **261108.1** comparison in
`server/src/services/fleets/fleetRuntime.js` (SHA-256
`494727d0f0793202bd9195c417fffc63cce499ea157890fc12981919be521b8f`) returns the same list
and applies per-pilot command checks.
[CCP Rubicon fleet changes](https://www.eveonline.com/news/view/fleetchanges_ui) ·
[EVE University fleet roles](https://wiki.eveuniversity.org/Roles_in_Incursions)

**Automated validation.** `MassMoveUsesOriginalCommandAuthorityAndPublishesOneBatch` and
`NativeMassMoveReturnsChangedMembersAndUpdatesTheirRoster` passed in 4.78 seconds of combined case time.
They cover scoped partial success, a commander's own move, native roster updates and no-op retries.

The November 25, 2026 milestone also covers corporation mail restrictions, cargo scans through containers
and fitted ship repackaging. All five exact cases passed in 10.31 seconds. The solution built with zero
warnings and errors. The broader filter passed all 234 cases in 94.49 seconds. Container and insurance
checks passed another 48 cases in 17.71 seconds. Catalog and formatting policy suites passed all 17 cases.
Style, CSharpier and line-width checks passed with the local `.artifacts` archive excluded from the formatter.

```text
FullyQualifiedName~FleetRulesTests|FullyQualifiedName~CooperativeFleetTests|FullyQualifiedName~InformationTests|FullyQualifiedName~ProductionInventoryTests|FullyQualifiedName~InactiveShipInventoryTests|FullyQualifiedName~ShipRigTests|FullyQualifiedName~CorporationMailRestrictionTests|FullyQualifiedName~CorporationScreenTests|FullyQualifiedName~CorporationRoleTests|FullyQualifiedName~CorporationCommunicationTests|FullyQualifiedName~MailServiceTests|FullyQualifiedName~MailComposerDefaultsTests|FullyQualifiedName~Persistence.MailTests|FullyQualifiedName~InsuranceTests|FullyQualifiedName~CargoContainerTests|FullyQualifiedName~DetachedCheckpointTests
FullyQualifiedName~CargoContainerAssemblyTests|FullyQualifiedName~InsuranceServiceTests|FullyQualifiedName~InsuranceLossTests
```

**Live acceptance.** Not performed; agent client testing is disabled.

## Fleet composition and map locations

The fleet boss and commanders can inspect current hulls, docked locations and trained leadership skills for
pilots in their command scope. The fleet boss sees the full fleet. The map's **My Fleet** filter uses the same
bound reply and receives pilot IDs and systems for the full roster. Outside the viewer's command scope,
other pilots' detail fields are empty. Current membership is required for either view.

Fleet presence supplies the system, hull and docked location. Leadership, Wing Command and Fleet Command levels
come from the resident skill rows. The pinned catalog identifies their type IDs as **3348**, **11574** and **24764**,
with training ranks **1**, **8** and **12**. The reply uses the current server state on each call.

Inert inspection of build **3662168**, archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, confirms the bound
`fleetSvc.GetFleetComposition()` call, the no-argument native request and client cache, and the fields used
by `fleetCompositionWnd.pyj` and `mapFilterFleet.pyj`. The composition window displays the skill and ID arrays
in reverse order, starting with Fleet Command. EVE.js **261108.1** uses a list of KeyVals in
`server/src/services/fleets/fleetPayloads.js` (SHA-256
`bad4210618f0053dfb1a075f3bdaaaa94452f32b5c120e455e83c2d49487fea9`).
[Fleet composition window](https://wiki.eveuniversity.org/Fleet_User_Interface#Fleet_composition)

**Automated validation.** `NativeFleetCompositionProvidesCommandDetailsAndMapLocationsToCurrentMembers`
passed. It checks role-based details, map fields, trained levels, undocking and loss of access after departure.
The warmed native read recorded zero SQL commands, connections or fitting calculations.

The November 25, 2026 milestone also covers medal award notifications, bulk personal contract cancellation
and ship scanning of Upwell structures. All four exact cases passed in 10.07 seconds. The solution built with
zero warnings and errors. All 258 focused cases passed in 121.18 seconds, and the catalog and formatting
policy suites passed all 17 cases. Style, CSharpier and line-width checks passed with the local
`.artifacts` archive excluded from the formatter.

```text
FullyQualifiedName~CooperativeFleetTests|FullyQualifiedName~FleetRulesTests|FullyQualifiedName~InformationTests|FullyQualifiedName~StructureTargetingTests|FullyQualifiedName~StructureEquipmentTests|FullyQualifiedName~StructureAttackTests|FullyQualifiedName~ShipContentCoverageTests|FullyQualifiedName~CorporationMedalTests|FullyQualifiedName~InboxServiceTests|FullyQualifiedName~Persistence.InboxTests|FullyQualifiedName~ContractServiceTests|FullyQualifiedName~ContractAssetServiceTests|FullyQualifiedName~Persistence.ContractTests|FullyQualifiedName~AuctionContractTests|FullyQualifiedName~CourierContractTests|FullyQualifiedName~DetachedCheckpointTests
```

**Live acceptance.** Not performed; agent client testing is disabled.

## Fleet recruitment limits and default squads

The fleet boss can set a maximum size from **1 to 256** and select or clear an existing default squad.
The size limit applies to new direct invitations, Fleet Finder applications and acceptance of pending
invitations. Lowering it keeps the current roster. A Fleet Finder advert can set a tighter join limit.

Open Fleet Finder invitations use the configured squad and its wing. Explicit invitations retain their chosen
placement. Deleting the empty default squad clears the choice and publishes the updated options. Fleet init,
option reads and option-change notifications carry the current default squad, including during free-move and
advert changes. Both settings belong to the running fleet.

Inert inspection of build **3662168**, archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, confirms
`fleetSvc.SetFleetMaxSize` reads `GetFleetMaxSize()` before sending `SetFleetMaxSize(qty)`. The native
squad menu passes the squad ID or None to `SetAutoJoinSquadID` and consumes `autoJoinSquadID` from both
options values in `OnFleetOptionsChanged`. EVE.js **261108.1** uses the fleet cap at invitation acceptance
and the default squad for open applications in `server/src/services/fleets/fleetRuntime.js` (SHA-256
`494727d0f0793202bd9195c417fffc63cce499ea157890fc12981919be521b8f`).
[Fleet window controls](https://wiki.eveuniversity.org/Fleet_User_Interface#Fleet_Window) ·
[CCP 22.02 fleet changes](https://www.eveonline.com/news/view/patch-notes-version-22-02)

**Automated validation.** `NativeFleetSizeLimitsNewApplicationsAndRechecksPendingInvitations` and
`NativeDefaultSquadFollowsOpenFinderApplicationsAndClearsWhenDeleted` passed in 1.04 seconds of combined
case time. They exercise the native size controls, pending invitations, option notifications and squad placement.

The November 25, 2026 milestone also covers personal buy order minimum volume, corporation medals and ship-scanner
falloff. All 10 exact cases passed in 9.74 seconds. The solution built with zero warnings and errors. All 282
focused cases passed in 85.43 seconds, and the catalog and formatting policy suites passed all 17 cases.
Style, CSharpier and line-width checks passed. The formatter excluded the local `.artifacts` archive.

```text
FullyQualifiedName~CooperativeFleetTests|FullyQualifiedName~FleetRulesTests|FullyQualifiedName~InformationRuleTests|FullyQualifiedName~InformationTests|FullyQualifiedName~PersonalMarketTests|FullyQualifiedName~PersonalMarketRulesTests|FullyQualifiedName~StandardMarketTests|FullyQualifiedName~MarketReadCompatibilityTests|FullyQualifiedName~CharacterSheetServiceTests|FullyQualifiedName~CorporationMedalTests|FullyQualifiedName~CorporationWalletTests|FullyQualifiedName~PlayerCorporationTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~DetachedCheckpointTests
```

**Live acceptance.** Not performed; agent client testing is disabled.

## Native fleet regroup

Fleet, wing and squad commanders can use **Regroup** to have eligible subordinates on grid approach their
ship at full speed. The command follows the existing fleet hierarchy and observer grid. Recipients can use
**Accept Fleet Regroups** independently of fleet warp and conduit jumps. The preference belongs to the active
fleet membership and defaults to accepting regroups.

The transient fleet owner queues movement for each eligible pilot and rechecks both memberships, ships,
command scope, opt-out, range and transit state before delivery. Orders expire after the existing ten-second
movement window. Newer personal flight commands invalidate pending orders. Delivery uses Eden's existing
zero-range approach and normal flight restrictions, including whether the commander is a visible follow target.

Inert disassembly of build **3662168**, archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, confirms
`fleetSvc.Regroup` sends `beyonce.CmdFleetRegroup()` and `SetAcceptRegroupValue` sends the bound
`SetAcceptsRegroupValue(value)` call. `evefleet.members.GetNewMemberOptOutsKeyval` defaults
`acceptsFleetRegroups` to True. EVE.js **261108.1** exposes the same preference in
`server/src/services/fleets/fleetObjectHandlerService.js` (SHA-256
`87115f9522803bd4d6803329a8e17b6f92fa5df9f5ea044a901bbdf92a13cbc1`).
[Fleet interface](https://wiki.eveuniversity.org/Fleet_User_Interface#Fleet_Window) ·
[CCP 22.02 fleet changes](https://www.eveonline.com/news/view/patch-notes-version-22-02)

**Automated validation.** Both exact cases passed. `NativeFleetRegroupUsesFlightFollowAndHonorsMemberOptOut`
verified native dispatch, the preference update, and the Destiny follow and full-speed commands in a resident world.
`RegroupOrdersRespectSquadRangeAndCurrentMovementAuthority` verified squad scope, grid range, expiry,
manual override and loss of command authority after the issuing pilot changes ships.

The November 25, 2026 milestone also includes corporation kill reports, mailing-list organization access
and cargo-scan immunity. All six exact cases passed in 11.43 seconds. The solution built with zero warnings
and errors. All 196 focused tests passed in 87.10 seconds, and the catalog and formatting policy suites
passed all 17 cases. CSharpier and the line-width check passed with the ignored `.artifacts` directory
excluded from the formatter's scan.

```text
FullyQualifiedName~FleetRulesTests|FullyQualifiedName~CooperativeFleetTests|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~InformationTests|FullyQualifiedName~MailingList|FullyQualifiedName~UniversalSearch|FullyQualifiedName~CharacterInteractionHistoryTests|FullyQualifiedName~CorporationCombatReportTests|FullyQualifiedName~CorporationWarReport|FullyQualifiedName~AllianceIntegrationTests|FullyQualifiedName=Eden.Protocol.Tests.Administration.AdministrationTests.KillboardFiltersCommittedKillsAndLossesAndPagesAcrossRestart
```

**Live acceptance.** Not performed; agent client testing is disabled.

## Fleet finder advert creation, November 15, 2026

The maintainer's Create Advert screenshot showed **Use a bound fleet reference.** after Submit.
`fleetProxy.AddFleetFinderAdvert` reached the ordinary fleet handler's bound-reference guard, while
`GetAvailableFleetAds` and `GetMyFleetFinderAdvert` always returned empty results. The unbound proxy
now has its own typed dispatch for creating, editing, reading, listing and removing adverts, maintaining
standings entity sets, updating the boss, and applying through the finder. Registration changes publish
native `OnFleetOptionsChanged` notifications; init and options replies retain the actual registration state.
Free-move changes preserve that state.

Advertisements live under the existing serialized, transient fleet owner. Names, descriptions, visibility,
approval, hidden details, boss-update settings and join limits round-trip through named models. Own-advert
replies contain native entity sets; finder entries omit those sets with None. Text uses Python Unicode.
Membership counts, leader identity and location come from current fleet state, ignoring the client's claimed
member count. Corporation and public visibility enforce security thresholds and the boss's standing-derived
allow/disallow sets. Alliance and militia scopes reject explicitly because this fleet owner does not model
those memberships. This change does not add alliance or militia fleet recruitment.

Open applications issue the existing expiring fleet invitation. Approval applications enter a bounded,
deduplicated queue and notify the boss and fleet commander; existing invitations approve them, and the native
reject call removes them. Advert invitations recheck visibility, security and capacity on acceptance, and
reject after advert removal. Departures, accepted invitations, disbanding and boss changes update or clear
advertisements and requests. Auto-update disabled removes the advert when the boss changes. Like fleets,
adverts are intentionally transient and disappear on server restart; no database storage or SQL fallback was added.

Build **3662168** was inspected statically from the original script archive, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
`fleetSvc.RegisterFleet` calls `AddFleetFinderAdvert`, which sends `adInfoObject.GetData()` to
`sm.ProxySvc('fleetProxy').AddFleetFinderAdvert` and constructs `FleetAdvertObject(**reply)`.
`GetFleetAdsForChar` expects a fleet-ID dictionary; `GetMyFleetFinderAdvert` and removal use single-advert
replies or None. `fleetAdvertObject.GetDefaultAdvancedOptions` defines the four entity sets and the approval,
hidden-info, boss-update and join-limit fields. `fleetSvc.OnFleetJoinRequest` consumes an info KeyVal with
`charID` and `corpID`. The existing Blue codec, set constructor and notification transport are unchanged.
No client code was launched. The screenshot is maintainer evidence of the original failure, not acceptance
of this correction.

The local evejs **261108.1** comparison has no Git revision. Its
`server/src/services/fleets/fleetProxyService.js` maps advert methods to a separate proxy service (SHA-256
`b89c3e852b8abf03ded9434cf3f2ab0dcd5a8431c862a229ad3e18c712384a62`). Eden's implementation was authored
against the pinned client and existing typed fleet owner.
[EVE University Fleet interface](https://wiki.eveuniversity.org/Fleet_interface#Fleet_advert) describes advert
creation, approval authority, hidden details, boss changes and advert join limits.

**Automated validation.** Tool restore, solution restore/build (zero warnings/errors), **130 focused .NET tests**,
both Python policy suites (8 catalog and 9 formatting cases), and formatting/140-column verification passed.
The final sequence took **292.64 seconds**; the .NET runner reported **3 minutes 55 seconds**.
The final filter combines `FullyQualifiedName~FleetRulesTests`, `FullyQualifiedName~CooperativeFleetTests`,
`FullyQualifiedName~ChatWorldTests`, `FullyQualifiedName~CommandBurstTests`, `FullyQualifiedName~ResidentFitFleetTests`,
`FullyQualifiedName~PilotFleetTests`, `FullyQualifiedName~Eden.Protocol.Tests.Hosting`, and
`FullyQualifiedName~SecurityStatusServiceTests` with `|`. New protocol regressions use resident-backed worlds.
Coverage includes native proxy dispatch and Unicode/set round trips, edit/removal, registration notifications,
standings entity replacements/deltas, current authoritative counts, permission and unchanged-state rejection,
corporation/public filtering, security thresholds, immutable snapshots, approval queues, bounded requests,
boss changes, disbanding and acceptance-time invitation checks. Native rendering and interaction remain unverified.
Development started with
`tools/Test-Feature.ps1 -Filter FullyQualifiedName~NativeFleetProxyCreatesEditsListsAndRemovesAdvertWithoutBoundReference`.
The first run reached removal and exposed an incorrect test expectation for the decoded empty dictionary;
that assertion was corrected. A subsequent build identified the new security dependency in three existing
chat fixtures and an xUnit analyzer violation; both were corrected. The exact regression then passed,
and the affected fleet and chat classes passed 68 cases before the final Unicode/resident and entity-update
coverage additions. No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Create and edit a corporation advert, inspect it from another pilot's finder,
and apply once with approval enabled. Native rendering and interaction remain unverified.

## Fleet Finder standing refresh

In build **3662168**, changing a contact causes `fleetSvc.OnContactChange` to refresh the boss's registered
advert. The decompiled `eve/client/script/parklife/fleetSvc.py` defines this callback at lines 1372–1374
and builds the replacement dictionary at lines 1757–1789. The request at lines 2410–2414 carries
`publicAllowedEntities`, `publicDisallowedEntities`, `membergroupsAllowedEntities` and
`membergroupsDisallowedEntities`. At lines 948–956, the boss-change call builds a KeyVal with underscore field names.
The timed refresh sends deltas under a third set of names defined by
`evefleet/client/fleetFinder_allowedEntities.py`, lines 9–18.

Eden previously used the boss-change field names for both replacement calls, clearing entity sets when the
client refreshed after a contact change. The standing refresh now reads the native dictionary keys and
continues to accept the older underscore fields. Finder visibility uses the replacement sets as soon as
the update commits. The native dictionary regression verifies all four returned sets and confirms that an
observer loses and regains visibility after two replacements.

The decompiled source came from the build's original script archive, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. Local EVE.js **261108.1**
`server/src/services/fleets/fleetRuntime.js` also uses underscore names for both replacements
(SHA-256 `494727d0f0793202bd9195c417fffc63cce499ea157890fc12981919be521b8f`).
[EVE University reference for minimum-standing recruitment](https://wiki.eveuniversity.org/Fleet_interface#Fleet_advert)

## Fleet target tags, November 14, 2026

The next evejs comparison found that Eden always published an empty `targetTags` map and did not handle
`beyonce.CmdFleetTagTarget`. Fleet, wing and squad commanders can now assign the native numeric and letter
markers to nearby targets, reassign a marker to another target, replace a target's marker, and clear it with
None or an empty string. Tags do not require a target lock and remain available to cloaked commanders. Ordinary members, including a boss without a
command role, cannot tag; self-targets, unknown targets, invalid tags, foreign systems, out-of-range targets,
and commands while docked or in transit reject without changing the current assignments.

The pinned menu supplies `0`–`9` and `ABCDEFGHIJXYZ`. A marker names one target across the fleet, so there are
at most 23 assignments. Immutable typed snapshots are shared through the existing serialized fleet owner.
Each observer receives a native `OnFleetStateChange(util.KeyVal(targetTags={itemID: tag}))` only when its
visible map changes. Late joiners and rejoining members receive the current map; other fleets and nonmembers
receive none. Losing target visibility, docking or leaving clears the observer's map. Tags remain transient
fleet state, with no database schema change: assignments can reappear when a target becomes visible again,
and disbanding or restarting the server discards them. This does not add persistent target annotations.

Build **3662168** was inspected inertly from the original archive, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
`menusvc.TagItem` calls `GetRemotePark().CmdFleetTagTarget(itemID, tag)`;
`celestialCheckers.OfferFleetTagItem` requires fleet command authority;
`fleetSvc.OnFleetStateChange` replaces its state and `GetTargetTag` indexes `targetTags` by item ID.
The existing Blue dictionary, byte-string and notification adapters are unchanged. No client code was launched.

The pinned `eve/client/script/remote/michelle.pyj` loads `beyonce.GetFleetState` in `Michelle.GetFleetState` at offset
65. It calls with zero arguments when a fleet member's ballpark cache is empty and stores the reply directly in
`fleetState`. `FleetSvc.GetTargetTag` reads the reply's `targetTags` dictionary. Eden now uses the same typed KeyVal
and observer filter for this read and for `OnFleetStateChange`. The read can fill a new cache as soon as the target is
visible and in command range. Nonmembers and observers without eligible contacts receive an empty dictionary.
EVE.js 261108.1 `services/fleets/fleetPayloads.js` (SHA-256 prefix `bad4210618f0`) also uses a KeyVal containing the
target tag dictionary for state changes. [EVE University overview tags](https://wiki.eveuniversity.org/Overview#Tagging)

The local evejs **261108.1** snapshot has no Git revision. Independently authored Eden code uses its own
fleet owner and observer model; comparison evidence comes from:

- `server/src/services/ship/beyonceService.js`, `Handle_CmdFleetTagTarget`, SHA-256
  `5c13b78749bd02c31d7844d631fc88b818b299deff4ac49058a860eeb3f9027d`.
- `server/src/services/fleets/fleetRuntime.js`, `setFleetTargetTag`, SHA-256
  `494727d0f0793202bd9195c417fffc63cce499ea157890fc12981919be521b8f`.
- `server/src/services/fleets/fleetPayloads.js`, `buildFleetStateChangePayload`, SHA-256
  `bad4210618f0053dfb1a075f3bdaaaa94452f32b5c120e455e83c2d49487fea9`.

Unlike evejs's permissive text normalization and boss allowance, Eden validates the pinned tag alphabet and
command ranks. [EVE University overview tagging](https://wiki.eveuniversity.org/Overview#Tagging) describes the
commander permissions and native overview column; [incursion roles](https://wiki.eveuniversity.org/Roles_in_Incursions#Tagger)
describes using markers to coordinate target priority.

**Automated validation.** Tool restore, solution restore/build (zero warnings/errors), 95 focused .NET tests,
both Python policy suites (8 catalog and 9 formatting cases), and formatting/140-column verification passed.
The final sequence took **123.94 seconds**, with **87.36 seconds** for the .NET test command.
Development began through `tools/Test-Feature.ps1` with
`FullyQualifiedName~NativeFleetTagsReachLateJoinersAndClearWhenTargetsDisappearOrMembershipEnds`.
The first tests exposed test-side byte-string decoding and a resident-only SQL assertion applied to the
file-backed fixture; both assertions were corrected. The affected fleet classes then passed 36 cases. A subsequent 94-case validation passed before the
cloaked-commander correction; the three focused correction cases passed in an isolated build directory.
The shared feature-test directory was locked by another test process, so that attempted build did not run tests.
Coverage includes immutable snapshots, bounded state, current rank and boss separation, invalid requests,
exact range boundaries, late joins, reassignment, clearing, departure and warmed observer SQL/connection/fit counts.
The final filter combines `FullyQualifiedName~FleetRulesTests`, `FullyQualifiedName~CooperativeFleetTests`,
`FullyQualifiedName~CommandBurstTests`, `FullyQualifiedName~ResidentFitFleetTests`,
`FullyQualifiedName~PilotFleetTests`, `FullyQualifiedName~Eden.Protocol.Tests.Hosting`, and
`FullyQualifiedName~CloakedCommanderCanTagVisibleContactsWithoutWeaponTargetEligibility` with `|`.
No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Enable the overview Tag column in two fleet clients; assign and reassign a
marker, then join late and dock to inspect the displayed updates. Native presentation remains unverified.

## Fleet roster refresh after joining, November 14, 2026

The maintainer saw **Fleet (3)** and a repeated squad header with no member rows after accepting an invite.
The fleet boss's client showed both squad members. The logs confirmed receipt of the invitations.

Build 3662168's `MyFleetPanel.DoHandleFleetChanged` rebuilds the scroll from a copy of the fleet roster.
An incoming fleetmate update can also call `ReloadScrollEntry` through the incremental wing refresh.
The native `Scroll.PrepareSubContent` inserts child rows before it publishes the parent's `subNodes`.
An incremental refresh in that interval can insert the same squad again. The packaged client now defers
the incremental scroll mutation during a full roster rebuild and uses the existing pending refresh to read
the latest membership. Idle incremental refreshes still use the native method.

The headless replay used the original build archive (SHA-256
`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`) and the same client fleet methods found in
the prepared archive. It reproduced duplicate children by delivering a fleetmate notification during scroll insertion.
The correction leaves one squad and includes all three pilots after the deferred refresh. The original UI exception
or scheduling sequence was not captured from the maintainer's client. The server membership and roster wire paths
use the existing models. [EVE University Fleet interface](https://wiki.eveuniversity.org/Fleet_interface) ·
[Carbon Blue Marshal.cpp](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp).
The older local EVE.js `fleetRuntime.js` (SHA-256
`494727D0F0793202BD9195C417FFFC63CCE499EA157890FC12981919BE521B8F`) likewise publishes another member's join to fleet peers.

Build a new client set from the current selection through [Eden Mods](../modding.md#host-commands). On Docker, build the
updated image, stop Eden, and run `docker compose run --rm -T eden --mod-build /config` using the deployment's normal
Compose options and pinned source archive. Start Eden to activate the new set. Relaunch through Eden Launcher to install it.

**Automated validation.** On top of `ccbb57f0`, the solution built with zero warnings or errors in 3.92 seconds after
tool and solution restore. The focused .NET run passed 167 tests and skipped one optional browser case in 24.82 seconds.
The first run on the updated base exposed the launcher's hard-coded AutoMining version assertion after its upgrade to
1.3.0. The test now compares the advertised version with the exported package manifest. The filter used
`FullyQualifiedName~` with each value below, joined by `|`.

```text
CooperativeFleetTests
FleetRulesTests
Eden.Protocol.Tests.Administration
Eden.Protocol.Tests.Launcher
```

Catalog and formatting policy suites passed eight and nine cases. The exact native fleet replay passed with the pinned
Windows DLL and standalone CPython 2.7.18 in under one second each. The Windows replay fixture uses explicit Python
attribute assignment so its scroll stubs behave the same in both interpreters. The skill adapter's 11 native assertions
and the five mod-loader cases passed. Formatting and diff checks passed. The final validation sequence took 85.95 seconds.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Accept an invitation with a second pilot, then invite a third pilot and check the squad
roster on both existing clients.

## Default fleet invitations, November 14, 2026

The default **Invite to Fleet** menu item, the multi-select character menu, and dropping a pilot into **My Fleet** send
`Invite(characterID, None, None, None)`. Eden rejected the last argument because it required a numeric role.
The adapter now treats `None` as squad member and resolves the default wing and squad through the existing fleet rules.
Explicit roles still go through the existing position and authority checks.

Inert inspection of build 3662168's original archive (SHA-256
`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`) confirmed
`evefleet.client.menu.MemberMenu.Get`, `MenuSvc.InviteToFleet`, `fleetUtil.OnDropInMyFleet`, and
the `fleetSvc.Invite` and `OnFleetInvite` methods. The recipient supplies the inviter's character link and accepts
on a fleet moniker, which can carry `AcceptInvite` in its first bind. The older EVE.js reference's `fleetRuntime.js`
(SHA-256 `494727D0F0793202BD9195C417FFFC63CCE499EA157890FC12981919BE521B8F`) also defaults an unspecified role to member.
The invite uses the existing None and tuple codecs. [Carbon Blue Marshal.cpp](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp).
[EVE University fleet formation](https://wiki.eveuniversity.org/How_to_properly_form_a_fleet) describes the invite menu and fleet positions.

**Automated validation.** The exact `NativeCreateInviteAcceptAndLeaveKeepReferencesRosterAndSessionFieldsConsistent` regression
reproduced the default invite rejection before the fix. It exercises invite delivery, refusal of invalid roles and private
roster reads, acceptance on the first bind, and fleet identity and roster changes.
Tool and solution restores passed. The solution built in 11.10 seconds with zero warnings or errors.
The focused .NET run passed 93 cases in 47.22 seconds. The VSTest filter used these class names with
`FullyQualifiedName~`, joined by `|`.

```text
CooperativeFleetTests
FleetRulesTests
CommandBurstTests
PilotServicesTests
XmppChatTests
PilotFleetTests
```

Catalog and formatting policy suites passed 8 and 9 cases, respectively. Formatting, the protocol index links, UTF-8, and
`git diff --check` passed. The complete validation sequence took 125.66 seconds.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Use the default **Invite to Fleet** menu item and accept the prompt on a second client.

## Shared mission rewards, bounties, loot and watchlist damage

- A ready mission turn-in offers **Share with fleet** or **Keep rewards**. Cancel leaves the mission accepted. Sharing divides
  ISK, LP and NPC corporation standing among the completing pilot and up to nine other online fleet members, including
  pilots in another system. Ordinary and eligible Epic Arc turn-ins also divide the issuing agent's standing gain equally.
  If more than nine qualify, Eden selects nine at random. The completer receives rounding remainders, storyline faction
  changes and any qualifying storyline tally credit. Storyline agents grant no personal standing on completion.
  Settlement checks the accepted offer again after the dialog and commits cargo consumption, all credits, standing history
  and mission closure together.
  [Fleet shares of mission agent standing](agents.md#fleet-shares-of-mission-agent-standing--november-29-2026) ·
  [Storyline progress and completion standings](agents.md#storyline-progress-and-completion-standings--november-29-2026)
- NPC bounties divide among the final-blow pilot and active fleetmates within Eden's observer grid of the defeated NPC.
  Docked and traveling members are excluded. Each share has its own wallet history and uses the recipient's corporation
  bounty tax rules. The final-blow pilot receives any remainder and the existing kill progression credit. World version 155
  permits one bounty entry per NPC and recipient while preserving earlier entries.
- Fleetmates can open and take loot from a member's wrecks and jettisoned cargo while the owner is in the same system.
  Each read and transfer checks current membership, system, proximity and expiry. The transfer changes ownership of items
  actually taken, with split quantities remaining under the source owner. NPC wrecks from a mission belong to the mission
  owner. Wreck and can slim items advertise the current fleet permission to eligible viewers.
- The native watchlist accepts add, remove and damage registration, with up to 100 favorites per pilot. The server sends the
  initial and changed shield, armor and hull state of watched fleetmates on the visible grid. Watch registrations survive
  ordinary ship and system changes during the fleet session. A changed fleet membership invalidates stale registrations.
  Damage updates use the recipient's Destiny stream and are excluded from shared movement history.

Build 3662168's original archive SHA-256 is
`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. Inert inspection confirmed
`agents.SingleChoiceBox` with agent/content IDs and localized choices, `fleetSvc` favorites as a Python set or None, and
`michelle.OnFleetDamageStateChange(shipID, damageState)` and its four-field loot-rights tuple. The local EVE.js build 3396210
reference used `fleetShare.js` (SHA-256 `AC5538FE0E8E34C716838A663395E4FF9175DB4D666FB8FC56C10C049EAAEB7F`)
and `fleetRuntime.js` (SHA-256 `494727D0F0793202BD9195C417FFFC63CCE499EA157890FC12981919BE521B8F`).
The existing [Carbon Blue reduce path](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp)
decodes the native set and the existing Destiny carrier supplies the stamp.
[EVE University mission fleets](https://wiki.eveuniversity.org/Mission_Fleets) ·
[CCP container and wreck ownership](https://support.eveonline.com/hc/en-us/articles/115000597345-Container-and-Wreck-Ownership).

**Automated validation.** The focused `FleetTurnInSplitsResidentRewardsOnceAndPersistsBothShares`,
`OnGridFleetSharesBountyAndCanLootWreckUntilMembershipEnds` and `WatchlistSendsPrivateNativeDamageUpdatesAndStopsOnLeave`
cases cover cancellation and replay, saved reward splits, SQL-free warmed bounty settlement, loot ownership and revocation,
and private native damage updates. The final affected filter covered mission protocol, persistence, structures, mining and
research, cooperative fleets and burst rules, fatal NPC settlement, corporation wallets, jetcans, migration and hosting.
All 164 cases passed in 115 seconds. Build completed with zero warnings and errors. Both Python policy suites and formatting passed.
The earlier affected run was stopped after 516 passing cases and two checkpoint test failures. The bounty test's wallet
assertion also failed on unchanged `304d5a85`; the corrected test compares against the captured relational baseline.
The structure test now injects failure during detached projection and verifies that retry saves the single resident
acceptance. All three corrected checkpoint cases passed. After rebasing onto the Opportunities gateway change, the
integration filter passed 45 fleet, mission turn-in, gateway, corporation screen and hosting cases in 18 seconds.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Turn in a mission with a fleetmate and inspect the client prompt. Loot a fleetmate's wreck
before and after leaving. Watch a fleetmate's bars while taking damage, then leave their grid.

## Command Bursts, November 13, 2026

Eden implements 18 published Command Burst modules and 19 charges from build 3662168. The six families are Armor, Shield,
Information, Skirmish, Mining Foreman and Expedition. Normal fitting and loading enforce catalog hull, slot, skill, charge and
online limits. Leadership, Wing Command, Fleet Command, family skills, admitted hull bonuses and Command Processor rigs
enter the existing fitting graph. Command Bursts require Omega to activate.

Each pulse consumes one loaded charge and pays the fitted capacitor cost. It starts a weapons timer and saves the module
cycle deadline. The source ship and eligible fleetmates inside the fitted surface-distance radius receive independently timed
dogma effects. Recipients are selected when each pulse fires. A received effect lasts through later range or fleet changes
and same-system warp. Docking and system changes clear it. High-security pulses skip fleetmates engaged with a third party
under the implemented limited-engagement rule.

The fitting graph uses the strongest active value per catalog collection and falls back to a weaker unexpired value when
that stronger effect ends. Collection modifiers affect the ship, selected fitted modules, probe profiles and mining-crystal
wear. These modifiers use the catalog's stacking rules alongside ordinary equipment. The resident world indexes deadlines
and invalidates the recipient's fitting cache at expiry. Checkpoints retain payments and cooldowns. Startup reconciliation
clears timed bonuses and repeat state.

The native route uses `dogmaIM.Activate` and `Deactivate`, effects 6732–6736, charge effect 6737, and the pinned
`client/dbuffcollections` selectors and aggregation. SetState and `OnDbuffUpdated` carry collection/value/expiry state.
The sender receives `OnFleetBoosted`, charge quantity and capacitor updates. The flight stream carries the range-scaled
`OnSpecialFX` pulse and the individual recipient effects.

Inert inspection of the installed V24.02 client archive
(`2DBC29987D01515F4F40C319F89F0276F05AC3D175D79776A03F1F8E2BAB5C6A`) found the five graphic families in
`dbuff/common/baseBurstEffect.pyj`, the update consumer in `dbuff/client/incomingDbuffTracker.pyj`, and the source
notification in `eve/client/script/parklife/dbuffClient.pyj`. The archive differs from the recorded pinned client baseline.
The build-3662168 catalog establishes module and charge values. EveJS 261108.1 was consulted for recipient selection,
pulse behavior and client state. Its local command-burst runtime has SHA-256
`FA64CC42ACF5361EFD96E41C3579739E60ABD7CB44857DEB886B57B90F319B49`.
[CCP Command Burst](https://support.eveonline.com/hc/en-us/articles/213817305-Command-Burst),
[CCP fleet boosting](https://www.eveonline.com/news/view/command-bursts),
[EVE University Command Bursts](https://wiki.eveuniversity.org/Command_Bursts),
[Carbon Destiny surface distance](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Thunkers.cpp#L1798).

Mindlink installation, tether and starbase force-field rules depend on their owning systems. Fleet hangars, ship
maintenance bays, micro-jump fields and titan Phenomena Generators retain their own milestones.

**Automated validation.** Tool and solution restore passed. The final build completed in 7.98 seconds with zero warnings
or errors. The rebased affected run passed 307 tests in 232.80 seconds and skipped one launcher fixture that requires
`EDEN_TEST_CLIENT_ROOT`. After the final visual and warp-safety changes, the focused `CommandBurstTests`, `TypedFlightTests`
and `CooperativeFleetTests` selection passed all 37 cases in 17.47 seconds. The burst cases cover real Ferox fitting,
charge compatibility, capacitor payment, fleet eligibility and range, exact expiry, fallback selection, checkpoint reopening,
and zero SQL commands, connection opens or fitting calculations across 12 warmed recipient reads. Both Python policy
suites passed (8 catalog and 9 formatting cases). Formatting verification passed across 1,977 files in 23.39 seconds.
The pinned fixture matched the Git blob byte-for-byte, and the refreshed
coverage entries came from offline production catalog exports. The full .NET suite was outside this validation.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Fire a burst with a second pilot in the fleet. Verify the sphere graphic, both ships'
status indicators, and the indicator's expiry after the receiving pilot warps.

## Cooperative fleet foundation, November 7, 2026

Eden now supports invitation-based cooperative fleets through the pinned client's ordinary fleet interface. This is independent of `Docking.FleetHandler` and `IPilotFleet`, which still manage personal assembled ships.

### Membership and leadership

- `fleetObjectHandler.CreateFleet()` returns a pilot-scoped fleet object reference. The creator becomes fleet commander and boss, with one initial wing and squad.
- Native `fleetObjectHandler` resolve/bind requests name the fleet ID. Only a current member or the recipient of a live invitation may bind. An invited nonmember may accept/reject, but cannot read the roster, issue commands or inspect private MOTD data before accepting. Embedded first calls preserve success/None/failure and reference semantics.
- The bound object supports `Init(shipTypeID,setupName,adInfoData=None)`, `GetFleetID`, `GetInitState`, `GetWings`, `GetMembers`, `GetOptions`, `GetJoinRequests`, `GetMotd`, `UpdateMemberInfo`, `Invite`, `MassInvite`, `AcceptInvite`, `RejectInvite`, `LeaveFleet`, `KickMember`, `DisbandFleet`, `MoveMember`, `MakeLeader`, wing/squad creation/deletion/naming, `SetOptions`, `SetMotdEx`, `SetTakesFleetWarp` and `SendBroadcast`. `FinishMove` acknowledges already committed movement. `Reconnect` only acknowledges an existing current membership; it cannot restore a disconnected fleet slot.
- Fleet IDs and subgroup IDs share a fresh random namespace for each host instance. Guessing an ID or retaining a former reference grants no authority. Invitation acceptance rechecks the issuer's current authority, slot availability, target membership and the two-minute deadline. Concurrent accepts create one membership and one join event. Ship type metadata is checked against the selected ship, while native None is accepted when the client has not loaded its active hull yet.
- Fleet commander/wing commander/squad commander/member roles use the pinned values **1/2/3/4**. Boss is the independent job bit **2**. Boss transfer does not silently promote command rank. Commanders may manage only subordinate positions inside their scope; members cannot promote themselves or others. Free movement permits self-assignment as a member or into an empty squad-command position, without granting wing or fleet command. Only the boss may disband, transfer boss authority, change fleet options/MOTD, create wings or remove/rename hierarchy groups. A wing commander may create squads in their own wing. Nonempty groups cannot be deleted; their members must be moved first.
- The limits are **256 members**, **25 wings**, **25 squads per wing**, ten-character subgroup names and a 4,000-character MOTD. The roster and wing/squad replies use named immutable snapshots and native KeyVal/dictionary forms. Mutation rejection leaves prior snapshots unchanged.

`OnFleetInvite(fleetID,inviterID,msgName,msgDict)` uses the pinned **AskJoinFleet** question (dialog 82, body 260379, title 260378), rather than an invented message key. The client supplies the inviter's formatted `name`. Other native notifications include `OnFleetJoin`, `OnFleetLeave`, the 13-field `OnFleetMemberChanged`, wing/squad changes, option/MOTD changes and initial `OnFleetStateChange` with empty target tags. Session fields include `fleetid`, `wingid`, `squadid`, `fleetrole` and an unset `fleetbooster`. Session deltas precede successful RPC replies using the existing output path. Docking, gates, translocation, boarding and capsule adoption preserve the fleet identity held by the connection's flight session.

### Broadcasts, chat and coordinated travel

Broadcasts support the native Location, HoldPosition, TravelTo, JumpTo, AlignTo, NeedBackup, WarpTo, HealCapacitor, HealShield, HealArmor, Target, EnemySpotted, InPosition and HealTarget names. `SendBroadcast` addresses the fleet; `fleetMgr.BroadcastToSystem` and `BroadcastToBubble` restrict location. Down/up/all directions use the current command hierarchy. The sender and system come from authoritative presence, not caller-provided identity. A one-second sender limit bounds broadcast traffic. `OnFleetBroadcast` retains its six native arguments: name, scope, character, system, optional item and optional type. These are coordination messages; repair/target broadcasts do not activate modules or grant combat/loot rights.

The fleet chat room is `fleet_<fleetID>`. It appears in normal system-channel access, with live roster/message behavior through the existing TLS chat service. Both membership changes and XMPP send/join/info operations reconcile current fleet membership. Outbound fleet messages recheck each recipient against the fleet owner, so kicking a pilot revokes sending and receiving even before their next game-session update. Corporation, Local and private chat behavior remains separate.

`beyonce.CmdWarpToStuff` now accepts `fleet=True`/`1` for supported item and bookmark destinations. The stock `fleetFormationSettings` dictionary is validated: only **POINT=0** is supported, with the native spacing/size fields accepted as unused point-formation metadata. Other geometric formations are rejected before movement. The commander starts through the existing warp operation; successful commands then queue one order for each eligible subordinate on the current observer grid. That grid uses `NavigationDefinitions.MaximumTargetDistance`, currently eight million metres. Wing/squad commands stay inside their command scope. Members can opt out. Docked pilots and pilots in another system are excluded.

Each recipient consumes an order once through its own ordinary flight operation. That preserves alignment, capacitor/warp physics, tackle, Crimewatch and travel restrictions. Expired orders, changed membership/rank, opt-outs, changed ships, departure from the issuing grid and newer personal navigation invalidate pending work. The order captures its issuing origin: the commander's subsequent legitimate warp does not make later observers miss the order. State refreshes do not cancel commands. A member's rejection does not replay the command or move that ship by force. Fleet warp does not automatically jump gates, dock, bypass disruption or teleport members.

The native `"char"` warp subject supports personal and commanded warps to a current fleet member's observed coordinates in the same system. Docked, departed, foreign and other-system members are rejected. `beyonce.GetFleetLocationAndInfo()` returns membership-checked same-system position/type records with the native `pos` tuple. Point bookmarks are resolved under the issuing pilot's existing bookmark permissions; other pilots receive an authorized destination, not access to the private bookmark folder.

### Runtime and limits

Typed rules, memberships, invitations, immutable snapshots and events live in `Eden.Gameplay/Fleets`. The singleton World owner serializes operations without retaining client objects, database connections, fits or callbacks. Protocol owns fleet bindings, native models, session fields and delivery into ordinary flight operations. Position/type/corporation changes update typed presence; unchanged monitoring uses no SQL or fitting calculations. Per-pilot event queues are bounded at 256 entries and overflow to a roster resynchronization. Deliveries retain their originating fleet ID, preventing old events from populating a newly joined fleet. Joining also clears old membership events and already queued fleet notifications, including an immediate rejoin to the same fleet. Member-change and overflow events capture their required roster metadata under the owner; notification delivery does not reload a roster that a concurrent kick may already have revoked.

Fleets are **transient online groups** in this milestone. Logging off/disconnecting removes that member, preserves their assets and deterministically transfers boss authority to the highest-ranked remaining member, then character ID. The final departure destroys the fleet. Server restart discards groups and pending invitations; no world schema change or durable progression is introduced. Reconnection grace, offline invitations, fleet finder adverts, stored setups, mass invitation/movement, watchlist damage updates, composition/leadership-skill reporting, command bonuses, geometric formations, automatic reward/loot sharing and player remote-support mechanics remain separate work. Empty finder reads, initial damage registration and target-tag state are compatibility reads, not claims that those deferred features work.

### Sources and validation

Inert source inspection used build **3662168** `code.ccp`, SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`: `parklife/fleetSvc` creation/init/invite/join/leave/role/broadcast/session paths; `eveMoniker.GetFleet`; `evefleet.const`, `GetNewMemberOptOutsKeyval`, hierarchy/menu consumers and fleet location readers; `remote/michelle.SetFleetFormationSettings`; movement helpers and `MenuSvc.WarpToMember`/`WarpFleetToMember`; `warpSubjects.CHAR`; and the XMPP fleet channel consumers. The pinned catalog's `client/dialogs` row confirms AskJoinFleet. The stock options request copies all three option fields, and docked ship metadata may be None; both forms are retained.

Carbon does not provide these fleet gameplay services in the consulted reference inventory. Existing Blue KeyVal/list/dictionary/tuple/reference adapters reuse [Blue revision fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp). Consulted the local pinned [Destiny Ballpark.cpp at 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp), `WarpTo`, including finite-coordinate validation, redundant-order handling and ordinary alignment state. Group commands reuse Eden's existing single-ship warp pipeline; no Blue codec or Destiny binary format changed. No client scripts were executed and no normal save was modified.

**Automated validation:** the final sequence passed tool restore, solution restore, build (zero warnings/errors), **443 affected .NET tests** (including 24 fleet cases) in **145.94 seconds**, both Python policy suites (3 catalog and 9 formatting cases), formatting verification (925 files and the 140-character C# width check), documentation links/anchors/UTF-8 checks and `git diff --check`. The complete sequence took approximately three minutes on the integrated `def8fc2` base. The complete affected filter also passed before the final event-snapshot adjustment; the recorded final run includes that adjustment and its owner-captured metadata assertions. Development began with exact filter `FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.CooperativeFleetTests.NativeCreateInviteAcceptAndLeaveKeepReferencesRosterAndSessionFieldsConsistent`. The expanded membership/chat/bookmark/flight boundary filter passed **115 tests in 29 seconds** before adding native fleet-member warp and real tackle coverage. An old bookmark regression expected the former unsupported message; it now asserts the unaffiliated-pilot rejection while preserving unchanged-flight/bookmark checks. The initial tackle fixture lacked its required module foreign key; the corrected case uses a real fitted module and ordinary tackle activation. Native MOTD assertions decode byte strings explicitly. The first final affected run passed 440 of 442 cases, with the two six-leg translocation/chat scenarios exhausting the test client's 15-second connection-wide timeout under parallel load. Both cases passed in isolation on this branch and unchanged `def8fc2`. The synthetic client now retains the 15-second handshake limit and applies a fresh 15-second deadline to each read/write, so a long healthy connection does not expire between operations; gameplay transport timeouts and test assertions are unchanged. Full .NET regression testing was not requested or performed.

The final affected filter (not the full .NET suite) was:

```powershell
$fleetFilter = @(
    'FullyQualifiedName~FleetRulesTests'
    'FullyQualifiedName~CooperativeFleetTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Chat'
    'FullyQualifiedName~Eden.Protocol.Tests.Flight'
    'FullyQualifiedName~PilotBindingsTests'
    'FullyQualifiedName~TypedSessionTests'
    'FullyQualifiedName~PilotServicesTests'
    'FullyQualifiedName~BookmarkServiceTests'
    'FullyQualifiedName~PilotBookmarksTests'
    'FullyQualifiedName~CorporationAdministrationTests'
    'FullyQualifiedName~CorporationMembershipTests'
    'FullyQualifiedName~CorporationStorageTests'
    'FullyQualifiedName~TackleTests'
    'FullyQualifiedName~Crimewatch'
    'FullyQualifiedName~DetachedCheckpointTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Hosting'
    'FullyQualifiedName~Eden.Protocol.Tests.Serialization'
) -join '|'
.\tools\Test-Feature.ps1 -Filter $fleetFilter
```

**Live acceptance:** Not performed; agent client testing is disabled. Native fleet-window rendering, invitation dialogs, chat presentation and coordinated travel feel remain unverified.

**Optional maintainer checks:** create/invite with two clients and inspect hierarchy/leadership; verify fleet chat and travel broadcasts; try point fleet warp with one member opted out.

## Native fleet warp formations

Fleet, wing and squad commanders can use Point, Sphere, Plane, Wall, Arrow and Relative on existing fleet warp destinations,
including accepted agent mission destinations. Point sends the group to the common destination. The five unlocked modes use the commander's
trained Fleet Formations level. Fleet Coordination unlocks larger sizes and spacing choices. The server checks the submitted
settings before starting the commander's warp. [CCP Fleet Formations](https://www.eveonline.com/news/view/fleet-formations-now-live)

Eden distributes Sphere slots through a sphere, Plane slots across a horizontal square, Wall slots across a vertical square,
and Arrow slots in a forward-facing wedge. The layout uses the commander's warp direction and assigns slots by character ID.
Sphere uses the selected size. Plane, Wall and Arrow use both size and spacing, with adjacent layers when the main shape is full.
Relative preserves the source position of each participating ship with respect to the commander and picks up members within **200 km**. Each ship
runs the usual warp checks and pays its own capacitor cost. Collision clearance, deadspace entry, warp disruption and capacitor
shortfalls can alter individual landings. A deadspace redirect for the commander defers each follower's landing to the ordinary
warp path. Membership changes, reconnects, opt-outs, movement out of pickup range and newer navigation can invalidate a queued
order. [CCP formation diagrams](https://forums.eveonline.com/t/fleet-formation-diagrams-ms-paint-edition/299717)

Inert xdis 6.3.0 inspection used the original build **3662168** archive, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. `Michelle.SetFleetFormationSettings`
(`eve/client/script/remote/michelle.pyj`, first line 968) puts `formationType`, `formationSpacing` and `formationSize` in
`fleetFormationSettings`. The agent bookmark menu's `GetFormationSettings` passes the same fields to `WarpToLocation`.
In `evefleet/const.pyj`, offsets 724–739 load skill IDs **57317** and **57318** and the Relative pickup distance **200,000**.
Offsets 1051–1096 load spacing **1/2/3/4/5/10 km** and size **10/20/30/40/50/100 km** as integer metres. The pinned catalog
contains Fleet Formations and Fleet Coordination at those type IDs. The fleet panel consumes the same values as distances.
[EVE University Fleet interface](https://wiki.eveuniversity.org/Fleet_User_Interface) ·
[EVE University Fleet Support skills](https://wiki.eveuniversity.org/Skills:Fleet_Support)

EVE.js **261130.2** `server/src/services/fleets/fleetWarpFormation.js` (SHA-256
`a85b23cdbfa23d07cb98b061f202e24396daf849930755aef8257a0d5256c06a`) confirms the call fields and formation names.
Its scale interpretation differs from the pinned bytecode, which supplies integer metres directly. The client references a
server-side `ballpark.warpFormations.FormationPicker` in `behaviors/actions/fleet.pyj`. The implementation and exact slot order
are absent from the client archive, so Eden implements the published shapes with its own deterministic placement. The similarly
named `beyonce.GetFormations` feeds `Michelle.AddBallpark` and is independent of fleet warp selection.
[Carbon Destiny Ballpark.cpp at 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Warp to a fleet member 150–200 km away in Relative and compare positions before and after the
warp. Try a Wall warp with several eligible pilots and check that the chosen spacing appears on arrival.
