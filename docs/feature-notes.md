# Feature implementation notes

[Documentation index](README.md) / [Protocol records](protocol.md)

## Gameplay overview

- **Flight and combat.** Fit a ship, join a fleet, take agent missions, and fight NPCs or other pilots. The Incursion journal
  shows stored, paid and forfeited loyalty points.
  [Fitting and modules](#fitting-weapons-and-modules) · [Supported missions](missions.md) ·
  [Sansha Incursion LP journal](protocol/incursions.md#incursion-loyalty-point-journal)
- **Exploration.** Scan and hack data and relic sites, follow mapped wormhole statics into Thera and shattered space, and run
  high-class Sleeper and Drifter encounters, seeded Abyssal pockets, and rotating Proving Grounds events.
  [Scanning and hacking](protocol/information.md) · [Wormholes](protocol/wormholes.md#mapped-statics-and-high-class-escalations) ·
  [Abyssal Deadspace](protocol/abyssal.md) · [QA NPC spawn report](protocol/abyssal.md#qa-npc-spawn-report) ·
  [QA Abyssal geometry authoring](protocol/abyssal.md#qa-abyssal-geometry-authoring)
  During enabled Warpath seasons, pilots can visit the Saisio memorial and complete an authenticated observation.
  [Warpath landmark observation](protocol/agency.md#warpath-landmark-observation)
- **Industry and trade.** Mine resources, operate planetary colonies and moon refineries, run blueprint and production jobs,
  and trade under the world's market preset. [Industry](#mining-industry-and-economy) · [Planetary industry](protocol/planetary.md)
  Planetary colonies use shared, regenerating resource deposits and reusable native templates. Corporations can deploy,
  defend and transfer customs offices, set tariffs by standing, and collect the resulting fees. Legacy starbase operators
  can run corporate Antimatter Charge S jobs and set the ammunition array's tax.
  [Legacy Ammunition Assembly Array](protocol/industry.md#legacy-ammunition-assembly-array)
- **Fleets and territory.** Form fleets, manage corporations and alliances, deploy Upwell structures, and contest sovereignty.
  [Fleets](#cooperative-fleets) · [Corporations](corporations.md) · [Structures](protocol/structures.md) · [Sovereignty](protocol/sovereignty.md)
- **Faction Warfare.** Enlist a pilot, corporation or alliance. Run militia missions, earn ranks and LP, capture complexes and
  battlefields, and contest infrastructure hubs in both warzones. Use empire shipcasters to travel from your militia's
  headquarters to active warzone beacons. Militia bots can contest several reachable Frontlines at once, with up to two pilots
  from each faction per front. New established worlds enable these patrols. The map shows recent militia ship losses.
  [Faction Warfare](protocol/faction-warfare.md#dynamic-faction-warfare-patrols) ·
  [Empire shipcasters](protocol/faction-warfare.md#empire-warzone-shipcaster-travel) ·
  [Faction Warfare map kills](protocol/navigation.md#faction-warfare-map-kills)
- **Simulated capsuleers.** Encounter pilots that mine, haul, fight, explore and salvage. On established worlds, eligible
  bots buy and fit separate PvP ships. The server funds bot refits by default. Corporate pilots can take paid production work,
  replace lost ships, fund first sovereignty claims, haul reagents for configured hub upgrades and use combat fleets
  to support paid attacks on rival hubs.
  Stranded pilots can travel to a stocked trade hub for a replacement fit. Haulers can detour around remembered threats
  on the way to a stocked hub.
  Recent PvP losses raise local replacement targets and can delay offensive launches. Bot work continues with nobody
  logged in by default. Background preparation rotates available slots between nullsec, lowsec and highsec, starting
  frontier crews near each other. Lowsec and nullsec gangs can cross a regional border to raid or defend. Pilots from
  highsec can buy a combat fit and fly to lowsec when a nullsec hunt is out of reach. Hunters
  use regional reports and directional scanning. Loaded freight can turn back after a fresh warning about the next gate.
  Ratters can reload from cargo during a fight and respond to hostile pilots who prevent them from warping.
  [Trade hub refits](protocol/capsuleers.md#trade-hub-replacement-trips) ·
  [Replacement after pod loss](protocol/capsuleers.md#replacement-after-pod-loss-and-market-affordability) ·
  [Earned replacements on the Standard market](protocol/capsuleers.md#earned-replacements-on-the-standard-market) ·
  [Replacement quotes and paid PvP pacing](protocol/capsuleers.md#replacement-supplier-quotes-and-paid-pvp-pacing) ·
  [Bot work selection and purchase costs](protocol/capsuleers.md#bot-work-selection-and-purchase-costs) ·
  [Ratter reloads and hostile tackle](protocol/capsuleers.md#ratter-reloads-and-hostile-tackle) ·
  [Nullsec scouting](protocol/capsuleers.md#nullsec-scouting-and-freight-warnings) · [Activity-funded PvP](protocol/capsuleers.md#activity-funded-pvp-ships) ·
  [Border patrols and regional combat](protocol/capsuleers.md#lowsec-and-nullsec-border-patrols) ·
  [Independent expeditions](capsuleer-population.md#independent-lowsec-and-nullsec-expeditions) ·
  [Capsuleer encounters](capsuleer-population.md) · [Population settings](world-configuration.md#autonomous-population) ·
  [First claims](protocol/sovereignty.md#autonomous-first-claims) · [Rival sovereignty](protocol/sovereignty.md#bot-attacks-on-rival-sovereignty) ·
  [Raid combat support](protocol/sovereignty.md#combat-support-for-blocked-sovereignty-raids) ·
  [Regional reagent supply](protocol/sovereignty.md#regional-stock-for-sovereignty-reagents) ·
  [Post-campaign claims](protocol/sovereignty.md#bot-claims-after-a-campaign-victory) ·
  [Population inspector](capsuleer-population.md#inspecting-bots-and-organizations)

The linked protocol records contain scope, source revisions and validation for individual milestones.

## Contents

- [Accounts, profiles and skills](#accounts-profiles-and-skills)
- [Chat, mail and social features](#chat-mail-and-social-features)
- [Cooperative fleets](#cooperative-fleets)
- [Player corporations](#player-corporations)
- [Travel and navigation](#travel-and-navigation)
- [Player Upwell structures](#player-upwell-structures)
- [Inventory, ships and holds](#inventory-ships-and-holds)
- [Contracts and direct trade](#contracts-and-direct-trade)
- [Mining, industry and economy](#mining-industry-and-economy)
- [Combat and NPC populations](#combat-and-npc-populations)
- [Fitting, weapons and modules](#fitting-weapons-and-modules)
- [Protocol coverage](#protocol-coverage)

## Accounts, profiles and skills

The separate [Avalonia desktop launcher](https://github.com/CJ-SPT/Eden-Launcher) supports account registration and local/remote launching through API v1. New standard and developer accounts receive Omega clone status by default. See [launcher hosting](launcher.md) for server configuration, existing account passwords and developer invitations. The default launcher API address is `http://127.0.0.1:26002`.

The launcher API lets signed-in players inspect their account, change their password, list launcher sessions, and sign out
selected sessions or every session. Revocation covers access tokens, refresh tokens and unused game tickets.
[Account management API](launcher.md#account-management-api)

Hosts can assign accounts to concurrent-login groups. Competing sessions in a group require effective Omega on every
participating account. Hosts can also assign a selected pilot the client’s original QA cohorts for bug report context.
[Grouped Alpha login admission](protocol/startup.md#grouped-alpha-login-admission) ·
[Character QA cohorts](protocol/characters.md#character-qa-cohorts)

Docked pilots can save cosmetic and portrait edits. A body resculpt certificate unlocks a full appearance save.
Appearance edits persist across reconnects and checkpoints. The in-game New Eden Store accepts vault PLEX for timed Omega,
additional character training certificates and body resculpt certificates. Omega and paid training slots observe their saved deadlines.
[Character appearance](protocol/characters.md#post-creation-character-appearance) ·
[In-game account offers](protocol/characters.md#in-game-new-eden-store-account-offers) ·
[Timed Omega and Multiple Character Training](protocol/characters.md#timed-omega-and-multiple-character-training)

The native localization QA settings update now accepts its boolean flag before and after character selection and keeps it for the connection. See the [localization compatibility notes](protocol/compatibility.md#localization-qa-wrap-compatibility-november-5-2026).

QA hosts can enable the stock Node Graph Editor to run the mounted Dungeon Variants test graph and MAP Onboarding lesson.
[QA server node graph debugger](protocol/catalog.md#qa-server-node-graph-debugger) ·
[QA map onboarding lesson](protocol/catalog.md#qa-map-onboarding-lesson)

Eden uses the client's language preference at login and accepts changes from the native Language settings.
[Client session language](protocol/startup.md#client-session-language)

Insider's QA menu can read and toggle the connection's Asset Holding QA settings. Its jump-clone command clears the selected
pilot's saved cooldown. Entitlement failure simulation, HyperNet seeding and test-token generation require separate service
work. See the [Insider QA guide](development-client.md#insider-qa-tab).

Character-sheet Combat Log now shows saved NPC kills and player ship losses, with native report details and historical records recovered from existing loss/bounty data. Catalog-driven NPC faction losses now persist their standing values and dated history together with each kill. See the [interaction history notes](protocol/characters.md#character-interaction-history-november-5-2026).

Skill extraction now supports the native client request with atomic skill removal, extractor consumption and Large Skill Injector delivery. It enforces the allocated-SP minimum, docked capsule requirement, Alpha level floors, queued/trained prerequisites and clone/implant restrictions. Receipts, history, restart persistence, concurrent requests and connected-session notifications have automated coverage; native presentation remains unverified. See the [skill extraction notes](protocol/characters.md#persistent-skill-extraction).

Skill injector activation now credits the unallocated-SP pool through the native client. All **five published injector profiles** support their own diminishing/fixed rewards, Mini limits or daily Alpha cooldown, with station-hangar ownership checks. Large/small conversion preserves injector capacity, and native allowance reads now return a number. The historical Absolute augmentor supports three undiminished uses and its expiry/hangover rules. Previews, consumption, training progress, receipts and connected-session updates have automated coverage; native presentation remains unverified. See the [skill injector notes](protocol/characters.md#persistent-skill-injectors).

Cerebral accelerators support native consumption, active-booster reads and expiry-aware training, including offline progress.
All **186 published pure learning profiles** use their pinned slots, durations, age limits and injection deadlines. Combat
boosters use the same inventory and character-sheet workflow and persist their timed modifiers and independently rolled side
effects. Biology and Alchemist hardwirings can extend the captured duration. Catalog flags determine which effects survive
clone changes or capsule destruction. [Cerebral accelerators](protocol/characters.md#persistent-cerebral-accelerators) ·
[Combat boosters and implant modifiers](protocol/characters.md#combat-boosters-and-implant-modifiers)

All **837 published physical-slot implants** use native install, read and unplug calls. An implant belongs to its clone body
and takes effect while that body is active. The pinned hardwirings cover industry times, ore refining, combat, scanning, mining,
drones and booster customization. Implant-set effects enhance eligible implants on the same body. Active implant bonuses
refresh the native Dogma Brain and server calculations. [Implant lifecycle](protocol/characters.md#persistent-learning-implants) ·
[Catalog and runtime coverage](protocol/characters.md#combat-boosters-and-implant-modifiers)

Unallocated skill points now persist and can be applied through native individual-skill, selected-level and queue workflows. All **59** fixed SP reward types from the pinned client can be issued through the redeem queue and credited once to an owned pilot, without creating inventory. Previews preserve saved state; application retains elapsed training, enforces Alpha skill limits, and refreshes the queue and fitted-ship brain. Unallocated points count toward Alpha passive-training limits. Native rendering remains unverified. See the [skill point notes](protocol/characters.md#persistent-unallocated-skill-points).

The account redeem queue supports administrator-issued inventory, fixed SP, currency, and Expert System rewards.
Claiming an Expert System activates it directly on the recipient. Soulbound Multiple Pilot Training certificates open
the account's training-slot dialog. Grants have optional expiry and survive restarts.
Physical rewards support fixed stations and home-station delivery. Grant references prevent duplicate issuance, queue
updates reach connected accounts, and the queue supports trash and reversal of intact redeemed stacks. Other activation
rewards and blueprint metadata remain pending. [Redemption administration](development-client.md#issuing-account-redeem-rewards) ·
[Direct Expert System redemption](protocol/characters.md#direct-expert-system-redemption)

Personal jump clones support installation, naming, destruction and activation at NPC stations, with saved bodies, fees and cooldowns. Installation and activation each cost **900,000 ISK**. Swaps within one station do not start or reset a cooldown. Infomorph skills and Alpha limits apply. The client can leave a docked ship in its hangar before jumping. Learning implants persist with each body. Rorqual and Titan vats can install and receive clones. Pochven NPC clone bays allow installation and local swaps at **+3.00 Triglavian Collective standing**. Upwell Clone Bays support configurable fees, local swaps and remote jumps. [Upwell jump clone bays](protocol/characters.md#upwell-jump-clone-bays) See the [jump-clone notes](protocol/characters.md#persistent-personal-jump-clones), [Pochven rules](protocol/characters.md#pochven-npc-clone-bays) and [mobile jump clones](protocol/capital-logistics.md#mobile-jump-clones).

The agent directory includes all active pinned-catalog agents. Pilots can find agents, save contacts, and accept supported
combat, delivery, trade, mining, Data Center, and Paragon missions. All 100 career agents offer their empire's chain,
including combat, scanning, hacking, and industry lessons. R&D agents support passive research, paid datacore redemption,
and bonus assignments. R&D invitations and storyline offers appear in the Agents group of Notification History.
Mission progress and penalties persist through resident checkpoints. Failing an accepted storyline costs standing with the issuing
faction and factions friendly to it.
[Research and storyline invitations](protocol/agents.md#research-and-storyline-invitation-history--november-29-2026)
[Storyline failure standings](protocol/agents.md#storyline-failure-standings--november-29-2026)
Agent conversations use authored dialogue for offers, progress, and mission outcomes where the catalog supplies it.
[Authored mission dialogue](protocol/agents.md#authored-mission-dialogue--november-29-2026)
Pilots can approach nearby bookmarks for accepted missions, including dungeon entrances and delivery locations.
[Approaching mission bookmarks](protocol/agents.md#approaching-mission-bookmarks)
Accepted ordinary and storyline missions ask for confirmation before you quit at the issuing agent.
[Quit confirmations](protocol/agents.md#quit-confirmation-at-mission-agents--november-29-2026)
Expired offers and accepted mission timeouts appear in the Agents group of Notification History, including while the pilot is offline.
Epic arc agents are exempt.
[Expired offer history](protocol/agents.md#expired-mission-offer-history--november-29-2026) ·
[Accepted mission timeout history](protocol/agents.md#accepted-mission-timeout-history--november-29-2026)
The station Agents tab checks Event agents against the pilot's current mission and Eden's supported assignments.
Fleetmates can open linked offers and accepted missions in Opportunities and see the mission owner's objective progress.
[Fleet mission links](protocol/agents.md#fleet-mission-links-in-opportunities--november-29-2026)
The Scarlet entrance gate opens for the keyholder's fleet for ten seconds after activation.
[Fleet gate windows](protocol/agents.md#fleet-follow-windows-on-keyed-mission-gates--november-29-2026)
Locked acceleration gates tell the pilot which key they need or whether to clear the remaining defenders.
[Native gate denials](protocol/agents.md#native-key-and-defender-gate-denials--november-29-2026)
Mission gates supply the catalog restrictions window for prohibited hulls and identify prohibited fitted modules.
[Gate ship restrictions](protocol/agents.md#mission-gate-ship-restrictions-window--november-29-2026)
[Nine epic arcs](missions.md#epic-arcs) offer branching progression, cross-agent handoffs and a 90-day replay interval.
Eligible starting contacts can deliver the entry offer remotely and indicate when the pilot must visit to accept it.
[Remote Epic Arc entry offers](protocol/agents.md#remote-epic-arc-entry-offers--november-29-2026)
Restarting a completed arc asks for confirmation before the Epic Journal switches to the new run.
[Confirming Epic Arc replays](protocol/agents.md#confirming-epic-arc-replays--november-29-2026)
Supported stages in seven arcs allow remote acceptance or turn-in.
[Epic Arc remote actions](protocol/agents.md#epic-arc-remote-actions--november-29-2026)
Completions in those seven narrative arcs count toward storyline invitations.
[Storyline progress and completion standings](protocol/agents.md#storyline-progress-and-completion-standings--november-29-2026)
Confirming a decline or quit in *Angel Sound* or *Smash and Grab* starts the replay wait across the arc's starting contacts.
[Pirate Epic Arc decline and quit](protocol/agents.md#pirate-epic-arc-decline-and-quit--november-29-2026)
The other five narrative arcs can reoffer a declined entry. A repeat decline within four hours costs agent and corporation standings.
[Repeat entry declines](protocol/agents.md#repeat-epic-arc-entry-declines--november-29-2026)
[Supported missions](missions.md) · [Agent and research records](protocol/agents.md)

Home stations persist independently of ship travel. Set home for free at your current NPC station, at an eligible Upwell
structure where you are docked, or at your school corporation’s headquarters. A rented corporation office can be
selected remotely every 365 days. Joining a different corporation resets that timer for pilots younger than 30 days.
Thera’s NPC stations allow home selection. Enemy militia occupation, other wormhole space and Pochven can block selection
with a reason shown in the Home Station panel. Capsule loss, docked clone self-destruction and redemption use the saved
destination. If an Upwell home is destroyed or finishes unanchoring, the school headquarters becomes the fallback.
[Home stations](protocol/characters.md#upwell-home-stations) ·
[Eligibility and cooldowns](protocol/characters.md#home-station-eligibility-and-native-validation)

Task tracking now retains per-pilot client counters and catalog task completions across restarts. Supported server gameplay records its own progress, and the first-warp camera query reflects actual warp entry. Build 3662168 disables its legacy achievement UI; the newer achievement-reward API reports no rewards because Eden does not issue or persist them. See the [task tracking notes](protocol/characters.md#persistent-task-tracking) and [reward-read contract](protocol/characters.md#unclaimed-achievement-reward-read-november-29-2026).

Character settings support the stock client's read, save and delete calls. Each pilot's opaque text or binary values survive reconnects and server restarts, with the client's 100 KiB value limit. Native settings presentation remains unverified; see the [placeholder route implementation record](protocol/compatibility.md#placeholder-route-implementation-november-4-2026).

Each account has three character slots. Choose **Add Character** to create a pilot in the stock client. New pilots start docked at their school's AIR station with their race's corvette and starting skills. The location panel shows the system, security status, constellation, region, and station.

The Character Sheet opens for Eden Pilot and shows the Jita home station. Each local pilot has a saved account profile, pilot identity, and the starting skills for their race from the pinned catalog. Character selection and the Skill Catalogue show 384,047 SP for fresh seeded Caldari pilots. Buy a physical skillbook, right-click **Inject Skill**, then train it through the existing queue. Injection consumes one book and starts at zero SP; training checks prerequisites and the local Alpha limits. Queue progress, pause and resume survive restarts. See the [character-sheet service roadmap](protocol/characters.md#character-sheet-service-roadmap).

Personal Skill Plans support creating, editing, and deleting plans with ordered skill levels and milestones. Plans and
tracking survive restarts. Each pilot can track a personal or certified plan.
[Persistent personal skill plans](protocol/characters.md#persistent-personal-skill-plans)

Expert Systems can grant temporary levels for operating ships and modules. Rentals and top-ups survive restarts. The
Skill Catalogue shows virtual levels alongside permanent skill training. [Resident Expert Systems](protocol/characters.md#resident-expert-systems)

The admin site's **Progression → Skill training speed** sets the server rate for newly scheduled training after restart. The client uses that rate for new estimates and the saved timeline for scheduled levels. Pilots can pause and resume to apply the active rate to an existing queue while keeping earned progress. See the [skill training speed notes](protocol/characters.md#world-skill-training-speed-november-21-2026).

At the Alpha training cap, the skill queue can show its limit message and save the edited queue paused.
[Alpha skill queue activation errors](protocol/characters.md#alpha-skill-queue-activation-errors)

The Character Sheet's **Attributes** tab now has saved neural attributes and remapping: 99 base points, 17–27 per attribute, one timed remap every 365 days, and two initial bonus remaps. Remapping preserves earned SP and recalculates the remaining training queue. The **Biography** tab supports Unicode text and formatting, saves through the client's autosave call, and retains each pilot's biography across restarts. These additions have automated coverage; native presentation and editing remain unverified. Implants, boosters and clone management remain separate work. See [attributes and biography](protocol/characters.md#character-sheet-attributes-and-biography-november-4-2026).

Pilot **Show Info** has public-profile and corporation replies for another saved pilot, including a pilot on another account who is offline. The response includes saved identity, birth date and Unicode biography. The header supplies the militia field required before tab construction. Decorations includes medals the pilot chose to publish. Automated coverage checks native reply shapes, startup requests and saved-data reads. See [pilot Show Info startup](protocol/characters.md#pilot-show-info-header-and-tab-startup-follow-up-november-4-2026) and [corporation medals](protocol/corporations.md#corporation-medals).

The **Notes** tab reads and saves private notes about local pilots and catalog NPCs. Notes preserve Unicode and formatting up to the native 5,000-character limit, remain separate for each viewing character, and survive server restarts. Clearing a note removes only that character's saved entry. The server upgrades existing saves to schema 64 on startup. Automated coverage checks privacy, persistence and the native calls; editor presentation and close/autosave timing remain unverified. See [private pilot notes](protocol/characters.md#private-pilot-show-info-notes-november-4-2026).

**Log Off** now resets the selected character while retaining the authenticated connection, allowing another owned pilot to be selected. It checkpoints the ship, clears outgoing module/target state and old bindings, and keeps skill training running offline. In-space ships retain timed presence and incoming player tackle; see [persistent aggression](protocol/combat.md#enforced-safety-and-persistent-aggression-november-6-2026). Automated session coverage passes; the native return to character selection remains unverified. See [character logoff](protocol/startup.md#character-logoff-to-selection-november-4-2026).

**Log Off Safely** uses the native 30-second countdown in space. Combat, active ship commands, and targeting can
prevent or interrupt the countdown. Completion removes the ship from space and saves its position for the next login.
[Safe logoff in space](protocol/startup.md#safe-logoff-in-space)

## Chat, mail and social features

Native chat supports multi-pilot Local, organization channels and private conversations over TLS. Local follows the pilot's
system, and delayed Local hides silent peers. The initial join includes the native roster and preserves a first message that
races the system-channel join. The launcher provisions certificate trust in prepared client copies.
[Native chat and Local](protocol/social.md#native-chat-and-multi-pilot-local-november-5-2026)

Player channels keep their names, topics, passwords, access modes and moderation settings across restarts. Owners and
operators can grant access, mute or ban pilots, and manage character, corporation and alliance access. Authorized native
reconnects replay up to 25 recent messages per saved room. Private conversations, fleet chat and delayed Local remain live only.
[Player-owned channels and moderation](protocol/social.md#persistent-player-channels-and-moderation) ·
[Native chat history](protocol/social.md#native-chat-history)

Declined chat invitations clear the inviter's pending request. The client can display whether the invite was rejected or blocked.
[Chat invitation declines](protocol/social.md#chat-invitation-declines)

Open **Help** to join the channel for the session language, or choose **Rookie Help** in the chat channel browser.
[Help and Rookie Help chat](protocol/social.md#help-and-rookie-help-chat)

Mailing lists support native creation, joining, membership and role management, welcome messages and subscriber broadcasts.
Managers can set access rules for characters, corporations and alliances. Delivery snapshots preserve each mailbox's state
and keep subscriber identities private. A configured list fee is included in the sender's CSPA approval and committed with
delivery. Joining and automatic welcome mail are free.
[Mailing-list notes](protocol/social.md#persistent-mailing-lists) ·
[Organization access](protocol/social.md#mailing-list-organization-access) · [Paid list posts](protocol/social.md#paid-mailing-list-posts)

Synchronized mailing-list messages populate their folders and unread counts.
[Mailing-list synchronization](protocol/social.md#mailing-list-folders-after-mail-synchronization)

Mail-arrival events now match the stock client's eight-argument callback. An extra label-mask argument previously caused the recipient callback to be rejected before its native unread/popup handling. See the [arrival-event correction](protocol/social.md#mail-arrival-notification-arity); live popup/blink confirmation remains pending.

New personal mail now accepts the stock compose window's `False` defaults for unused reply/forward IDs. This fixes the reported **Expected a mail identifier or None** rejection when sending to another pilot. See the [compose-default correction](protocol/social.md#mail-compose-optional-source-defaults); live confirmation of the fix remains pending.

Personal EVE Mail supports direct messages, inbox and sent mail, replies and forwards, private labels, and trash recovery.
Pilots can charge for direct mail from unknown senders or block it. Personal contacts and corporation members are exempt from
the charge. The wallet debit and mail delivery commit together. Corporation and alliance broadcasts snapshot their recipients.
[Personal mail](protocol/social.md#persistent-personal-eve-mail) · [Direct mail CSPA](protocol/social.md#personal-mail-cspa)

Corporation directors can restrict corporation-wide mail to Communications Officers and directors.
[Corporation mail restrictions](protocol/corporations.md#corporation-mail-restrictions)

The notification inbox saves contact-add and contact-edit notifications, including the contact form's **Send Notification**
message. Changes that send a notification apply the recipient's contact policy. The contact change, approved charge and inbox
notification commit together. Recipients can read, mark and delete history. Offline recipients retain notifications across restarts.
[Notification inbox](protocol/social.md#persistent-notification-inbox-and-contact-messages) ·
[Contact notification CSPA](protocol/social.md#contact-notification-cspa)

Personal calendar events support up to **50 local invitees**, saved replies, editing, rescheduling and cancellation.
The creator confirms any CSPA fees when adding new invitees. Alliance calendars use current membership and executor
administration. Corporation Communications Officers, directors and CEOs can manage corporation events.
[Personal calendar](protocol/social.md#persistent-personal-calendar) ·
[Calendar invitation CSPA](protocol/social.md#personal-calendar-invitation-cspa) ·
[Corporation events](protocol/social.md#corporation-calendar-events)

Personal contacts support add/edit/delete, standings, blocking and labels for local Eden pilots, including offline pilots. Values survive restarts. Watchlists show online state and receive login/logoff updates without docking flicker. NPC agents can be saved through their native address-book action. Optional add/edit messages reach the recipient's saved notification inbox. Corporation and alliance shared contact books are implemented. Personal standings and labels also accept local player corporation and alliance owners; watchlists, blocking and notification messages remain character-only. Native contact-window presentation is unverified; see the [personal contact implementation notes](protocol/social.md#personal-contacts-and-online-status).

Station Guests lists all connected pilots docked at that station, with live arrival/departure updates for login, docking, undocking, logoff and disconnect. Offline pilots and pilots elsewhere are excluded. Native presentation of this fix remains unverified; see the [station guest protocol notes](protocol/social.md#station-guests-november-4-2026).

## Cooperative fleets

Pilots can create fleets, manage command roles, broadcast, chat, and warp members to supported system objects, bookmarks and
same-system pilots. Commanders can regroup eligible subordinates on grid or use Point, Sphere, Plane, Wall, Arrow and Relative
fleet warp formations. Members can opt out of fleet warp and regroup independently. Fleets support eligible mission reward
and bounty sharing, on-grid loot access, watchlist damage and Command Bursts. [Fleet regroup](protocol/fleets.md#native-fleet-regroup) ·
[Fleet warp formations](protocol/fleets.md#native-fleet-warp-formations) ·
[Cooperative fleet records](protocol/fleets.md)

Fleet commanders can invite multiple pilots to a selected wing or squad in one action. The client reports recipients who
couldn’t be invited and prompts for applicable contact charges. [Fleet group invitations](protocol/fleets.md#fleet-group-invitations)
Individual invitations also honor contact fees and communications blocks. Eligible offline pilots receive the invitation
when they select their character before the two-minute deadline. [Individual fleet invitation CSPA](protocol/fleets.md#individual-fleet-invitation-cspa) ·
[Offline invitations](protocol/fleets.md#offline-fleet-invitations)

Fleet Composition shows hulls, docking status and leadership skills for pilots in the viewer's command scope.
Fleet members can see the fleet's system locations through the map's **My Fleet** filter.
[Fleet composition](protocol/fleets.md#fleet-composition-and-map-locations)

Commanders can move a selection of permitted fleet members into a squad with one drag-and-drop action.
[Fleet group moves](protocol/fleets.md#fleet-group-moves)

Fleet Finder supports corporation, alliance, militia and public adverts, with standings filters and open or approval-based
applications. Fleet bosses can cap the roster and choose a default squad for open applications. Fleets and adverts survive
checkpoints and restart. A two-minute reconnect grace reserves fleet roles and preferences, including when all members log
off. The fleet closes when its last slot expires. Pilots can save hierarchies and settings through Store Fleet Setup and
apply them to a new or existing fleet.
[Fleet persistence and reconnect](protocol/fleets.md#fleet-persistence-and-reconnect) ·
[Saved fleet setups](protocol/fleets.md#saved-fleet-setups) ·
[Fleet recruitment controls](protocol/fleets.md#fleet-recruitment-limits-and-default-squads) ·
[Fleet Finder](protocol/fleets.md#fleet-finder-advert-creation-november-15-2026) ·
[Standing refresh](protocol/fleets.md#fleet-finder-standing-refresh) ·
[Alliance adverts](protocol/alliances.md#shared-tools-and-affiliation-consumers--november-16-2026) ·
[Militia fleet adverts](protocol/faction-warfare.md#organization-enlistment-and-militia-communications--november-20-2026)

## Player corporations

Player corporations support persistent membership, delegated roles and titles, wallets, shared offices and asset reports,
recruitment, shares, dividends, voting and CEO succession. Alliance members can make qualifying EverMark donations to the
executor, and the executor can transfer EverMarks to member corporations.
[Corporation features](corporations.md) · [Alliance EverMark eligibility](protocol/alliances.md#alliance-membership-age-and-evermark-donations)

Corporation Project Managers can create manual and automatic goals, fund ISK rewards, and review member contributions.
Members can deliver eligible items into the Projects hangar and claim earned rewards in Opportunities. Corporations can
also publish freelance jobs with funded rewards, office broadcasts, age and access restrictions, and participant management.
Directors and CEOs can schedule changes to friendly fire and control inbound structure transfers.
[Projects and freelance jobs](protocol/corporations.md#corporation-projects-and-freelance-jobs) ·
[Administration controls](protocol/corporations.md#friendly-fire-and-structure-transfer-preferences)

Corporations can rent offices at eligible Upwell structures. Station Managers can set office fees by access list.
Members use the corporation's shared divisions at the structure, and closing an office moves its contents through
corporate Asset Safety. Upwell office rent renews every 30 days through manual or automatic corporation wallet payments.
[Upwell corporation offices](protocol/corporations.md#upwell-corporation-offices) ·
[Office rental bills](protocol/corporations.md#upwell-office-rental-bills)

NPC station offices also issue 30-day rent bills. Voluntary closure or missed rent impounds the corporation's assets and
frees the slot. Directors can recover the contents by re-renting, pay half the current quote for local pickup, or trash
the impounded assets remotely. The corporation's asset panel lists and searches impounded locations.
[NPC office renewal and impound](protocol/corporations.md#npc-office-renewal-and-impound)

Recent application decisions appear in the recruitment status filters, and eligible recruiters and applicants receive
persistent Corporation inbox notices. [Recruitment filters and notices](protocol/corporations.md#current-recruitment-filters-and-inbox-notices)

Accountants and Junior Accountants can search corporation office assets by category, group, type, and minimum stack
quantity, then open the matching station's inventory. [Corporation office asset search](protocol/corporations.md#corporation-office-asset-search)

The corporation **Assets → Search → Asset Safety** filter locates pending and delivered wraps and shows their names.
The type and quantity filters apply to the wraps themselves. [Corporation Asset Safety search](protocol/corporations.md#corporation-asset-safety-search)

Player corporations and alliances can declare wars from the native Corporation window. Standard wars require structure
ownership on both sides, an eligible high-security War HQ, and 500 million ISK per week. Mutual wars use invitations and
have no fee or HQ requirement. Combat becomes legal after 24 hours and remains legal through the 24-hour cooldown.
Defenders can hire eligible allies, either principal can negotiate surrender, and War Reports show attributed losses and
killmails. [Corporation and alliance wars](protocol/corporations.md#corporation-and-alliance-wars) ·
[Allies, surrender and War Reports](protocol/corporations.md#defender-allies-surrender-and-war-reports) ·
[War report side filters](protocol/corporations.md#war-report-side-filters-and-former-ally-updates)

The Corporation window's **Kill Reports** tab lists capsuleer kills credited to the corporation and losses suffered by
its members at the time of combat. Reports retain their attribution and kill IDs across restarts.
[Corporation Kill Reports](protocol/corporations.md#corporation-kill-reports)

Corporation managers can create and award custom medals from the selected corporation wallet division. Recipients can
publish, hide or discard awards from their Character Sheet. Medal designs, awards and visibility survive restarts.
Award notices reach the recipient's inbox even when the pilot is offline.
[Corporation medals](protocol/corporations.md#corporation-medals) ·
[Medal award notifications](protocol/corporations.md#medal-award-notifications)

## Travel and navigation

Pilots can use the **Q** movement picker to fly sublight toward a point in space.
[Positional flight controls](protocol/navigation.md#positional-flight-controls)

Focused Heavy Interdiction Cruiser scripts prevent combat capitals and Capital Industrial Ships from jumping through
NPC stargates while the effect is active. Freighters, Jump Freighters and subcapitals can still jump under focused tackle.
[Focused interdiction at NPC stargates](protocol/navigation.md#focused-interdiction-at-npc-stargates)

The star map's **Personal → Systems Visited** filter shows each pilot's visit counts and latest timestamps. History starts
when the pilot first selects a character after upgrading and persists across world restarts.
[Personal map visit history](protocol/navigation.md#personal-map-visit-history)

The Star Map's **DED Agents Report** shows Eden's public agent sites with their catalog names and difficulty.
[DED Agents Report](protocol/navigation.md#ded-agents-report)

The **DED Deadspace Report** opens with an empty public directory. Eden's DED encounters use probes and escalations.
[DED Deadspace Report](protocol/navigation.md#ded-deadspace-report)

The Star Map shows the pinned Triglavian Minor Victory, EDENCOM Fortress, and EDENCOM Minor Victory systems.
The client also uses those lists for route avoidance and gate warnings.
[Victory systems](protocol/navigation.md#triglavian-and-edencom-victory-systems)

The Agency and scanner list hosted Homefront Traffic Stop, Pirate Open Outpost Raid and Ice Heist sites.
Pochven has two hosted Incipient Drone Swarms. The Agency ore directory shows sovereignty prospecting deposits,
with a five-jump count around the pilot.
[Hosted activities](protocol/agency.md#hosted-public-activities) · [Sovereignty ore discovery](protocol/agency.md#sovereignty-ore-discovery)

The corporation **Asset Safety** map filter shows pending and delivered wrap locations for authorized members.
[Corporation Asset Safety map](protocol/navigation.md#corporation-asset-safety-map)

The agent map filter uses the selected pilot's saved NPC standings. The corporation map filter shows online members of the
pilot's player corporation in known space. [Personal map filters](protocol/navigation.md#personal-agent-and-corporation-map-filters)

Developer accounts can use **GM / WM Extras → TR me here!** on known solar systems, NPC stations and standard static celestials. Travel preserves the active hull, fittings, cargo, wallet and medical home. Cross-system space destinations use a three-tick native jump transition to hand off the camera and input controls; a docked departure first undocks and loads its source ballpark. Same-system moves keep the current flight connection and stream nearby contacts as the ship relocates. Station destinations are immediate. Native camera/menu recovery remains unverified. See the [translocation notes](protocol/navigation.md#developer-translocation) and [developer travel guide](development-client.md#developer-travel).

Map startup answers the native jump-bridge access, faction ownership and home-station lookups. The home marker uses the
saved medical home, and the bridge reply preserves the client's three-part tuple. The map and Alliance Systems window
read the world's sovereignty claims. [Map startup](protocol/navigation.md#native-map-startup) ·
[Home-station marker](protocol/navigation.md#map-home-station-row) · [Alliance Systems window](protocol/sovereignty.md#alliance-systems-window)

The Star Map's sovereignty change filters show recorded claims and losses, including hub losses during alliance dissolution.
[Recent sovereignty changes](protocol/sovereignty.md#recent-sovereignty-changes)

Alliance dissolution clears sovereignty claims and destroys their hubs at downtime. The cleared territory persists
through checkpoints and restart. [Alliance dissolution](protocol/sovereignty.md#sovereignty-cleanup-on-alliance-dissolution)

Orbital Skyhook owners manage customs tariffs, secured-bay access and reinforcement times. Raiders can find exposed
silos in the Star Map and Agency, break their shields and link to release the surplus stock. Skyhooks can transfer
between corporations and lose their resource contribution when destroyed. Online Stability Generators apply their
fitting, navigation and scanner bonuses to ships in the claimed system.
[Skyhook raids, combat and transfer](protocol/sovereignty.md#skyhook-raids-combat-and-transfer) ·
[Stability generators](protocol/sovereignty.md#stability-generators)

Undocking samples a hull-compatible exit from the current station model and uses the pinned client's launch speed.
Compound colliders preserve openings in station, structure, gate and fixed scenery hulls. Contact preserves the active
course and tangential motion. Automated exit coverage includes all 44 NPC station models and Amsen VI - AIR Laboratories.
[Station and structure geometry](protocol/structures.md#station-and-structure-hull-geometry--november-16-2026) ·
[Gate and scenery geometry](protocol/navigation.md#stargate-and-fixed-scenery-collision-geometry)

Personal Locations saves private and shared folders and bookmarks across reconnects and restarts. Save stations, map
destinations, scan results or your current position in space. Same-system locations support warp, and **Approach Location**
brings the ship toward a saved point or a visible object within 10,000 km. Pilots can manage folders, entries and automatic
expiry. [Personal bookmarks](protocol/navigation.md#personal-bookmarks-and-saved-location-warp) ·
[Shared folders and access lists](protocol/navigation.md#shared-bookmark-folders-and-access-lists--november-11-2026) ·
[Bookmark approach](protocol/navigation.md#bookmark-approach)

Personal Locations updates both shared folders when a subscribed bookmark moves between them.
[Shared bookmark move notifications](protocol/navigation.md#shared-bookmark-move-notifications)

The station directory returns every catalog station for remote station lookup and map consumers, with catalog names, locations, owners and service masks. The pinned client assigns mask bits by sorted service IDs. Native map/window presentation remains unverified; see the [station directory notes](protocol/navigation.md#catalog-station-directory).

On the local server at `127.0.0.1:26000`, **Eden Pilot** can undock the Ibis from Jita IV – Moon 4, fly on a heading, stop, and dock at the Caldari Navy Assembly Plant. **Eden Wing** has a separate account and Ibis at the same station. Both pilots can warp to catalog objects within Jita, see each other leave and arrive in Overview, and coast to a stop under hull inertia. Planets and large moons have repeatable warp-in points. Ships align on their actual velocity, coast out of warp, and stop at solid catalog objects during sublight flight. Jita contains 18 stations, seven stargates, eight planets, 33 moons, and one star. Pilots can jump through paired stargates. The Windows client plays the gate transition and loads the destination system. A restart restores each ship in its hangar or at its last saved system and position in space.

Player and NPC ships share one authoritative movement step per system tick. Ship bumping follows the pinned client's legacy Destiny response, including stationary ships being pushed and unequal hull masses. Owners and observers share tick-stamped courses and native collision prediction. Stopped ships remain collision participants. Movement and collision results are saved together. See the [ship collision investigation and acceptance](protocol/navigation.md#shared-ship-motion-and-collision-correction).

Use **Orbit** or **Keep at Range** on a nearby ship, NPC, asteroid or wreck to control positioning. Orbits account for the two objects' radii and the ship's speed, mass and agility; tight or boosted orbits can settle wider than the requested range. Both controls track moving targets. Stop, a new heading, warp and docking cancel the course. When the target leaves, an orbiting ship continues on its current heading while a Keep at Range follower coasts to a stop. Restart retains position and returns the ship to rest.

## Player Upwell structures

Hosts that enable legacy starbases can fit an Energy Neutralizing Battery to a fueled control tower. Corporation managers
set standing, security and war criteria from the native tower window. Online batteries drain eligible nearby ships on their
scheduled cycles. A qualified starbase gunner can lock targets and operate the battery directly. Releasing control returns the
battery to the configured sentry policy. [Battery deployment](protocol/structures.md#legacy-energy-neutralizing-battery-deployment) ·
[Tower sentry settings](protocol/structures.md#legacy-control-tower-sentry-settings) ·
[Manual battery control](protocol/structures.md#manual-energy-neutralizing-battery-control)

An anchored legacy Silo stores one eligible material type at a time. The native inventory window shows the tower-adjusted
capacity. The owning corporation's starbase configuration role controls item custody. [Legacy silo storage](protocol/structures.md#legacy-starbase-silo-storage)

Structure managers can create, duplicate and assign Access List profiles in Structure Browser. Profiles set docking,
defense, navigation and moon-drill access, and prices for market, industry, reprocessing, clone and office services.
Corporation directors can transfer eligible structures to consenting corporations. The receiving corporation's default
profile takes effect on transfer. [Access profiles](protocol/structures.md#native-structure-access-profiles) ·
[Ownership transfer](protocol/structures.md#corporation-ownership-transfer)

Deployment checks the pinned system exclusions and hull-specific placement distances. Hostile sovereignty can lengthen
anchoring or block medium hulls at sufficiently high Activity Defense Multiplier.
[Pinned anchoring restrictions](protocol/structures.md#pinned-anchoring-restrictions)

When a structure finishes decommissioning, fitted equipment goes into a separate public container and the hull can be
scooped into a nearby ship's cargo, fleet hangar, or infrastructure hold.
[Upwell decommissioning and public recovery](protocol/structures.md#upwell-decommissioning-and-public-recovery)

Corporation directors can save a preferred Upwell reinforcement hour. The deployment picker starts with that hour and
accepts a different hour for an individual deployment. [Corporation reinforcement default](protocol/structures.md#corporation-default-reinforcement-hour)
Managers can also schedule reinforcement changes from Structure Browser. The existing schedule remains in effect
until the 30-day notice period ends and the structure is fully repaired.
[Reinforcement schedule changes](protocol/structures.md#reinforcement-schedule-changes)

Ordinary targeted warp disruption prevents Upwell docking while its active strength exceeds the ship's warp core strength.
Pilots can retry when the effect expires or their stabilizer ties the incoming strength.
A denied request refreshes cached docking access in the overview. A ship-size denial preserves that access indication.
[Warp disruption and Upwell docking](protocol/structures.md#warp-disruption-and-upwell-docking) ·
[Native Upwell docking denials](protocol/structures.md#native-upwell-docking-denials)

Pilots within range of a dockable Upwell structure can move eligible ship cargo into their personal Deliveries hangar
from space. They can see the deposit in Personal Assets and move it into Item Hangar after docking.
[Cargo Deposit at dockable Upwell structures](protocol/structures.md#cargo-deposit-at-dockable-upwell-structures)

Pilots can supply fuel blocks from space to an anchored Pharolux, Ansiblex or Tenebrex through **Cargo Deposit**. The
structure's corporation receives the fuel for its built-in service.
[Cargo Deposit at FLEX navigation structures](protocol/structures.md#cargo-deposit-at-flex-navigation-structures)

While docked at an Upwell structure, pilots can send eligible stacks, occupied containers and inactive assembled ships
to another pilot's Deliveries hangar. Members with withdrawal authority can also deliver from corporation storage.
The recipient's items and inbox notification persist across restarts. Claiming a delivered hull brings it into Ship Hangar.
[Personal Deliveries at Upwell structures](protocol/structures.md#upwell-delivery-ownership-transfers)

Gunners can fit Standup defenses, load ammunition and scripts, lock from the structure's own sensors, fire defensive
missiles, neutralize capacitor, slow ships, jam sensors and disrupt warp. Target painters increase the target's signature
radius, remote sensor dampeners reduce lock range and scan resolution, and weapon disruptors impair turrets and missiles at once.
Loading the Standup scrambling script also blocks microwarpdrives and micro jump drives. Standup squadrons can use
their attacks and support effects. Recall continues after the gunner releases control. The structure audit tracks
the remaining defensive effects, service-specific access and fees,
player markets, and specialized hull behavior.
[Standup ECM](protocol/structures.md#standup-variable-spectrum-ecm) ·
[Painters and dampeners](protocol/structures.md#standup-target-painters-and-sensor-dampeners) ·
[Standup Weapon Disruptors](protocol/structures.md#standup-weapon-disruptors) ·
[Standup Point Defense Batteries](protocol/structures.md#standup-point-defense-batteries) ·
[Standup fighter combat](protocol/structures.md#standup-fighter-combat) ·
[Structure gameplay and gap audit](protocol/structures.md#structures-gap-audit)

Standup Point Defense Batteries fire an untargeted flak pulse around eligible large or extra-large Upwell structures.
Each cycle consumes capacitor and 200 rounds and applies local safety and range checks.
Standup fighter gunners can activate the squadron's microwarpdrive, afterburner, evasive maneuver, or micro jump ability.

High GMs can force all native Upwell operating states, set operating and deployment timers, start or cancel unanchoring,
and change an eligible structure's abandonment deadline. [Structure GM commands](protocol/structures.md#structure-gm-commands)

Refinery managers can use **Add to Calendar** to tell their corporation when a moon chunk will be ready to fracture.
GM changes to the extraction deadline update the event. Stopping the extraction before readiness cancels it.
[Corporation calendar events for moon extractions](protocol/structures.md#corporation-calendar-events-for-moon-extractions)

## Inventory, ships and holds

Inventory displays the saved wear of personally owned frequency and mining crystals through the native crystal damage query.
[Crystal damage in inventory](protocol/inventory.md#crystal-damage-in-inventory)

Pilots docked in a cored Upwell structure with repair access can use the native repair shop for free ship and module repairs.
NPC stations offer paid repairs throughout high security space and at catalogued facilities in lower-security systems.
Pochven's catalog standings rules govern access to NPC docking, repair and fitting.
[Upwell repair shop](protocol/structures.md#native-upwell-repair-shop) ·
[NPC repair availability](protocol/structures.md#npc-repair-venue-availability)

**Personal Assets** lists station and structure holdings from space and supports text and advanced search through reachable
cargo containers and delivered personal safety wraps. **View Contents** shows cargo, fittings and loaded charges in an owned
remote hull or an accessible local corporation hull. The native client retains its five-minute asset list caches.
Estimated worth includes docked hulls, their fittings and contents, and tracks physical PLEX separately from the vault.
[Personal Assets](protocol/inventory.md#personal-assets-window-november-8-2026) ·
[Asset worth](protocol/inventory.md#cargo-container-assembly-and-personal-asset-worth)

**Asset Safety Deliveries** shows local personal wraps and corporation wraps available to Directors. Recovery charges
the saved destination's fee after timed delivery. Wormhole and Pochven collection ejects public loot.
[Asset Safety delivery and previews](protocol/inventory.md#delivered-asset-safety-and-ship-contents-previews) ·
[Asset safety and public structure loot](protocol/structures.md#asset-safety-and-public-structure-loot)

At NPC stations, authorized members can move Market Deliveries into the office or deliver eligible corporation items and
inactive fitted hulls directly to a member. Containers and hulls keep their contents when custody changes.
[Native corporation asset deliveries](protocol/corporations.md#native-corporation-asset-deliveries)

Audited containers retain their history across restarts. Corporation division rights control who may withdraw their
contents or remove the entire container. An empty audited container can be repackaged after its recent entries expire.
Confirmed ship repackaging returns eligible cargo and fittings and applies the hull's rig rules.
[Audited containers](protocol/inventory.md#audited-cargo-containers-and-corporation-custody) ·
[Confirmed ship repackaging](protocol/inventory.md#confirmed-rigged-ship-repackaging)

Inventory stack division now supports Shift-drag within the same hangar or active ship hold, plus the native Divide Stack menu while docked. A 50-unit injector stack can become separate 49- and one-unit stacks without changing location or consuming extra capacity. Splits preserve metadata, update the native inventory cache and survive restarts. See the [stack division correction](protocol/inventory.md#native-inventory-stack-division); native presentation remains unverified.

Ship dirt now uses a saved timestamp for each assembled hull, and the native **Clean Ship** action resets it. Aging survives repeated reads, restarts and ownership transfers. Hangar reads and space metadata share the same value, with cleaning updates for owners and observers. Hulls without previous dirt history begin tracking on their first authorized read. Access follows current ownership and inventory reachability; client rendering remains unverified. See the [ship dirt notes](protocol/inventory.md#persistent-ship-dirt-and-native-cleaning).

Pilots can activate eligible permanent and timed first-party **SKIN licenses** from inventory. Activated licenses
appear in their collection and persist across restarts. [First-party ship SKIN licenses](protocol/inventory.md#first-party-ship-skin-licenses)

Pilots can apply a licensed first-party SKIN in fitting and clear it to return to the default appearance. The selected
SKIN persists per hull for its owner and is visible to nearby ships in space.
[First-party ship SKIN application](protocol/inventory.md#first-party-ship-skin-application)

Newly created pilots start with an online Civilian Miner and Civilian Gatling Railgun in their corvette's two high slots when the starting-equipment setting is enabled. [Initial corvette fitting](protocol/characters.md#initial-corvette-fitting)

Drag equipment into the active ship's cargo and back while docked. Owned item stacks and cargo locations survive restarts; the server checks ownership, quantity and the hull's cargo capacity. A stack too large for the hold opens the client's quantity picker so you can load only what fits. Open Fitting with the station panel's circled ship button to fit mining lasers or the civilian railgun, take them offline or online, and unfit them. Drag an already fitted module to another compatible slot to move it, or onto a fitted module in the same rack to exchange their slots. Loaded rounds and paid cycle/reload deadlines stay with their module. Fitted modules and online state survive restarts. The server checks catalog rack requirements, independent hardpoint counts, module limits, required skills, CPU and power grid. Bring mined ore back to a station and drag it into Item Hangar to unload.

Buy a **Venture** for **1 ISK** at the testing market. Assemble it in Ship Hangar, name it, and board it while docked. Each ship retains its own cargo, fitting and capacitor. The Venture has 50 m³ cargo and a separate 5,000 m³ mining hold; mined ore enters that hold and can be unloaded or reprocessed at a station. Unload ore to Item Hangar to use the native Sell This Item menu. Ore yield includes the hull's 100% role bonus and 5% per trained Mining Frigate level. Assembly now admits **235 published Tech I hulls**: all 99 small hulls, 101 cruisers, battlecruisers and battleships, and 35 industrial/utility hulls, including faction and special editions in specialist groups. Docked ship switching supports owned, assembled hulls in the current station.

In space, pilots can eject into a capsule or an eligible frigate in the escape bay. The fitted hull remains on grid
and can be boarded from another ship. Boarding a vacant hull checks range, skills and recent combat restrictions.
Vacant hulls can be bumped, and boarding uses their resulting position and velocity.
[In-space ejection and boarding](protocol/inventory.md#in-space-ejection-and-boarding) ·
[Vacant hull collisions](protocol/navigation.md#vacant-hull-collisions)
Directional scan follows the hull's current drift after ejection or a collision.
[Directional scans follow vacant hull drift](protocol/information.md#directional-scans-follow-vacant-hull-drift)
Lock a vacant hull to scan its cargo or fitting. The scan uses the hull's current range when the cycle finishes.
[Targeted scans of vacant hulls](protocol/information.md#targeted-scans-of-vacant-hulls)
Combat probes can find piloted and vacant ships, deployed drones and fighters, and Upwell structures. Warp or save the
scanned position after obtaining a 100% result.
[Combat probes resolve contacts in space](protocol/information.md#combat-probes-resolve-contacts-in-space)
Directional scan can spot deployed core and combat probes even when the launching ship is cloaked.
[Directional scans detect deployed probes](protocol/information.md#directional-scans-detect-deployed-probes)
Core and combat probes travel to their assigned formation before analyzing. Directional scans follow their current
position. Remotely recalled probes take time to return and enter the original ship's hold when they arrive.
[Probe travel and recall](protocol/information.md#probe-travel-and-recall)
Movement commands and cloak proximity checks also use the current position of a drifting hull.
[Current vacant hull positions](protocol/navigation.md#current-vacant-hull-positions-for-movement-and-cloaking)

The active carrier can recover an owned vacant hull into its Ship Maintenance Bay, preserving the assembled hull
and its fit. [Recovering vacant hulls](protocol/inventory.md#recovering-vacant-hulls-into-a-ship-maintenance-bay)
Pilots can launch an assembled ship from their own or an authorized shared bay, preserving its owner and making
it boardable in space. [Launching ships from maintenance bays](protocol/capital-logistics.md#launching-ships-from-maintenance-bays)
Pilots can also launch surviving assembled ships from nearby wrecks or public structure loot under ordinary loot rights.
[Launching ships from wrecks](protocol/inventory.md#launching-assembled-ships-from-wrecks-and-loot-containers)
Launching an eligible packaged ship from a wreck or an Upwell Hangar Container assembles one unit in space.
[Launching packaged ships](protocol/inventory.md#launching-packaged-ships-from-wrecks-and-upwell-hangar-containers)
Pilots can launch reusable cargo containers directly from an active ship. Eden assembles one unit from a packaged
stack and preserves the contents and settings of assembled containers.
[Launching reusable cargo containers](protocol/inventory.md#launching-reusable-cargo-containers-from-a-ship)
Owners can anchor and unanchor deployed secure and audit-log containers. The operation and renewable lifetime
survive a restart. [Anchoring secure cargo containers](protocol/inventory.md#anchoring-secure-cargo-containers)
Directional scan can find deployed reusable containers, ejected Upwell Hangar Containers, and Planetary Launch
Containers. [Directional scans for deployed cargo](protocol/information.md#directional-scans-for-deployed-cargo)
Cargo scanners can inspect locked field containers and identify blueprint copies.
[Cargo scans for field containers and blueprints](protocol/information.md#cargo-scans-for-field-containers-and-blueprints)
They also preview exploration loot before a successful hack and show the remaining items after it.
[Cargo scans preview exploration caches](protocol/information.md#cargo-scans-preview-exploration-caches)
Hacking boards vary by difficulty, including harder defenses and caches with concealed utilities or defenders.
Known space can host staged Sleeper Caches, rogue drone research sites, chemical labs, and the AEGIS Security Facility.
Use data and relic analyzers to unlock controls and recover seeded rewards while avoiding hazards and responses.
[Rare exploration](protocol/information.md#rare-exploration-sites)
Released reusable cargo containers can be opened and scooped from space with their contents and settings intact.
[Releasing reusable cargo containers](protocol/inventory.md#releasing-reusable-cargo-containers-from-space-loot)

The station's **Board my Corvette** button boards a free recovery ship for the pilot's race, fitted with an online Civilian Miner and Civilian Gatling Railgun. Eden reuses an undamaged corvette with that equipment at the current station, or creates a new kit. The previous ship, cargo and wallet stay intact. This is Eden's recovery policy; the same civilian gun currently serves every race.

The Tech I hull goal has a reproducible **275-type** inventory, including faction and special editions. Its verified first cohort added **Merlin, Punisher, Incursus and Rifter**, with native NPC combat and catalog weapon, resistance and local repair bonuses. The verified small-hull expansion covers all 99 qualifying frigates, destroyers, shuttles and corvettes, including Chremoas, Imp, Raiju and Zephyr. Catalog bonuses feed the existing fitting and operation calculations; Dramiel, Chremoas and Mekubal also receive their 75% projectile reload reduction. The generated [per-hull capability record](tech-one-hulls.json) identifies fitting limits, holds and deferred roles such as drones, probes and hacking. See the [small-hull acceptance record](protocol/hulls.md#tech-i-hull-expansion-milestone-2) for all-hull automated checks, eleven additional native flight checks, corvette recovery and restart results. The combat expansion adds all 101 qualifying cruisers, battlecruisers and battleships, with medium/large weapon selectors, attack-battlecruiser fitting reductions and battleship tank roles. The [combat-hull acceptance record](protocol/hulls.md#tech-i-hull-expansion-milestone-3) records 1,477 automated tests and six representative native flight/combat checks. The [industrial and utility expansion](protocol/hulls.md#tech-i-hull-expansion-milestone-4) adds 35 hulls, personal specialized holds, assembled ship transport and ordinary strip miners. Its native checks cover hauling, rejected cargo, stored-ship recovery, barge mining, freighter fitting and a yacht flight. Assembly now admits 235 of the 275 catalog IDs. Capital admission, capsule exceptions and the final audit remain deferred; work stops after milestone 4.

<a id="personal-contracts"></a>

## Contracts and direct trade

Pilots can create item exchanges, auctions and couriers personally or for their corporation at NPC stations and
Upwell structures. Private contracts can be assigned to a pilot, a player corporation or the issuer's alliance.
Corporate actions use the authorized wallet division and corporation inventory. Participants can forward intact
courier packages through another courier contract, an item exchange or docked direct trade. Direct trade also supports
ISK and vault PLEX.
[Corporation contracts](protocol/contracts.md#corporation-contracts-and-private-assignments) ·
[Upwell contracts](protocol/contracts.md#upwell-contract-locations-and-structure-departures) ·
[Package forwarding](protocol/contracts.md#courier-package-subcontracting) ·
[Direct trade](protocol/inventory.md#plex-vault-offers-in-direct-trades)

Contract creation rejects capsule roots in personal item exchanges, auctions, couriers and fitted-ship batches. See the [capsule selection rule](protocol/contracts.md#capsule-selection-during-creation).

Contract Search now uses `None` for the unused delivery station on exchanges and auctions, preventing a bogus structure-access lookup for station zero. Native `structureSettings.CharacterHasService` reads also return boolean docking access instead of **Invalid Packet Destination**. Existing offers need no migration. See the [endpoint-access correction](protocol/contracts.md#contract-search-endpoint-access).

Contract search replies now provide valid endpoint systems for item exchanges and auctions. The native search window resolves both system names before it renders results, so a zero endpoint could leave its status at **Search not started**. Existing saved offers need no migration or recreation. See the [search endpoint notes](protocol/contracts.md#contract-search-endpoint-metadata); native click-to-results acceptance remains unverified.

The personal contract wizard now supports the global inventory binding used by Pick Items, the station lookup used by public-contract confirmation, and the stock client's None values for optional submission confirmation, public assignees and unused destinations. These fix the reported unsupported `charMgr.MachoResolveObject`, `stationSvc.GetStation`, **Invalid contract flag** and **Expected a contract number** errors. See the [binding fix](protocol/contracts.md#contract-wizard-global-inventory-binding), [confirmation lookup](protocol/contracts.md#contract-confirmation-station-lookup), [submission default](protocol/contracts.md#contract-submission-confirmation-default) and [optional identifier](protocol/contracts.md#contract-submission-optional-identifiers) notes.

Bulk ship contracts now create one personal item-exchange offer per assembled ship, up to the pinned client's **30-ship** limit and the pilot's available skill slots. Each offer keeps its own price, fees, fitted contents and later settlement. The complete batch commits together; a rejected ship, insufficient funds or a failed write leaves all ships and funds unchanged. Native requests and progress notifications have automated coverage; client presentation remains unverified. See the [bulk ship contract notes](protocol/contracts.md#bulk-fitted-ship-contract-creation).

Issuers can cancel or reclaim multiple eligible personal contracts from **My Contracts**. The batch returns eligible
goods and rewards from escrow and reports each contract it could not cancel.
[Bulk contract cancellation](protocol/contracts.md#bulk-personal-contract-cancellation)

Personal auctions now support public offers and private assignments, held bids, automatic outbid refunds, repeated late-bid extensions and buyouts. Ordinary auction winners collect their goods after expiry; issuers collect proceeds separately. Buyouts deliver goods immediately. Bid history, claims, wallet entries and fitted hull contents survive restarts. Native calls have automated coverage; client presentation remains unverified. See the [auction notes](protocol/contracts.md#personal-auction-contracts).

Personal courier contracts now support public offers and private assignments between NPC stations. Acceptance creates a sealed package with its actual cargo volume and holds collateral; delivery settles the reward, collateral and public deposit together. Packages survive restarts and can survive ship destruction and wreck recovery. Failure pays the issuer, while breaking an intact package releases its goods to the hauler. Search, progress lists, wallet history and native calls have automated coverage; client presentation remains unverified. See the [courier notes](protocol/contracts.md#personal-courier-contracts).

Personal item-exchange contracts support item and ISK escrow, requested packaged items, search, lists, acceptance,
rejection, cancellation and expired-escrow collection. Settlement transfers assets and ISK together, retains fitted hulls
and nested contents, and records wallet history.
[Item-exchange notes](protocol/contracts.md#personal-item-exchange-contracts) ·
[Asset preparation notes](protocol/contracts.md#personal-contract-asset-preparation)

## Mining, industry and economy

Corporation Factory Managers can install jobs from office hangars with an authorized wallet division and manage jobs for
the corporation. Upwell hulls and rigs contribute activity- and product-specific industry and reprocessing bonuses. The
facility list, Star Map and installation fees use activity-specific system rates.
[Corporation job and facility rules](protocol/industry.md#corporation-jobs-facility-pricing-and-production-inputs)

Deep-core mining of Mercoxit can release a temporary pollution cloud. Nearby ships and deployed drones take periodic
damage, and Deep Core Mining reduces the chance of a cloud forming.
[Mercoxit mining pollution clouds](protocol/industry.md#mercoxit-mining-pollution-clouds)

ISK and EverMarks redeem rewards now credit their wallets. ISK tokens previously fell through to inventory delivery. ISK gains have native journal entries and balance updates; personal LP reads return saved issuer balances, including Paragon EverMarks. Claims survive restarts, reject duplicates/overflow, and work before pilot selection or in space. Native wallet rendering remains unverified. Corporation donations are implemented; Paragon missions remain pending. See the [currency and loyalty-wallet notes](protocol/industry.md#currency-redemption-and-loyalty-wallets).

NPC loyalty point stores support personal and eligible corporate purchases and personal CONCORD LP conversion. LP, ISK,
Analysis Kredits and required items settle with delivery. Offers include blueprint copies, published physical ship SKIN
licenses, Paragon ship emblem entitlements and four militia blueprint crates. Special issuers have their native outlets.
[Loyalty store coverage](protocol/loyalty-market.md)

Mine ordinary ore, ice, gas or Mercoxit with equipment admitted for the resource and hull. Modulated ore lasers use compatible
crystals with saved wear. The scanner discovers renewable ore and ice fields, gas signatures, and faction Bulwark reserves.
Use the Bulwark Mining map filter to find active or available reserves. Some gas clouds damage ships during a harvest,
and defenders can arrive on warp-in or in response to harvesting. Use an active compressor on a Porpoise, Orca, or Rorqual
to compress supported material in the holds of nearby fleetmates. A fueled Metenox drill produces moon materials at an
eligible corporation moon and delivers them to its material bay.
[Bulwark mining reserves](protocol/agency.md#bulwark-mining-reserves) ·
[Shipboard fleet compression](protocol/capital-logistics.md#porpoise-and-orca-fleet-compression) ·
[Metenox moon harvesting](protocol/metenox.md)

At stations with reprocessing, preview and refine eligible materials using the station, recipe, and
trained skill modifiers. Packaged ships, packaged modules, and Metal Scraps use Scrapmetal Processing at eligible NPC
stations and Upwell facilities.
[Mining and refining records](protocol/industry.md) ·
[Packaged equipment reprocessing](protocol/industry.md#packaged-equipment-and-metal-scraps-reprocessing)

The onboard scanner finds ore and ice across the eligible security bands, Pochven and wormhole systems. Use core probes
for gas signatures. Nullsec Cytoserocin clouds can release damaging blasts after a full cycle, and some sites have
defenders. Resource stock, replacement timers and delayed defenders survive a checkpoint and reopen.
[Mining site distribution](protocol/industry.md#mining-site-distribution)

Personal manufacturing at NPC stations uses supported published recipes, including Tech I/II/III items, capitals
where security allows, and packaged structures. Supercapital construction uses eligible player shipyards. Refineries
support [composite reaction jobs](protocol/industry.md#composite-reaction-jobs). Module activation, hull flight and supply of
materials or blueprints follow their own eligibility rules.
[Catalog-wide production](protocol/industry.md#catalog-wide-station-production-november-9-2026) ·
[Supercapital shipyards](protocol/capital-logistics.md#supercapital-docking-construction-and-fleet-bridging)

Originals support ME/TE research and copying at laboratory stations. Copies inherit research and retain limited manufacturing runs; invention consumes copy runs, datacores and optional generic decryptors. Ancient relic stacks now support their catalog Tech III invention choices and consume one relic per attempt. Outcomes are saved at installation, and delivery/cancellation cannot reroll them. Separate manufacturing/laboratory slots, fees, ownership checks, installation reservations, restart persistence and exactly-once delivery remain authoritative. Missing price references reject priced jobs rather than silently waiving component costs. See [catalog-wide production](protocol/industry.md#catalog-wide-station-production-november-9-2026), its reproducible [recipe audit](production-catalog.json), and the earlier [science implementation](protocol/industry.md#science-jobs-november-8-2026).

Eden's default testing market sells all **19,727 published market types** in the pinned client catalog for **1 ISK per unit**. Each station with a market service is populated when a docked pilot accesses it, with **1,000,000 units per type** and replenishing supply. Existing and new pilots receive **1,000,000 ISK once**, recorded as a GM Cash Transfer in their wallet journal; restarting never repeats the grant. Ships, modules, ammunition, skillbooks, blueprint originals and other published market items can be purchased into Item Hangar. Purchasing an item does not implement its missing gameplay: the assembly, fitting, activation and industry limits described below still apply. NPC buyback orders for Veldspar, Scordite, Tritanium and Pyerite retain their finite demand, original prices and sales tax. The native Regional Market browser displays stock and history from actual regional trades. Immediate buys deliver to the selling station. Personal market sales use local docking or the applicable Marketing skill. Personal station-local buy/sell listings now reserve goods and fully funded ISK escrow, match partial fills across orders, charge broker/relist fees and sales tax, and support modification, cancellation and expiry while the owner is offline. Orders, payments, delivery and notifications survive save/reopen. Personal station-buy listings can set a minimum quantity. A seller can fill the entire remainder once the order drops below the original minimum. [Buy order minimum volume](protocol/industry.md#personal-buy-order-minimum-volume). New worlds can explicitly disable testing supply and grants; see [personal market orders](protocol/industry.md#persistent-personal-market-orders-november-6-2026).

Daytrading extends the range for repricing personal orders within your current region. You can cancel your own order
from another region. Remaining sell inventory returns to the original station, and buy escrow returns to your wallet.
Procurement enables remote station buy orders, and Marketing enables sales from remote station hangars.
Buy orders can accept fulfillment within a selected range. Visibility governs the available range when placing them remotely.
[Remote personal order management](protocol/industry.md#remote-personal-order-management) ·
[Procurement and Marketing](protocol/industry.md#procurement-and-marketing-at-remote-stations) ·
[Ranged buy orders](protocol/industry.md#ranged-personal-buy-orders)

Advanced **Immediate** buys can match asks across the selected range within the current region. Goods arrive at each
selling station. [Ranged immediate market purchases](protocol/industry.md#ranged-immediate-market-purchases)

The Regional Market's Station and System views can display local best asks.
[Station and System market ask tuples](protocol/industry.md#station-and-system-market-ask-tuples)

Market Order History shows completed, expired and cancelled personal orders with their recorded close dates.
[Market Order History status and dates](protocol/industry.md#market-order-history-status-and-dates)

Corporation traders can use an authorized wallet division for immediate purchases, Multibuy and resting buy and sell orders.
Resting orders keep the original division for fees, escrow, fills and refunds. Corporation purchases and returned sale
stock go to Market Deliveries. Sales can use a personal Item Hangar or an authorized corporation office division.
[Resting corporation orders](protocol/corporation-market.md#resting-corporation-orders)

Online Standup Market Hubs expose Upwell buy and sell orders in the regional market. The market checks current
structure and access-group permissions. Broker fees go to the structure owner, and market escrow follows asset safety
or loot rules when a structure is unanchored or destroyed. [Upwell markets](protocol/upwell-markets.md#orders-and-access)

HyperNet Relay offers can be public or shared by link. The relay reserves the prize and HyperCores, sells numbered nodes,
and saves the draw, prize claim or expiry refunds across checkpoints. The New Eden Store supplies HyperCores through
account redemption. [HyperNet Relay](protocol/hypernet.md#native-offer-and-ticket-workflows)

The account PLEX Vault supports transfers between owned physical stacks and the shared vault balance, plus PLEX listings and
repricing through the regional market at NPC stations and online Upwell markets. The Wallet shows transaction history and categorized totals for the
account's pilots. [PLEX Vault and market sale](protocol/industry.md#account-plex-vault-and-market-sale) ·
[PLEX Vault transaction history](protocol/industry.md#plex-vault-transaction-history)
Pilots can include vault PLEX with items and ISK in a direct trade. Both vault journals record the trade when it settles.
[PLEX Vault offers in direct trades](protocol/inventory.md#plex-vault-offers-in-direct-trades)

Personal NPC-station industry jobs can be delivered or cancelled while the pilot is docked elsewhere or in space.
Results and released assets stay at the job's saved location.
[Remote industry settlement](protocol/industry.md#remote-settlement-of-personal-npc-station-industry-jobs)
Pilots can also install personal NPC-station manufacturing jobs from space or another station within their Supply Chain
Management range. [Remote manufacturing installation](protocol/industry.md#remote-manufacturing-installation-at-npc-stations)
Personal research, copying and invention use Scientific Networking for remote installation at NPC laboratories. Inputs
and outputs remain at the installation station. [Remote science installation](protocol/industry.md#remote-science-installation-at-npc-laboratories)
Remote Reactions extends the range for starting, delivering, and cancelling personal jobs at eligible Upwell refineries.
Materials, fuel and outputs remain at the refinery. [Remote refinery reaction jobs](protocol/industry.md#remote-personal-refinery-reaction-jobs)

Economy worlds supply catalog-offered original blueprints and skillbooks at their NPC corporation's stations, using the pinned base price. Institutional stock defaults to 1,000 replenishing units per order and is saved independently of development stock; change it in the [first-start configuration draft](world-configuration.md#first-start). Finished ships, modules, ammunition and minerals are not institutionally supplied. The first supported production fits are a three-gun Merlin, a two-laser Venture and a Badger with expanded cargo. Their recipes, suppliers and all seven mineral sources are recorded in the [starter production audit](starter-production.json); see [milestone evidence](protocol/industry.md#tech-i-starter-production-chain-november-6-2026).

Catalog-backed belts now renew at a saved daily UTC boundary (11:00 by default), including when no pilot visits the system. Startup catches up overdue belts once; reconnecting does not reset depletion. New economy worlds save configurable material price inputs and industry indices, charge atomic industry/reprocessing fees, and value the manufactured starter hulls for insurance from their material recipes. See [resource renewal and economic charges](protocol/industry.md#renewable-belts-and-economic-service-charges-november-6-2026).

Native **Stack All** consolidates compatible personal stacks in Item Hangar or an active ship hold. Repackaging an
eligible inactive ship with ordinary fittings returns its modules and charges to Item Hangar and voids the hull's
insurance. The hull must be undamaged and free of cargo and rigs.
[Fitted ship repackaging](protocol/inventory.md#fitted-ship-repackaging) ·
[Stacking and repackaging](protocol/inventory.md#production-stack-consolidation-and-repackaging-november-6-2026)

Recalled or recovered drones with intact armor and hull can be repackaged in personal Item Hangar and stacked with unused drones.
[Used drone repackaging](protocol/inventory.md#used-drone-repackaging)

## Combat and NPC populations

- **CONCORD Rogue Analysis Beacon.** On an enabled host, eligible capitals can link a deployed beacon using character energy
  and local interference capacity. Defeat its Rogue Drone defender and finish the scan to uncover its reward.
  [CONCORD Rogue Analysis Beacon](protocol/combat.md#concord-rogue-analysis-beacon)
- **Sansha Incursions.** Find rotating highsec, lowsec and nullsec focuses in the Agency and star map. Fight the
  Scout, Vanguard, Assault and Headquarters variants under local system effects. Damage and effective remote
  repairs earn site ISK and bank CONCORD LP. Defeat the mothership to recover its wreck cargo and release the focus's LP.
  During a focus, Sansha replace ordinary belt and ice-field rats, and camps move between gates in lowsec and nullsec.
  [Sansha Incursions](protocol/incursions.md#security-campaigns-and-system-effects) ·
  [Roaming Sansha populations](protocol/incursions.md#roaming-sansha-populations)
- The administration killboard shows recorded ship and capsule destruction across the server, with independent NPC,
  player and bot filters for final blows and losses. [Server killboard](protocol/combat.md#server-killboard)
- Belt pirates use regional catalog pools with supported missiles, turrets, electronic warfare and self-repairs.
  Empire guards defend gates and stations, and civilian convoys and NPC mining fleets run local routes.
  Hosts can enable mining defenders to coordinate against nearby attackers. QA pilots can inspect their active enemy groups.
  [Populations and combat behavior](protocol/combat.md) ·
  [Resident mining fleet clusters](protocol/combat.md#resident-mining-fleet-clusters)
- Locks use scan resolution, target signature, range and the fitted target limit. Pilot attacks follow safety and aggression
  rules. High-security CONCORD responds with fresh, local or relocated squads according to availability at the offense.
  [Safety and aggression](protocol/combat.md#enforced-safety-and-persistent-aggression-november-6-2026) ·
  [CONCORD](protocol/combat.md#concord-squad-reuse-and-pulling)
- Native duel invitations honor contact blocks and auto-reject. Accepting a challenge starts the normal limited
  engagement, which lets both pilots fight under full safety. [Native duel challenges](protocol/combat.md#native-duel-challenges)
- Criminal player attacks award lasting kill rights. Owners can activate a right for free or list it for public or
  restricted access. Activation makes the target suspect for 15 minutes. [Character kill rights](protocol/combat.md#character-kill-rights)
- NPC bounties and mining and ratting SP settle on a configurable per-pilot tick. Fleetmates can share eligible bounties and loot.
  Eligible pilots see their bounty share in the combat log as soon as it is queued. [Bounty combat-log notices](protocol/combat.md#native-bounty-combat-log-notices)
  The wallet journal lists the NPC types and kill counts for each settled payout. [Bounty wallet kill breakdown](protocol/combat.md#bounty-wallet-kill-breakdown)
  NPC bounty displays and payouts use the owning corporation's catalog eligibility. [NPC bounty eligibility by owner](protocol/combat.md#npc-bounty-eligibility-by-owner)
  Final character biomass clears unpaid bounty and activity SP awards for that character. [Activity rewards and character biomass](protocol/characters.md#activity-rewards-and-character-biomass)
  Ordinary NPC wrecks belong to the pilot who dealt the most damage, and mission wrecks go to the mission owner.
  Eligible security gains, ship losses and wrecks persist. Pilot
  capsule loss destroys active-body implants and returns the pilot to their saved home station.
  [Bounty ticks](protocol/combat.md#bounty-and-activity-sp-ticks) · [Security gain](protocol/combat.md#persistent-security-status-from-pirate-kills) ·
  [Capsule loss](protocol/combat.md#capsule-destruction-and-home-station-respawn-november-7-2026) ·
  [NPC wreck ownership](protocol/inventory.md#npc-wreck-ownership-from-damage)
- Ships and capsules can start or abort the native two-minute self-destruct in space. An eligible fitted frigate
  launches from the Frigate Escape Bay on ordinary hull loss. An empty bay leaves the pilot in a capsule, and capsule
  loss respawns the pilot at home. [In-space ship and capsule self-destruct](protocol/combat.md#in-space-ship-and-capsule-self-destruct) ·
  [Frigate Escape Bay recovery](protocol/combat.md#frigate-escape-bay-recovery-on-ship-loss)
- Docked pilots can insure eligible ships and repair at NPC station facilities or the native Upwell repair shop where
  available. Eligible Upwell structures also provide tether repair and asset safety.
  [NPC station repair](protocol/combat.md#native-station-repair-november-2-2026) · [Upwell repair](protocol/structures.md#native-upwell-repair-shop)
- Pilots with negative security status can exchange Clone Soldier tags and pay the processing fee at low-security CONCORD
  and DED stations. Rare Clone Soldiers in lowsec asteroid belts always drop a tag for their tier. The wallet debit and
  security history persist with the exchange's inventory changes.
  [Security Office tag exchanges](protocol/combat.md#security-office-tag-exchanges) ·
  [Clone Soldier belt encounters](protocol/combat.md#clone-soldier-belt-encounters)

## Fitting, weapons and modules

Festival and Display Launchers fire cosmetic fireworks and snowballs. Those launches consume ammunition and leave the
target's ship and combat state intact. [Festival and Display Launchers](protocol/combat.md#festival-and-display-launchers)

- **Fitting.** Swap and rearrange modules, group weapons, load charges and save personal, corporation or alliance fittings.
  Apply supported fits with Multifit. Administrators can scale CPU, power grid, calibration and drone bandwidth.
  [Strip Fitting](protocol/fitting.md#strip-fitting-from-a-docked-ship) moves removable modules and loaded charges from an
  owned docked ship to the Item Hangar. Rigs and cargo stay aboard.
  Fitting simulation uses the selected pilot's ship and combat-drone skill bonuses.
  Drag loaded charges between compatible modules in the fitting window.
  In space, fitted modules can go offline without cost. Bringing them online away from a fitting service requires 95% capacitor.
  [Drag loaded charges](protocol/fitting.md#dragging-loaded-charges-between-fitting-slots) ·
  [Module online state](protocol/fitting.md#module-online-state-in-space) ·
  [Fitting simulation](protocol/fitting.md#trained-skills-in-fitting-simulation) ·
  [Fitting records](protocol/fitting.md) · [World settings](world-configuration.md#fitting)
- **Tech III fitting.** Assemble and refit strategic cruisers with four racial subsystems. Tactical destroyers and the
  Anhinga can switch between defense, propulsion, and sharpshooter modes in flight.
  [Strategic cruiser subsystems](protocol/fitting.md#strategic-cruiser-subsystems) ·
  [Tactical ship modes](protocol/fitting.md#tactical-ship-modes)
- **Abyssal equipment.** Roll compatible modules and drones in a personal hangar. The resulting item's damage,
  defense, navigation, mining, or fitting attributes follow the item through inventory and deployment.
  [Per-item mutation coverage](protocol/abyssal.md#per-item-mutation-coverage)
- **Weapons and defense.** Use supported hybrid, projectile and energy turrets, missiles, drones, smartbombs, and local or remote
  repairs. Scripts, ammunition, crystals, skills and hull bonuses affect their supported equipment. Native overload controls
  apply paid heat and module damage. Nanite paste repairs supported module damage.
  [Weapon and module records](protocol/fitting.md) ·
  [Reactive armor hardeners](protocol/fitting.md#reactive-armor-hardeners) ·
  [Breacher application status](protocol/combat.md#breacher-application-status) ·
  [Overheating](protocol/fitting.md#complete-overheating-and-native-controls-november-8-2026)
- **Marauders.** Bastion Module I and its faction variants stop propulsion and apply the catalog's weapon, repair and resistance
  modifiers during their 60-second cycles. The weapons timer continues for 60 seconds after the cycle ends.
  [Marauder Bastion modules](protocol/fitting.md#marauder-bastion-modules)
- **Mobility and electronic warfare.** Use supported propulsion, cloaks, micro jumps, tackle, capacitor warfare and remote
  assistance. Interdictors can launch warp-disruption and stasis-web probes. Mobile warp disruptors can be deployed,
  anchored and recovered. Focused HIC scripts and nullifiers have their own fitting and activation rules.
  [Travel](protocol/navigation.md) · [Interdiction](protocol/interdiction.md) · [Area weapons](protocol/area-weapons.md)
- **Command Destroyers.** The subcapital Micro Jump Field Generator moves the source and up to 24 nearby eligible ships
  together. [Subcapital Micro Jump Field Generator](protocol/navigation.md#subcapital-micro-jump-field-generator)
- **Drones and information modules.** All 154 published drone types for build 3662168 have operational profiles, including
  eight mutation results and the Rorqual's Excavator and Pluto ore and ice variants. Combat drones can assist and guard
  fleetmates. Scanners, probes, salvagers and tractors use their own eligibility and range rules.
  [Published drone coverage](protocol/drones.md#published-drone-coverage)
  Moon surveys distinguish ore-bearing moons, empty hits, and misses. Celestials and structures can block a probe's path.
  [Moon survey probe results](protocol/information.md#moon-survey-probe-results)
  The Moon Probe and Analysis window can identify the destination of a probe while its survey is pending.
  [Pending moon survey probes](protocol/information.md#pending-moon-survey-probes)
  The bound scanner can deactivate deployed probes during setup and restore their state after reconnecting.
  [Scanner probe activity](protocol/information.md#scanner-probe-activity)
  Active core and combat scanner probes return to cargo on docking or a system jump. Overflow stays in the departure system.
  [Automatic scanner probe recovery](protocol/information.md#automatic-scanner-probe-recovery-on-travel)
  Active probes also return at their flight-time limit if the pilot is in the system and they fit in cargo.
  [Scanner probe recovery at flight-time expiry](protocol/information.md#scanner-probe-recovery-at-flight-time-expiry)
  Ship scanners can reveal partial ship fittings in falloff and complete fittings on targetable Upwell structures.
  The Charges section identifies loaded ammunition and scripts. [Ship scans identify loaded charges](protocol/information.md#ship-scans-identify-loaded-charges)
  Cargo scanners respect full cargo-scan immunity when they start and when the paid cycle finishes.
  A successful cargo scan can inspect the first layer of a container or a sealed courier package.
  [Drones](protocol/drones.md) · [Information modules](protocol/information.md) ·
  [Ship-scanner falloff](protocol/information.md#ship-scanner-falloff) ·
  [Upwell ship scans](protocol/information.md#ship-scanning-upwell-structures) ·
  [Cargo scans through containers](protocol/information.md#cargo-scans-through-containers) ·
  [Cargo scanning courier packages](protocol/information.md#cargo-scanning-courier-packages) ·
  [Cargo scan immunity](protocol/information.md#cargo-scan-immunity)
- **Capital and Upwell roles.** Supported capitals have ship-specific jump, fighter, fleet hangar, maintenance, refitting and clone
  services. Capital Flex Armor and Shield Hardeners support all nine published variants and their resistance scripts.
  Ship and Standup fighter decks support their published attacks, support effects and secondary abilities. Controllers
  can move, recall and refuel squadrons, and recover abandoned fighters into an eligible ship hold.
  [Fighter abilities](protocol/capital-logistics.md#published-fighter-abilities) ·
  [Fighter deck lifecycle](protocol/capital-logistics.md#fighter-movement-recovery-and-refuelling) ·
  [Capital logistics](protocol/capital-logistics.md) · [Capital Flex hardeners](protocol/fitting.md#capital-flex-armor-and-shield-hardeners) ·
  [Upwell structures](protocol/structures.md)

### Ship and module completion program

The [ship content inventory](ship-content-coverage.json) records the generated snapshot of hull assembly and fitting
admission, capsule recovery and operational role checks for build 3662168. All 426 published ship types pass those checks.
All 3,984 published module types pass the checks for their role. That includes 3,974 capsuleer-fitted modules, six retired
Mining Foreman Links that convert to same-tier bursts in saved worlds, and four Lux weapons fired by their Drifter hosts.
[Published module eligibility](protocol/fitting.md#published-module-eligibility) ·
[Module validation](feature-audit-3662168.md#published-module-inventory-closure)

All 1,017 published charge types pass their coverage checks, including the three moon survey probes and the 15 Standup
missiles, bombs, scripts, fireworks and flak charges.
[Published charge eligibility](protocol/fitting.md#published-charge-coverage) ·
[Charge validation](feature-audit-3662168.md#published-charge-inventory-closure)

Obtainable production chains are tracked separately. The [Tech I inventory](tech-one-hulls.json) records the earlier
expansion cohorts. [Published hull completion](protocol/fitting.md#published-hull-completion)
See the [original coverage program](protocol/fitting.md#ship-content-coverage-milestone-1-november-7-2026) and the
[Tech II subcapital admission record](protocol/fitting.md#t2-subcapital-hull-admission-november-9-2026) for scope and evidence.

From the repository root, regenerate the reports with the installed catalog and absolute output paths.

```powershell
$catalog = Join-Path $PWD 'src/Eden.Server/data/catalog.sqlite'
$hulls = Join-Path $PWD 'docs/tech-one-hulls.json'
$coverage = Join-Path $PWD 'docs/ship-content-coverage.json'
dotnet run --no-build --artifacts-path artifacts/feature-tests --project src/Eden.Server -- --export-hull-coverage $catalog $hulls
dotnet run --no-build --artifacts-path artifacts/feature-tests --project src/Eden.Server -- --export-ship-content-coverage $catalog $coverage
```

## Protocol coverage

Legacy owner, corporation, faction and solar-system lookups now use the existing search indexes. The sovereignty map
reads current claims, and the client can read its own appearance, account PLEX balance and elapsed connection time.
[Route coverage](protocol/compatibility.md#legacy-directory-sovereignty-and-account-reads)

The client can initialize its visible fleet target tags and read the effective tax of an accessible industry facility.
QA clients can verify their synchronized planetary colony and list the mission templates Eden can offer through an agent.
[Route coverage](protocol/compatibility.md#fleet-facility-and-qa-state-reads)

The pinned client can now use existing Eden operations through keyboard steering, bulk target unlocks, fitting reads,
item location and asset safety quotes, solar-system lookup, corporation settings and recipient searches. The native
gateway can read the authenticated user's clone license and request the unclaimed achievement rewards page.
[Implemented routes and evidence](protocol/compatibility.md#routes-backed-by-existing-eden-operations)

Eden recognizes statically identified MachoNet routes from pinned build 3662168. Calls that reach the router's fallback
retain the native unsupported-destination error and identify known routes in verbose diagnostics. The
[client RPC inventory](client-routes/README.md) records missing handler candidates, compatibility routes and client call sites.
The [public gateway inventory](client-routes/gateway.md) covers the client protobuf request types and their adapters.
See the [route recognition record](protocol/compatibility.md#pinned-client-route-recognition-november-29-2026) for scope and verification.
