# The Agency

[Documentation index](../README.md) / [Protocol index](../protocol.md)

## Hosted public activities

The Homefront, Pirate Insurgency, Ice Heist, and Triglavian tracker replies group active sites by solar system.
Each `util.KeyVal` contains the saved instance and site ID, catalog dungeon and localized name IDs, archetype,
entry type, faction, difficulty, and position tuple. The current system's sensor-suite result supplies the
scanner target for warp. The directory and scanner use one saved identity, and the ordinary combat-anomaly
directory omits these specialist archetypes.

| Tracker reply | Eden-hosted sites |
| --- | --- |
| `GetHomefrontSiteInstances` | Traffic Stop in Jita, Amarr, Rens, and Dodixie. Defeat a hauler and its escorts. |
| `GetPirateInsurgencyInstances` | Angel and Guristas Open Outpost Raids plus the matching Ice Heists in the two empire warzones. |
| `GetPirateInsurgencyIceHeistInstances` | The same Ice Heist instances in Kourmonen and Heydieles. Clear the defenders and exhaust the ice deposit in either order. |
| `GetTriglavianSiteInstances` | Incipient Drone Swarms in Nalvula and Archee in Pochven. Both systems meet the stock client's Triglavian faction check. |

Resident maintenance creates the sites and schedules replacements ten minutes after completion. The directory
reads committed state without generating encounters. Arrival starts combat and exposes the heist deposit.
Completion removes the site from the directory and scanner, and checkpoints preserve the site and its replacement deadline.
Disabling the server's Pirates population stops new generations. Active sites remain discoverable until cleared.

Eden supplies its own encounter grids, defenders and objectives using six build-pinned discovery identities.
The Homefront fleet variants, retail pirate campaign and FOB progress, and other Pochven activities remain
tracked under their gameplay categories. The Ice Heist dashboard draws campaign markers only after a visible
campaign supplies covered systems and progress. These hosted Ice Heists appear in the Pirate Insurgency site list
and scanner. The native in-room objective tracker is outside this directory workflow.

Inert inspection covered 16 modules from the original build **3662168** `code.ccp`
(SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`).
`evedungeons/client/anomalyTracker.pyj` requests the grouped collections. Its local source is
`sensorsuite/overlay/anomalies.pyj`, which updates on full state and anomaly deltas. The Agency's
`contentPieces/siteContentPiece.pyj` uses the local sensor-suite row for warp and its scan menu.
`contentProviders/contentProviderPirateInsurgenceSystems.pyj` constructs standalone cards from the dungeon tracker.
`pirateinsurgency/client/dashboard/map.pyj` restricts dashboard markers to visible campaign systems.

The reference snapshot's `dungeonInstanceCacheMgrService.js` confirms the grouped fields and archetypes
**65**, **70**, **74** and **78**. Its SHA-256 is recorded in the original directories milestone below.
The six client dungeon identities were confirmed in `client/dungeons` (SHA-256
`d0f9de6837f335593633254273eb17ab30c321ce4a81f5f92dc041759f309307`). The same catalog supplied anchors for all
ten placements, wreck bindings for all seven defender types, and both heist ice types.
[The Agency](https://wiki.eveuniversity.org/The_Agency) ·
[CCP Homefront Operations](https://support.eveonline.com/hc/en-us/articles/9188830559004-Homefront-Operations) ·
[CCP Pirate Insurgencies](https://support.eveonline.com/hc/en-us/articles/11159823457052-Pirate-Insurgencies-and-Aligning-with-Pirates)

**Automated validation.** The two exact method filters below passed all three cases in 21.21 seconds after a
warning-free 31.05-second build. The tests check marshaled directory replies, shared scanner identity and native
warp dispatch, both Ice Heist completion orders, and exact replacement across checkpoint reopen.

```text
FullyQualifiedName=Eden.Protocol.Tests.Exploration.AgencyTests.PublicActivityProvidersShareLiveScannerIdentitiesAndReadWithoutDatabaseWork
FullyQualifiedName=Eden.Protocol.Tests.Exploration.AgencyTests.IceHeistRequiresMiningAndDefeatingDefendersBeforeItsPersistedReplacement
```

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open a Homefront card and warp from its local scanner result. Compare a retired
Ice Heist in the Agency with the scanner after completion.

## Sovereignty ore discovery

`GetOreAnomalyInstances()` returns the newest active, materialized deposit for each prospecting-array slot as
a system-to-list dictionary. The scanner and Agency use the same instance ID, target ID, coordinates, dungeon,
localized name, and difficulty. Build 3662168 resolves ore tags and descriptions from the static dungeon ID.
Each of the 21 published array types maps to the matching Small, standard or Large ore deposit in the catalog.
The saved array type continues to identify the slot across checkpoints. The array tier still governs the
existing Eden rock count and quantity, and the deposit's catalog difficulty governs the native display.

`GetOreAnomaliesCount()` includes materialized deposits and eligible slots awaiting initial generation or a
replacement whose deadline has arrived. `GetOreAnomaliesCountInRange()` uses the same counts and limits results
to five stargate jumps from the selected pilot, including the pilot's current system. Existing deposits stay
visible after their upgrade goes offline. Depleted deposits disappear, and only online upgrades advertise a
replacement at the ten-minute deadline. The directory reads committed resident state, excludes static belts,
and leaves generation to the mining lifecycle. Its snapshot invalidates on mining-site and upgrade changes.

The preserved build-3662168 `anomalyTracker.pyj` calls all three routes without service arguments and resolves
local scan results against the ore-anomaly archetype **27**. Its Agency content pieces use `dungeonID` for ore
types and descriptions and `targetID` for local warp. The 21 bindings were checked against the pinned
`sde/sovereigntyUpgrades`, `sde/dungeons`, and `client/dungeons` rows, including the expected base ore in each
dungeon. The catalog source SHA-256 prefixes are `674cb3ac2142`, `1db870b67760`, and `d0f9de6837f3`,
respectively. EVE.js 261108.1 `dungeonInstanceCacheMgrService.js`, fingerprinted below, supplies the five-jump range
and corroborates the collection shapes. [The Agency](https://wiki.eveuniversity.org/The_Agency) ·
[Sovereignty](https://wiki.eveuniversity.org/Sovereignty)

**Automated validation.** The exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Exploration.AgencyOreTests.OreDirectoryTracksCommittedSitesAndExactReplacementWithoutMaterializingOnRead`
passed in 13.85 seconds after a warning-free 7.61-second build. The test checks the five-jump boundary, native
wire identities, visibility after offlining, exact depletion and replacement, and checkpoint reopen. Warm
reads issued zero SQL commands, opened zero connections, and ran zero fitting calculations.
The same case and the two `SovereigntySiteUpgradeTests` then passed in 17.69 seconds after a warning-free
15.52-second build with the pinned Veldspar deposit row in the shared sovereignty fixture.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open Ore Anomalies from a system with an active prospecting array and compare
the Agency's local warp target with the scanner entry.

## Agents and Missions browsing and actions — November 15, 2026

The Agents & Missions milestone covers the native Agency and Agent Finder using Eden's existing mission systems.
Security, distribution, mining and R&D agents use the catalog directory and their existing conversations; earned
storylines use the selected pilot's journal. The client owns faction, corporation, division, level, distance,
security and standings filters, sorting, destination setting, docking and conversation buttons. No custom Agency
search service or replacement client interface is introduced.

The missing contracts were identified by inert inspection of build 3662168:

| Call or field | Behavior |
| --- | --- |
| `agentMgr.GetAgents().isLocatorAgent` | Corrected the prior `isLocator` column to the field used by `ContentProviderLocatorAgents`, the Agent Finder checkbox and agent cards. Direct static-info replies expose `isLocatorAgent` alongside the existing `isLocator` alias. |
| `epicArcStatus.AgentHasEpicMissionsForCharacter(agentID)` | Native `False` for a known active catalog agent. The Finder invokes this availability check even when epic-arc progression is absent. It no longer fails with an unsupported service call. |
| Bound `GetEntryPoint()` | Native three-float tuple for the selected pilot's accepted combat/mining entrance; None before acceptance, after closure, at expiry, or without a dungeon. It does not allocate a site or expire a mission. |
| Bound `GetDungeonShipRestrictions(dungeonID[, gateID])` | Native KeyVal with Python lists `allowedShipTypes` and `restrictedShipTypes`, plus boolean `nonDefaultShipRestrictions`. The dungeon must belong to the selected pilot's current unexpired offer/accepted mission; an optional gate is its catalog `fromObjectID`. |
| Mission objective dungeon `ownerID` / `shipRestrictions` | Known enemy faction and integer `1` for explicit hull/race restrictions, enabling the existing faction badge and restricted-ship preview. Unavailable optional metadata is omitted. |

The new preview operations read resident state under its existing owner. Catalog-generation caches share ship/race
inputs and immutable restriction results; catalog edits invalidate them. Ship previews reuse the same typed hull,
race and type-list checks as gate activation. A dungeon-wide list intersects every authored gate's admission,
including default restrictions on an otherwise unrestricted gate. This deliberately follows Eden's enforcement
when explicit and default gates are mixed. A dungeon with no authored gates has no hull exclusions. Fitted
equipment, keys, room-clear locks and current ship state remain separate activation checks.

Selection and known-agent validation apply to the added calls. Wrong dungeons/gates, other pilot identities,
invalid numeric representations, extra arguments and service keywords reject before publishing anything.
The router's `machoVersion` transport keyword remains accepted. Previews do not accept/complete missions, issue
cargo, pay rewards, close expired offers, start rooms, or send mission notifications. Existing conversation
actions retain the journal and `OnAgentMissionChange` flow, including earned storyline refreshes and private
offers. No schema, checkpoint format, Blue codec, Destiny format or client package changes are needed.

Career, epic-arc, Paragon, faction-warfare and locator-search gameplay is outside this browsing milestone.
Their catalog identities remain available; existing career-completion and epic-arc status/message placeholders
remain unchanged. The false epic-arc availability response does not add playable arcs. Stationless special-agent
spawning and travel to unmaterialized agent sites are not implemented here.

### References and evidence

[EVE University: The Agency](https://wiki.eveuniversity.org/The_Agency),
[Agent Finder](https://wiki.eveuniversity.org/Agent_Finder) and [agents](https://wiki.eveuniversity.org/Agent)
describe the category and filter boundaries. Wire contracts were checked against the pinned client rather than
inferred from current wiki descriptions. Nineteen inspected Agency providers/pieces, agents/agentUtil,
activeMissionController, epicArcSvc and dungeon-util modules match the original build archive byte-for-byte
(archive SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`).
Evidence and source-comparison output: `artifacts/agency-agents-missions/`.

The local evejs snapshot has no Git metadata. Comparison fingerprints:

| Source | SHA-256 |
| --- | --- |
| `server/src/services/agent/agentMgrService.js` | `34544351a7ad85567ba55a4626aa5db4304cbc10546466b547dbd271b3772c66` |
| `server/src/services/agent/epicArcStatusService.js` | `d9acab8ddfa7f940af34e4a44386614d3eb873b216d7836eb57ed340881c7cdb` |
| `server/src/services/dungeon/dungeonShipRestrictionResolver.js` | `f1219591f6f36e122fe47fef1e0fc610a6854b251cd248ef7ac1863a8e5421e6` |

Only contracts and behavior were compared; Eden's implementation uses its own typed rules, resident missions
and checkpoint lifecycle. No Carbon transport, serialization or simulation behavior was changed.

### Validation

**Automated validation.** The initial exact filter
`FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.AgentDirectoryServiceTests.DirectoryUsesNativeRowsetFieldsAndRequiresSelectedPilotWithoutAcceptingForgedFilters`
reproduced the incorrect locator column (31.36 s build, 7.37 s invocation), then passed after correction
(14.02 s build, 7.73 s invocation). The new security/distribution/mining card theory passed three cases
(11.56 s build, 20.39 s invocation), including native conversations, journal shapes, checkpoint reopening and
three warmed preview cycles with zero SQL commands/connections. Other new cases exercise availability rejection,
deadline boundaries without mutation, native session packets, earned storylines, ship-list/race exclusions,
mixed gate restrictions, immutable snapshots and catalog invalidation.

A broader development run was interrupted after existing failures. A clean `ad50bde4` worktree reproduced all
five selected baseline cases (11.13 s build, 11.67 s invocation): the two agent-info and two map-session cases
lacked a resident world, and the contact rollback case expected `SqliteException` instead of its EF wrapper.
The agent-info/map session fixtures now start the resident world; those four cases passed in the targeted
follow-up. `AgentDirectoryTests.FailedAgentRemovalRollsBackEarlierPlayerContactDeletionInTheSameBatch` remains
unchanged and is explicitly excluded from final focused validation. No full .NET suite was requested or run.

Final ordered root validation passed in **93.57 seconds**: tool restore, solution restore/build (zero
warnings/errors), **126 focused .NET cases** with no skips (57.10 s invocation), both Python policy suites
(8 catalog and 9 formatting cases), and formatting verification across 2,224 files with the 140-character limit.
Documentation encoding, newline, whitespace and three new index-anchor references passed separately, as did
`git diff --check`. The final filter used `FullyQualifiedName~` clauses for these classes, joined with `|`,
then excluded the single baseline contact failure above using `&FullyQualifiedName!=`:

```text
Eden.Protocol.Tests.Agents.AgencyAgentTests
Eden.Protocol.Tests.PilotSessions.AgentDirectoryServiceTests
Eden.Protocol.Tests.Agents.MissionProtocolTests
Eden.Protocol.Tests.Agents.AgentShowInfoTests
Eden.Protocol.Tests.Agents.MissionGateAccessTests
Eden.Protocol.Tests.Agents.AgentInformationRulesTests
Eden.Protocol.Tests.Agents.ResearchAgentTests
Eden.Protocol.Tests.Persistence.AgentDirectoryTests
Eden.Protocol.Tests.Maps.MapNavigationTests
```

The exact expression and per-step times are in `artifacts/agency-agents-missions/validation.json`;
final TRX: `artifacts/agency-agents-missions/final/agency.trx`. The clean-baseline reproduction is retained
as `artifacts/agency-agents-missions/baseline-failures.trx`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Inspect the Locator checkbox and faction/ship previews in Agent Finder; open a
supported agent's conversation and earned storyline card. Native rendering and input remain unverified.

## Bulwark mining reserves

Build **3662168** uses the zero-argument `dungeonInstanceCacheMgr.GetBulwarkMiningSiteCounts()` route. The client's
`BulwarkMiningSitesTracker` returns the collection to `MapFilterBulwarkMiningSites`, which reads an integer count keyed by
solar system. Eden returns positive counts for active or available reserves. Reading the map leaves unopened grids
unmaterialized. Observed reserves also appear in `GetOreAnomalyInstances` and share their IDs with the local scan tracker.

The four `MineOre` objective records in the pinned SDE supply **40** system IDs. The client `dungeons` records supply
the faction, localized name, entry offset, and **51** or **8** mineable asteroid placements per regular or small template.
The asteroid placements encode stock in the authored `radius` field. Eden converts stock to whole units and applies
the shared asteroid size calculation to the quantity and unit volume.

| Empire | Regular dungeon | Small dungeon | Ore type | Systems | SDE objective |
| --- | ---: | ---: | ---: | ---: | --- |
| Amarr | 14036 | 14245 | 92565 | 9 | `c306c2dc-815f-4bcc-bc06-dbeb6a840dca` |
| Caldari | 14039 | 14246 | 92566 | 11 | `664d153b-ec55-4cd6-bf3f-2ebda3d51b3d` |
| Gallente | 14040 | 14247 | 92567 | 11 | `46ab58a4-61fa-450a-97c1-64ded9971709` |
| Minmatar | 14041 | 14249 | 92568 | 9 | `3a0ba0d6-fe6a-474c-95f1-174319cbfd6b` |

Eden hosts one rotating reserve slot per listed system. The regular and small layouts alternate. A site expires after
three days or when the last deposit is mined. A replacement becomes available one hour after retirement, matching the
entry object's authored object respawn interval. The slot's depleted stock and replacement deadline survive a checkpoint.
Campaign-wide scoring and item traders are separate workflows. The published campaign described high-security Bulwarks,
the unique ores and map discovery. The EVE.js 261108.1 dungeon handler recognizes all eight templates and counts
sites by system. Its local `dungeonInstanceCacheMgrService.js` SHA-256 starts with `2936d2088722`.
[CCP Cradle of War expansion notes](https://www.eveonline.com/news/view/cradle-of-war-expansion-notes#limited-time-mining-anomalies) ·
[EVE University expansion record](https://wiki.eveuniversity.org/UniWiki:Patch_Notes/Cradle_of_War_Expansion_Notes_(24.01))

**Automated validation.** `AgencyTests.BulwarkReserveDepletionAndExpiryReachTheMapAndSurviveCheckpoint` passed in
7.54 seconds. It covers the native map and ore directory payloads, exact depletion and expiry boundaries, replacement
under a new scanner ID, checkpoint reopen, and a warm map read with zero SQL commands or connection opens.

## Dynamic bounty payouts and map output

| Request | Native reply |
| --- | --- |
| `dynamicBountyMgr.GetOutputForClientSolarSystem()` | `(output, active)` as a Python float and Boolean. Eden uses the selected pilot's current system. An ineligible system returns `(1.0, False)`. |
| `dynamicResourceCacheMgr.GetDBSMapData()` | A dictionary with numeric solar-system IDs and Python float multipliers for all eligible catalog systems. |
| `dynamicResourceCacheMgr.GetDynamicResourceSettings()` | The existing string-keyed settings dictionary includes the hosted dynamic bounty extrema, equilibrium, and period length. |

These reads require selection. They accept zero service arguments and retain the router's handling of `machoVersion`.
Eden enables the multiplier for known-space systems with true security below 0.45 and excludes Pochven and wormholes.
Systems begin at 100%. The hosted floor is 50%, the ceiling is 200%, and the first eligible award or ship loss starts a 24-hour period.
Current-system and map reads project elapsed periods against the resident state without altering saved windows.

Eligible NPC bounties use the current rate when earned. The wallet settlement records gross bounty pressure once with
the payout. Resident player-versus-player losses contribute the hull's existing insurance valuation when the killer
and victim are different accounts. Capsule, corvette and unpriced hull losses contribute no pressure. Pressure from one
period adjusts the following period. An idle period moves the multiplier a percentage point toward 100%.
The world commits pressure with the existing reward or combat transaction and checkpoints the system's period, accumulated
amounts and multiplier together. The adjusted bounty is the input to the wallet split when a system hosts an
[Encounter Surveillance System](#encounter-surveillance-system-main-bank).
The client memoizes the current-system response for 90 minutes and clears it on system changes. Eden does not broadcast
`OnSystemDynamicBountyStateChanged` for projected deadlines in this milestone.

### References and pinned-client evidence

The published system lowers bounty output as ratting pressure increases, raises it with PvP losses, and recovers idle
systems toward equilibrium. CCP subsequently expanded it to low security space and lowered the minimum to 50%.
EVE University's gameplay notes distinguish the adjustment from ESS bank operation.
[CCP system announcement](https://www.eveonline.com/news/view/concord-introduces-the-dynamic-bounty-system)
[CCP 18.12 patch notes](https://www.eveonline.com/ru/news/view/patch-notes-version-18-12)
[CCP 20.02 patch notes](https://www.eveonline.com/news/view/patch-notes-version-20-02)
[EVE University ratting](https://wiki.eveuniversity.org/NullSec_Ratting)
[EVE University ESS](https://wiki.eveuniversity.org/Encounter_Surveillance_System)

The local EVE.js package identifies itself as version `261130.2`. Eden uses its paid bounty and hull-value pressure
model, 100 million ISK softening term, and one- and two-percentage-point adjustments. The neutral baseline of 100%
preserves the original Eden payout in untouched systems.

| EVE.js source | SHA-256 |
| --- | --- |
| `server/src/services/dynamic/dynamicBountyPolicy.js` | `ccb1184728bdc99c6ea2dbdd080738f7e7df42097142f84672c92d2da0ca1d34` |
| `server/src/services/dynamic/dynamicBountyRuntime.js` | `33b8d300bad3c87788c30f7ebf45468aaaf5799ca44624a4256790c70d62835c` |

Static inspection used the original build `3662168` archive with SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
`DynamicResourceSvc.GetDynamicBountySettingForCurrentSystem` calls the zero-argument method at offset 43 and unpacks
both values. `MapFilterDynamicBounty._ConstructDataBySolarSystemID` and
`MapViewColorHandler.ColorStarsByDynamicBountyOutput` read the system-to-output dictionary. The map reads the minimum
and maximum from settings to calculate its color range.

| Decompressed archive entry | SHA-256 |
| --- | --- |
| `eve/client/script/ui/shared/dynamicResource/dynamicResourceSvc.pyj` | `e5991fc23de949fe5342456aaf86a3d907b33825831fe7be58eb39b84f20f42d` |
| `eve/client/script/ui/shared/mapView/filters/mapFilterDynamicBounty.pyj` | `f839f8617a4515531c894030305a62c3a607f598d67a95a52766e70c6a80ac76` |
| `eve/client/script/ui/shared/mapView/mapViewColorHandler.pyj` | `677c8cd5633a5a27c480ff27df2273ad42d3abe5655a6e476e51afa89b0070e0` |

### Validation

**Automated validation.** `FullyQualifiedName=Eden.Protocol.Tests.Combat.DynamicBountyTests.PaidBountiesProjectNativeOutputAcrossCheckpointAndIdlePeriods`
passed in 1.16 seconds in the shared focused run (24.87-second build, 21.72-second test invocation). It checks the
native tuple and map, selection and argument validation, paid NPC bounty pressure without double counting, qualified
PvP loss pressure, exact period and idle recovery, checkpoint reopen, and zero SQL commands and connection opens on
warmed reads.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Encounter Surveillance System main bank

Set `EDEN_ENABLE_ESS=1` to host main banks in claimable null security systems. The default server leaves the stock
ESS feature disabled. A hosted system has a warpable beacon, a nearby acceleration gate and an off-grid bank pocket.
Eden places the entrance beyond the system's static geometry and uses the bank and gate positions from mounted dungeon
`8872`. The gate uses allowlist `372`. The bank link uses list `231`, the selected pilot's active ship and a 10 km range.
Warping to coordinates inside the pocket routes the ship to the beacon. The bank's 75 km field prevents ordinary warp.
Other field effects such as module inhibition and boarding restrictions remain outside the hosted implementation.

Resident NPC bounty settlement credits the pilot with 60% of the adjusted amount. The remaining 40% funds the main
bank under the main-only setting or both banks when the [reserve bank is enabled](#encounter-surveillance-system-reserve-bank).
The first main contribution opens a 2 hour 45 minute window. Whole contributions are credited
to the contributing wallets at its deadline, including offline pilots. The resident transaction records journal entry
type `155`. Balances, contributor shares, the deadline and the most recent 50 successful thefts survive a checkpoint.
A main bank link must remain in range and on the same ship for six minutes. A link with a completion time before the
autopayment can exchange 80% of the bank for physical SCC encrypted bonds, rounded down to available denominations.
The settlement records theft history when the bonds fit in the linking ship's cargo. Bounties credited at or after
the link deadline remain in the next bank window. Interrupted links clear without touching escrow. A disconnect or
restart clears live links.

| Request | Native reply and behavior |
| --- | --- |
| `essMgr.GetDataForClientSolarSystem()` | A system dictionary with the bank and beacon IDs, funds, bounty multiplier, autopayment deadline, active main link and reserve fields. Outside hosted systems the reply is Python `None`. |
| `essMgr.AttemptLinkToMainBank()` and `essMgr.RequestMainBankUnlink()` | Python `None` on a successful request. The linking session receives native link, success or disconnect events and normal cargo updates. Sessions observing the bank receive `OnSystemESSDataChanged`. |
| `essMgr.GetMainBankTheftsForClientSolarSystem()` | Recent theft dictionaries with pilot, settled ISK-equivalent bond value, date and link ID. |
| `dynamicResourceCacheMgr.GetESSSystemDetails(solarSystemID)` | Dictionary with the main bank's current payment-window stage, reserve timing and total active link count. |
| `dynamicResourceCacheMgr.GetESSReserveBankKeys(solarSystemID)` | List of reserve key type IDs whose mounted localized item descriptions name the requested hosted system's region. The catalog's reserve key definitions supply valid 15- and 45-pulse keys. |
| `dynamicResourceCacheMgr.GetESSAgencyData()` | System-to-bank dictionary for funded or open banks, including adjusted bounty output, both balances and reserve status. |

### References and pinned-client evidence

The public ESS description documents the 40% bounty share, six-minute main link, 10 km link range, automatic payouts
and the field. CCP's patch notes document the regional reserve keys and their one-minute pulse cadence.
[EVE University ESS](https://wiki.eveuniversity.org/Encounter_Surveillance_System) ·
[CCP ESS update](https://www.eveonline.com/news/view/encounter-surveillance-system-update) ·
[CCP 19.06 patch notes](https://www.eveonline.com/news/view/patch-notes-version-19-06)

Static inspection used build `3662168` and the `dynamicResourceSvc.pyj` archive entry recorded above. The stock client
reads the current-system dictionary and cache detail fields, converts link timestamps from FILETIME, and handles
`OnESSMainBankLinkNotification`, `OnMainBankPlayerHackSuccess` and `OnMainBankPlayerLinkDisconnected`.
`dynamicresources/common/ess/const.pyj` supplies the link type list, range and native disconnect reasons. Mounted
`client/dungeons`, `client/typelist` and `client/types` supply gate geometry, hull admission and bond composition.
The client omits the reserve keys' server-side location lists. Mounted `client/essreservekeys` and region links in
`client/localization_fsd_en-us` item descriptions establish each key's item and region authority.

Local EVE.js version `261130.2` supplies a second reference for the result shapes and payment-window defaults. Eden
settles theft in the physical bonds described by the published ESS gameplay.

| EVE.js source under `server/src/services/dynamic/` | SHA-256 |
| --- | --- |
| `essMgrService.js` | `14794db6ccd5e7090237df7ce69dddddcf29f924a099d7b7ba867cd58a48195f` |
| `dynamicResourceCacheMgrService.js` | `dcd7e37adcd0c7bb4f6ded5b615c305cb3b35545c859e37a68a70cbe05472198` |
| `essSettlementRuntime.js` | `ffe091fdb4552accda386719919b91037b4dcd7584092ffa240b2b84cc7a8b51` |
| `essReserveKeyAuthority.json` | `f60e6499c6e9c180e43a7c784b8b978c514073784ea0adbc2061c08501d4763e` |

### Validation

**Automated validation.**
`FullyQualifiedName=Eden.Protocol.Tests.Combat.EssMainBankTests.BountyFundsMainBankAndNativeLinksCancelStealAndAutopayAcrossCheckpoint`
passed in 29.60 seconds (48.94-second build, 32.84-second test invocation). It covers the bounty split, native main
and reserve history replies, regional key data, gate eligibility, settlement at the exact deadline with a concurrent
bounty credit, transport disconnect after a system change, physical bond cargo, and restored autopayment after
checkpoint. A focused run of the dynamic bounty, bounty journal and Agency methods passed all 24 cases in 32 seconds.
The catalog setup checks passed 9 of 9 in 2.44 seconds.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Encounter Surveillance System reserve bank

Set both `EDEN_ENABLE_ESS=1` and `EDEN_ENABLE_ESS_RESERVE=1` on a resident host to enable reserve transfers. Reserve
funding receives 2.5% of the amount withheld for ESS, equivalent to 1% of adjusted NPC bounties before cent rounding.
The remainder funds the main bank. Each successful unlock consumes one matching regional reserve security key from
the selected pilot's active cargo hold. Keys open 15- or 45-pulse sessions. A funded bank accepts links from eligible
ships within 10 km. A pilot can hold one ESS link at a time across both banks.

Every minute, the eligible linked pilots share the pulse's budget. The budget follows the pinned lead and tail payout
formula and is capped by the actual reserve. Payments issue physical SCC encrypted bonds when the planned denominations
fit the ship's cargo hold. An unpaid share stays in reserve. The durable balance, pulse deadlines and latest 50 payment
records survive a checkpoint. Live links end when pilots disconnect, leave range, change ships or reach the end of the window. On
restart the reserve retains its original window and starts with no active links. Elapsed pulses without links spend no
funds and leave the next deadline aligned to the original window.

| Request | Native reply and behavior |
| --- | --- |
| `essMgr.RequestUnlockReserveBank(typeID)` | Consumes the matching key and returns Python `None` on success. The opening reaches active pilot sessions in that region as `OnReserveBankUnlock`. |
| `essMgr.AttemptLinkToReserveBank()` and `essMgr.RequestReserveBankUnlink()` | Return Python `None` on a successful request. Link and disconnect notifications follow the selected session. Pulse awards use native inventory changes, and full holds receive the native inventory-full notification. |
| `essMgr.IsClientLinkedToReserveBank()` | Native Boolean for the selected pilot's current ship and system on this session. |
| `essMgr.GetReserveBankTheftsForClientSolarSystem()` | Lists the bank's committed physical bond payments with pilot, value, date and link ID. The stock history dialog reads this beside main bank thefts. |

The opt-in feature consumes regular inventory keys. The live key discovery sites described by CCP are outside Eden's
hosted content. The mounted catalog supplies the eight key definitions, their allowed regions and their pulse counts.
The checked build has at least one matching regional key for each of the 2,712 claimable systems.

### References and pinned-client evidence

CCP describes the keyed region access, one-minute transfers and region-wide unlock signal. The release notes specify
physical bond sharing, 15- and 45-minute windows, and a single intrusion link per pilot.
[CCP Grand Heist](https://www.eveonline.com/news/view/the-grand-heist) ·
[CCP 19.06 patch notes](https://www.eveonline.com/news/view/patch-notes-version-19-06) ·
[EVE University ESS](https://wiki.eveuniversity.org/Encounter_Surveillance_System)

Build `3662168` `dynamicresources/common/ess/formulas.pyj` supplies the rising and falling pulse formula. The stock
`essSystemInfoContainer.pyj` derives the duration label from total pulses and divides the `reserveTimeChosen` tooltip
field by 60. `notifications/client/essNotificationAdapter.pyj` identifies the regional unlock and inventory-full event
shapes. Eden uses the policy from local EVE.js `261130.2` for the 97.5% main share of withheld bounty, 15 million ISK
maximum pulse payout, 1.5 window factor, quadratic lead and tail, and zero padding. Both server settlement and the
client-facing dynamic resource settings use those same values and the donor's time access factor of 3.

| EVE.js source under `server/src/services/dynamic/` | SHA-256 |
| --- | --- |
| `essReserveRuntime.js` | `814d6456a246f2549469734654c3d389792069d9e6c48ae8d825de7a763ad707` |
| `dynamicResourceState.js` | `371ae8d8e13838652819c1bee4b6d11171942ed7714af886beeb422e4032c750` |

### Validation

**Automated validation.**
`FullyQualifiedName=Eden.Protocol.Tests.Combat.EssMainBankTests.ReserveKeyOpensFundedWindowAndPulsesSettleOnlyCurrentLinksAcrossCheckpoint`
passed in 13.02 seconds alongside the main bank exact test (20.63-second build, 17.00-second test invocation). It
covers native key selection and consumption, authoritative displacement before unlock, exact shared payout deadlines,
disconnect, the checkpoint's remaining deadline and the next 45-pulse window. The earlier combined ESS, dynamic
bounty, journal and Agency run passed all 25 cases. Catalog setup checks passed 9 of 9.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Native Agency directories — November 10, 2026

The Agency now connects the pinned client's cosmic-signature and ice-field providers to Eden's saved sites.
The existing agent directory, combat-anomaly directory, static asteroid belts and planetary catalog remain their
respective sources. The client owns category layout, filters, distance ordering and route/warp buttons.

| Request | Native reply and behavior |
| --- | --- |
| `dungeonInstanceCacheMgr.GetSignatureInstances()` | System-to-integer-count dictionary for current saved combat, data/relic and gas signatures. Retired, expired and superseded generations are excluded. Pirate population settings suppress combat and hacking signatures, independently of gas. No signature identity or coordinates are revealed. |
| `GetIceBeltInstances()` | System-to-list dictionary of active saved ice fields, using native `util.KeyVal` records. Each record includes `siteID`, `instanceID`, scanner `targetID`, dungeon/name IDs, ice archetype, faction and tuple position. |
| `GetIceBeltsCount()` | One available field per admitted pinned ice system, including fields not yet materialized. A depleted field reports zero until its saved six-hour replacement deadline, then becomes available as an unknown field until the normal lifecycle materializes it. |
| `GetOreAnomalyInstances()`, `GetOreAnomaliesCount()`, `GetOreAnomaliesCountInRange()`, `GetBulwarkMiningSiteCounts()` | Returned empty dictionaries on November 10. See [sovereignty ore discovery](#sovereignty-ore-discovery) and [Bulwark mining reserves](#bulwark-mining-reserves) for subsequent support. |
| `GetFactionWarfareInstances()`, `GetFactionWarfareBattlefieldInstances()`, `GetHomefrontSiteInstances()`, `GetPirateInsurgencyInstances()`, `GetPirateInsurgencyIceHeistInstances()`, `GetTriglavianSiteInstances()` | Empty dictionaries for activities without authoritative shared sites in Eden. |
| `custom_agency_provider.get_content_data()` | Empty Python list; no custom campaigns or pirate strongholds are advertised. |
| `map.GetIncursionGlobalReport()` | Empty Python list; no active incursion simulation. |
| `map.GetSystemsInIncursions()` | Empty native rowset with `locationID`, `sceneType`, `templateNameID`. |
| `dynamicResourceCacheMgr.GetESSAgencyData()` | Funded bank data when the [ESS main bank is enabled](#encounter-surveillance-system-main-bank). |
| `GetDynamicResourceSettings()` | Native settings for ESS filters and [dynamic bounty output](#dynamic-bounty-payouts-and-map-output). |
| `GetDBSMapData()` | Catalog system IDs and the [hosted dynamic bounty multiplier](#dynamic-bounty-payouts-and-map-output). |

All requests above require a selected pilot and zero service arguments. Forged positional filters and service
keywords fail before reading the directory; the router continues to strip its native `machoVersion` transport
keyword. Unknown methods remain unsupported. Combat-directory requests now apply the same validation, and unrelated
dungeon requests no longer accidentally run the current-system combat-population path.

The new World reader holds the existing world owner and movement gate while taking its snapshot. It reads saved
site generations and never generates sites, advances encounters, writes deadlines or loads the full universe.
Ice eligibility is cached by catalog generation and uses the same admitted system, anchor and deposit criteria as
the ice lifecycle. Saved depletion and signature expiry are checked against the supplied clock on every read.
Remote signature counts cover materialized systems; they do not estimate unexplored systems. Existing combat
directory materialization semantics are unchanged. No database schema or client package changes are needed.

### References and pinned-client evidence

[EVE University: The Agency](https://wiki.eveuniversity.org/The_Agency) describes the category, discovery and filter
behavior; its gameplay descriptions are reconciled with build 3662168 rather than copied as wire contracts.

The local `F:/Git Repos/evejs` snapshot has no Git metadata, so source SHA-256 fingerprints identify the inspected
revision. The reference supplied collection shapes and known-versus-unknown discovery behavior; Eden's existing
gameplay and saved sites remain authoritative. No Blue codec or Destiny engine behavior changed.

| evejs source | SHA-256 |
| --- | --- |
| `server/src/services/dungeon/dungeonInstanceCacheMgrService.js` | `2936d208872223b0c0dc5ad5a8437937c24f89953a5c8e67cfa013fab0bf887f` |
| `server/src/services/agency/customAgencyProviderService.js` | `b5bfc5f58a12312ade215bb61d0ce4efd8b793fdfb71f8695b94b0f9e52c2eea` |
| `server/src/services/incursion/incursionPayloads.js` | `00cc56e094cb86f98d2a9d2f76b337b848ac9c2696d068d332368d2174b2aaac` |
| `server/src/services/dynamic/dynamicResourceState.js` | `b0a343317499b1a32cc30d7a722afe836965951d2165e720b759dc2202caefb6` |

Static bytecode inspection used the staged build's Agency modules, all **359** of which were compared byte-for-byte
with the original pinned archive (`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`).
`ContentProviderSignatures._GetAllDungeonInstances` expands remote integer counts into unknown entries, then uses
the current sensor-suite signatures locally. `evedungeons/client/anomalyTracker.pyj` calls separate instance and
unknown-count RPCs for ice and ore. `IceBeltSystemContentPiece.ConstructIceBeltContentPiece` requires `siteID`, and
`IceBeltContentPiece._ExecutePrimaryFunction` forwards `targetID` to the existing scanner warp route. This is static
inspection, with no live-client observations in this milestone.

### Validation

**Automated validation.** The exact development filter
`FullyQualifiedName~Eden.Protocol.Tests.Exploration.AgencyTests.IceDiscoveryKeepsUnknownFieldsSeparateAndTracksDepletionReplacementAndReopen`
passed one case (19.36-second build, 25.28-second test invocation). The expanded development filter
`FullyQualifiedName~Eden.Protocol.Tests.Exploration.AgencyTests` passed all 21 cases (4.11-second build,
38.29-second test invocation). Coverage includes simulated-router selection and argument rejection, native
collection and ice-entry fields, undiscovered availability, depletion boundary, replacement and database reopen,
signature families, expiry, retired generations, population settings and unchanged saved row counts.
The ESS filter-settings correction then passed the exact
`FullyQualifiedName~Eden.Protocol.Tests.Exploration.AgencyTests.ProvidersRequireSelectionRejectForgedFiltersAndPreserveNativeCollections`
filter (21 cases; 9.09-second build and 14.78-second test invocation).

Final root validation passed tool restore, solution restore, solution build with zero warnings/errors, **95 focused
.NET cases** (48.97-second test invocation), the catalog policy suite (8 cases; 0.643 seconds), formatting policy
suite (9 cases; 0.015 seconds), and formatting verification (1,585 files, maximum 140 characters). The ordered
sequence took **79.25 seconds**. The separate documentation check passed four UTF-8 files and five local
links/anchors; diff checks passed. The full .NET suite was not requested or run.

The final filter combined
`FullyQualifiedName~Eden.Protocol.Tests.Exploration.AgencyTests|FullyQualifiedName~Eden.Protocol.Tests.Exploration.CombatAnomalyWorldTests|FullyQualifiedName~Eden.Protocol.Tests.Exploration.ProbeScanningTests|FullyQualifiedName~Eden.Protocol.Tests.Mining.IceMiningTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.AgentDirectoryServiceTests`.
Final TRX: `artifacts/feature-tests/results/agency-final/agency.trx`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open Agency categories while docked and in space; inspect known/unknown ice cards
and the existing scanner warp action; compare current-system signatures with the probe scanner. Native rendering,
input and filter/warp interactions remain unverified.

## Warpath security mission season

`EDEN_WARPATH_START` enables the Capsuleer Day XXIII Empire Security Missions track at 11:00 UTC on a chosen
`yyyy-MM-dd` date. The 33-day calendar follows the original April 30 to June 2, 2026 event, including the final
week's reward-track extension from 1,000 to 1,500 points. The season ID identifies the hosted track. Character
challenge instances and claimed rewards are scoped to the configured run.

Build 3662168's `client/challenges` rows 3483–3488 supply the six tiers' mission counts, point values, faction
conditions, labels, and rewards. The final tier repeats. Only committed security dungeon mission turn-ins for
the four empire factions count. Mission completion and challenge progress share the resident transaction. Each
claim settles the next challenge and earned points with the account reward token. Replays leave both ledgers
unchanged. The published milestone thresholds drive separate one-time goal claims, including the release-week
extension. The pinned catalog names the original Glamourex crate item 93781 as expired.
[CCP Warpath announcement](https://www.eveonline.com/news/view/capsuleer-day-xxiii-warpath-is-here) ·
[CCP Warpath extension](https://www.eveonline.com/news/view/capsuleer-day-xxiii-intensifies) ·
[EVE University Capsuleer Day XXIII](https://wiki.eveuniversity.org/Capsuleer_Day_XXIII#Agency_Campaign)

`seasons/client/seasonservice.pyj` reads the selected character's season, active challenges and milestone goals.
Challenge rows use the `seasons.common.challenge.Challenge` new-style class and integer IDs. Its progress,
reward-ready, point and challenge-replacement notices refresh the client. An active task has no individual expiry
because its mounted template specifies zero expiration minutes. Challenge and goal claims close at the season end.
EVE.js 261130.2 comparison uses `seasonManagerService.js` (`9544e76a2615`), `warpathMissionCatalog.js` (`371aabc31a1a`),
`warpathMissionPayloads.js` (`3117092d5df2`), and `warpathMissionRuntime.js` (`3ed5d2b62078`).

The hosted event covers the Empire Security Missions chain. The other historical Warpath activity chains,
Quartermaster traders, multiple-season selection, and loot table lookup remain open.

**Automated validation.** `WarpathChallengeTests.EligibleMissionTurnInsAdvanceNativeWarpathAndClaimRewardsOnceAcrossCheckpoint`
passed after a 32.37-second build and a 24.35-second test invocation. It covers five eligible turn-ins, early and replay
claim rejection, native replies and notifications, checkpoint recovery, physical reward delivery, and the extension and
closing boundaries. The runtime catalog policy suite passed all nine cases.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open the active Warpath card, turn in an eligible security mission and claim an earned tier.

### Warpath presentation reload

An operator can set `EDEN_WARPATH_PRESENTATION` to a UTF-8 JSON file in a trusted local directory. The file is optional
and requires a configured `EDEN_WARPATH_START` and a resident world. Each entry identifies one of the six mounted
Warpath challenge types (3483–3488) and overrides one or more positive client localization message IDs. Omitted
fields use the pinned challenge's own IDs. The operator supplies message IDs present in the deployed client localization.
The maximum file size is 4 KiB. An empty array restores the catalog presentation.

```json
[
  { "typeId": 3483, "nameId": 1042656, "descriptionId": 1042658, "progressId": 1042657 }
]
```

Place a complete replacement file at the configured path before using **QA → Scope Network → Reload FSD Seasons**
in the Insider menu. The pinned `eve/devtools/script/insider.pyj:1529–1532` calls `seasonManager.reload_fsd_data()`
with no arguments. The menu itself requires the QA role, and the Eden operation requires a selected Programmer.
Malformed contents, duplicate or unknown task IDs, and nonpositive message IDs leave the active generation intact.
A valid refresh returns Python `None`. Eden publishes
the new descriptors together and notifies active Warpath observers through `OnSeasonsFsdDataChanged()` when the
presentation changes. The client clears its challenge cache and fetches progress at `seasons/client/seasonservice.pyj:99–102`.
The immutable catalog still defines challenge order, thresholds, faction eligibility, points, and rewards. The resident
world still owns earned progress, claim state, and delivery across checkpoints.

EVE.js 261130.2 `seasonManagerService.js` (`9544e76a2615`) has the same method name but returns `false`. The mounted
`client/seasonselection` root supplies screen labels and art. Eden hosts a single season. The only mounted crate row
for a Warpath goal, `client/crates` 1266 for the expired type 93781, has no fixed contents. The pinned
`monolith_task_tracker/client/eventHandler.pyj` emits client interaction events, while this Warpath track consumes
committed security mission completion. [Warpath enrollment](#warpath-enrollment) records the follow-up selection support.

**Automated validation.** The exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Agents.WarpathChallengeTests.ProgrammerReloadsOnlyHostedWarpathPresentationAndPreservesProgressAcrossCheckpoint`
passed one case on verified baseline `6bffcd16` with the Warpath changes applied (19.23-second build and
20.36-second test invocation). It covers the selection and role gates, malformed and oversized replacements,
wire read and invalidation, duplicate reload, catalog fallback, and checkpoint recovery for earned progress.
The dependent `WarpathChallengeTests`, `MissionBonusTests`, `LocalizationTextTests`, and `RedemptionServiceTests`
filter passed 19 cases (1.26-second build and 42.68-second test invocation). Catalog policy, CSharpier, and the
140-character line-width check passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** With the host option enabled, reload a changed label as Programmer and reopen the active
Warpath card to verify the localization.

### Warpath enrollment

Set `EDEN_WARPATH_REQUIRE_ENROLLMENT=1` alongside `EDEN_WARPATH_START` to let each pilot choose when to join the hosted Warpath
track. During an active season, a pilot without a saved enrollment receives one Warpath card in the native selection list.
Confirming the card calls `seasonManager.select_season(seasonID)` and opens the ordinary Warpath progress page. Eligible security
mission completions count from that choice onward. Saved progress from the same scheduled track also establishes enrollment.
The operation returns Python None and publishes `OnSeasonSelected(characterID, seasonData, characterProgress)` when enrollment
commits. Repeating the choice preserves the pilot's current challenge and earned rewards. The offer closes at the season deadline.

Build **3662168** `seasons/client/seasonservice.pyj` (`917dff725344`) uses the reply type to distinguish a selection list from
an active season. `contentPageSeasons.pyj` (`960f7143b879`) constructs one card per returned entry and sends the chosen ID when
confirmed. EVE.js **261130.2** `seasonManagerService.js` (`9544e76a2615`) corroborates the native arguments and notification on
its Campaign Trail selection. Eden uses its existing Warpath security mission schedule and the same resident progress records.
[CCP Warpath event overview](https://www.eveonline.com/news/view/capsuleer-day-xxiii-intensifies)

**Automated validation.** `WarpathChallengeTests.NativeSeasonSelectionEnrollsInHostedWarpathAndPreservesEarnedProgress`
passed in **17.25 seconds** after a **20.05-second** build. It verifies the selection screen shape, the native notification, mission
progress before and after enrollment, replay, checkpoint recovery, and the closing boundary. The related `WarpathChallengeTests`,
`MissionBonusTests`, `LocalizationTextTests`, and `RedemptionServiceTests` filter passed **20/20** in **37.49 seconds** after a
**6.58-second** build. The related report is
`artifacts/warpath-enrollment-source-p19/source/artifacts/feature-tests/results/6a0dc1b9b2994c0886f5d7bc592360e0/tests.trx`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

### Warpath landmark observation

Set `EDEN_WARPATH_OBSERVE_LANDMARK=1` alongside `EDEN_WARPATH_START` to offer a zero-reward observation in the hosted Warpath.
Pilots can warp to the Abagawa gate in Saisio and use **Look At** on the Journey of Katia Sae Memorial. The observation sits beside
the security-mission challenge and uses the season's existing enrollment and deadline. Its progress commits once for that pilot and
season. Completion sends `OnChallengeProgressUpdate(challengeID, 1)` and `OnChallengeCompleted(challengeID)`. The observation card
uses the client's localized landmark name and camera action label, with zero points, zero ISK and no item reward.

Build **3662168** `monolith_task_tracker/client/eventHandler.pyj:112–120,296–306` receives a local camera target item ID and sends
`seasonManager.process_client_event('client_lookAtObject', extra_data={'typeID': typeID}, amount=1)`. The season card advertises
that event in `tracked_event_types`. The handler checks the selected ship's scene and uses its current resident position to confirm
the registered memorial contact within 150 km before recording the visit. The report expresses a client camera action, and the
server independently verifies the physical visit. Build **3662168** `seasons/client/seasonservice.pyj:362–375` consumes completion
and progress. EVE.js **261130.2** `seasonManagerService.js:292–301` accepts the same report parameters. Its fallback can use
the reported amount to advance a generic challenge.

Mounted `client/dungeons[8538]` room 27079 supplies statue object 1066639, type 52203 and its room-relative position. Eden applies
that position relative to mounted Saisio gate 50002751 as the hosted placement. Stock travel records locate the memorial near the
same Abagawa gate. [CCP's memorial entry](https://www.eveonline.com/news/view/17-must-see-locations-in-eve-online)
[EVE University's Saisio visit](https://wiki.eveuniversity.org/Archive:Salute_to_Katia_Sae)

**Automated validation.** `WarpathChallengeTests.NativeCameraReportCompletesOnlyAnEnrolledPhysicalLandmarkVisitAcrossCheckpoint`
passed **1/1** after a **34.65-second** build and a **15.20-second** test invocation. It covers the native option and challenge
payloads, enrollment, malformed reports, wrong target, range and ship motion, reward isolation, notices and checkpoint recovery.
The exact report is `artifacts/feature-tests/results/9a0a7ec5e5ee4eff8cb407d6d3bcf2f0/tests.trx`. The related `WarpathChallengeTests`,
`WarpathLandmarkCatalogTests`, `MissionBonusTests`, `LocalizationTextTests`, and `RedemptionServiceTests` filter passed **22/22**
after an **18.15-second** build and a **33.21-second** test invocation. The related report is
`artifacts/feature-tests/results/460bf3332266458eaba67d3e50431e42/tests.trx`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open the Warpath card with the host option enabled, warp to Saisio's Abagawa gate and use **Look At**
on the memorial. Verify the observation clears while the security mission challenge stays on the card.
