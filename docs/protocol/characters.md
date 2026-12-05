# Characters and skills

[Documentation](../README.md) / [Protocol index](../protocol.md)

Profiles, settings, training, clones, implants, redemption and interaction history.

These records preserve milestone evidence and historical observations. Dates, schema versions, test results and live acceptance apply to the recorded change; they do not establish acceptance of later changes.

## Contents

- [System menu account feedback](#system-menu-account-feedback)
- [Bonus Skill Point Weekend login campaign](#bonus-skill-point-weekend-login-campaign)
- [In-game New Eden Store account offers](#in-game-new-eden-store-account-offers)
- [Timed Omega and Multiple Character Training](#timed-omega-and-multiple-character-training)
- [Legacy owner and solar-system lookups](#legacy-owner-and-solar-system-lookups)
- [Own appearance and QA account name](#own-appearance-and-qa-account-name)
- [Character QA cohorts](#character-qa-cohorts)
- [Post-creation character appearance](#post-creation-character-appearance)
- [Prepared catalog for appearance saves, December 1, 2026](#prepared-catalog-for-appearance-saves-december-1-2026)
- [Fitting skill requirements](#fitting-skill-requirements)
- [Pinned achievement rewards and account license gateway reads](#pinned-achievement-rewards-and-account-license-gateway-reads)
- [Unclaimed achievement-reward read, November 29, 2026](#unclaimed-achievement-reward-read-november-29-2026)
- [Achievement character-score read, November 29, 2026](#achievement-character-score-read-november-29-2026)
- [Character equipped-title gateway read, November 29, 2026](#character-equipped-title-gateway-read-november-29-2026)
- [Corporation palette writes, November 29, 2026](#corporation-palette-writes-november-29-2026)
- [Docked progression items and skill queue refresh](#docked-progression-items-and-skill-queue-refresh)
- [Alpha skill queue activation errors](#alpha-skill-queue-activation-errors)
- [Clone jump station cache updates](#clone-jump-station-cache-updates)
- [Owned ship-logo entitlements, November 29, 2026](#owned-ship-logo-entitlements-november-29-2026)
- [Character equipped-title gateway read, November 29, 2026](#character-equipped-title-gateway-read-november-29-2026)
- [World skill training speed, November 21, 2026](#world-skill-training-speed-november-21-2026)
- [Ship Tree recent-skill lookup, November 15, 2026](#ship-tree-recent-skill-lookup-november-15-2026)

- [Player corporation banners in Character Show Info, November 13, 2026](#player-corporation-banners-in-character-show-info-november-13-2026)

- [Player-created portrait settings, November 12, 2026](#player-created-portrait-settings-november-12-2026)

- [Neocom skill startup, November 11, 2026](#neocom-skill-startup-november-11-2026)

- [Direct skill purchasing, November 11, 2026](#direct-skill-purchasing-november-11-2026)

- [Universal native search, November 9, 2026](#universal-native-search-november-9-2026)

- [Native redemption pairs and batched training queues, November 9, 2026](#native-redemption-pairs-and-batched-training-queues-november-9-2026)

- [Mining skill bonus configuration and search, November 9, 2026](#mining-skill-bonus-configuration-and-search--november-9-2026)

- [Skill editor and signed client packages, November 9, 2026](#skill-editor-and-signed-client-packages--november-9-2026)

- [Faction-warfare rank overview, November 8, 2026](#faction-warfare-rank-overview-november-8-2026)
- [Personalization SKIN license reads, November 8, 2026](#personalization-skin-license-reads-november-8-2026)
- [Pilot services subscription and checkout, November 8, 2026](#pilot-services-subscription-and-checkout-november-8-2026)
- [Character biomass (November 6, 2026)](#character-biomass-november-6-2026)
- [Activity rewards and character biomass](#activity-rewards-and-character-biomass)
- [Character interaction history (November 5, 2026)](#character-interaction-history-november-5-2026)
- [Private pilot Show Info notes (November 4, 2026)](#private-pilot-show-info-notes-november-4-2026)
- [Pilot Show Info header and tab startup follow-up (November 4, 2026)](#pilot-show-info-header-and-tab-startup-follow-up-november-4-2026)
- [Other pilot Show Info (November 4, 2026)](#other-pilot-show-info-november-4-2026)
- [Character settings](#character-settings)
- [Persistent task tracking](#persistent-task-tracking)
- [Persistent home stations and docked clone transfer](#persistent-home-stations-and-docked-clone-transfer)
- [Remote home station selection at corporation offices](#remote-home-station-selection-at-corporation-offices)
- [Upwell home stations](#upwell-home-stations)
- [Home station eligibility and native validation](#home-station-eligibility-and-native-validation)
- [Catalog agent directory and saved agents](#catalog-agent-directory-and-saved-agents)
- [Persistent personal jump clones](#persistent-personal-jump-clones)
- [Upwell jump clone bays](#upwell-jump-clone-bays)
- [Pochven NPC clone bays](#pochven-npc-clone-bays)
- [Persistent account redemption](#persistent-account-redemption)
- [Direct Expert System redemption](#direct-expert-system-redemption)
- [Persistent unallocated skill points](#persistent-unallocated-skill-points)
- [Persistent implants](#persistent-learning-implants)
- [Persistent cerebral accelerators](#persistent-cerebral-accelerators)
- [Combat boosters and implant modifiers](#combat-boosters-and-implant-modifiers)
- [Persistent skill extraction](#persistent-skill-extraction)
- [Persistent skill injectors](#persistent-skill-injectors)
- [Account profiles and trained skills, November 2, 2026](#account-profiles-and-trained-skills-november-2-2026)
- [Character-sheet attributes and biography, November 4, 2026](#character-sheet-attributes-and-biography-november-4-2026)
- [Skill training queue, November 2, 2026](#skill-training-queue-november-2-2026)
- [Local skill-plan gateway, November 2, 2026](#local-skill-plan-gateway-november-2-2026)
- [Character creation and first spawn, November 2, 2026](#character-creation-and-first-spawn-november-2-2026)
- [Initial corvette fitting](#initial-corvette-fitting)

## Own appearance and QA account name

Three calls expose the existing character appearance, recustomization state and authenticated account name.

| Route | Build 3662168 behavior | Eden reply |
| --- | --- | --- |
| `paperDollServer.GetMyPaperDollData(characterID)` | `paperdoll/client/service.pyj` sends one character ID at offsets 98–104. Both character creation containers call the wrapper when restoring a character's customization. | The same native doll data used for portrait rendering. Before selection the ID must appear on the authenticated roster. After selection it must match the selected pilot. |
| `charMgr.GetPaperdollState()` | `StationSvc.GetPaperdollStateCache` reads and caches the scalar at offsets 27–36. `paperdoll/common/state.pyj` defines the state values. | The selected pilot's current value, shared with its selection card. See [Post-creation character appearance](#post-creation-character-appearance). |
| `userSvc.GetUserName(userID)` | `ConnectionLoopTest.Current` passes `session.userid` at offsets 24–33 and prefills the connection test's username field. | The QA caller's authenticated account name, available in both account and pilot phases when the supplied ID matches that account. |

The [client RPC inventory](../client-routes/README.md) records the pinned archive hash. EVE.js **261108.1** uses the same
appearance data for its own-character and public portrait reads in `paperDollServerService.js` (SHA-256 prefix
`f56fbca51bcc`). Its `charMgrService.js` confirms the recustomization status values (SHA-256 prefix `82731fcebb67`),
and its `userService.js` confirms the account-name reply shape (SHA-256 prefix `ef2e6cded872`).
[EVE University character creator](https://wiki.eveuniversity.org/Character_Creator)

## Character QA cohorts

An opted-in host can assign a pilot to a test group so the stock client's F12 bug-report session context identifies the test
group when a tester prepares a report. Set `EDEN_CHARACTER_QA_COHORTS` on the host to a JSON array and restart it to load
the assignments. Each entry identifies an account, its character, and the configured test cohort IDs.

```json
[{"AccountId":1000001,"PilotId":90000001,"Cohorts":[1,2]}]
```

`charMgr.GetCohortsForCharacter()` takes no arguments. The resident world checks that the selected pilot belongs to the
authenticated account, and the reply carries that character's configured IDs as a Python list of integers. Unassigned
characters and hosts without QA cohort configuration return an empty list. See the [December follow-up](#pinned-character-search-cohort-clone-and-ship-tree-fixes).

Build 3662168 declares `testCohortComicSans` (1) and `testCohortPinkTest` (2) in `gatekeeper/const.pyj` (SHA-256 prefix
`17c1aa4a406f`). `gatekeeper/client/service.pyj` (`b926934e1ee7`) attaches the call to the selected character and
`gatekeeper/gatekeeper.pyj` (`0e0c9cf54538`) calls it with no arguments and caches the reply for that session.
`eve/client/script/ui/services/bugReporting.pyj` (`610c041fd514`) adds the returned IDs to the prepared report's session
context. EVE.js **261130.2** `charMgrService.js` (`91e413dd9e7f`) records the same selected-character route and list shape.
[Pinned client RPC inventory](../client-routes/README.md) · [CCP bug reporting guide](https://support.eveonline.com/hc/en-us/articles/13182733780764-Bug-Reports)

**Automated validation**

`Test-Feature.ps1` exact filter
`FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.CharacterQaCohortTests.NativeCharacterCohortsShowOnlyTheSelectedCharactersConfiguredQaAssignments`
passed 1/1 in 26.64s after a 36.26s build. It covers the native list shape, opt-in and default-disabled startup, character
switches, account and phase isolation, and rejected configuration IDs.

The `Test-Feature.ps1` class filters for `CharacterQaCohortTests`, `PilotLoginTests`, `PilotBindingsTests`,
`ClientActivityTests`, and `CharacterCreationTests` passed 26/26 in 20.98s after a 1.38s build. Client route classifier
tests passed 21/21 in 0.79s.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

None.

## Post-creation character appearance

The docked character customization screen supports cosmetic and portrait edits. The limited save retains the original
body and face sculpts and skin tone. A body resculpt certificate grants the full editor, which can also change gender.
The editor preserves name, race and bloodline. The save resolves clothing and backdrop type IDs from the pinned
`character_resources` and `character_portraitresources` catalog datasets, then checks the pilot's current item hangar
and wardrobe under the World owner. [CCP character resculpting and clothing](https://support.eveonline.com/hc/en-us/articles/203267841-Character-Resculpting-and-Clothing)

| Route | Pinned client evidence | Eden behavior |
| --- | --- | --- |
| `paperDollServer.UpdateExistingCharacterLimited(characterID, doll, portrait, dollExists)` | `CCSvc.UpdateExistingCharacterLimited` clears the sculpt list and submits the native doll and portrait records at offsets 49–64. | Validate the selected pilot and submitted records, restore the original base appearance, and save the new cosmetic and portrait data. An open resculpt remains available. |
| `userSvc.ActivateCharacterReSculpt(itemID)` | `menuFunctions.ActivateCharacterReSculpt` sends the confirmed item ID at offset 73. `menucheckers/itemCheckers.pyj` accepts the two types in `inventorycommon/const.pyj`, 34132 and 89956. | Consume one certificate from the pilot's current item hangar or active ship cargo and publish the inventory and `OnCharacterHandler` cache updates. Retrying the same activation while the resculpt is open leaves the stack unchanged. |
| `charUnboundMgr.UpdateCharacterGender(characterID, genderID)` and `paperDollServer.UpdateExistingCharacterFull(characterID, doll, portrait, dollExists, flush=True)` | `CCSvc.UpdateExistingCharacterFull` sends gender first, then the four positional fields and the `flush` keyword at offsets 12–21 and 57–78. | Stage the gender on the selected session. Commit gender, appearance, portrait and the used entitlement together; the client cache then returns to the cosmetic state. |
| `charUnboundMgr.UpdateCharacterBloodline(characterID, bloodlineID)` | The alternate creation container passes the existing bloodline through `CCSvc.UpdateExistingCharacterBloodline` at offset 12. | Confirm the selected pilot's current bloodline. |

`paperdoll/common/state.pyj` defines 0 for cosmetic editing and 1 for a resculpt. `GameUI.GoCharacterCreationCurrentCharacter`
offers a resculpt for state 1 and otherwise opens the limited editor. `StationSvc.OnCharacterHandler` clears the cached state.
The selection card uses the same persisted value across logoff and restart. The renderer continues reading the updated doll
and portrait through the existing native replies.

Build 3662168 defaults `enable_new_character_creation` to false in `ui/login/feature_flag.pyj`. The alternate container
passes the existing bloodline, then invokes the full save helper without the gender argument that the pinned helper signature
requires. Eden supports the default creator path and the alternate container's bloodline confirmation RPC.

Inert source inspection used build **3662168**, archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. The skin tone uses color-location ID 5 from
`res:/staticdata/character_colorlocations.fsdbinary`, MD5 `d6e1ad464d4b54899921c1dc6be7b71a`. EVE.js **261108.1**
`paperDollServerService.js` and `characterResculpt.js` confirm the limited/full split and inventory/state flow
(SHA-256 prefixes `f56fbca51bcc` and `2707d4164fba`). [Pinned route inventory](../client-routes/README.md) ·
[EVE.js reference](https://github.com/evejs-emu/evejs)

**Automated validation**

`CharacterAppearanceServiceTests.NativeAppearanceSavesPreserveCosmeticRestrictionsAndSpendOneDurableResculpt`
exercises selected-pilot routing, cross-character rejection, preservation of sculpts and skin tone, apparel/backdrop
ownership, atomic gender and portrait saves, retry behavior, inventory notifications and checkpoint reopen.
The two exact methods covering appearance and timed Omega safety passed. The build took 14.05 seconds and the test run
took 8.54 seconds.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

In the docked customization screen, save a different portrait and cosmetic changes. Activate a body resculpt certificate,
decline the offer once, then select the full editor and confirm the saved body and portrait after reconnecting.

### Prepared catalog for appearance saves, December 1, 2026

Docked cosmetic and resculpt saves resolve apparel and backdrop ownership through the prepared catalog. The runtime now
loads `client/character_resources` and `client/character_portraitresources`, which are already present in the pinned
build 3662168 catalog. `NativeAppearanceSavesPreserveCosmeticRestrictionsAndSpendOneDurableResculpt` passed with the
prepared catalog, covering both ownership errors, successful saves and checkpoint reopen. The catalog setup policy suite
checks that runtime preparation covers generated source lookups.
[Pinned catalog source manifest](../../tools/catalog/build-3662168.json)

## Fitting skill requirements

Build 3662168's `eve/devtools/script/dna.pyj`, `Ship.SkillCheck` at offset 159, passes one type ID to
`dogmaIM.GetRequiredSkillLevels`, then iterates the returned dictionary of skill type IDs and required levels.
Eden serves that integer dictionary from the cached `requiredskillsfortypes` catalog, including its existing dogma
attribute fallback. The route uses the selected-pilot gate and reads catalog prerequisites independently of the pilot's
current skill levels. See the [pinned route inventory](../client-routes/README.md).

EVE.js 261108.1 `services/dogma/dogmaService/requiredSkillLevels.js` (SHA-256 prefix `1413cf389d48`) confirms the
native dictionary shape. The legacy `CharStartTrainingSkill` route supplies a skill inventory item ID and location in
`SkillsSvc.Train` at offset 103. Eden's pinned `CharacterSkillEntry` projection is keyed by skill type, so that route
still needs a verified mapping from legacy item identity. [EVE University skills and learning](https://wiki.eveuniversity.org/Skills_and_learning)

## Pinned achievement rewards and account license gateway reads

Build **3662168** calls `eve_public.achievement.reward.api.GetUnclaimedRequest` with a `Page` at field 1.
`AchievementRequestMessenger.get_unclaimed_rewards_request` in `achievement_system/client/repository/message_bus/request_messenger.pyj`
constructs that request at offsets 0–24 and reads the repeated rewards and next-page token at offsets 139–409. The
generated `eveProto/generated/eve_public/achievement/reward/api/requests_pb2.pyj` descriptor places rewards at field 1
and the next page at field 2. Eden serves the current empty achievement reward collection with the exact response type,
an empty page and no continuation. The legacy compatible read remains available. A malformed nested page returns 400.
Achievement progression and claims still require their own saved state.

`PublicUserLicenseRequestMessenger.get_user_license_request` in `user_licenses/client/messenger/request_messenger.pyj` creates
`eve_public.user.license.api.GetRequest` at offsets 0–18. The `UserLicenseType` class in
`user_licenses/client/user_license_type.pyj` names the license `eve_clonestate_omega`.
Eden uses the authenticated account from the gateway session to read its saved clone grade. An unauthenticated
request receives 401. An Alpha account or a different license type receives 404. An Omega account receives the
pinned `GetResponse` with `license.expiry_date` and `license.last_modified`. The client uses `datetime.fromtimestamp` in
`user_licenses/client/user_license.pyj` (`UserLicense.build_from_proto`, offsets 21–63), so the gateway uses a fixed
2999-12-31 UTC display expiry within the Windows timestamp range. The Unix epoch is stable last-modified metadata.
Saved Omega status retains its permanent gameplay semantics. [Microsoft C runtime date limits](https://learn.microsoft.com/en-us/cpp/c-runtime-library/reference/localtime-localtime32-localtime64)
· [EVE University clone states](https://wiki.eveuniversity.org/Clone_States)

Evidence comes from inert inspection of the original archive with SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. EVE.js **261108.1** uses the same reward payload
type in `achievementGatewayService.js` (SHA-256 prefix `bbf7f414f1ce`) and the same user license payload type in
`publicGatewayLocal.js` (`2af418ccfcdf`). The pinned generated user license descriptors provide the message fields.
[Gateway inventory](../client-routes/gateway.md) · [EVE.js reference](https://github.com/evejs-emu/evejs)

**Automated validation.** Both gateway methods passed in the exact-filter run (9.84 seconds for the run).
The filter selected `GatewayRequestsTests.PinnedAchievementRewardReadReturnsAnEmptyPageAndValidatesNestedPayload`
and `GatewayRequestsTests.UserLicenseReadUsesTheAuthenticatedAccountsSavedCloneGrade` alongside the other route reuse
checks. The gateway audit classified both names as handler candidates after the change, and CSharpier checked the changed
C# and project files.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Unclaimed achievement-reward read, November 29, 2026

The original compatibility read used `eve_public.achievement.api.GetUnclaimedRewardsRequest` and returned a successful
empty protobuf response or a bad-request status for malformed data. Build 3662168 requests
`eve_public.achievement.reward.api.GetUnclaimedRequest` to update the Neocom achievement badge. Eden does not issue or
persist rewards for the newer achievement system, so this read returns an empty `GetUnclaimedResponse` instead of
`Not Implemented(501)`. It does not award, claim, or imply support for achievements. Malformed protobuf data still
receives a bad-request status. The
[pinned gateway follow-up](#pinned-achievement-rewards-and-account-license-gateway-reads) records the exact current
request name used by the Neocom achievement badge.

The pinned login capture showed the earlier handler targeting a different API and method; the exact reward endpoint is
now handled alongside the legacy compatibility read.

**Automated validation.** `UnclaimedAchievementRewardsReturnAnEmptyPagedResponse` verifies the native page request,
empty response type and payload, and malformed-message rejection.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Achievement character-score read, November 29, 2026

The achievement chip requests `eve_public.achievement.showcase.api.GetCharacterScoreRequest` while caching a
character's score. Eden does not track the newer achievement system, and the pinned client explicitly treats a
404 response as “No Progress” with score zero. The gateway now validates the character identifier and returns
404 for a valid score request instead of 501; absent identifiers and malformed protobuf data receive 400. This
avoids presenting an invented success response or implying achievement tracking is implemented.

**Automated validation.** `CharacterAchievementScoreUsesNotFoundForNoProgress` verifies the native request route,
404 no-progress behavior, missing-target rejection and malformed-input rejection.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Character equipped-title gateway read, November 29, 2026

The client requests `eve_public.cosmetic.character.title.api.GetEquippedForCharacterRequest` while caching a
character's equipped title. Eden does not persist character titles, so this read now returns the native
`GetEquippedForCharacterResponse` with `no_title = true`; it does not invent an equipped title or make title
ownership, equip, or revoke operations appear supported. Malformed requests and requests without a target or
active character are rejected as bad requests.

**Automated validation.** `Eden.Protocol.Tests.Gateway.GatewayRequestsTests.EquippedCharacterTitleReadReturnsAnExplicitEmptyState`
covers the successful empty reply and malformed input.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Alpha skill queue activation errors

Build **3662168** sends `SaveNewQueue(queueInfo, activate=activate)` from
`eve/client/script/ui/services/skillQueueSvc.py` at lines 143–163. The client keeps the edit transaction open for
`SkillInQueueRequiresOmegaCloneState` and `SkillInQueueOverAlphaSpTrainingSize`. In
`eve/client/script/ui/skillPlan/skillQueuePanel/skillQueuePanelNew.py` at lines 319–341, the latter opens the Alpha
training-limit message and retries the save with `activate=False`. The original archive bytecode confirms the call and
both error names. The reconstructed `clonegrade/const.py` defines the limit as 5,000,000 skill points.

Eden now returns these two named `UserError` replies from `@skills.SaveNewQueue`. The cap error carries a numeric
`limit`; the Omega requirement carries an empty dictionary. The EVE.js **261108.1** comparison uses the same error
names and payloads in `skills/training/skillQueueRuntime.js` (SHA-256 prefix `a78228e3ea5f`). The server applies
its existing queue and clone-grade rules, so a dismissed activation can be saved as a paused queue.
[EVE University skill training reference](https://wiki.eveuniversity.org/Skills_and_learning)

The decompilation report and original archive match SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
`AlphaQueueActivationReturnsTheNativeErrorAndAllowsAPausedSave` covers both errors, the Blue payload, unchanged queue
and history after a rejection, and a paused retry in the resident world.

## Docked progression items and skill queue refresh

Learning implants, cerebral accelerators and skillbooks can be used from the active ship's cargo or the
personal Item Hangar where the pilot is currently docked. When the pilot docks at an Upwell structure, these
operations use that structure's hangar and reject items left at the previous NPC station.
[EVE University skills and learning](https://wiki.eveuniversity.org/Skills_and_Learning) ·
[EVE University medical boosters](https://wiki.eveuniversity.org/Medical_Boosters)

`GetSkillQueueAndFreePoints` now reports externally removed skills before acknowledging the new revision.
It uses the same `OnServerSkillsRemoved`, queue and brain updates as the background poll and
`GetFreeSkillPoints`. Otherwise the queue read could hide the revision from the next poll while the native
skills window kept a removed skill. The pinned skill service and archive hash are recorded under
[persistent unallocated skill points](#persistent-unallocated-skill-points).

EVE.js 261108.1 returns the same queue and balance tuple in `skillMgrService.js` (SHA-256
`64d7e60fc25c835cbb87c535bc10758afade4d17b23ce163bb8ded3c37451b5f`). Its `implantsAndBoosters.js`
(SHA-256 `68f27ea25720dbace4bbd9787afb0d0a5d52ef7c3859c986eb98dedef49d27f9`) includes the matching
`InjectImplant` and `UseBooster` calls. The resident regressions check hangar ownership and item consumption,
and the selected-session regression checks the removal notification and subsequent poll.

## Character equipped-title gateway read, November 29, 2026

The client requests `eve_public.cosmetic.character.title.api.GetEquippedForCharacterRequest` while caching a
character's equipped title. Eden does not persist character titles, so this read now returns
`GetEquippedForCharacterResponse` with `no_title = true`; it does not invent an equipped title or make title
ownership, equip, or revoke operations appear supported. A request may name a character directly or use the
active character from its authoritative context. Malformed requests and requests without either target are
rejected as bad requests.

**Automated validation.** `Eden.Protocol.Tests.Gateway.GatewayRequestsTests.EquippedCharacterTitleReadReturnsAnExplicitEmptyState`
passed. It verifies the native response type, explicit empty state, request identity, malformed protobuf and missing target.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Owned ship-logo entitlements, November 29, 2026

The Character Sheet emblems panel requests `eve_public.entitlement.character.GetAllRequest` through the public
gateway. Eden does not currently store corporation/alliance ship-logo entitlements, so this authenticated
character-scoped read returns a typed `GetAllResponse` with an empty `entitlements` list instead of HTTP 501.
It does not infer logo entitlements from ship SKIN licenses or add grant/revoke behavior. Missing account or
active-character context is unauthorized; malformed protobuf is rejected.

EVE.js `evermarksGatewayService.js` and `evermarksGatewayProto.js` at commit
`a57aa32437710af8e2eb2e1360fbc88b8b65c42f` confirm the request and response type, repeated entitlement field,
and corporation/alliance logo variants.

**Automated validation.** `Eden.Protocol.Tests.Gateway.GatewayRequestsTests.OwnedShipLogoEntitlementReadReturnsAnEmptyAuthenticatedCollection`
checks the exact response type and payload, empty list, authentication/context requirements and malformed input.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## World skill training speed, November 21, 2026

The active `progression.trainingSpeedMultiplier` scales SP per minute after the primary and secondary learning attributes and
the clone-grade modifier. It also scales each period of a level that crosses a cerebral accelerator expiry. Skill ranks,
level thresholds, clone restrictions and SP awards follow their existing rules.

Queue rows and any rate periods retain their saved times across restart. Subsequent scheduling uses the active configuration.
Saving an active queue with the same head retains that head's deadline while scheduling its tail. Pausing banks whole SP at
the saved rate, and resuming schedules the remaining levels at the active rate. Queue changes persist through resident-world
checkpoints.

Inert inspection of the build **3662168** archive (SHA-256
`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`) confirms that `GetSkillTrainingTimeCalculator`
uses character attributes and deducts expired booster bonuses locally. The skill service and skill group controller also
calculate SP per minute for display. The signed login adapter scales the rate used by those three paths. The neural remap
editor still consumes actual character attributes. Queue rows carry saved timestamps and fractional booster-period data
for progress and duration estimates. A draft keeps the saved active head's timeline when the head remains in place, and
estimates new or reordered entries at the current rate. The pinned catalog lists Perception, Willpower and rank 1 for
skill type 3327 under dogma attributes 180, 181 and 275.

The EVE.js build 3396210 reference uses a server rate in `skillTrainingMath.js` and scales reported learning attributes in
`skillTrainingSpeed.js` for client estimates. The inspected `skillTrainingSpeed.js` SHA-256 is
`1221EA51CE15770CFEACFACD238CD5CFB3A5367512D1B3403EDB86D84D726F08`. [EVE University training formula](https://wiki.eveuniversity.org/Skill_training#Effects_on_skill_training)

**Automated validation**

The solution built in 26.60 seconds with zero warnings or errors. The focused run passed 179 tests in 90 seconds with
`EDEN_TEST_CLIENT_ROOT` set to the pinned build. Class filters covered `WorldSettingsPageTests`, `WorldConfigurationTests`,
`TrainingRulesTests`, `PilotTrainingTests`, `PilotSkillBookTests`, `BoosterTimingTests`, `BoosterMutationTests`,
`CharacterSheetTests`, `CloneGradeTests`, `FreeSkillPointTests`, `SkillInjectorLifecycleTests`, `CharacterSheetServiceTests`,
`BoosterServiceTests`, `ImplantServiceTests`, `FreeSkillPointServiceTests`, `TrainingSpeedClientTests`, `FreePointClientTests`,
`ConcordOverviewTests`, `PilotLoginTests` and `PlanetaryClientTests`. Exact method filters also covered the rendered settings
page, revision save and export, repeated Blazor saves, training with booster expiry and clone changes, implant-driven queue
rebasing and startup on a new save. The catalog and formatting policy suites passed 8 and 9
checks respectively. Formatting and diff checks passed. The milestone sequence took 157 seconds. Client adapter checks ran
headlessly.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

None.

## Player corporation banners in Character Show Info, November 13, 2026

The reported Character Show Info window drew the pilot name, security status and corporation standing, then stopped
before the membership section and tabs. Build **3662168** calls `CheckReconstructCorpBanner` at that point for a pilot
in a player corporation. The banner synchronously requests the corporation palette through the public gateway.
`corpColorsSvc.get_colors` uses `eve_public.cosmetic.corporation.palette.api.GetOwnRequest` when the viewer belongs to
that corporation and `GetRequest` for other viewers. Eden returned 501 for both. The pinned
`ResponseChannel.receive` raises a gateway exception for non-200 responses before the color messenger reaches its
404 fallback.

Both gateway reads now return the saved corporation's first logo color as 8-bit RGB, with the native default white
for unset or unrecognized logo colors. The response explicitly marks secondary and tertiary colors absent. The
same-corporation route reads the public corporation of the active pilot named in the request envelope. The request
identity is used only to look up public data. `SetRequest` saves submitted 8-bit RGB values separately from logo
color catalog IDs, records the modifying pilot and timestamp, and returns the native empty `SetResponse`. Only
corporation directors may edit the palette; malformed channels or incomplete color choices are rejected rather than
truncated or silently defaulted. The palette is stored in the existing corporation details JSON, so no schema
migration is required.

Inert inspection used the pinned archive SHA-256
**37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Relevant paths include
`characterInfoWindow`, `infoContentBase`, `corp_color_banner_base`, `corpColorsSvc`, `corpColorsRequestMessenger`,
`publicGateway/grpc/requestBroker`, `appConst` and the public gateway and palette protobuf descriptors. The local
evejs **261108.1** reference `corpColorsGatewayService.js` (SHA-256
**4C235140CA1A951328A46A868A53683DACF697C98F39135C1C716DB3EF19F019**) corroborates the two read routes.
The [EVE University patch notes](https://wiki.eveuniversity.org/UniWiki%3APatch_Notes/Patch_Notes_-_Version_23.02)
record the palette's addition to Character and Corporation Show Info.

**Automated validation** — The exact
`FullyQualifiedName=Eden.Protocol.Tests.Gateway.GatewayRequestsTests.PlayerCorporationShowInfoReceivesTheNativeBannerPalette`
filter reproduced 501 in all three cases against the original handler (build 11.47s, tests 14.42s). All three passed
with the fix (build 6.22s, tests 6.98s). The test sends the pinned nested request fields through protobuf decoding
and checks the response type, correlation identifiers and color bytes.

The focused filter below passed **113 tests in 58s**, including malformed and missing palette targets and the
existing character, corporation and gateway reads. Tool and solution restore, the solution build with zero
warnings or errors (6.07s), both Python policy suites (8 catalog and 9 formatting tests), and formatting
verification passed in 122.44s total. The full .NET suite was outside the requested scope.
After integrating main through `5b694773`, the same 113 tests passed in 1m 13s. The build, both Python suites,
formatting and diff checks passed in 137.91s total, including tool and solution restore.

```text
FullyQualifiedName~Eden.Protocol.Tests.Gateway|FullyQualifiedName~CharacterSheetServiceTests|FullyQualifiedName~CorporationShowInfoTests|FullyQualifiedName~CorporationPublicInfoTests|FullyQualifiedName~CorporationSelectionTests|FullyQualifiedName~CorporationRoleTests|FullyQualifiedName~CorporationContactsTests|FullyQualifiedName~PilotServicesTests
```

**Live acceptance** — Not performed. Agent client testing is disabled.

**Optional maintainer checks** — After updating the server, open Character Show Info for a player-corporation member
from both a corp mate and an outside pilot. Confirm the corporation banner, membership and tabs render.

## Corporation palette writes, November 29, 2026

The client reported `SetRequest` returning 501 when a corporation director saved custom brand colors. The public
palette gateway now accepts `SetRequest`, validates all RGB channels as 8-bit values and requires an explicit
secondary and tertiary color or the corresponding `no_*_color = true` choice. The director-authorized write stores
custom RGB independently of the logo's catalog color IDs, records the modifier and timestamp, and returns the
native empty `SetResponse`. Subsequent `Get` and `GetOwn` reads return the saved colors; `GetOwn` includes the
modifier and timestamp. Existing corporations without a custom palette continue to derive the banner colors from
their saved logo.

**Automated validation.** `FullyQualifiedName~GatewayRequestsTests` passed **32 tests** in 10 seconds. Coverage
includes exact palette readback after writing, director authorization, missing identity, incomplete colors,
out-of-range channels and native response shapes. The format check passed across 3,378 files, and `git diff --check`
passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Player-created portrait settings, November 12, 2026

Build 3662168 stores submitted portrait settings with tuple fields `cameraPosition` and `cameraPoi` and a
nested `poseData` dictionary. Read-only inspection found this shape in all seven submitted player portraits
in the local checkpoint. In `evephotosvc/scenePortraitRenderer.pyj`, `Render` reads individual camera components
from a truthy settings object. Missing attributes abort the render. The simulated pilots in the same save
have no submitted settings and therefore use the renderer's default camera.

The `GetPaperDollPortraitDataFor` reply now exposes the flattened camera and pose fields defined by
`paperdoll/common/npc.pyj` for the scene renderer. It carries the submitted field of view, backdrop and
lighting metadata. Existing creator payloads remain in the save. The cross-account portrait test exercises
the native reply shape from a reopened world and checks that the original submitted bytes are still saved.
The original archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
[EVE University Character Creator](https://wiki.eveuniversity.org/Character_Creator)

**Automated validation.** The exact test filter was
`FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.CharacterPortraitTests.PortraitBatchAndPublicProfileWorkBeforeSelectionAndAcrossAccountsAfterReopen`.
All five portrait cases passed in the focused in-process xUnit run, including the signed adapter in the
pinned Python interpreter. [Build and validation results](social.md#local-presence-and-station-guest-snapshots-november-12-2026)

**Live acceptance.** Agent client testing was not performed.

**Optional maintainer checks.** Reopen the client and compare a player-created portrait on the selection
card and in another account's Local or Guests list.

### Creator image cache follow-up

The follow-up Local screenshot showed one rendered simulated pilot and blank portraits for three
player-created pilots. The corresponding three creator JPEGs were present in the staged client's
`cache:/Pictures/Characters` directory. Its scene portrait directory contained the bot's image and no
image for those three players. Build 3662168's `EvePhoto.AddPortrait` writes the chosen JPEG under the
character ID at 512 and, when available, 256 pixels. Eden's photo adapter bypassed that directory.

The adapter now checks the creator image before requesting a scene render. The 32-pixel Local and Guests
entries can use the existing larger JPEG. On a cache miss, a sprite with a completion callback receives
the placeholder texture while `GetPortrait` returns None, which keeps the native `GetOwnerLogo` caller
subscribed for completion. The scene queue's completion signal publishes `OnPortraitCreated` for other
rows waiting for the same character. Clients without the JPEG still use the saved doll. The portrait
reply maps an unset modifier variation to the zero sentinel tested by native `ApplyDBRowToDoll`, and the
creator's stored bytes retain the submitted form.

**Automated validation.** The pinned adapter check covers a 32-pixel request using an existing 512-pixel
creator JPEG, placeholder and completion handling, and the scene path for cache misses. Cross-account batch
and single RPCs verify modifier normalization and saved-byte preservation.
[Build and validation results](social.md#missing-rows-follow-up)

**Live acceptance.** Agent client testing was not performed.

## Neocom skill startup, November 11, 2026

The maintainer reported that the skill tree would not open, followed by several parallel Neocom bars in the supplied
screenshot. The recent free-point adapter incorrectly accessed `skillsvc.sm` when silently refreshing an initial or increased
SP balance. Build 3662168's `ServiceManager.__init__` places the service manager in **`__builtin__.sm`**; `skillsvc` does not
export that attribute. The adapter now uses the same built-in `sm.ScatterEvent` lookup as the native setter. It still updates
the local balance and sends `OnFreeSkillPointsChanged_Local`; passive activity refreshes remain silent, explicit reward
notifications retain their native behavior, and the saved-time corrections remain installed.

The failure is reproducible without starting the game: native `ButtonSkills.UpdateSkillData` requests `skillqueue`, whose
`Run` calls `PrimeSkillQueue`; with saved unallocated points, that calls the patched setter and raises
`AttributeError: 'module' object has no attribute 'sm'` before queue startup completes. This interrupts the Neocom skill-button
startup path. The screenshot establishes the reported duplicate-bar symptom; automated checks do not establish native layout
or input acceptance. No settings reset, account-data change, new Neocom implementation or client archive rebuild is required.
The server supplies the corrected signed expression at the next login after updating/restarting the host and fully reopening
the client.

**Sources.** Original build-3662168 archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, inspected inertly:
`carbon/common/script/sys/serviceManager.pyj`, `ServiceManager.__init__`;
`eve/client/script/ui/services/skillsvc.pyj`, `SkillsSvc.SetFreeSkillPoints`;
`eve/client/script/ui/services/skillQueueSvc.pyj`, `Run` and `PrimeSkillQueue`;
`eve/client/script/ui/shared/neocom/neocom/buttons/buttonSkills.pyj`, `ButtonSkills.UpdateSkillData`.
[EVE University's Neocom guide](https://wiki.eveuniversity.org/Neocom) documents skill/character-sheet access; exact startup
and built-in lookup behavior come from the pinned client. The local reference engine has no equivalent signed UI adapter.
Existing Blue/transport behavior is unchanged.

**Automated validation.** The earlier test fixture incorrectly supplied `skillsvc.sm`, hiding the bug. The revised fixture
exposes only the native built-in manager and reproduces the exception before the fix, then passes afterward. The first
harness attempt required correcting the native `Run(None)` argument before reproducing that exception. The pinned test now
exercises 18 initial/saved-SP and active/idle queue combinations, each with three repeated skill-button reads, and retains
the existing preview, silent-refresh, explicit-reward and repeated-installation checks. A separate ordinary test exercises
the signed adapter with built-in services and no client installation, so the lookup regression also runs by default.
The exact native method filter was
`FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.FreePointClientTests.NativeFreePointPreviewAndNeocomStartupUseBuiltinServices`.
It passed after the fix (2.51 seconds build, 2.49 seconds test command); the ordinary startup regression passed separately
(4.47 seconds build, 2.46 seconds test command). The neighboring development run passed 66 cases in 23.25 seconds after a
1.40-second build. The final root sequence passed tool/solution restores, a zero-warning/error build, **100 focused tests**
(zero skipped, 21-second runner duration), **8 catalog** and **9 formatting policy cases**, formatting verification
(**1,683 files**, 140-character limit), documentation link/unique-anchor checks and `git diff --check`. It took
**50.94 seconds**, with `EDEN_TEST_CLIENT_ROOT=E:\EdenDev\3662168`. Final filter:
`FullyQualifiedName~FreePointClientTests|FullyQualifiedName~FreeSkillPoint|FullyQualifiedName~PilotLoginTests|FullyQualifiedName~ConcordOverviewTests|FullyQualifiedName~Portrait|FullyQualifiedName~PresenceList|FullyQualifiedName~SkillPurchase|FullyQualifiedName~Eden.Protocol.Tests.Hosting`.
Failure, correction and final TRX reports are retained under ignored `artifacts/neocom-startup-20261111/`.
No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** After updating/restarting the server and fully reopening the client, verify one Neocom bar
and open the skill tree/queue with saved unallocated SP. Confirm a passive reward refresh remains silent.

## Direct skill purchasing, November 11, 2026

The reported client dialog was `Invalid Packet Destination: Unsupported local call @skills.PurchaseSkills`.
The selected-pilot skill handler now accepts one Python list of skill type IDs and returns a Python list of the purchased IDs.
Successful purchases immediately inject each skill at level zero and zero SP, emit `OnServerSkillsChanged` and `OnAccountChange`,
and retain the ordinary training prerequisites. Purchasing works while docked or in space and creates no inventory skillbook.

The server requires a published skill with a positive finite training rank and base price, eligible under pinned catalog type
list **93**. Category, group and type inclusions/exclusions use the existing native type-list rules. Prices use catalog base
price plus **30%**, rounded to integer cents per skill; testing-market one-ISK pricing does not replace this character-sheet price.
Duplicate, invalid, unavailable or already-injected skills reject the batch. Empty lists return an empty list without changes.
The wallet debits, per-skill `Skill Purchase` journal entries (**141**, with skill type references), skill rows and injection task
progress commit in one transaction. Insufficient funds, competing requests and failed writes cannot charge for unlearned skills.
No schema migration is needed: journal entries use the existing service-payment ledger.

**Sources.** Inert inspection of original build-3662168 archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`:
`characterskills/client/purchase.pyj`, `SkillPurchaseContext.send_skill_purchase_request` passes the type list and extends its
purchased list with the reply; `characterskills/common/purchase.pyj`, `get_direct_purchase_price` uses base price and 0.3 tax;
`evetypes/__init__.pyj`, `IsSkillAvailableForPurchase`, uses publication and the list ID from `evetypes/const.pyj`;
`appConst.pyj` identifies `refSkillPurchase = 141`.
[EVE University's skills guide](https://wiki.eveuniversity.org/Skills_and_learning) describes remote injection, the 30% premium
and learning skills at level zero before satisfying training requirements. The reference `evejs`
`server/src/services/skills/skillbooks/skillbookRuntime.js` was consulted as a behavior cross-check (local snapshot SHA-256
`b3b516533689a5785dd371fd21a23b0c8605debf4ef87f449776aad1e3dd2cf9`; checkout has no Git metadata).
Its broader positive-base-price eligibility is superseded here by the pinned client's explicit type list. Existing Blue adapters
are reused; no serialization, transport or Destiny behavior changed.

**Automated validation.** The initial exact-method regression passed (one test; 7.50 seconds build and 7.63 seconds test command).
The first combined development run passed 55 cases in 19.11 seconds after a 4.62-second build. An initial test compile failed on
collection-expression arguments to the router's object boundary; explicit tuple arrays corrected it before those passing runs.
The root sequence passed tool/solution restores, a zero-warning/error solution build, **144 focused .NET cases** (26 seconds),
both Python policy suites (**8 catalog**, **9 formatting**), formatting verification (**1,682 files**, 140-character limit),
documentation links/unique anchor and `git diff --check`. Root validation took **58.98 seconds**. The filter was
`FullyQualifiedName~SkillPurchase|FullyQualifiedName~PilotSkillBookTests|FullyQualifiedName~PilotTrainingTests|FullyQualifiedName~Eden.Protocol.Tests.Market.MarketTests|FullyQualifiedName~EconomicLifecycleTests|FullyQualifiedName~TaskTrackingTests|FullyQualifiedName~TaskTrackingServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`.
The exact first filter was
`FullyQualifiedName=Eden.Protocol.Tests.Persistence.SkillPurchaseTests.DirectPurchaseInjectsAtZeroAndPersistsChargesWithoutCreatingBooks`.
No full .NET suite was requested or run.

Main advanced during development. After merging `87c572a8` into the task branch, the complete root sequence passed again in
**87.45 seconds**: **166 .NET tests passed**, with one optional `FreePointClientTests` case skipped because
`EDEN_TEST_CLIENT_ROOT` was unset; the zero-warning/error build, **8 + 9 Python policy cases**, and formatting verification
(**1,683 files**) passed. The integrated filter was the root filter above plus
`|FullyQualifiedName~FreeSkillPoint|FullyQualifiedName~FreePointClient`. Test reports were preserved in ignored
`artifacts/skill-purchase-20261111/` in the main checkout before task-worktree removal.

**Live acceptance.** Not performed; agent client testing is disabled. The supplied error screenshot is report evidence,
not acceptance of this implementation.

**Optional maintainer checks.** Buy an eligible missing skill from the character sheet and verify its skill row and wallet
entry; try **Buy and Train** to verify the native dialog and queue presentation.

## Mining skill bonus configuration and search — November 9, 2026

A maintainer reported an incorrect custom mining bonus with a Miner II at skill level V. The screenshot selected online effect `1882` with miningAmountBonus `434 = 20`. Read-only inspection of the saved and published definition confirmed that sole effect and no level-scaling rule, despite its description promising 20% per skill level. The report did not include measured before/after yields, so the exact displayed or collected discrepancy remains unestablished.

Pinned build-3662168 effect `1882` is a category-4 online-module percentage rule. The skill recipe uses category-0 effect `389` to multiply attribute `434` by trained level and effect `391` to apply that percentage to mining amount `77` on equipment requiring Mining `3386`. A flat 20% application stays 20% at V; 20% per level contributes 100% at V. The existing authoritative graph and outbound native brain literals have a Miner II regression for the repaired definition. Description text has no gameplay effect.

Authoring now offers supported category-0 passive effects and rejects online/active/targeted module rules. Existing values remain visible for review. **Use per-level ore mining yield bonus** retains the percentage and replaces equivalent application rules, including `1882`, before adding `389`/`391`. This prevents the old recipe action from stacking both applications. Other values and unrelated effects remain intact. Published packages and running saves are not automatically rewritten; save/publish the repaired definition and restart through the normal package workflow.

Search combines words across names, descriptions and gameplay aliases, prioritizes IDs/names, and shows clickable results below the input. `mining yield` finds the application and scaling rules. The sidebar also searches descriptions and preserves full paging. Search indexes share immutable choice collections and perform no SQL or fitting calculations after choices are loaded.

Sources: inert inspection of pinned `eve/common/script/dogma/effect.pyj`, including `BrainEffect`, `GetLiteralKey`, `ResolveValue` and `ApplyBrainEffect`'s LRS dispatch. Original archive SHA-256: `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`; those module bytes were verified unchanged in the installed skill package. The LRS record carries an explicit percentage and selector; its skill IDs do not implicitly multiply the value by level. Consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), `ReadObjectNewobj`, for unchanged native-object preservation. No codec or transport changed. [EVE University's mining-yield guide](https://wiki.eveuniversity.org/Mining_Yield) describes ordinary per-level skill bonuses and other yield multipliers; the effect IDs/operators come from the pinned catalog.

**Automated validation:** Tool restore, solution restore and build passed with zero warnings/errors. The focused filter below passed 78 tests, with one optional pinned-client packaging test skipped because `EDEN_TEST_CLIENT_ROOT` was not configured. Both Python policy suites passed (8 catalog tests, 9 formatting tests), and `tools/Format.ps1 -Check` passed. Stable validation took 40.60 seconds. No full .NET suite was requested or run.

```text
FullyQualifiedName~Eden.Protocol.Tests.Administration|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotBrainTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PassiveFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CatalogFittingReadTests
```

Development started through `tools/Test-Feature.ps1 -Filter` with `FullyQualifiedName=Eden.Protocol.Tests.Administration.SkillBonusEditorTests.MiningRecipePersistsAndAppliesConfiguredPercentPerLevelToMatchingModulesOnly`, expanded to cover the reported Miner II and 20% case. Search used the exact filter `FullyQualifiedName=Eden.Protocol.Tests.Administration.SkillEditorUsabilityTests.SearchCombinesWordsRanksNamesBeforeDescriptionsAndFindsGameplayAliases` before the combined checks. Coverage includes saved/reopened repair, no duplicate mining application, level 0/I/III/V yields and corresponding client brain literals, unchanged nonmatching equipment, atomic rejection of online rules, retained unrelated values, flat-rule warnings, multiword/ranked/alias searches, bounded picker results, uncapped sidebar paging, clickable search-result markup and form change tracking. The package fixture reproduces catalog metadata without compiling/installing a native client package.

**Live acceptance:** Not performed; agent client testing is disabled. The screenshot and Miner II/level-V report are maintainer evidence; native display and collection after repair remain unverified.

**Optional maintainer checks:** After saving/publishing the repaired definition and restarting, compare Miner II yield with the level-V preview; search `mining yield` and choose a visible result; verify draft values while switching sections.

## Faction-warfare rank overview, November 8, 2026

The maintainer's screenshot reports `Invalid Packet Destination: Unsupported local call facWarMgr.GetMyCharacterRankOverview`. In pinned build **3662168**, `FactionalWarfare.GetCharacterRankOverview(charID)` in `eve/client/script/ui/services/facWarSvc.pyj` forwards a request for the selected character to `facWarMgr.GetMyCharacterRankOverview()` with no arguments. It does not issue this RPC for other characters. `DecorationsPanel.ShowMyRanks` in `eve/client/script/ui/shared/neocom/charsheet/decorationsPanel.pyj` iterates the response to populate the Ranks list and supplies the native `NoRanks` empty-state hint. `Info.UpdateDataRank` in `eve/client/script/ui/shared/info/infosvc.pyj` also iterates the overview, filters by `factionID`, and uses `currentRank` to highlight the earned rank in the static hierarchy.

`CharacterSheetHandler` now owns the missing overview call and returns an empty Python **list**, consistent with Eden's absence of earned militia ranks. The existing singular `GetMyCharacterRankInfo` and `GetCharacterRankInfo` replies retain Python **None**. The overview requires pilot selection, accepts no service arguments or keywords, and uses the router's existing removal of `machoVersion` transport metadata. Reading the overview does not award ranks, change faction/corporation membership or standings, write character-sheet state, or enqueue notifications. Faction-warfare enlistment and progression remain unsupported.

Sources: the verified pinned `code.ccp`, SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`, and [EVE University Ranks](https://wiki.eveuniversity.org/Ranks), which describes ranks as militia awards shown in Decorations. No client code was executed. This change reuses the existing empty-list and None adapters; the Blue codec and its [Carbon Blue `af0d65b29f951260ea09140ca11adf5d40566997` reference](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) are unchanged.

**Automated validation:** Tool/solution restore and solution build passed (zero warnings/errors; final build 1.12 seconds). Filter `FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.CharacterSheetServiceTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotServicesTests` ran **46 tests in 15.93 seconds: 45 passed, one pre-existing failure**. All three new regression cases passed. `CharacterSheetServiceTests.NativeRemapUpdatesAttributesDogmaTrainingDeadlineAndClientCaches` fails its unrelated whole dogma-attribute dictionary assertion; the exact method also failed on unchanged baseline `c8b0a04` in a separate worktree (6.53 seconds including runner startup). No full .NET suite was requested or run.

New regression cases cover docked and in-space reads, selection gating, the list/None distinction after encoding and decoding, malformed arguments and keywords, accepted transport metadata, unchanged saved character state, no notifications, and the authenticated packet path. Before implementation, both docked/in-space cases reproduced the unsupported-call failure. Both Python policy suites passed (8 catalog checks in 0.758 seconds; 9 formatting checks in 0.024 seconds). Formatting verification passed for 1,176 files, including the 140-column policy; combined Python/format verification took 21.32 seconds. UTF-8, final-newline, trailing-whitespace, local documentation targets, new section anchors and diff checks passed.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Reopen Character Sheet → Decorations → Ranks and inspect a rank's Show Info hierarchy. Native rendering and input remain unverified.

## Personalization SKIN license reads, November 8, 2026

The maintainer's Personalization screenshot reports the missing `shipCosmeticsMgr.GetLicencedSkins` call. The pinned remote API uses **Licenced** while the local `cosmeticsSvc` wrapper uses **Licensed**. A selected-pilot `ShipCosmeticsHandler` owns the collection, per-hull and license-detail reads. For pilots without saved entitlements, these reads return an empty owned collection without suppressing the client's static catalog. `shipCosmeticsMgr.GiveSkin(skinID)` is also supported for WorldMod/GameMasterLow roles: it grants an idempotent permanent entitlement for a catalogued non-structure ship skin and sends `OnSkinLicenseActivated`; ordinary players are rejected.

| Native call | Arguments | Reply |
| --- | --- | --- |
| `shipCosmeticsMgr.GetLicencedSkins` | None | Empty Python list |
| `shipCosmeticsMgr.GetLicencedSkinsForShipType` | Selected pilot ID, positive 32-bit hull type ID | Empty Python list |
| `shipCosmeticsMgr.GetFirstPartySkinData` | Positive licensee ID, positive 32-bit skin ID | Python None |

All three calls require selection and reject service keywords/malformed argument shapes. Per-hull collection reads require the current pilot; applied-skin detail reads may refer to another licensee because observer previews use that contract. No licensee has an applied licensed skin in the current implementation. No inventory, appearance or ownership changes or notifications occur. Activation, consumption, saved expiry, SKIN application and administrator grants remain unsupported. Existing ship dirt and `GetEnabledCosmetics` handling are unchanged.

Inert inspection of build **3662168** `E:/EdenDev/3662168/tq/code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, confirms `cosmetics/client/cosmeticsSvc.pyj` `GetLicensedSkins` calls `GetLicencedSkins()` without arguments. `_GetLicensedPersonalSkinsForType` sends `(session.charid, typeID)`. `GetFirstPartySkinObject` sends `(licenseeID, skinID)` and explicitly accepts None as absence. `charsheet/skinsPanel.pyj` `_GetFilteredSkinsByMaterialID` iterates the license list into a skin-ID dictionary, then combines it with `static.GetAllShipSkins`; `cosmeticsSvc.GetSkins` similarly iterates per-hull license records before adding unlicensed static materials. Empty lists preserve both paths. No client modules were executed.

Gameplay references: [EVE University New Eden Store](https://wiki.eveuniversity.org/New_Eden_Store) describes timed/permanent ship SKINs, and its [static-data reference](https://wiki.eveuniversity.org/Static_Data_Export) distinguishes skin/license definitions from entitlements. The local typed `sde/skinLicenses` catalog supplies definitions only; it does not establish pilot ownership. Consulted local [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), `ReadObjectList0` and `ReadObjectNone`, against the unchanged adapters. No persistence schema or gameplay rules changed.

**Automated validation.** Exact development filter `FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.ShipCosmeticsServiceTests.NativePersonalizationSkinPacketsReturnEmptyLicenseListsWithoutDestinationErrors` passed **1 test** (build-command **4.77 seconds**, test-command **5.11 seconds**). Final root checks passed **56 affected tests** in approximately **5 seconds**, with filter `FullyQualifiedName~ShipCosmeticsServiceTests|FullyQualifiedName~ShipAppearanceServiceTests|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` and `xUnit.MaxParallelThreads=4`. Tool/solution restores, build (**3.88 seconds**, zero warnings/errors), both Python policy suites (**8 catalog**, **9 formatting**), formatting verification (**1,169 files**), documentation links and diff checks passed. Preparation took **19.32 seconds** and final build/test/policy/format checks took **38.78 seconds**, using isolated `artifacts/feature-tests` output. Coverage includes actual native collection/per-hull/detail packets, decoded list/None shapes, current/foreign licensee detail reads, selection gating, docked/in-space repeated reads, malformed IDs/arguments/keywords, foreign collection rejection, unsupported mutation calls, unchanged pilots and absent notifications. No full .NET suite was requested or run. A running server requires a rebuild/restart to load the correction.

**Live acceptance.** Not performed; agent client testing is disabled. The screenshot establishes the original rejection only; Personalization rendering and preview behavior remain unverified.

**Optional maintainer checks.** Restart the updated server and reopen Personalization > SKINs. Confirm the owned count is zero and the static catalog/filter controls load without the reported dialog.

## System menu account feedback

The stock settings footer calls `userSvc.CastUpvote()` or `CastDownvote()`. The downvote tooltip can follow with
`CastDownvote(feedback)` using at most 1,000 characters. An authenticated account has one current response, before
or after pilot selection. A repeated downvote without a comment preserves the saved comment. An upvote clears it.
Successful calls return the Python Boolean `True`. The resident checkpoint retains the response, and deleting the
account removes it. The authenticated `/api/admin/account-feedback` endpoint provides paged review without caching
the comments. The game call accepts no other account identity and exposes no feedback history.

The build **3662168** `customersatisficationcont.pyj` caller has decompressed SHA-256
`3a9eb669d9687a7e9903d850c807db8a0198b1f96780a638233804c7f22988ac` within archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. It supplies both button calls and the
comment follow-up. EVE.js 261130.2 `userService.js` SHA-256
`1c50c49552e94bdd989fb09183f2cec97a819f69affe9246a3cec4293b98ea1f` corroborates the Boolean acknowledgement.
[EVE University game settings footer](https://wiki.eveuniversity.org/Game_Settings)

**Automated validation.** `AccountFeedbackTests.NativeVotesKeepOneResponseAndPreserveRetriedCommentsAcrossCheckpoint`,
`AdministrationTests.AccountFeedbackRequiresAdministratorAuthenticationAndIsNotCached` and the existing
`AdministrationTests.PlayerReportContentRequiresAdministratorAuthenticationAndIsNotCached` passed. The vote fixture
checks Unicode comments, argument validation and idempotent retries across a checkpoint. The administration fixture
checks authentication and the response cache policy. The combined focused run for account feedback and fragments
passed **5/5** with an 80.12s build and 31.65s test run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Bonus Skill Point Weekend login campaign

Eden can host a dated replay of seasonal login campaign **2223**. Set `EDEN_BONUS_SKILL_POINT_WEEKEND_START` to a
`YYYY-MM-DD` date at server startup to open the campaign at 11:00 UTC on that date. It closes three days later at
11:00 UTC. An unset value keeps the campaign inactive. The 2022 event provides the historical December 2–5 schedule.
[Historical campaign dates and rewards](https://wiki.eveuniversity.org/Bonus_Skill_Point_Weekend_%282022%29) ·
[CCP login campaign rules](https://support.eveonline.com/hc/en-us/articles/360007432240-Daily-Login-Campaigns)

Build **3662168** `client/seasonalcampaignsloginrewards` provides three Alpha rewards of **10,000**, **15,000**, and
**20,000** SP, and three additional Omega rewards of **20,000**, **35,000**, and **50,000** SP. Tokens expire 30 days after
issuance. The mounted dataset SHA-256 is `04561918e9eecea63c71007ad6a980bb94fe6d2a413a799fa26060b33f4bb70e`.
The account earns the next slot on a claim after turnover. Upgrading to Omega during the campaign allows a separate claim
of previously earned Omega rewards, including an Alpha claim on the same day. Timed Omega uses the account's effective
clone grade at the claim time.

The pinned `loginrewards/client/seasonalLoginCampaignService.pyj` calls `get_active_campaign` at offset **42**,
`get_claim_history` at **30**, and `claim_reward` at **56**. The campaign tuple includes the campaign ID, exclusive end-day
ordinal, the `11:00:00` turnover string, and remaining daily claims. History maps Python date ordinals to Alpha **0** or Omega **1**.
EVE.js **261130.2** `loginCampaignPayloads.js` (`7b7a1e86ab1f`) and `loginCampaignRuntime.js` (`a51aa984ecce`) supplied the
comparison for the tuple, claim history, and retroactive track behavior. [Pinned call sites](../client-routes/routes.json)

World version **286** adds `WorldSeasonalLoginClaim` for the authenticated account and activation window. A single
resident transaction records claims and issues matching account redeem tokens. Repeated or concurrent claims issue a reward
once. The redeem queue notification follows the commit, including before pilot selection. The evergreen daily campaign and
gameplay challenge seasons use separate catalog and service contracts and remain open.
[Persistent account redemption](#persistent-account-redemption)

Project Discovery remains open. The pinned client expects external task images, classifications and scoring, and the
mounted catalog has no sample corpus or labeled solutions. The EVE.js comparison uses an authored local corpus, which is
separate from CCP's scientific project data. Eden continues to accept existing Analysis Kredits through its loyalty system.
[Analysis Kredits](loyalty-market.md#analysis-kredits-and-paragon-emblems)

**Automated validation.** The solution built in 31.55 seconds with zero warnings or errors. The exact
`NativeBonusWeekendIssuesUniqueAlphaAndRetroactiveOmegaRewardsAcrossCheckpoint` case passed in 26.53 seconds. It covered
schema upgrade from 285, claim timing, Alpha and same-day Omega rewards, duplicate and concurrent requests, private
history, SP redemption, and restart. A read-only check verified the six reward entries and expiries in the installed
build 3662168 catalog. The catalog access policy, nine catalog setup tests, changed-file formatting and anchor checks passed.

The expanded redemption filter passed 42 of 43 cases in 26.25 seconds. The `ShipSkin` case in
`SpecialActivationRewardsCannotBeIssuedAsOrdinaryInventory` also failed on the preceding milestone's binaries in 2.49
seconds. The current redemption rule admits physical ship SKIN items. The focused seasonal, redemption, compatibility
wire, and server registration selection passed all 34 cases in 25.05 seconds with that existing theory excluded.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** On a test world, schedule the replay and claim before selecting a pilot. Check the Redeem
Items queue and repeat the claim after the next 11:00 UTC turnover.

## In-game New Eden Store account offers

The in-game catalog offers 30 days of Omega for 500 PLEX, a Multiple Character Training certificate for 485 PLEX,
and a Pilot's Body Resculpt Certificate for 100 PLEX. Existing permanent Omega accounts see the timed offer as
unavailable. A purchase uses the authenticated account's vault and the selected character. Omega applies immediately.
The two certificates arrive in the account redemption queue. Code and real-money catalogs return empty lists;
the Eden catalog accepts self-purchases in PLEX.
[CCP New Eden Store](https://support.eveonline.com/hc/en-us/articles/203523702-New-Eden-Store) ·
[CCP Multiple Character Training](https://support.eveonline.com/hc/en-us/articles/203411052-Multiple-Character-Training) ·
[EVE University New Eden Store](https://wiki.eveuniversity.org/New_Eden_Store)

Build **3662168** original `code.ccp` SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`
supplies the following layouts. The native PLEX Vault opens Omega by the `gametime` category tag and opens the
training certificate offer by `typeSoulboundMultiTrainingToken` (63188) in `PlexVaultActions.BuyMultipleTraining`
and `vault_actions.MultipleTrainingButton.OnClick`. The older Pilot's Services shortcut looks up its optional price
tag using the tradeable type (34133). The purchase window shows the actual soulbound offer and its price.
`resfileindex.txt` contains the three product artwork paths.

| Route | Pinned evidence and reply |
| --- | --- |
| `storeManager.get_offers`, `get_products`, `get_categories` | `vgsClient.pyj` passes the store ID as one positional argument. `vgs/common/utils.pyj` decodes lists of dictionaries including nested price, product, and category entries for store 4. |
| `storeManager.can_purchase_offer` | `CanPurchaseAnyOffers._can_purchase_offer` offset 27 supplies a `VEVC-` identifier and reads `canPurchase`. Eden recognizes the offered local numeric IDs and store keys. |
| `storeManager.buy_offer` | `VgsClient.buy_offer` offset 12 supplies offer ID, currency and quantity followed by `from_character_id`, `to_character_id`, `message`, `is_game_time` and `store_id` keywords. A committed purchase returns a truthy receipt. A rejected sale returns None so the native store can show its purchase failure panel. |

EVE.js **261108.1** `storeManagerService.js` (`498984a5adcf`) and the `newEdenStore` seed (`52bd2f4ffb5e`) corroborate
the RPC shapes and provide the local offer IDs and reference prices. Eden uses the pinned soulbound MCT certificate so
the PLEX Vault's native training action finds the offer. The client consumes ordinary Blue dictionaries and lists.
[Carbon Blue Marshal.cpp](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp)

**Automated validation.** The exact `SubscriptionServiceTests.NativeStorePurchaseUsesTheAuthenticatedPilotAndDebitsOnlySuccessfulOrders`
and `PlanetaryIndustryTests.ResidentPlanetaryAccessUsesTimedOmegaUntilItsExactDeadline` methods passed together through
`tools/Test-Feature.ps1 -Filter`. The build took 7.01 seconds with zero warnings or errors, and 2 of 2 tests passed in
7.84 seconds with no skips. The purchase cases check the pinned request, ownership, currency, rejection and the resulting
vault balances. The planetary check uses a resident account and verifies access stops at the saved Omega deadline.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** From a selected pilot, open the PLEX Vault's Omega and additional-training actions.
Buy a certificate on an account with funds, then reopen redemption and check the vault balance and certificate.

## Timed Omega and Multiple Character Training

The resident account stores Omega expiry and two optional training-slot expiries. Timed Omega starts immediately and
renewal adds 30 days per term to the later of the current deadline and server time. The clone grade changes at the
deadline. Existing permanent Omega accounts keep their saved grade. PLEX expenses, vault history, and their grants share
one resident commit, including certificates deposited in account redemption. World schema 257 saves the expiry fields,
the last processed training-slot deadline, and deferred per-pilot cutoffs. Pre-upgrade queues retain their running
schedules and count toward shared capacity until stopped or finished.

One ordinary queue is available per account. Activating a Multiple Pilot Training certificate adds 30 days to one of
two additional slots. An unspecified slot fills the first available slot or extends the earlier expiry when both are
active. Inventory certificate 34133 must be in the current hangar or active ship cargo. The store issues account-bound
type 63188, which Redeem Service sends to the training dialog. The account may activate its unexpired certificates on
any owned pilot, including from character selection. Selecting several certificates extends the positively identified
slot once for the combined duration. When capacity falls, the account owner evaluates concurrently training pilots at
the exact deadline and pauses only as many queues as needed, starting with the lowest trained skill-point total.
Queue progress through the deadline counts toward the order. An unused ordinary slot keeps a surviving queue running.
Paused queues retain completed levels, partial points and remaining targets, including while offline. Biomass settles
elapsed training-slot deadlines before removing the pilot's queue.
[CCP Multiple Character Training](https://support.eveonline.com/hc/en-us/articles/203411052-Multiple-Character-Training) ·
[CCP concurrent training expiry rules](https://www.eveonline.com/news/view/multiple-character-training) ·
[CCP Alpha clone features](https://support.eveonline.com/hc/en-us/articles/213811425-Alpha-Clones-and-Omega-Clone-lapsing-Quick-Facts) ·
[EVE University Clone states](https://wiki.eveuniversity.org/Clone_states)

| Native call | Arguments and reply |
| --- | --- |
| `subscriptionMgr.GetSubscriptionTime`, `GetCloneGrade`, `loginRewardFacilities.get_my_clone_grade` | No arguments. Returns the effective expiry FILETIME or zero, or the account's effective numeric clone grade. |
| `userSvc.GetMultiCharactersTrainingSlots` | No arguments. Returns an integer-to-FILETIME dictionary for active additional slots. |
| `userSvc.GetUpdatedMultiCharacterTraining` | One Boolean refresh flag. Returns a list of `(slotID, expiry)` tuples. |
| `userSvc.InvalidateMultiCharacterTrainingCache` | Authenticated account ID. Acknowledges with Python None. |
| `userSvc.ActivateMultiTraining` | Owned inventory item ID and optional `trainingID`. Returns the updated slot list. |
| `userSvc.ActivateSoulboundMultiTraining` | Owned pilot ID, list of `(tokenID, None)` tuples, and optional `trainingID` and `useHomeStation`. Returns the updated slot list. |

The scoped account monitor publishes `OnSubscriptionTimeUpdateServer(expiry)` and `OnMultipleCharactersTrainingUpdated()`
after it observes a committed change. An observed lapse refreshes the active character's skill queue and the gateway
reports the corresponding Omega license state.

Build **3662168**, original `code.ccp` SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`,
establishes the request literals in `activateMultiTraining.pyj`, `skillQueueSvc.pyj`, `redeemsvc.pyj`, and `plexPanel.pyj`.
The pinned catalog confirms that both certificate types belong to Services (group 1301, category 5). EVE.js **261108.1**
`userService.js` (`ef2e6cded872`), `mctCertificateActivation.js` (`65eae66db261`) and `subscriptionMgrService.js`
(`763bc3a2d4ae`) corroborate the active-slot dictionary, sorted tuple list, certificate identity and subscription reply.
The native tuple/list and integral FILETIME shapes use the existing Blue codec.
[Carbon Blue Marshal.cpp](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp)

**Automated validation.** The exact `AccountEntitlementTests.OmegaPurchasesRenewAndLapseAcrossCheckpointAtExactBoundary`
filter passed in 7.04 seconds after an 11.62-second build. The isolated exact
`AccountEntitlementTests.PurchasedCertificatesExpireWithoutStoppingQueuesThatFitRemainingCapacity` filter passed three
cases in seven seconds after a 10.94-second build. Coverage includes renewal, checkpoint and offline lapse, the
lowest-point rule, unused capacity, expiry before biomass, ownership isolation, and replay of a consumed redemption token.
The combined exact filter for the three capacity cases and `TrainingCertificateEscrowTests.AnEscrowedCertificateCanOnlyBeActivatedAfterTheContractReleasesIt`
passed all four in 8.49 seconds after a 17.21-second build.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Activate a redeemed training certificate and check the PLEX panel and a second character's
skill queue. On a timed Omega account, check the native warning and paused queue after expiry.

## Pilot services subscription and checkout, November 8, 2026

The supplied Pilot's Services screenshots report missing `subscriptionMgr.GetSubscriptionTime`, `FastCheckoutService.GetTestingConfiguration` and `storeManager.get_offers`. Account-level handlers now support these reads before and after pilot selection, plus related fast-checkout capability/cache and store catalog calls. Subscription/checkout calls require an empty positional tuple and no service keywords; the three store catalog reads require one supported store ID. The router retains transport metadata filtering. Invalid requests fail without changing account or pilot state; unknown calls remain unsupported.

| Native call | Reply |
| --- | --- |
| `subscriptionMgr.GetSubscriptionTime` | Integer FILETIME: zero for saved Alpha, a fixed **9999-12-31 00:00 UTC** presentation date for saved Omega |
| `FastCheckoutService.GetTestingConfiguration` | Python tuple `(False, '', False)`: China funnel disabled, no fake purchase URL, shell execution disabled |
| `FastCheckoutService.IsFastCheckoutEnabledForUser` | Python False |
| `FastCheckoutService.ClearFastCheckoutCacheForUser` | Python None; Eden has no payment/cache integration |
| `storeManager.get_offers`, `get_products`, `get_categories` | Empty Python lists for pinned store IDs 4 (in-game), 5 (code) and 9 (real money) |

Eden persists a clone grade, not a subscription expiry. Omega therefore keeps its existing non-expiring gameplay behavior; the distant date only lets the native panel select its Omega branch and format its remaining-time description. It is stable across repeated reads and advancing the clock, and never creates a saved deadline or changes eligibility/training. Alpha reports zero, consistent with `GetCloneGrade`. The native panel has no separate permanent-Omega label in this path. No PLEX, offers, purchases, billing, timed subscriptions or additional training entitlements are implemented. `userSvc.GetMultiCharactersTrainingSlots` retains its existing empty dictionary. Unknown purchase calls, including `FastCheckoutService.BuyOffer` and `storeManager.buy_offer`, remain unsupported.

Inert inspection of pinned build **3662168** `E:/EdenDev/3662168/tq/code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, confirms `plexPanel.PLEXPanel.GetOmegaTime` makes a no-argument subscription call. `RefreshOmegaTime` selects Omega for a truthy scalar and passes it as `expireDate` to `PilotLicense/DaysLeft`; a falsy value selects Alpha. `fastCheckoutClientService.FastCheckoutClientService._update_config` unpacks exactly three values in the documented order. `is_fast_checkout_enabled` expects a boolean, while cache clearing discards its result. No client modules were executed.

`vgs/client/vgsClient.pyj` passes one `store_id` to each catalog read. Its empty-list branch marks the store unavailable and raises the existing `StoreUnavailableError`; this is the intended disabled-store path rather than a Macho unsupported-call error. Eden does not supply fabricated offers merely to bypass that branch. `vgs/common/const.pyj` defines the three accepted IDs. Store rendering and its unavailable-state presentation remain unverified.

Gameplay reference: [EVE University clone states](https://wiki.eveuniversity.org/Clone_states) describes account-wide Alpha/Omega status and ordinary subscription lapse. Eden's existing permanent saved-grade policy is distinct from retail billing; the pinned client determines the wire reply. Consulted local [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), `ReadObjectInt64` and `ReadObjectTuple`, against the unchanged integer/tuple adapters. No codec, schema or gameplay rules changed.

**Automated validation.** Exact development filter `FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.SubscriptionServiceTests.NativePilotServicesPacketsReturnSubscriptionTimeWithoutDestinationErrors` passed **2 tests** after including all three reported errors (build-command **8.02 seconds**, test-command **7.55 seconds**). An initial development build failed on five test collection expressions targeting `object`; explicit empty arrays corrected those errors before the passing runs. Final root checks passed **66 affected tests** in approximately **3 seconds**, with filter `FullyQualifiedName~SubscriptionServiceTests|FullyQualifiedName~CloneGradeTests|FullyQualifiedName~PilotLoginTests|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` and `xUnit.MaxParallelThreads=4`. Tool/solution restores, build (**0.63 seconds**, zero warnings/errors), both Python policy suites (**8 catalog**, **9 formatting**), formatting verification (**1,167 files**), documentation links and diff checks passed. Preparation took **16.54 seconds**, and final build/test/policy/format checks took **23.16 seconds**, using isolated `artifacts/feature-tests` output. The earlier **65-test** sequence passed before store catalog support was added; final results cover that addition too. Coverage includes actual Alpha/Omega session packets before/after selection, native integer/tuple/bool/None/list replies, all three pinned store IDs, inactive additional training, cache resets, docked/in-space repeated reads, a ten-year clock advance, malformed requests, account isolation, unchanged saved grade after reopen and absent notifications. No full .NET suite was requested or run. A running server requires a rebuild/restart to load the correction.

**Live acceptance.** Not performed; agent client testing is disabled. A later maintainer-provided screenshot shows the Omega description rendering `9999.12.31 00:00` while reporting the subsequent missing `storeManager.get_offers` call. This establishes that particular date display only; it does not establish acceptance of the complete corrected panel, Alpha state, checkout controls or unavailable store.

**Optional maintainer checks.** Restart the updated server and reopen Pilot's Services on an Omega account and an Alpha account. Confirm the clone-state label matches each saved grade and the reported dialogs are gone.

## Character biomass (November 6, 2026)

The maintainer's screenshot reports **Invalid Packet Destination: Unsupported local call charUnboundMgr.PrepareCharacterForDelete** at character selection. The handler was missing all three biomass calls, and selection cards always returned `deletePrepareDateTime=None`.

Inert inspection of pinned build **3662168** `eve/client/script/ui/login/charSelection/characterSelection.pyj` confirms `SubmitToBiomassQueue` calls `PrepareCharacterForDelete(charID)` and uses its numeric FILETIME reply as the deletion-ready deadline. `UndoTermination` calls `CancelCharacterDeletePrepare(charID)`. `Terminate` compares that deadline to wall-clock time; after the native confirmation, `DeleteCharacter(charID)` expects a falsy success result and reloads selection data. `loginCharacterselection/charselData.pyj` reads `deletePrepareDateTime` directly. Eden returns an integer deadline for preparation and Python None for cancel/delete, with no extra notifications.

This milestone initially used a ten-hour cooling-off period; the ten-minute follow-up below supersedes that policy. Repeating preparation retains the existing deadline. Cancellation is idempotent and allows normal selection again; a new preparation starts a fresh deadline. Pending characters retain their slot and cannot enter the game until canceled. Final deletion requires a prepared, owned character at or beyond the saved deadline, then removes it from account lookup and selection and frees its slot. Selection refreshes its roster before accepting an ID, so stale cards cannot restore access. Malformed calls, extra keywords, foreign or unknown IDs and calls made after character selection reject without writes. The host already allows only one connected session per account.

World schema **93** adds `WorldCharacterDeletion` with ready and deleted timestamps. Final deletion is a permanent tombstone: identity, name reservation, assets and public/historical references remain saved; IDs are never reused. Owned ship positions and the training queue are removed in the same transaction so a deleted pilot cannot remain an in-space target or keep training. Assets are inaccessible through that character and are not transferred to another pilot. Player-corporation membership, open personal market orders, undelivered industry jobs, and unresolved issuer/acceptor/bidder contracts must be settled first. These checks run for initial preparation and again at final deletion; cancellation remains available. This avoids orphaning corporate leadership, escrow or counterparties while broader biomass settlement is outside this change.

Reference: unchanged `E:/EdenDev/3662168/tq/code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), especially its integer and None type handlers; the existing Blue codec suffices. No gameplay Python was executed and no installed world save was modified.

**Automated validation:** Passed tool restore (0.16 s), solution restore (0.59 s), solution build (2.70 s, zero warnings/errors), 106 focused .NET tests (20.97 s), catalog policy (3 tests, 0.25 s), formatting policy (9 tests, 0.14 s), and formatting verification (12.79 s), about 38 seconds total. Final .NET filter: `FullyQualifiedName~CharacterDeletionTests|FullyQualifiedName~CharacterCreationTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~LiveWorldTests|FullyQualifiedName~PilotLoginTests|FullyQualifiedName~CharacterLogoffTests|FullyQualifiedName~LauncherAccountTests`. The initial exact regression filter was `FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.PilotServicesTests.BiomassPreparationCancellationAndFinalDeletionUseNativeRepliesAcrossSessions` (1 passed, build 5.33 s / tests 5.70 s). Coverage includes native session replies and selection cards, deadline boundaries, cancellation, rejected calls and unchanged state, slot replacement, retained identity, file-backed and resident persistence, checkpoint/shutdown/reopen, schema-92 migration, obligation checks and transactional rollback of training/space cleanup. The full .NET suite was not requested or run.

Integration with main `668827a` also passed the same sequence: tool restore 0.16 s, restore 0.62 s, build 4.46 s, **126 focused tests** 22.72 s, catalog policy 0.45 s, formatting policy 0.13 s, and formatting verification 13.05 s (about 42 seconds). The integration filter adds `|FullyQualifiedName~AgentDirectoryTests` to the final filter above because that intervening main commit changes catalog initialization. Only the protocol index needed a merge-conflict resolution; both record links were retained.

**Live acceptance:** Not performed; agent client testing is disabled. The screenshot establishes the original error only; rendering, input and countdown behavior remain unverified.

**Optional maintainer checks:** After rebuilding/restarting, prepare and cancel biomass to check the countdown and restored login. After the deadline, confirm final deletion removes the card and allows a replacement character.

### Ten-minute biomass wait follow-up (November 6, 2026)

At the maintainer's request, biomass preparation now waits **10 minutes**, retaining a short opportunity to cancel an accidental request. The existing client countdown, cancellation and final confirmation use the same saved deadline and wire replies.

World schema **94** shortens every pending schema-93 deadline by nine hours and fifty minutes, preserving the original preparation time. A request made five minutes before upgrade has five minutes remaining; one made at least ten minutes earlier becomes ready, but still requires explicit final deletion. Completed tombstones retain both timestamps. The upgrade runs once and repeated restarts do not shorten the wait again. No installed save was edited by the agent; the server applies the migration on startup.

**Automated validation:** Passed tool restore (0.16 s), solution restore (0.61 s), build (2.62 s, zero warnings/errors), 110 focused .NET tests (21.10 s), catalog policy (3 tests, 0.40 s), formatting policy (9 tests, 0.17 s), and formatting verification (13.56 s), about 39 seconds total. The final filter was `FullyQualifiedName~CharacterDeletionTests|FullyQualifiedName~CharacterCreationTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~LiveWorldTests|FullyQualifiedName~PilotLoginTests|FullyQualifiedName~CharacterLogoffTests|FullyQualifiedName~LauncherAccountTests`. The initial exact migration run passed four cases (build 5.27 s / tests 5.22 s). The exact migration filter is `FullyQualifiedName=Eden.Protocol.Tests.Persistence.CharacterDeletionTests.Version93MigrationShortensPendingWaitFromOriginalRequestAndPreservesDeletedRecords`. Cases cover zero, five, fifteen and 601 elapsed minutes, repeated reopen and unchanged deleted timestamps. The existing typed deadline test explicitly asserts ten minutes, and lifecycle tests exercise rejection before and success at the new deadline. The full .NET suite was not requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Rebuild/restart the server and check the shortened countdown on a pending request.

### Activity rewards and character biomass

Final biomass discards the character's unpaid bounty and activity SP windows in the same transaction that releases
the character slot. Payouts that committed before final deletion remain in the character's history. Preparation and
cancellation leave pending rewards eligible for settlement, and other fleet recipients keep their own payout windows.
If an older save contains a pending window for an already deleted character, payout maintenance removes it when due.
Late award attempts for a deleted recipient also skip reward accrual. The existing world schema supports all of these
operations.

Build **3662168** `characterSelection.py` lines 836–872 separates final `DeleteCharacter` from preparation and cancel.
EVE.js **261108.1** `characterDeletionRuntime.js` lines 716–774 uses a final tombstone and private-state cleanup after
its readiness check (SHA-256 prefix `bf244d132534`). Eden uses the committed tombstone as the cutoff for its own
[bounty and activity SP ticks](combat.md#bounty-and-activity-sp-ticks). [CCP character deletion](https://support.eveonline.com/hc/en-us/articles/203465591-Deleting-a-character)

**Automated validation.** `BiomassCancelsOnlyUnpaidRewardsAndPreservesSettledHistoryAcrossCheckpoint`,
`OlderPendingRewardsForBiomassedPilotAreDiscardedAndNewAwardsAreIgnored`, and
`BiomassPreparationCancellationAndFinalDeletionUseNativeRepliesAcrossSessions` passed in 12.41 seconds.
The cases cover cancellation, rejection before readiness, finalization at the deadline, an older pending row, late awards,
retained paid history, and settlement for the surviving fleet recipient after reopen.

The affected filter passed **170 cases** in **91.76 seconds**, with zero failures or skips. It selected the character
creation, deletion, and pilot service tests, the NPC skill-point reward, bounty journal, mailing list lifecycle, and
mining reward tests, and the exact fleet bounty and corporation tax cases. The solution built in 0.74 seconds without
warnings or errors. Both Python policy suites (8 catalog and 9 formatting tests), catalog runtime policy, .NET style,
scoped CSharpier, line width, and documentation links passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## NPC faction relationship standings

Build **3662168** `eve/client/script/ui/services/standingsvc.pyj` (decompressed SHA-256 prefix `10b7e3d2abf99`)
calls `standingMgr.GetNPCNPCStandings()` in `__RefreshStandings` at offset 31. The client filters the returned
rowset by both `toID` and `fromID`. Eden returns the captured NPC-faction relations in the native
`eve.common.script.sys.rowset.Rowset` with `fromID`, `toID`, and `standing` columns. All **390** directional
rows are available, including **48** zero standings. Storyline calculations continue to use the nonzero
relations from the same snapshot. Local EVE.js **261130.2** `services/character/standingMgrService.js`
(SHA-256 prefix `d6f3bd315b7a`) corroborates the rowset shape.
[NPC faction standings snapshot](../../src/Eden.Data/Catalog/Agents/npc-faction-standings-tq-20260822.json) ·
[EVE University NPC standings](https://wiki.eveuniversity.org/Standings)

## Character interaction history (November 5, 2026)

Character Sheet → Interactions now reads saved combat reports and NPC standing transactions through `charMgr.GetRecentShipKillsAndLosses` and `standingMgr.GetStandingTransactions`. The supplied screenshots are pre-change evidence of unsupported-call dialogs. Gameplay owns typed report/standing records and the standing calculation; Server owns transactions and persistence; Protocol owns named native rows, XML and notifications.

World version **71** adds `WorldCombatReport`, `WorldCombatDamage`, `WorldNpcStanding` and `WorldStandingTransaction`. Actual turret and missile damage accumulates by victim/attacking hull. Fatal NPC hits and player hull losses save immutable report snapshots in their existing combat transaction, including time/system, victim and final attacker identities, hull/weapon types, tracked damage contributors and known item outcomes. Player-loss snapshots preserve original fitting flags and loaded contents before surviving items move to a wreck. Stored hulls and their contents follow their saved whole-hull survival outcome. NPC reports include the actual generated loot. Misses, nonfatal damage, rolled-back operations and already-destroyed targets create no report. The notification path adds no idle polling or idle database connections.

Combat history is private to the selected pilot. The client independently filters the shared reply into kills and losses, so the server returns up to the requested count **for each kind**, in descending report-ID order. Initial `(25, None)`, exclusive older-ID cursors and the client's previous-page `maxID + 1` cursor preserve navigation even with interleaved kills and losses. Page sizes are bounded to 1,000 per kind. Native report rows include the fields read by `GetCombatEntries`, both KillMail layouts, `KillReportWnd.FormatKillMail` and `GetKillMailInfo`. The abbreviated `killBlob` XML carries additional attackers and nested dropped/destroyed items; the final attacker comes from the top-level fields. Optional war, alliance, market valuation, bounty-claim and loyalty-point fields remain None. These are local Eden reports; external ESI links do not resolve against CCP's public service.

Migration backfills actual player losses and NPC kills proven by saved bounty awards, ordered by event time and protected against duplicate source events. Original NPC identities and player-loss item manifests are retained. Old saves did not capture attacking hulls/weapons, damage totals, assisting attackers or NPC loot rolls: unknown historical fields remain absent and unrecorded damage displays zero rather than a reconstructed estimate. Player-loss manifests preserve recorded item outcomes, including stored hulls. Kills lacking an authoritative saved actor/event cannot be reconstructed. Reopening the host does not duplicate backfilled or new records.

On a supported NPC kill, catalog attribute **562 / entityFactionLoss** applies a faction standing loss using `after = before + (-10 - before) * fraction`, bounded to -10. The faction comes from the spawned NPC or its catalog corporation when absent. The resulting value and its dated **77 / eventStandingCombatShipKill** transaction commit atomically with the kill. A zero loss, unknown faction or unchanged -10 value produces no transaction. This milestone applies each catalog loss immediately; server-side interval aggregation, derived relationships, mission standing rewards and player-corporation standing changes remain unimplemented. It does not invent old standing changes for kills that previously left standings unchanged. Security-status rewards retain their separate existing history and rules.

`standingMgr.GetCharStandings` now supplies the saved source-owner map with `fromID`, `toID` and `standing` rows, so factions with real changes appear in the standings browser. `GetStandingTransactions(fromID, toID)` restricts personal reads to the selected pilot; the current starter corporation has no corporate standing events. History rows include `eventDateTime`, event type, source/destination IDs and the corporation/system/hull values consumed by `FmtStandingTransaction`. Their wire `modification` is `(after - before) / 10`: the native service multiplies by ten before its graph subtracts changes from the current value. Reserved `machoVersion` metadata remains router-owned. Destruction queues native `OnKillNotification` cache invalidation and `OnStandingSet` snapshots after the combat transaction commits.

References: inert inspection of staged build **3662168**, `code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, including `charSheetUtil`, `combatLogPanel`, `kill_mail`, `killReport`, `eveCommonUtils`, `standingsvc`, `standingsGraph`, `eveFormat` and `appLogConst`; pinned catalog `typedogma` and `dogmaattributes` 562. The installed 3667080 archive was initially inspected, then the relevant contracts were checked against the pinned archive. The distance-to-bound standing calculation follows [CCP's standing explanation](https://support.eveonline.com/hc/en-us/articles/203217152-Standings); this is not evidence of CCP's private event aggregation. Consulted [Carbon Blue fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), specifically the separate list/tuple readers. Existing Blue, transport and Destiny formats are unchanged.

**Automated validation:** tool/solution restore and build passed with zero warnings/errors. The combined focused run passed **165 of 166 tests** in **28 seconds**, with one failure exposing a missing launch-hull snapshot in player missiles. That snapshot now persists `SourceTypeId`, and old zero-valued snapshots retain the valid source-ship lookup. After the correction, the affected history/missile filter passed **67/67** in **15 seconds**; the corrected build took approximately **1.5 seconds**. Both Python policy suites (**3 catalog**, **9 formatting**) and final formatting verification passed. The focused runs used `xUnit.MaxParallelThreads=4`. No full .NET regression suite was requested or run.

Combined filter: `FullyQualifiedName~InteractionHistory|FullyQualifiedName~Eden.Protocol.Tests.Combat.PilotCombatTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcCombatTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.MissileCombatTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcMissileTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcGuardTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SecurityStatusTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.SecurityStatusServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~CharacterSheetServiceTests|FullyQualifiedName~CharacterSettingsServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`. Correction filter: `FullyQualifiedName~InteractionHistory|FullyQualifiedName~Eden.Protocol.Tests.Combat.MissileCombatTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.NpcMissileTests`.

Coverage includes saved turret and missile events in both directions, native row/XML fields, nested item outcomes, mixed paging, private target rejection, atomic rollback, accumulated damage contributors, migration backfill and reopen. An initial history run caught loss-item snapshot ordering and two fixture issues; the subsequent corrected cases passed. The 165 successful combined checks precede the narrow missile-snapshot correction; the 67-test run covers that correction.

**Live acceptance:** Not performed; agent client testing is disabled. Native rendering, input and gameplay presentation remain unverified.

**Optional maintainer checks:** Open both Combat Log filters and a report; destroy an eligible NPC and inspect its faction's dated history/value; reconnect and verify the same records remain.

## Private pilot Show Info notes (November 4, 2026)

The maintainer's next screenshot reports **Invalid Packet Destination: Unsupported local call charMgr.GetNote** from the now-visible Notes tab. In pinned build **3662168**, `info/panels/panelNotes.pyj` calls `charMgr.GetNote(itemID)` when the panel first loads and `charMgr.SetNote(itemID, text)` from its close/save path. The rich-text editor caps text at **5,000 characters**, and `SaveNote` slices the submitted string to that length. Clearing visible text sends an empty string. A missing note must return Unicode `""`, not Python `None`: `oldText is None` suppresses the native save path.

`PilotNotesHandler` now owns both selected-pilot calls. `IPilotNotes`, the immutable `PilotNote` command and length/target rules live in Gameplay. The server stores text under the composite **(viewing pilot ID, target character ID)** key in `WorldPilotNote`; the caller cannot provide a note owner. This keeps notes independent across accounts, characters on the same account and targets, and keeps private text out of public biographies/profiles. Unicode and rich-text markup are preserved. Empty saves delete only that pilot's entry; reads of absent notes create no rows. Known local pilots and catalog NPC characters are valid targets. Unknown owners/targets, nonpositive IDs, malformed argument lists, unexpected keywords, nontext values, embedded nulls and text exceeding the native limit reject without changing saved notes. The normal `machoVersion` metadata is stripped by the router. Successful saves return Python `None` and emit no notifications.

World schema **64** adds only the notes table, with an owning-pilot foreign key and composite primary key. Fresh saves create it with the EF model; existing saves migrate inside the existing world-upgrade transaction. Automated tests cover version 63 upgrade, repeated opens, retained identities/biography/skills, and rollback of both table creation and schema version if world validation fails. The live world database was not opened or migrated by the agent; restarting the updated server applies its normal migration.

References: inert inspection of unchanged `E:/EdenDev/3662168/tq/code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, especially `ui/shared/info/panels/panelNotes.pyj` (`Load`, `SaveNote`, `_SaveNodeThread`, `Close` and `ApplyAttributes`). The existing Unicode/None adapters follow the previously consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp); no codec change or gameplay Python execution was needed. The screenshot establishes the original missing call, not acceptance of note editing or autosave.

**Automated validation.** Development build passed with zero warnings/errors; filter `FullyQualifiedName~PilotNotesTests|FullyQualifiedName~PilotNotesServiceTests|FullyQualifiedName~ShowInfoNotesLoadSaveAndClearThroughAuthenticatedPackets` passed **7 tests in three seconds** before adding the same-account pilot-selection regression. Final root validation passed tool/solution restores, build with zero warnings/errors, **72 focused .NET tests in seven seconds** with four workers, catalog setup policy **3/3**, formatting policy **9/9**, and formatting/140-column verification. The complete sequence took **29 seconds**, using `--artifacts-path .artifacts/pilot-notes` to preserve the running server. Final filter: `FullyQualifiedName~PilotNotesTests|FullyQualifiedName~PilotNotesServiceTests|FullyQualifiedName~ShowInfoNotesLoadSaveAndClearThroughAuthenticatedPackets|FullyQualifiedName~SheetReadsOtherPilotsPublicProfilesAfterSelection|FullyQualifiedName~CharacterSheetServiceTests|FullyQualifiedName~CharacterSheetTests|FullyQualifiedName~CharacterSettingsTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`. Coverage includes native authenticated load/save/clear packets, malformed and forged-owner rejection, UTF-8 and Unicode replies, the 5,000-character boundary, per-target/per-pilot privacy across accounts and same-account selection changes, NPC targets, persisted edits/clears, service/world reopen, existing world upgrades and failed-migration rollback. No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled. Native editing, formatting and close/autosave timing remain unverified.

**Optional maintainer checks.** Rebuild/restart the server; edit another pilot's Notes, close/reopen Show Info and check the text; clear the note and confirm another character's private notes remain independent.

## Pilot Show Info header and tab startup follow-up (November 4, 2026)

The maintainer's follow-up screenshot shows the other pilot's name, corporation and security status, but no tabs or body content. In the pinned **3662168** client, `CharacterInfoWindow.construct_header_character` reads **`char_info.militiaFactionID` from row zero of `GetPublicInfo3`**, immediately after drawing those visible header elements. The initial reply supplied that field only on the separate corporation `KeyVal`. The absent public-row attribute would abort the header before `InfoWindowMonolith.reconstruct_info_window` reaches `info.UpdateWindowData` and `construct_main_tabs`. The public row now explicitly includes Python `None` for Eden's pilots, who have no militia membership. Saved-player, NPC and packet-level regressions check the field on the correct object.

The subsequent `Info.UpdateDataCharacter` path always calls `UpdateDataDecorations` before constructing the tabs. `charSheetUtil.GetMedalScrollEntries` requests `corporationSvc.GetMedalsReceived(characterID)` repeatedly and unpacks two rowsets; the reply now supplies empty medal-info and graphics rowsets because Eden has no awarded medals. `facWarMgr.GetCharacterRankInfo(characterID)` and the no-argument self variant `GetMyCharacterRankInfo` return Python `None` for pilots without militia ranks. These reads validate their arguments and remain gated on pilot selection. The native employment-history loader calls the deliberately client-spelled `corporationSvc.GetEmployementRecordAndCharacterTransfers(characterID)` when that tab loads, including automatic selection for an empty biography. The reply returns the saved starter corporation and creation time as one membership entry, plus an empty character-transfer list. A catalog character with no known creation time has no dated history entry. Corporation changes, character transfers, medal awards, personal notes and standings editing remain separate service work; these replies represent the current supported state.

References: inert inspection of unchanged `E:/EdenDev/3662168/tq/code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**: `ui/shared/info/characterInfoWindow.pyj`, `infoContentBase.pyj`, `infosvc.pyj`, `ui/shared/neocom/charsheet/charSheetUtil.pyj`, `ui/services/medals.pyj` and `facWarSvc.pyj`. Consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), `ReadObjectTuple2`, `ReadObjectList` and `ReadObjectNone`, against Eden's existing explicit adapters. No codec, schema or gameplay-state changes were required. The screenshot establishes the reported partial rendering, not acceptance of the correction.

**Automated validation.** Development build passed with zero warnings/errors; filter `FullyQualifiedName~CharacterSheetServiceTests|FullyQualifiedName~SheetReadsOtherPilotsPublicProfilesAfterSelection|FullyQualifiedName~AgentDirectoryServiceTests` passed **17 tests in four seconds**, with four workers. Final root validation in an isolated checkout passed tool/solution restores, build with zero warnings/errors, **74 focused .NET tests in 12 seconds** with four workers, catalog setup policy **3/3**, formatting policy **9/9**, and formatting/140-column verification. The complete sequence took **30 seconds**. Final filter: `(FullyQualifiedName~CharacterSheetServiceTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~AgentDirectoryServiceTests|FullyQualifiedName~SecurityStatusServiceTests|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting)&FullyQualifiedName!~HomeCloneTransferSendsInventoryAndStationSessionChangeBeforeItsSuccessfulReply`. The excluded pre-existing clone-transfer notification failure was reproduced on unchanged baseline during the preceding milestone, as documented below. The isolated run excluded concurrent travel edits. After travel commit `8d4f521` landed, the complete root sequence was repeated on the integrated version using `--artifacts-path .artifacts/public-info-followup` to preserve the running server: the same **74 tests passed in nine seconds**, all build/policy/format checks passed, and the sequence took **28 seconds**. No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled. Native tab layout, portraits and input remain unverified.

**Optional maintainer checks.** Restart with the updated server, reopen the other pilot's Show Info, and check the biography, employment-history and empty decorations tabs.

## Other pilot Show Info (November 4, 2026)

The maintainer's screenshot reports **Invalid Packet Destination: Unsupported local call charMgr.GetPublicInfo3** when opening another station guest's information. The pinned build **3662168** `CharacterInfoWindow.update_description_caption_and_sub_caption` indexes row zero of this reply to read `bloodlineID`. `construct_header_character` also reads row zero's `description` and `startDateTime`, and concurrently requests `corpRegistry.GetInfoWindowDataForChar(characterID)` through the local corporation service and the existing public `crimewatch.GetCharacterSecurityStatus` route. The corporation adapter passes only the character ID to the server, then reads `title1` through `title16`; its caller consumes `corpID`, `allianceID`, `title` and `militiaFactionID`.

`CharacterSheetHandler` now serves `GetPublicInfo3` as a native one-row `Rowset`, preserving Unicode names and biographies, and supplies the companion corporation `KeyVal`. Public player fields come from a narrow typed `IPilotCharacterSheet.ReadPublicProfile` projection of saved identity and biography, including pilots on another account without an active session. Starter NPC corporations have no alliance, militia or player titles. Existing `GetPublicInfo` keeps its direct `KeyVal` shape and now supports other saved pilots too; catalog NPC replies retain their earlier fields and also support the new calls. All three reads require pilot selection and one positive character ID, reject unknown characters and extra arguments/keywords, and accept the router's normal `machoVersion` metadata. Reads create no sheet rows, mutate neither pilot and emit no notifications. Account details, wallet, ship, skills and attributes are excluded from the public projection. No schema, gameplay calculation or codec changed.

References: inert inspection of `E:/EdenDev/3662168/tq/code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, particularly `ui/shared/info/characterInfoWindow.pyj` and `ui/services/corporation/base_corporation.pyj`. Consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), its instance/container reconstruction, against the existing explicit Rowset and KeyVal adapters. The game was not launched and no gameplay Python was executed. The screenshot establishes the original error, not native acceptance of this fix.

**Automated validation.** Final root validation in an isolated checkout passed tool/solution restores, build with zero warnings/errors, **68 focused .NET tests in 13 seconds** with four workers, catalog setup policy **3/3**, formatting policy **9/9**, and formatting/140-column verification. The sequence took **35 seconds**. Filter: `(FullyQualifiedName~CharacterSheetServiceTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~AgentDirectoryServiceTests|FullyQualifiedName~SecurityStatusServiceTests|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting)&FullyQualifiedName!~HomeCloneTransferSendsInventoryAndStationSessionChangeBeforeItsSuccessfulReply`. That excluded clone-transfer test also fails on untouched baseline `14d4fc5` (expects three notifications, receives nine); it remains a separate existing failure. The final result covers corrections to new test decoding/binding assumptions from earlier failed runs. The initial shared-directory build was blocked by the running server's DLL locks; separate-output and isolated builds passed. Concurrent uncommitted travel work was excluded from final validation. No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled. Native layout, portraits and input remain unverified.

**Optional maintainer checks.** After restarting with the updated server, open another station guest's Show Info; check the name, corporation, birth date and Unicode biography.

## Activity window preferences

Build **3662168** calls `activityMgr` from `eve/client/script/ui/services/activitiesSvc.pyj` (decompressed SHA-256
prefix `6aea93cdb391`). `LoadActivityStatus` at offsets 0–30 converts the zero-argument `GetActivityBadgeStatuses`
reply into a set of activity IDs. `OnActivitySeen` at offsets 31–74 calls `ActivitySeen(activityID)` and adds the ID
locally only after a true reply. `GetStatus` reads the integer `GetActivitiesPopState()` result. The window's checkbox
passes its checked value to `SetActivitiesPopState`, and `OnStatusChanged` at offsets 13–74 restores the checkbox
if the reply is false. Eden accepts booleans and the integer states 0 and 1. A new pilot starts with the popup enabled.

Eden admits seen IDs from the pinned `client/newactivities` catalog, which contains **46** records. The selected
pilot's seen IDs and popup preference participate in the resident character-settings checkpoint. A repeated seen
request succeeds without adding a second entry. The reply is a Python list of integer IDs. The client computes the
red dot from its own active banners and the seen IDs it receives. Local EVE.js **261130.2**
`services/activity/activityMgrService.js` (SHA-256 prefix `09d7cece1f0e`) corroborates the replies and default.
[Pinned catalog sources](../../tools/catalog/build-3662168.json)

## Character settings

Inert code-object inspection of build **3662168** `eve/client/script/ui/services/characterSettingsSvc.pyj` confirms `GetCharacterSettings()` returns a dictionary, `SaveCharacterSetting(settingKey, value)` saves an opaque serialized string and `DeleteCharacterSetting(settingKey)` removes it. `Save` limits each value to **102400** characters/bytes and sends empty/None edits through `Delete`. It updates its local cache after successful RPCs; no server notification is required. Eden accepts text and binary payloads without interpreting serialized contents, preserves Unicode and arbitrary bytes, and rejects extra target IDs, invalid shapes, unexpected keywords and oversized values. Keys use an Eden-specific nonblank, no-NUL, 128-character bound. Every operation uses the selected pilot; there is no editable target argument.

World version **40** adds `WorldCharacterSetting`, keyed by pilot and name, with a foreign key and an exclusive text/binary value constraint. Upserts and deletes are transactional. Upgrading version 39 creates empty settings and retains existing attributes, biography and skills; missing keys delete idempotently. Settings apply only to client preferences: saving a preference does not implement any gameplay feature it describes.

Reference: installed `code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Consulted [Carbon Blue Marshal.cpp at fcbf0c2](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), including separate byte-string and Unicode representations. No codec or transport changes are required.

**Automated validation.** Focused filter: `FullyQualifiedName~CharacterSettings|FullyQualifiedName~CharacterSheet|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`: **34 passed**, approximately **3 seconds** runner duration. Tests cover real router/wire requests, selection gating, Unicode/binary values, independent pilots, replacement/deletion, rejected edits with unchanged state, exact size boundaries, restart persistence and version-39 migration. Tool/solution restores, solution build (zero warnings/errors), both Python policy suites (3 catalog and 9 formatting tests) and formatting verification passed; final build/test/policy/format checks took approximately 16 seconds combined. Initial development builds exposed a missing test import, and the first focused run exposed a Unicode reply mismatch; both were corrected before the passing run. No full .NET suite was run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Save a client preference using `characterSettings`, reconnect, and confirm it reloads; clear it and confirm it remains cleared after reconnect. Native presentation is unverified.

## Persistent task tracking

Build **3662168** `monolith_task_tracker/client/monolithTaskTrackerSvc.pyj` calls `GetCompletedAchievementsAndClientEventCount()` and reads dictionaries named `completedDict` (numeric task IDs to FILETIME timestamps) and `eventDict` (client event names to cumulative counts). `UpdateClientAchievmentsAndCounters(completedDict, dict(stats))` sends the whole snapshot, including at shutdown; the misspelled RPC name is intentional. Eden now saves these per selected pilot instead of returning permanent empty dictionaries and acknowledging discarded writes. Repeated or stale snapshots take the maximum counter value without adding counts twice. The first accepted completion timestamp remains stable.

The pinned catalog supplies **68 task definitions** and **131 event definitions**, including disabled tasks, thresholds and multi-condition tasks. Completion requires every condition on an enabled definition; empty conditions do not auto-complete. Only catalog events prefixed `client_` may be updated by the client. New reported client completions must satisfy their conditions, and timestamp values must be positive and no later than server time. Unknown tasks/events, server-counter writes, unearned completions, invalid types, negative counts, duplicate entries, oversized batches, extra arguments and keywords fail atomically. The client may echo previously fetched server completions, but cannot create them or rewrite their timestamps. Missing entries never erase existing progress. Concurrent snapshots retain the highest cumulative count; server increments saturate at signed 64-bit maximum.

Server-owned activities now record progress in the same transaction as the successful operation: actual warp entry, stargate transfer, docking/undocking, market buy/sell executions, mining activation and successful yield, fitting a new module and its high/medium/low rack, boarding/recovery, skill injection and training starts, manufacturing install/delivery, ore reprocessing, contact creation, NPC destruction and pilot hull loss. Failed actions and no-op retries do not earn duplicate events. Warp orders and alignment alone do not set `HasEverWarped`; authoritative simulation records the first transition into warp, including when another session advances the shared system. `eve/client/script/ui/camera/enterSpaceCamera.pyj` `_OnActivated` uses this boolean to choose between `AnimEnterFirstTimeEverInSpace` and normal `AnimEnter`. History begins when this upgrade is installed; earlier activity is not reconstructed from ambiguous positions.

World version **44** adds pilot-keyed `WorldTaskCounter` and `WorldCompletedTask`; version-43 upgrade preserves contacts, insurance and other saved state. Reads return completed tasks plus client counters, while server counters remain authoritative. Records survive reconnect/reopen. There is no new reward grant or client notification protocol. Server completions are available through the next status fetch. The pinned legacy service's `IsEnabled()` itself returns **False**; server persistence does not re-enable its old achievement interface. Agent missions, player-corporation operations, probing, wormholes and other missing gameplay do not earn server activities merely because a corresponding catalog task exists.

References: unchanged pinned archive SHA-256 recorded above. Inspected the tracker, loader, stats tracker, event constants and entry camera as inert code objects. Consulted [Carbon Blue dictionary decoding at fcbf0c2](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp); existing numeric-key and string-key dictionary adapters are reused. No codec changes, gameplay Python execution or client launch occurred.

**Automated validation.** Development checks cover native router/wire shapes, selection gating, cumulative and stale updates, private pilots, concurrent writes, threshold/multi-condition/disabled tasks, repeated warp entry and cancellation, gameplay event counts, rejected requests with unchanged state, forced completion-write rollback and version-43 migration/restart persistence. An early native fixture expected the wrong decoded dictionary type. Added event assertions caught fitting stack-remainder notifications being counted as new fitted modules; the event filter now requires a module entering an actual fitted slot. A subsequent focused development run passed **257 tests** in approximately **44 seconds**, followed by correction-focused checks.

Final filter `FullyQualifiedName~TaskTracking|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~Eden.Protocol.Tests.Flight|FullyQualifiedName~PilotContactsTests|FullyQualifiedName~MarketTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.MiningTests|FullyQualifiedName~IndustryTests|FullyQualifiedName~FittingTests|FullyQualifiedName~PilotFleetTests|FullyQualifiedName~PilotTrainingTests|FullyQualifiedName~PilotSkillBookTests|FullyQualifiedName~ReprocessingTests|FullyQualifiedName~PilotCombatTests|FullyQualifiedName~MissileCombatTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~Insurance|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` selected **384 cases**: **383 passed**, one assertion failed, in approximately **65 seconds**. The new competing-kill assertion incorrectly assumed the first pilot would win; it now checks the actual winner and no credit for the loser. The validation sequence stopped before Python/format checks when this failed. Only that test assertion changed afterward. The affected filter `FullyQualifiedName~PilotCombatTests|FullyQualifiedName~TaskTracking` then passed **33 tests** in approximately **13 seconds**. Both filters used `dotnet test --no-build` and `-- xUnit.MaxParallelThreads=4`. Tool/solution restores and builds passed with zero warnings/errors; after the correction, build, affected tests, both Python suites (3 catalog and 9 formatting tests), formatting and diff checks passed in **31.93 seconds** combined. The other 383 passing cases were not repeated after this test-only correction. No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** After a pilot's first real warp, reconnect and check normal space-entry camera behavior. The pinned legacy achievement UI is disabled; no task-window acceptance is claimed.

## Persistent home stations and docked clone transfer

The following record describes the original NPC rollout and its historical fees. [Current home station rules](#upwell-home-stations)

The old `home_station.get_home_station()` compatibility reply used `DockedPilot.StationId`, which describes the ship's current/last docked station. Travelling therefore changed the reported medical home without an explicit selection. Eden now keeps the medical home separately from the active ship's docking reference. New characters save their initial school spawn as home. Version-44 saves have no historical medical-home record, so the upgrade captures each pilot's active ship's last station once; later travel/reopen never rewrites it.

Build **3662168** `homestation/client/service.pyj` confirms `get_home_station()` returns KeyVal fields `id`, `type_id`, `solar_system_id` and `is_fallback`. `get_home_station_candidates()` returns a list with `id`, `type_id`, `solar_system_id`, `is_current_station`, `is_school_hq` and numeric `errors`. `set_home_station(stationID, allowRemote)` takes two positional arguments. A successful change sends `OnHomeStationChanged(newID)`, whose native listener clears cached home/candidate data. Eden also sends the wallet balance notification after the committed fee. Same-home requests fail without a second debit. An invalid saved destination falls back to the school HQ with `is_fallback=True`; selecting a valid destination repairs the saved choice.

For current NPC-corporation membership, candidates are the docked NPC station and the school corporation's pinned **headquarters**, which is distinct from the AIR starting station. The school HQ remains eligible from space. `homestation/validation.pyj` treats both current-station and school-HQ changes as exemptions from remote-office cooldown. Thus `get_next_remote_change_time()` correctly returns None for these pilots; `allowRemote=True` does not authorize arbitrary stations. Corporation offices, standings-based faction access and structure homes await their corresponding gameplay. Wormhole systems and Pochven are rejected with the pinned candidate codes **1** and **6**; an already-selected home has code **2**. RPC races and malformed requests fail with a readable validation error.

Home relocation costs **100,000 ISK**, the fee established by [CCP's Rhea clone changes](https://www.eveonline.com/news/view/a-new-era-of-clones). Eden applies this fixed fee to supported home selections and credits no station wallet. A persistent **Clone Transfer / entry 52** debit identifies the destination station and its operator; the wallet and home commit with that journal entry. This is Eden's fixed fee policy rather than a dynamic retail pricing feed. Insufficient funds, unknown/remote targets, duplicate requests and failed ledger writes leave home and wallet unchanged. The native UI's school lookup also needs `corpRegistry.GetCorporation()` for the caller's NPC corporation and `corpmgr.GetCorporations(corporationID)` for another school corporation. Both now return a native DBRow containing pinned NPC identity, ticker, headquarters, system, faction, CEO, tax and share metadata. These read operations do not implement player-corporation management.

`self_destruct_clone()` is a session-changing RPC with no arguments. Pinned client validation requires a **docked capsule away from its home**. Eden verifies that condition against saved state, creates one standard Capsule **670**, switches the active ship and destroys the retired capsule inside one transaction. The replacement is docked at the saved home; other hangar assets, wallet and skill points are retained. Capsule loss records task progress but pays no insurance, creates no combat wreck and grants no recovery kit. A dedicated transfer audit retains old/new capsule identities, stations and time. The expected old ship and unique retired-capsule key prevent competing/repeated calls from transferring twice. Session handling releases old location bindings, sends retired/new capsule inventory changes and the updated brain before the native ship/station session delta, then replies None. Space self-destruction and hostile capsule combat remain separate work; personal jump clones and learning implant destruction are implemented in later milestones.

World version **45** adds `WorldHomeStation`, `WorldHomeStationPayment` and `WorldHomeCloneTransfer`. Pilot foreign keys and transactional creation preserve existing saves. The retired hull identity has no ship foreign key. References: unchanged pinned archive SHA-256 recorded above; inert inspection covered the home service/types/candidates/validation, school lookup, corporation row loader and `appConst.refCloneTransfer=52`. Consulted Carbon Blue **fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae** `Marshal.cpp` and `PyRowSet.cpp` for existing dictionaries and DBRow forms. No codec changes, gameplay Python execution or client launch occurred.

**Automated validation.** Development coverage includes home stability through real docking/travel, school HQ versus current station, payment/journal/notification fields, selection gating, malformed/forged requests, regional error codes, no-funds rejection, concurrent changes and capsule transfer, forced payment/transfer rollback, original assets/skills, fallback repair, old binding invalidation, session-packet ordering, migration and restart persistence. Initial fixtures lacked capsule volume and assumed the wrong starting skill points; both were corrected before passing tests. The focused neighbor run passed **137 tests** in approximately **16 seconds**; the new native transfer and additional transaction cases passed **14 tests** in approximately **4 seconds**. Final filter `FullyQualifiedName~HomeStation|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~CharacterCreation|FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~PilotFleetTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~Insurance|FullyQualifiedName~TaskTracking|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, run with `dotnet test --no-build` and `-- xUnit.MaxParallelThreads=4`: **213 passed**, approximately **45 seconds**. Tool/solution restores, solution build (zero warnings/errors), both Python suites (3 catalog and 9 formatting tests), formatting and diff checks passed in **68.20 seconds** combined. Pinned archive SHA-256 was rechecked and matches the recorded build. No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Change home to a school HQ or current station and reconnect to inspect the home and wallet debit. From a docked capsule elsewhere, confirm the home-panel transfer and destination hangar. Native rendering and interaction remain unverified.

## Remote home station selection at corporation offices

The following record describes the original corporation office rollout and its historical fees.
[Current home station rules](#upwell-home-stations)

Members of an active player corporation can select an NPC station where the corporation rents an office. The existing
candidate list reads current membership and leases from the resident world. Cancelling a lease removes the station from
the corporation office choices. A previously selected NPC home remains a respawn destination. [CCP Corporation Offices](https://support.eveonline.com/hc/en-us/articles/203209652-Corporation-Offices)

A confirmed remote relocation charges the existing **100,000 ISK** fee and starts a **365-day** cooldown. A later change
at the current station or to the pilot's school headquarters can proceed during the cooldown and preserves its deadline.
Remote candidates show error **3** while the cooldown is active, and the next remote change becomes available at the
exact saved deadline. World schema **235** adds the nullable `WorldHomeStation.NextRemoteChange` column. The resident
transaction commits the destination, cooldown, wallet debit, and Clone Transfer journal entry together and persists them
through the existing checkpoint projection. [EVE University Home Station](https://wiki.eveuniversity.org/Home_Station)

Build **3662168** `homestation/const.pyj` defines `timedelta(days=365)`. `homestation/validation.pyj` defines the current
station and school exemptions and code **3**. The client selection page subtracts `datetime.utcnow()` from the result
of `get_next_remote_change_time`, so the active reply uses a UTC Python `datetime` and the expired reply uses None.
`homestation/client/service.pyj` catches `RemoteChangeNotExpectedError` to ask for confirmation and the selection page
handles `ChangeHomeStationValidationError`. Both classes appear in `homestation/whitelist.pyj`. The stock archive
SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. The pinned NPC station catalog resolves
each office's station type, system, region, and service operator.

EVE.js **261108.1** `homeStationService.js` also reads the corporation's leases, confirms remote changes, uses the
365-day deadline, and returns the UTC datetime as a ten-byte constructor argument. Its SHA-256 is
`f5f277e87933bd1969c154becd3bc1eb79a85e9fd81d06e7141bd899c403db72`. Eden uses the existing outbound Blue reduction
for native objects and the Macho exception response. [Carbon Blue Marshal.cpp](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp)

**Automated validation.** The exact `NativeOfficeSelectionChargesOnceAndUsesAnExactSavedCooldown` and
`Version234HomeStationMigratesWithNoRemoteCooldown` filters both passed in 5.30 seconds of combined case time. They
cover leased and unleased destinations, native confirmation and cooldown replies, local and school exemptions, lease
removal, wallet and checkpoint state, the exact expiry boundary, and migration from version 234. The shared feature
build reported zero warnings or errors. Results are in `artifacts/feature-tests/results/c5630c7f18a74c9198b23de5764dfb90/tests.trx`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** With a rented NPC office away from your current station, use Character Sheet → Home Station.
Confirm the remote change and check the countdown and Clone Transfer wallet entry after reconnecting.

## Upwell home stations

The Home Station panel accepts an eligible Upwell structure while the pilot is docked there. The structure needs no Clone
Bay, and changing home is free at both NPC stations and structures. Wallet history displays earlier Clone Transfer
debits. The current dock and school HQ bypass the 365-day cooldown for NPC corporation offices. Home Station uses
the structure's full item ID. CCP added free relocation and home redemption in version 19.01.
[CCP 19.01 notes](https://www.eveonline.com/news/view/patch-notes-version-19-01) ·
[EVE University Home Station](https://wiki.eveuniversity.org/Home_Station)

Build **3662168** `homestation/session.py:17–26` (`5570fcb693ee`) bases local eligibility on `stationid` or `structureid`
and excludes pilots controlling the structure. `homestation/validation.py:30–35` (`97ce3dd23a04`) defines the current-dock
and school exemptions. `homestation/client/service.py:164–172` (`1b1d9fde421e`) handles `OnHomeStationChanged(id)`
and zero-argument `OnHomeStationMovedFromStructure()`. The fallback text in `homestation/client/ui/page/home.py:172–173`
(`f873607c0140`, label **574702**) names the school HQ as the temporary home until another selection. Local EVE.js
**261108.1** `homeStationService.js:328–380` (`f5f277e87933`) and `homeStationRuntime.js:69–137` (`4bc94293d57f`)
provide comparisons for free relocation and structure departure. The build 3662168 decompilation report records archive
SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

Both capsule loss and docked self-destruction create the replacement capsule in the structure hangar when it is home.
Self-destruction checks current docking access before retiring the capsule. Ordinary item redemption to home can deliver
there from space. On destruction or completed unanchoring, schema **253** preserves the relocation to the school HQ and
returns `is_fallback=True` until the pilot explicitly chooses a home. The departure commits the home and retains its
remote cooldown before notifying the affected pilot's connected session. Remote choices use existing NPC office leases.

EVE.js `homeStationSelfDestructRuntime.js:39–46` (`1a94a56b7626`) checks the destination ACL before voluntary transfer.
`shipDestruction.js:1449–1471` (`23aa50f04175`) and `userService.js:465–475,1030–1045` (`ef2e6cded872`) resolve the saved
location for combat respawn and home redemption. CCP also describes an offline Clone Transfer notification. Its pinned
formatter `StructureCloneMoved` is empty and the current notification-center type remains unverified.
[CCP 19.01 notes](https://www.eveonline.com/news/view/patch-notes-version-19-01)

**Automated validation.** The exact `NativeUpwellHomeSurvivesReopenAndRespawnsCapsulesUntilDeparture`,
`HomeRewardReachesSavedUpwellHangarWhileInSpace`, `LegacyHomeStationUpgradesInitializeAndPreserveRemoteCooldowns`
and `MissingHomeAndFallbackRollBackTheFatalHitInsteadOfLosingThePilot` methods passed all five cases in 17.85 seconds
after an 18.93-second build. They cover the full native structure ID, free selection, docking-access rejection, both capsule
transfer paths, home delivery from space, exact unanchoring, preserved cooldown and rollback when no home can resolve.
The solution build passed in 0.83 seconds with zero warnings or errors. The final focused run passed **179 cases**
in **76.68 seconds** across `HomeStationTests`, `HomeStationServiceTests`, `Structures.StructureTests`,
`UpwellJumpCloneTests`, `AssetSafetyTests`, `CapsuleCombatTests`, `Redemption`, `WorldMigrationTests`,
`ServerServicesTests`, `GameplayDependenciesTests` and `ResidentAdmissionTests`. The final run excluded three cases
that also failed on clean commit `0dc09511`, along with the passing case from the same theory. The affected methods
are `WarmBackgroundBatchCreatesAnotherFounderWithoutSqlOrRebuildingItsFit` and
`RoutineProjectionPersistsNewResidentFounderBeforeItsDependents`.
Both Python policy suites, the catalog access policy, scoped CSharpier, the 140-character check, documentation links and
the Git diff check passed. The repository-wide formatter flagged six ignored Roslyn dependency XML files. The exact
concurrent home update and rollback test passed again in 11.16 seconds after wrapping its SQL fixture.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Set home while docked at an Upwell structure with no Clone Bay, then transfer from a
docked capsule at an NPC station. After the structure finishes unanchoring, open Home Station and verify the school fallback.

## Home station eligibility and native validation

The pinned Home Station cooldown tooltip (build **3662168**, `client/localization_fsd_en-us` label **574525**) says a
pilot who joins a different corporation before age 30 days gets a fresh remote move. `homestation/client/service.py:174–179`
(`1b1d9fde421e`) clears the cached home and cooldown when the `corpid` session value changes. Eden clears the existing
deadline in the corporation membership transaction. The exact 30-day boundary keeps the prior deadline, and a subsequent
confirmed remote relocation starts a new 365-day cooldown. [CCP Phoebe patch notes](https://www.eveonline.com/news/view/patch-notes-for-phoebe) ·
[EVE University Home Station](https://wiki.eveuniversity.org/Home_Station)

Thera's four NPC stations can be home. The pinned catalog lists system **31000005** and stations **60015148–60015151**.
Local EVE.js **261108.1** `homeStationRuntime.js:58–66` (`4bc94293d57f`) corroborates the Thera exception. Candidate lists
show code **1** for disallowed wormhole destinations, **6** for Pochven, and **4** for a system occupied by an enemy militia.
The pinned label **574538** names enemy occupation. Eden checks the pilot's effective militia and the system's current
occupier at selection, so a change of control can make the same station available. [CCP Thera and the Shattered Wormholes](https://www.eveonline.com/news/view/thera-and-the-shattered-wormholes)

`homestation/validation.py:11–26,60–88` (`97ce3dd23a04`) and `homestation/whitelist.py` (`abf20e268336`) establish the
native `ChangeHomeStationValidationError([reasons])` and `SelfDestructCloneValidationError([reasons])` constructors.
The selection page catches the first error (`homestation/client/ui/page/select.py:114–129`, `433dfb99cb46`). The home
page catches the second (`homestation/client/ui/page/home.py:309–315`, `f873607c0140`). Invalid or stale candidates return
code **5**. Clone self-destruction can report several reasons, in the pinned order **3** already home, **1** undocked,
and **2** wrong hull. EVE.js `homeStationSelfDestructRuntime.js:58–73` (`1a94a56b7626`) corroborates code **0** for
unavailable transfers such as lost docking access.

**Automated validation.** The exact `JoiningAnotherCorporationResetsTheRemoteCooldownOnlyBeforeThirtyDays`,
`InvalidRequestsCannotSpendMoneyChangeHomeOrForgeAnotherPilotsDestination`,
`TheraNpcHomeAllowsSelectionWhileOtherWormholeAndPochvenHomesAreRejected`,
`EnemyOccupationRejectsHomeSelectionUntilTheSystemChangesHands` and
`NativeUpwellHomeSurvivesReopenAndRespawnsCapsulesUntilDeparture` methods passed all six cases in 15.35 seconds after a
12.97-second build. The tests cover one tick before and exactly at the age cutoff, the durable deadline, remote selection
after joining, linked candidate and mutation errors, Thera, hostile occupation changes and Upwell transfer rejection.
The solution built in 0.71 seconds with zero warnings or errors. The focused run passed **182 cases** in **51.69 seconds**
with `HomeStationTests`, `HomeStationServiceTests`, `CapsuleCombatTests`, `JumpCloneTests`,
`HomeCloneTransferSendsInventoryAndStationSessionChangeBeforeItsSuccessfulReply`, `CorporationMembershipTests`,
`PlayerCorporationTests`, `CorporationRemovalQueueTests`, `CorporationBulkRemovalTests`, `CorporationClosureTests`,
`CorporationRecruitmentTests`, `MilitiaEnlistmentTests`, `MilitiaOrganizationTests`, `MilitiaHubTests`,
`FactionWarzoneFoundationTests`, `GameplayDependenciesTests` and `ServerServicesTests`.
Both Python policy suites, catalog access, scoped CSharpier, line width, documentation links and the Git diff check passed.
The repository-wide formatter flagged six ignored Roslyn dependency XML files.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open Home Station after a pilot younger than 30 days joins a different corporation and
verify that the remote countdown clears. Verify the candidate explanation at an enemy-occupied station.

## Catalog agent directory and saved agents

Replaced the permanent empty `agentMgr.GetAgents()` rowset with the complete live agent catalog. Inert inspection of build **3662168** `eve/client/script/ui/station/agents/agents.pyj` `__GetAllAgents` confirms the client clones the rowset, indexes by `agentID` and filters by `stationID`, **`solarsystemID`** (lowercase s), `corporationID`, `factionID` and `agentTypeID`. Eden preserves those columns plus division, level and locator status. The legacy `quality` column uses **20** as the retired payout-quality value; [CCP's Incursion 1.5 notes](https://www.eveonline.com/ja/news/view/patch-notes-for-incursion-1.5-1) removed varying agent quality in 2011. This column does not implement mission payout or access rules.

`client/npccharacters` is authoritative for active status and agent metadata. It contains **10,966 active agents** across all **12 active agent categories**, plus **427 other active NPC characters**. Deleted entries and NonAgent category **1** are excluded from the agent directory. Station/system mappings come from pinned stations, factions from pinned NPC corporations, and absent station/faction values retain None. Space metadata can supply a system where no catalog station resolves; existing station assignments are preserved. Returning an event agent in this directory does not spawn its encounter or offer missions.

NPC identities now resolve through `config.GetMultiOwnersEx`, including name IDs for client localization. English text comes from `client/localization_fsd_en-us`, with `sde/npcCharacters.name.en` as fallback. No NPC receives a fabricated name. All **11,393 active NPCs** in the installed pinned catalog have a valid name. NPC owner and public-name text uses explicit Unicode, preserving accents; player owner replies retain their existing wire representation. `charMgr.GetPublicInfo(NPC)` and `GetCharacterDescription(NPC)` return catalog profile/biography data. Public fields include corporation, race, bloodline, school, ancestry, gender and original UTC creation time when available.

The same native address-book service uses **`charMgr.AddContact(agentID)` with one argument** for an NPC agent, rather than the five-argument player-rating operation. `GetContactList().addresses` includes these IDs; its native consumer detects NPC characters and places them in its `agents` list. Eden saves these as private agent bookmarks with neutral relationship and no watchlist or label bits. `DeleteContacts([ids])` removes agents and player contacts in the same transaction, including mixed batches. Duplicate adds are idempotent, concurrent adds save once, and unknown/deleted/non-agent IDs are rejected. Player rating, label and blocking operations do not edit NPC standings. Saving an agent records the existing contact-added task event once. The client refreshes its own agent/address-book cache after successful edits, so no duplicate notification is sent.

World version **46** adds `WorldAgentContact(PilotId,AgentId)` with an owner foreign key; NPC identities belong to the separate catalog. Existing player-contact foreign keys and home/insurance/task state remain unchanged. Restart retains saved agents. The catalog directory is a singleton lazy snapshot with ID indexes, rebuilt on server restart. A full read-only snapshot check against the installed catalog verified **10,966 unique agents**, valid location/type metadata and **11,393 named NPCs**. The final development snapshot load took approximately **7.50 seconds**; later requests reuse it. Ordinary player owner/profile requests do not initialize this snapshot: pinned `idCheckers.IsNPCCharacter` and `inventorycommon.const` define the inclusive NPC range **3,000,000–3,999,999**. A focused regression proves that player requests do not parse even deliberately invalid NPC data.

References: unchanged pinned archive hash was rechecked; inert inspection covered agent rowset caching, NPC owner classification and the address-book add/delete/load branches. Consulted the existing Carbon Blue `Marshal.cpp` dictionary and rowset adapters at **fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae**; no codec changes were needed. No gameplay Python was executed and no client was launched. Mission conversations/offers, journal progression, locator execution, earned NPC standings and static NPC-to-NPC standings remain unfinished routes/systems; a populated directory does not claim those features.

**Automated validation.** Development filter `FullyQualifiedName~AgentDirectory|FullyQualifiedName~Contacts|FullyQualifiedName~CharacterSheet|FullyQualifiedName~OnlineStatus` passed **43 tests** in approximately **5 seconds**. Tests cover every active category, native fields and request validation, deleted/non-agent entries, localization/SDE fallback, nullable locations/factions, NPC/public owner profiles, scalar agent add, private persistence, concurrent/repeated adds, mixed deletion with forced rollback, version-45 migration and cold-path snapshot isolation. Early development corrected a record-list comparison assertion and byte-string header expectations; Unicode wire checking also exposed an incorrectly encoded accented fixture and led to explicit NPC Unicode replies. The separate full pinned-catalog check is read-only and does not open the world database. Final filter `FullyQualifiedName~AgentDirectory|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~PilotContactsTests|FullyQualifiedName~CharacterSheet|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~StationGuestTests|FullyQualifiedName~TaskTracking|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, run with `dotnet test --no-build` and `-- xUnit.MaxParallelThreads=4`: **139 passed**, approximately **15 seconds**. Tool/solution restores, solution build (zero warnings/errors), both Python suites (3 catalog and 9 formatting tests), formatting and diff checks passed in **36.87 seconds** combined. No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Inspect agent lists in a station/Agency and an NPC profile. Save an agent, reconnect, and remove it from People and Places. Native rendering and interactions remain unverified; mission gameplay is still pending.

## Clone jump station cache updates

A cross-station clone jump changes the inactive body listings at both NPC stations. Eden now sends a station cache
invalidation for the outgoing body's station and for the destination where the arriving body became active. A local swap
sends one station invalidation. The general clone cache still refreshes once.

Build 3662168's route inventory locates the station-bound `GetStationCloneState` read in `clonejumpsvc.pyj`.
EVE.js `jumpCloneRuntime.js` (`9a1082e0c456`) invalidates both locations when settling an activation. The selected-pilot
regression checks both station IDs alongside the existing ship replacement and location binding updates.
[EVE University jump clones](https://wiki.eveuniversity.org/Jump_Clones)

## Persistent personal jump clones

Replaced the permanent empty `jumpCloneSvc.GetCloneState()` with per-pilot installed bodies and the last cross-station jump time. `clones` remains a native rowset with `jumpCloneID`, `locationID` and Unicode `cloneName`; `implants` returns the body's installed `jumpCloneID`/`typeID` rows. No clone receives fabricated implants. Names up to **100 characters** and body identities persist when jumping into and later leaving a body. Several bodies may share one NPC station, following [CCP's March 2021 change](https://www.eveonline.com/news/view/quality-of-life-updates).

Inert inspection of the pinned `clonejumpsvc.pyj`, `jumpClonesPanel.pyj` and station `base.pyj` establishes these RPCs: `GetPriceForClone()`, `ValidateInstallJumpClone()`, `InstallCloneInStation()`, `SetJumpCloneName(cloneID, name)`, `DestroyInstalledClone(cloneID)` and `CloneJump(destinationLocationID, cloneID, quotedCost, confirmed)`. Preflight returns the pinned localization label or label/arguments tuple for missing skill/capacity; station availability is independently checked, and installation revalidates everything. Both installation and activation charge **900,000 ISK**, from `appConst.costJumpClone`. Native wallet journal types are installation **55** and activation **128**. Charges, balance, body changes, cooldown and capsule replacement commit together. Destroying an installed body never refunds its fee. Malformed arguments, foreign/active/deleted bodies, stale capsules, forged destinations or fees, inadequate funds and jumps in space fail without changing saved state.

Installation requires station service **24**, Jump Clone Facility. Capacity comes from earned Infomorph Psychology **24242**, Advanced **33407** and Elite **73910**, with ranks **1/5/12** from the catalog. Each trained effective level adds one body. Pinned race-specific Alpha grades cap Psychology at I and exclude the other clone skills. Alpha pilots can continue using bodies acquired as Omega, consistent with [CCP's Alpha facts](https://support.eveonline.com/hc/en-us/articles/213811425-Alpha-Clones-and-Omega-Clone-lapsing-Quick-Facts). Capacity is checked for new installations rather than deleting existing bodies after a lapse. Character primes and native brain modifiers expose `maxJumpClones` **979** and `cloneJumpCoolDown` **1921** using the same effective skills as the server. Infomorph skill completion also sends character attribute updates to the existing godma cache, so the panel need not reconnect to observe its new cooldown or capacity.

Cross-station jumps require a capsule and a **24-hour** cooldown reduced by one hour per effective Infomorph Synchronizing **33399** level (catalog rank **2**). The exact deadline is allowed. Swapping within the current NPC station bypasses that check and neither clears nor restarts an existing cross-station timer, following [CCP's 20.07 patch](https://www.eveonline.com/news/view/patch-notes-version-20-07) and the pinned panel's `validate_jump_to`. In ordinary NPC stations, a body is left at departure even if that station lacks an installation facility. A swap does not consume extra capacity. Remote jumps involving Pochven or wormhole systems other than **Thera 31000005** are rejected. See [CCP's jump-clone restrictions](https://support.eveonline.com/hc/en-us/articles/203217202-Jump-Clones) and [Pochven NPC clone bays](#pochven-npc-clone-bays). [Mobile capital vat bays](capital-logistics.md#mobile-jump-clones) support invite-based installation and capsule arrivals from NPC stations. [Upwell jump clone bays](#upwell-jump-clone-bays) extend these stationary clone rules. Non-learning implant effects remain open.

The native client automatically calls `ship.LeaveShip(currentShipID)` when starting a jump from a hull. Eden now supports that docked operation, preserving the old ship, modules and cargo and selecting an existing local Capsule **670** or creating one. A clone jump retires only the departure capsule and selects a new capsule at the destination; it does not record a pod death, insurance payout or recovery grant. Home station and other assets stay in place. Actual home-clone self-destruction retires the active named body while preserving stored bodies and the jump timer. Old location bindings are released, and inventory changes, the brain, clone-cache invalidation and balance notifications precede the native session delta. Service bindings require the client's exact current-location/group tuple rather than None or an arbitrary location.

World version **47** adds `WorldJumpClone`, `WorldJumpCloneTimer` and `WorldJumpClonePayment`. Pilot foreign keys, an active-body uniqueness index and a location/active check constrain saved bodies. Payment audit identities survive body/capsule deletion. Version-46 upgrade and repeated opening preserve existing ships, skills, homes and balances. The pinned archive is unchanged from the hash above. Consulted Carbon Blue **fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae** `Marshal.cpp` tuple/list handling and `PyRowSet.cpp` descriptor conventions; existing explicit Blue adapters suffice. No game launch or gameplay Python execution occurred.

**Automated validation.** The 23 new focused cases cover wire schemas and selection gating, localized preflight shapes, Unicode names, journal entries, binding validation and session packet ordering; catalog ranks and Alpha/Omega limits; several bodies per station; repeated cross-station cycles at exact timer boundaries; same-station bypass without timer reset; lapse behavior; private ownership, stale/repeated requests, funds, facility and space rejection; concurrent installation; forced fee/swap rollback; ship/cargo preservation, active-body retirement, version-46 migration and restart persistence. Early development corrected catalog-fixture tracking, byte-label assertions and test travel positions outside docking range. The affected remap test was updated to assert the two newly exposed clone attributes alongside the five remappable values. Final filter `FullyQualifiedName~JumpClone|FullyQualifiedName~PilotFleetTests|FullyQualifiedName~HomeStation|FullyQualifiedName~PilotBrainTests|FullyQualifiedName~PilotTrainingTests|FullyQualifiedName~IndustryTests|FullyQualifiedName~MiningTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~Dogma|FullyQualifiedName~TypedServiceModelsTests|FullyQualifiedName~Eden.Protocol.Tests.Market|FullyQualifiedName~Eden.Protocol.Tests.Hosting`, run with `dotnet test --no-build` and `-- xUnit.MaxParallelThreads=4`: **200 passed**, approximately **31 seconds**. Tool/solution restores, build (zero warnings/errors), both Python suites (3 catalog and 9 formatting tests), formatting and diff checks passed in **52.06 seconds** combined. No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Inspect Jump Clones preflight, installed names and wallet entries in the native character sheet. Try the automatic ship departure, a cross-station jump and same-station swaps, then reconnect to inspect state. Native rendering, input and scene transitions remain unverified.

## Upwell jump clone bays

Pilots can install, name, activate and destroy personal jump clones stored at dockable Upwell structures. A Standup
Cloning Center (**35894**) must be online, and the pilot needs docking and clone service access. Multiple bodies may
share the structure within the pilot's Infomorph limit. Activation uses a docked capsule. A local swap preserves the
remote cooldown. Remote jumps between NPC stations and Upwell structures apply the existing system restrictions and
use the source facility's fee.
The debit, owner corporation credit, implant and body changes, and capsule replacement commit together.
[CCP Jump Clones](https://support.eveonline.com/hc/en-us/articles/203217202-Jump-Clones) ·
[CCP Upwell quick facts](https://support.eveonline.com/hc/en-us/articles/209985225-Upwell-Structures-Quick-Facts) ·
[CCP multiple clones per location](https://www.eveonline.com/news/view/patch-notes-version-19-02) ·
[EVE University Jump Clones](https://wiki.eveuniversity.org/Jump_Clones)

In pinned build **3662168**, `clonejumpsvc.py:61–100,117–166,194–228` (`f69b30f8e98f`) binds in the solar system
while docked in Upwell, uses zero-argument `InstallCloneInStructure`, and sends the full destination ID and price on
`CloneJump`. Dialog **4855** is `JumpCheckIntoStructure` for a remote jump. The station-style clone cache notifications
carry the full Upwell ID. The controlled-structure count used for service warnings includes all stored bodies there.

The corporation's existing default structure profile accepts grouped clone fees in whole ISK from **0** to **100,000,000**.
Pinned `slimProfileController.py:31–50` (`53036885263f`), `structureProfileController.py:54–70` (`1b8611ff6b0b`) and
`structureSettingsWnd.py:82–110` (`39b278327cfb`) establish `SaveProfileSettings(profileID, [(settingID, value, groupID)])`
and the grouped `GetProfileSettings` reply. Setting **23** is the Clone Bay fee. The native Medical row shows that fee in
Show Info and Structure Browser. Local EVE.js **261108.1** `jumpCloneRuntime.js` (`9a1082e0c456`) and
`structureProfilesService.js` (`59c021a1c2da`) supply comparisons for owner payment, quote and profile shape.

Schema **252** persists fees and keeps the historical clone and payment tables. Configured access lists select the most
specific matching membership and the lowest fee among matching lists at that rank. A profile with no clone fee rows uses
**900,000 ISK**. An explicit zero fee makes the service free. Offlining the module preserves bodies and implants. Removing
the last cloning module, completing unanchoring or destroying the structure deletes stored bodies and their implants.
The affected owners receive clone cache invalidations after commit.

**Automated validation.** On `2b1ec51a` plus the change, the exact `UpwellJumpCloneTests` methods
`NativeUpwellCloneFeesAndSwapsUseTheBoundLocationAndKeepTheirCooldown`,
`OfflineUpwellClonesSurviveButRemovingTheirCloningCenterDestroysStoredImplants` and
`UpgradingVersion251PreservesStoredClonesAndEnforcesCloneFeeAccessGroups` passed all four cases in 17.50 seconds.
They cover system binding, native fee display, wallet settlement, stale quotes, cooldowns, offline service, module loss,
unanchoring, clone cache invalidation, old clone and implant preservation, and access-list enforcement after reopen.
The solution built in 12.40 seconds with zero warnings or errors. The focused clone, implant, home station, structure,
asset safety, access-list, corporation wallet, migration and server registration selection passed all 251 cases in
129.33 seconds. Both Python policy suites, the catalog access policy, scoped formatting and documentation checks
passed. The repository-wide formatter reported six ignored Roslyn dependency XML files.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Set a Clone Bay fee in the structure profile. Compare the fee in Show Info with the
installation quote, then swap clones within the structure while a remote cooldown is active.

## Pochven NPC clone bays

Pochven NPC stations with a Jump Clone Facility accept installation and same-station swaps at **+3.00** personal Triglavian Collective standing. Clone jumps between stations and from an NPC station to a ship vat still apply the regional restriction at both ends. Local swaps use the existing capsule, implant, **900,000 ISK** fee and checkpoint paths. An existing remote cooldown is preserved.

CCP's [Triglavian Space service table](https://support.eveonline.com/hc/en-us/articles/360017005339-Triglavian-Space) and the [EVE University Pochven guide](https://wiki.eveuniversity.org/Pochven) give the local-use threshold. Inert inspection of the pinned build **3662168** archive confirmed that `clonejumpsvc.pyj` uses the standard NPC station install and jump calls and that `appConst.pyj` excludes Triglavian standings from social skill modifiers. The pinned catalog lists station service **24** on all six operations used by Pochven NPC stations. EVE.js snapshot `261108.1`, `services/station/jumpCloneRuntime.js`, confirms shared station pricing and a same-location cooldown exemption and has no Pochven-specific standing check.

**Automated validation.** The exact `PochvenCloneFacilitiesRequireStandingAndOnlyAllowLocalSwaps` regression passed in **10.03 seconds** after a **13.03-second** build. The focused jump clone, implant and home station filter passed **77 tests** in **32.96 seconds**. The two Rorqual clone vat methods passed **3 cases** in **17 seconds**. The test covers the standing boundary, rejected remote jumps, wallet charges, unchanged cooldown and checkpoint reload with no world SQL for the measured swap operations.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Install and switch to a clone at a Pochven NPC clone bay with +3.00 standing while a remote cooldown is active.

## Native redemption pairs and batched training queues, November 9, 2026

The maintainer reported **Choose an issued personal redeem token** when claiming 32 fixed SP rewards. The UI assembles dictionaries
with `tokenID`, `massTokenID` and `typeID`, but build **3662168** `eve/client/script/ui/services/redeemsvc.pyj`,
`RedeemService._HandleMctTokens`, converts ordinary rewards to **(tokenID, massTokenID) tuples** before `userSvc.ClaimRedeemTokens`.
The historical record below inspected the UI boundary; its dictionary-based automated tests missed this conversion. The handler now
accepts native pairs, requires the personal mass-token field to be None, and resolves each type from the authenticated account's
pending, unexpired tokens. Legacy dictionaries retain their validation. Cross-account IDs, mass-campaign IDs, malformed entries
and replay requests reject without spending rewards. The backend retains atomic claim and credit validation.

The subsequent maintainer log recorded **QueuedLevel cannot be tracked because another instance with the same key value for
{PilotId, Position} is already being tracked** in `PilotTrainingStore.UpdateCore`, called by `AccountRedemptionStore.Claim`.
Multiple SP credits rebuild a queue using the same database context. Bulk deletion removed saved rows while leaving tracked entries
alive, so the next rebuild collided with those identities. Queue reads now reuse tracked identities; replacement detaches only the
deleted pilot's queue entries before recreating them. Other pilots' tracked state is preserved. Credits, history, deadlines,
revisions and consumed tokens remain within the caller's transaction. Both active and paused queues reproduced the exact reported
exception before the correction. An intermediate assertion used an arbitrary reward order that crossed Alpha's passive-training
cap; the final preservation case explicitly orders smaller native rewards to isolate the queue regression.

Source evidence: inert inspection of the staged archive, SHA-256
**37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, includes `redeemItemsContainer.Controller.redeem`,
`RedeemService.ClaimRedeemTokens` and `_HandleMctTokens`; conversion occurs in the service after the UI controller. Existing
[Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp)
and Eden's tuple/list codec are reused without format changes. No client Python was executed. Related
[Insider changes](navigation.md#insider-tools-and-reward-destinations-november-9-2026) route fixed rewards into redemption,
recover misplaced stacks at startup and enable Skill Tool profiles and native command discovery.

**Automated validation:** Exact development filters covered `DeveloperToolsTests.SkillPointTokensGoToRedemptionAndClaimExactlyOnce`,
`RedemptionServiceTests.NativeClaimTuplePairsRedeemBatchedSkillPointsWithoutCreatingInventory` and
`DeveloperToolsTests.SlashDiscoveryReturnsNativeRoleFilteredCommandList`, followed by affected classes and immediate dependencies.
The initial 32-reward test passed without a queue; adding active/paused queues reproduced the reported exception before correction.
The broader affected run passed **432 tests** in **2 minutes 13 seconds**, with four test workers. Its filter was:

```text
FullyQualifiedName~Eden.Protocol.Tests.Inventory.DeveloperToolsTests|FullyQualifiedName~Eden.Protocol.Tests.Inventory.ItemSpawningTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotTrainingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.TrainingRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotSkillBookTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.FreeSkillPointTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SkillPointRewardTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SkillInjectorTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SkillInjectorLifecycleTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SkillExtractionTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SkillExtractionLifecycleTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.FreeSkillPointServiceTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.SkillInjectorServiceTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.SkillExtractionServiceTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.RedemptionServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.RedemptionTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.CourierServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.TranslocationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~Eden.Protocol.Tests.Fixtures.TestWorldSeedTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests
```

The subsequent catalog policy check stopped that sequence on the recovery routine's direct station read. Replacing it with the
shared `FindStation` reader passed policy; the final root sequence then passed **145 focused tests**, covering the corrected recovery,
creation, native redemption, administrative grant and hosting paths, in **40 seconds** (**43.41 seconds** including runner overhead).
The final filter was:

```text
FullyQualifiedName~Eden.Protocol.Tests.Inventory.DeveloperToolsTests|FullyQualifiedName~Eden.Protocol.Tests.Inventory.ItemSpawningTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.RedemptionServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.RedemptionTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting
```

Tool/solution restores, solution build (**zero warnings/errors**), catalog Python policy (**8 tests**), formatting Python policy
(**9 tests**), formatting verification (**1,447 files**), strict width and diff checks passed. The final required sequence took
**78.91 seconds**. UTF-8/final-newline checks on six edited documentation files, three unique new section anchors and eight new
cross-links also passed. An earlier required run was interrupted after the administrative-grant process test rejected a legitimate
**Slow world owner Open** warning under load; its assertion now permits only that exact warning shape while still rejecting every
other stderr diagnostic, and its exact method filter passed before the final sequence. Failed/interrupted and corrected development
runs are retained under ignored test artifacts. No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled. Maintainer screenshots/logs above describe failures before the final fix.

**Optional maintainer checks:** Restart the server, reopen Redeem Items and claim several SP rewards with a training queue present.

## QA redemption tokens

The native Insider `userSvc.CreateRedeemTokenQA` call queues an eligible catalog reward on the authenticated account.
It requires QA, low game master or high game master access and the session's own `userID`. The request accepts the native keyword fields for
quantity, blueprint runs and research levels, availability and expiry, label, description and automatic delivery.
Delayed tokens enter the normal redeem queue at the supplied time. Expired tokens cannot be claimed.

Blueprint copies and researched originals preserve their licensed runs and research levels. Soulbound ship SKINs and
supported boosters activate on the character as part of the redeem transaction. The existing token paths handle currency,
skill points, Expert Systems and account-bound training certificates. Invalid blueprint data and unsupported soulbound
types fail at issuance. Schema **294** saves the QA options alongside existing redemption records.

Build **3662168** `redeem/client/insider.pyj` sends these keywords and its demo includes a SKIN and a booster.
`redeem/data.pyj` treats soulbound rewards as character activations. EVE.js **261130.2** `userService.js` corroborates
the role and token fields. The stock archive SHA-256 appears in the [client route inventory](../client-routes/README.md).
[CCP redeeming items](https://support.eveonline.com/hc/en-us/articles/203383751-Redeeming-Items) ·
[EVE University medical boosters](https://wiki.eveuniversity.org/Medical_boosters)

Both QA route tests and four ordinary dependency cases passed in 29.85 seconds after a 37.23-second build.
The tests exercise self-only grants, delayed delivery after a checkpoint, blueprint attributes, SKIN and booster
activation, and the ordinary expiry, SKIN and booster paths.

## Persistent account redemption

`RedemptionHandler` replaces the empty account-level `userSvc.GetRedeemTokens()` reply and owns native `ClaimRedeemTokens(tokens, charID, useHomeStation=False)`, `TrashRedeemTokens(keys)` and selected-pilot `ReverseRedeem(itemID)`. The queue is private to the authenticated account and works before character selection. Issuance is a trusted local administrator operation through `--grant-redeem`, documented in the [Windows guide](../development-client.md#issuing-account-redeem-rewards); there is no issuance RPC or automatic reward fixture in a real save.

Ordinary native queue rows are `utillib.KeyVal` records with `tokenID`, nullable `massTokenID`, `typeID`, `quantity`, literal/localization label and description, nullable fixed `stationID`, FILETIME `dateTime` and `expireDateTime`, `soulbound=False`, `isAutoInject=False` and `blueprintInfo=None`. Ordinary grants use personal token IDs and no mass campaign identity. The new panel sends a **list of three-key dictionaries** (`tokenID`, `massTokenID`, `typeID`); trash sends a **list of two-member tuples** `(tokenID, massTokenID)`. Eden rejects forged extra fields, mixed container forms, unsupported mass IDs, duplicates and extra options. Only the optional native boolean `useHomeStation` is accepted. Eden's explicit request bound is **one to 100 distinct tokens**.

Claims re-read the target pilot's account, position and home station inside the transaction. Ordinary delivery uses its current NPC station while docked, or its saved home station when requested, including from space. A fixed-station token overrides that destination. Foreign target pilots reject without changes. Unavailable, foreign, expired or mismatched tokens produce private per-token errors while eligible rewards proceed. At this milestone the native report dictionary contained `charID`, `stationID` (None for mixed/no destinations), `skillpoints=0`, `itemsCreated` and `errors`; fixed SP fulfillment is added below. Each created-item dictionary includes `itemID`, `typeID`, `quantity` and `stationID`; each error is `(tokenID, exceptions.UserError('CustomInfo', values))`. The existing outbound exception constructor carries the information and request type. The inbound codec deliberately does not instantiate exception reductions; tests inspect those outbound constructors inertly, while ordinary reply fields also receive native encode/decode coverage. No codec allowlist was broadened.

Each success creates its own real packaged hangar stack, preserving exact per-token quantities and identity rather than inventing a merged fulfillment quantity. Minerals use pinned inventory category **4**. Ships can pass through existing assembly rules; a delivered type does not bypass its separate support/skill restrictions. Pending queue state changes to claimed with pilot/item/time provenance in the same transaction. Trash is atomic for its entire owned batch. Reversal is an Eden policy for an intact, unassembled redeemed stack belonging to its original recipient in the current station hangar, before any token expiry. It deletes that item and creates a fresh pending token under a reserved provenance reference, while retaining the original claim and reversal time. Foreign, partial, fitted, assembled, remote, nonredeemed and already-reversed items reject. Grant replay after any settlement returns the original identity, preventing reissuance.

World version **55** adds `WorldRedeemToken` with an account foreign key, unique `(AccountId, Reference)` and retained issuance/claim/trash/reversal fields. A real version-54 migration preserves security state and starts with an empty queue. Issuance validates known catalog types/volume and NPC destinations; repeated references must match every grant field. Expiry is authoritative at the exact server FILETIME boundary, and expired rows stay in the audit ledger. Competing requests serialize through SQLite transactions; late token writes roll back item creation/removal and every related token change. All automated validation used isolated temporary worlds, not the installed runtime save.

Successful local operations emit `OnRedeemingQueueUpdated()` after commit and ordered native inventory changes only when the selected recipient can see the destination hangar. Other clients poll their own queue once per second after the first queue fetch, detecting external command grants, claims, trash and expiry without a process-local signal. The production session loop can monitor account state before a pilot exists; the account tick flushes notifications without creating a flight. Snapshot identity comparison suppresses repeated notifications, and another account's changes remain invisible. Leaving a pilot does not stop the account's redemption monitoring.

References: inert inspection of build **3662168** `code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, including `eve/client/script/ui/services/redeemsvc.pyj`, `ui/shared/redeem/redeemItem.pyj`, `redeemItemsContainer.pyj`, and `redeem/client/ui.pyj`, `redeem/data.pyj`. The client consumes per-token errors, report items grouped by station and `OnRedeemingQueueUpdated`, and owns confirmation prompts, local seen-item state and `OnTokensRedeemed`. Consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), `ReadObjectNewobj`, alongside Eden's existing KeyVal and `exceptions.UserError` outbound adapters. No client or gameplay Python was executed. This initial milestone covered physical inventory. Later milestones added fixed SP, currency, and [direct Expert System activation](#direct-expert-system-redemption).

**Automated validation.** Development compilation corrected a list-pattern spelling and two xUnit assertion-style diagnostics before executing their affected tests. The first persistence run passed **8 of 19** cases, with missing mineral fixture/catalog category data and an assumed second station causing the failures; corrected coverage passed **20 cases** in **four seconds**. The first native-service run passed **4 of 5** cases; the remaining assertion tried to feed an outbound exception into the deliberately restricted inbound decoder. The corrected test inspects that existing constructor inertly, and all **five** native-service cases passed in **four seconds**. Expanded persistence/command checks passed **23 of 24** cases in **nine seconds**; the failed assembly assertion used a minimal Ibis fixture without assembly metadata. A focused correction using the existing supported Venture fixture passed all **four catalog variants** in **three seconds**, before adding four reversal-rejection cases. The final required root sequence passed **553 affected tests**, including **34 redemption cases**, in **32 seconds**, with `FullyQualifiedName~Redemption|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~HomeStation|FullyQualifiedName~PilotInventoryTests|FullyQualifiedName~InventoryPersistenceTests|FullyQualifiedName~PilotFleetTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~Eden.Protocol.Tests.Launcher|FullyQualifiedName~MarketTests|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~ShipInventoryRulesTests` and `xUnit.MaxParallelThreads=4`. Tool/solution restores, build with zero warnings/errors, Python catalog (**3**) and formatting-policy (**9**) suites, formatting (**518 files**), diff verification and documentation links/unique anchors passed. The final sequence took **56.86 seconds** overall. Coverage includes the real administrator command invoked twice without listeners, grant/claim races, restart, genuine version-54 migration, exact expiry, native account reads and argument shapes, per-token private errors, real inventory and ship assembly, current/home/fixed destinations, foreign and malformed requests, atomic late-write rollback, intact-stack reversal, unchanged-state rejection and actual timer-driven account notifications before pilot selection. Ignored TRX artifacts retain the failed and corrected runs. No full .NET suite was authorized or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Issue a local grant, inspect the native queue before selection and claim it to an owned pilot. Inspect the home/fixed-station fulfillment report, then reverse or trash an eligible token. Native panel rendering, prompts and drag/menu access remain unverified.

## Persistent unallocated skill points

The bound skill handler's `GetFreeSkillPoints()` no longer returns zero, and `GetSkillQueueAndFreePoints()` returns a coherent native `(queue, freePoints)` snapshot. `FreeSkillPointHandler` owns both reads plus `GetFreeSkillPointsAppliedToQueue()`, `ApplyFreeSkillPointsToQueue()`, `GetFreeSkillPointsAppliedToSkills(skillTypeIDsAndLevels)`, `ApplyFreeSkillPointsToSkills(skillTypeIDsAndLevels)` and `ApplyFreeSkillPoints(skillTypeID, pointsToApply)`. All require selection and use the selected pilot without an editable target. Extra options, invalid numeric/container shapes and excessive/duplicate targets reject before spending. Native selected-level arguments are ordered lists of `(typeID, level)` tuples. Preview replies are integer-keyed dictionaries of points to apply by skill; direct application returns the remaining integer pool, while queue/level application returns Python None.

`FreeSkillPointRules` allocates points in requested order, aggregates repeated levels of a skill, honors injected-skill prerequisites and rank-dependent thresholds, clips direct application at level V, and checks the actual remaining budget. Alpha applications cannot cross the pinned clone-grade skill limits; Omega applications can use level V. The legacy direct method rejects the currently training skill; queue and selected-level application reconcile that skill safely. Repeating an already-fulfilled level target consumes nothing and emits no changes. Preview uses the same calculation with a rolled-back transaction, including any offline completion or elapsed-point checkpoint it needed to inspect; it never commits those completions, history or pool changes.

Training settlement and application now share one persistence transaction. Completed queue levels settle at their original deadlines; the active head's elapsed points are retained before applying paid points. Fulfilled target levels disappear, remaining targets keep their order and active/paused state, and their deadlines rebase from the actual earned/paid totals. Paid changes append the pinned **307** free-points-used skill-history event with the new absolute points. Recalculating a continuing head does not invent another training-start event. Failed history or token writes roll back points, queue, elapsed progress, history and revision together. Competing applications cannot spend the same budget twice. The native queue reply and session's next-completion deadline use the committed result, and existing skill/brain/fitting/navigation notifications reflect changed skills.

Unallocated points count toward Alpha's **5,000,000** passive-training budget, following [CCP's December 2017 clone-state notes](https://www.eveonline.com/news/view/patch-notes-for-december-2017-release). Applying unallocated points can still increase permitted Alpha skills beyond that passive limit; the points move from the pool to trained skills rather than granting passive capacity. A reward that leaves some passive capacity preserves training until that exact boundary, then retains the unfinished target and following levels paused instead of reporting a false level completion. If no capacity remains, the saved targets pause immediately. An unchanged queue save preserves an existing bounded head/future entry. [CCP's unallocated-SP instructions](https://support.eveonline.com/hc/en-us/articles/203699242-Unallocated-Skillpoints) distinguish direct and queue application, and [Alpha clone guidance](https://support.eveonline.com/hc/en-us/articles/213811425-Alpha-Clones-and-Omega-Clone-lapsing-Quick-Facts) restricts allocation to Alpha levels.

World version **56** adds `WorldFreeSkillPoints` with a cascading pilot key, a nonnegative application-controlled balance and persisted revision. A real version-55 migration preserves queues and pending redeem tokens and starts existing pilots at zero. Queue/free-point snapshots capture balance and revision before commit. Selected sessions monitor their own revision once per second. A different session may credit and spend equal amounts between polls; the revision still causes a skill/brain/queue refresh even when the final pool is unchanged. Equal balances do not emit duplicate `OnFreeSkillPointsChanged(newBalance)` events. Own committed operations update their monitor from the captured revision, retaining the before-flight notification queue. Pilot changes reset monitoring; foreign pilot balances are not exposed by these routes.

The existing administrator redeem command now accepts all **59** fixed SP types from build **3662168** `redeem/data.pyj`, with exact amounts stored in named Gameplay rules. Examples: **54652 = 1,000**, **43680 = 250,000**, and **56707 = 1,620,000 SP per token**. Quantity multiplies the fixed reward; these are not diminishing-return market injectors. Successful claims credit the target owned pilot and consume the token in the same transaction, return the total in native `skillpoints`, and create no item. The queue marks these rows `isAutoInject=True`; they need no station and reject fixed-station issuance. Mixed claims in space can credit SP and report ordinary inventory tokens as pending per-token delivery errors. Replay, expiry, privacy and grant-reference guarantees remain intact. Before selection or for another owned recipient, only that recipient's persisted pool/training changes; its next selection reads the saved state. ISK/EverMarks credits and the personal LP-wallet read are implemented below. Subscription rewards, ordinary market injector/extractor activation, mass campaigns, boosters and other special redemption mechanics remain separate work.

References: inert inspection of the pinned archive, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, including `eve/client/script/ui/services/skillsvc.pyj`, `skillQueueSvc.pyj`, `ui/skilltrading/applySkillPointsWindow.pyj`, `eve/common/script/mgt/appLogConst.pyj`, `eve/common/lib/appConst.pyj` and `redeem/data.pyj`. Captured native reward vectors exercise every type through real grant/claim persistence. Consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), `ReadObjectNewobj`, alongside Eden's existing integer maps, tuples, lists and skill models; no serialization/transport change was needed. No game or gameplay Python was executed, and no installed runtime database was modified.

**Automated validation.** The initial backend run passed **6 of 7** cases in **five seconds**; the failed assertion compared record-held array identities rather than allocation contents. Corrected integration passed **44 affected cases** in **11 seconds**. Captured native reward vectors and backend checks then passed **66 cases** in **23 seconds**, including all **59 fixed SP reward types**. The first native-service run passed **5 of 6** cases in **seven seconds**; the remaining fixture inherited a default quantity of ten while asserting one token's reward. Correcting its explicit quantity and adding concurrency, rollback, migration, prerequisite/clipping and training-start coverage passed **18 cases** in **nine seconds**. Review then added persisted-revision coverage for both explicit reads as well as timed polling. The final required root sequence passed **348 affected tests**, including **79 new SP cases**, in **45 seconds**, with `FullyQualifiedName~FreeSkillPoint|FullyQualifiedName~SkillPointReward|FullyQualifiedName~Training|FullyQualifiedName~SkillBook|FullyQualifiedName~CharacterSheet|FullyQualifiedName~CharacterCreation|FullyQualifiedName~CloneGrade|FullyQualifiedName~JumpClone|FullyQualifiedName~HomeStation|FullyQualifiedName~Redemption|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~BlueMarshalTests` and `xUnit.MaxParallelThreads=4`. Tool/solution restores, build with zero warnings/errors, Python catalog (**3**) and formatting-policy (**9**) suites, formatting (**525 files**), diff verification and documentation links/unique anchor passed. The final sequence took **69.64 seconds** overall. Coverage includes durable pool/reward provenance, all native reward amounts, exact passive cap and deadline rebasing with `TestClock`, unchanged previews and rejected requests, clone grades, prerequisites, level-V clipping, simultaneous spending, late history/token failure rollback, real version-55 migration, native replies/events and cross-session credit/spend with identical final balances via all three refresh paths. Ignored TRX artifacts retain failed and corrected results. No full .NET suite was authorized or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Redeem a fixed SP reward and inspect the native free-point total. Apply SP to a skill and a running queue, then reconnect and compare remaining points/deadlines. Inspect the native display when an Alpha queue reaches its passive-training cap; rendering, prompts and perceived timing remain unverified.

### Resident character, clone, and skill services

Character creation and deletion, portraits, biographies, attributes, pilot notes, task
counters, ship cleaning, combat and standing history, home and jump clones, implants,
boosters, and skill-item commands use the resident world. Clone swaps publish the new
capsule and active body with the wallet debit and timer. Checkpoints release the old active
body's unique slot before projecting the new one. Augmentation and skill-point transactions
retain the existing training, expiry, ownership, and eligibility rules.

Gameplay references are [jump clones](https://wiki.eveuniversity.org/Jump_clones),
[implants](https://wiki.eveuniversity.org/Implant),
[medical boosters](https://wiki.eveuniversity.org/Medical_boosters), and
[skill trading](https://wiki.eveuniversity.org/Skill_Injector).
The local EveJS 261108.1 comparison used `jumpCloneRuntime.js`,
`homeStationSelfDestructRuntime.js`, `implantsAndBoosters.js`, and `skillTradingRuntime.js`
(SHA-256 prefixes `9A1082E0C456182F`, `1A94A56B76261E83`, `68F27EA25720DBAC`, and
`2DAB41076B2C11C8`).

**Automated validation.** The focused character, clone, augmentation, task, and skill
run passed 656 tests in 3 minutes 36 seconds. One migration fixture still expected
schema version 64 after upgrade and passed after updating its assertion to the current
version. The pinned Python portrait test was skipped. The resident clone test recorded
no world SQL across repeated swaps and verified the active body and fees after checkpoint.
Solution build, both Python policy suites, and formatting verification passed.

**Live acceptance.** Not performed. Agent client testing is disabled.

**Optional maintainer checks.** None.

### Skill-point queue call latency, November 13, 2026

Server logs showed `GetFreeSkillPointsAppliedToQueue` holding a world owner for 1,031.52 ms and
`ApplyFreeSkillPointsToQueue` holding it for 1,673.38 ms. Session ticks reported waits of up to 1,291.45 ms
on the transaction participants. Both calls opened an unclassified SQLite transaction, which projected dirty state
and acquired every tracked system. The apply notifications could also project the just-written state through follow-up reads.

Live preview now evaluates elapsed training in a private resident action and discards it. Apply commits the balance,
skill rows, queue deadlines, history and training-start task progress together in a resident action scoped to the pilot.
The confirmation and subsequent session updates read the committed resident skill, bonus and module-condition rows.
Checkpoints persist those changes. File-backed worlds still execute the same rules inside a SQLite transaction.

The pinned build 3662168 route audit and existing service tests supply the wire contract. The
[EVE University training guide](https://wiki.eveuniversity.org/Skill_training#Training_skills) describes the native
queue allocation flow. The local evejs reference also exposes both queue calls in `skillMgrService.js`
(SHA-256 `64D7E60FC25C835CBB87C535BC10758AFADE4D17B23CE163BB8DED3C37451B5F`).

**Automated validation.** The warmed bound-call fixture checks the preview allocation, confirmation reply, notifications,
remaining balance, exact next deadline and history after checkpoint and reopen. Both calls assert zero SQLite commands
and connections, with zero fitting calculations for preview and at most two for confirmation. Persistence cases cover
discarded preview changes, rejected requests and concurrent spending in both resident and file-backed worlds.
All 26 free-point cases passed in 69 seconds, and 233 immediate dependency cases passed in 93 seconds.
The warmed fixture recorded 5 ms for preview and 130 ms for confirmation, including reply and notification encoding.
It measured the checkpoint separately at 236 ms. The installed workload was not replayed.

**Live acceptance.** Not performed. Agent client testing is disabled.

**Optional maintainer checks.** On the reported workload, preview and apply points to an active queue while monitoring
world-owner and session-tick latency.

The [November 13 follow-up replay](performance.md#skill-point-and-market-call-latency-november-13-2026) covers queue
saves and fitted weapon notifications on a copied world.

<a id="persistent-learning-implants"></a>

## Persistent implants

The [combat booster and implant modifier milestone](#combat-boosters-and-implant-modifiers) extends the original learning
implant implementation below to the published physical-slot catalog.

Inert inspection of build **3662168** `skillsvc.pyj`, `godma.pyj`, `menuSvcExtras/invItemFunctions.pyj`, `menucheckers/itemCheckers.pyj`, `charsheet/implantsBoostersPanel.pyj` and `entries/implant.pyj` establishes the native path. Plug In calls `godma.GetDogmaLM().InjectImplant(itemID)`; Unplug calls `DestroyImplant(itemID)` after the client's destructive-action confirmation. Both operations are owned by `dogmaIM`. Bound `@skills.GetImplants()` returns an item-ID dictionary whose values expose `itemID` and `typeID`. `OnServerImplantsChanged` accepts no arguments; it forces `GetCharacterAttributes(True)`, which in turn refreshes both implant and booster caches, then scatters local implant/queue events. Eden sends that notification together with effective character-attribute changes and rebased queue timestamps.

The pinned catalog has **25 published Cyber Learning types** in group **745**, covering slots **1–5** and bonuses **+1 through +5**. Nine additional group members are unpublished and remain rejected. The installation adapter requires the pure learning effects **302/304/306/308/310**, mapped by pinned effect modifier records to charisma/memory/intelligence/willpower/perception bonus attributes **175/177/176/179/178**. Implantness **331** determines the slot. Catalog-driven validation admits published hardwirings and implant sets in slots **1–10** when their operations, selectors and targets are implemented. Slots **1–5** may also give a character-attribute bonus. Profiles with effects aimed at unavailable character attributes, such as industry and reprocessing attributes, or at boosters in group **303** fail before consuming the item. An already-installed implant still contributes its implemented fitting effects. Gameplay rules enforce slot/attribute pairing, one occupant per slot, and effective skill requirements. Native character attributes and initial pilot dogma include active-body learning bonuses, and remaps retain the base 99-point allocation. Ship-domain required-skill modifiers target fitted location items, and character-domain group modifiers target active implants. Changes to the active body's implants invalidate cached fitting values. [CCP's implant description](https://support.eveonline.com/hc/en-us/articles/211314069-Implants) and the [EVE University implant guide](https://wiki.eveuniversity.org/Implants) describe slots, hardwirings, sets and destruction on unplugging. The ESI [Dogma reference](https://docs.esi.evetech.net/docs/dogma.html) documents catalog modifier structure.

Installation consumes one owned implant from the current ship's ordinary cargo, including in space, or the current docked NPC-station hangar. Foreign, remote, inaccessible, singleton, missing, unpublished and unsupported items fail without changing inventory, skills, queues or clone state. A one-unit stack retains its identity as the installed implant; splitting a larger stack allocates a new identity. Installed IDs participate in the inventory/ship allocator's retained high-water mark, including after unplugging. Changes to fitting implants refresh the session's ship and module attributes even while the skill queue is idle. Skill eligibility uses catalog requirements and the account's effective Alpha caps. Previously installed Omega implants keep their bonuses after lapse, matching [CCP's Alpha/Omega implant rules](https://support.eveonline.com/hc/en-us/articles/213811425-Alpha-Clones-and-Omega-Clone-lapsing-Quick-Facts).

World version **58** adds `WorldPilotImplant`, keyed by item identity with a required cascading physical-body foreign key and a unique body/slot index, plus per-pilot `WorldImplantState` revisions. Version-57 migration starts empty and preserves existing assets; no implants or skills are granted. First installation materializes the current physical body. Jumping stores the outgoing body's implants and activates only the incoming body's bonuses; `jumpCloneSvc.GetCloneState` now includes real stored-body `jumpCloneID`/`typeID` rows. Destroying a stored body deletes its implants, and docked home-clone destruction deletes only the retired active body's implants. Ordinary ship changes and hull loss retain the pilot's physical body. Hostile capsule combat remains unavailable. [CCP's jump-clone documentation](https://support.eveonline.com/hc/en-us/articles/203217202-Jump-Clones) confirms body retention and destruction of implants with a deleted body.

Each install, unplug or clone-body switch first settles offline completions and materializes elapsed training from the saved old timestamps, then changes the body/implants and replans remaining levels at the new rate in the same SQLite transaction. Paused queues stay paused, existing sub-SP truncation is retained, and continuing the same target does not fabricate cancellation/start history. Failed persistence rolls back the whole operation. Native cache refreshes and one-second selected-session polling observe persisted revisions, including an install and unplug between polls whose final implants and attributes match the old snapshot.

Reference: installed `code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Consulted [Carbon Blue Marshal.cpp at fcbf0c2](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), including `ReadObjectNewobj`; the existing native KeyVal/rowset adapters suffice, with no codec or transport change. Client code objects were inspected inertly and never executed.

**Automated validation.** Focused filter: `FullyQualifiedName~Implant|FullyQualifiedName~Training|FullyQualifiedName~FreeSkillPoint|FullyQualifiedName~SkillPointReward|FullyQualifiedName~PilotSkillBook|FullyQualifiedName~CharacterSheet|FullyQualifiedName~JumpClone|FullyQualifiedName~HomeStation|FullyQualifiedName~InventoryPersistence|FullyQualifiedName~PilotInventoryTests|FullyQualifiedName~PilotFleetTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~CloneGradeTests`: **257 passed**, including **46 new implant cases**, approximately **57 seconds** runner duration. Tool restore, solution restore, solution build (zero warnings/errors), both Python policy suites (3 catalog and 9 formatting tests), formatting verification (537 files, 140-character line limit), documentation anchor checks and `git diff --check` passed; combined check execution was approximately 75 seconds. Coverage includes every published profile, inventory and ownership rejection with unchanged state, Alpha/Omega eligibility and lapse, active/paused/offline training, remap separation, native replies/notifications, forced reads and cross-session net-zero changes, concurrency, forced persistence rollback, clone swaps and destructive retirement, version-57 migration, retained item identities and restart persistence. Development runs exposed incorrect rounding/empty-dictionary test expectations and an early save of an unlocated outgoing clone; these were corrected, and the subsequent 82-case focused run passed. No full .NET suite was run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Plug in a learning implant and inspect its character-sheet entry and queue timing; jump between an implanted and empty body and inspect the stored list; unplug and reconnect to confirm the destroyed implant stays absent. Native rendering, input and gameplay feel remain unverified.

## Persistent cerebral accelerators

The [combat booster and implant modifier milestone](#combat-boosters-and-implant-modifiers) extends the original
pure-learning booster implementation below to combat and mixed profiles.

Build **3662168** inert inspection of `menuSvcExtras/invItemFunctions.pyj` confirms Consume calls `godma.GetDogmaLM().UseBooster(itemID, locationID)`. Bound `@skills.GetBoosters()` returns a dictionary; `godma.GetAttribute` takes its values and assigns `typeID = boosterTypeID`. Native callers consume `boosterTypeID`, `boosterSlot` and `expiryTime`; Eden also exposes stable `boosterID`/`itemID`. `OnServerBoostersChanged` accepts no arguments, forces character-attribute/implant/booster cache renewal, clears the skill-accelerator cache and scatters local booster and queue updates. Reads reject extra arguments/keywords and remain selected-pilot scoped.

The pinned group **303** contains **186 published pure learning profiles**, all with uniform bonuses to the five character attributes and only effects **302/304/306/308/310**. Another **164** pure learning profiles are unpublished and remain rejected. Published profiles have **183 timed durations**, including **39** with an additional age limit, plus **three age-only starter accelerators**. **143** require Science **3402** I; **43** have no skill prerequisite. The implementation loads the actual profile instead of selecting by its name or substituting one generic accelerator. Combat, side-effect and mixed-effect profiles fail before item consumption.

Catalog attributes are booster duration **330** in milliseconds, booster slot **1087**, maximum character age **1647** in hours and last injection date **2422**. `dogma/attributes/datetime.pyj` and `gametime/__init__.pyj` establish the last-injection representation as floating days since the Unix epoch, converted to Blue FILETIME and rounded to whole seconds. That deadline limits consumption; it does not shorten an already consumed timed effect. Age limits cap the effect at the character's birth time plus maximum age. Biology **3405**, pinned effect **2866**, adds **20%** duration per effective level using `durationBonus` **66**. The captured expiry is unchanged by later training or account-grade changes; age-only effects receive no age extension. Effective Alpha skill caps apply to eligibility and Biology. The pure-learning catalog path has no additional blanket account-grade gate; this is an implementation inference from the pinned prerequisites and native menu and remains live-unverified.

Consumption validates saved ownership, expected source location, a positive ordinary stack, current cargo or docked station hangar reachability, prerequisites, calendar/age deadlines and the active booster slot. It consumes one item, retaining a one-unit stack's identity or allocating a new identity when splitting. Different slots can coexist and add their attribute bonuses. A slot becomes reusable at its exact expiry. Native character attributes, neural-remap notifications and pilot dogma include base attributes, active-body implants and active accelerator bonuses while base remap points remain unchanged. [CCP's cerebral-accelerator documentation](https://support.eveonline.com/hc/en-us/articles/203217232-Cerebral-Accelerators) confirms timed learning bonuses, injection expiry and persistence through death and clone jumps. All supported profiles explicitly have nondestructible **1890** and follows-jump-clones **1916** set, so saved boosters belong to the character and survive both jump-clone and docked home-clone transfers.

Training uses a typed schedule of future attribute-rate changes, following the pinned `characterskills/skill_training.pyj` calculator's expiry-splitting behavior. Each affected queued level saves its progress periods, including fractional points at expiry boundaries, and computes its completion across every future expiration. Partial SP reads use the period active at that time. Offline completion, pause/resume, remapping, implant changes and free-point application therefore neither interpolate one average rate across a boosted level nor credit the boost after expiry. A single transaction timestamp drives consumption, checkpointing and replanning. Expiry itself does not invent cancellation/start skill history. [CCP's training formula](https://support.eveonline.com/hc/en-us/articles/203217062-Skill-Training) supplies the attribute/Alpha rate relationship.

World version **59** adds `WorldBooster`, a required pilot foreign key and unique pilot/slot index, `WorldBoosterState` revisions, and typed JSON progress periods in `WorldSkillQueue.PeriodsJson`. Version-58 migration preserves existing items and queued timestamps and supplies empty periods for old linear schedules. Expired booster rows are excluded from active reads and retired when their slot is reused. Booster IDs join the shared allocator's retained high-water sequences, including after expired-row deletion. SQLite transactions cover consumption, elapsed SP, period replacement and revision together. A persisted revision also lets other connected sessions detect a consume-and-expire cycle between polls even when the final active list is empty. Selected-session polling emits native attribute/cache/queue refreshes at observed expiry; no connected client is needed for offline training calculations.

Reference: installed `code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Consulted [Carbon Blue Marshal.cpp at fcbf0c2](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), including `ReadObjectNewobj`; existing KeyVal/primitive adapters suffice and no codec or transport changes are required. Client code objects were inspected inertly and never executed.

**Automated validation.** Expanded filter `FullyQualifiedName~Booster|FullyQualifiedName~Training|FullyQualifiedName~FreeSkillPoint|FullyQualifiedName~SkillPointReward|FullyQualifiedName~Implant|FullyQualifiedName~PilotSkillBook|FullyQualifiedName~CharacterSheet|FullyQualifiedName~JumpClone|FullyQualifiedName~HomeStation|FullyQualifiedName~InventoryPersistence|FullyQualifiedName~PilotInventoryTests|FullyQualifiedName~PilotFleetTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~CloneGradeTests` passed **516 cases** in approximately **58 seconds**. After adding a transaction around composite attribute reads and the mid-training clone-switch regression, final filter `FullyQualifiedName~CloneSwitchDuringBoostedTraining|FullyQualifiedName~CharacterSheet|FullyQualifiedName~ImplantServiceTests|FullyQualifiedName~BoosterServiceTests|FullyQualifiedName~BoosterMutationTests` passed **33 cases** in approximately **5 seconds** on the final executable code. There are **214 new booster cases** across the two runs. Tool restore, solution restore, isolated solution build (zero warnings/errors), both Python policy suites (3 catalog and 9 formatting tests), formatting verification (546 files, 140-character maximum), documentation checks and `git diff --check` passed. Coverage includes every published profile, timed/age/calendar boundaries, Biology and effective Alpha levels, slot stacking/reuse, active/paused/offline training across multiple expiries, persisted fractional periods, free-point integration, combined implant attributes, native requests/cache updates, another connected session, concurrency, failed-write rollback, inaccessible/foreign item rejection, identity retention, clone/home-body transfers and version-58 migration. Development checks corrected training-record equality after deserializing period arrays and test expectations for active-skill free-point application and ship versus character attribute notifications. The conventional development build failed because a running maintainer-owned Eden server locked its output; validation used `-p:OutputPath='F:/Git Repos/Eden/artifacts/booster-validation/'` for build and test without stopping or restarting that server. No full .NET suite was run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Consume an eligible accelerator and inspect its slot/countdown and queue timing; verify expiry refreshes the native attributes; reconnect or change clone bodies and inspect retained lifetime. Native rendering, input and gameplay feel remain unverified.

## Auroral capsule and clone implant

The standard capsule (**670**) is the default hull when a pilot leaves or loses a ship. Plugging a Genolution
‘Auroral’ AU-79 (**33329**) into its dedicated slot **79** selects the golden capsule (**33328**) for those transitions
and for home-station and jump-clone arrivals. Plugging or unplugging the implant while in a capsule refreshes the active
hull's inventory type and flight presentation under the same item ID. Both capsule profiles use their own catalog stats,
have zero fitting slots and cargo, and enter through these transitions. Manual unplugging consumes the installed implant.

The saved implant follows the pilot to the incoming jump clone or replacement body. A destroyed capsule's combat report
includes the ordinary implants lost with the previous body. AU-79 remains installed and generates the replacement golden
capsule. The implant and capsule changes commit with the underlying ship and clone operations without a schema change.

Build **3662168** `inventorycommon.const` publishes the two capsule type IDs and the AU-79 identity. `idCheckers.IsGoldenCapsule`
and `shipTreeContainer` recognize the variant and its implant. `homestation.client.augmentation` reads attribute **1890**
for loss presentation. The pinned implant also declares **1916** (`followsJumpClones`) and has no fitted Dogma program.
EVE.js 261108.1 resolves the capsule type from the implant in `itemStore.js` (SHA-256 prefix `87D5030DCE9C`) and sends the
inventory type update and implant cache notification from `implantsAndBoosters.js` (`68F27EA25720`).
[CCP patch notes](https://www.eveonline.com/news/view/patch-notes-version-23-02)

The exact native implant and clone-swap case passed. The affected capsule combat, capsule hull, jump-clone, home-station,
and published physical-slot implant selection passed **59 of 59** in **33.72 seconds**, with zero skips and a
**20.20-second** build. The cases cover the inventory change, ballpark and observer type, shield and slot values, ordinary
implant loss, and retained AU-79 identity after checkpoint reopen. No live client testing was performed.
[Capsule hull tests](../../tests/Eden.Protocol.Tests/Persistence/CapsuleHullTests.cs) ·
[Capsule combat tests](../../tests/Eden.Protocol.Tests/Combat/CapsuleCombatTests.cs)

## Combat boosters and implant modifiers

Build **3662168** publishes **837** non-booster implants in physical slots **1–10**. This includes the 25 ordinary Cyber
Learning profiles and the two special-edition learning implants **33807** and **33808**. The remaining published category-20
non-booster entry is the **Genolution ‘Auroral’ AU-79** (**33329**), a Golden Pod cosmetic in slot **79** without Dogma
modifiers. Nine unpublished Cyber Learning controls remain in the fixture. [CCP implant behavior](https://support.eveonline.com/hc/en-us/articles/211314069-Implants) ·
[Pinned implant exporter](../../tools/Export-ImplantCatalog.py)

Implant-set group and skill selectors resolve source values on the implants installed in the active body. Ship, fitted item,
owner-required-skill and pilot modifiers then use those values. Source attributes absent on a particular set member supply no
modifier. The old Snake smuggling attribute **445** has no consumer in the pinned client and carries no gameplay effect.
[CCP Crucible patch notes](https://www.eveonline.com/news/view/patch-notes-for-crucible-1)

Beancounter effects change manufacturing time (**219**), time-efficiency research (**385**), copy time (**387**),
material-efficiency research (**398**) and specialized ore and ice yield (**378**). Industry multiplies active implant and
booster bonuses into the saved job at installation. Refining uses the current bonus for both quotes and committed yields and
continues to use the normal Scrapmetal Processing path for equipment. An active **Basic Glamourex** (**64724**) multiplies
positive mission standing gains by **1.15** for the pilot who receives each gain. Native previews and settlement both use
the deadline at the time of the operation. Storyline derivatives retain the existing faction ratios and caps.
[CCP Glamourex item description](https://store.eveonline.com/product/enforcer-career-pack-2024/verm-7282)

The pinned `industryCommon.GetJobModifiers` reads character attributes through `clientDogmaIM.GetDogmaLocation()`.
`godma.GetItem(charID).implants` supplies the separate augmentation list. Eden sends implant and active booster modifiers
through the native Dogma Brain for the current character and ship. Install, unplug, consumption, expiry and body changes
refresh that Brain. Brain versions increase even when several calls share a clock tick because the pinned client discards an
equal or earlier version. A freshly opened Industry preview reads the updated graph. Build 3662168's open Industry window
listens for skill changes when refreshing an existing preview.

The group **303** inventory contains **500** published records. The pinned profiles include **186** pure learning records,
one undiminished-injection allowance and **307** further effect-bearing records. The remainder are five Serenity-specific
records without Dogma effects and one Tactical Capsuleer Recloner enabler. Of the 307 effect-bearing records, **72** are
Serenity-specific and **235** are Tranquility records. The model retains native activation and historical calendar limits.
The catalog includes definitions for historical events and retail deployments. [Strong Veilguard and cloak stabilization](navigation.md#mobile-observatory-and-cloak-stabilization)

Combat-booster consumption uses a single owned item in its reachable inventory and reserves its catalog booster slot at
one authoritative timestamp. Biology **3405** extends the duration, Neurotoxin Recovery **25530** reduces each independent
side-effect chance, and Neurotoxin Control **25538** reduces the potency of a rolled effect. Relevant implant group modifiers
adjust the source attributes before use. `@skills.GetBoosters` returns the stable booster identity, catalog type, slot,
deadline and native `sideEffectIDs` list. World version **258** retains the chosen modifiers and rolled effect IDs with the
saved booster. A checkpoint or reconnect keeps the same effects and deadline. Clone transfer and capsule loss respect the
catalog's **1916** and **1890** flags. [EVE University medical booster reference](https://wiki.eveuniversity.org/Medical_boosters)

Evidence comes from the pinned `client/types` (`16d778cbd9ab`), `client/typedogma` (`39d13bb393a7`), `client/dogmaeffects`
(`096a99711df7`) and `client/dogmaattributes` (`41fc720b932e`) datasets. Original `code.ccp` SHA-256
**37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**. EVE.js **261108.1** supplied comparison for
`activeImplantModifiers.js` (`1409914be51f`), `implantBrainProvider.js` (`76f122c4b600`), `boosterRuntime.js`
(`cc232b05e67c`) and `reprocessingRuntime.js` (`5dc0522d36b9`). [EVE.js reference](https://github.com/evejs-emu/evejs)

The reproducible fixture exporter reads the pinned catalog. The implant fixture SHA-256 begins `a65956132484` and the
combat booster fixture begins `1501ad1b43ed`. Pass `--boosters` to export group 303.
[Catalog exporter](../../tools/Export-ImplantCatalog.py)

**Automated validation.** The final focused run passed **758 tests in 332.89 seconds**. It included all physical-slot
implant and effect-bearing booster profiles, rolled penalties, warm fitting and native cache expiry, native Brain payloads,
clone transfer and capsule loss, industry and refinery calculations, Glamourex and Veilguard, saved-world migration, and
progression dependencies. [Filter and validation record](../feature-audit-3662168.md#skills-and-clones-update-december-1-2026)

**Live acceptance.** Not performed; agent client testing is disabled.

## Persistent skill extraction

Implemented bound `@skills.ExtractSkills(skills, itemID, token)`. Inert inspection of build **3662168** `skillsvc.pyj` and `skilltrading/skillExtractorController.pyj` establishes that `skills` is an integer-keyed dictionary of **points to remove**, not final points or target levels. The adapter accepts positive integer amounts and finite integral floats, rejects fractional/nonfinite/overflowing values, unexpected keywords and malformed tokens, and returns Python None after success. The stock client's opaque token is accepted as text/bytes but never executed, persisted or forwarded. Eden authorizes the operation through its authenticated selected-pilot session. The existing login reply's empty access-token string is preserved: pinned `ActivateSkillExtractor` rejects **None**, and `connectionService.GetAccessToken` returns the saved token directly. There is no caller-supplied pilot, output type, balance or skill snapshot.

One published **Skill Extractor 40519** removes exactly **500,000 allocated SP** and creates one **Large Skill Injector 40520** in the current station hangar, merging into an eligible owned stack. The pilot must be docked in a capsule and own a nonsingleton extractor in that station hangar. At least **5,500,000 allocated SP** is required before removal, leaving at least **5,000,000**. Current elapsed training and completed offline levels count; unallocated points do not count and remain unchanged. [CCP's extraction documentation](https://support.eveonline.com/hc/en-us/articles/207605005-Skill-Extractors-and-Skill-Injectors) confirms the minimum, bucket, capsule requirement and queue/prerequisite/Alpha restrictions. Native `SkillExtractionNotEnoughSP` includes `limit` and `extractor`; `SkillExtractorNotDockedInStation` includes `extractor`. Other rejections use explicit information errors.

Typed gameplay rules validate the **final** points snapshot independently of dictionary order. A prerequisite can drop below its required level only when every dependent trained skill is fully extracted in that same operation. Any queued skill, including paused or future entries, is locked; untrained queued dependents still protect prerequisites. Alpha characters retain each skill's pinned race-specific Alpha floor and may remove progress above that floor or points in Omega-only skills. Overtrained skills are locked, matching the controller. Fully extracted skills remain injected at zero SP; pinned `GetInjectedSkills` distinguishes zero from uninjected None.

Pinned controller restrictions also protect Infomorph Psychology, Advanced Infomorph Psychology and Elite Infomorph Psychology according to installed inactive clone counts across the **5 / 10 / 15** capacity tiers. Implant skill requirements are collected recursively from **every owned clone body**, including stored bodies, taking the highest requirement. These restrictions are checked authoritatively even if a request bypasses the UI. Unrelated pre-existing missing requirements do not globally block extraction. The controller also has planetary-colony restrictions; Eden has no persisted planetary colonies yet, so there is no colony state to protect in this milestone. Planetary gameplay remains separate pending work.

World version **61** adds indexed `WorldSkillExtraction` receipts with consumed item identity, pilot, timestamp and named before/after allocations. Existing version-60 worlds retain skills, queues, boosters, allowances and pools. Offline completion, current progress checkpointing, rule checks, point changes, native history event **431**, item consumption, output merge and receipt insert run in one SQLite transaction. Any rejection, overflow or persistence failure rolls back every part. Concurrent requests serialize and cannot reuse the same consumed extractor. Queued skills and their prerequisites cannot be extracted, and the remaining minimum already equals Alpha's passive-SP cap, so extraction preserves the saved queue schedule rather than rebuilding it. Fractional progress, paused state and future cerebral-accelerator expiry periods remain intact across repeated operations.

After commit, named `OnItemChange`, `OnServerSkillsRemoved(skillInfos, timeStamp)`, `OnServerBrainUpdated` and `OnNewSkillQueueSaved` notifications refresh inventory, skills, history, derived effects and the queue. The removal event avoids presenting a decrease as training completion. Changed Infomorph skills use the existing clone-capacity/cooldown dogma updates. A scoped receipt-revision monitor refreshes another connected session once per observed change without changing the unallocated pool or replaying the writer's update. Revision and snapshot reads preserve transactions and selection gating; no codec allowlist was broadened.

Reference: installed `code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Consulted [Carbon Blue Marshal.cpp at fcbf0c2](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), including object construction. Existing inert dictionary/scalar/None and notification adapters suffice; no transport or codec change. Extracted client code objects were inspected, never executed.

**Automated validation.** Expanded filter `FullyQualifiedName~SkillExtraction|FullyQualifiedName~SkillInjector|FullyQualifiedName~Booster|FullyQualifiedName~Training|FullyQualifiedName~FreeSkillPoint|FullyQualifiedName~SkillPointReward|FullyQualifiedName~Implant|FullyQualifiedName~PilotSkillBook|FullyQualifiedName~CharacterSheet|FullyQualifiedName~JumpClone|FullyQualifiedName~HomeStation|FullyQualifiedName~InventoryPersistence|FullyQualifiedName~PilotInventoryTests|FullyQualifiedName~PilotFleetTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~CloneGradeTests|FullyQualifiedName~StationUndockTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~ContractSearchSessionTests` passed **732 cases**, including **72 new extraction cases**, in approximately **83 seconds** on parent `c2c1eca`. After integrating the subsequent contract endpoint/structure-service correction, final filter `FullyQualifiedName~SkillExtraction|FullyQualifiedName~ContractServiceTests|FullyQualifiedName~ContractSearchSessionTests|FullyQualifiedName~StructureServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **105 cases** in approximately **20 seconds** on parent `1e1d7c6`. Both runs used `xUnit.MaxParallelThreads=4`; TRX files remain under ignored development artifacts. Tool restore, solution restore, solution build (zero warnings/errors), both Python policy suites (3 catalog and 9 formatting tests), formatting verification (567 files, 140-character maximum), documentation checks and `git diff --check` passed. Coverage includes exact minimum and unallocated exclusion, integer/float request boundaries, stock/location/boarding rejection, Alpha floors, dependency chains and order, paused/current/future queues, every learning-implant profile in stored bodies, recursive implant requirements, all clone-capacity tiers, native clone-capacity/cooldown changes, receipt/output rollback, concurrent reuse, history/reopen/migration, first-call and cross-session notifications, offline completions and repeated extraction across booster expiry without schedule drift. Initial development failures corrected fixture tracking/location/quantity constraints, an outbound-only constructor decoding assertion and expected elapsed-progress values. The first expanded run passed 728 cases and failed four new cooldown assertions; those expectations incorrectly assumed two hours per Synchronizing level and were corrected to the existing one-hour rule before the successful run. Concurrent README additions were preserved during both isolated-worktree integrations. No game was launched, no runtime world was modified and no full .NET suite was run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open the native extractor window in a docked capsule and inspect locked skills; complete an extraction on a disposable test pilot and inspect injector delivery/history; reconnect and inspect skill and queue presentation. Native rendering, input and gameplay feel remain unverified.

## Persistent skill injectors

Inert inspection of build **3662168** `skillsvc.pyj`, `skilltrading/skillInjectorWindow.pyj`, `menucheckers/itemCheckers.pyj`, `nonDiminishingInjectionService.pyj`, `inventorycommon/const.pyj` and `eve/common/lib/appConst.pyj` establishes the native requests. Bound `@skills.CheckInjectionConstraints(itemID, quantity)` validates without consuming; `InjectSkillpoints(itemID, quantity)` consumes and returns None. `GetDiminishedSpFromInjectors(typeID, quantity, cachedUses)` returns a scalar preview. The supplied cached allowance count never authorizes a reward: Eden reads saved unexpired allowances. `GetSkillPoints()` returns allocated points including current elapsed training, excluding the unallocated pool. `SplitSkillInjector` and `CombineSkillInjector` return None and emit inventory changes. Requests and notifications retain selected-pilot ownership and binding rules.

The pinned catalog has five published group **1739** profiles: Large **40520**, Small **45635**, Mini **43630**, Daily Alpha **46375** and fixed **OSI 2018.11 49704**. Large awards are **500,000 / 400,000 / 300,000 / 150,000 SP**, and Small awards are one fifth of those values. Tiers begin at total SP **5,000,000**, **50,000,000** and **80,000,000**. Total includes allocated, currently earned and unallocated points, and every unit of a batch uses the total after the previous unit. Thus 4,501,000 total SP plus two Large injectors awards 900,000 SP. [CCP's injector documentation](https://support.eveonline.com/hc/en-us/articles/207605005-Skill-Extractors-and-Skill-Injectors) confirms total-SP accounting, sequential batch behavior and the Alpha reward. QA, AIR and ASI profiles remain rejected while unpublished; similarly named rewards outside the injector group are separate activation work.

Fixed awards and limits come from contained skill points **2461** and maximum character skill point limit **2459**. Mini supplies up to **25,000 SP** with a **1,500,000 total-SP** ceiling; OSI supplies **256,000 SP**. Eden caps a final Mini award at the remaining room, and rejects an entire batch if a later selected unit would have no room. This final-partial-unit behavior is inferred from the catalog ceiling and remains live-unverified. A Daily Alpha supplies **50,000 SP**, requires Alpha grade and quantity one, and persists a per-pilot **24-hour** deadline. The exact deadline is allowed. The 24-hour behavior follows the later [19.05 patch note](https://www.eveonline.com/news/view/patch-notes-version-19-05), rather than the original launch announcement's downtime reset. Connected Alpha sessions receive `OnAlphaInjectionAvailable` once when an observed deadline expires.

Pinned English descriptions and `UI/SkillTrading/ErrorMessages` require an owned item in the current station hangar, including for the prototype conversion operations. Cargo, space, remote, foreign, singleton and missing stacks fail without changes. Injection batches are limited to **10,000** by pinned `SKILL_TRADING_MAXIMUM_INJECT_STACK_SIZE`. Native errors use `CharacterServiceItemNotInStation`, `YouDoNotOwnCharacterServiceItem`, `InconsistentInjectorQuantity`, `TooManyInjectorsInjected`, `IncorrectServiceItemType`, `RestrictedToAlphaClones`, `AlreadyInjectedToday` and `InjectorSkillPointLimitReached`; the last carries exact `typeID`/`limit` fields. There is no caller-supplied recipient or pool balance.

One Large splits into **five Small** injectors, and each complete group of five Small combines into one Large, matching [CCP's conversion description](https://www.eveonline.com/news/view/increased-skill-injector-flexibility-coming-on-may-23rd). Eden combines whole groups and leaves any remainder in the source stack. Outputs merge only with eligible owned stacks in that station hangar. Input removal, output merge and checked quantities commit together; conversion never credits SP. Stock, provenance and points remain unchanged after ownership/type/quantity rejection, overflow or failed persistence.

Replaced the permanent dictionary-valued `nonDiminishingInjectionMgr.GetAvailableNonDiminishingInjections()` with the native **integer** allowance count. The service caches that scalar and applies `OnNonDiminishingInjectionsAdded(amount)`, `Used(amount)` and `Removed()`; Eden emits those named events and resets stale caches after a grant/spend cycle between polls. The only pinned allowance booster is **49979**, the historical Absolute Injection Augmentor: attribute **2806** grants three uses, slot **14**, base duration **16 hours**, extended by effective Biology up to **32 hours**, with nondestructible/follows-jump-clones flags. Its no-effect, zero-attribute-bonus profile is explicitly distinct from pure learning and combat boosters. [CCP's event announcement](https://www.eveonline.com/news/view/13-days-of-eve-is-now-live) describes the three undiminished injections; the pinned localized description explicitly covers injectors of any size. Large and Small activations each spend one use and receive their full award; fixed-value profiles do not spend an unnecessary allowance. Exhausting uses leaves the booster occupying its slot until hangover expiry. Its catalog last-consumption date is **2019-01-07 11:00 UTC**, so consuming it in the current world correctly fails. Historical automated clocks exercise its usable period; no current allowances or items are fabricated.

World version **60** adds `WorldSkillInjectorState` for the daily deadline and allowance revision, `WorldSkillInjection` audit receipts, and remaining uses on `WorldBooster`. Version-59 migration preserves queues, existing booster deadlines, items and pool balances, with no allowance grant. Previews/preflight settle completed and current training for calculation inside a rolled-back transaction. Actual activation settles offline completions, calculates the complete award, consumes stock and allowances, writes a receipt, credits the pool and rebases remaining training in one SQLite transaction. Rebased schedules preserve cerebral-accelerator expirations. Crossing Alpha's passive-SP ceiling pauses remaining passive training while keeping earned progress. Offline-completion skill changes are retained in native notifications. Private pool/counter updates reach another connected session without trusting its cached state. Receipts retain consumed stack identity, type, quantity, award, totals and time; they do not create a fabricated client history endpoint.

Reference: installed `code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Consulted [Carbon Blue Marshal.cpp at fcbf0c2](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), including native object construction; the existing scalar, dictionary, None and notification adapters suffice, with no codec or transport change. Client code objects were inspected inertly and never executed.

**Automated validation.** Expanded filter `FullyQualifiedName~SkillInjector|FullyQualifiedName~Booster|FullyQualifiedName~Training|FullyQualifiedName~FreeSkillPoint|FullyQualifiedName~SkillPointReward|FullyQualifiedName~Implant|FullyQualifiedName~PilotSkillBook|FullyQualifiedName~CharacterSheet|FullyQualifiedName~JumpClone|FullyQualifiedName~HomeStation|FullyQualifiedName~InventoryPersistence|FullyQualifiedName~PilotInventoryTests|FullyQualifiedName~PilotFleetTests|FullyQualifiedName~ShipStorageTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~CloneGradeTests` passed **567 cases**, including **50 new injector cases**, in approximately **77 seconds**. Concurrent contract/bookmark commits then landed on main and a stash restore briefly conflicted in README; both status sections were retained. The first format check raced a changing bookmark test; its committed version passed the targeted formatter check. After the main merge, final filter `FullyQualifiedName~SkillInjector|FullyQualifiedName~BookmarkServiceTests|FullyQualifiedName~ContractServiceTests|FullyQualifiedName~ContractAssetServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **102 cases** in approximately **18 seconds** on parent revision `faf7b28`. Tool restore, solution restore, isolated solution build (zero warnings/errors), both Python policy suites (3 catalog and 9 formatting tests), final formatting verification (554 files, 140-character maximum), documentation checks and `git diff --check` passed. Coverage includes all five profiles, every tier edge and batch crossings, pool/elapsed-SP accounting, exact daily deadlines and restart, capped final Mini awards, expired/exhausted/hangover allowances, either injector size, spoofed client counts, native errors/notifications, first-call baselines, cross-session/net-zero cache changes, conversion remainders/capacity, stock/point overflow, rejection with unchanged state, concurrent consumption, forced receipt rollback, Alpha queue pausing, offline skill completions and version-59 migration. Development builds corrected a pattern-variable name collision; initial persistence and native runs passed 20, 15 and 11 cases, followed by an expanded 60-case check before final boundary cases were added. Build/tests use `-p:OutputPath='F:/Git Repos/Eden/artifacts/injector-validation/'` to avoid changing the running maintainer server's locked output. No full .NET suite was run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Inspect preview, confirmation and SP-pool updates for an eligible station-hangar injector; split/combine a stack and inspect its counts; inspect the daily Alpha countdown after reconnecting. Native rendering, input and gameplay feel remain unverified.

## Account profiles and trained skills, November 2, 2026

Opening the sheet from a fresh client exposed an unsupported `charMgr.GetPublicInfo` call. Reopening the partially constructed window could hide the original failure. The selected pilot's public info now supplies the birth timestamp (Windows FILETIME), race, bloodline, gender, school, ancestry, and corporation. The character card and session transition read their overlapping fields from the same profile. The migration preserves the prior local identity and assigns the catalog's Deteis Merchandisers ancestry and School of Applied Knowledge. The school affiliation is separate from the ship's current location.

World version 10 records trained points by pilot ID and skill type ID. The starter grant reads the race’s skill levels from build 3662168’s `client/races` dataset. The Caldari entry includes 60 injected skills, 49 at level I or higher, for 384,047 total SP. Spaceship Command (3327) starts at III. Migration preserves higher saved SP. Dogma attribute 275 supplies the rank. Build 3662168 rounds each level threshold up after multiplying by rank. The account roster sums the pilot's points. The selected pilot's bound skill service returns a type-ID dictionary for both `GetSkills` and `GetAllSkills`. Each value constructs the client's `characterskills.common.character_skill_entry.CharacterSkillEntry` with the type, derived level, points, rank, and optional virtual level. The client reads trained and effective levels through properties on that object. The standard neural map assigns 19 charisma and 20 each to intelligence, memory, perception and willpower. [CCP default attributes](https://www.eveonline.com/news/view/learning-skills-are-going-away-1) Queue, free points and history reflect an empty training state.

For wire behavior, Carbon Blue's reduce reader resolves the outbound callable and argument tuple. The skill constructor and public-info fields come from build 3662168's packaged scripts. [Carbon Blue marshaller](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp)

**Live Windows client.** After restarting the host and client, Eden Pilot's character card showed 384,047 SP and the Ibis undocked in Jita. The Character tab displayed a rendered avatar, birth date, total SP of 384,047 and the Jita IV – Moon 4 – Caldari Navy Assembly Plant under Current Home Station. The Skills button opened the Skill Catalogue. The My skills filter distinguishes injected skills from the rest of the catalogue. The avatar preview uses the client's fallback appearance. The separate Skill Plan Service reported that it was unavailable.

**Automated checks.** Restore, build, all 59 tests and formatting verification passed. Tests cover profile access before and after selection, migration of older saves, independent pilot SP across a reopen, and the rounded threshold for the second level.

### Character-sheet service roadmap

1. **Training queue and history.** Queue the next level of an injected skill as the first writable training milestone. Trace the queue edit and notification calls in the staged client. Store each pilot's ordered queue, point balance and UTC training timestamps in the world save. Validate prerequisites and rank against the catalog. Commit queue edits and completed levels with their history entries in one transaction. Verify partial progress after restart, one completion, matching SP in the roster and sheet, and independent progress for Wing.
2. **Attributes and clones.** Base attributes, remap availability and shared training/dogma values are implemented with automated coverage below. This was the original character-sheet scope; learning implants, cerebral accelerators, jump clones and an independent home station are implemented in later milestones. Native Attributes/Augmentations presentation and a home-station change across login remain unverified.
3. **Biography and history.** Biography read and selected-pilot autosave are implemented with automated restart/isolation coverage below. Employment history and decorations remain pending until their owning services acquire data. Native editing across a fresh login remains unverified.
4. **Interactions and the overview.** Source standings, security changes, kill rights and combat history from the events that change them. Use wallet, inventory valuation and escrow for net worth. Test one event through its owning service and compare the sheet before and after it.
5. **Pilot's Services, Personalization and plans.** Separate account entitlements from pilot-owned unlocks. Trace the individual features' gateway or MachoNet requests before implementing PLEX, SKINs, emblems, expert systems and skill plans. Verify each feature through its own tab.

Keep build-specific definitions in the catalog and mutable progress in the world save. Expose each new service through a narrow persistence interface keyed by the authenticated account or selected pilot. Add a separate public lookup when other pilots need to view shareable fields.

## Character-sheet attributes and biography, November 4, 2026

Build 3662168's `charsheet/attributesPanel.py`, `neocom/attributes.py` and `services/skillsvc.py` use the pilot-bound skill handler's `GetAttributes`, `GetRespecInfo` and `RespecCharacter`. Remap information is a dictionary containing `freeRespecs` and nullable FILETIME `nextTimedRespec`. Remapping submits one integer-keyed dictionary with exactly the five attribute IDs. The packaged `appConst.py` defines a 17-point minimum, 27-point maximum, 99-point total and 365-day interval. Eden grants both new and migrated pilots two initial bonus remaps. A timed remap takes precedence; bonus remaps leave the timed deadline unchanged. Saving the current map is a no-op. [CCP neural remap rules](https://support.eveonline.com/hc/en-us/articles/203267991-Neural-Remaps)

World version 39 adds `WorldCharacterSheet`, keyed by pilot ID. An absent row means the standard map (20 intelligence, memory, perception and willpower; 19 charisma), two bonus remaps, no timed deadline and an empty biography. The first write materializes that state, so newly created characters receive the same defaults. Pure rules live in Gameplay. Server persistence commits the new map, remap balance/deadline, banked whole SP, recalculated queue and history in one transaction. Elapsed levels are credited at the old deadlines; an active partial level earns its old rate until the remap timestamp, then the remaining queue uses the new attributes. Paused queues stay paused. Dogma priming and training planning read the same saved map. Protocol emits pilot attribute changes, `OnRespecInfoChanged` (no arguments), any banked skill/brain updates and `OnNewSkillQueueSaved`, updating the session's next completion deadline. Invalid allocations and exhausted remaps return the client's named errors; `RespecTooSoon` includes `nextTime`.

`charsheet/bioPanel.py` reads `charMgr.GetCharacterDescription(characterID)` and autosaves with `charMgr.SetCharacterDescription(newbio)` when leaving/closing the panel. The setter has no character ID and always writes the selected pilot. Public biography reads are available after character selection. The editor's `MAXBIOLENGTH` is 2,500; Eden rejects longer stored text, embedded nulls and malformed requests without changing the save. Formatting markup and Unicode are preserved, including an empty biography. Biography replies explicitly use Python Unicode rather than a UTF-8 byte string. The inert codec also reads native UTF-16, empty and single-character Unicode forms. The inspected archive is `code.ccp`, SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. The Unicode tags and dictionary value/key ordering were checked against [Carbon Blue at af0d65b29f951260ea09140ca11adf5d40566997](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp); these client-only service contracts come from the pinned scripts, not Carbon.

**Automated validation.** Tool restore, solution restore, Release build (zero warnings/errors), 124 focused .NET tests (9 seconds), both Python policy suites (3 catalog and 9 formatting cases), and `Format.ps1 -Check` passed in 24.31 seconds overall. Focused rule, persistence and simulated-session tests cover defaults, new characters, version-38 migration, reopen/isolation, formatted international biography edits/clears, malformed and unauthorized-target writes, valid/invalid allocations, annual and bonus remap boundaries, no-op retries, queue replanning, rollback, paused queues, exactly-once completions, matching dogma and native replies/notification order. The initial Debug build was interrupted because the running server locked its output DLLs; Release validation left that process running on its existing binaries. No full .NET regression run was requested or performed. The filter used was:

```powershell
dotnet test --no-build -c Release --filter 'FullyQualifiedName~CharacterSheet|FullyQualifiedName~PilotTrainingTests|FullyQualifiedName~TrainingRulesTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~CharacterCreationTests|FullyQualifiedName~PilotSkillBookTests|FullyQualifiedName~PilotLoginTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~PilotBindingsTests|FullyQualifiedName~TypedSessionTests|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~MiningTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting' -- xUnit.MaxParallelThreads=4
```

**Live acceptance.** Not performed; agent client testing is disabled. Native rendering, editor input and remap presentation remain unverified. Historical character-sheet observations above do not establish acceptance of these additions.

**Optional maintainer checks.** Open Attributes and its remap editor to inspect values/deadlines; change a biography, leave the tab and reconnect to inspect formatting and persistence; compare the displayed training deadline before and after a remap. Implants, boosters, augmentations and clone/home-station management remain outside this milestone.

## Skill training queue, November 2, 2026

The stock Skill Catalogue calls the selected pilot's bound `SaveNewQueue` with a dictionary mapping zero-based positions to (skill type, target level) and an `activate` keyword. Pause calls `AbortTraining`. The server validates injected skills, sequential levels, queued prerequisites, the 150-entry limit, time horizon and Alpha training restrictions. It calculates UTC start and end times from the catalog's rank and primary and secondary attributes. Saving the same active head preserves its timestamps. Replacing or pausing it banks earned whole SP. The world advances elapsed levels in one SQLite transaction on login or while connected. Each completed level produces one history row. [CCP skill training](https://support.eveonline.com/hc/en-us/articles/203217062-Skill-Training)

The client's lower Training Time estimate uses whole SP. Its `_UpdateTrainingTimeLabelThread` samples every 500 ms, `GetTrainingLengthOfQueue` totals durations from remaining points, and `get_skill_points_trained_at_sample_time` truncates to an integer. With 20 perception and 20 willpower an Alpha pilot earns 15 SP/minute, so the lower estimate changes every four seconds. The queue entry uses its finish timestamp.

**Live Windows client.** In the Skill Catalogue, Eden Pilot added Amarr Frigate I. The queue showed one of 150 slots, a 500-SP target, and approximately 33 minutes 20 seconds. Pausing showed **Paused**, 488 points remaining and 384,059 total SP. Resuming started the countdown from the remaining points. After restarting the host and client, the queue still showed Amarr Frigate I with 28 minutes remaining and the catalogue showed 384,121 SP.

**Automated checks.** Restore, build, 61 tests and formatting verification passed. A controlled clock verifies partial SP on pause, identical timestamps on retry, multiple levels completed during an offline interval, isolated pilots and exactly-once history. An invalid edit rolls back the entire mutation without disturbing ongoing training.

## Local skill-plan gateway, November 2, 2026

Build 3662168 sends tracked-plan and personal-plan queries over the bidirectional HTTP/2 gRPC stream `eve_public.gateway.Requests/Send`. The launcher selects the cleartext loopback endpoint on port 26001. Eden hosts that endpoint beside MachoNet and returns a correlated `eve_public.Response` containing the matching protobuf `Any` payload. For a pilot with no plans, `GetActiveResponse.skill_plan.uuid` is 16 zero bytes and `GetAllResponse.skill_plans` is empty. Unsupported gateway payloads receive status 501. Plan editing and tracking writes are separate work.

**Live Windows client.** With Amarr Frigate I actively training, opening Skills returned the tracked-plan response. Certified Plans displayed its AIR page. Personal Plans displayed **No personal skill plans created yet** and **Create Plan**. The recurring Skill Plan Service unavailable notice from the earlier queue check did not appear. The host recorded successful active-plan and list requests. Other gateway services, including PLEX and career goals, remain unsupported.

**Automated checks.** Restore, build and formatting passed. All 62 tests passed, including checks for correlation, response type, the no-plan UUID, and rejection of an unsupported request.

## Persistent personal skill plans

The build **3662168** `skillPlanRequestsMessenger.pyj` sends personal plan requests through the gateway. The corresponding
`eve_public.character.skill.plan` descriptors return identifiers from `GetAll` and full attributes from `Get`. Both use
16-byte UUIDs in network byte order. The original client archive has SHA-256 prefix `37fb2af4fa0e`. EVE.js **261108.1**,
build **3396210**, stores the equivalent plans in `skillPlanGatewayService.js` (`79dae729edbd`) and `skillPlanState.js`
(`c246937f2106`). [CCP skill plans](https://support.eveonline.com/hc/en-us/articles/4406388028178-Skill-Plans-and-How-They-Work) ·
[EVE University skill plans](https://wiki.eveuniversity.org/Skill_Plans)

Pilots can create, list, edit, and delete personal plans. The gateway checks the authenticated account against the
character in the request, and each pilot's plans and tracked choice persist through resident checkpoints. Names,
descriptions, and skill requirements can be edited independently. Requirement order and distinct levels of the same skill
are retained. Build 3662168 limits each pilot to ten plans, with 150 skill levels and five milestones per plan. Plan names
and descriptions have 50- and 1,000-character limits respectively.

Milestones can target an item or a skill level and carry a description. The client uses the personal milestone gateway
to load, create, and remove them. Pilots can track one owned personal plan or certified catalog plan. The zero UUID clears
tracking. Deleting an active personal plan clears tracking with it. Corporation plans and public sharing remain open.

**Automated validation.** The three exact methods passed in 8.60 s after a 16.54 s build. They cover native response
identity, simultaneous edits, ordered skills, both milestone shapes, two-pilot isolation, certified and personal tracking,
restart and validation limits.

```text
FullyQualifiedName=Eden.Protocol.Tests.Gateway.PersonalSkillPlanGatewayTests.PersonalPlanAndMilestonesRetainNativeOrderAndTrackingAcrossCheckpoint|FullyQualifiedName=Eden.Protocol.Tests.Gateway.PersonalSkillPlanGatewayTests.InvalidChangesKeepPlanContentsAndEnforceNativeLimits|FullyQualifiedName=Eden.Protocol.Tests.Gateway.GatewayRequestsTests.SkillPlanResponsesCarryTheCorrectTypeAndRequestIdentity
```

The solution built in 0.92 s with no warnings or errors. The initial combined run passed 73 tests and timed out in
`CopyAllowsAnotherPaidShotAndKeepsEachCapturedGenerationCoherent` while firing during a paused checkpoint copy.
The same timeout reproduced in the exact test on `554e385e` before this change. The following filter excluded that
single case and passed all 73 remaining tests in 35.57 s. Both Python policy suites passed their 17 tests.

```text
(FullyQualifiedName~Eden.Protocol.Tests.Gateway|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CheckpointOwnershipTests|FullyQualifiedName~BiomassPreparationCancellationAndFinalDeletionUseNativeRepliesAcrossSessions)&FullyQualifiedName!=Eden.Protocol.Tests.Persistence.CheckpointOwnershipTests.CopyAllowsAnotherPaidShotAndKeepsEachCapturedGenerationCoherent
```

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Create a personal plan in the Skill Catalogue with two skills and a milestone. Track
it, reconnect to verify its ordering and tracking, then delete it and confirm the tracked plan clears.

## Resident Expert Systems

Build **3662168** `expertSystems/client/service.pyj` calls `expertSystemMgr.GetMyExpertSystems`, `ConsumeExpertSystem(itemID)`,
and `RemoveMyExpertSystem(typeID)`. The reply maps Expert System type IDs to absolute installation and expiry FILETIMEs.
`OnExpertSystemsUpdated` sends that map, an added flag, and the affected type ID. The pinned `CharacterSkillEntry` uses
its fifth field for the virtual level and retains separate trained level and skill points. The original client archive
has SHA-256 prefix `37fb2af4fa0e`.

EVE.js **261108.1**, build **3396210**, implements this in `expertSystemMgrService.js` (`882bbaba6e11`),
`expertSystemRuntime.js` (`607888ef5ae3`), and `expertSystemProjection.js` (`f5031ac60458`). The pinned catalog
`client/expertsystems` contains 16 visible, nonretired systems with seven-day durations. The client loads each system's
skill grants from that catalog. [CCP Expert Systems](https://www.eveonline.com/news/view/expert-systems-now-live) ·
[EVE University Character Sheet](https://wiki.eveuniversity.org/Character_Sheet#Expert_Systems)

Consuming an eligible item saves the system and removes one inventory unit in one resident transaction. A pilot can run
three different systems. An active system with at most 30 days remaining can be extended by another copy. Its original
installation time is kept. Removing a system lowers the active grants immediately. Expiry applies at the saved deadline
and creates a type **253** notice in the pilot's inbox when the session settles the expiration.

Active systems provide virtual levels for operating ships and modules and calculating fitted bonuses. Overlapping grants
use the highest available level alongside the pilot's trained level. Skill points, skill training, and extraction use the
permanent skill records. Rental state and inventory custody survive checkpoints and restart.

**Automated validation.** Two exact methods passed in 14.95 s after an 18.46 s build. They cover a real pinned Mining
Barge system, native Retriever boarding and Strip Miner fitting, virtual skill rows, the exact warm-cache deadline,
expiry notices, restart, and atomic inventory custody. They also check the concurrent-install limit and top-up window.

```text
FullyQualifiedName=Eden.Protocol.Tests.Skills.ExpertSystemTests.NativeExpertSystemUnlocksRetrieverAndStripMinerUntilExactExpiryThenSupportsRemoval|FullyQualifiedName=Eden.Protocol.Tests.Skills.ExpertSystemTests.NativeExpertSystemLimitsPreserveItemsAndAllowTopUpWhileSlotsAreFull
```

The initial expanded run passed 537 of 557 cases with one optional market replay skipped. Fourteen failures came from
existing trained-skill readers running without a resident world. They now receive an empty rental projection without
opening SQL. The other five failures, a legacy fitting query-budget assertion and four gameplay-error packet
assertions, reproduced without this change on both `872a7ea5` and `9ed725ee`.

The rebased run registered `client/expertsystems` in the prepared catalog. Both native cases, the earned-navigation
brain case, and the unallocated-SP application case passed in 21.10 s after a 38.78 s build. The installation-limit
case exercises native reads and consumption under `GameplaySqlGuard`.

The solution built in 0.86 s with zero warnings or errors. The following final filter passed all 457 cases in 253.79 s,
including the previously affected trained-skill readers. The catalog and formatting policy suites passed all 17 cases.

```text
(FullyQualifiedName~Eden.Protocol.Tests.Skills|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.FreeSkillPointServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Inventory.DeveloperToolsTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.PilotServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.FittingSnapshotTests|FullyQualifiedName~Eden.Protocol.Tests.Fittings.ResidentFittingSelectionTests|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.PropulsionTests|FullyQualifiedName~Eden.Protocol.Tests.Mining|FullyQualifiedName~Eden.Protocol.Tests.Combat.PilotDroneTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SkillExtractor)&FullyQualifiedName!=Eden.Protocol.Tests.Combat.FittingSnapshotTests.ModuleAndBrainReadsShareTheCommittedGraphAndReturnIndependentAttributes&FullyQualifiedName!~GameplayRejectionShowsTextAndKeepsTheModuleAndSessionIntact
```

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Activate the Mining Barge Expert System on a pilot without Mining Barge trained. Inspect
the virtual levels, board a Retriever and fit a Strip Miner I, then remove the Expert System and check the module and
hull requirements.

## Direct Expert System redemption

Build **3662168** uses `userSvc.ClaimRedeemTokens` for Expert System rewards from both the redeem panel and character
selection. The queue's `soulbound` and `isAutoInject` fields tell the client these rewards activate on the target pilot.
`characterSlots.pyj` reads `isk_balance` after each successful claim. EVE.js **261108.1**, build **3396210**, installs
Expert Systems directly in `userService.js` (`ef2e6cded872`) and scales the duration by token quantity.
[CCP automatic Expert System redemption](https://www.eveonline.com/news/view/expert-systems-and-accelerators-landing-in-the-nes)

The existing account grant path accepts activatable Expert System types. A claim consumes the token and grants the
rental in one resident transaction. Expert rewards produce an installation without a station delivery. A rejected
installation leaves that token pending, and other valid rewards in the batch can settle independently. A selected
recipient receives the existing Expert System and virtual-skill updates. Unselected recipients load the grant at entry.

**Automated validation.** The exact filter
`Eden.Protocol.Tests.Skills.ExpertSystemTests.NativeExpertTokenClaimInstallsAndPreservesFailedTokensAcrossRestart`
passed in 11.19 s after an 18.11 s build. It covers native preselection and selected claims, quantity-scaled duration,
automatic token flags, mixed rewards, SQL-guarded activation, restart, replay, and rejection without consuming the token.

The solution built in 1.08 s with zero warnings or errors. The following filter passed all 163 tests in 73.95 s. The
catalog and formatting policy suites passed all 17 cases.

```text
FullyQualifiedName~Eden.Protocol.Tests.Skills.ExpertSystemTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.RedemptionServiceTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.RedemptionTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.CurrencyRewardTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.SkillPointRewardTests|FullyQualifiedName~Eden.Protocol.Tests.Inventory.DeveloperToolsTests
```

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Claim an Expert System from the redeem queue at character selection, then enter with
the recipient and inspect the Expert Systems tab for the rental.

## Character creation and first spawn, November 2, 2026

Build 3662168 reads three slots from the account row. The creator checks the name with `charUnboundMgr.ValidateNameEx` and submits the name, race, bloodline, gender, ancestry, avatar, portrait, school and two optional arguments to `CreateCharacterWithDoll`. It sends 64 for undefined ancestry, refreshes the roster and selects the new ID. Eden accepts positional selection and the creator’s `charID` keyword. Only an owned character can start the flight session.

The captured avatar is a KeyVal containing appearance, modifier, sculpting and color selection rows. Carbon encodes these named tuples as NEWOBJ followed by two iterator terminators. Eden interprets the four row classes as inert data. World version 12 stores the appearance and portrait with the pilot and commits the pilot, active corvette and race’s skill grants together. Rendering portrait thumbnails for the character cards remains separate work. [Carbon Blue marshaller at af0d65b](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp)

Each of the 12 standard schools has one listed starting station in its mapped system in the pinned catalog. An explicitly marked starter-space school can supply a single station directly. The school grants corporation membership and the race determines the hull. The school corporation and station owner can differ.

**Live Windows client.** On a copy of the local world, Caldari pilot `test` entered Amsen in an Ibis. The location panel initially failed in `InfoPanelLocationInfo.UpdateMainLocationInfo` when the corruption lookup returned 501. Eden now returns stage zero and zero progress with denominator one. After a server and client restart the panel displayed **Amsen 0.9**, **Sela**, **Lonetrek**, and **Amsen VI – AIR Laboratories**. Eden Pilot resumed in Jita near the Perimeter gate and Inventory showed **Ibis (Ibis)**. A Gallente Federal Navy Academy pilot created in the third slot received a Velator at Duripant VII – AIR Laboratories, station 60015160. The maintainer confirmed the ship and home-station checks. After restarting both processes, the same pilot and ship item returned to the same station, and the panel showed Duripant 0.9, Crux and Essence.

**Automated checks.** Restore, build and formatting verification passed. All 80 tests passed, including the 12 standard schools, an explicit starter-space station, all four corvettes, immediate keyword selection, saved avatar rows, pilot ownership, duplicate names, full slots, rollback after a skill grant failure, and migration of a two-pilot version-11 save.

## Initial corvette fitting

`CreateCharacterWithDoll` previously placed Eden's two starting modules in the station hangar. With
`settings.progression.grantStartingEquipment` enabled, creation now commits the active hull and its online Civilian Miner
(type 3651, flag 27) and Civilian Gatling Railgun (type 3638, flag 28) in the same resident transaction. Each module is a
singleton located on the hull. The kit is shared with recovery corvettes and persists through the normal checkpoint. With
the setting disabled, character creation grants an empty corvette. Existing pilots can fit their original hangar grants
manually.

The build 3662168 catalog gives the Reaper, Impairor, Ibis and Velator two high slots and two turret hardpoints each.
The kit draws 69 tf CPU and 8 MW power, within the base budgets of all four hulls. EVE.js package 261108.1 also fits a
rookie ship during `CreateCharacterWithDoll`. Eden uses its established two-module recovery kit for all four races.
[EVE University Corvette reference](https://wiki.eveuniversity.org/Corvettes)

**Automated validation.** The starting-equipment regression reproduced the loose hangar grants on the original code.
The exact `StartingEquipmentPolicyAppliesOnlyToNewPilotsInResidentWorld` and
`CreatorCanSelectItsNewCharacterByKeywordAndReadBackTheAvatar` filters passed all six cases in 19.93 seconds.
They cover all four hulls, the disabled setting, checkpoint and reopen, first selection and the fitted status in ship dogma.
The affected suite passed 92 tests in 33.91 seconds using
`FullyQualifiedName~WorldConfigurationTests|FullyQualifiedName~CharacterCreationTests|FullyQualifiedName~CorvetteRecoveryTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~PilotFittingTests|FullyQualifiedName~InventoryOwnershipTests`.
The solution built in 2.71 seconds with zero warnings and errors. Catalog policy (8 cases), formatting policy (9 cases),
repository formatting, and diff checks passed. The complete sequence took 114.66 seconds.

**Live acceptance.** Not performed; agent client testing is disabled.

## Character Show Info from a player corporation — November 8, 2026

The maintainer's screenshot of autonomous miner Ari Vartio shows the name and security status with an empty body. In the pinned build-3662168 `characterInfoWindow.construct_header_character`, the next step after drawing security status calls `standing.GetStanding(session.corpid, characterID)`. For a viewer in a player corporation, this reads `addressbook.GetContacts().corpContacts.get(characterID)`.

Inert client inspection confirms `base_corporation.GetContactList` forwards `corpRegistry.GetCorporateContacts` directly into `addressbookService.GetContacts`. Eden's compatibility reply supplied an empty Python list. The subsequent dictionary lookup therefore fails before corporation membership and the information tabs are built. The reply now uses an empty dictionary indexed by owner ID. This covers any character viewed from a player corporation, including saved autonomous pilots. Corporate contact creation and editing remain separate work.

References were checked in `E:/EdenDev/3662168/tq/code.ccp`, specifically `ui/shared/info/characterInfoWindow.pyj`, `ui/services/standingsvc.pyj`, `ui/services/corporation/base_corporation.pyj`, and `ui/shared/neocom/addressBook/addressbookService.pyj`. Container-kind behavior follows [Carbon Blue Marshal.cpp revision fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp) and Eden's existing explicit dictionary adapter.

**Automated validation** — A generated-miner regression reads public character and corporation replies through the selected-pilot router, then round-trips the corporate contact reply through Blue serialization. It reproduced the old list/dictionary mismatch before the correction. Tool and solution restores and solution build passed with zero warnings/errors, with the build taking 0.68 seconds. Filter `FullyQualifiedName~CapsuleerMinerTests|FullyQualifiedName~CharacterSheetServiceTests|FullyQualifiedName~ContactsServiceTests|FullyQualifiedName~CorporationScreenTests|FullyQualifiedName~CorporationMembershipTests` passed 48 of 49 cases in 21 seconds. The unrelated `NativeRemapUpdatesAttributesDogmaTrainingDeadlineAndClientCaches` dictionary assertion failed identically with the original compatibility handler restored, confirming a pre-existing failure. The exact new regression passed after the correction in six seconds. Both Python policy suites passed, eight catalog and nine formatting cases. Formatting verification passed. No full .NET suite was requested or run.

**Live acceptance** — The maintainer confirmed the Show Info issue was fixed after the correction. Agent interactive client testing was not performed. The screenshot documents the original failure.

**Optional maintainer checks** — None required for this correction following the maintainer confirmation.

## Skill editor and signed client packages — November 9, 2026

Local administration now owns a separate skill authoring store and authenticated Skills page. Original catalog definitions remain immutable; edits, custom identities, protected provenance and append-only revisions live in `<world>.skills.sqlite`. Original restoration and historical custom restoration append revisions, optimistic generations reject stale writes, and only user-created skills can be retired. Cyclic prerequisites, references to missing/removed skills, forged original removal and unsupported bonus changes reject atomically. See the [operator workflow and supported fields](../world-configuration.md#skill-editor).

Publishing creates an immutable server catalog projection and matching client archive from verified build **3662168** input. Restart selects that catalog before world reconciliation and exposes the same active package to the launcher. Activation retains its pending journal until NPC-market reconciliation completes, allowing an interrupted startup to retry. Retired definitions retain saved character identities/SP while disabling publication, injection, passive effects and NPC stocking. Custom passive modifiers enter the authoritative fitting graph and brain output; dedicated original gameplay bonus owners remain protected.

The authored adapter wraps `fsdBuiltData/common/base.pyj::BuiltDataLoader.GetData`, `localization/localizationBase.pyj::GetByMessageID` and `clonegrade/storage.pyj::CloneGradeStorage`, retaining each original function as a fallback. `eden_skill_overlay.pyj` supplies type/dogma/prerequisite records and reverse indices, localized names/descriptions and race-specific Alpha limits. Native cFSD rows supply unchanged fields and template defaults. Adapted views are cached by native source identity. Compilation performs inert code-object manipulation without running game module bodies. Original archive SHA-256 is **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**; interpreter SHA-256 is **1266E119D5DB70281831F06049FAA2694E658A68D504E0CC5680EC5726BA3AA2**.

`GET /api/v1/server` advertises the active package, authenticated `GET /api/v1/skill-packages/{id}/code` supplies its archive, and launch tickets require its identity. Only the active server-generated code hash replaces build 3662168's code archive hash at manifest byte 34; all remaining canonical prefix fields stay pinned apart from the established certifi hash. The launcher verifies exact lengths, SHA-256 and the signed manifest, preserves its stock archive, serializes installation against running clients, reuses current data and restores stock for servers without packages. An interrupted update recovers verified rollback files before the next installation/adoption. Preparing from an updated client uses its verified pinned originals.

References: [EVE University skills and learning](https://wiki.eveuniversity.org/Skills_and_learning), the pinned client code/data above, [Carbon Blue resource verification at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/RemoteFileCache.cpp), and [Carbon FSD format boundary at 7fd6a10b1dd01685b0dd57f136fdff5eb9458241](https://github.com/carbonengine/fsd/blob/7fd6a10b1dd01685b0dd57f136fdff5eb9458241/README.md). This implementation adapts catalog reads rather than substituting the published legacy FSD reader for a cFSD writer.

**Automated validation:** Tools/solution restore and build passed with zero warnings/errors; **102 focused .NET cases** passed, with no skipped cases, covering administration, launcher authentication, training, injection, passive fitting and NPC/testing markets. The catalog and formatting policy suites passed **8 + 9 tests**. The optional pinned-client data check ran with `EDEN_TEST_CLIENT_ROOT=E:/EdenDev/3662168` and passed **11 native adapter assertions** without starting the game. Formatting and diff checks passed. The successful recorded steps took **46.03 seconds**, excluding the earlier stopped catalog-policy attempt; its explicit package-storage boundary was registered and the policy suite passed. The companion launcher passed **39 affected cases**, restore/build, formatting and diff checks in **10.26 seconds**. No full .NET regression suite was requested or run.

The Eden filter was `FullyQualifiedName~Eden.Protocol.Tests.Administration|FullyQualifiedName~Eden.Protocol.Tests.Launcher|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotTrainingTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotSkillBookTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.TrainingRulesTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PassiveFittingTests|FullyQualifiedName~Eden.Protocol.Tests.Market.NpcSupplyTests|FullyQualifiedName~Eden.Protocol.Tests.Market.TestingMarketTests`. Coverage includes saved/reopened definitions, original/historical restoration, immutable provenance, concurrent stale writes, rejected cycles/removal, administrator revocation/antiforgery, authenticated package download, exact signed hash binding, startup retry, market purchase, rank/prerequisite/Alpha training, earned-SP persistence and retirement. A synthetic supported catalog effect verifies authoritative custom bonuses and their removal.

**Live acceptance:** Not performed; agent client testing is disabled. Native archive import, rendering and interactive gameplay remain unverified.

**Optional maintainer checks:** Edit and restore an original skill in the web page; publish/restart and buy, inject and queue a custom skill through the updated launcher; remove/restore that custom skill and check its retained history.

**Main integration validation:** After incorporating the newer mission/gate and NPC skill-point work from main, the affected filter additionally selected `Eden.Protocol.Tests.Persistence.FreeSkillPointTests` and `Eden.Protocol.Tests.Hosting.ServerServicesTests`. **117 cases passed with no skips**. Restore/build, both Python policy suites, the 11 headless native assertions, formatting and diff checks passed in **51.19 seconds**. This validates the combined source rather than only the earlier feature base. Live acceptance remains unperformed.


## Character portraits across the client — November 9, 2026

**Reported failure.** The maintainer reports missing portraits on the character screen, chat and station lists, Neocom and other windows. This report establishes the original failure; no agent-side live acceptance was performed.

**Pinned-client findings.** Inert inspection of unchanged build **3662168** `E:/EdenDev/3662168/tq/code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, confirms `eve/client/script/ui/services/evePhotosvc.pyj` `EvePhoto.GetPortrait` first requests an image from the configured image server. Its scene-rendering fallback is gated by `ROLE_PROGRAMMER`. Eden supplies neither an image server nor externally hosted images of local characters. `evephotosvc/scenePortraitQueue.pyj` `_FetchBatchData` requests `paperDollServer.GetPaperDollDataBatch(missingIDs)`, iterates the returned integer-keyed dictionary, reads `charMgr.GetPublicInfo(charID)` and gets portrait settings through `GetPaperDollPortraitDataFor`. The batch call was missing; existing single-character appearance/settings reads required selection and only accepted the selected pilot. Seeded pilots and simulated capsuleers have no creator appearance submission.

The native queue uses five requests per batch, deduplicates character/size work, writes local scene-portrait JPEGs and updates waiting sprites. `evephotosvc/scenePortraitRenderer.pyj` uses native NPC appearance/portrait data directly for NPC IDs. `characterSlots.pyj::LoadSlot` requests a 512-pixel portrait before selection, `buttonCharacterIcon.pyj::UpdateIcon` requests 256-pixel Neocom portraits, and `eveui/icon/character_portrait.pyj::_update_portrait` uses the same photo service. `paperDollDefinitions.pyj` defines the named appearance, modifier, sculpt and color rows used by the renderer. These modules were inspected as inert code objects, not imported or executed during investigation.

**Correction.** The existing host-signed login expression now installs the authored `Characters/portrait_client.py` adapter before the roster opens. Pinned `carbon/common/script/net/GPS.pyj::__Execute` verifies the local host signature, unmarshals the Python string and evaluates it. The adapter replaces only `EvePhoto.GetPortrait`, reusing the native size selection, scene cache, asynchronous render queue, sprite update and blocking scene-render path. The expression still returns an empty dictionary and collects no client information. Account roles and client archives remain unchanged. The native local fallback continues rendering when image-download switches are disabled. Repeated login replaces the same function without stacking wrappers.

`CharacterPortraitHandler` owns authenticated public single/batch appearance and portrait-settings reads, including before selection. Batches reject malformed IDs, extra arguments/keywords and more than 100 entries before loading saved data; duplicate IDs produce one dictionary entry. Unknown/deleted characters are omitted from batch replies and yield None/empty settings for single reads. The only pre-selection public-profile exception is `charMgr.GetPublicInfo` for the authenticated account's roster, which the portrait queue requires. Other public services retain selection gating, and biography writes still require a selected pilot.

Saved creator appearances and settings retain their exact Blue forms across reopen. Pilots without creator data receive a stable native catalog doll of the same bloodline and gender, selected by ascending NPC identity. This is an Eden fallback policy, not a reconstruction of a missing player-authored portrait. Default dolls are shared for one immutable catalog generation and reads never rewrite saved appearance data. NPC portraits use the client's own static appearance and settings. No image server, network portrait download, world migration or separately installed client package is required. Restart the server and fully close/reopen the client to receive the adapter. A silhouette can remain visible during the first asynchronous render; native performance and visual presentation remain live-unverified.

The client preview crashes in `ConvertWeightKeyValue` when a saved `SculptingRow` has a null weight such as
`weightUpDown`; the client calls `abs()` on each sculpt weight. `CharacterPortraitHandler` converts null sculpt
weights and null shape-named weights to neutral `0.0` in renderer replies. Saved appearance bytes and unrelated null
fields remain unchanged.

**Automated validation.** `FullyQualifiedName~CharacterPortraitTests` passed **4 tests**; the pinned-Python adapter test was skipped because `EDEN_TEST_CLIENT_ROOT` was unset. The portrait batch regression verifies null `SculptingRow` weights become zero in the reply while saved appearance bytes remain unchanged. Live rendering was not performed.

References: [EVE University Character Creator](https://wiki.eveuniversity.org/Character_Creator) describes selected portrait poses, backgrounds and lighting; [EVE image service](https://developers.eveonline.com/docs/services/image-server/) documents externally hosted character images. Consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp) against the existing KeyVal, NEWOBJ named-row, list, dictionary and None adapters; no Blue codec or rendering-engine change was required.

**Automated validation.** Exact development filter: `FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.CharacterPortraitTests.PortraitBatchAndPublicProfileWorkBeforeSelectionAndAcrossAccountsAfterReopen`. The focused checks cover wire forms, cross-account appearance reads, roster identity before selection, selection gating, reopen, deterministic defaults, malformed/oversized batches, duplicate/unknown/deleted IDs, signing and the exact authored expression in the pinned Python 2 runtime with stub photo/sprite objects. No game module bodies, renderer or session are executed by that stub test. A pre-existing remap assertion omitted the pilot's already-published drone capacity/range attributes; the same failure reproduced in the main checkout, and its expected attribute set was updated without changing remapping or drone behavior. Final filter: `FullyQualifiedName~CharacterPortraitTests|FullyQualifiedName~CharacterSheetServiceTests|FullyQualifiedName~PilotLoginTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~AvatarTests|FullyQualifiedName~CharacterCreationTests|FullyQualifiedName~CharacterDeletionTests|FullyQualifiedName~Persistence.CharacterSheetTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~Eden.Protocol.Tests.Serialization`: **152 passed, none skipped**, 31.11 seconds test wall time. With `EDEN_TEST_CLIENT_ROOT=E:/EdenDev/3662168`, this includes the exact expression running against stubs in the pinned interpreter, SHA-256 **1266E119D5DB70281831F06049FAA2694E658A68D504E0CC5680EC5726BA3AA2**. Tool restore, solution restore/build (zero warnings/errors), catalog policy (8 cases), formatting policy (9 cases), formatting verification and line-width checks all passed. The initial validation sequence took **57.18 seconds**. After integrating main at `7baf9173`, the same **152 cases passed** in 22.93 seconds test wall time, with the complete restore/build/test/policy/format sequence passing in **51.22 seconds**. A final adapter adjustment preserves the pinned blocking renderer's unconditional full-pose setup. Final filter `FullyQualifiedName~CharacterPortraitTests|FullyQualifiedName~PilotLoginTests` then passed **7 cases, none skipped**, in 5.27 seconds test wall time; the complete required check sequence passed again in **27.22 seconds**. These final checks include the exact updated signed expression in the pinned interpreter. The full .NET suite was not requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** After restarting host and client, compare the same pilot across the selection card, character sheet, Neocom, chat and station guest list; compare a newly created pilot against its submitted appearance and reopen windows to check cached rendering. See [portrait checks](../live-checks.md#check-character-portraits).


### Owner logo fallback, December 4, 2026

The build 3662168 LogLite capture reports `RemoteImageCacher can not operate without a server URL! None`.
In the pinned `eve/client/script/ui/services/evePhotosvc.pyj`, `EvePhoto.OnSessionChanged` requests the
selected corporation's logo and, when applicable, the alliance logo. Both calls consult the
`imageserverurl` global setting. Eden leaves that setting unset and the packaged client's fallback is
`None`. The native cache then logs an error, returns no image and schedules work that cannot fetch one.

The signed photo adapter now returns the client's built-in corporation and alliance default textures
when there is no image server URL, including the native login prefetch and calls with a waiting sprite.
A configured URL still uses the native cache. Character portrait rendering and the UI's locally
composed corporation insignia use their existing paths. EVE.js `server/src/services/machoNet/globalConfig.js`
(SHA-256 `e176b10a1826f114093d1d2c468c690d37dcbcc5b88851c0abb95a4b4c375ff4`) supplies this
setting for its dedicated image edge. [EVE University Image Server](https://wiki.eveuniversity.org/Image_Server)
· [CCP Image Server](https://developers.eveonline.com/docs/services/image-server/).

**Automated validation.** `CharacterPortraitTests.SignedPortraitAdapterRunsInPinnedPythonAgainstPhotoStubs`
passed in the pinned Python 2 runtime. The stub check covers both logo defaults, the configured native
path, sprite updates, repeated login and existing portrait behavior. The focused runner reported a
63.58-second build and 13.18-second test invocation.

## Legacy owner and solar-system lookups

The selected-pilot `lookupSvc` calls `LookupOwners`, `LookupCorporations`, `LookupFactions` and
`LookupLocationsByGroup` share Eden's existing search indexes, matching modes and result cap. Owner
lookups include catalog NPC owners and public player identities. Corporation results include the catalog
or committed ticker, and faction results identify the catalog faction. The observed solar-system group
returns its own `itemID`, name, constellation and region. `LookupKnownLocationsByGroup` reads the
pinned catalog's suns, planets, moons, asteroid belts and stargates. Each group shares an ordered index
within the catalog generation. Name queries use the existing partial-term rules and the 500-row cap.
Reply rows include the location ID, Unicode name, inventory type and group, system, constellation and region.

Build 3662168 `searchOld.pyj:SearchOwners` calls `LookupOwners(searchStr, exact)` at offset 602 and reads
`groupID`, `ownerID`, `ownerName` and `typeID`. `svc_slash.pyj:cmd_massstanding` calls
`LookupCorporations` at offset 247 and `LookupFactions` at offset 299 with a single name, then consumes
the matching corporation or faction ID. `insider.pyj:RegionGateTest` sends `(groupSolarSystem, sysdest)`
at offset 522 and reads `itemID`. EVE.js 261108.1 `lookupSvcService.js` (SHA-256 prefix
`5ab15e89a91a`) confirms the optional lookup mode and the category-specific KeyVal fields.
[Pinned route inventory](../client-routes/README.md) · [EVE University star-map search](https://wiki.eveuniversity.org/Star_Map#Search_tab)

Pinned `searchOld.pyj:__Search` (`008485e28067`, archive SHA-256 `37fb2af4fa0e`) calls
`LookupKnownLocationsByGroup(groupID, searchStr)` at offsets 454–502 for celestial groups. At offsets
505–551 it reads `itemID` and primes `cfg.evelocations` through the packaged map. `eveCfg.pyj` (`06c007fce8f6`)
uses explicit localization when available. Otherwise it formats the star or numbered orbital name and
resolves stargates through their destination system. Pinned English message IDs **277126–277130** supply
those formats. EVE.js **261130.2** `lookupSvcService.js` (`c2d126bb3794`) corroborates the KeyVal shape
and group-scoped matching over the static map. The installed catalog contains **475,859** rows in the five
supported groups. [EVE University map search](https://wiki.eveuniversity.org/Map#Using_the_Map_Beta_Controls)

**Automated validation.** The focused `Test-Feature.ps1` run included
`UniversalSearchTests.NativeKnownLocationsSearchUsesPinnedCelestialNamesGroupsAndBounds` and
`UniversalSearchTests.NativeLegacyDirectoryLookupsUseCommittedNamesAndPinnedRowShapes`. Both passed within the
**20-case** run in **22.63 seconds**. The new case checks selection gating, reply fields, all five groups,
Unicode, malformed calls, the ordered result cap, and catalog invalidation.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Universal native search, November 9, 2026

The main native search window and map search now accept mixed categories through `search.Query` and `QuickQuery`. Results include active catalog agents/NPC characters, saved local pilots, NPC/player corporations, factions, constellations, systems, regions, stations and published item types. Deleted NPCs and unpublished item types are excluded. Known alliance, wormhole and structure categories return empty results because Eden has no searchable entities for those categories. Unknown categories, duplicate categories, invalid matching options and malformed requests reject without mutation.

Gameplay owns named search requests, categories, results and matching rules. World shares a catalog-generation-scoped immutable search index and reads current saved player/corporation names separately. Catalog edits invalidate the index. Creation and changes to authoritative saved names are immediately visible and survive reopening; this does not add a character/corporation rename UI. Matching retains partial terms, exact terms, exact phrase and exact name, Unicode handling, deterministic name/ID ordering and the 500-result limit per category. `hideNPC` excludes NPC-owned entries. `onlyAltName` returns no entries because this index contains primary English catalog names and local names, without alternate-name records. Query replies omit empty groups; QuickQuery replies flatten requested category order and deduplicate IDs. Personal recipient searches retain their wire shape.

`config.GetMultiOwnersEx` now also resolves catalog corporation/faction names when they are not already in the client cache. Agent identity reads retain the existing directory. Static location names, map coordinates and item metadata remain client-catalog data; search does not invent a second universe or change route calculation. Search is pilot-selection gated and read-only. No database migration or client overlay is required.

Reference comparison: local evejs release **261108.1**, targeting older client **3396210**, `server/src/services/_other/searchService.js` SHA-256 **611c1dbd05f782e2f38a2cc2cea64349328c062d8af8505d71a25b2d57e647c8**. Eden's independent typed implementation follows inert inspection of pinned build **3662168** `eve/common/script/search/const.pyj`, `eve/client/script/ui/util/searchUtil.pyj`, and `eve/client/script/ui/shared/mapView/mapViewSearch.pyj`; archive SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**. In this client, map search requests constellation/system/region/station categories together. Consulted the [EVE University map guide](https://wiki.eveuniversity.org/Star_Map) and [Carbon Blue Marshal.cpp revision fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp). No codec or transport changes were needed.

**Automated validation.** Exact filter `FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.UniversalSearchTests.MixedNativeSearchFindsEveryAvailableCategoryAndResolvesOwners` passed (1 test, 7.72 seconds runner wall time). Final filter `FullyQualifiedName~UniversalSearchTests|FullyQualifiedName~CharacterSearchTests|FullyQualifiedName~AgentDirectoryServiceTests|FullyQualifiedName~MailServiceTests|FullyQualifiedName~MailComposerDefaultsTests|FullyQualifiedName~ContactsServiceTests|FullyQualifiedName~PlayerCorporationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **100 tests** (18 seconds test duration). Tool/solution restore and solution build passed (4.82 seconds build, zero warnings/errors); both Python policy suites passed (8 catalog tests, 0.579 seconds; 9 formatting tests, 0.015 seconds); formatting verification (1,461 files), 140-character width and diff checks passed. Coverage includes category boundaries, overlapping agent/character deduplication, native owner resolution, NPC visibility, deleted/unpublished exclusions, Unicode/fallback names, catalog invalidation, 500-result bounds and fresh saved names after creation/rename/reopen. An initial test run had 44 passes and one fixture-origin failure, corrected by supplying a valid school; its exact regression then passed. The first catalog-policy run found a direct corporation-table read; using the shared catalog dictionary corrected it, followed by the final build/tests above. No full .NET suite was requested or run. Static client evidence and automated protocol checks do not establish native rendering or input acceptance.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Search for a station in map search and an NPC corporation in the main search window; open their results. Map routing dependencies are handled in the following navigation milestone.


## Free-point preview and silent activity refresh — November 11, 2026

The supplied Apply Skill Points screenshot showed `Est. None saved` and a predicted bar behind the current bar.
Static inspection of pinned build **3662168** identifies two different baselines: `skillQueueSvc` adds the
server's allocated points to cached `MySkillPoints`, while the active row reads elapsed training through
`GetEstimatedSkillPointsTrained`. The native saved-time calculation subtracts the latter progress from the
former prediction, producing a negative duration once elapsed training exceeds the award. Paused partially
trained rows also report zero existing progress in the native window.

The existing signed login expression now installs `Skills/free_points_client.py`. Predictions and current
rows both use estimated SP for the active training skill and saved SP for other skills. Row progress is
clamped to its own level's thresholds, including paused, completed and future levels. Saved-time estimates
compare the prediction with the native row's construction baseline (`_progress`), preserving the award's
time value while passive training continues after opening. The native training calculator still owns
attribute, clone-grade and accelerator timing; server allocation, spending, queue persistence and balances
are unchanged. Reconnecting installs the adapter; no launcher archive rebuild or local client-file edit is required.

Mining and NPC bounty awards already use `CreditSilentFreePoints` and retain the pool revision, omitting
`OnFreeSkillPointsChanged`. However, native `SetFreeSkillPoints` also shows a reward toast when a later queue
snapshot reveals an increase. The adapter distinguishes that passive refresh from the explicit server event:
passive increases update the cached balance and scatter `OnFreeSkillPointsChanged_Local` without a toast or
pointer, while explicit reward events retain the native notification behavior. Decreases and unchanged
balances retain native handling. This keeps both activity rewards silent without hiding their earned points.

References: [EVE University skills and learning](https://wiki.eveuniversity.org/Skills_and_learning) describes
attribute-dependent SP/minute; pinned catalog/native functions supply this build's rank thresholds and rates.
Client archive SHA-256: `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`.
Inspected code objects in `applySkillPointsWindow.pyj`, `skillQueueSvc.pyj`, `skillsvc.pyj`,
`characterskills/util.pyj` and `characterskills/skill_training.pyj` inertly, without importing game modules.
Consulted local evejs `server/src/services/skills/training/skillQueueRuntime.js`, especially its
`previewFreeSkillPointsApplication` baseline discussion (SHA-256
`A78228E3EA5FC029D786506A13C3517DE688AFE0B888B403386B718C746AABA4`); that reference snapshot has no Git metadata.
No reference implementation was copied; no Blue codec, transport or Destiny behavior changed.

**Automated validation.** Exact development filter:
`FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.FreePointClientTests.NativeFreePointPreviewUsesCurrentProgressAndPassiveRewardsStaySilent`.
The initial headless fixture lacked Python builtins in the isolated native-function scope; after correcting
the fixture, the regression passed (13.20 seconds build, 13.25 seconds test command). It reproduces the old
negative prediction and passive-refresh toast, then exercises active/paused skills, ranks 1/2/5, one-point
and 352-point awards, exact level completion, multi-level awards, future rows, Alpha/Omega/boosted rates,
continued passive training, empty previews, initial/unchanged balances, repeated installation and explicit
reward notifications. Only isolated native functions and authored adapters execute in the pinned Python 2
runtime; no game session or UI starts. The first neighboring run was deliberately interrupted after 131 passing tests when review found a malformed
module-stub key in the shared-login headless fixture; it is incomplete, not a validation pass. After repairing
the fixture, `FullyQualifiedName~FreePointClientTests|FullyQualifiedName~ConcordOverviewTests` passed all
three tests (1.95 seconds build, 2.52 seconds test command).

Final filter:
`FullyQualifiedName~FreePointClientTests|FullyQualifiedName~FreeSkillPoint|FullyQualifiedName~NpcSkillPointRewardTests|FullyQualifiedName~MiningSkillPointRewardTests|FullyQualifiedName~Training|FullyQualifiedName~Booster|FullyQualifiedName~ConcordOverviewTests|FullyQualifiedName~CharacterPortraitTests|FullyQualifiedName~PresenceListTests|FullyQualifiedName~PilotLoginTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`,
with `EDEN_TEST_CLIENT_ROOT=E:\EdenDev\3662168` and `xUnit.MaxParallelThreads=4`: **435 passed**, zero skipped,
**3 minutes 34 seconds** runner duration. Tool/solution restores, solution build (zero warnings/errors),
both Python suites (**8 catalog**, **9 formatting**), formatting verification (**1,678 files**),
140-character coverage, documentation link/anchor verification and diff checks passed. The complete required
sequence took **252.14 seconds**. After integrating concurrent main commit `5f3e6ce2` (which changes mining
persistence), an additional solution build and focused integration filter
`FullyQualifiedName~FreePointClientTests|FullyQualifiedName~FreeSkillPointServiceTests|FullyQualifiedName~NpcSkillPointRewardTests|FullyQualifiedName~MiningSkillPointRewardTests|FullyQualifiedName~ConcordOverviewTests|FullyQualifiedName~PilotLoginTests`
passed **78 tests**, zero skipped, in **33 seconds** runner duration (**48.46 seconds** including build and
diff verification). No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Reconnect and inspect the saved-time estimate for active and paused skills;
collect a mining reward and an NPC bounty, then reopen the skill queue to confirm balances refresh silently.
Native rendering, input and gameplay feel remain unverified.

## Resident neural remaps

The resident training action now writes the character sheet and the replanned queue together. The checkpoint
projects remap counters, the timed deadline, base attributes and the existing biography into the same saved
row. The timed and bonus remap rules follow the existing pinned character-sheet contract and
[CCP's neural remap rules](https://support.eveonline.com/hc/en-us/articles/203267991-Neural-Remaps).
The local EveJS 261108.1 reference exposes the related read in `skillMgrService.js`, SHA-256 prefix
`64D7E60FC25C835C`.

The remap regression runs in live and file-backed worlds. It verifies accrued points at the old rate, the
new queue deadline, unchanged attributes for another pilot, checkpoint and reopen, and rejected input.

**Automated validation.** The two exact remap and heat methods passed all four cases in 7.43 seconds.
The solution build passed with zero warnings or errors. The combined selection passed 169 cases in 1 minute
22 seconds. Both policy suites passed with 8 and 9 cases. Filters used the following
`FullyQualifiedName~` clauses.

```text
CharacterSheetTests, CharacterSheetServiceTests, ShipHeatTests, PaidNaniteRepairTests,
PilotGateTravel, GateTravelRulesTests, WormholeTravelTests, TranslocationTests, DockedServicesTests,
MovementPersistenceTests, DetachedCheckpointTests, ResidentHandoffTests
```

**Live acceptance.** Not performed. Agent client testing is disabled.

## Ship Tree recent-skill lookup, November 15, 2026

The reported Ship Tree startup error was `Unsupported local call @skills.GetSkillChangesForISIS`.
`SkillHandler` now handles the native zero-argument call after pilot selection and returns a Python list.
Unexpected positional arguments and nonempty keyword arguments remain unsupported.

Build 3662168's `SkillsSvc.GetRecentlyTrainedSkills` calls this method without arguments, iterates
`(typeID, pointChange)` pairs, and subtracts each delta from the separately loaded current skill points to
identify newly gained levels. `ShipTree.GetRecentlyChangedSkills` caches that result for its highlights.
Static inspection used the prepared client at `E:/EdenDev/3662168`, whose `start.ini` reports build 3662168;
the decoded `skillsvc.pyj` payload SHA-256 is
`89dc3dd0164bc4dc9705af8168d97e7e4ee0dabb6a6b499b960b473110f047fc`.
This is a prepared archive, not the untouched archive used by the historical route inventory.
The [EVE University Ship Tree guide](https://wiki.eveuniversity.org/ISIS) describes current-skill hull unlocks
and mastery; those continue to use Eden's existing skill data.

The November correction returned an empty list to remove the unsupported-call failure. The
[December follow-up](#pinned-character-search-cohort-clone-and-ship-tree-fixes) adds saved point deltas for highlights.

The local EVE.js reference was inspected for the response contract only, without copying implementation.
Its `skillMgrService.js` snapshot SHA-256 is
`64d7e60fc25c835cbb87c535bc10758afade4d17b23ce163bb8ded3c37451b5f`; its
`certificates/skillChangeTracker.js` snapshot SHA-256 is
`b7d192bd4c3cf942fdeedff9c26fe001cd096b3b57b1cb7b19f1bc40bb62dad8`.
That checkout has no Git metadata and targets older build 3396210; the prepared pinned client is the wire authority.

**Automated validation.** The initial exact filter
`FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.ShipTreeSkillServiceTests.ShipTreeRecentSkillCallReturnsAnEmptyListWithoutChangingCurrentSkillsOrHistory`
passed **1 test** in **9.20 seconds**, with a **23.68-second** feature build. The resident-world regression
checks selection gating, list encoding, repeated reads, and unchanged skill balances, history and notifications.
A second regression covers malformed arguments and forged pilot keywords. The final combined milestone run
passed **169 tests**, with build, both Python policy suites and formatting verification passing; the
[Multifit record](fitting.md#native-multifit-batches-november-15-2026) retains the complete filter and timings.

**Live acceptance.** Not performed; agent client testing is disabled. The supplied screenshot establishes
the reported failure, not acceptance of this correction. Native rendering and gameplay feel remain unverified.

**Optional maintainer checks.** Open the Ship Tree after updating the server and confirm that the dialog no longer appears.

## Login playtime milestone

`milestoneMgr.ProcessCharacterLogon()` starts or resumes milestone 1 for the selected pilot's account. The server measures
120 minutes of connected play with its monotonic clock. `OnMilestoneTimerStarted` sends one UTC FILETIME deadline for the
client timer, and `OnLoginMilestoneAchieved` sends the milestone ID and the 500,000 ISK amount. Progress follows the account
across pilot changes. Each account has one active session lease. A new session settles and replaces the previous lease, and
an older session's disconnect cannot end the replacement. Disconnects and character logoff settle elapsed time, and the
resident checkpoint samples live leases into schema version 291. Time between connections does not unlock the reward.

`ClaimRewards(1)` credits the selected pilot's personal wallet once per account and writes the `refMilestoneRewardPayment`
journal entry (`156`) with the claim in the same resident operation. Early claims and retries have no wallet effect. Eden
enrolls each locally hosted account on its first selected `ProcessCharacterLogon` call. The pinned constants also name a
24-hour first-logon threshold and a 119-minute grace value. The inspected callers do not apply them, and Eden uses the
full 120-minute connected threshold and durable enrollment documented here.

Build 3662168 archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368` supplied the following bytecode.

| Client entry | SHA-256 |
| --- | --- |
| `milestones/client/milestoneSvc.pyj` | `4ad2bf0eeceb4e5b236d988e063ee25f444877b0a237f0cc7028292ccc0a2a34` |
| `milestones/common/constants.pyj` | `ccc16d1c046eb728969eb30d7dd5c4cc650acc085b6f7c64f32b324bb365746a` |
| `eve/client/script/ui/shared/infoPanels/milestoneTimer/milestoneTimer.pyj` | `f38ddcbe6c577c7532450ee458748c25e270d9d2061ebe1d8067f32af0052d3b` |
| `eve/common/lib/appConst.pyj` | `91fcb869cb6c9ef98ff32d807b947ccb6348b154f1a127239f273806cd3ae60e` |

EVE.js 261130.2 `server/src/services/character/milestoneMgrService.js` has SHA-256
`9c68c4708c9c75fbdaa9455cd176aee834306eddfc14810d439394d10a51a067` and corroborates the timer and claim shapes,
account ownership, and progress across disconnects. The new pilot tutorial and career reward programs are separate flows.
[EVE University Getting Started](https://wiki.eveuniversity.org/Getting_Started_In_EVE_Online)

**Automated validation.** The exact filter
`FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.LoginMilestoneTests.NativeLoginMilestonePersistsOnlyOnlineTimeAndCreditsAnAccountOnce`
passed **1/1** (zero-warning build **84.85 s**, test runner **13.28 s**). It verifies the native timer and achievement payloads,
two-hour boundary, offline gaps, live checkpoint and restart, replacement session, account ownership, and one durable
wallet credit. The focused dependency run passed **9/9** in **24.07 s** with
`FullyQualifiedName~LoginMilestoneTests|FullyQualifiedName~SeasonalLoginCampaignTests|FullyQualifiedName~CharacterLogoffTests|FullyQualifiedName~DetachedCheckpointTests`.
The audit classifies both exact pairs as ordinary handler candidates.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Daily login campaign

Set `EDEN_DAILY_LOGIN_CAMPAIGN_START` to a UTC date in `YYYY-MM-DD` form to run Eden's local track 2187. The run starts
at 11:00 UTC on that date and ends at the same hour 15 days later. The account can claim one reward per downtime
interval before or after character selection. Missing an interval leaves the next slot in place. A reward claim grants
one mounted type `49810` token worth 100,000 Skill Points. The account's redemption queue holds the token until a pilot
on that account redeems it, including after the campaign closes. The run is disabled when the setting is absent.

`loginCampaignManager.get_client_campaign_state()` returns Python None outside a hosted run and otherwise supplies a
`util.KeyVal` with `static_data`, `item_progress`, and `bucket_progress`. `claim_reward()` returns the reward and updated
item and bucket progress in a four-element tuple, with Python None in the optional bucket reward slot. A successful
claim also publishes `OnRedeemingQueueUpdated`. An expired enrollment sends `OnCampaignEnrollmentChanged` when a
stale claim reaches the server. Resident progress and the redemption grant commit together. The account and run start
identify each saved track in schema step 292, and concurrent claims during the same interval can grant only one token.

This local finite run uses the 15-slot daily reference track in EVE.js 261130.2. The reward selection is the reference's
configured default, and the pinned client supplies its type and redemption value. The retail server's reward schedule
for the old daily campaign is outside the mounted catalog. Campaign 2223 remains a separate seasonal program with its
own mounted rewards and track eligibility. The historical wiki describes the 11:00 UTC cadence and redemption queue.
[EVE University Evergreen Daily Login Rewards](https://wiki.eveuniversity.org/Evergreen_Daily_Login_Rewards)

The pinned 3662168 archive has SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

| Artifact | SHA-256 |
| --- | --- |
| `loginrewards/client/loginCampaignService.pyj` | `de76a5b1760cd323a1938a10c02fc70cb90347d996ac4b2d5a702a0d486f4e92` |
| `eve/client/script/ui/shared/loginRewards/oneTrackRewardPanel.pyj` | `5c8b2937aa11ab94b521d6432e7208174875f76f6da826d003ab47ea2ddfb5ec` |
| `redeem/data.pyj` | `89978d9a56c7cabcaa57880aa74ed9a3dad3b34bbaf06c37e133158e14b9d4e9` |
| EVE.js `loginCampaignCatalog.js` | `48d278584a06282a3796c1176f6c71bca47e4dfda1497de414924a213cf6dd01` |
| EVE.js `loginCampaignPayloads.js` | `7b7a1e86ab1f27c5872805f6acef978ade3b01c5c9beb27f27a61a92a2c2cf0d` |
| EVE.js `loginCampaignRuntime.js` | `a51aa984ecce94c999e1ef56f79e7b3368871993894bacd6af34e654fc6bfcab` |
| EVE.js `config/schema/gameplay.js` | `7186def808e454406babdd96299d6f3231ebe950b3bc5ef21c3942199f7c8035` |

**Automated validation.** The exact filter
`FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.DailyLoginCampaignTests.DailyTrackClaimsOncePerDowntimeAcrossCharactersAndCheckpoint`
passed **1/1** in a clean `5b7e4b1e` snapshot with the daily campaign changes (**23.90 s** build, **26.93 s** runner).
The test covers the two wire replies, opt-in activation, character switching, shared account ownership, an exact
downtime boundary, concurrent claims, actual Skill Point redemption, a missed day, restart, and campaign closure.
The MachoNet audit classifies both exact pairs as ordinary handler candidates.

The focused dependency selection passed **76/76** in **76.66 s**. It combined `DailyLoginCampaignTests`,
`SeasonalLoginCampaignTests`, `LoginMilestoneTests`, `RedemptionServiceTests`, persistence `SkillPointRewardTests`,
and `DetachedCheckpointTests`. The three campaign and milestone classes with the following methods passed **8/8**
in **13.27 s**.

- `RedemptionServiceTests.NativeClaimTuplePairsRedeemBatchedSkillPointsWithoutCreatingInventory`
- `RedemptionServiceTests.AccountQueueAndNativeClaimReportWorkBeforeSelectionWithPrivatePerTokenErrors`
- `AccountEntitlementTests.OmegaPurchasesRenewAndLapseAcrossCheckpointAtExactBoundary`
- `AccountEntitlementTests.NativeAccountRoutesPublishCommittedSubscriptionAndTrainingChangesBeforeSelection`

Broader dependency tests reproduced the existing ShipSkin eligibility assertion and four subscription offer-count
assertions. Their source and assertions match `5b7e4b1e`. The focused filters above
exercise account and redemption behavior independently of those assertions.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Pinned character search, cohort, clone and Ship Tree fixes

The December 5, 2026 audit compared Eden at `965f9313` with the original build **3662168** script archive
(SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`).
REA 6.10.1 extracted the selected members under evidence
`ev_fa90d1a933b2edd180a81fe21a9b50f30f8a78bae73d8169d388d6b77e01f716` and
`ev_ba5581acbd182c8aecf2217a8d1478f02be950b8ec0d6ee648adcdd06b61d4e8`.
The findings come from static Python 2.7 bytecode inspection of those members.

| Bug | Pinned evidence and correction |
| --- | --- |
| Search accepted 100 characters | `searchUtil.pyj` `_ValidateSearchInput` (line 336, offsets 43–89) rejects lengths of 100 or greater. Eden caps the search at 99. |
| Character cohort initialization failed on default hosts | `gatekeeper/client/service.pyj` `_InitCharacter` (line 38) registers `charMgr.GetCohortsForCharacter` for selected-character initialization. Hosts without QA assignments return an empty Python list. Explicit assignments retain the account and selected-pilot checks. |
| Clone installation preflight threw when the facility was unavailable | `clonejumpsvc.pyj` `ValidateInstallJumpClone` (line 432) iterates the returned localization labels and opens a generic validation path on exceptions. Eden returns the missing NPC bay label or the Upwell validation label alongside any capacity denial. |
| A clone vat arrival rejected the Upwell source quote | `clonejumpsvc.pyj` `CloneJump` (line 237, offsets 42–66) fetches the departure facility's quote before the client passes it to the jump. Eden accepts an eligible Upwell source and settles the quoted fee there in the same transaction as the body swap. |
| Ship Tree had no recent training highlights | `skillsvc.pyj` `GetRecentlyTrainedSkills` (line 419, offsets 6–125) subtracts each returned point delta from the current skill. Eden records the baseline for completed training and applied points, persists it until the first Ship Tree request, and emits positive `(typeID, pointChange)` pairs. Existing saves start recording gains after the update. |

EVE.js 261130.2 corroborates the empty cohort result (`charMgrService.js`, `91e413dd9e7f`), localized clone
preflight and origin fee (`jumpCloneRuntime.js`, `0ab44f796a7c`), and pending point deltas
(`skillChangeTracker.js`, `44497d0bdc31`).
See [EVE University jump clones](https://wiki.eveuniversity.org/Clones) and
[skills and learning](https://wiki.eveuniversity.org/Skill_training).

**Automated validation.** The five exact character and mission cases passed with a 27.70-second build and a
13.85-second test run. `CapitalTravelTests.CloneVatArrivalUsesTheUpwellSourceQuoteAndPaysItsOperator` passed separately
with an 8.36-second build and a 9.90-second test run. The clone test covers a stale quote, the resident origin
station and wallet settlement.

**Live acceptance.** Not performed; agent client testing is disabled.
