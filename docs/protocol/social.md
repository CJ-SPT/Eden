# Chat, mail and contacts

[Documentation](../README.md) / [Protocol index](../protocol.md)

Native chat, certificate trust, contacts, guests, calendars and notifications.

These records preserve milestone evidence and historical observations. Dates, schema versions, test results and live acceptance apply to the recorded change; they do not establish acceptance of later changes.

## Contents

- [Persistent player channels and moderation](#persistent-player-channels-and-moderation)
- [Staff chat mutes](#staff-chat-mutes)
- [Native word policy checks](#native-word-policy-checks)
- [Native browser preferences](#native-browser-preferences)
- [Native chat history](#native-chat-history)
- [Chat certificate required for launch, December 1, 2026](#chat-certificate-required-for-launch-december-1-2026)
- [Help and Rookie Help chat](#help-and-rookie-help-chat)
- [Chat invitation declines](#chat-invitation-declines)
- [Logout session role-mask clearing, November 29, 2026](#logout-session-role-mask-clearing-november-29-2026)
- [Calendar invite retention and retired mail participants](#calendar-invite-retention-and-retired-mail-participants)
- [Corporation calendar events](#corporation-calendar-events)
- [Corporation chat MOTD, November 15, 2026](#corporation-chat-motd-november-15-2026)

- [Chat idle connection keepalives, November 15, 2026](#chat-idle-connection-keepalives-november-15-2026)
- [Corporation owner cache width, November 14, 2026](#corporation-owner-cache-width-november-14-2026)
- [Presence failure diagnostics, November 14, 2026](#presence-failure-diagnostics-november-14-2026)
- [Chat channel handoffs and queued station signals, November 14, 2026](#chat-channel-handoffs-and-queued-station-signals-november-14-2026)
- [Local presence and station guest snapshots, November 12, 2026](#local-presence-and-station-guest-snapshots-november-12-2026)
- [Translocation destination Local handoff (November 6, 2026)](#translocation-destination-local-handoff-november-6-2026)
- [Translocation chat continuity (November 6, 2026)](#translocation-chat-continuity-november-6-2026)
- [Native chat ready-handshake correction (November 5, 2026)](#native-chat-ready-handshake-correction-november-5-2026)
- [Chat startup, first send and initial roster correction (November 5, 2026)](#chat-startup-first-send-and-initial-roster-correction-november-5-2026)
- [Chat certificate manifest correction (November 5, 2026)](#chat-certificate-manifest-correction-november-5-2026)
- [Native chat and multi-pilot Local (November 5, 2026)](#native-chat-and-multi-pilot-local-november-5-2026)
- [Descriptor-backed buddy presence](#descriptor-backed-buddy-presence)
- [Personal contacts and online status](#personal-contacts-and-online-status)
- [Mail body recovery and label selection](#mail-body-recovery-and-label-selection)
- [Personal calendar invitation CSPA](#personal-calendar-invitation-cspa)
- [Persistent personal calendar](#persistent-personal-calendar)
- [Contact notification CSPA](#contact-notification-cspa)
- [Persistent notification inbox and contact messages](#persistent-notification-inbox-and-contact-messages)
- [Hosted server notices and open receipts](#hosted-server-notices-and-open-receipts)
- [Persistent mailing lists](#persistent-mailing-lists)
- [Paid mailing-list posts](#paid-mailing-list-posts)
- [Mailing-list folders after mail synchronization](#mailing-list-folders-after-mail-synchronization)
- [Mailing-list organization access](#mailing-list-organization-access)
- [Live organization mail and mailbox selection](#live-organization-mail-and-mailbox-selection)
- [Mail arrival notification arity](#mail-arrival-notification-arity)
- [Mail compose optional source defaults](#mail-compose-optional-source-defaults)
- [Personal mail CSPA](#personal-mail-cspa)
- [Persistent personal EVE Mail](#persistent-personal-eve-mail)
- [Station guests, November 4, 2026](#station-guests-november-4-2026)


## Persistent player channels and moderation

Build **3662168** creates player channels through `XmppChatMgr.CreatePlayerOwnedChannel`. The native channel browser
discovers them through `disco#items`, including results marked `node='owner'` for the requesting pilot. The settings
dialog reads and submits `muc#owner` forms, and deleting a player channel sends the `destroy` child in that namespace.
The forms carry the display name, description, password requirement and public, moderated or members-only access.
The join sends the password in the MUC presence and expects error 401 for the password prompt or 407 for denied access.
The server stores a salted password digest. Channel owners can edit settings and destroy rooms. Operators can set the subject
and moderate access. Configuration changes send MUC status 104 so joined clients refresh the caption.

The native `muc#admin` requests use `jid` for affiliations and `nick` for roles. Affiliation requests distinguish characters,
corporations and alliances through `reason`. Owners can add co-owners or transfer ownership while retaining at least one owner.
Operators can grant membership, remove or block users, kick occupants and change speaking roles. Timed bans and mutes use
`urn:xmpp:expiring_record`, with a separate `#search` query. The native timed ban sends outcast, registers the deadline and
then clears the affiliation. Eden keeps the deadline active through that last step and restores access when it expires.
An unauthorized join fails before history can be replayed. Active owners retain an active successor when transferring ownership.
Elevated chat staff can recover ownership of a room via `GrantChannelOwnership`. Co-owner access survives founder retirement.

Schema **275** checkpoints channel settings and moderation policies through the resident owner. Player-channel IDs survive restart
and continue increasing after deletion. Channel deletion removes associated moderation and history in the same action.
Eden keeps up to 512 access entries per channel. Group exclusions take precedence over ordinary membership grants, and owner
and operator privileges are assigned to individual characters. A moderator can update several different targets in one request.

The stock archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. Inert inspection covered
`xmppchatclient/xmppchatchannels.py` lines 110–126, `xmppchannelsettings.py` lines 180–261 and 278–327,
`xmppchatsvc.py` lines 1204–1229, 1476–1635, `xmpp/xmppConnection.py` lines 252–273 and `xmppchatclient/const.py`.
EVE.js **261108.1** `xmppChatMgrService.js` (SHA-256 prefix `9d976fd0b8ae`) and `xmppStubServer.js`
(`9058203c0dc4`) supplied reference behavior for channel administration. [XMPP Multi-User Chat](https://xmpp.org/extensions/xep-0045.html) ·
[EVE University Help channels](https://wiki.eveuniversity.org/Getting_Started_in_EVE_Online)

## Staff chat mutes

The native GM menu sends `XmppChatMgr.GMMute(channelID, characterID, reason, durationSeconds)` and
`GMUnmute(channelID, characterID)`. Eden authorizes low game masters and world moderators from their selected
account sessions. Both calls return a boolean. The mute applies to one pilot in the chosen channel on Eden's XMPP host.
A zero duration sets a mute that lasts until staff clears it. A timed mute expires at the saved wall-clock deadline.

Schema **290** stores staff mute deadlines and reasons through the resident owner. Active restrictions load before
the first join or send, and apply both to immediate messages and to the initial system-channel send queue.
The affected sender receives the reason. Player channel affiliations and owner moderation remain independent.

Pinned build **3662168** `chat/client/chat_service.pyj` forwards the exact positional arguments from the GM menu.
EVE.js **261130.2** corroborates the account roles and boolean replies in `xmppChatMgrService.js` (SHA-256
`5ba9677588fa0275075b50cc8ddce3da86825e2ee75598970210148c51c6dcec`). Eden uses the existing XMPP send authority.
[CCP Chat Channel Rules of Conduct](https://support.eveonline.com/hc/en-us/articles/8563313875484-Chat-Channel-Rules-of-Conduct) ·
[EVE University Getting Started](https://wiki.eveuniversity.org/Getting_Started_in_EVE_Online)

`ChatModerationTests.NativeStaffMuteIsChannelScopedAndKeepsItsDeadlineAcrossReopen` and the existing
native moderation checkpoint test passed in 13.46 seconds after a 13.36-second isolated build.
The staff mute test and all existing XMPP session cases passed **20 of 20** in 30.38 seconds after a
44.46-second build when staff mute hydration was separated from player-room initialization.

## Private chat reminders

`mailMgr.PokePlayerAboutChatMsgGm(characterID, channelName)` delivers a mailbox reminder when staff and the recipient
are present in the same private XMPP room. The sender is the authenticated moderator. Eden saves an automated inbox
entry with its normal mail arrival event, without a sent copy or contact charge. Repeat requests for the same recipient
and room within one minute return the original message ID. The existing five-messages-per-minute limit applies to the sender.

Build **3662168** `xmppchatclient/xmppchatwindow.pyj` lines 716–727 shows this option for World Mod, Centurion, Legioneer,
and the low, high and senior GM roles on private rooms. `xmppchatclient/xmppchatsvc.pyj` forwards the selected member
and room. EVE.js **261130.2** `mailMgrService.js` and `mailState.js` corroborate the mailbox delivery and message-ID reply.
[EVE University EVE Mail](https://wiki.eveuniversity.org/EVE_Mail)

The exact resident test `StaffChatMailTests.PrivateChatReminderRequiresStaffAndCurrentRosterAndPersistsWithoutASentCopy`
passed in 12.76 seconds after a 31.46-second isolated build. It covers staff and ordinary accounts, actual participants,
duplicate suppression, leaving the room and reopening the mailbox from a checkpoint.

## Native word policy checks

`bannedwords.check_words_allowed` and `check_search_words_allowed` check positional text with separate case-insensitive
literal term lists. Configure `EDEN_BLOCKED_WORDS` and `EDEN_BLOCKED_SEARCH_TERMS` as JSON string arrays. Eden
advertises each configured list in login and `machoNet.GetGlobalConfig`. Message publication uses the text list.
The search list serves the client's search preflight.

`fetch_regexes('blocked')` returns the text rules. `fetch_regexes('intercepted')` returns the search rules. Each
row contains a Python-compatible Unicode `regex` and a stable `hash` version key. Escaping keeps punctuation
literal. The native success reply is Python None, and blocked input uses the published client validation errors.

Build **3662168** `bannedwords/client/bannedwords_client.pyj` supplies the feature flags and selects the service call.
Its `bannedwords_regexes.pyj` reads `regex` and `hash` before compiling the list. EVE.js **261130.2**
`bannedwordsService.js` corroborates both selectors and the separate rejection keys.
[CCP Chat Channel Rules of Conduct](https://support.eveonline.com/hc/en-us/articles/8563313875484-Chat-Channel-Rules-of-Conduct)

`BannedWordsTests.NativeWordChecksAdvertiseSeparateRulesAndEnforceTheChatList` and the staff mute exact case
passed together in 26.80 seconds after a 26.43-second build. The word check covers separate flags and wire lists,
literal punctuation, named validation replies, and enforcement on the chat send path.

## Native browser preferences

`browserLockdownSvc.GetDefaultHomePage()` and `IsBrowserInLockdown()` read the host's browser preferences before or
after pilot selection. `EDEN_BROWSER_HOME_PAGE` accepts a credential-free HTTP or HTTPS address. The default is
`about:blank`. `EDEN_BROWSER_LOCKDOWN=1` activates the client's restricted state and selects `about:blank`, which
the pinned client's site list allows by default. These settings are read at startup.

Build **3662168** `carbonui/control/browser/sites.pyj` requests both values and adds `about:blank` to its whitelist.
EVE.js **261130.2** `browserLockdownService.js` corroborates the default home and unrestricted state. The RPCs supply
preferences to the retained site helper. The original in-game browser was retired in 2016.
[EVE University Neocom history](https://wiki.eveuniversity.org/Neocom#Browser)

`ChatStartupTests.NativeBrowserPolicyReadsSiteSettingsAndUsesTheBlankPageDuringLockdown` passed all three
cases in 13.55 seconds after a 33.03-second build.

## Native chat history

Build **3662168** requests `<history seconds='…'/>` inside the MUC join presence on an idle-channel connection check.
`xmppchatclient/xmppchatwindow.py` lines 1345–1361 calculate the elapsed window, `xmpp/xmppConnection.py` lines
246–247 forward the value, and `xmpp/xmpphandler.py` lines 298–309 emit the presence. The groupchat handler at
`xmppchatclient/xmppchatsvc.py` lines 462–492 consumes the ordinary groupchat body. Its window timestamps the
displayed message when received. The pinned archive SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

Eden retains the latest 25 accepted bodies in each ordinary Local, Help, corporation, alliance, militia and player
room. Delayed Local, private conversations and fleet rooms use live delivery. A requested lookback has a
seven-day cap and requires a successful join under current channel access, including custom passwords and moderation.
The server sends older bodies in acceptance order after presence and roster and before the subject. Each carries an
XMPP delayed-delivery stamp with its original server timestamp. Repeat joins while still in a channel skip sequences
already queued to that connection. Regular joins request no replay. When a replayed author is offline, the requesting
connection can read their public character and organization metadata while it retains access to the room. This provides
the data the pinned client uses for corporation and alliance blocks. The client writes its own local chat logs.

World schema 275 checkpoints bounded, immutable per-room history. It saves a message before live publication and
archives a buffered first send when its successful join publishes it. Destroying a custom room removes its archive.
EVE.js **261108.1** `xmppStubServer.js` lines 165–171, 243–261 and 960–1001 (SHA-256 prefix `9058203c0dc4`)
corroborates the native seconds selector and per-connection cursor. [XMPP MUC history](https://xmpp.org/extensions/xep-0045.html#enter-managehistory) ·
[Delayed delivery](https://xmpp.org/extensions/xep-0203.html) · [EVE University log locations](https://wiki.eveuniversity.org/EVE_logs)

**Automated validation.** `FullyQualifiedName~Eden.Protocol.Tests.Chat.ChatHistoryTests` passed both cases in 6.96 seconds.
Loopback TLS covers the native join, access and window validation, replay ordering and timestamps, live delivery,
and repeat joins. The resident checkpoint test covers the first-send race, history bounds, delayed Local, zero SQL
commands and connections on warmed sends, failed projection, and reopening the saved history after retry.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Compare messages recovered by the client's idle-channel check with a second pilot's chat log.

## Native player abuse reports

Selected pilots can send eight `ingamereport` categories and the `userSvc.ReportBot` and `ReportISKSpammer`
calls to Eden's moderation inbox. Eden derives the reporter's pilot and account from the authenticated session
and checks the reported pilot in the resident world. Filing a report queues it for staff review. Chat excerpts,
channel labels and client timestamps are submitted evidence. Eden stores its own submission timestamp separately.

Build **3662168** `zhReport/reportSvc.pyj` (`f1f9ec3e93b9`) sends `(targetPilotID, comments)` for seven categories.
The inappropriate-language route sends `(targetPilotID, comments, chatTime, chatChannel, chatContent)` at offsets
229–253. `infoContentBase.pyj` (`d45ff1b7a877`) sends one target to `ReportBot` at offsets 98–104.
`chat_service.pyj` (`43c3469ab626`) sends the target, a channel ID and up to ten chat lines newest first to
`ReportISKSpammer`. The older `devFunctions.pyj` caller (`ae9a6b08dd81`) can send the channel display name.
The original archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
EVE.js **261130.2** `ingamereportService.js` (`8653378ce423`) and `userService.js` (`1c50c49552e9`)
corroborate the successful None and boolean replies.
[CCP reporting policy](https://support.eveonline.com/hc/en-us/articles/203209732-Harassment-and-offensive-behavior) ·
[EVE University chat guidance](https://wiki.eveuniversity.org/Public_channel_policies)

Reports checkpoint with the world. The inbox accepts five new reports per account per rolling ten minutes and
holds up to 1,000 reports. Repeating the same report within that window acknowledges the existing report.
Comments are limited to 2,048 characters and each evidence excerpt retains up to 8,192 characters of recent chat.
Reports expire after 30 days. The running host prunes expired rows at startup and hourly, and an accepted new report
also prunes them. Character biomass preserves the numeric identities in reports until the same retention deadline.

`GET /api/admin/player-reports` returns up to 50 newest reports to an authenticated Eden administrator and marks the
response `Cache-Control: no-store`. Pass the reply's `before` as the query cursor for an older page. The moderation
inbox handles records internally and the native calls return acknowledgement only.

**Automated validation.** The exact filters `PlayerAbuseReportTests.NativeReportsAuthenticateRateLimitAndExpireAcrossCheckpoints`
and `AdministrationTests.PlayerReportContentRequiresAdministratorAuthenticationAndIsNotCached` passed in **25 seconds**
after a **53.73-second** isolated build with zero warnings or errors. They exercise all ten call shapes, identity
checks, duplicate submission, rate limits across reopen, evidence truncation, retention and administrator access.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Chat certificate required for launch, December 1, 2026

Build 3662168 `xmpp/xmppConnection.pyj` lines 67 and 533 open TCP port 5222 and use direct TLS with the
packaged certifi bundle. `xmppchatclient/xmppchatsvc.pyj` lines 286 and 322 can display the same chat failure
after a TCP or TLS error. The pinned `code.ccp` archive has SHA-256 prefix `37fb2af4fa0e`. EVE.js 261108.1
`xmppChatMgrService.js` (SHA-256 prefix `9d976fd0b8ae`) corroborates the separate XMPP realm and socket destination.

The launch-ticket API previously signed the original bundle when a launcher omitted the prospective chat bundle hash.
A fresh prepared copy could enter the game without the server's trust root. When chat certificate metadata is present,
launch now returns HTTP 409 `client_update_required` for a missing hash or the pinned original hash. Current launchers
send the updated hash and install the certificate before running the client.
[Launcher hosting and chat trust](../launcher.md#native-chat-trust)

`ChatEnabledLaunchRequiresAnUpdatedCertificateBundle` passed. The pinned-manifest test also passed with the stock
certifi bundle and an Eden root added in a temporary copy. The combined docking, appearance, launcher, chat and catalog
test run passed 215 cases in 1 minute 7 seconds. The original report did not include the launcher revision or TLS error.

## Help and Rookie Help chat

Build **3662168** `xmppchatclient/xmppchatsvc.py` lines 997–1011 sends `XmppChatMgr.GetHelpChannel()` or
`GetHelpChannel(languageID)` and `GetRookieChannel()`. The client uses each returned string as a bare channel name.
The Help window uses the default lookup at `eve/client/script/ui/shared/neocom/help.py` lines 125–132.
Eden uses the connection's language for the default lookup and accepts the explicit language override. The IDs in
`langutils/langconst.py` lines 55–72 give distinct English, German, French, Japanese, Korean, and Russian Help rooms.
Spanish, Chinese, and languages without a dedicated room use English Help. Rookie Help is available for manual join
to any selected pilot in Eden. The client uses its own `ROLE_NEWBIE` check for automatic Rookie Help join at login.

All seven fixed rooms accept native XMPP joins and use the ordinary chat membership and message flow.
The `forme` conference discovery query lists their `system_263238_<messageID>` addresses, and `byname/` can find
their display names or room IDs. Help items carry an empty `name` so the client uses its own translated labels.
Room information exposes occupancy before joining. `xmppchatsvc.py` lines 910–975 and 1322–1324 and
`xmppchatclient/xmppchatchannels.py` lines 110–126 show the discovery requests and numeric label handling.

The pinned archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
EVE.js 261108.1 `xmppChatMgrService.js` lines 174–193 (SHA-256 prefix `9d976fd0b8ae`) and
`staticChannelContracts.js` (SHA-256 prefix `c56748ecdc72`) corroborate the fixed addresses and scalar replies.
The build 3662168 catalog confirms the English group and room labels for those message IDs.
[EVE University Help channel overview](https://wiki.eveuniversity.org/Getting_Started_In_EVE_Online#Chat_channels)

**Automated validation.** `NativeHelpRoutesUseConnectionLocaleAndOptionalOverride`,
`PublicHelpRoomsReuseDiscoveryMembershipAndMessageIsolation`, and `NativeHelpDirectoryAndRoomsSupportCrossSystemChatOverTls`
passed in 15.88 seconds. They cover locale changes, discovery, name lookup, the nonmember occupant count, rejection
of unknown room IDs, and cross-system messages in French Help and Rookie Help over loopback TLS.
The combined chat, localization, stream deadline, character logoff, host registration, and fleet chat revocation
filter passed 84 cases in 38.71 seconds.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open Help with French selected. Join Rookie Help from the channel browser with a second pilot.

## Chat invitation declines

Build **3662168** sends a mediated XMPP decline to the room, with the inviter in the `decline` element's `to`
attribute and a `reason` of `rejected`, `blocked`, or `rejected_and_blocked`. The receiving client reads the room
address, the decliner in the element's `from` attribute, and the reason. It clears the pending invitation, closes
its pending private chat window, and displays the matching message. See `xmpp/xmppConnection.py` lines 304–308,
`chatutil/__init__.py` lines 48–55 and 92–113, and `xmppchatclient/xmppchatsvc.py` lines 570–624.

Eden matches the reply to a pending invitation and derives the decliner from the authenticated chat connection.
The response uses the original room address and goes to the inviter. Joining the room, leaving as the inviter,
and disconnecting retire the corresponding pending invitations.

The local decompilation report identifies the stock `code.ccp` SHA-256 as
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368` and the decompiler as uncompyle6 3.9.3.
EVE.js 261108.1 `xmppStubServer.js` lines 2827–2844 (SHA-256 prefix `9058203c0dc4`) corroborates the response envelope.
[EVE University chat settings](https://wiki.eveuniversity.org/Game_Settings#Chat)

**Automated validation.** `FullyQualifiedName=Eden.Protocol.Tests.Chat.XmppChatTests.PrivateInvitationDeclinesUseNativeAddressesAndReasons`
passed all three cases in 6.89 seconds over loopback TLS. The combined chat, stream deadline, character logoff, and
fleet chat revocation filter passed 75 tests in 13 seconds. World tests cover an unmatched or repeated decline,
re-invitation, and retiring invitations on join, leave, and reconnection.
The solution build, .NET style, line width, and both Python policy suites passed. The root CSharpier scan encountered
six unformatted NuGet XML files in an ignored `.artifacts` cache. CSharpier passed when scoped to tracked paths.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Decline a private conversation in the client and have the inviter try again.

## Calendar invite retention and retired mail participants

`UpdateEventParticipants` applies explicit contact blocks to newly added guests. An already invited guest who later
blocks the organizer can retain their RSVP while the organizer removes a different guest. The removal still sends
the normal event notification. The pinned calendar route inventory locates `CalendarSvc.UpdateEventParticipants`
in build 3662168. EVE.js `calendarRuntimeState.js` (`0f6cde6ad334`) represents additions and removals as separate lists.

Biomass now closes lists owned by that pilot and frees memberships in other lists in the same resident transaction.
Remaining subscribers receive the native `OnMailingListDeleted` notification. List names become available for reuse and
old messages retain their original list identity and saved display name. Startup reconciles lists left active by a previous
biomass and removes unusable memberships in one transaction. Build 3662168's native mail service and EVE.js
`mailState.js` (`82b61a1f917e`) distinguish deletion from removing a subscriber.
[EVE University mail and mailing lists](https://wiki.eveuniversity.org/EVE_Mail)

Direct mail to a biomassed pilot fails before the sender pays a contact charge or the source message gains a reply or
forward flag. Existing mail from the pilot remains readable by its recipients. The archived pilot ID still identifies the
historical sender. [CCP character deletion](https://support.eveonline.com/hc/en-us/articles/203465591-Deleting-a-character)

Regression cases exercise invite retention and removal, paid replies to a retired pilot, native list deletion and mail
history after checkpoint reopen, and repeated startup reconciliation of a legacy save.

## Logout session role-mask clearing, November 29, 2026

A client log from the supplied v24.01 session showed `TypeError: unsupported operand type(s) for |: 'NoneType' and
'NoneType'` while recalculating `rolesAtAll` during logout. `PilotSessionWire` previously cleared every changed
session field to Python `None`; the client combines the corporation role masks as integers during dependent-attribute
recalculation. Server-driven session exits clear `rolesAtAll`, `rolesAtHQ`, `rolesAtBase` and `rolesAtOther` to integer
zero, while other session fields still clear to `None`. Explicit `UserLogOffCharacter` now relies on the client's
post-reply reset instead of sending a duplicate session delta; see the [logout sequencing follow-up](startup.md#character-logoff-reset-sequencing-follow-up-november-29-2026).

**Automated validation.** Both station/space cases of
`CharacterLogoffUsesClientSessionResetAndAllowsAnotherOwnedPilotOnTheSameConnection` and
`ServerInitiatedSessionExitClearsCorporationRoleMasksToZero` passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Corporation calendar events

The November 21, 2026 comparison matched 993 service/method pairs from Eden's pinned route inventory to literal
`Handle_` definitions in the local EVE.js service tree. Of these, 398 method names had no exact quoted spelling in
`src/Eden.Protocol` at the start of the pass. Dynamic dispatch, bound aliases and handlers in other projects affect that
count. The calendar showed the opposite problem. All 13 route names appeared in both projects, but Eden explicitly
rejected the two corporation management calls.

| Pinned client call | Behavior |
| --- | --- |
| `calendarMgr.CreateCorporationEvent(time, duration, title, description, importance)` | Returns a new calendar event ID. The corporation owns the event. The pilot who creates it is recorded separately and starts with an accepted RSVP. |
| `calendarMgr.EditCorporationEvent(id, oldTime, time, duration, title, description, importance)` | Validates the previous start time, saves the edit and returns Python None. Rescheduling resets accepted and tentative replies to undecided, including the creator's. |
| `calendarProxy.GetEventList`, `GetEventDetails` and `calendarMgr.GetResponsesForCharacter`, `GetResponsesToEvent`, `SendEventResponse` | Read the pilot's current membership. Members can see events created before they joined, read attendance and answer for themselves. |
| `calendarMgr.DeleteEvent(id, ownerID)` | An authorized editor can cancel once. The calendar keeps the cancelled event and its status across reconnects. |

Creation, editing and cancellation use the current Communications Officer role (`corpRoleChatManager`), including CEO and
director authority. World schema 213 checkpoints corporation-owned events, attendance and the ordered member notifications.
All event types share the calendar ID allocator. The recipient's current corporation is checked again when draining queued
changes, so leaving revokes both reads and queued notifications. Official events and paid personal invitations remain open.

Build **3662168** (`code.ccp` SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`)
sends five positional arguments in `CalendarSvc.CreateNewEvent` at bytecode offset 378 and seven in
`CalendarSvc.EditEvent` at offset 210. Its `OnEditCalendarEvent` compares the event owner with the character ID on
reschedule. A corporation-owned event therefore resets the creator's positive RSVP along with other members' replies.
The local EVE.js **261108.1** snapshot instead exempts the creator. Compared `calendarMgrService.js` (`8a1f814f2efd`),
`calendarAccess.js` (`5303c18b2ba5`) and `calendarRuntimeState.js` (`0f6cde6ad334`) under `server/src/services/calendar`.
[EVE University corporation roles](https://wiki.eveuniversity.org/Managing_corporation_members) ·
[Carbon Blue tuple and list encoding](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp)

**Automated validation.** The exact method `CorporationEventsUseCurrentRolesNotifyMembersAndReopenThroughTheNativeCalendar`
passed in 7.07 seconds (build 11.26 seconds). The solution build produced zero warnings and errors. All 36 tests passed
in 18.22 seconds with the filter
`FullyQualifiedName~CorporationCalendarTests|FullyQualifiedName~CalendarServiceTests|FullyQualifiedName~Persistence.CalendarTests|FullyQualifiedName~AllianceSocialTests|FullyQualifiedName~CorporationCommunicationTests|FullyQualifiedName~CorporationAdministrationTests`.
The eight catalog and nine formatting policy tests passed. Formatting and line width passed across 2,938 files.
Total milestone validation took 72.21 seconds.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Corporation chat MOTD (November 15, 2026)

The maintainer supplied an **Invalid Packet Destination** screenshot with
`Unsupported local call XmppChatMgr.SetMotd`. The selected-pilot chat handler had no owner for that method;
its join transport also always sent an empty XMPP subject.

Inert inspection of build **3662168** `xmppchatclient/xmppchatsvc.pyj` confirms that `SetMotd(channelName, motd)`
expands the name with `GetFullRoomName` and calls `XmppChatMgr.SetMotd(fullRoomJid, motd)` for corporation/alliance
categories. Fleet editing uses `fleet.SetRemoteMotd`; other categories use `SendXmppSubject`. This fix implements
the existing player-corporation category. Alliance chat and player/private XMPP subject editing remain outside its scope.
`ChannelSettingsDlg.OnGeneralTab` caps the MOTD editor at **4000 characters**. `OnOK` does not inspect the remote
return value. `_HandleGroupchat` consumes a groupchat `<subject>` through `window.SetMotd(sender, text)`;
a bare room sender becomes the native system/admin sender.

The handler now accepts the full room JID and Unicode or UTF-8 byte text, returning Python None after success.
The resident corporation communications transaction checks current membership, the requested corporation and
effective Chat Manager/Director authority (including existing CEO authority rules). NPC corporation edits,
foreign corporations/domains, unsupported categories, malformed arguments, extra keywords, overlong text and
control codes are rejected without changing saved text. Empty text clears the MOTD. Rich-text markup, links,
Unicode and ordinary line breaks are retained; the existing XML adapter escapes transport text.

`CorporationCommunications.Motd` is an additive field in the existing `SavedCorporation.DetailsJson` resident
record. Missing fields in older saves default to empty. No schema version or gameplay SQL path is added.
Successful changes use the existing checkpoint projection. Bulletins and welcome mail retain their values when
MOTD changes, and their edits retain MOTD. Connected room members receive a named `ChatEvent.Subject` after commit;
corporation joins/retries receive the saved subject in order after their presence acknowledgement. A separate
subject/join gate serializes commits and deliveries without holding the chat gate while entering the resident
owner, avoiding inversion with traffic presence publication.

Sources: verified `E:\EdenDev\3662168\.eden-original-code.ccp`, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`;
[EVE University MOTD guide](https://wiki.eveuniversity.org/Message_of_the_Day);
[Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp)
for the unchanged Blue None/text contract. The local `evejs` reference's
`server/src/services/chat/xmppChatMgrService.js:Handle_SetMotd` independently uses corporation authorization,
saved room text and subject broadcast. That local snapshot has no Git metadata; it is an older-client reference,
not the pinned wire authority. No reference implementation code was copied.

**Automated validation.** The exact development filter
`FullyQualifiedName=Eden.Protocol.Tests.Chat.ChatMotdTests.NativeCorporationMotdCallBroadcastsSubjectAndRejoinsReceiveSavedText`
passed one loopback TLS regression (build **20.98 seconds**, test command **13.05 seconds**).
The development formatter initially found a Windows shell encoding problem in a new test character literal;
Unicode escape literals corrected the fixture before the final build.

The first combined selection passed **142** cases, including all **12** new MOTD cases, and failed **three**
existing `PilotServicesTests` cases: both variants of
`CharacterLogoffClearsSessionFieldsBeforeReplyAndAllowsAnotherOwnedPilotOnTheSameConnection` and
`SheetReadsRosterProfilesBeforeSelectionAndOtherPilotsAfterSelection`. All three reproduce on unchanged
`origin/main` **4eb8e30c** with `InvalidOperationException: Abyssal runs require the resident world`;
their fixtures do not enable resident hosting. The baseline exact-method filter combines those two fully
qualified names with `|` (three cases; baseline build **13.56 seconds**, tests **20.76 seconds**).
These unrelated failures are excluded from the final affected selection; their fixture behavior is unchanged.

The final filter was:

```text
(FullyQualifiedName~Eden.Protocol.Tests.Chat|FullyQualifiedName~CorporationCommunicationTests|FullyQualifiedName~CorporationRoleTests|FullyQualifiedName~CorporationAdministrationTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~CharacterLogoffTests)&FullyQualifiedName!~CharacterLogoffClearsSessionFieldsBeforeReplyAndAllowsAnotherOwnedPilotOnTheSameConnection&FullyQualifiedName!~SheetReadsRosterProfilesBeforeSelectionAndOtherPilotsAfterSelection
```

Tool and solution restore passed. The solution built with **zero warnings/errors** in **6.78 seconds**.
The final affected selection passed **142 tests**, zero failed/skipped, in **46.38 seconds** command time
(**43 seconds** runner duration), with `xUnit.MaxParallelThreads=4`. Both Python policy suites passed
(**8 catalog**, **9 formatting**, **1.51 seconds** combined). Coverage includes actual Blue routing and loopback
TLS subjects, edit/clear/rejoin/reconnect, old JSON defaults, reopened checkpoints, failed projection/retry,
zero SQL commands for warmed resident MOTD operations, concurrent ordered edits/joins, role revocation,
foreign/NPC edits, malformed calls and Unicode/XML preservation. `Format.ps1 -Check` passed across **2257 files**
in **51.83 seconds**, including style, CSharpier and the 140-character check. Build, affected tests, policies and
format verification took **106.50 seconds** combined, excluding restores and earlier development/baseline runs.
New documentation links, anchor, whitespace/final-newline checks and `git diff --check` passed.
No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Restart the updated server, edit and clear the corporation chat MOTD, then
reconnect a second member and inspect the native text and formatting. Native rendering and input remain unverified.

## Chat idle connection keepalives, November 15, 2026

The user supplied consecutive Docker logs showing pilot 90001835's chat connections ending after
362.40 and 367.39 seconds, each immediately followed by a replacement connection. No delivery-queue
exhaustion or game-session disconnect appears in the supplied excerpt. Existing local chat logs also
record repeated losses approximately six minutes after connection. These are historical observations
of the problem, not acceptance of this change.

Eden disabled its 30-second login deadline after session establishment, but sent no periodic traffic
on an otherwise idle XMPP stream. Build 3662168's `XmppConnection` receives and sends application
traffic without initiating periodic pings; `XmppHandler._handle_ping` answers server pings. An idle
transport expiry is the working explanation for the repeatable interval; the supplied logs do not
identify which socket implementation or network intermediary imposed it. `OperationCanceledException`
alone is not proof of a server timeout: ending the old delivery loop cancels its pending reader too.

Established sessions now send an [XEP-0199 server-to-client ping](https://xmpp.org/extensions/xep-0199.html#server)
every minute, addressed from `eden.chat` to the authenticated full JID with a unique request ID. The
native client replies on the same connection, keeping traffic flowing in both directions. IQ result
and error stanzas are consumed without a reply, including errors carrying the original ping payload.
The session owns and drains the timer task; writes retain the existing serialization and deadline.
The keepalive does not require a timely pong to retain membership or impose a new reconnect timer.

Sources: inert inspection of `xmpp/xmppConnection` and `xmpp/xmpphandler` from the pinned client, plus
execution of the native `_handle_ping` code object with inert attributes and a captured send callback.
The replay used the verified stock build-3662168 archive SHA-256
`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368` and returned the tested IQ-result shape.
[Carbon IO](https://github.com/carbonengine/io/tree/22af74b8eb81863cc9f62f3dc65b263e7dec5ea3)
revision `22af74b8eb81863cc9f62f3dc65b263e7dec5ea3` was consulted for socket/SSL ownership; it provides
low-level transport, not the pinned Python XMPP application heartbeat. The local evejs
`xmppStubServer.js` was compared (SHA-256
`9058203c0dc4253b2edde87df5f45a977ec51d44e08425e58ba18af7308afb65`, no Git metadata); its ready-IQ
handler answers client pings. No reference code was copied. Gameplay context:
[EVE University chat channels](https://wiki.eveuniversity.org/Chat_Channels_and_Mailing_Lists).

**Automated validation.** The exact regression filter was
`FullyQualifiedName=Eden.Protocol.Tests.Chat.XmppChatTests.IdleSessionsExchangeKeepalivesAcrossMultipleReconnectIntervalsWithoutLosingMembership`.
Against the original session code, both cases failed waiting for the first server ping (37.04 seconds
including setup). With the fix, both passed in 6.91 seconds including setup. The TLS integration test
uses the resident world and deterministic clock to advance thirteen idle minutes, checks each unique
ping and acknowledgement handling, then sends a message through the retained Local membership and
checks shutdown. This establishes the heartbeat contract, not the affected live network path.
The first test build needed explicit whole-second conversion for `TestClock`; an intermediate
baseline build referenced the new implementation constant before the test was made independent.
Tool/solution restore passed, and the solution built with zero warnings/errors in 5.26 seconds.
The final combined filter was
`FullyQualifiedName~Eden.Protocol.Tests.Chat|FullyQualifiedName~Eden.Protocol.Tests.Transport.StreamDeadlineTests`:
53 tests passed in 13.35 seconds including runner setup (feature build 1.98 seconds). Both Python policy
suites passed: catalog setup, 8 cases in 1.177 seconds; formatting policy, 9 cases in 0.020 seconds.
Formatting application/verification and diff checks passed. The final build/test/policy/format sequence
took 70.89 seconds. No full .NET suite was run.
After rebasing onto concurrent main commit `269a5698`, the same 53 tests passed again in 9.10 seconds
including runner setup, with a 9.22-second feature build and no warnings/errors.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Rebuild/restart the Docker server with this commit and leave chat idle
for at least fifteen minutes; verify Local/corporation membership and a subsequent message, retaining
connection logs if a reconnect still occurs. No client patch or client-file update is required.

## Corporation owner cache width, November 14, 2026

After diagnostic revision `5922473b` was deployed and the user reopened three clients, native logs captured
`IndexError` in `XmppChatWindow._GetUserEntryNode` and `InitUsers`, through `EveOwners.__getattr__` line 1505
and Carbon `Row.__getattr__` line 32. Membership included the missing pilots; reading their owner names
aborted row construction. The user also reported ships rendered in space but absent from the overview.

`corpRegistry.GetEveOwners` returned three columns: ownerID, ownerName and typeID. Build 3662168's
`CorporationMembersO.__PrimeEveOwners` copies each row and appends `None` for ownerNameID, expecting gender
to already be present. The short reply therefore polluted the five-column owner cache with four values.
Every native owner name lookup reads ownerNameID, producing the captured exception. XMPP's owner metadata
does not replace an already cached owner. This explains why corporation mates could be missing while a
pilot from a different corporation remained visible. Native overview `PrimeDisplayName` calls
`uix.GetSlimItemName`, which reads the same owner name for piloted ships.

The reply now includes saved gender as its fourth field. The resident corporation-name projection carries
gender without materializing full member records, opening connections or issuing warmed SQL queries.
Fresh client processes are required to discard the malformed in-memory owner records.

Reference comparison: the local evejs `corpRegistryRuntime.js` SHA-256 is
`41d691387ff45dce3cf4680da40291557b868f0b3f589234d0eb244b77c4e35c` (no Git metadata). Its owner reply
includes gender and ownerNameID. Eden follows the newer pinned client's four-field input contract because
that client appends ownerNameID itself. No reference implementation was copied. Carbon row access and
the native corporation, chat, guest and overview methods were inspected as inert code from the verified
build-3662168 archive identified below. Expected Local membership includes docked pilots;
see [EVE University](https://wiki.eveuniversity.org/Identifying_war_targets_in_Local).

**Automated validation.** Tool and solution restore passed; the solution built with zero warnings/errors
in 1.70 seconds. The exact native regression passed with the actual handler reply exported into the pinned
Python 2 harness. It executes native corporation priming, cached owner access, chat/guest row construction,
and overview naming/sort keys. Three-field input reproduces the captured IndexError; four-field input
passes. The first harness attempt failed because isolated Python 2 lacks `copy_reg`; direct inert literals
replace the unnecessary pickle dependency. This was a test harness failure, not a production failure.

The final focused run passed 77 tests in 28 seconds (runner reported 29.80 seconds including setup), with
`EDEN_TEST_CLIENT_ROOT=E:\EdenDev\3662168`. Filter:
`FullyQualifiedName~CorporationOwnerNamesTests|FullyQualifiedName~PlayerCorporationTests|FullyQualifiedName~CorporationAdministrationTests|FullyQualifiedName~StationGuestTests|FullyQualifiedName~PresenceListTests|FullyQualifiedName~ConcordOverviewTests|FullyQualifiedName~Eden.Protocol.Tests.Chat`.
The persistence tests cover membership, rename, rollback and reopen; owner reply checks include saved
gender and zero warmed SQL/connection/fitting work. Both Python policy suites passed (8 cases in 1.211
seconds and 9 cases in 0.021 seconds). Formatting application, verification and diff checks passed.
No full .NET suite was run.

**Live acceptance.** Not performed; agent client testing is disabled. The user's diagnostic-session
failure is observed evidence, not acceptance of this correction. Server logs also recorded three chat
connections ending after approximately 366–368 seconds and reconnecting. This cache correction does not
establish the cause or resolution of those connection closures.

**Optional maintainer checks.** After updating the server, fully reopen the clients and compare Local,
station Guests and nearby piloted ships in the overview. Observe chat beyond the previous disconnect
interval and retain the diagnostic logs if it reconnects.

## Presence failure diagnostics, November 14, 2026

The user's fresh-session screenshots still show Local with five members and four rows, a chat reconnect,
and Guests with three members but no rows. Read-only SSH verification found the Docker host running
`0218f7dbc837d1657aff030ae3835dc497ecf286`, including the earlier presence adapters. Its saved world
contains the three selected pilots with valid corporations and ordinary Player roles; none has the
chat-invisibility flag. These observations do not establish which native operation failed.

The local evejs station snapshot and XMPP metadata paths were compared with build 3662168's native
guest panel, owner records, row construction and chat parser. The reference directory has no Git metadata.
Inspected SHA-256 values are `34c675bfafdfc62474a9afa29a673a40dc3ed072c3f2c3806ddd8fccef246f6e`
for `stationService.js` and `9058203c0dc4253b2edde87df5f45a977ec51d44e08425e58ba18af7308afb65`
for `xmppStubServer.js`. No reference implementation was copied. The differences checked did not
reproduce the reported failure. Expected Local membership includes docked pilots;
see [EVE University](https://wiki.eveuniversity.org/Identifying_war_targets_in_Local).

The login adapter now writes bounded diagnostics to `%TEMP%/eden-presence-<process-id>.log`: installation,
member/guest IDs, scroll IDs, and exception types with code locations. It preserves native return values
and exceptions, excludes exception text, frame locals, chat messages and credentials, and tolerates
unwritable output. Each process records at most 128 successful operations and 128 failures, with up to
64 IDs per list and 24 stack frames. A fresh process overwrites a reused PID's file. Reinstalling the
adapter neither wraps methods twice nor resets the diagnostic. Chat lifecycle logs now identify the
pilot, connection, duration, closure category and any exhausted delivery queue in normal host logging.

This is diagnostic coverage, not a claimed fix. A fresh client login against the diagnostic server is
required before the native failure can be collected. Existing processes retain their old adapters.

**Automated validation.** Tool/solution restore and solution build passed (5.27 seconds, zero warnings
or errors). The exact native presence test passed, followed by 69 focused tests in 19.80 seconds with
`EDEN_TEST_CLIENT_ROOT=E:\EdenDev\3662168`. The final filter combined `FullyQualifiedName~` selections
for `Eden.Protocol.Tests.Chat`, `StationGuestTests`, `PresenceListTests`, `ConcordOverviewTests`,
`PilotLoginTests`, `StreamDeadlineTests` and `ServerLogTests`. The pinned native harness checks that diagnostics
retain the original row exception, omit private exception text, tolerate write failures and bound output.
Both Python policy suites passed (8 catalog cases in 1.34 seconds, 9 formatting cases in 0.02 seconds),
and formatting application, verification and diff checks passed. No full regression suite was run.
The first exact `Test-Feature.ps1` invocation was blocked by another active testhost locking its shared
output DLL; subsequent validation uses an isolated artifacts directory without stopping the other run.

**Live acceptance.** Not performed; agent client testing is disabled. Read-only deployed-revision,
server-log and saved-world inspection was performed. No interactive client was launched or controlled.

**Optional maintainer checks.** Reopen the clients after the diagnostic server update, reproduce the
blank list, and retain the per-process presence logs and matching server chat lifecycle lines.

## Chat channel handoffs and queued station signals, November 14, 2026

The user reported continuing chat and station-list differences between pilots after the earlier corrections.
Headless checks found two further gaps in the signed login adapter. A chat roster could yield before entering
`CharacterJoinedChannel`, let `SetChannel` replace the reused Local window, and then insert a source member into
the destination. A station callback queued behind a rebuild could apply an old arrival or departure to the new
controller's list. Serializing only the individual row methods did not establish which channel or station owned
the pending work.

Roster application now holds the window lock across owner priming and every member addition. Ordinary chat
arrivals also hold that lock across their native priming helper; queued admin departures recheck the channel
after acquiring it. Guest callbacks reconcile their character against the current controller instead of trusting
the old signal direction. They recheck the controller and guest identity after a yielding owner lookup, preserve
the search filter, and avoid duplicate rows. These changes use the existing login adapter; restart the updated
server and fully close/relaunch both clients to install it in fresh client processes.

Sources: inert inspection of build **3662168** `XmppChatService`, `XmppChatWindow`, `GuestsPanelController`,
`GuestList`, `GuestsPanel` and `StationSvc` methods, with the executed methods identified below. The verified original archive is
`E:\EdenDev\3662168\.eden-original-code.ccp`, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, with the pinned Python runtime
`1266e119d5db70281831f06049faa2694e658a68d504e0cc5680ec5726ba3aa2`.
[EVE University Local membership](https://wiki.eveuniversity.org/Identifying_war_targets_in_Local) establishes
the expected known-space membership behavior. The local evejs reference's `stationService.js` confirms the
snapshot/delta ledger boundary; `localChannelMove.js` delegates server room handoffs. That reference checkout
has no Git metadata; the inspected station service's SHA-256 is
`34c675bfafdfc62474a9afa29a673a40dc3ed072c3f2c3806ddd8fccef246f6e`. No reference implementation was copied.

**Automated validation.** The exact development filter was
`FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.PresenceListTests.NativePresenceRebuildsPreserveConcurrentArrivalsDeparturesAndRowIndexes`.
The added checks failed with source members leaking into destination Local and with stale station signals
overwriting current membership before the respective corrections. The harness uses native roster/window,
station-cache, guest-list and panel methods, with cooperative tasklets and stubbed rendering/services.
It also covers queued departures across a channel switch, ordinary room arrivals, controller replacement
during owner lookup, unresolved owners, and the previous snapshot/rebuild regressions. An initial invocation
against `E:\Eve` stopped at the pinned-runtime hash guard; subsequent tests use the verified staged original.
Tool/solution restore and solution build passed in **1.85 seconds**, with zero warnings or errors. Filter
`FullyQualifiedName~Eden.Protocol.Tests.Chat|FullyQualifiedName~StationGuestTests|FullyQualifiedName~PresenceListTests|FullyQualifiedName~TranslocationTests|FullyQualifiedName~CharacterLogoffTests|FullyQualifiedName~PilotLoginTests|FullyQualifiedName~ConcordOverviewTests`
passed **116 tests**, zero failed/skipped, in **107.79 seconds**, using four workers and
`EDEN_TEST_CLIENT_ROOT=E:\EdenDev\3662168`. This includes loopback TLS, repeated transitions and multi-pilot guest
notifications. After strengthening the queued-signal harness to execute native `GuestList` mutations and real
callback delivery, the exact presence filter passed again (**1 case**, **1.53 seconds** build plus **2.60 seconds** test command).
Both Python policy suites passed (**8 catalog**, **9 formatting**, **1.58 seconds** combined). Formatting application
and verification (**26.27 seconds**), the new documentation links/anchors and `git diff --check` passed. A broader
index audit encountered existing legacy encodings in `fleets.md`/`industry.md` and the existing bulk-industry
delivery anchor; those unrelated records were left intact. No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled. Native rendering and actual multi-client
presentation remain unverified.

**Optional maintainer checks.** After restarting the server and both clients, compare Local and Guests while
one pilot docks, undocks, changes systems and reconnects; repeat with Guests open on the observing pilot.

## Local presence and station guest snapshots, November 12, 2026

Build 3662168's `xmppchatclient/xmppchatsvc.pyj` handles `/admin` joins as direct window updates. Its
`_UnpackVikingPresence` also primes owner data and records the channel participant role. Human arrivals now use
one-record `/viking` presence for existing observers. Initial joins and simulated-pilot batches continue to send
complete rosters. A `/viking` roster adds entries, so departures still use explicit `/admin` messages.
The signed client adapter serializes roster application with admin updates for the same channel and clears the
participant role on departure. A yielding roster application could previously reinsert a departed pilot.

In `eve/client/script/ui/station/base.pyj`, `StationSvc.GetGuests` clears its cache and yields on the snapshot RPC.
An intervening departure removes nothing from the cleared cache, allowing a row from the pending snapshot to
restore that pilot. The signed adapter replays intervening deltas in order after the snapshot and suppresses the
result if the session moved to a different station during the call. Concurrent readers share the native cache.

The original archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
[EVE University Local membership](https://wiki.eveuniversity.org/Identifying_war_targets_in_Local)

**Automated validation.** The original native methods reproduced both races in the pinned Python runtime.
The exact regressions passed in 3.38 seconds using in-process xUnit after VSTest timed out connecting to its host.
The focused selection passed 82 cases in 24.43 seconds. Loopback socket permissions prevented 17 TLS and
connection cases from reaching their assertions. The passing coverage includes human Local participant
wire data, multi-pilot chat state, station guest transitions and the signed adapter in the pinned runtime.
The exact development selection was `PeerLocalArrivalCarriesNativeParticipantDataAndDepartureUsesExplicitLeave`,
`NativePresenceRebuildsPreserveConcurrentArrivalsDeparturesAndRowIndexes` and
`PortraitBatchAndPublicProfileWorkBeforeSelectionAndAcrossAccountsAfterReopen`.
Tool restore, cached solution restore, build (10.36 seconds, zero warnings or errors), both Python policy
suites (8 and 9 cases), CSharpier and line-width checks passed. NuGet vulnerability data was unavailable
and the formatter's separate .NET style check could not connect to its build-host pipe.

**Live acceptance.** Agent client testing was not performed.

**Optional maintainer checks.** Restart the server and reopen two clients. Join the same system and station on
different accounts, then undock, redock and log off one pilot while checking the other pilot's Local and Guests.

### Missing rows follow-up

The follow-up screenshots show Local with four members and three visible rows, and Guests with two members
and no visible rows. Local's native `SetChannel` can clear the member and row dictionaries while an arrival is
yielding in owner lookup. The adapter now includes the channel switch in the view's lock. After a `/viking`
update it checks actual scroll rows against visible members and rebuilds only on a mismatch.

Station rows require a cached owner profile. The native `Recordset._Prime` remembers missing owners and skips
them on future prime calls. A missing profile can then abort the entire guest rebuild when it reads the name.
The signed adapter retries those IDs through the existing owner RPC and builds rows for the profiles it can
resolve. Incremental arrivals respect the search filter and skip a row already included in a concurrent rebuild.

**Automated validation.** The pinned presence test reproduced the missing-owner guest rebuild failure and the
channel-switch race. It checks cache recovery, duplicate arrivals and Local row reconciliation. In-process xUnit
passed 79 affected cases in 21.22 seconds. After consolidating owner priming into one request, the solution
built in 24.10 seconds with zero warnings or errors and 36 focused cases passed in 8.69 seconds. Both Python
policy suites, CSharpier and the line-width check passed. Socket tests and the formatter's .NET style host remain
blocked by the sandbox.

**Live acceptance.** Agent client testing was not performed.

## Translocation destination Local handoff (November 6, 2026)

After the connection-continuity correction, the user reported that **TR me here** still did not update Local correctly. `ChatWorld.Update` revoked the source Local membership but never joined the replacement. The prior transport and repeated-translocation tests explicitly joined destination Local themselves, masking the missing server operation.

In pinned build **3662168**, `XmppChatService.OnSessionChanged` schedules leaving the old session channels; ordinary Local is not joined there. `_JoinSystemChannels` is part of the login callback, which no longer runs during TR because chat correctly stays connected. The server now transfers an existing Local membership after updating the pilot's authoritative system/category, sending the destination self-presence and `/viking` roster and notifying destination observers. Old-system sends/joins remain rejected. Same-system TR retains its membership, while corporation, private and player channels retain their existing connections and memberships. No save schema, token, certificate or transport format changes are required.

Wormhole and Triglavian joins now receive the same roster envelope, filtered by their existing delayed-presence rules. An empty roster switches the native Local window without disclosing silent pilots. This is necessary because `_HandleXmppPresence` ignores self-presence in delayed Local. `_UnpackVikingPresence` calls `GetOrCreateGroupChatWindow`; native `XmppChatWindow.SetChannel` adopts the destination and clears the old members. A late source-room leave is harmless after the transfer, and a repeated destination join acknowledges/resends the roster without duplicating arrival events to observers. The existing room slot is reused even at the joined-room limit.

Sources: inert inspection of the staged archive at `E:\EdenDev\3662168\tq\code.ccp`, whose SHA-256 was reverified as **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. An automated audit executed the actual pinned `OnSessionChanged`, `_HandleLocalSuppressedSessionChange`, `GetOrCreateGroupChatWindow`, `_UnpackVikingPresence` and `XmppChatWindow.SetChannel` code objects with UI/service dependencies stubbed. Ordinary Local replaced a stale member with the two supplied destination pilots; empty wormhole and Triglavian rosters switched the window and cleared the stale member without revealing another pilot. The first inspection used the separate `E:\Eve` archive; the final contract inspection and audit use the verified staged archive. Consulted [Carbon Blue Marshal.cpp at fcbf0c2](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp); the existing Blue/notification and Destiny adapters remain unchanged.

**Automated validation:** On top of `4d3561a`, tool/solution restore and build passed with zero warnings/errors (**5.38 seconds** combined). Filter `FullyQualifiedName~Eden.Protocol.Tests.Chat|FullyQualifiedName~TranslocationTests|FullyQualifiedName~CharacterLogoffTests|FullyQualifiedName~StationGuestTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, run with `dotnet test --no-build` and `xUnit.MaxParallelThreads=4`, passed **111 tests**, zero failed/skipped, in **24.27 seconds** command time (**22 seconds** reported test duration). Both Python policy suites passed (**3 catalog**, **9 formatting**, **0.55 seconds** combined), and `Format.ps1 -Check` passed across **783 files** in **12.14 seconds**. Required restore/build/test/policy/format checks took **42.35 seconds** combined. Documentation link/anchor/whitespace checks and `git diff --check` passed. Four new gameplay cases cover ordinary/delayed Local, return travel, room-capacity reuse, unchanged-system updates, stale access rejection and retry idempotence. Existing TLS tests now cover ordinary and both delayed categories without a destination join request, and repeated native TR coverage retains docked/space origins and real logoff cleanup. The three initial handoff regressions failed before the gameplay correction. A subsequent development run was interrupted after both TR cases timed out because its corporation-message helper had already consumed the newly automatic roster; moving that helper before immediate travel corrected the harness. The corrected seven-case development selection passed before the final expanded validation. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Rebuild/restart the server and reconnect both pilots, then TR between systems; confirm the Local destination/member list and both observers' arrival/departure lists update without a chat reconnect.

## Translocation chat continuity (November 6, 2026)

The user reported repeated **Connection to chat server lost / Reconnected to chat server** messages and identified **TR me here!** as the trigger. Saved client chat logs corroborated three disconnect/reconnect pairs at **05:14:40**, **05:20:08** and **05:24:51 UTC** on November 6; the host process had remained running. These are user/client-log observations, not agent gameplay acceptance.

`TranslocationHandler` called `PilotUpdateCoordinator.Leave` to cancel old activities before moving the ship. That shared logoff path also disposed `ChatHandler`, removed the selected pilot from `ChatWorld` and queued `ChatEvent.Closed`, deliberately terminating the existing TLS stream. Re-entering the destination then required the client's automatic reconnect. Even a same-system move used this cleanup. The defect was in Eden's pilot lifecycle, rather than the native ready handshake or an idle timeout.

Travel now uses `PrepareTranslocation`, which preserves the selected pilot's chat lease while retaining the existing activity cancellation, checkpoint and monitor-reset behavior. Actual character logoff still disposes chat before performing that cleanup. Existing `ChatHandler.Advance`/`ChatWorld.Update` changes authoritative Local access when the system changes; corporation, private and player memberships remain attached to the same connection. Same-system movement and docking retain Local membership too. No XMPP keepalive, TLS, token, certificate, client-file, database or wire-format change is included.

The regression routes native `/tr me` commands through the real coordinator while a TLS client remains connected. Both docked and in-space origins make six repeated moves covering same-system celestials, docking, cross-system station targets and staged space transfers. Corporation messages are delivered before and after each transfer without reconnecting or rejoining; Local messages work at arrival, and sends to the old system are rejected. Actual logoff emits departures, closes that same connection and removes online chat presence. Existing tests retain multi-pilot roster, travel persistence, activity and logoff coverage. The pinned build-3662168 `XmppChatService.HandleXmppConnectionLost` displays the reported notices; its transport/native readiness contract remains as recorded below.

**Automated validation:** On top of `0aa3cee`, tool/solution restore and build passed with zero warnings/errors. Filter `FullyQualifiedName~Eden.Protocol.Tests.Chat|FullyQualifiedName~TranslocationTests|FullyQualifiedName~CharacterLogoffTests|FullyQualifiedName~StationGuestTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~TackleTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, run with `dotnet test --no-build`, passed **145 tests** with zero failed/skipped in **36 seconds**. Both Python policy suites (**3 catalog**, **9 formatting**), formatting verification (**757 files**), documentation anchor/link/whitespace checks and `git diff --check` passed. Required restore/build/test/policy/format checks took **59.5 seconds** combined. Before the correction, both new docked/in-space cases failed on the first TR with the chat transport closed (**4 seconds** combined). The passing focused correction run completed both cases in **5 seconds**. Intermediate test-harness corrections spaced messages with `TestClock` to respect the existing chat rate limit and drained the normal unavailable-presence notifications before asserting logoff closure. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** After rebuilding/restarting the server and reconnecting once, use TR repeatedly within and between systems; confirm chat shows no reconnect notices, corporation chat continues and Local follows the destination. Native UI behavior remains unverified on this revision.

## Native chat ready-handshake correction (November 5, 2026)

The user still reported empty Local/corporation windows and the first-message cannot-speak dialog after **c29d878**. The running server's protocol DLL was checked and contained the new endpoint/safety handlers; this was not an older build. The previous tests authenticated their socket and initiated channel joins directly, skipping the native client's final readiness condition. The earlier roster/first-send corrections did not close that handshake gap.

In build 3662168, `XmppHandler.process_single_queue_item` sends IQ responses exclusively through `_handle_iq_result`. The session callback `handle_session` sends `<presence><show/></presence>` and sets `state = 'ready'`, but it does not invoke `handle_logged_in`. `handle_response_state_not_ready` switches to the ready response handler and calls that hook only when the **next non-IQ stanza** arrives. `XmppConnection._connectToXmppServer` installs `XmppChatService.HandleXmppLoggedIn` as the callback; that schedules `_JoinSystemChannels` for Local and corporation access. A completed TLS/SASL/bind/session exchange therefore did not establish channel membership by itself.

Eden previously ignored the initial undirected availability presence and sent no further stanza. The native connection could remain authenticated while waiting indefinitely to schedule channel joins. A first outgoing message to an unjoined/placeholder room elicited an error stanza, which finally triggered the login callback and joins while also displaying the misleading moderation/gag dialog. Waiting for an early message to join cannot resolve that startup deadlock.

The protocol session now responds to undirected availability with self-presence whose `from` and `to` identify the authenticated bound resource. That normal presence response advances the native callback before any user message. Supplied sender identity, join IDs and user-data fields are not reflected into the response. Existing token gating, room eligibility, queued-message limits and roster rules remain unchanged. This implements the self-presence delivery described in [RFC 6121 section 4.2.2](https://www.rfc-editor.org/rfc/rfc6121.html#section-4.2.2); it does not add full contact subscriptions or server federation.

The shared TLS test client now waits for this presence before declaring chat ready or submitting channel joins. A new regression connects two silent pilots, observes their Local membership/rosters before any chat body is sent, and then verifies the first message reaches both once with no error. Another case checks that availability replies use the bound pilot/resource despite forged incoming identity or role fields. All chat transport tests now include this readiness requirement.

Sources: inert inspection/execution of the pinned **3662168** `xmpp/xmpphandler`, `xmpp/xmppConnection` and `xmppchatclient/xmppchatsvc`; `code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. The audit executed the actual IQ dispatcher, session callback and not-ready/ready handlers with the native service's login and system-channel routines, with external socket/UI/service dependencies mocked. It reproduced zero joins after the session result, then scheduled Local/corporation joins once after consuming XML emitted by Eden's new availability adapter. Repeated availability did not repeat the login hook. Previously consulted Carbon Blue **fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae** references remain unchanged; no Blue, Destiny or game-session packet change is introduced.

**Automated validation:** tool/solution restore and build passed with zero warnings/errors (1.8 seconds). Filter `FullyQualifiedName~Eden.Protocol.Tests.Chat|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~CharacterLogoffTests|FullyQualifiedName~StationGuest|FullyQualifiedName~Eden.Protocol.Tests.Launcher|FullyQualifiedName~LiveWorldTests`, with `xUnit.MaxParallelThreads=4`, passed **80 cases in 9 seconds**. Both Python policy suites (3 catalog, 9 formatting), formatting verification (676 files) and diff checks passed. No full Eden .NET suite was requested or run. Before the production correction, filter `FullyQualifiedName~SilentPilotsCompleteTheNativeReadyHandshake` failed after **17 seconds** waiting for the missing initial presence on the c29d878 behavior. After adding the response, the initial focused Chat run passed **29 cases in 4 seconds**. The final 80-case run includes the added identity case. An initial audit fixture still used the handler's default no-op login callback; it was corrected to match the callbacks installed by native `_connectToXmppServer` before the passing native audit. The native audit was inert execution, not a launched game or a live-client acceptance run.

**Live acceptance:** Not performed; agent client testing is disabled. The user's screenshots remain evidence for the pre-correction build; updated native UI timing remains unverified.

**Optional maintainer checks:** Rebuild/restart the server and relog both pilots; wait for both Local members without typing; send the first message once from each pilot.

## Chat startup, first send and initial roster correction (November 5, 2026)

User observations after the manifest correction: the first send raised `browserLockdownSvc.GetFlaggedSitesHash`, then a native cannot-speak/moderation dialog. Later sends worked and both pilots eventually appeared. Local initially looked empty, leading to the reported impression that chat connected only after typing. These are user observations, not agent gameplay acceptance.

Endpoint discovery (`XmppChatMgr.Hostname` and `GetDeprecatedPrefsFallback`) is now owned by an account-phase handler, so initialization can discover chat before pilot selection. Credential issuance and room access remain selected-pilot operations. The pinned client's `OnSessionChanged` invokes `HandleLoggingIn` for a non-null character delta, and that schedules `Login` independently of sending. Automated routing checks cover early discovery without creating a chat lease or exposing a token; the normal simulated two-pilot startup joins and receives its roster before sending any message.

The URL-safety helper now implements `browserLockdownSvc.GetFlaggedSitesHash` and `GetFlaggedSitesList`, with strict empty arguments and consistent Python-list/cache semantics. Eden has no configured flagged-site rows, so the list is empty and its version is MD5 of Python `str([])`, **d751713988987e9331980363e24189ce**. The client can initialize its chat URL checks without an unsupported-call popup; this does not introduce an externally maintained URL block list.

Native `SendGroupChat` can finish login and submit a message while `_JoinSystemChannels` is still joining in another tasklet. Previously the missing membership yielded error 403, which `_HandleMessageError` displays as a moderation/gag notice. Gameplay now retains at most **one** validated early message per connection for **five seconds**, only for the pilot's authoritative Local/delayed-Local/corporation room. Joining that room publishes it once, after the acknowledgement and roster. It reserves the normal send-rate budget at queue time. Expiry, explicit leave, disconnect, pilot change or loss of access cancels it. Private/player rooms still require an explicit authorized join; wrong-system sends remain rejected. No database query or message archive is added.

Local join replies now send the correlated self-presence acknowledgement first, followed by a `/viking` presence snapshot containing native owner hints and authoritative user data for every visible member, including silent peers. `_UnpackVikingPresence` populates both the member list and participant roles from these direct child records. Retrying a join resends the snapshot to repair a cleared roster. Subsequent Local peer changes retain the existing `/admin` join/leave format. Other channel types receive their ordinary presence roster after the acknowledgement, with delayed-presence rules preserved.

Blue text in the supplied screenshots matches the pinned client's role coloring. `XmppChatWindow.GetColorKeyForSender` uses the session role for self messages and authoritative member roles for peers. `chat.common.util.get_classification_from_role` classifies the developer account's **QA** flag as Developer before testing GM flags; that classification uses the native blue color. Ordinary Player roles use the normal white fallback. Message bodies are not wrapped in a server-injected color tag, and this fix does not revoke developer/GM privileges to change their presentation.

Sources: inert inspection of build **3662168**, `code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**: `carbonui/control/browser/sites.__PopulateSystemLists`, `xmppchatclient/xmppchatsvc` startup/join/message handlers, `xmppchatwindow.GetColorKeyForSender`, `chat/common/util` and `chat/common/const`. The prior Carbon Blue **fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae** wire references remain unchanged; this milestone changes no Blue codec or Destiny packet format. Native session dispatch in `SessionChangeGPCS`/`basesession.ApplyRemoteAttributeChanges` was also checked; session packet layout is unchanged.

**Automated validation:** tool/solution restore and build passed with zero warnings/errors (1.8 seconds). Filter `FullyQualifiedName~Eden.Protocol.Tests.Chat|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~CharacterLogoffTests|FullyQualifiedName~StationGuest|FullyQualifiedName~Eden.Protocol.Tests.Launcher|FullyQualifiedName~LiveWorldTests`, with four workers, passed **78 cases in 10 seconds**. Both Python policy suites (3 catalog, 9 formatting), formatting verification (676 files) and diff checks passed. Coverage includes discovery/URL-cache replies before selection, authentication gating, Local/corporation first-send races over verified TLS, roster ordering with no prior send, expiry at the exact deadline, one-time delivery/rate accounting and cancellation on leave/disconnect/access changes. Intermediate checks caught two assertions tied to the old roster order and a nullable test-helper return; both were corrected before the passing final run. No full Eden .NET suite was requested or run. An inert audit executed the actual pinned `_UnpackVikingPresence` code against XML emitted by Eden's new roster adapter, confirming both pilot IDs (including a silent pilot), corporation metadata and participant roles. The actual `OnSessionChanged`/`HandleLoggingIn` code also scheduled Login for a character-selection delta without any send. Only these inert functions ran with mocked UI/service dependencies; the game executable was not launched.

**Live acceptance:** Not performed; agent client testing is disabled. Native timing and rendering after this correction remain unverified.

**Optional maintainer checks:** Rebuild/restart the server in Rider and relaunch both pilots; inspect Local membership before either types; send the first message once, then change systems or log off one pilot and inspect both rosters.

## Chat certificate manifest correction (November 5, 2026)

The initial chat milestone appended the server certificate to `root:/bin64/packages/certifi\cacert.pem` without updating the file's manifest entry. The reported native failure was **VerifyManifestFile: Couldn't open manifest file bin:/manifest.dat**. Carbon Blue first verifies `root:/manifest.dat`; if any signature or file hash fails, it retries `bin:/manifest.dat` and displays that second error. A read-only audit of the prepared build found exactly one mismatched file: the modified certifi bundle. Creating a second manifest file would conceal the actual failure rather than repair the signed file set.

Launcher API v1 now accepts optional `LaunchRequest.ChatBundleSha256`. The signer still requires the exact original build-3662168 prefix (length 17,769, SHA-256 `04EB4A00671E7289BF14AAFBEE6849D490678A291DAD0DF333E519913921C631`) and permits only the 32-byte certifi hash at offset **1479** to vary in the signed reply. Its original SHA-256 is `54ABC073292AB1B3EA95361D7E9FBC0FDF3C2B74777F0A4E2B6EC26670F0A453`. The separate `root:/bin64\cacert.pem` entry at offset 3176 and every other entry, directive, timestamp and key flag stay pinned. The final manifest retains the existing server key and RSA signature format.

Individual Play and group launches prepare the prospective bundle in memory, send its exact hash with the canonical prefix, and validate the returned signed manifest against both before file writes or process launch. Repeated account launches reuse identical bundle/manifest bytes. A server that returns the original hash despite advertising chat trust is rejected before changing files or starting a client. Switching signing keys or chat trust while that copy has running clients remains blocked. Reading a previously updated manifest normalizes only the certifi slot before validating the full pinned prefix, allowing repeated launches and migration from the broken chat build. The development ticket helper uses the same signer after prepared-copy/prefix validation and continues without opening the live world.

Sources: Carbon Blue **fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae**, [`manifest.cpp`](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/manifest.cpp) (`UnpackManifest`, `VerifyManifestEntry`, `VerifyManifestFile`) and [`BlueOS.cpp`](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/BlueOS.cpp) (`VerifyManifestAndGatherDirectives`), checked against the pinned client manifest and binary error strings. The original tests covered trust installation and network chat but missed the native manifest check; the correction adds this boundary explicitly.

**Automated validation:** tool/solution restore and build passed with zero warnings/errors (2.7 seconds). Filter `FullyQualifiedName~Eden.Protocol.Tests.Chat|FullyQualifiedName~Eden.Protocol.Tests.Launcher|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~LiveWorldTests`, with four workers, passed **64 cases in 10 seconds**. Both Python policy suites (3 catalog, 9 formatting), formatting verification (673 files) and diff checks passed. Companion launcher build passed with zero warnings/errors (1.5 seconds), with **35 tests passing in 1 second** and formatting verification passing. An intermediate formatter run caught a misplaced import in the certificate test; it was corrected before these final checks. No full Eden .NET suite was requested or run. A headless file audit provisioned an isolated scratch copy through the real CLI helper, verified **219 native file hashes**, the actual RSA signature, unchanged prefix bytes outside the one allowed hash, identical repeated preparation and no world database acquisition. It used the real prepared client's files as read-only inputs and did not launch the game.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Restart the rebuilt server and launcher, then launch two accounts and exchange Local messages. The next corrected launch repairs the prepared copy's manifest automatically; reinstalling the source EVE client is unnecessary for this failure.

## Native chat and multi-pilot Local (November 5, 2026)

Build 3662168's default chat path uses XMPP; the newer public-gateway Local feature defaults off. Eden now hosts the pinned client's **direct TLS on TCP 5222**, SASL PLAIN with single-use credentials, stream restart, resource binding, legacy session establishment, MUC join/leave, group messages, room discovery/information, EVE user-data reads and private invitations. No plaintext listener, shared development password or server federation is enabled.

Gameplay owns typed pilot/room/message records, membership eligibility, message limits, delayed-presence rules and recipient selection. Server owns encrypted sockets, bounded delivery queues and credential issuance. Protocol owns native Blue service replies and explicit XML/JSON adapters. The shared chat state stays in memory; unchanged session advancement performs no chat database query. `ChatHandler` synchronizes selected pilot identity/system/corporation from the authoritative game context on entry and updates, and releases the lease on character logoff or connection-scope disposal.

`chatAuthenticationService.GetAuthenticationToken()` requires a selected pilot. Credentials contain 32 random bytes, expire after one minute, are stored by hash, are consumed once and are bound to both the game lease and selected character. Logoff/reselection invalidates pending credentials. Authenticating a replacement chat connection removes the old connection's memberships. Sender identity, nickname, corporation and role always come from the game lease; supplied stanza `from` values and user-data writes cannot forge them.

`XmppChatMgr.Hostname()` returns the logical realm `eden.chat`; `GetDeprecatedPrefsFallback()` returns the advertised game's host as the network destination. `ResyncSystemChannelAccess()` returns `local_<system>` and `corp_<corporation>` channels. Wormhole/Zarzakh and Pochven use their pinned `wormhole`/`triglavian` categories with delayed presence: silent peers are hidden until they speak. These category mappings use `chatutil.channelnames`, system ID ranges/30100000 and Pochven region 10000070. Normal null-security space retains ordinary Local; blackout and fully suppressed Local are not introduced by this milestone.

Local's native roster has a build-specific quirk: `_HandleXmppPresence` ignores ordinary **other-pilot** Local departure presence. Eden therefore sends Local peer changes as `groupchat` messages from `<room>/admin`, with the `cmd`, `charid` and `userdata` JSON consumed by `_HandleMessageFromAdmin`. Self join acknowledgements retain the original request ID and native MUC presence/status 110. Other room types use ordinary presence. User-data appears at the stanza level, where `_GetPresenceUserData` reads it, with `corpid`, `allianceid`, `warfactionid`, `typeid`, `role` and a JSON owner-row hint. Messages preserve their ID and Unicode/body markup as escaped XML text, echo once to the sender and reach only current authorized room members.

Changing systems removes old Local membership before further sends are accepted; a stale/forged join or send to another system fails. Docked and undocked pilots share the same solar-system room. Corporation rooms continue across system changes. Disconnect, reconnect, logoff, leave and host shutdown release memberships and notify remaining viewers. Recipient queues hold at most 256 deliveries; a stalled receiver disconnects instead of blocking other pilots. Messages are limited to 1,024 characters and three per second per connection, with 20 joined and 20 created rooms per pilot, plus bounded XML size/depth and a 128-connection listener cap. XML DTDs/external entities are rejected.

Private conversations use `CreatePrivateChannel` and stay limited to named participants. Mediated invitations carry the
verified inviter's JID. Private conversation IDs use a random host namespace. The original implementation also used this
namespace for player channels. Later milestones added [saved player channels and moderation](#persistent-player-channels-and-moderation)
and [native chat history](#native-chat-history). Existing client-side logs remain client-owned.

The host keeps its stable chat certificate/private key in `chat-tls.pfx` beside the world database, outside version control. Windows imports its private key with UserKeySet because Schannel rejects ephemeral keys for TLS; the key container is released with the certificate. The launcher API adds optional `ChatCertificatePem` metadata. The companion launcher change appends only the public certificate to the **prepared copy's** `tq/bin64/packages/certifi/cacert.pem` before launch, idempotently preserving the original roots. It neither disables TLS nor installs a system trust root. Older servers without this field retain their existing launch behavior. `--prepare-login` provisions this trust for the isolated development client as well. Rebuild/restart the server and use the rebuilt launcher for this feature; remote hosts must expose TCP 5222 in addition to their existing ports.

References: staged client **3662168**, `code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, inert inspection of `xmpp/xmppConnection`, `xmpphandler`, `xmppchatsvc`, `chatutil`, `chat/common/const`, `globalConfig` and `certifi/core`. The key contracts are `GetAuthenticationToken`, `ResyncSystemChannelAccess`, `_JoinChannelHelper`, `_HandleGroupchat`, `_HandleXmppPresence`, `_HandleMessageFromAdmin`, `_GetPresenceUserData` and the room-info readers. Protocol references are [RFC 6120](https://www.rfc-editor.org/rfc/rfc6120.html), [XEP-0045](https://xmpp.org/extensions/xep-0045.html) and Microsoft's [Schannel ephemeral-key limitation](https://learn.microsoft.com/en-us/dotnet/core/extensions/sslstream-troubleshooting#handshake-failed-with-ephemeral-keys). Existing Blue adapters retain the previously consulted Carbon Blue fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae implementation; no Blue or Destiny format changes.

**Automated validation:** tool/solution restore and build passed with zero warnings/errors (build approximately **2.8 seconds**). Filter `FullyQualifiedName~Eden.Protocol.Tests.Chat|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~CharacterLogoffTests|FullyQualifiedName~StationGuest|FullyQualifiedName~Eden.Protocol.Tests.Launcher`, with `xUnit.MaxParallelThreads=4`: **55 passed** in approximately **9 seconds**. Both Python policy suites (**3 catalog**, **9 formatting**) and formatting verification passed. Companion launcher validation passed **33 tests** in approximately **0.7 seconds**, with build and formatting checks passing. Tests use actual loopback TLS with verified custom-root chains and two/three simulated pilots, not game-window input. They also cover concurrent ordered broadcasts, native Local admin envelopes, private invitations/occupant counts, system/corporation isolation, delayed Local, token expiry/replay/reselection, forged metadata, certificate persistence/trust and bounded XML input. Initial transport checks exposed Schannel's ephemeral-key rejection and a test reply-conversion error; both were corrected before these successful runs. An initial launcher formatting check found one long JSON fixture literal, split before successful validation. No full Eden .NET regression suite was requested or run.

After rebasing onto resident-world commit `4ab8541`, the three-pilot system-transition check runs against both direct-file and resident-world hosting. The combined filter above plus `FullyQualifiedName~LiveWorldTests` passed **67 cases in 10 seconds**, with four workers; build passed with zero warnings/errors in **3.0 seconds**. Both Python policy suites and formatting verification (**671 files**) passed again. The development ticket path retains its original prepared-copy validation before adding chat trust and continues to avoid acquiring the running world.

**Live acceptance:** Not performed; agent client testing is disabled. Native UI rendering, input and chat-window behavior remain unverified.

**Optional maintainer checks:** With two pilots in one system, exchange Local messages and inspect the member count; jump/dock/log off one pilot and inspect both rosters; accept a private invitation and reply across systems.

## Descriptor-backed buddy presence

Pinned build **3662168** `eve/client/script/ui/shared/comtool/onlineStatus.pyj` primes its presence cache with
`GetInitialState().Index('contactID')` at line 83. Login, logoff, and cache-miss handlers at lines 34–67 pass the
indexed cache's `header` directly to `blue.DBRow`. The legacy `Rowset` used a list of column names for that header.
`carbon/common/script/sys/crowset.pyj` lines 81–85 and 129–131 preserve the `blue.DBRowDescriptor` when indexing a
`CRowset`. Eden now returns that container with `contactID` (I4) and `online` (Boolean) descriptor columns,
including when the buddy list is empty. EVE.js **261130.2** `onlineStatusService.js` (SHA-256 prefix `83be1e11eb45`)
uses the same container and descriptor.

Presence is visible for a pair of pilots when both place each other on their buddy lists and neither blocks the other.
Initial rows still include the caller's own buddy list, with `online` false for entries without consent. Direct lookup
and tick notifications apply the same consent check. The selected pilot can read their own online status. A reciprocal
edit, removal or block invalidates the resident buddy-list view before the next poll. The monitor also updates the client
cache when an online buddy enters or leaves the caller's own watchlist. EVE.js `onlineStatusRuntime.js`
(SHA-256 prefix `f0d3658c5fd7`) also requires mutual membership. [EVE University Contacts](https://wiki.eveuniversity.org/Contacts#Adding_Contacts)

Static evidence is from the original archive with SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. REA verified the selected members before inert
Python 2.7 disassembly. Extraction evidence IDs are `ev_d59b01a3d91ed22e4b6d52dfac82f65b3d14ea1fbe108c8d8597484e0281a7ad`
for the presence service and `ev_6da974467cc16631242f9d187310d6b008e068c06885417f199146efc6f4e220` for the rowset classes.

## Personal contacts and online status

Build **3662168** inert inspection of `eve/client/script/ui/shared/neocom/addressBook/addressbookService.pyj` confirms `GetContactList()` returns a KeyVal with `addresses` and `blocked` lists. Contact entries expose `contactID`, `relationshipID`, `inWatchlist` and `labelMask`; blocked entries expose `senderID`. `AddContact` and `EditContact` receive `(contactID, standing, watchlist, sendNotification, message)`. Bulk standing changes use `EditContactsRelationshipID(ids, standing)`. Deletion, blocking and unblocking take a list of IDs. `GetLabels()` returns a dictionary keyed by each label's bit value, with `labelID`, `name` and `color`. Label operations are `CreateLabel(name, color)`, `EditLabel(id, name, color)`, `DeleteLabel(id)`, `AssignLabels(ids, mask)` and `RemoveLabels(ids, mask)`. The client updates its own contact/label caches after successful edits, so these operations do not send duplicate cache notifications.

Eden now persists these operations for known local pilots. Offline pilots resolve through `config.GetMultiOwnersEx`, rather than disappearing when outside the caller's visible scene. All mutations derive the owner from the selected session. Standings must be finite and between -10 and 10. Eden bounds batches to 1024 entries and label names to 40 nonblank characters without NUL. Up to 63 labels use positive bits in the signed 64-bit mask. Assignment rejects unknown bits, label deletion clears the bit from all of that pilot's contacts, and reused bits never inherit stale assignments. Duplicate contacts/names, unknown pilots, self-targets, malformed arguments and unsupported notification requests fail with unchanged state. Blocks are independent of contact membership. They persist and suppress watchlist presence; chat/mail enforcement awaits those systems.

World version **41** adds `WorldContact`, `WorldBlockedContact` and `WorldContactLabel`, with pilot foreign keys, composite keys and unique per-pilot label names. Every edit/batch and label-bit cleanup commits in one transaction. Migration from version 40 preserves character settings and initializes empty contact data. Reopening does not reset saved contacts, blocks or labels.

`eve/client/script/ui/shared/comtool/onlineStatus.pyj` primes `GetInitialState().Index('contactID')`, fetches missing entries through `GetOnlineStatus(characterID)`, and consumes `OnContactLoggedOn/Off(characterID)`. This milestone introduced selected-session presence and watchlist polling. The later [buddy presence correction](#descriptor-backed-buddy-presence) records the current visibility policy and reply shape. The existing connection presence registry now retains in-space pilots as well as docked guests, while station lists still filter by station. A primed watchlist receives each observed online/offline transition once on session ticks, with no docking, undocking or ship-switch flicker. Logoff resets the connection's subscription and disconnect removes its presence. Changes shorter than a session tick can be coalesced. At that milestone, sending contact notifications/CSPA, NPC-agent contacts and corporation/alliance contacts remained unavailable; selecting Send Notification failed explicitly and required clearing it before saving. NPC-agent address-book support was added by the later directory milestone below. The later notification-inbox milestone adds personal contact messages; paid CSPA and organization contacts remain pending.

References: unchanged pinned `code.ccp` hash and Carbon Blue revision **fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae** recorded above; the existing rowset, KeyVal and list adapters remain in use. No gameplay Python was executed and no client was launched.

**Automated validation.** Development filter `FullyQualifiedName~Contacts|FullyQualifiedName~OnlineStatusTests|FullyQualifiedName~StationGuestTests|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~CharacterSettings|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **64 tests** in approximately **6 seconds**. Coverage includes typed state, actual Blue replies, rejection/unchanged-state checks, Unicode labels, label-bit limits and reuse, version-40 migration, restart persistence, offline names, blocks, repeated docking/reconnect cycles and logoff. Early development found a test KeyVal-unwrapping issue and a concrete dictionary adapter mismatch, both corrected before the passing run. Final filter `FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~PilotContactsTests|FullyQualifiedName~StationGuestTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~CharacterSettings|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **81 tests** in approximately **7 seconds**. Tool/solution restores, solution build (zero warnings/errors), both Python policy suites (3 catalog and 9 formatting tests), formatting and diff checks passed; final build/test/policy/format checks took approximately **21 seconds** combined. No full .NET suite is authorized or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Add another local pilot with Send Notification cleared, assign a label and reconnect; verify the contact and label remain. With both pilots connected, check watchlist indicators through logoff/reconnect. Native rendering and interaction remain unverified.

## Personal calendar invitation CSPA

Personal event invitations follow the recipient's **Mail & Communications Settings**. The owner sees a charge
confirmation when creating an event with paid invitees or adding paid invitees to an existing event. Same-corporation
members and the recipient's contacts are exempt. An explicit block still rejects the invitation. The amount is
recomputed from the actual additions on approval. Existing invitees, removals, event edits and organization events
have no fee. An unchanged retry of an already applied participant update has no fee.

The event, participant changes and notification feed commit with the wallet debit and CSPA journal. A rejected
or outdated approval leaves the current roster and event details intact. The existing contact-policy table and
wallet ledger carry the durable state.

Pinned build **3662168**, archive SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`,
calls `CSPAChargedAction('CSPACalendarCheck', ...)` around `CreatePersonalEvent` with invitees and
`UpdateEventParticipants` with additions in `eveCalendarsvc.pyj`. Removal-only requests call the manager directly.
The approval uses the same `ContactCostNotApproved` and `approvedCost` contract as personal mail. EVE.js
**261108.1**'s `calendarMgrService.js`, SHA-256 `8a1f814f2efd9cbda7a259056bc78162bd3c1e92a5bab1a2c58b491fff01c807`,
confirms the creation and participant update shapes and the audience notifications.
[EVE University Calendar](https://wiki.eveuniversity.org/Neocom#Calendar) · [EVE University CSPA](https://wiki.eveuniversity.org/EVE_Mail#CONCORD_Spam_Prevention_Act)

**Automated validation.** `NativeCalendarInvitationChargesCommitWithTheEventAndSurviveReopen` and
`NativeParticipantUpdatesChargeOnlyNewInviteesAndKeepRejectedRemovals` passed in 1.07 seconds of combined
case time. They exercise the native quote and approval, insufficient funds, stale fees, an intervening edit,
an idempotent participant retry, removal without charge and checkpoint reopen.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Create an event for a pilot who has set a CSPA fee, approve the dialog and
check the resulting invitation and journal. Add or remove invitees on the saved event.

## Persistent personal calendar

Replaced the always-empty `calendarProxy.GetEventList(month, year)` with saved personal events visible only to their creator and invited local pilots. The native result is a **list of result groups**, each containing native `blue.DBRow` records; a flat event list is incorrect. Event rows preserve `eventID`, `ownerID`, `eventDateTime`, nullable `eventDuration`, Unicode `eventTitle`, `importance`, `isDeleted` and `dateModified`. `GetEventDetails(eventID, ownerID)` returns `creatorID` and Unicode `eventText`. The owner argument is checked against saved ownership and never grants access. Cancelled events remain marked as cancelled in history; they do not become upcoming live events.

Pinned build **3662168** inert inspection covered `eve/client/script/ui/services/eveCalendarsvc.pyj`, `eve/client/script/ui/shared/eveCalendar.pyj`, `eve/client/script/util/eveMisc.pyj` and `appConst`. The creator uses `calendarMgr.CreatePersonalEvent(dateTime, duration, title, description, important, invitees)` and receives a new event ID. `EditPersonalEvent(eventID, oldDateTime, dateTime, duration, title, description, important)`, `UpdateEventParticipants(eventID, add, remove)`, `SendEventResponse(eventID, ownerID, response)` and `DeleteEvent(eventID, ownerID)` return None. Only the creator can edit, change invitations or cancel. A stale old date prevents a competing reschedule from overwriting the first change. Repeated cancellation and unchanged invitation edits are idempotent.

`GetResponsesForCharacter()` returns `eventID`/`status` rows, including the creator's implicit accepted status. `GetResponsesToEvent(eventID, ownerID)` returns invitee `characterID`/`status` rows after the same visibility check. Pinned statuses are **Uninvited 0**, **Deleted 1**, **Declined 2**, **Undecided 3**, **Accepted 4**, **Maybe 5**. New invitees start undecided. Only invitees can submit accepted, declined or tentative replies. Moving an event resets accepted and tentative replies to undecided while preserving declined replies, matching the native `OnEditCalendarEvent` branch; changing text alone preserves replies. Removing a guest revokes event, details, attendee and reply access; re-invitation starts with a new undecided reply. Replies are saved immediately. Native response calls update their own cache; reopening the uncached attendee query reads current replies rather than forcibly closing other event windows.

The server enforces the pinned **40-character title**, **500-character description**, **50 other invitees**, and **12 calendar months ahead** limits. Duration is None or the native selector's **1–24 whole hours**, stored as minutes. Month queries use UTC month boundaries and preserve history from the client's calendar start year **2003**. New/edited events cannot be moved into the past; the current minute is allowed because the native editor uses minute precision. Unknown, duplicate, self and blocked invitations, unauthorized changes, malformed fields, stale dates and invalid response statuses fail without partial writes. This milestone accepted zero `approvedCost` for personal invitations. Paid approvals are covered by [personal calendar invitation CSPA](#personal-calendar-invitation-cspa). Corporation/alliance event permissions, official CCP events and automated structure events were outside this milestone.

Create, edit, cancellation and invitation membership changes commit together with a private, ordered change feed. Connected recipients receive native `OnNewCalendarEvent`, `OnEditCalendarEvent` and `OnRemoveCalendarEvent` argument shapes, including the prior date for a move and the cancelled-versus-uninvited removal flag. A connection starts at its current feed cursor; reconnects fetch saved event state without replaying old notifications. Tick delivery drains at most **256 changes** at a time and continues when a batch remains even if no new write occurs. A process-local revision signal avoids SQLite polling on unchanged idle ticks, and publishes only after commit. Pilot logoff resets the observer. No email, chat message or external calendar is sent.

World version **48** adds `WorldCalendarEvent`, `WorldCalendarParticipant` and `WorldCalendarChange`, with pilot/event foreign keys and event-time, membership and per-recipient feed indexes. Version-47 migration is additive. Calendar rules and immutable commands/results live in Gameplay; Server owns transactional persistence and Protocol owns Blue adapters and notifications. Consulted Carbon Blue **fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae** `Marshal.cpp` tuple/list reductions and `PyRowSet.cpp` `DBRow::_New`/`InitSeq` for the explicit descriptor/value-sequence constructor. Eden's inbound decoder intentionally refuses executable DBRow reductions; tests inspect the outgoing constructor and encode it, then round-trip each inert data cell. No codec allowlist was expanded. No game launch or gameplay Python execution occurred.

**Automated validation.** The 19 focused development cases passed in approximately **4 seconds**. Coverage includes selected-pilot routing, native grouped rows/details/response fields, Unicode and None, private/offline access, calendar bounds and leap-month ranges, invitation limits and blocks, creator authority, reply persistence and reschedule resets, cancellation history, revoked/reinvited access, no-op updates, concurrent stale-date rejection, forced create/edit/invite/cancel/reply rollback, version-47 migration/restart, connected peer notification order, reconnect initialization and delivery beyond one tick batch. Development corrected an enum member name, assertion analyzer requirements and an outbound-constructor test that incorrectly used the inbound reduction decoder. Final filter `FullyQualifiedName~Calendar|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~StationGuestTests|FullyQualifiedName~PilotContactsTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, run with `dotnet test --no-build` and `-- xUnit.MaxParallelThreads=4`: **118 passed**, approximately **15 seconds**. Tool/solution restores, build (zero warnings/errors), both Python suites (3 catalog and 9 formatting tests), formatting and diff checks passed in **34.64 seconds** combined. The pinned archive SHA-256 was rechecked and matches the recorded build. No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Create and open a personal event, invite another pilot, and inspect the participant response after reopening. Observe rescheduling, cancellation and removal in a second client, then reconnect. Native calendar rendering, editor interaction and notification presentation remain unverified.

## Contact notification CSPA

The personal address book respects the recipient's CSPA setting when **Send Notification** is selected on an add
or edit. Quiet changes remain free. Same-corporation senders and the recipient's contacts are exempt from the
fee and the block-unknown setting. An explicit block on either side prevents notification delivery.

Eden checks the current amount and wallet on approval. An updated fee requires fresh approval. The contact, task
progress, notification, wallet debit and CONCORD journal entry commit together. Rejecting a send leaves the latest
standing and watchlist as saved. An add to an existing contact rejects before it can send or charge again.

Pinned build **3662168**, archive SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`,
uses `CSPAChargedAction('CSPAContactNotifyCheck', ...)` for personal `AddContact` and `EditContact` in
`addressbookService.pyj`. The agent and organization contact branches use separate calls. The approval uses the
existing `ContactCostNotApproved` and `approvedCost` wire contract. EVE.js **261108.1**'s `charMgrService.js`,
SHA-256 `82731fcebb67a53a6723f95464a7ffa838bc98c57344fa6c64b0e3a7a90858f1`, confirms the five contact arguments
and notification types **89** and **90**. [EVE University Contacts](https://wiki.eveuniversity.org/Contacts#Adding_Contacts) ·
[EVE University CSPA](https://wiki.eveuniversity.org/EVE_Mail#CONCORD_Spam_Prevention_Act)

**Automated validation.** Both exact resident-world cases passed against `31456b54` with this change applied.
`NativePaidContactAddCommitsNotificationWalletAndProgressOnceAcrossReopen` and
`NativeContactEditRequotesAndPreservesTheLatestStandingOnRejection` took 13.49 seconds of test command time.
They exercise the native quote, insufficient funds, an intervening edit, blocks and exemptions, duplicate-add
rejection, and checkpoint reopen of the fee, contact, task and notification. The build took 42.23 seconds with
zero warnings or errors. The affected `ContactsServiceTests`, `PilotContactsTests`, `InboxServiceTests`,
`Persistence.InboxTests`, `MailContactPolicyTests` and `CalendarContactPolicyTests` passed all 25 cases in
15.73 seconds of test command time.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Add a contact with **Send Notification** enabled, approve a configured CSPA charge,
then inspect the recipient's notification and sender's journal.

## Persistent notification inbox and contact messages

Replaced the always-empty `notificationMgr.GetAllNotifications` route with a private saved inbox. Native history calls use **`GetAllNotifications(fromID=...)`**: pinned `NotificationUIService._NotificationProvider` supplies `lastClearedNotificationId`, so this is an **exclusive newer-than cutoff**, not a request for older pages. None and zero fetch all visible history. Other reads are `GetUnprocessed()` and `GetByGroupID(groupID)`. Replies are lists of explicit KeyVal DTOs with `notificationID`, `typeID`, `senderID`, `receiverID`, Boolean `processed`, FILETIME `created` and typed `data`.

The native write calls `MarkAsProcessed([ids])`, `MarkAllAsProcessed()`, `MarkGroupAsProcessed(groupID)`, `DeleteNotifications([ids])`, `DeleteAllNotifications()` and `DeleteGroupNotifications(groupID)` return None. The pinned selected-ID limit is **100**, from `appConst.notificationsMaxUpdated`; group/all operations are not restricted to that batch size. Each selected batch validates all IDs against the recipient before changing anything. Duplicate owned IDs and repeated read/deletion operations are idempotent. Deletion retains a tombstone, so IDs and delivery cursors do not reset after clearing an inbox. Reads and writes never accept a caller-supplied recipient. Group **0** means unread; contact notifications belong to group **9**. Other valid pinned groups return empty until their gameplay has a producer; unassigned group **13** and malformed IDs are rejected.

The first server producers are the contact form's optional **Send Notification** add/edit actions. `notificationTypeContactAdd` is **89** and `notificationTypeContactEdit` is **90**. Inert inspection of `contactManagementWindow.pyj` establishes the **120-character** single-line message limit. `contactFormatters.pyj` consumes the known `level` and `message` payload. Both history DTOs and live events carry an explicit dictionary with the standing snapshot and Unicode message. Pinned `TryUnYamlNotificationData` only parses string payloads and accepts an already-decoded mapping, so no YAML parser or executable serializer is introduced. Empty messages are valid. Silent add/edit calls still create no notification. NPC agent bookmarks do not emit personal-player notifications.

Contact changes, the contact-added task event and the recipient's notification commit together. A blocked sender/recipient pair, invalid text, failed inbox write, unknown pilot or rejected contact operation leaves all three unchanged. Both existing standing and watchlist flags are retained on a failed edit. The contact remains private to its owner; sending a notification does not add a reciprocal contact. The message is a saved snapshot, so subsequent rating changes do not rewrite earlier notifications. Paid sends are covered by [contact notification CSPA](#contact-notification-cspa).

Connected recipients receive `OnNotificationReceived(notificationID, typeID, senderID, created, data)`. A per-connection observer starts at the current durable ID on pilot selection, resets at logoff and drains at most **256 rows** per tick. Tombstones and already-read rows advance that cursor without being reannounced as unread. A history/unread/group fetch that wins the race with delivery records only its returned IDs, preventing a duplicate push without dropping notifications outside the fetched group. Remaining batches drain without requiring another publication. A process-local revision signal publishes only after a successful contact/notification commit and avoids SQLite polling on unchanged idle ticks. The native read/delete methods update their own client caches, so the server does not send duplicate deletion events. Offline recipients fetch saved history after reconnecting.

Calendar reminders are client-generated type **1050**, as shown by the pinned calendar service and formatter. This milestone does not fabricate server invitation notifications or duplicate those reminders. Other server notification families, paid communication rules and back-office undelete behavior remain separate work. The inbox has no client-authorized create/send endpoint.

World version **49** adds `WorldInboxNotification`, with a recipient foreign key and recipient/ID index. Sender identities and payload snapshots remain audit data; version-48 upgrade is additive. Gameplay owns the immutable notification/query/content models and validation, Server owns persistence inside the existing contact transaction, and Protocol owns the selected handler, native adapters and observer. Inert inspection covered `notificationSvc.pyj`, `notifications/common/notification.pyj`, `notificationconst.pyj`, contact UI/formatters and notification UI history loading. The pinned archive hash was rechecked and matches the value above. Consulted Carbon Blue **fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae** dictionary/Unicode handling in `Marshal.cpp`; existing adapters suffice. No game launch, gameplay Python execution or external message delivery occurred.

**Automated validation.** The focused persistence run passed **11 cases** in approximately **3 seconds**, and the native inbox/contact run passed **6 cases** in approximately **3 seconds**. Coverage includes native DTO/event fields, Unicode and empty messages, selection gating, cutoff direction, processed/unread/group state, private and mixed-ID rejection, repeat operations, message and batch bounds, blocked pairs, silent writes, contact/task/inbox rollback, failed batch/group mutation, competing contact adds, restart/tombstone retention, version-48 migration, fetch-versus-push races and delivery beyond a tick batch. Final filter `FullyQualifiedName~Inbox|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~PilotContactsTests|FullyQualifiedName~AgentDirectory|FullyQualifiedName~TaskTracking|FullyQualifiedName~Calendar|FullyQualifiedName~StationGuestTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, run with `dotnet test --no-build` and `-- xUnit.MaxParallelThreads=4`: **167 passed**, approximately **17 seconds**. Tool/solution restores, build (zero warnings/errors), both Python suites (3 catalog and 9 formatting tests), formatting and diff checks passed in **39.06 seconds** combined. No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Send a contact add/edit message to another pilot and inspect its inbox entry and live indicator. Mark/delete notifications and reconnect to inspect saved state. Native mail-window rendering, message formatting and interaction remain unverified.

## Hosted server notices and open receipts

Administrators can publish an Eden notice to one existing pilot with `POST /api/admin/server-notices`. Use the current
administrator session and the `X-Eden-Admin-Csrf` header. The JSON body has `pilotId`, a caller-generated UUID `requestId`,
a one-line `title` of at most 80 characters and `text` of at most 2,000 characters. Eden stores the operator from the
authenticated session. The protected `GET /api/admin/server-notices/{id}` returns the same saved notice and its first
open acknowledgment timestamp, if present. Both responses carry `Cache-Control: no-store`.

Each pilot can receive ten notices per rolling 24 hours. Within that window, the same pilot and request UUID return the
saved row when the normalized title and text match. Changed content for that UUID is rejected, and deleting a notice
leaves its tombstone available for retry detection. Publication and receipt changes use the resident inbox and survive
checkpoints. Eden publishes the usual inbox revision after the notice commits. A connected recipient receives
`OnNotificationReceived` through the existing bounded observer. Saved history remains available to reconnecting pilots.

Build 3662168 identifies the official-news group as **14** and server-news type as **171**. The native `data` dictionary
carries Unicode `title` and `text` and the numeric `reference_id`. Eden uses system owner **1** and labels the title
as Eden. It escapes user-supplied markup and converts normalized line endings to line breaks for the native text control.
The regular inbox reply and live event carry the same data. The notification center calls
`notificationMgr.LogNotificationInteraction(referenceID)` when the user opens the news card. A positive reference
must resolve to a visible saved notice belonging to the currently selected pilot. Eden records the first acknowledgment
and returns Python None for receipt retries, foreign or missing references and the stock untracked None argument.
Ordinary processed/unread state is independent of the receipt. Pilot replies omit administrative metadata.

Pinned archive SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. Inert member SHA-256 values:

| Member | SHA-256 |
| --- | --- |
| `notifications/client/notificationCenter.pyj` | `734212005c96880dbf33dc00dd3b324d97884b434da8f85649d05e69d74d62f9` |
| `notifications/common/formatters/ccpServerNews.pyj` | `1841ae1ea01be40dd3d1c278265768706f2ec99b91f3e2b51c69ab3769a6f5aa` |
| `eve/client/script/ui/services/mail/notificationSvc.pyj` | `d67ef0136fd3a40049fc84f4cd7ed075e113e7223875227e0988705ad157c7fb` |
| `eve/common/script/util/notificationconst.pyj` | `1dd7c749aca6b2465ca5de39f8e563d78dec8c68b139f4939b7a2be3f2289a98` |

EVE.js **261130.2** `server/src/services/notifications/notificationMgrService.js:175–181` confirms the numeric reference
and delegates to `notificationState.js:806–808`, which returns null without recording. The service and state files have
SHA-256 `2cac4d6c762cbec4d04640fa1dc5f6d887240d153bbbeae30f297f6ef512e04c` and
`9c97fabea60e855efd3f31bbf61aab36ad2875564a8fabef8c93aa4b571dfa10`. EVE University documents server notices and the
player notification workflow. [Server downtime](https://wiki.eveuniversity.org/Server_downtime#Notification),
[EVE Mail](https://wiki.eveuniversity.org/EVE_Mail#Notifications).

**Automated validation.** The exact `ServerNoticeTests.OfficialNoticeWireAndFirstOwnedOpenSurviveCheckpoint` and
`AdministrationTests.ServerNoticePublishingAndReceiptsRequireAdministratorWithBoundedRetry` cases passed in 21.00
seconds after a 14.07-second build with zero warnings or errors. They cover the live event and native group reply, private
delivery, strict request shape, owned and repeated acknowledgment, deleted notices, checkpoint reopen, current
administrator authentication, anti-forgery, no-store responses and publication limits. Affected
`InboxServiceTests`, `Persistence.InboxTests`, `ResidentSocialTests` and the account-feedback, authentication and
password-rotation administration cases passed all 21 cases in 22.11 seconds after a 1.27-second build. These focused
runs used an isolated copy of the prior verified checkpoint with the notice changes applied.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Publish a notice to a private test pilot through the local administrator API, open the
notification card and verify that the receipt retains the first timestamp after reopening it.

## Persistent mailing lists

Replaced the permanent empty `mailingListsMgr.GetJoinedLists` compatibility response with persistent lists. Added `GetInfo`, `Create`, `Join`, `Leave`, `Delete`, `GetMembers`, `KickMembers`, `SetMembersMuted`, `SetMembersOperator`, `SetMembersClear`, `GetSettings`, `SetDefaultAccess`, `SetEntitiesAccess`, `ClearEntityAccess`, `GetWelcomeMail`, `SaveWelcomeMail`, `SendWelcomeMail` and `ClearWelcomeMail`. `mailMgr.SendMail` now accepts one list alongside up to 50 direct recipients, including list-only sends, and `MarkAsReadByList`, `MarkAsUnreadByList` and `MoveToTrashByList` operate on the caller's private copies. This milestone accepted only zero mail cost. See [paid list posts](#paid-mailing-list-posts) and [organization access](#mailing-list-organization-access).

Inert inspection of build **3662168** `mailingListsSvc.pyj`, `evemailingListConfig.pyj`, `mailSvc.pyj`, `appConst.pyj` and Carbon `format.pyj` establishes fields and calls. Create returns a list ID. Join returns a KeyVal with `id`, lookup `name`, `displayName`, `isMuted`, `isOperator` and `isOwner`. Joined lists are keyed by list ID. Members are a dictionary of pilot IDs to role integers **0/1/2/3** for muted/member/operator/owner. Settings contain `defaultAccess`, `defaultMemberAccess`, zero `mailCost` and an entity/access dictionary with **0/1** for blocked/allowed. Welcome reads use an indexable empty/one-row list with Unicode `title` and `body`, matching the fields the editor consumes. The reply's list of KeyVals is inferred from the client. The access editor's legacy `lookupSvc.LookupPCOwners(query, exact)` returns rows with `ownerID`, `ownerName`, `typeID` and `groupID` for name selection in its allow and block controls.

Names have the pinned **60-character** limit. `GetKeyAndNormalize` removes whitespace from lookup keys, selects the suffix after the last backslash, and repeatedly applies uppercase/lowercase folding; display names only collapse repeated identical whitespace. The embedded, readable `MailingListCaseFold.txt` preserves the pinned Python 2.7 **Unicode 5.2** UTF-16 mapping (1,003 changed units), with its historical whitespace set also retained. It was derived using only standard runtime string methods, not by executing client code. This avoids modern Unicode rules changing native lookup keys after reconnect. Tests include case/space/prefix aliases, Greek final sigma, preserved sharp-s/ligature behavior, historical U+180E whitespace and surrogate-pair text. Active keys are unique; deletion retires the original ID/name for old messages while allowing a new active list to claim the same key.

Lists hold at most **3,000 subscribers**, including their owner; member/access updates accept at most **1,000 distinct entries** atomically. The creator becomes the sole immutable owner. Owners and operators can manage members, defaults, welcome text and access; only the owner can delete the list. Ordinary/muted members cannot obtain administrative membership/settings data or promote themselves. Owner removal, muting and demotion reject. Operators may demote themselves, after which further management fails. Kick removes the membership and adds an explicit character block so it cannot immediately be rejoined. Invalid members in a batch, unauthorized targets and invalid access entities roll back the whole operation.

The initial join policy evaluated explicit local-character access before catalog-corporation access, then the list default. A personal allow can override a corporation block. Explicit blocking removes affected current subscribers and retains the owner. Closing public enrollment and changing the default role affect subsequent joins. Muted members continue receiving and cannot post. Ordinary posts retain the existing five-per-minute sender throttle. Direct recipients blocking the sender reject the request. List delivery skips blocked recipients.

Each post validates current membership, send permission and all direct targets in its write transaction, snapshots the eligible subscriber IDs, and writes the immutable mail plus each private mailbox copy and change records together. A direct/list overlap receives one copy. The header and event expose the direct-recipient list and list ID, never the expanded subscriber roster. Native header `toListID` is text, while `OnMailSent` receives the numeric list ID and still has exactly **eight arguments**, preserving the verified arrival fix. List-only received copies have no Inbox bit, and the sender's copy has Sent; both remain addressable through the native list filter. Historical mail survives leaving, kicking and list deletion.

Welcome templates persist per list. First join sends one automatic welcome in the same transaction; idempotent/concurrent duplicate joins cannot send it twice. Save-and-send delivers the template to current members; clear disables future automatic welcomes without erasing existing mail. Automatic messages use the list identity as sender and status bit **32**, which the pinned client resolves through list display-name lookup. Existing body reads still return zlib-compressed UTF-8. Queueing, subscription insertion, welcome/broadcast delivery and change records roll back together on failure.

Initial read/label rules now live in Gameplay and match pinned `OnMailSent`: only a non-received outgoing personal copy starts read. Self-mail and the sender's subscribed list copy start unread, with their native Inbox/Sent labels. The earlier self-mail test assumed every sender copy started read; that expectation was corrected from the inspected callback. Existing saved read flags are preserved.

World version **63** adds `WorldMailingList`, `WorldMailingListMember`, `WorldMailingListAccess`, indexed `WorldMailingListChange` and nullable indexed `WorldMail.ListId`. Version-62 migration preserves personal messages and private state with a null list ID. Scoped event delivery uses `OnMailingListSetOperator`, `OnMailingListSetMuted`, `OnMailingListSetClear`, `OnMailingListLeave` and `OnMailingListDeleted`. Self-demotion receives its role event because the RPC wrapper does not change the native role cache itself. Lists joined in another simultaneous session require a fresh `GetJoinedLists` or reconnect: the pinned service has no external join callback. Role events for unknown cached memberships are withheld to avoid a native missing-key failure. The database and subsequent reads remain authoritative.

Reference: unchanged `code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Consulted [Carbon Blue at fcbf0c2](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp). Existing KeyVal, list, dictionary, bytes and notification adapters suffice; no codec allowlist or transport change. Client code objects were inspected inertly, never executed. Only standard string operations were used to derive the embedded compatibility data, which needs no EVE installation at server runtime.

**Automated validation.** Tool restore (0.22 s), solution restore (0.65 s), and build (1.46 s) passed with zero warnings/errors. The focused filter `FullyQualifiedName~Mail|FullyQualifiedName~CharacterSearch|FullyQualifiedName~Inbox|FullyQualifiedName~Contacts|FullyQualifiedName~Calendar|FullyQualifiedName~CharacterSettings|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~SkillExtractionLifecycleTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~TypedSessionTests|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~PilotCallRouterTests` passed **210/210 cases** in 18.96 s wall time using `-- xUnit.MaxParallelThreads=4`. This includes **39 new mailing-list cases**, the existing compose-default and eight-argument arrival regressions, persisted permissions/reopen coverage, concurrent joins/name claims, transactional failure rollback, actual 3,000-member/1,000-update boundaries, private audience snapshots and native role/welcome/broadcast events. Both Python policy suites passed (3 catalog and 9 formatting cases, 0.51 s combined). Formatting verification passed (591 files, 13.76 s wall time), as did `git diff --check`. The full .NET suite was not requested or run; no live rendering, input or gameplay acceptance was attempted.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Create/join a list and exchange a broadcast between disposable pilots; use roles and allow/block/welcome controls; reconnect and inspect historic list mail, labels and alerts. Native rendering, input and list-cache presentation remain unverified.

### Paid mailing-list posts

Build **3662168** `mailingListsSvc.py` lines 68–79 and 138–139 forward the cost on `Create` and `SetDefaultAccess`.
`evemailingListConfig.py` lines 379–391 and 455–457 show stock access controls for enrollment and role, with the
cost omitted and defaulted to zero. `Join` and the welcome calls are ordinary RPCs. `mailSvc.py` lines 960–966
passes list-only and mixed sends through `CSPAChargedAction`. In `eveMisc.py` lines 90–100, the wrapper displays
`ContactCostNotApproved` with `totalCost` and `totalCostISK` and retries using `approvedCost`.
The pinned `code.ccp` SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
EVE.js **261108.1** `mailState.js` and `mailingListsMgrService.js` persist the cost and return it in settings.
Their SHA-256 prefixes are `82b61a1f917e` and `c1973fa7d32c`.
The build 3662168 SDE `accountingEntryTypes` row **35** identifies the CONCORD Spam Prevention Act journal entry.
[EVE University mail and CSPA](https://wiki.eveuniversity.org/EVE_Mail#CSPA)

Eden applies a flat post charge to the list address, added to any applicable direct-recipient CSPA fees. An owner
or operator can set it through the cost argument, using whole ISK up to the same **1,000,000 ISK** limit as personal
charges. `GetSettings` returns `mailCost` and the EVE.js `cost` alias. Joining, automated welcomes and moderator welcome
broadcasts are free. Personal CSPA fees apply only to pilots explicitly addressed in the send. A pilot addressed directly
and through the list receives one copy.

Each retry checks the current quote. Membership, sender and recipient checks, the wallet balance, CONCORD debits,
mailbox delivery and reply/forward flags share one resident transaction. Each charged destination has a wallet entry
referencing its pilot or mailing-list ID. Version **275** adds `WorldMailingList.MailCostIsk`, with a free-posting
default for existing lists. Settings, wallet entries and delivery survive checkpoint reopen.

**Automated validation.** `NativePaidListMailRequotesAndCommitsOneChargePerDestination` passed in 8.93 seconds after
a zero-warning build. It covers fee changes, direct and list overlap, insufficient funds, role checks, free welcome
messages, wallet history, reply status and checkpoint reopen. `ExistingListsUpgradeWithFreePostingAndPreserveMembership`
passed in the 91-case mail, mailing-list, contact, calendar and fleet invitation charge filter (41.84 seconds).

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Send list mail to a list with a fee configured through `SetDefaultAccess` and inspect
the native approval and wallet journal.

### Mailing-list folders after mail synchronization

Build **3662168** `eve/client/script/ui/services/mail/mailSvc.py` copies `toListID` from synchronized and refetched mail
headers at lines 165 and 196–203. The mailing-list folder compares that value to its numeric list ID at line 543, and
unread counters use the same value as a lookup key. The client also compares the value to the automated sender ID to
display the list name for welcome mail. The original archive bytecode confirms the header reads and the comparisons.
The archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

`mailMgr.SyncMail` and `GetMailHeaders` now return the saved list ID as a Python integer, matching live mail notifications
and EVE.js **261108.1** `server/src/services/mail/mailMgrService.js`, SHA-256 prefix `cf0491958c10`.
`NativeCreateJoinWelcomeAndBroadcastUseTheActualListAndMailWireShapes` round-trips both reads and the live notification.
For headers the client cached before this fix, its built-in **Clear Mail Cache** action fetches the corrected headers
on the next synchronization. [EVE University EVE Mail and cache reference](https://wiki.eveuniversity.org/EVE_Mail)

### Mailing list organization access

The mailing-list Access editor's allow and block controls can search for active player corporations and alliances by name. The pinned build 3662168 archive, SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, defines character, corporation and alliance in `evemailingListConfig.pyj`'s `ALLOWED_GROUP_IDS`. Its `Search` passes `hideNPC=True` to `searchOld.SearchOwners`, which calls `lookupSvc.LookupPCOwners` and filters the returned owner rows by group. The corporation rows use type/group **2/2** and alliance rows use **16159/32**, following the pinned catalog. The existing `SetEntitiesAccess` and `ClearEntityAccess` arguments carry those owner IDs.

The resident world resolves each pilot's current corporation and active alliance during enrollment, management, and ordinary and welcome broadcasts. Eden applies the most specific rule available in order of character, corporation, alliance and list default. The EVE.js `lookupSvcService.js` reference also searches all three groups, and `mailState.js` evaluates all three when admitting subscribers. EVE University documents mailing lists restricted to its members. [EVE University mailing lists](https://wiki.eveuniversity.org/Mailing_Lists)

Adding a block or removing a more specific allow evicts affected subscribers with the existing leave notification in the same commit as the access change. The list owner remains subscribed. A default change only affects subsequent enrollment. An organization membership change takes effect on the next access check and produces no independent mailing-list notification. Rules use the existing saved owner-ID rows and checkpoint with the mailing list.

**Automated validation.** The resident `NativeOrganizationAccessLookupPrecedenceAndEvictionSurviveCheckpoint`
case passed. It verifies native owner search, rule precedence, eviction and the rules after reopening the checkpoint.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer check.** Search for an alliance in the list Access editor, allow its pilots to join a closed list, and block one member corporation.

## Live organization mail and mailbox selection

Build **3662168** `mailSvc.pyj` lines 1396–1433 derive the corporation or alliance label from the sixth
`OnMailSent` argument. Eden had sent None for every delivery even when the saved mailbox copy had an
organization label. Live arrivals now carry the destination for those copies. An outside pilot included as a
direct recipient still receives an Inbox copy. `GetMailHeaders` and `SyncMail` include the saved destination.
EVE.js `mailNotifications.js` also carries the organization field in the native callback.

The same pinned module sends an explicit label mask with `ReplaceLabels` and uses distinct argument shapes
for ID-list, all-mail and label/list-filtered operations. The RPC dispatcher now checks the shape for the
requested operation before applying changes. Omitting a `ReplaceLabels` mask previously cleared the labels.
An explicit zero mask still clears them. [EVE University EVE Mail](https://wiki.eveuniversity.org/EVE_Mail)

The original archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
Regression cases cover the live alliance arrival arguments and label preservation after a missing argument.

## Mail arrival notification arity

After the compose-default correction, the maintainer reported that the recipient received no mail notification. Inert inspection of pinned build **3662168** `eve/client/script/ui/services/mail/mailSvc.pyj` shows `OnMailSent.co_argcount == 9`: **self plus eight arguments**: `messageID`, `senderID`, `sentDate`, `toCharacterIDs`, `toListID`, `toCorpOrAllianceID`, `title` and `statusMask`. `labelMask` and `read` occur later in `co_varnames` because they are locals. Eden incorrectly sent a ninth label-mask argument, which the native callback cannot accept.

Removed that extra wire argument. The client computes Inbox/Sent/group labels itself and, for an unread recipient, calls `OnNewMailReceived`, which applies the user's existing blink/popup settings. No separate invented popup or `OnNewMailReceived` server event is sent. The corrected event retains Unicode title, recipient list, None optional group IDs and the numeric status mask. Private mailbox labels remain persisted and continue to travel through status/synchronization and external label-update events.

Four encoded-byte regressions assert the exact eight-field tuple for unread, read and automated status combinations. The actual two-session delivery regression now also checks callback arity and unread status, alongside recipient/header/body persistence and writer-echo suppression. Before the fix all five selected regressions failed, including the real-delivery assertion of nine arguments instead of eight. These checks validate protocol shape rather than just the existence of a named notification.

References: unchanged pinned archive SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368** and previously consulted [Carbon Blue revision fcbf0c2](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp). Client code objects were inspected inertly, never executed. No codec, schema, runtime-world or mail-preference changes were made.

**Automated validation.** Filter `FullyQualifiedName~Mail|FullyQualifiedName~CharacterSearch|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **77 cases**, including **four new encoded arrival-contract regressions** and the tightened real-delivery case, in approximately **11 seconds**, with `xUnit.MaxParallelThreads=4`. Tool restore, solution restore, solution build (zero warnings/errors), both Python policy suites (3 catalog and 9 formatting tests), formatting verification (582 files, 140-character maximum), documentation checks and `git diff --check` passed. Before the fix the five selected reproductions all failed, including the service-delivery check expecting eight arguments and observing nine. After the fix every ordinary/read/automated payload has the pinned shape, while existing mail defaults, replies, private state, name lookup, body encoding, delivery and echo checks remain green. No full .NET suite or interactive client acceptance was performed. Mailing-list work remains isolated and uncommitted in a separate checkout.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Load the rebuilt server, send a message between the two selected pilots, and inspect the recipient's unread indicator/popup with its normal mail notification settings. The reported missing alert is historical failure evidence; native presentation of this fix remains unverified.

## Mail compose optional source defaults

The maintainer's November 4 screenshot showed **Expected a mail identifier or None** when sending new mail to pilot 2. Inert inspection of build **3662168** `eve/client/script/ui/shared/neocom/evemail.pyj`, class `NewNewMessage`, confirms `default_isForwardedFrom = False` and `default_isReplyTo = False`. These values reach `mailMgr.SendMail` through `mailSvc.SendMail`. Eden's optional-ID adapter accepted None and integer zero but rejected Python False, so its automated requests with None defaults had missed the native failure.

`MailHandler.OptionalId` now maps exactly **None, False and integer zero** to absence. Positive integer source IDs retain ownership checks. True remains invalid and cannot become message ID 1. No protocol reply, persistence, CSPA policy or schema changes are needed. The original native mail fixture now uses the actual False defaults; existing reply/forward cases therefore also exercise a positive source ID with the other source set to False. Nine new cases cover False/None/zero combinations, one ordinary private delivery, no spurious source flags, and True rejection in every optional-ID position without delivery.

Reference: pinned archive SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368** and the [Carbon Blue revision](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp) recorded for the mail milestone remain unchanged. Client code objects were inspected inertly, never executed. No codec change or runtime-world edit was made.

**Automated validation.** Filter `FullyQualifiedName~Mail|FullyQualifiedName~CharacterSearch|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **73 cases**, including **nine new composer-default regressions**, in approximately **nine seconds**, with `xUnit.MaxParallelThreads=4`. Tool restore, solution restore, solution build (zero warnings/errors), both Python policy suites (3 catalog and 9 formatting tests), formatting verification (579 files, 140-character maximum), documentation checks and `git diff --check` passed. The pre-fix regression failed the three False-bearing combinations and passed the six control/rejection cases, reproducing the reported condition. Existing encoded-wire mail tests now use stock False defaults and retain real positive reply/forward sources. No full .NET suite, game launch or interactive client acceptance was performed. The ongoing mailing-list implementation remains isolated in its own checkout and is not part of this fix.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Load the rebuilt server and retry a new message from pilot 1 to pilot 2; inspect delivery, then reply. The screenshot establishes the original live failure, not acceptance of the corrected build.

## Personal mail CSPA

The native **Mail & Communications Settings** panel can charge unknown senders up to **1,000,000 ISK** per message or
accept mail only from known pilots. The default fee is zero. A recipient's own corporation and their personal
contacts are exempt. An explicit block still rejects the message. The policy applies to explicitly addressed
characters, including those listed alongside a group address. Personal calendar invitations and contact notifications
use the same policy. Mailing list and organization audiences, fleet invitations and conversations use their existing rules.

The first send that requires payment returns a native confirmation dialog. Eden recalculates the total and checks
the sender's current wallet on the approved send. A changed fee requires a fresh approval. Delivery, sender wallet
and the CSPA journal entries commit together. One journal entry per charged recipient records the debit to CONCORD.
The policy is character-owned and persists through the resident checkpoint. World schema **231** adds its policy
table, with zero cost for existing characters until they choose a setting.

Inert inspection of build **3662168**, archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, identifies `account.GetDefaultContactCost()`
and `account.SetContactCost(cost)` in `accountsvc.pyj`. The client writes and reads Python None for its block-unknown
setting. `mailSvc.SendMail` passes the request through `eveMisc.CSPAChargedAction`, which consumes the
`ContactCostNotApproved` error values `totalCost` and `totalCostISK` and resends with `approvedCost` when confirmed.
`appConst.refCSPA` identifies journal type **35**. Local EVE.js **261108.1** leaves the contact-cost RPCs as stubs
in `accountService.js`, SHA-256 `f427b0968885c250a05b3c4b0aacf6025c6cf246cf474ce718cbfa13db9d464a`, and confirms
the journal type in `accountingEntryTypes.json`.
[EVE University EVE Mail](https://wiki.eveuniversity.org/EVE_Mail#CONCORD_Spam_Prevention_Act)

**Automated validation.** `NativePaidMailRequotesAndCommitsDeliveryWithTheWalletCharge` and
`BlockUnknownMailExemptsCorporationAndRecipientContactsWhileExplicitBlocksWin` passed in 5.19 seconds of combined
case time. They cover live settings changes between sends, a changed balance between quote and approval, native
mail and journal replies, recipient exemptions and explicit blocks, and checkpoint reopen.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Set a charge on one pilot and send from a pilot outside their corporation and
contact list. Approve the native dialog and inspect the sender's journal and recipient's inbox.

## Mail body recovery and label selection

Pinned build **3662168** `mailSvc.pyj` lines 665–673 treats a `GetBody` reply of Python None as an empty body when
the local header is stale. Eden now supplies that reply for missing or deleted mailbox entries. An inaccessible
message produces the same reply, and its body and read status stay private to its owner. EVE.js **261130.2**
`mailMgrService.js` (`5e06caa8e7c5`) also returns None for an absent body.

`MarkAsReadByLabel`, `MarkAsUnreadByLabel` and `MoveToTrashByLabel` at lines 575, 536 and 497 compare the
bitwise intersection with the entire mask. Eden's shared label selection now requires every requested label,
matching the local header updates for compound masks. EVE.js `mailState.js` (`8548e10b6d19`) corroborates the
all-bit test on all three operations.

REA extraction evidence `ev_8c016587219c4e7c44a27143fd53726a313680c38359714d27828e1af3eea3f3` identifies `mailSvc.pyj`
(`21461d17762b`) in original archive SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
The observations come from inert disassembly. [EVE Mail](https://wiki.eveuniversity.org/EVE_Mail)

`NativeMailBodyLookupReturnsNoneAfterTheHeaderWasDeletedElsewhere` and
`NativeMailboxLabelSelectionRequiresEveryBitInTheMask` passed in the
[Fleet Finder and mail focused validation](fleets.md#fleet-finder-invitations-and-application-feedback).

## Persistent personal EVE Mail

Implemented `mailMgr.SendMail`, `SyncMail`, `GetMailHeaders`, `GetBody`, `GetLabels`, `CreateLabel`, `EditLabel`, `DeleteLabel`, `AssignLabels`, `RemoveLabels`, `ReplaceLabels`, `MarkAsRead`, `MarkAsUnread`, `MarkAllAsRead`, `MarkAllAsUnread`, `MarkAsReadByLabel`, `MarkAsUnreadByLabel`, `MoveToTrash`, `MoveFromTrash`, `MoveAllToTrash`, `MoveAllFromTrash`, `MoveToTrashByLabel`, `DeleteMail` and `EmptyTrash`. Personal mail works for local Eden pilots in station or space. At this milestone, the initializing `mailingListsMgr.GetJoinedLists` returned empty membership and group sends rejected. Mailing-list management and delivery are implemented in the later mailing-list section above. Organization delivery and paid CSPA negotiation remain pending. Current personal mail is free; only absent/zero `approvedCost` is accepted, with no wallet debit or fabricated fee approval.

Inert inspection of pinned build **3662168** `eve/client/script/ui/services/mail/mailSvc.pyj`, `mailingListsSvc.pyj`, `eve/client/script/util/eveMisc.pyj` and `appConst.pyj` establishes the wire contract. `SendMail` carries a recipient list, optional list/organization IDs, Unicode subject/body and optional reply/forward source IDs; it returns a scalar message ID. `SyncMail(firstID, lastID)` returns a KeyVal with mutable-list `newMail`, `oldMail` and `mailStatus` members. New and older headers bracket the client's cached range; current private statuses let the client remove permanently deleted cached headers and fetch missing ones through `GetMailHeaders`. Headers contain `messageID`, `senderID`, `sentDate`, comma-separated `toCharacterIDs`, None list/organization IDs and Unicode `title`. The body response is **zlib-compressed UTF-8 bytes**, matching native `zlib.decompress(...).decode('utf-8')`. The search path was checked against `searchOld.pyj`, `searchUtil.pyj` and `eve/common/script/search/const.pyj`. Character-owned mail settings reuse the already implemented `characterSettings` persistence through `mailSettings`; no separate opaque settings parser was added.

Pinned limits are **50 distinct recipients**, **150 subject characters**, **8,000 plain body characters**, **10,000 tagged body characters**, **40 label-name characters**, **25 custom labels** and **five sends per rolling minute**. Rich text is retained; tag-stripped text and the complete body are checked separately. NUL text, malformed identifiers/masks, unknown recipients, foreign/deleted reply/forward references and recipients blocking the sender reject before any commit. Duplicate recipients reject rather than creating duplicate copies. The exact minute boundary is allowed, and throttle accounting uses durable message rows, so restarts and concurrent sends cannot bypass it. Every recipient is validated together. Replies/forwards mark only the sender's owned source copy; they cannot reveal or modify another pilot's private source message.

The compose recipient field also required the previously missing `search.QuickQuery` route. Added local character-category **2** lookup through `QuickQuery` (flat ID list) and `Query` (category-keyed ID lists), with pinned match modes **0/1/2/3** for partial terms, exact terms, ordered exact phrase and exact name. Matching is case-insensitive, follows token boundaries, and local names have no alternate localized name. Queries are bounded to **100 characters** and **500 results**. Short wildcard terms fall back to exact-term matching; language-specific concise-text heuristics remain outside this local lookup. These routes expose only public local pilot IDs; unknown categories, malformed options and caller-supplied owner filters reject. NPC/corporation/alliance/location search remains pending. The normal typed-recipient mail test resolves a saved pilot name through this native path before sending.

An immutable message stores sender identity, time, subject, body and a typed JSON recipient list. Each participant owns an independent mailbox entry with status flags and label mask. Ordinary sender copies start read with Sent label **2**; recipient copies start unread with Inbox **1**. Self-mail creates one read copy with both labels. Native status bits preserve read/replied/forwarded/trashed **1/2/4/8**. Headers and body reads require the caller's visible copy. Reading, labelling or deleting one participant's copy never changes another participant's state. Permanent deletion requires trash and hides that pilot's copy; it does not erase the shared body from other participants. Bulk operations validate ownership before changing any selected row; all-message and label filters exclude trash, while restoration/empty-trash select only trash.

Custom label IDs are individual bits **16 through 2^28**, independently owned per mailbox. Names are checked case-insensitively for duplicates. System labels cannot be renamed or deleted; organization label bits cannot be assigned to personal messages. Deleting a custom label clears its bit from all of that pilot's entries before the bit can be reused. Label assignment/removal/replacement, message flags, sends and their change records share the same transaction. Forced event insert failures roll back message creation, source flags and all deliveries, not just the final notification.

World version **62** adds `WorldMail`, `WorldMailEntry`, `WorldMailLabel` and indexed `WorldMailChange`. Version-61 upgrade preserves prior skills, assets, queues and wallet state. Historical headers can outlive a sender; participant rows retain pilot ownership. A scoped monitor drains durable changes in bounded **128-row** batches, using a server-created per-connection origin ID to avoid echoing changes that the initiating native client already applies itself. Other connected participants receive `OnMailSent`, `OnMailUpdatedByExternal`, `OnMailTrashed`, `OnMailRestored`, `OnMailDeleted` and `OnLabelsCreatedByExternal` with named wire adapters. A delivery permanently deleted before its next tick cannot revive the header. Offline clients recover through normal synchronization. Native external events support read/label-mask updates and label creation/editing; reply/forward badges and deletion of another session's cached label name may require a mail-cache refresh or reconnect. Saved state and subsequent reads remain authoritative.

Reference: installed `code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, reverified for this milestone. Consulted [Carbon Blue Marshal.cpp at fcbf0c2](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), including inert native object construction. Existing dictionary, list, Unicode, KeyVal and bytes adapters suffice; no codec allowlist or transport change. Client code objects were inspected, never executed.

**Automated validation.** Expanded filter `FullyQualifiedName~Mail|FullyQualifiedName~CharacterSearch|FullyQualifiedName~Inbox|FullyQualifiedName~Contacts|FullyQualifiedName~Calendar|FullyQualifiedName~CharacterSettings|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~SkillExtractionLifecycleTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~TypedSessionTests|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~PilotCallRouterTests` passed **158 cases**, including **58 new mail/search cases**, in approximately **11 seconds** on parent `0bc489f`. After integrating the launcher Omega-registration change, final filter `FullyQualifiedName~Mail|FullyQualifiedName~CharacterSearch|FullyQualifiedName~Eden.Protocol.Tests.Launcher|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **86 cases** in approximately **ten seconds** on parent `64aad60`. Both runs used `xUnit.MaxParallelThreads=4`; TRX files remain under ignored development artifacts. Tool restore, solution restore, solution build (zero warnings/errors), both Python policy suites (3 catalog and 9 formatting tests), formatting verification (578 files, 140-character maximum), documentation checks and `git diff --check` passed. Tests cover all personal bulk actions, sender/recipient/self copies, native name lookup followed by sending, all four matching modes, Unicode and compressed body round trips, private/foreign/deleted reads and source references, reply/forward flags, the 50-recipient boundary, blocked/unknown recipients, malformed/group/owner/cost requests, exact text and minute limits, concurrency, durable throttling, event-failure rollback, 25 label bits and reuse, native events and writer-echo suppression, feed batching/deletion coalescing, reopen and version-61 migration. The extraction migration regression now checks `CurrentVersion` instead of a hardcoded historical version, and remains included in the expanded run. Initial development checks passed 24 cases and exposed a test assumption about outbound Unicode wrappers; the subsequent encoded-wire assertion distinguished native bytes from Unicode correctly, and all 25 then passed. Bulk/boundary cases passed 42 before the final reply/forward cases brought mail coverage to 44; the initial expanded run passed 144 before compose-path inspection identified and resolved missing character lookup. An over-width migration-test SQL string was split before final verification. No full .NET suite, game launch, interactive acceptance or runtime-world modification occurred.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Exchange a rich-text message between disposable local pilots and inspect unread/body rendering; reply or forward and reconnect; exercise labels and trash/restoration through native menus. Native rendering, input, cache presentation and gameplay feel remain unverified.

## Local and station list rebuild races, November 11, 2026

The user reported ordinary-pilot Local counts exceeding visible rows and station Guests showing four members but only
one name, without recovery on reopening. The screenshots establish the reported symptoms; no live client acceptance
was performed. Inert inspection and a deterministic cooperative-tasklet reproduction identify two native list defects
that can produce missing or stale rows independently of the server's membership snapshots.

In build 3662168 `xmppchatclient/xmppchatwindow.pyj`, `InitUsers` (lines 1762–1775) clears the scroll but retains
`userlistNodesByName`. It also iterates `members` while owner lookup can yield. An arrival or departure during that
lookup can change the dictionary during iteration. Retained row indexes can then suppress a later visible insertion.
In `eve/client/script/ui/shared/dockedUI/guests.pyj`, `_update_scroll_content` (lines 323–351) captures guest rows,
allows yielding name/entry work, and finally replaces the scroll. Incremental `_add_guest_to_scroll` and
`_remove_guest_from_scroll` do not invalidate that rebuild: an intervening arrival can be overwritten and a departed
guest can be reinserted. The guest controller maintains its membership/count independently of those rendered rows.

The signed login adapter now uses the client's existing per-view `locks.TempLock` (native default: `RLock`) to serialize
each full rebuild with its incremental arrivals and departures. Local clears its row index before rebuilding it.
Other chat windows and guest panels retain independent locks. No extra membership polling, database work, server
population change or per-arrival full redraw is introduced. Installation is idempotent and reaches regular accounts
through the existing signed login challenge; rebuild/restart the server and fully reopen the client to install it.

Source archive SHA-256: `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
The tested original archive is the staging backup `.eden-original-code.ccp`; the staged mod archive is intentionally
different. The relevant chat, guest and lock modules match the original byte for byte. Native Python runtime SHA-256:
`1266e119d5db70281831f06049faa2694e658a68d504e0cc5680ec5726ba3aa2`.
Gameplay reference: [EVE University Local membership](https://wiki.eveuniversity.org/Identifying_war_targets_in_Local).
The reference evejs release `261108.1`, `server/src/services/station/stationService.js` and
`server/src/services/chat/xmppStubServer.js`, was checked for its guest snapshot and chat-presence boundaries;
it targets an older client and supplies no code for this native UI correction. No Blue, transport or Destiny change
is involved; the existing documented Carbon serialization references remain historical evidence for those unchanged formats.

**Automated validation.** Tool restore, solution restore/build (zero warnings/errors), 120 focused .NET cases with no
skips, both Python policy suites (8 catalog and 9 formatting cases), formatting/width verification across 1,665 files
and diff verification passed in 49.19 seconds. The focused tests reported 23 seconds. The affected filter was
`FullyQualifiedName~PresenceListTests|FullyQualifiedName~ConcordOverviewTests|FullyQualifiedName~CharacterPortraitTests|FullyQualifiedName~PilotLoginTests|FullyQualifiedName~StationGuestTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Chat|FullyQualifiedName~Eden.Protocol.Tests.Hosting`.
The exact first filter was
`FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.PresenceListTests.NativePresenceRebuildsPreserveConcurrentArrivalsDeparturesAndRowIndexes`.
The headless check first reproduces overwritten arrivals, resurrected departures, retained Local row indexes and a
dictionary mutation error in the unmodified native methods. It then evaluates the exact signed adapter in the pinned
Python interpreter and checks three repeated arrival/departure cycles, count/row/index agreement and idempotent
installation. Only extracted method code executes with test UI, owner lookup and cooperative lock doubles; native
rendering and the game's complete scheduler are outside this test. Initial fixture setup rejected modified archives
and exposed missing test-double fields/builtins and Python 2 method-identity semantics; these were corrected before
the passing exact test. No full .NET regression suite was requested or run.

After integrating main's coarse-simulation update at `41c569ba`, the same required restore/build/test/policy/format
sequence passed in 57.42 seconds, with zero build warnings/errors. The filter above plus
`|FullyQualifiedName~CapsuleerMaintenanceTests` passed **125 cases with no skips** (25 seconds reported test duration),
including the high-density real-world Local/station membership check. Both Python suites and formatting passed again.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** After updating the server and reopening the client, compare Local names/counts and
station Guests through arrivals/departures; reopen each list once during busy traffic. Native timing and rendering
remain unverified.

## Station guests, November 4, 2026

The user's screenshot showed two pilots at the same station, each seeing only themselves under Guests. The compatibility handler returned a hard-coded singleton containing the requesting pilot, and no station presence notifications existed.

Build 3662168's `eve/client/script/ui/station/base.pyj`, lines 122–141, caches `station.GetGuests()` until the station changes. Its response is a Python list of `(characterID, corporationID, allianceID, warFactionID)` tuples. Both `OnCharNowInStation(rec)` and `OnCharNoLongerInStation(rec)` accept one such tuple. `eve/client/script/ui/shared/dockedUI/guests.pyj`, lines 222–229, consumes the same arrival/departure events for the displayed list. Alliance and faction remain None for Eden's current pilots. The inspected `code.ccp` SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. These service contracts come from the pinned client; [Carbon Blue Marshal.cpp at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) remains the consulted list/tuple serialization reference. No codec or transport change is required.

`SharedStationGuests` now holds immutable, connected-pilot contacts under a lock, scoped by exact station ID. `StationGuestHandler` publishes selected docked pilots, returns a deterministic list including self, and compares snapshots on the existing one-second session updates. Idle docked sessions keep that update loop active even without training or flight. Arrivals and departures use named notifications with the native tuple shape. A GetGuests refresh also resets its notification baseline, preventing duplicate arrival events. Station changes reset the observer baseline; same-station ship changes retain membership. Other-station, in-space, offline and character-selection pilots are excluded. Guest names and corporation tickers resolve through the existing account compatibility calls. Presence is transient, with removal on character logoff, dependency-scope disposal, and session termination including read/write failures; reconnect rebuilds it without a world schema change.

**Automated validation.** Tool/solution restore and Debug build passed with zero warnings/errors (2.30 seconds). All 97 focused .NET tests passed (13.62 seconds command time, 12 seconds reported test duration), including six new regression cases. Both Python policy suites passed (3 catalog setup and 9 formatting cases), and `Format.ps1 -Check` passed across 405 files with the 140-character policy (9.26 seconds combined policy/format command time). Regressions cover the initial two-pilot list, offline/other-station/in-space exclusion, owner/ticker replies, exact list/tuple bytes, idle observer updates across three docking cycles, native notification envelopes, no duplicate events, ship refresh, logoff/reselection, disconnect/reconnect, malformed calls, selection gating and read/write failure cleanup. No full .NET regression run was requested or performed. The focused filter was:

```powershell
dotnet test --no-build --filter 'FullyQualifiedName~Eden.Protocol.Tests.Docking|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~Eden.Protocol.Tests.Flight.FlightSessionTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~Eden.Protocol.Tests.Combat.ShipSafetyTests'
```

**Live acceptance.** Not performed; agent client testing is disabled. The screenshot establishes the original defect; native rendering and list refresh remain unverified.

**Optional maintainer checks.** Restart the updated server and reconnect both pilots at the same station; confirm both guest names/counts, then undock/redock or log off one pilot while watching the other's Guests panel.

### Native request metadata correction, November 4, 2026

The user subsequently reported **Guests [0]** in both clients after the first fix. The original 97-test validation omitted native MachoNet metadata, so it did not establish compatibility of the real request. Build 3662168's `carbon/common/script/net/ServiceCallGPCS.pyj`, `RemoteServiceCallWithoutTheStars`, lines 282–307, adds `machoVersion=1` to every uncached remote call; cached calls can instead carry their existing version value. The no-argument station handler rejected that transport field as an unexpected service keyword. The separate flatbuffer 501 error visible in the screenshot has not been linked to guest loading and is not treated as evidence of this cause.

The router now removes the reserved `machoVersion` field before account-level or selected-pilot dispatch, including embedded `MachoBindObject` calls. Business keywords remain available and the incoming dictionary is not mutated. Unknown station arguments remain rejected. This also lets the existing strict character-logoff and requested-disconnect handlers receive their intended empty service keyword set. The guest presence registry and notification shapes are unchanged. The source is the pinned archive and SHA-256 recorded above; Blue/transport serialization is unchanged.

A new simulated-session regression using the native metadata failed against `2aeb40a` with a station GetGuests ErrorResponse, then passed with the router correction. It checks both docked pilots and the other pilot's name through encoded replies. All `PilotServicesTests` requests now include the native field by default, and direct/bound router regressions verify that a cached version value is removed while `qty` and the original dictionary remain intact.

**Automated validation.** Tool/solution restore and Release build passed with zero warnings/errors (2.21 seconds). All 100 focused .NET tests passed (15.20 seconds command time, 13 seconds reported test duration), including the new native guest-session regression and two direct/bound metadata cases. Both Python policy suites passed (3 catalog setup and 9 formatting cases), and `Format.ps1 -Check` passed across 405 files (8.94 seconds combined policy/format command time). The intentionally failing one-test reproduction preceded the correction; the later focused pass covers the corrected router and native request fixture. No full .NET regression run was requested or performed. The final filter was:

```powershell
dotnet test --no-build -c Release --filter 'FullyQualifiedName~Eden.Protocol.Tests.Docking|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~Eden.Protocol.Tests.Flight.FlightSessionTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~Eden.Protocol.Tests.Combat.ShipSafetyTests'
```

**Live acceptance.** Not performed; agent client testing is disabled. The user's second screenshot demonstrates the previous implementation's failure, not acceptance of this correction.

**Optional maintainer checks.** Rebuild/restart the server and reconnect both pilots; confirm both guest lists populate and still update on undocking/redocking.

## Simulated-pilot Local roster batches — November 9, 2026

The user reported 19 station guests but only four Local members after selecting 10× station traffic and six gate visitors.
A read-only saved-world check confirmed those population settings were active. This is user-provided evidence for the
pre-correction build, not agent client acceptance.

Inert build-3662168 inspection of `xmppchatclient/xmppchatsvc.pyj` confirms that `_HandleMessageFromAdmin` updates individual
window arrivals/departures, while `_UnpackVikingPresence` also supplies user metadata and the per-channel participant registry.
The pinned `code.ccp` archive has SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
No game module bodies, game executable, renderer or interactive session were launched.

Previously maintenance published simulated pilots individually and never refreshed an already joined Local's complete roster.
Those cached individual updates did not establish a later complete snapshot. Maintenance now publishes its changed pilots in
one chat operation. Gameplay applies the whole membership batch before constructing one shared ordinary-Local roster per
affected room. Each observer receives the existing `/viking` wire format with all visible humans and simulated pilots.
Arrivals use this full snapshot, avoiding a burst of per-pilot join messages; departures retain explicit `/admin` leaves because
the native roster handler adds members rather than clearing absent entries. Unchanged batches produce no chat delivery.
Joining or retrying Local still sends the ordinary initial full roster. Wormhole/Pochven delayed Local remains unchanged.

This uses the existing TLS/XMPP adapter; no Blue or Destiny format changed. Gameplay reference:
[EVE University Local membership](https://wiki.eveuniversity.org/Identifying_war_targets_in_Local), including docked capsuleers
in the same system. Traffic multipliers determine roster provisioning, not how many travelers must remain in one system.

**Automated validation.** The initial exact regression
`FullyQualifiedName=Eden.Protocol.Tests.Chat.ChatWorldTests.SimulatedLocalArrivalIncludesAnAuthoritativeRosterForNativeParticipantState`
failed on the old implementation because no roster was emitted, then passed after the correction. Further cases cover a
1,000-pilot/two-observer batch sharing one roster, unchanged reads, explicit departure, delayed-Local privacy, a sixty-pilot
burst over TLS, reconnect/retry, and high-density real-world station guests matching Local membership.

Tool/solution restore and the solution build passed with zero warnings/errors (5.71 seconds). The final affected run passed
**150 tests**, with no skips, in **60.89 seconds** including runner startup (feature build 2.32 seconds). Both Python policy
suites passed: eight catalog checks in 1.692 seconds and nine formatting checks in 0.028 seconds. Formatting, width and diff
verification passed. An earlier run passed 148 cases and failed two new delayed-Local fixture expectations: those incorrectly
excluded the querying pilot itself. The corrected two-case exact filter and the complete affected filter then passed.
No full .NET regression suite was requested or run.

Final filter:
`FullyQualifiedName~Eden.Protocol.Tests.Chat|FullyQualifiedName~CapsuleerMaintenanceTests|FullyQualifiedName~CapsuleerHaulerTests|FullyQualifiedName~CapsuleerInboundRuntimeTests|FullyQualifiedName~CapsuleerEncounterTests|FullyQualifiedName~CapsuleerPopulationTests|FullyQualifiedName~CapsuleerPopulationSettingsTests|FullyQualifiedName~CapsuleerDeadlineTests|FullyQualifiedName~CapsuleerDefenseFrameTests|FullyQualifiedName~Eden.Protocol.Tests.Administration.AdministrationTests|FullyQualifiedName~AdministrationComponentTests|FullyQualifiedName~WorldSettingsPageTests|FullyQualifiedName~WorldConfigurationTests|FullyQualifiedName~ServerPerformanceTests|FullyQualifiedName~StationGuest`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** After rebuilding/restarting the server, reconnect chat and compare Local against docked guests;
observe one arrival/departure while Local remains open. Native timing and rendering remain unverified.

## Resident mail, inbox and calendar

Mail, mailing lists, contact notifications and personal calendars now use the resident transaction owner.
A send publishes its message, per-pilot mailbox copies and ordered delivery entries together. Joining a
mailing list publishes its membership, feed and optional welcome mail in the same action. Per-pilot mail
and mailing-list cursors are maintained from committed rows so an acknowledged poll skips feed history.
Contact blocks are visible to the next send or invitation. Calendar invitations, edits and cancellations
publish their private change records with the event. The process-local revision advances after commit.

The older local EveJS distribution identifies itself as `261108.1`. Reference checks covered audience
selection and delivery in `mailState.js` (SHA-256 prefix `82B61A1F917EC16B`) and event creation and
responses in `calendarRuntimeState.js` (`0F6CDE6AD3340639`). EVE University's calendar reference
documents the use of UTC. [EVE Server Time](https://wiki.eveuniversity.org/EVE_Server_Time)

### Automated validation

The warmed resident fixture verifies same-tick mail and list delivery, acknowledged cursors, rejected
invitations, attendee replies, and zero SQL commands, connection opens and fitting calculations.
A forced calendar-feed failure during checkpoint projection rolls the entire saved image back.
Retrying the same checkpoint preserves the original mail IDs, origins, and calendar responses.
Contact-label renames that exchange two names across several actions also survive one checkpoint.
The file-backed inbox rollback test now checks the tracked adapter's exception type and verifies
that every affected entry keeps its original read and deletion state.

The combined run through `tools/Test-Feature.ps1` passed 236 cases in 91.82 seconds. Tool and solution
restore passed, the solution built in 6.85 seconds with zero warnings or errors, and the Python catalog
and formatting policy suites passed 8 and 9 cases. `tools/Format.ps1 -Check` passed. The run selected
these `FullyQualifiedName~` filters.

```text
WreckTests, CalendarTests, CharacterDeletionTests, InboxTests, MailingListLifecycleTests, MailingListTests,
MailLifecycleTests, MailTests, PilotBookmarksTests, PilotContactsTests, ResidentSocialTests, SharedBookmarksTests,
BookmarkServiceTests, CalendarServiceTests, ContactsServiceTests, InboxServiceTests, MailArrivalContractTests,
MailComposerDefaultsTests, MailingListServiceTests, MailServiceTests, SharedBookmarkServiceTests,
PlanetaryIndustryTests, PlanetaryProtocolTests, PlanetaryRulesTests, PlanetarySkillExtractionTests
```

After incorporating the concurrent AutoMining change, the solution built in 7.93 seconds and 47
affected cases passed in 23.88 seconds. The rerun selected `ResidentSocialTests`,
`SharedBookmarkServiceTests`, `CalendarServiceTests`, `InboxTests`, `PlanetaryIndustryTests`, and `WreckTests`.

### Live acceptance

Not performed. Agent client testing is disabled.

### Optional maintainer checks

None.
## Notepad and shared settings — November 14, 2026

A bounded comparison with evejs found nine missing native calls, now implemented:

| Feature | Calls | Behavior |
| --- | --- | --- |
| Personal notepad | `charMgr.GetOwnerNoteLabels`, `GetOwnerNote`, `AddOwnerNote`, `EditOwnerNote`, `RemoveOwnerNote` | Private entries, titles, rich text, rename without replacing the body, deletion and folder metadata. |
| Overview sharing | `overviewPresetMgr.StoreLinkAndGetID`, `GetStoredPreset` | Immutable profile links readable by other selected pilots. |
| Inventory filters and fleet broadcasts | `sharedSettingsMgr.StoreSettingLinkAndGetID`, `GetStoredSharedSetting` | Immutable shared links with the native setting-type discriminator. |

Existing `charMgr.GetNote`/`SetNote` describe Show Info character notes and remain separate from the notepad.
Notepad ownership comes only from the selected pilot. Reading another pilot's note ID produces an empty native
note result; editing it fails and removing it does nothing. Missing note IDs behave identically. Labels retain
the native `N:` and `S:` prefixes. The client stores folder metadata in ordinary hidden note rows, split into
6,000-character chunks; the server preserves these without interpreting the client folder encoding. Titles
allow the native 80 characters plus their two-character prefix. A two-argument rename or explicit None body
preserves the previous text; an empty string clears it.

Shared settings arrive as inert dictionaries. The wire adapter writes a YAML-compatible list of key/value
pairs for the native `safe_load`/`GetDictFromList` path. Nested numeric dictionary keys, sequences, Unicode,
booleans, None and finite numbers retain their meanings. Class instances and unsupported values are rejected.
Eden bounds profiles to 256 KiB UTF-8, 20,000 nodes and 32 nesting levels. The server never loads YAML or executes
settings. Keys contain the saved ID and SHA-256 payload digest, plus kind 2 for inventory filters or 3 for fleet
broadcast settings. Exact repeated payloads of the same kind reuse a key. Editing a profile creates a new link;
old links remain valid. Reads require the complete matching key and return None when it does not match.

World schema 156 adds separate notepad and shared-setting tables. Notes follow pilot deletion through the
existing cascade; shared profiles are public link targets independent of the creator's lifetime. Both tables
participate in resident transactions and checkpoint capture, including sequence allocation, immutable captured
generations and failed-projection retry. No Blue codec, transport or Destiny implementation was changed.

### Reference evidence

The local evejs distribution identifies itself as **261108.1**, targeting client **3396210**, and contains no
Git metadata. Its package declares AGPL-3.0-only. It was used to identify service gaps; Eden's C# implementation
was authored against the pinned client's observable contracts and existing Eden abstractions. File fingerprints:

| Local evejs source | SHA-256 |
| --- | --- |
| `server/src/services/character/charMgrService.js` | `82731FCEBB67A53A6723F95464A7FFA838BC98C57344FA6C64B0E3A7A90858F1` |
| `server/src/services/character/characterNoteState.js` | `E39C0669C4E66B8F1B2E994660C300FC03D87DA934F09947B6E15F60C40CA39B` |
| `server/src/services/overview/overviewPresetMgrService.js` | `9C90E387CA9FFE5FB6794E0FFD60974231A6EE728AA2ED6F748AB9350E0CAC75` |
| `server/src/services/settings/sharedSettingsMgrService.js` | `DD32CC2036B17D95365314D76232AAEC7C530EB2910288C8B4D63EE2FB4153A7` |

Build **3662168** `code.ccp` was inspected as inert Python bytecode with xdis 6.3.0. Relevant modules are
`eve/client/script/ui/shared/neocom/notepad.py`, `eve/client/script/parklife/overview/presetservice.py`,
`eve/client/script/ui/control/eveEditPlainText.py`, `eve/client/script/ui/shared/inventory/filterSvc.py`,
`sharedSettings/util.py`, `sharedSettings/constants.py`, and the overview/shared-setting link parsers.
The untouched `.eden-original-code.ccp` archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
All eight inspected modules match the staged build-3662168 archive byte-for-byte. No game modules were executed. [EVE University's overview-sharing guide](https://wiki.eveuniversity.org/Overview_settings#Saving_and_sharing_your_Overview_Profile)
describes dragging shared profile links into text fields and retaining them in the notepad.

This closes the listed calls, not the entire evejs comparison backlog. The older generated RPC inventory is
historical evidence and is not a current count of missing handlers.

### Automated validation

Tool and solution restore passed. The final solution build completed in **7.60 seconds**, with zero
warnings/errors. The combined affected run passed **69 tests**, no skips, in **22.82 seconds** including runner
startup (incremental feature build **1.36 seconds**). Both Python policy suites passed: **8 catalog checks** in
**0.964 seconds** and **9 formatting checks** in **0.014 seconds**. Formatting and diff verification passed.
No full .NET regression suite was requested or run.

The initial exact filter was
`FullyQualifiedName=Eden.Protocol.Tests.Persistence.PersonalSettingsTests.NotepadRenameFoldersPrivacyAndDeletionSurviveReopen`
(1 pass; build 32.02 seconds, tests 8.10 seconds). The first shared-link protocol run failed three test
assertions that incorrectly expected decoded Blue byte strings to be CLR strings; using the existing text
adapter corrected the assertions. The subsequent new-feature run passed all 14 cases in 9.28 seconds.
An initial formatter run also reported two over-width SQL lines; both were split before final validation.

Final filter:

```text
FullyQualifiedName~PersonalSettingsTests|FullyQualifiedName~PersonalSettingsServiceTests|FullyQualifiedName~PilotNotesTests|FullyQualifiedName~PilotNotesServiceTests|FullyQualifiedName~CharacterDeletionTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~WorldInitializationTests|FullyQualifiedName~ResidentSocialTests|FullyQualifiedName~DockedServicesTests
```

Coverage includes native rowset/list/KeyVal shapes, selection gating, malformed calls, private notes for
characters sharing one account, partial rename and explicit clearing, rich text and Unicode, folder chunk
limits, shared-link key matching, deduplication, immutable earlier links, reopen and schema upgrade. Resident
coverage verifies immediate reads, zero warmed SQL commands/connections/fitting calculations, immutable
checkpoint capture, injected projection failure with complete rollback, successful retry, deletion and IDs
that are not reused after deletion. Native UI rendering and application are not established by these tests.

### Live acceptance

Not performed; agent client testing is disabled. Native rendering, drag/drop and client-side profile application
remain unverified.

### Optional maintainer checks

- Create, rename and reopen a note inside a notepad folder after a server restart.
- Drag an overview profile into a note and open the link from another pilot.
- Share an inventory filter and fleet broadcast settings, then load them from another pilot.
