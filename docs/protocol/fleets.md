# Cooperative fleets

[Documentation index](../README.md) / [Protocol index](../protocol.md)

## Fleet departure and bridge notifications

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
approval again. The CSPA journal persists through standard checkpoints. Fleet invitations remain session state.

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
