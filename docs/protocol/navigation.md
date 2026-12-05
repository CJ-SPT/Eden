# Navigation and travel

[Documentation](../README.md) / [Protocol index](../protocol.md)

Maps, bookmarks, undocking, warp, gates, orbiting and ship collisions.

These records preserve milestone evidence and historical observations. Dates, schema versions, test results and live acceptance apply to the recorded change; they do not establish acceptance of later changes.

## Contents

- [Probe Scanner anomaly bookmarks and autopilot gate retry](#probe-scanner-anomaly-bookmarks-and-autopilot-gate-retry)
- [Exordium rookie shipcaster travel](#exordium-rookie-shipcaster-travel)
- [Current vacant hull positions for movement and cloaking](#current-vacant-hull-positions-for-movement-and-cloaking)
- [Vacant hull collisions](#vacant-hull-collisions)
- [Triglavian and EDENCOM victory systems](#triglavian-and-edencom-victory-systems)
- [DED Agents Report](#ded-agents-report)
- [DED Deadspace Report](#ded-deadspace-report)
- [Corporation Asset Safety map](#corporation-asset-safety-map)
- [Keyboard steering](#keyboard-steering)
- [Native solar-system faction read](#native-solar-system-faction-read)
- [Personal agent and corporation map filters](#personal-agent-and-corporation-map-filters)
- [Hosted solar-system security changes](#hosted-solar-system-security-changes)
- [Fleet boosts during same-system translocation](#fleet-boosts-during-same-system-translocation)
- [Cynosural cycles and travel restrictions](#cynosural-cycles-and-travel-restrictions)
- [Space position diagnostics](#space-position-diagnostics)
- [Native ballpark relativity](#native-ballpark-relativity)
- [Peer gate and cloak history](#peer-gate-and-cloak-history)
- [Peer movement history](#peer-movement-history)
- [Peer positions in the overview](#peer-positions-in-the-overview)
- [Peer warp and target locks](#peer-warp-and-target-locks)
- [Focused interdiction at NPC stargates](#focused-interdiction-at-npc-stargates)
- [Personal map visit history](#personal-map-visit-history)
- [Faction Warfare map kills](#faction-warfare-map-kills)
- [Subcapital Micro Jump Field Generator](#subcapital-micro-jump-field-generator)
- [Insider QA tab, November 21, 2026](#insider-qa-tab-november-21-2026)
- [Gate-arrival cloak, November 17, 2026](#gate-arrival-cloak-november-17-2026)
- [Distant warping ships in the overview, November 17, 2026](#distant-warping-ships-in-the-overview-november-17-2026)
- [Travel configuration, November 15, 2026](#travel-configuration-november-15-2026)
- [Stargate handoff timing, November 14, 2026](#stargate-handoff-timing-november-14-2026)
- [Shared bookmark folders and access lists, November 11, 2026](#shared-bookmark-folders-and-access-lists--november-11-2026)
- [Shared bookmark move notifications](#shared-bookmark-move-notifications)

- [Dynamic and scan-result bookmarks, November 11, 2026](#dynamic-and-scan-result-bookmarks--november-11-2026)

- [Aligning and native autopilot, November 11, 2026](#aligning-and-native-autopilot-november-11-2026)

- [Cloaking and standard micro-jump drives, November 9, 2026](#cloaking-and-standard-micro-jump-drives-november-9-2026)
- [Mobile Observatory and cloak stabilization](#mobile-observatory-and-cloak-stabilization)

- [Native map navigation support, November 9, 2026](#native-map-navigation-support-november-9-2026)

- [Insider tools and reward destinations, November 9, 2026](#insider-tools-and-reward-destinations-november-9-2026)

- [Native Type Browser item creation, November 8, 2026](#native-type-browser-item-creation-november-8-2026)

- [Runtime TR destinations, November 8, 2026](#runtime-tr-destinations-november-8-2026)
- [Direct station-to-space TR, November 8, 2026](#direct-station-to-space-tr-november-8-2026)
- [Station-origin TR camera sequencing, November 8, 2026](#station-origin-tr-camera-sequencing-november-8-2026)
- [Sovereignty nullsec cyno-jammer state, November 8, 2026](#sovereignty-nullsec-cyno-jammer-state-november-8-2026)
- [Sovereignty information tab, November 8, 2026](#sovereignty-information-tab-november-8-2026)
- [Null-security system information, November 8, 2026](#null-security-system-information-november-8-2026)
- [NPC visibility after same-system GM translocation](#npc-visibility-after-same-system-gm-translocation)
- [NPC spawn and translocation follow-up](#npc-spawn-and-translocation-follow-up)
- [Developer translocation](#developer-translocation)
- [Map home station row](#map-home-station-row)
- [Native map startup](#native-map-startup)
- [Catalog station directory](#catalog-station-directory)
- [Player warp and undock variance](#player-warp-and-undock-variance)
- [Station exit lanes and collision response](#station-exit-lanes-and-collision-response)
- [Stargate and fixed scenery collision geometry](#stargate-and-fixed-scenery-collision-geometry)
- [Personal bookmarks and saved-location warp](#personal-bookmarks-and-saved-location-warp)
- [Bookmark approach](#bookmark-approach)
- [Bookmark warp personal fleet flag](#bookmark-warp-personal-fleet-flag)
- [Within-system warp and braking, November 2, 2026](#within-system-warp-and-braking-november-2-2026)
- [Shared flight ticks and celestial warp-ins, November 2, 2026](#shared-flight-ticks-and-celestial-warp-ins-november-2-2026)
- [Stargate travel, November 2, 2026](#stargate-travel-november-2-2026)
- [Native player Orbit and moving navigation targets](#native-player-orbit-and-moving-navigation-targets)
- [Shared ship motion and collision correction](#shared-ship-motion-and-collision-correction)

## Probe Scanner anomaly bookmarks and autopilot gate retry

Build **3662168** `BookmarkSvc.ACLBookmarkScanResult` calls
`SensorSuiteService.GetPositionalSiteItemIDFromTargetID` and, for a positional result, passes its site ID through
`ACLBookmarkLocation` to the bound park's `BookmarkLocation` method. The call sites are at offsets 12 and 45 in
`ACLBookmarkScanResult` and 195 in `ACLBookmarkLocation`. `sensorSuiteService.pyj` returns the matching anomaly's
`siteID` at offset 55. Eden now resolves the scanner's positional anomaly IDs against the same current system
and pilot view used to publish `OnSignalTrackerFullState`. It saves the authoritative coordinates and returns the
normal eight-value bookmark tuple. The bookmark stays usable as a coordinate after the anomaly despawns. The
`BookmarkScanResult` path still checks the pilot's completed probe result before saving a cosmic signature.

In `autopilot.pyj`, `AutoPilot._HandleJumpUserErrors` matches `NotCloseEnoughToJump` at offsets 102–114.
Offsets 138–203 then restore full throttle and follow the same destination gate. A valid gate jump outside activation
range now returns that native user error, allowing the stock client to resume the approach.

REA 6.10.1 extracted the pinned modules from archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368` under evidence IDs
`ev_f050d2660edd754990aa3f69c9da1853cb10947535c4ef72186bf8e93355e814` and
`ev_6f85aa34448ad1b57941edbda0e5998a91c9153bd3bbc4a1a37baf2d1b4e169d`.
The selected compressed members have SHA-256 prefixes `9d7c6e3a93be` (`bookmarkSvc.pyj`), `081fbcb13abd`
(`sensorSuiteService.pyj`) and `d14d26b5d7cf` (`autopilot.pyj`). The call and error branches were confirmed by inert
Python 2.7 bytecode disassembly. EVE.js 261130.2 `beyonceService.js` at SHA-256 prefix `37c8064f988d` independently
handles positional anomaly bookmarks and reports a user-facing gate range error. The pinned client supplies the error key.
[EVE University bookmarks](https://wiki.eveuniversity.org/Bookmark) · [EVE University autopilot](https://wiki.eveuniversity.org/Autopilot)

**Automated validation.** `NativePositionalAnomalyCanBeSavedFromTheProbeScannerBeforeWarp` passed in a six-case batch of
exact method filters (11.40 seconds of test time). It takes the site ID from the encoded scanner notification, bookmarks
it from outside the grid, and initiates a warp to the saved coordinates.
`AutopilotWarpApproachJumpReturnAndDockUseConfiguredGateRangeAndPersist` passed all three parameter cases in a five-case
batch of exact method filters (12.43 seconds of test time). It checks the error key and its empty parameter dictionary,
then completes the approach and jump. `GateJumpUsesPairedGatesAndRestoresTheDestinationAfterRestart` passed in the same
batch and covers gate pairing and restart behavior.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Save a public anomaly from the Probe Scanner before visiting it and warp to the saved location.

## Exordium rookie shipcaster travel

The launcher service exposes `starterShipcasterTravelMgr.CanCharacterJump()` and
`CmdJumpThroughStarterShipcaster(launcherID)`. Build 3662168 `shipcasterSvc.pyj` uses an empty eligibility request and
sends the launcher ID through the native `jump` session-change path. Eden derives the destination from the server's
catalog route and checks active ship custody, the source system, the 5,000 m surface range and travel restrictions.

| Launcher | Source | Destination | Catalog station |
| --- | --- | --- | ---: |
| Imperial Rookie Shipcaster (93968) | Ichorah (30100084) | Mehatoor (30002974) | 60015185 |
| State Rookie Shipcaster (93980) | Tatrys (30100070) | Onnamon (30045324) | 60015184 |
| Federation Rookie Shipcaster (93984) | Mondaekus (30100063) | Intaki (30003788) | 60015180 |
| Republic Rookie Shipcaster (94018) | Dettisolin (30100077) | Amo (30002055) | 60015186 |

Source systems come from CCP's expansion notes. The pinned `client/spacecomponentsbytype` rows supply `destinationID`
and `landingPadID`. Eden places each launcher near a catalog body in its source system and uses the destination
station's exterior for arrival. A pilot with an unused departure may use any of the four launchers.
The available references describe the retail onboarding requirement without exposing its server-side eligibility rule.
EVE.js 261130.2 `starterShipcasterTravelMgrService.js` (SHA-256 prefix `faf0330229f6`) confirms the two dispatch shapes.
[CCP expansion notes](https://www.eveonline.com/news/view/cradle-of-war-expansion-notes) ·
[EVE University Exordium](https://wiki.eveuniversity.org/Exordium) · [Pinned MachoNet routes](../client-routes/README.md)

World version **284** adds the one-use pilot record. Navigation publishes the existing Shipcaster departure effect.
The resident transfer commits the used marker with the ship's new position, gate cloak, probe recovery and jump
statistics. Failed approaches and aborted departures consume no use. Checkpoints retain both the transfer and the marker.

## Current vacant hull positions for movement and cloaking

Approach, Keep at Range, and Orbit now use the current position of a known vacant hull, including
between scene refreshes. The server resolves the visible hull by ID and samples its motion at the command.
The same lookup supplies targeting. World applies the 2 km surface rule to current hull positions when
activating a cloak. An active cloak drops when a vacant hull drifts into that range, including when
another pilot ejects between peer refreshes. Boarding contacts, target lookups, and ongoing cloak checks
share the resident snapshot of saved motion anchors and sample it at the current time.

Build **3662168** `celestialCheckers.py:516,914,1141` (`790de9513e6a`) offers movement actions on a local ship
ball. `movementFunctions.py:208–303` (`3f4d5b5d1ed3`) passes the ball ID and requested range through
`CmdFollowBall` or `CmdOrbit`. `appConst.py:1476` (`b424150a6925`) gives the 2 km cloak distance.
EVE.js **261108.1** `scene/cloaking.js:609–685,783–836` (`8c30f4703494`) and
`scene/modules.js:1287–1318` (`9dece322a041`) use current entity surface distance for activation and
decloaking. The keyed read samples the same motion used by the scene and by boarding.
[Carbon Destiny follow and orbit](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp) ·
[CCP on proximity decloaking](https://www.eveonline.com/news/view/bugs-at-the-gates) ·
[EVE University cloaking](https://wiki.eveuniversity.org/Cloaking)

**Automated validation.** The exact `Test-Feature.ps1` filter passed six cases in 36.55 seconds after a
32.06-second build. `KeepAtRangeUsesTheCurrentVacantHullPositionBeforeSceneRefresh` checks the native
`CmdFollowBall` heading with either observer refresh order. `CloakActivationUsesCurrentVacantHullPosition`
tests crossing the 2 km rule in both directions. `DriftingVacantHullForcesNativeDecloakBetweenPeerRefreshes`
checks the paid cloak ends and the client receives its uncloak command for an existing vacancy and for an
ejection after cloak activation. Warm target lookups and proximity checks used zero SQL commands, zero
connections, and zero fitting calculations.

The solution built in 0.95 seconds with zero warnings or errors. The affected filter passed all 105 cases in
88.47 seconds. It selected `Flight.VacantHullNavigationTests`, `Flight.OrbitTests`, `Flight.ShipCollisionTests`,
`Propulsion.SpatialModule`, `Targeting.TargetingTests`, `Persistence.SpaceBoardingTests`,
`PilotSessions.SpaceBoardingTests`, and the warmed directional drift case. Both Python suites, the catalog
access policy, scoped formatting and line-width checks passed. The root `Format.ps1 -Check` flagged six
ignored NuGet XML files under `.artifacts`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Use Keep at Range on a coasting vacant hull as it crosses the requested range.
With another cloaked ship, verify decloaking as the hull crosses the 2 km surface boundary.

## Vacant hull collisions

An ejected hull stays boardable while its free, massive ball takes part in the same swept collision step as a
piloted hull. The server resolves both sides of a bump with their own radii, masses and inertia. Vacant hulls also
interact with solid scenery during those ticks. Boarding range and the new pilot's position and velocity use the
resulting hull motion.

The shared system tick computes collisions once for all observers. A collision saves a new coast position, velocity
and time together under the resident owner. Free drift between collisions needs no saved position update. A returning
observer or boarding pilot samples the latest coast from that saved state, including after a checkpoint and restart.
Observers already on grid retain Destiny's collision prediction. A fresh ball carries its current coordinates and velocity.
During vacancy, Eden discards delayed movement from the hull's former pilot.

Build **3662168** `celestialCheckers.py:559–575` (`790de9513e6a`) uses interactivity to offer Board, and
`michelle.py:484–522` (`7c12610fce53`) queues stamped Destiny updates. Carbon `Ball_Blue.cpp:63–101` stores the
free, massive and interactive flags independently. `Ballpark.cpp:1342–1347` applies vertical damping before normal
STOP drag, and `Ballpark.cpp:2894–2922` resolves initially coincident free balls. Eden preserves the ejected
capsule's initial position and lets the collision step resolve overlap. [Carbon ball flags](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ball_Blue.cpp#L63-L101) ·
[Carbon STOP evolution](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp#L1342-L1347) ·
[Carbon initial overlap](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp#L2894-L2922)

EVE.js **261108.1** `presentation.js:377–399` (`b65530e20944`) records the native vacancy update order from a live
capture. Its `transitions.js:3066–3069` (`89ae36918b01`) places the capsule at the old hull. EVE.js temporarily
disables massive player balls in `ballEncoding.js:60–64` (`7a5aee64e1ac`), so Eden uses Carbon's collision rules.
[CCP ship bumping](https://support.eveonline.com/hc/en-us/articles/360021692219-Ship-Bumping) ·
[CCP boarding and ejecting](https://support.eveonline.com/hc/en-us/articles/5166514480796-Boarding-and-Ejecting) ·
[EVE University piloting techniques](https://wiki.eveuniversity.org/Bumping)

**Automated validation.** The exact `FullyQualifiedName=` filter passed seven cases in 29.87 seconds after a
26.18-second build. It selected `VacantDriftAndCollisionSweepUseTheNativeStopStep`,
`SharedMotionUsesOriginalTickTimesDuringCatchUpAndRetainsNpcWallTime`,
`VacantHullBumpsStayInNativePredictionAndAppearInFreshState`, and
`PilotedShipBumpsVacantHullAndBoardingUsesCheckpointedMotion`. The last case covers both World motion paths,
an uncheckpointed movement update from the former pilot, the replacement capsule's separate position and a
reopened hull that boards with its post-impact motion. The solution build took 34.20 seconds with no warnings or errors.

The affected filter ran 179 cases in 130.42 seconds. It passed 176 and reproduced three existing SQL budget
failures in `MotionProjectionTests.TransactionProjectsMovingTrafficInBoundedBatchesAndCheckpointsLatestPositions`.
An isolated exact run on baseline `e05f09e1` reproduced all three in 11.86 seconds. Both revisions issued 4, 7
and 19 total commands for 1, 512 and 2,048 moving hulls respectively. The projection itself used 1, 4 and 16
commands, with two connections and zero fitting rebuilds at each transaction boundary on both revisions.
The affected filter combined `FullyQualifiedName~Eden.Protocol.Tests.<namespace>.<suffix>` selections.

- `Flight` included `FlightBoundaryTests`, `ShipCollisionTests`, `CollisionIndexTests` and `AutoNavigationTests`.
- `Combat` included `NpcContactMotionTests`, `SessionPerformanceTests`, `NpcCombatTests`, `NpcMissileTests` and `PilotTurretTests`.
- `Persistence` included `SpaceBoardingTests`, `MotionProjectionTests`, `RetiredShipMotionTests` and `ShipStorageTests`.
- `PilotSessions` included `SpaceBoardingTests`.

Both Python policy suites passed (8 catalog and 9 formatting cases), along with catalog runtime policy, .NET style,
scoped CSharpier, line width and documentation links. The repository-wide formatter flagged six pre-existing ignored
NuGet XML files under `.artifacts`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Bump a vacant fitted hull while a second client watches, then board it and verify
that the pilot takes control at the bumped position.

## Triglavian and EDENCOM victory systems

The Star Map's invasion-result filters now list 28 Triglavian Minor Victory systems, 53 EDENCOM Fortresses,
and 84 EDENCOM Minor Victory systems from the pinned geography. The three selected-pilot reads return
sorted lists of solar-system IDs. Devana travel filaments use the same Triglavian roster.

Build **3662168** `maps/mapSvc.py` lines 501–514 makes the three calls without arguments and concatenates
the two EDENCOM lists for avoidance. The matching `mapFilterTriglavianMinorVictories.py`,
`mapFilterEDENCOMFortress.py`, and `mapFilterEDENCOMMinorVictories.py` use the IDs as map markers.
`clientPathfinderService.py` lines 253–257 passes them to the pathfinder, and `stargate/client/jump_checks.py`
lines 78–98 uses them for standing-dependent jump warnings. The stock `code.ccp` dump was decoded with
uncompyle6 3.9.3 from SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

The rosters match EVE.js **261108.1** `mapService.js` lines 101–130 and 552–568
(SHA-256 prefix `6c06a8e47c57`). All 165 unique IDs resolve in the build 3662168 catalog.
[EVE University invasion outcomes](https://wiki.eveuniversity.org/Triglavian_Invasion)

**Automated validation.**
`FullyQualifiedName=Eden.Protocol.Tests.Maps.MapNavigationTests.NativeVictoryOverlaysReturnCatalogSystemsAsLists`
passed after a 24.61-second build and 12.13 seconds in the feature runner. The test checks admitted systems,
decoded lists, selection and request validation, and zero SQL commands, connections, and fitting rebuilds on warm reads.
The combined filter passed all 101 cases after a 23.69-second build and 81.82 seconds in the feature runner.
It selected `Maps`, `BookmarkServiceTests`, `SharedBookmarkServiceTests`, `PilotBookmarksTests`, `SharedBookmarksTests`,
`TravelFilamentTests`, `DedAgentsReportReturnsLocalizedUniquePublicSitesOrNone`,
`FullyResolvedSignatureBookmarksUseNativeArgumentsAndPersistCoordinates`, and
`UnresolvedUnknownRemoteAndMalformedScanResultsCannotRevealCoordinates`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Inspect all three Star Map filters and toggle the corresponding route avoidance options.

## DED Agents Report

The Star Map's DED Agents Report calls `map.GetDeadspaceAgentsMap(languageID)`. Build **3662168**
`eve/client/script/ui/shared/mapView/filters/mapFilterDungeons.py` lines 27–48 and 59–65 expects
`(solarSystemID, dungeonID, difficulty, dungeonName)` tuples. The legacy handlers in `maps/starModeHandler.py`
lines 444–474 and `mapView/mapViewColorHandler.py` lines 577–607 read the same fields. Eden returns Python None
when no public agent sites are present, matching the empty-data path in both map views.

The report includes the public agent beacons Eden already places in space for supported fixed agents and epic arcs.
Each system and dungeon pair appears once, even when several agents share its beacon. The report uses the catalog's
localized dungeon name and nullable difficulty. Missing translations and unknown language IDs use the English name.
The accepted catalog language IDs match `localization/internalUtil.py` lines 12–23. The build 3662168 catalog contains
fixed and epic arc contacts sharing dungeons and includes both rated and unrated sites. The report caches each
language's projection through the catalog provider. Startup loads the translated name records referenced by public
agent dungeons. The pinned catalog contributes 1,183 translated rows across the seven populated non-English locales.
The stock client passes its [session language](startup.md#client-session-language) to the report.

The local decompilation report identifies the stock `code.ccp` SHA-256 as
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368` and the decompiler as uncompyle6 3.9.3.
EVE.js 261108.1 `mapService.js` lines 626–630 (SHA-256 prefix `6c06a8e47c57`) corroborates the language argument
and empty reply. [EVE University COSMOS sites](https://wiki.eveuniversity.org/Cosmos#COSMOS_sites)

**Automated validation.**
`FullyQualifiedName=Eden.Protocol.Tests.Agents.EpicArcProgressionTests.DedAgentsReportReturnsLocalizedUniquePublicSitesOrNone`
passed three cases in 11.47 seconds with the prepared runtime catalog. Coverage includes selecting a pilot, rejecting
malformed requests, serializing localized public sites, collapsing shared beacons, preserving rated and unrated
values, and returning None with no sites. Two warmed language reads opened zero connections and ran zero SQL commands.
The combined Maps, EpicArcProgressionTests, CatalogProviderTests, AgentDirectoryTests, AgentShowInfoTests, and
native space-agent settlement filter passed 93 cases in 52.60 seconds. The first combined run exposed a rollback
assertion that expected a raw SQLite error. The test now checks EF Core's wrapper, the underlying SQLite error,
and that the earlier contact deletion rolled back.
The solution build, catalog and formatting policy suites, catalog runtime policy, .NET style, scoped CSharpier,
and line-width checks passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open the Star Map's DED Agents Report and inspect a public agent beacon's system tooltip.

## DED Deadspace Report

Build **3662168** `mapView/filters/mapFilterDungeons.py` lines 22–34 calls
`map.GetDeadspaceComplexMap(languageID)`. The modern filter handles Python None before calculating a maximum
from the system groups. The legacy renderers in `mapViewColorHandler.py` and `starModeHandler.py` use the same
empty result. Eden returns None for a valid request because it has no public static DED complex placements.
Its 52 DED encounter bindings comprise 48 probe signatures and four escalation-only dungeons. These continue
through their existing discovery routes. The separately sourced [DED Agents Report](#ded-agents-report) lists public agent beacons.

EVE.js 261108.1 `mapService.js` lines 632–636 (SHA-256 prefix `6c06a8e47c57`) also returns None. The client archive
SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
[CCP DED Complexes](https://support.eveonline.com/hc/en-us/articles/203269661-DED-Complexes) ·
[EVE University static complexes](https://wiki.eveuniversity.org/Combat_site#COSMOS_sites)

The selected-pilot regression checks the empty reply with both Unicode and byte-string language codes, malformed calls,
and selection gating. [Combined validation](#star-map-report-validation)

## Corporation Asset Safety map

Build **3662168** `mapView/filters/mapFilterCorpAssets.py` lines 16–35 and 67–72 call
`corpmgr.GetAssetInventory(session.corpid, 'assetwraps')`. The modern filter and legacy `maps/starModeHandler.py`
lines 660–680 resolve `locationID` through station static data or use it directly as a solar-system ID.
`uisvc.py` lines 251–260 resolves NPC stations through that lookup.

Eden's native CRowset has `locationID`, `solarsystemID`, and `typeID`. A pending wrap marks its origin system.
A wrap delivered to an NPC station marks that station, and an Upwell delivery marks the destination solar system
so the map can place it. Multiple wraps at the same reported location share a row. Full recovery removes the marker
when the final wrap at that location is gone. The report uses the current corporation and the existing Director,
Accountant, and Junior Accountant report permissions. Due auto-delivery uses the existing Asset Safety settlement.

EVE.js 261108.1 `corpmgrService.js` lines 580–598 (SHA-256 prefix `0ceac2c9c098`) and `corpAssetState.js`
lines 53–57, 323–334, and 388–413 (prefix `787dda9c937e`) establish the selector, destination-or-origin selection,
and three-column descriptor. The client archive SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
[EVE University corporation asset safety](https://wiki.eveuniversity.org/Asset_safety)

The selected-pilot regression checks the native rowset, personal wrap isolation, current corporation scope, report roles,
duplicate locations, both types of delivery destination, full recovery, and the exact auto-delivery deadline.
[Combined validation](#star-map-report-validation)

### Star Map report validation

**Automated validation.** The exact `NativeDeadspaceComplexReportUsesNoneForTheEmptyPublicDirectory` and
`CorporationAssetSafetyMapTracksPendingDeliveredAndRecoveredWraps` filters passed both cases in 37.53 seconds.
A warmed corporation map read opened zero connections and issued zero SQL commands. The deadline test fixture
needed to move its pilot into space before creating the last wrap, as manual collection requires leaving the structure.
Tool and solution restore, the solution build (1.36 seconds, zero warnings or errors), the catalog runtime policy,
both Python policy suites (8 catalog and 9 formatting tests), .NET style, scoped CSharpier, line width, and the eight
changed documentation links passed.

The affected filter passed **88 cases** in **136.52 seconds**, with zero failures or skips. It selected the Maps namespace,
`AssetSafetyTests`, `CorporationStorageTests`, `CorporationDeliveriesTests`, `StructureDeliveryTests`, `DedAndGhostSiteTests`,
`DedAgentsReportReturnsLocalizedUniquePublicSitesOrNone`, and
`DeliveredWrapReentersSafetyWhenItsDestinationUnanchorsWithoutWrappingItself`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open the empty DED Deadspace Report. With an authorized corporation pilot, compare the
Asset Safety map markers before and after a wrap is delivered and recovered.

## Native solar-system faction read

`stationSvc.GetSolarSystem(systemID)` reads the requested catalog system and returns a `utillib.KeyVal` with
`solarSystemID`, `regionID`, `security` and `factionID`. It shares the sovereignty catalog projection, including
constellation and region fallback for faction ownership. An unknown system returns Python None.

Build **3662168** `eve/devtools/script/insider.pyj`, `InsiderService.RegionBunkerTest` at bytecode offsets 775–784, supplies
one system ID and reads `factionID` for the QA test report. EVE.js **261108.1** `station/stationService.js` (SHA-256 prefix
`34c675bfafdf`) uses a KeyVal with the same field. The inspected archive has SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. [EVE University system security context](https://wiki.eveuniversity.org/System_Security)

The focused test reads a remote catalog system and checks selection, invalid IDs and unknown systems.
[Validation record](compatibility.md#routes-backed-by-existing-eden-operations)

## Hosted solar-system security changes

An active [system security mod](modding.md#system-security-packages) supplies the effective security used by Crimewatch,
travel and other security-based gameplay checks. Eden projects the mod into the same detached catalog generation those
checks query. The projection retains each changed system's original display value for the stock map.

Before character selection, `map.GetSecurityModifiedSystems()` returns a `Rowset` with `solarSystemID`, `security` and
`modifiedSecurity`. After selection, `securityMgr.get_modified_systems()` indexes `utillib.KeyVal` rows by system ID.
Both replies list the same modified systems. Without an active security mod, the replies contain no rows.

Build **3662168** `eve/client/script/ui/login/charSelection/characterSlots.pyj` `_GetSecurityModifierText` indexes the
map Rowset and compares both values. `security/client/securitySvc.pyj` `Initialize` reads the indexed values directly
and applies the client display floor of **0.05** to positive security below it. `eveuniverse/security.pyj`
`SecurityClassFromLevel` treats **0.45** as the boundary between low and high security. EVE.js **261130.2**
`map/mapService.js` and `security/securityMgrService.js` corroborate the two container shapes with no host overrides.
[CCP's published system security change](https://www.eveonline.com/news/view/patch-notes-version-21-06) ·
[EVE University system security](https://wiki.eveuniversity.org/System_Security)

The exact native map test and the headless package publication, activation and removal test both passed. The integrated
run also exercises existing Crimewatch, CONCORD and travel rules.
[Validation record](compatibility.md#system-security-market-recommendations-and-staff-repairs)

## Fleet boosts during same-system translocation

The developer `/tr` operation resolves the origin system from the current position or the NPC station used for undock.
An in-system move preserves the active fleet boost and its exact deadline in the next checkpoint. Crossing into a different
system still clears the effect. The native movement and effect notification contracts are unchanged.

The EVE.js 261108.1 command burst reference stores effects and deadlines on ship entities in `space/modules/commandBurstRuntime.js`
(SHA-256 prefix `fa64cc42acf5`). CCP's command burst behavior preserves the effect across warp within a system and clears it
on a system change. [CCP Command Burst](https://support.eveonline.com/hc/en-us/articles/213817305-Command-Burst)

## Cynosural cycles and travel restrictions

The audit of Eden `63ec0c4f` found that undocking at an NPC station can leave the ship's saved system implicit.
Cynosural fields and jump portals now resolve that position to the system of the station the ship undocked from.
An emitter appears in the system and fleet beacon lists during its existing cycle, and a portal retains its fleet contact and paid
deadline. A second activation cannot charge capacitor or replace an active portal.

Developer translocation clears a ship's saved stargate cloak in the same transaction as changing its position or
docking. Micro jump settlement checks current P.A.N.I.C. protection after the paid spool. An affected ship stays
in place when its own drive completes or a nearby field resolves. The existing paid cycle and reactivation deadline
remain in effect.

The build-3662168 route inventory records `cynoTravelSvc.BridgeToBeaconStructure`. Its catalog fixture records
the industrial portal, medium and capital micro jump modules, and `industrialInvulnConst.pyj` supplies the P.A.N.I.C.
effects. EVE.js 261108.1 rejects a second portal activation in `structureCynoBeaconMgrService.js` (`cd040a90eb66`),
and `microJumpDriveRuntime.js` (`dc0619d26b35`) resolves micro jumps after the spool. [CCP's portal release notes](https://www.eveonline.com/news/view/patch-notes-version-20-04) document the paid industrial cycle. [CCP's P.A.N.I.C. guide](https://support.eveonline.com/hc/en-us/articles/213529785-Pulse-Activated-Nexus-Invulnerability-Core-P-A-N-I-C) documents the prohibition on jumps during protection. [EVE University](https://wiki.eveuniversity.org/Capital_Ship_Modules#Pulse_Activated_Nexus_Invulnerability_Core) describes the affected ships and movement restrictions.

## Space position diagnostics

Flight diagnostics print the three coordinates of a space position in invariant culture. The replacement-shopping
regression exposed recursion when formatting a stalled hauler's navigation frame. The synthesized record formatter
printed its own computed `Unit` position, recursively formatting the resulting record until .NET threw
`InsufficientExecutionStackException`.

Static REA evidence from `Eden.Gameplay.dll` (SHA-256
`a3391f535b84ac0e595968548e64022d3ef82ee35de8598eee8d65a7cb2049d8`, MVID
`3786734d-f67e-4d53-bb13-9c9e633cc8f8`) identified `ToString` (`0x06002eb8`),
`PrintMembers` (`0x06002eb9`), and its call to `get_Unit` (`0x06002eb0`).
REA method evidence `ev_eb4d65a270a17de19d7b7944a0db081e93702228a5d155adf041b911099d252f` and
`ev_3a139c90728c0f4b774a67e4a821f60edf9477583812d6257c12470791cc1bfd`.

`TypedFlightTests.SpacePositionDiagnosticsFormatCoordinatesWithoutRecursion` passed both zero and nonzero cases
in the combined 11-case exact run. The build took 13.34 seconds and the tests took 16.68 seconds.

## Native ballpark relativity

Build 3662168 `Michelle.GetRelativity` in `michelle.pyj` calls the solar-system moniker at bytecode offset 105 with three previous
ship coordinates, one Destiny stamp, and two FILETIME clock readings. It unpacks distance, three server
coordinates, the server's simulation stamp, and two clock readings. The client compares that position with
its own position before and after the call and uses the stamp to report simulation lag.

Eden reads the selected pilot's current ballpark position with the stamp that produced it. The distance is
measured against the submitted coordinates, and Eden supplies its UTC FILETIME for both clock fields.
The operation requires an open flight scene and carries no target ID. It leaves motion and saves to
the existing flight frame. EVE.js 261130.2 provides other `beyonce` diagnostics and has no corresponding
`GetRelativity` implementation. Evidence came from the original build 3662168 archive, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.

## Native ballpark formations and staff operations

The selected pilot's `beyonce.GetFormations()` reply supplies Sphere, Plane, Wall and Arrow geometry using the
same layout rules as Eden's fleet warp. The Carbon cached method reply contains named rows with four spatial slots
each, the run-version flag and an Adler-32 payload version. Michelle loads the geometry when it creates a ballpark.

`beyonce.AdminGetBubbleID(shipID)` returns the current sight partition of an indexed and visible ship. The partition
identity belongs to Eden's active sight cell and stays stable while that cell has occupants. Content, QA and game
master roles can read it. Unknown contacts and accounts without a view role receive Python None.

The bound `beyonce.CmdTurboDock(stationID)` call checks the low game master account role. It docks the active ship
directly at a local NPC station. It keeps the ordinary docking eligibility checks and
commits the same resident position, recovery and docking task changes as standard docking.

Build **3662168** `michelle.pyj` calls `GetFormations` and forwards the selected item to `AdminGetBubbleID`.
`menuSvcExtras/movementFunctions.pyj` calls `CmdTurboDock` with one station ID under `ROLE_GML`. EVE.js **261130.2**
`beyonceService.js` corroborates the formation and diagnostic replies (SHA-256
`37c8064f988d2b7ba32d2eda1da9a54cac0895ba7cdb3ac5bf07a6746c18dc3a`).
[Carbon Destiny](https://github.com/carbonengine/destiny) ·
[EVE University Fleet Formations](https://wiki.eveuniversity.org/Fleet_User_Interface#Formations)

All three `BallparkStaffTests` exact methods passed in 29.09 seconds after a 62.81-second build. The cases cover
the cached formation slots, view-role checks, changes in active sight cells, and a native bound staff docking call
followed by checkpoint reopen.

## Peer gate and cloak history

An observer now drops gate arrival and departure history after the existing presentation windows close. An arrival
expires after eight seconds. A departure remains eligible at the exact three-second deadline. The observer keeps
recent history across a hull's brief absence and uses its latest observed time to prevent expired effects from
replaying after the wall clock moves backwards.

A cloak marker stays available while the hull remains published in the observer's system, including when the hull
uncloaks outside the grid. A visible return consumes the marker after adding the ball. A refresh or snapshot releases
markers for hulls that have left the published system scene. The server continues to use the pinned build 3662168
gate and cloak commands. The prior retention reproduced on `0f02b85a`.

**Automated validation.** All seven exact cases passed in 14.64 seconds. The churn tests retired 256 hulls with
gate events and 128 cloaked hulls. Tests also covered the gate deadlines, hidden arrival deduplication, an off-grid
uncloak, and a wall-clock rollback after expiry. Four retention checks failed on the unchanged coordinator in
8.87 seconds, and its three presentation checks passed. The affected flight selection passed 79 cases in 54.03 seconds.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Peer movement history

The shared flight coordinator discards a hull's movement orders when the hull leaves. The latest sequence is now
derived from the retained orders, replacing a separate entry that survived for every departed hull.
An order now carries its preceding sequence for the same hull. The observer reads one immutable batch of orders
and can distinguish trimmed history from sequence numbers used by other ships. The movement history window remains
32 ticks. When a previously observed hull reappears between frames with a stale cursor, the observer restores the
current position and course and can still receive eligible new visual effects from the retained batch.

This changes Eden's internal observer bookkeeping on baseline `3059cadf` and preserves the pinned build 3662168
Destiny command shapes.

**Automated validation.** The exact `MotionHistoryReleasesDepartedCursorsAndDetectsTrimmedOrdersForTheSameShip` and
`SameHullReturningBetweenFramesReconcilesItsPoseAndOnlyReplaysFreshVisuals` checks passed all three cases in 17.98 seconds.
The affected flight selection passed 67 cases in 57.66 seconds, including gate transitions, collision observers,
movement command stamps, Micro Jump Field effects and repeated translocations.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.

## Peer positions in the overview

The reported screenshot shows a pair of pilots reading roughly **73 km** and **1,130 m** at zero displayed speed.
The report contains no Destiny trace. Automated replays found two paths that can leave one client displaying an old position.

- An on-grid warp can finish within the 32-tick movement window without the observer seeing the ship enter warp. Eden withholds
  the owner's `WarpTo` during alignment, so the observer needs a fresh position, velocity and course even if both samples show
  sublight flight. The shared movement history now records the warp exit and the observer recovers from the latest committed sample.
- A Micro Jump Field passenger or ship moved by an area effect could change position before its connection refreshed. The
  shared displacement now publishes its position and velocity on its movement tick. The owner's later refresh plays that
  correction on the same tick and adopts any subsequent movement already simulated by the system.
- A tick boundary during scene assembly could put a different stamp in a ball stream and its Destiny action. Pilot snapshots
  and peer additions now serialize the tick captured for the sample instead of relabeling it with the later clock reading.

In the inert build **3662168** source reconstruction of `code.ccp` (SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`),
`overviewWindow.pyj` sorts by `ball.surfaceDist` and `overviewScrollEntry.pyj` formats the interpolated distance less both hull radii.
`michelle.pyj` synchronizes Destiny commands to their source tick. Carbon's `SetBallPosition` updates both native position slots,
and `Stop` updates the movement mode. EVE.js **261130.2** predicts ordinary warp drops in `runtime/scene/evolve.js`
(SHA-256 `c8f663a79fe416da186fd6fc0743a90b4171a01a6ba14e2ffe3c9a31b33a346c`) and publishes a stamped teleport correction
in `runtime/scene/pilotCommands.js` (SHA-256 `862a95d0e6b747129bc96c8332564be92c6045e95024372e2931149814f6723b`).
The Eden regression baseline is `ae68e5d1`. [EVE University overview](https://wiki.eveuniversity.org/Overview_settings) ·
[Carbon Destiny at 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)

**Automated validation.** The solution built in 10.09 seconds with zero warnings or errors. Four exact-method cases
passed in 10.08 seconds through `tools/Test-Feature.ps1 -Filter`. The methods were
`ShortWarpBetweenPeerRefreshesPublishesTheLandingPosition`, `DisplacedShipUpdatesBothClientsRegardlessOfRefreshOrder`,
and `BallStreamsUseTheCapturedSimulationStampWhenTheClockTicksOver`.
The wider filter passed 106 cases in 46.92 seconds across `PeerPositionTests`, `FlightSessionTests`, `GateActivityProtocolTests`,
`ShipCollisionTests`, `AutoNavigationTests`, `FlightBoundaryTests`, and the subcapital and capital Micro Jump Field and Oscillator settlement cases in
`CapitalTravelTests`. That filter excluded `WarpRequiresAValidTargetRangeAndInSpaceShip` after the initial run hit the existing
malformed `minRange` conversion failure in `FlightRequestWire`. The late-observer warp test now requests a range larger than
landing jitter so it can consistently check that the recorded destination is on the near side of the target. Both Python policy
suites passed, with nine checks each. Solution style and changed-file formatting checks passed. The repository-wide formatting
check flagged four unchanged source files and generated files in the local recovery directory. The separate width check flagged
two existing lines in `CorporationMiningGoalProgress.cs`.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Compare both overview ranges after an on-grid warp or a Micro Jump Field jump.

## Focused interdiction at NPC stargates

An active Focused Warp Disruption or Focused Warp Scrambling script stops combat capitals and Capital Industrial Ships
from using NPC stargates. Subcapitals, Freighters and Jump Freighters can still use them under focused tackle.
An ordinary point does not block NPC stargate travel. Ansiblex Jump Bridges follow CCP's separate 22.02 rule for
warp disruption and bubbles.
[CCP Phoebe notes](https://www.eveonline.com/news/view/patch-notes-for-phoebe) ·
[UniWiki Heavy Interdiction Cruisers](https://wiki.eveuniversity.org/HIC) ·
[CCP 22.02 notes](https://www.eveonline.com/news/view/patch-notes-version-22-02#patch-notes-for-2025-03-12-1)

Eden checks the existing resident tackle row when accepting `beyonce.CmdStargateJump` and again before committing the
transfer. A focused effect applied during Eden's three-second departure cancels the transfer, refreshes the source
ballpark, and sends the existing `OnRemoteMessage` notification. A retry at the effect's exact
expiration can proceed. The successful transfer retains the established session and gate-cloak sequence.

The pinned build **3662168** catalog and the existing HIC activation tests identify effects **6849** and **6848**.
EVE.js **261108.1**, build **3396210**, checks the same scripted effects and capital hull groups in
`space/transitions.js` (SHA-256 prefix `89ae36918b01`) and `space/modules/hostileModuleRuntime.js`
(`db747aa99975`). The existing Destiny gate effects and position formulas are used.

**Automated validation.** The exact method
`FullyQualifiedName=Eden.Protocol.Tests.Propulsion.HicInterdictionTests.StargateBlocksOnlyFocusedScriptsOnCombatCapitals`
passed six cases in 17.34 seconds after an 8.61-second build. The final filter below passed 48 cases in 42.73 seconds
after a 16.13-second build. It includes both scripts, an ordinary point, exempt hulls, a mid-departure interruption
and source-ballpark recovery, exact expiry, and the existing gate, autopilot and Ansiblex flows.

```text
FullyQualifiedName~HicInterdictionTests|FullyQualifiedName~GateCloakTests|FullyQualifiedName~GateActivityProtocolTests|FullyQualifiedName~AutoNavigationTests|FullyQualifiedName~CombatCapitalCannotTakeStargateIntoHighSecurityOrWhileInSiege|FullyQualifiedName~AnsiblexChargesGateCapacitorAndRechecksBothEndpointsAtDeparture|FullyQualifiedName~WarmPlayerTravelAndRosterUseResidentWorldAndSurviveCheckpoints
```

The solution built with zero warnings or errors. The catalog setup and formatting policy suites passed 8 and 9 cases.
Formatting and whitespace checks passed. The full .NET suite was outside the scope of this run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** At an NPC stargate in low-security space, try jumping a tackled dreadnought before
and after the focused effect ends. Repeat with an ordinary warp disruptor or a Jump Freighter.

## Personal map visit history

Build **3662168** calls `map.GetSolarSystemVisits()` from `mapView/filters/mapFilterVisited.pyj` and
`maps/starModeHandler.pyj`. Both map views read `lastDateTime`, `solarSystemID` and `visits` from the returned rows.
The original archive has SHA-256 prefix `37fb2af4fa0e`. EVE.js **261108.1**, build **3396210**, provides a direct rowset
and maintains per-character counts and FILETIMEs in `mapService.js` (`6c06a8e47c57`) and `mapTelemetryState.js`
(`2e7cd5c31f5c`). [EVE University guide to the Systems Visited filter](https://wiki.eveuniversity.org/Guide_to_AIR_Career_Programme)

Eden records the selected pilot's current system when the session attaches the pilot or accepts a system change. Arrival from another
system increases the count. A same-system attachment only refreshes the last-visited time. The map includes wormhole
systems and excludes private Abyssal locations. An Abyssal excursion still makes the return to known space a new visit.
History starts with the first observed location after upgrading. The route reads the selected character's resident history,
and the world checkpoint persists its counts, timestamps and last-system marker together. Biomassing clears the pilot's history.

**Automated validation.** The exact method `PersonalVisitsFollowSelectedPilotArrivalsAndSurviveCheckpointReopen` passed
through `Test-Feature.ps1` in 12.66 seconds after a 22.78-second build. The solution build completed in 6.10 seconds with
zero warnings or errors. The following focused filter passed 47 tests in 43.56 seconds.

```text
FullyQualifiedName~Eden.Protocol.Tests.Maps.MapNavigationTests|FullyQualifiedName~Eden.Protocol.Tests.Maps.MapStartupTests|FullyQualifiedName~Eden.Protocol.Tests.Capsuleers.CapsuleerHandoffTests|FullyQualifiedName~CharacterDeletionTests
```

The tests exercise native rowset shape, selection gating, real stargate transfers, reconnect and checkpoint reopen,
private-system omission, biomassing and a warm RPC with zero SQL, connections or fitting recalculations. The catalog setup
and formatting policy suites passed 8 and 9 cases. `Format.ps1 -Check` and the whitespace check passed. The separate missing-catalog test timed out at
15 seconds in both the worktree build and the available pre-change build. The full .NET suite was outside the scope of this run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open **Star Map → Personal → Systems Visited**, make a round trip through a gate, and reopen
the map after reconnecting.

## Subcapital Micro Jump Field Generator

Build **3662168** gives type **37479**, group **1533**, effect **6208** (`microJumpPortalDrive`), and the engage visual
`effects.MicroJumpFieldEngage`. The fitted profile pays **85 GJ** for a **9-second** base spool, blooms signature radius by
**150%**, and sets a **160-second** reactivation delay. Micro Jump Drive Operation and Command Destroyers reduce spool time.
The pinned fitting restrictions include Command Destroyers and an explicit exception for the Skua. Voluntary movement is
locked while spooling.

The generator moves the source and up to **24** other eligible ships by **100 km** along the source's heading. Eligibility is
measured at settlement within **6 km** of surface distance. Capital-sized ships, industrial command ships, ships protected by
tether or arrival immunity, cloaked ships, and ships under warp scram stay in place. The field can move a ship through an
ordinary warp disruptor. Passenger motion is preserved and the server publishes displacement after the resident commit.

EVE.js **261108.1**, build **3396210**, implements ship displacement in `microJumpDriveRuntime.js` (`dc0619d26b35`) and
publishes arrival effects in `moduleRuntimeCallbacks.js` (`60ed639a267d`). Eden follows the pinned July 24.01 rules for
low-security space. Full safety allows activation, the source receives a weapons timer, and moved pilots receive no
suspect or criminal flags. This subcapital field applies no post-jump scramble and is unavailable in high-security space.
Non-ship displacement and same-tick deduplication across separate fields remain open.
[CCP 24.01 patch notes](https://www.eveonline.com/news/view/patch-notes-version-24-01) ·
[EVE University propulsion guide](https://wiki.eveuniversity.org/Propulsion_equipment#Micro_Jump_Field_Generator)

**Automated validation.** `SubcapitalMicroJumpFieldMovesEligibleShipsInLowsecAndPersistsPositions` passed three cases in
12.41 seconds through `Test-Feature.ps1` after a 6.20-second build. The cases verified high-security rejection, capacitor
payment, signature bloom, authentic effect IDs and sources, transport at the surface range boundary, capital exclusion,
Crimewatch and resident position through checkpoint reopen. An offline content export verified fitting for type 37479 and
the field role for all six admitted Command Destroyers. The solution built in 1.11 seconds with zero warnings or errors.
The following filter passed 78 tests in 59.28 seconds. The catalog setup and formatting policy suites passed 8 and 9 cases.
`Format.ps1 -Check` and the whitespace check also passed.

```text
FullyQualifiedName~CapitalTravelTests.SubcapitalMicroJumpFieldMovesEligibleShipsInLowsecAndPersistsPositions|FullyQualifiedName~CapitalTravelTests.CapitalMicroJumpUsesPinnedCostsAndRangeIncludingSarathielInSiege|FullyQualifiedName~CapitalTravelTests.CapitalMicroJumpFieldTranslatesNearbyShipsAndPersistsScramble|FullyQualifiedName~SpatialModuleTests|FullyQualifiedName~SpatialModuleOperationTests|FullyQualifiedName~ShipContentCoverageTests|FullyQualifiedName~StructureTetherTests
```

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** In low-security space, spool a Command Destroyer's field at full safety with a second pilot
inside range. Verify the two ships land together and the source receives a weapons timer.

## Gate-arrival cloak, November 17, 2026

The reported missing jump-gate cloak was an unimplemented lifecycle: arrival supplied an eight-tick
protection window and jump effect, but no cloak or native timer. Resident stargate and wormhole transfers
now save a 60-second cloak deadline atomically with destination placement. Checkpoints and cold reopen
retain that deadline rather than granting another minute. Schema **186** adds `GateCloakUntil` to the
existing spatial-navigation row; old saves default to zero. New cloak commands require the resident world.

The owner receives restore-mode `CloakBall`, the no-animation cloak effect and
`OnJumpCloakUpdated(shipID, endTime, duration)`, with FILETIME ticks for both deadline and duration.
Successful movement, stop, warp and ordinary module activation end gate cloak; the catalog's
`canActivateInGateCloak` (**3123**) retains it for exempt fitted modules. Invalid navigation preserves
the cloak. Cancellation sends the native timer cancellation and decloak update. Device-cloak rules,
reactivation delays and targeting recalibration remain separate. Nearby objects cannot break gate cloak.

While protected, a ship is absent from peer grids, target acquisition, NPC targets, directional scans,
smartbomb candidates and area damage. The receiving gate can still flash without adding the hidden ship.
Observers evaluate the saved deadline directly, including when the owner's next frame has not arrived.
Authoritative position changes also clear the old deadline for autonomous movement and relocations.
No new SQLite gameplay fallback was added.

Gameplay references: [UniWiki cloaking](https://wiki.eveuniversity.org/Cloak) and
[jump-cloak timers](https://wiki.eveuniversity.org/Timers#Jump_Cloak_Timer).
Inert build-3662168 inspection confirms `crimewatchTimers.TimerContainer.OnJumpCloakUpdated` accepts
`(shipID,endTime,duration)` and `OnJumpCloakCancelled` accepts `(shipID)`; the decoded payload SHA-256 is
`ec59e24560aa1e0b9e0c37a4d0252bdf761ccddad245979d0dbe6ec47fa4ef59`.
The pinned `environment/effects/cloaking` defines the `CloakNoAnim` class with the registered GUID
`effects.CloakNoAmim` (the client spelling), and the FX sequencer whitelist uses that same GUID. Gate-cloak
restore must send the GUID spelling, not the class name's spelling, or the client throws while loading the ship model.
[Carbon Destiny Ballpark.cpp at 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)
confirms `CloakBall` clears massiveness and adds a proximity sensor only for normal device cloaks.
The local older-build EVE.js comparison used restore mode **2** and the same timer shape:
`space/runtime/shipCloak.js` SHA-256 `8c017e8cbb7dd8debe7780cd70b774c8376bcf10b54fbc406713d078e6c2c829`
and `space/runtime/scene/cloaking.js` SHA-256 `8c30f470349435fb6dfe3a19c9852441812d08eaf6490040e1cb867f5b32e0c5`.
No reference implementation was copied and no client code was executed.

**Automated validation.** The initial exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Flight.GateCloakTests.GateArrivalCloaksTheShipUntilMovementOrTheExactDeadline`
failed on the uncloaked arrival (15.39-second build, 13.06-second test command). After implementation,
the exact five-variant selection passed in 7.62 seconds with a 4.77-second build. Combining gate-cloak
and gate-activity classes passed 19 cases in 8.79 seconds with a 6.13-second build. Two intermediate
test builds caught a wrong candidate property name and an xUnit assertion style issue; both were corrected.
Coverage includes exact expiry without an owner frame, heading/speed/stop/warp, invalid movement,
hidden receiving-gate effects, targeting, scanning, area candidates, nearby ships, rejected transfers,
foreign cancellation, native timers, checkpoint projection, cold reopen and cancellation persistence.
The first broader affected selection passed **85 tests** in **37.37 seconds**, with an **8.85-second** build.
The following broad run was interrupted after two inbound-traffic assertions expected immediate visible
arrival hulls. Those assertions now count hidden arrivals, retain exact gate-activity and Local checks,
and reject hidden hulls and ship flashes in the observer grid. The corrected inbound method plus
`GateCloakTests` passed **11 cases** in **16.37 seconds** (9.35-second build) after integrating `main`
at `01b9030f`. The exact version-185 upgrade test passed in **5.97 seconds** (4.83-second build).
Another run stopped on the hauler's immediate-visibility assertion; its corrected hidden-arrival check
passed the exact method in **7.59 seconds** (4.79-second build). A later run stopped on
`PilotSpaceActivitiesTests.ShoppingChoosesRealAffordableStockAndHonorsThreatMemory(overpriced: true, avoided: false)`.
The exact shopping method independently reproduced that failure on unchanged `main` at `01b9030f`
(one failed, two passed; 9.22-second build and 7.88-second test command). That unrelated method is
excluded from the final selection; its existing failure remains unresolved in this milestone.
Slow destination loading also checks that an already-expired deadline cannot gain another arrival window.
The final affected filter is:

```text
FullyQualifiedName~Eden.Protocol.Tests.Flight|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.SpatialModule|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.InterdictionTests|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.HicInterdictionTests|FullyQualifiedName~Eden.Protocol.Tests.Exploration.WormholeTravelTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldInitializationTests|FullyQualifiedName~Eden.Protocol.Tests.Targeting|FullyQualifiedName~Eden.Protocol.Tests.Combat.Smartbomb|FullyQualifiedName~Eden.Protocol.Tests.Combat.AreaWeapon|FullyQualifiedName~Eden.Protocol.Tests.Information.Directional|FullyQualifiedName~Eden.Protocol.Tests.Capsuleers.CapsuleerInboundGateAcceptanceTests|FullyQualifiedName~Eden.Protocol.Tests.Capsuleers.CapsuleerHaulerTests|FullyQualifiedName~Eden.Protocol.Tests.Capsuleers.GateCampTests|FullyQualifiedName~Eden.Protocol.Tests.Capsuleers.CapsuleerGateWatchTests|FullyQualifiedName~Eden.Protocol.Tests.Capsuleers.PilotSpaceActivitiesTests
```

The OR-combined filter above is grouped and combined with
`FullyQualifiedName!~Eden.Protocol.Tests.Capsuleers.PilotSpaceActivitiesTests.ShoppingChoosesRealAffordableStockAndHonorsThreatMemory`.

The final selection passed **447 tests**, zero failed/skipped, in **245.56 seconds**. Tool restore
(**0.15 seconds**), solution restore (**0.55 seconds**), and the solution build (**0.79 seconds**,
zero warnings/errors) passed. Both Python policy suites passed: **8 catalog tests** in **1.15 seconds**
and **9 formatting tests** in **0.12 seconds**. Formatting verification passed for **2,602 files** with
the 140-character width policy in **26.03 seconds**; the final sequence took **274.35 seconds**.
Added documentation links/anchors and `git diff --check` passed. The full .NET suite was not requested or run.

**November 29, 2026 follow-up.** The client error `Unable to load effect for guid: effects.CloakNoAnim` was
caused by sending the effect class name instead of the client's registered typo, `effects.CloakNoAmim`.
`FullyQualifiedName~GateCloakTests` passed **14 tests** in **18 seconds** after correcting the emitted GUID.
Formatting verification passed for **3,378 files** and `git diff --check` passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Jump through a gate and wait for expiry; repeat and move immediately.
From another pilot, verify the receiving gate flashes while the arriving ship stays hidden.

## Peer warp and target locks

The reported overview showed a locked Monitor at 54.73 AU alongside a damage message. The observer replay reproduced a
server-side path to this state. The server streamed a remote ship's `WarpTo` command during alignment. Destiny could
then start the remote warp locally while Eden still placed the ship within lock range.

Observers now receive subwarp movement while a peer aligns. When the simulation commits warp entry, the observer
receives the existing `AddBalls` update with the authoritative warp start stamp if the ship is still on grid. The
normal `RemoveBalls` update takes it off the overview as it leaves range. Pilot targeting also checks resident bot
travel state and position when the published scene is stale. Entering warp or leaving targeting range clears the
lock and stops repeating weapons before another damage event.

Inert inspection of the original build-3662168 `code.ccp`
(SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`) confirmed the existing client
`OnActivatingWarp`, `AddBalls`, `RemoveBalls` and `OnTargetLost` handlers. The older local EVE.js
`server/src/space/runtime/scene/targeting.js` (SHA-256
`94CA0673881896A6845EFD48A03522DE7E8788AD1F9A518E1F59C3981F36E672`) revalidates lock range and active warp against
simulation entities. Carbon's `EvolveWarp` shows that an aligning ball can transition into warp as Destiny advances.
[Carbon Destiny revision 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)
· [EVE University targeting](https://wiki.eveuniversity.org/Targeting)

**Automated validation.** The initial exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Flight.GateActivityProtocolTests.PeerAlignmentStaysOnGridUntilTheServerPublishesWarpEntry`
failed on the unexpected remote `WarpTo` (40.54 s build, 9.38 s tests). The corrected exact-method run added
`FullyQualifiedName=Eden.Protocol.Tests.Combat.PilotTurretTests.ResidentBotWarpOrDistanceClearsLocksAndStopsRepeatWithStaleScene`
and passed all three cases (6.37 s build, 9.39 s tests). The resident replay covers both warp entry and an AU-scale
position change with the last published contact still on grid.

The solution restored and built in 2.09 s with zero warnings or errors. The affected-class run passed 173/173
cases in 94.79 s with this filter:

```text
FullyQualifiedName~.GateActivityProtocolTests.|FullyQualifiedName~.FlightSessionTests.|FullyQualifiedName~.TargetingTests.|FullyQualifiedName~.TargetLockSessionTests.|FullyQualifiedName~.PilotTurretTests.|FullyQualifiedName~.CapsuleerDefenseTests.|FullyQualifiedName~.MissileCombatTests.|FullyQualifiedName~.CapsuleerTrafficNavigationTests.|FullyQualifiedName~.CommandBurstTests.|FullyQualifiedName~.CapsuleerPresentationTests.
```

Both Python policy suites and the .NET style check passed. The default CSharpier scan flagged generated files in the
local `.artifacts` recovery directory. CSharpier and the line-width check passed in 9.27 s with that directory excluded.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** With a turret repeating against a locked pilot, observe that alignment preserves
the lock and confirmed warp entry drops the lock before the next cycle.

## Distant warping ships in the overview, November 17, 2026

The maintainer's screenshot shows a Bestower still in the overview at **83.5 AU**. A reproducible
presentation boundary retained a peer using only its last published position while Destiny continued
advancing its published warp. If that position was still local, the peer diff emitted no removal even
when the timed warp was far outside the observer's visibility range.

Peer visibility now also samples the existing immutable warp at the shared Destiny stamp. A distant
warp leaves the observer's peer set through the normal `RemoveBalls` adapter. The saved location,
warp course and existing visibility distance are retained. Ordinary nearby movement and subsequent
valid re-entry still use the usual peer diff. A snapshot also excludes the distant warp.

Gameplay reference: [UniWiki grids](https://wiki.eveuniversity.org/Grid_Manipulation), which distinguishes
grid-visible ships from distant objects. Carbon Destiny revision
[27ee40b, Ballpark.cpp](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)
was consulted for stamped simulation and visibility; the existing `WarpCourse.Sample` supplies the
position calculation. The local older-build EVE.js comparison used `space/runtime/scene/visibility.js`,
SHA-256 `4d55b4825a399f3dce6d2d1f44728d8a223e842ddd9682dec5b1c8e17f2760b3`, for departure/addition ordering.
No codec, saved-world state or gameplay position was changed.

**Automated validation.** The exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Flight.GateActivityProtocolTests.WarpingPeerLeavesTheObserversGridEvenWhenItsLastPositionHasNotBeenRepublished`
first failed on the missing departure (9.55-second build, 5.98-second test command), then passed after
the correction (6.06-second build, 5.91-second test command). The extended flow checks initial entry,
nearby warp retention, distant departure, repeated reads, snapshots and valid re-entry.
The first combined selection passed 70 cases and failed the two single-observer allocation-budget
variants of `CapsuleerPresentationTests.UnchangedPresentationSharesObservationsAcrossAdvancingFrames`
(4.90-second build, 26.65-second test command). The exact method on unchanged `main` at `01b9030f`
reproduced both failures, with one variant passing (1.11-second build, 7.80-second test command).
Baseline allocation totals were **6,862,624 / 6,865,728 bytes**, versus **6,862,616 / 6,865,728 bytes**
on this branch, against the existing 6 MiB limit. SQL commands, connections and fitting calculations
were zero on both revisions. That unrelated allocation-budget method is excluded from final validation.
The final affected filter is:

```text
(FullyQualifiedName~Eden.Protocol.Tests.Flight|FullyQualifiedName~Eden.Protocol.Tests.Targeting|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.SpatialModuleOperationTests|FullyQualifiedName~Eden.Protocol.Tests.Capsuleers.CapsuleerPresentationTests|FullyQualifiedName~Eden.Protocol.Tests.Capsuleers.CapsuleerTrafficNavigationTests|FullyQualifiedName~Eden.Protocol.Tests.Capsuleers.CapsuleerInboundGateAcceptanceTests)&FullyQualifiedName!~Eden.Protocol.Tests.Capsuleers.CapsuleerPresentationTests.UnchangedPresentationSharesObservationsAcrossAdvancingFrames
```

The final selection passed **367 tests**, zero failed/skipped, in **174.05 seconds**. Tool restore
(**0.16 seconds**), solution restore (**0.57 seconds**) and the solution build (**4.28 seconds**,
zero warnings/errors) passed. Both Python policy suites passed: **8 catalog tests** in **1.14 seconds**
and **9 formatting tests** in **0.12 seconds**. Formatting verification passed for **2,602 files**,
including the 140-character width policy, in **25.77 seconds**. The final sequence took **206.09 seconds**.
Added documentation links/anchors and `git diff --check` passed. The full .NET suite was not requested or run.

**Live acceptance.** Not performed; agent client testing is disabled. The supplied screenshot establishes
the reported symptom; native presentation of the correction remains unverified.

**Optional maintainer checks.** Watch a hauler warp away and confirm that its overview row disappears.

## Travel configuration, November 15, 2026

The administration Settings page now groups warp speed, align speed and the existing autopilot gate landing
distance under **Travel**. `settings.navigation` remains the export group; new multipliers default to 1 and accept
0.1–100. Configuration revisions retain the existing pending-restart activation and restore workflow.

Resident player fitting applies warp speed to dogma attribute 600 (`WarpSpeedMultiplier`) and inverse align speed
to attribute 70 (`Agility`) after the ordinary fit graph. The native brain receives matching item post-multipliers.
Flight snapshots, refits and warp factors consume the resident fitted values. Alignment changes also affect turning
and acceleration because inertia time is mass times agility. Static catalog definitions and NPC movement are unchanged.
There is no new saved-world SQL gameplay path. Gate timers, tackle, minimum warp distance and landing clearance are unchanged.

References checked November 15: [EVE University warp mechanics](https://wiki.eveuniversity.org/Warp_Mechanics) and
[warp time calculation](https://wiki.eveuniversity.org/Warp_time_calculation), reconciled with build-3662168
dogma/flight adapters and Eden's existing warp equations. Carbon Destiny
[`27ee40b38a563d29054b32f64c3ebc87fabaec1f`, `Ballpark.cpp`](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)
uses the same warp factor for speed, acceleration and braking, including the existing braking ceiling. No independent
warp time scaling or Blue/Destiny layout changes were introduced. The local evejs reference's
`server/src/space/destiny/simulation/warp.js` documents the same Carbon mappings; that checkout has no Git metadata.

Automated validation: tool and solution restores passed; the solution build passed with zero warnings/errors
in 5.54 seconds. All 193 focused .NET tests passed without skips in 37 seconds, covering typed short/long warps,
alignment, native brain wire values, resident fit caching, checkpoint reopening, configuration restoration,
legacy defaults, import rejection, administration, autopilot, propulsion, tackle and project dependencies.
The catalog policy suite (8 tests), formatting policy suite (9 tests) and formatting verification passed.
The full .NET suite was not requested or run. The first development filter was
`FullyQualifiedName=Eden.Protocol.Tests.Flight.TravelConfigurationTests.ResidentTravelMatchesNativeModifiersAndSurvivesCheckpointRestartAndRestore`
(1 passed; 24.17-second build and 6.11-second test invocation). Final focused filter:

```powershell
$filter = @(
  'FullyQualifiedName~Eden.Protocol.Tests.Flight.TravelConfigurationTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Administration.WorldSettingsPageTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldTuningTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldConfigurationTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotBrainTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Flight.AutoNavigationTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Flight.FlightSessionTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Propulsion.PropulsionTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Propulsion.TackleTests'
  'FullyQualifiedName~Eden.Protocol.Tests.Hosting.GameplayDependenciesTests'
) -join '|'
dotnet test --no-build --artifacts-path artifacts/feature-tests --filter $filter
```

Live acceptance: Not performed; agent client testing is disabled.

Optional maintainer checks: after restart, compare a familiar route with the suggested solo settings and inspect
the active ship's fitting readouts and warp animation.

## Jovian Symbolic Navigator travel

`warpVectorMgr.UseVector(itemID)` accepts a Jovian Symbolic Navigator in the selected pilot's active ship cargo. The
resident world checks custody, the current system and the origin distance from its star. It adds the item's catalog
vector to the ship's current position and sends the destination through the normal coordinate warp. The ordinary warp
handles tackle, cloak capability, capacitor, landing variance and any destination restrictions. The Navigator remains
in cargo after activation. The thirty stock Navigator types are unpublished in the pinned catalog.

Build **3662168** `menucheckers/itemCheckers.pyj` (`45ec43a22336`) checks item group, ownership and location.
`menuFunctions.pyj` (`1562efd4bfe0`) passes only the item ID. `inventorycommon/const.pyj` (`08e60e6f4614`) identifies
group **4599**. All thirty matching records contain Dogma attributes **5429–5431** for the signed meter offsets and
**5432** for the activation range. Their range is 1,496,000,000,000 m from the star. EVE.js **261130.2**
`warpVectorMgrService.js` (`bdc35542d348`) provides an inventory-ownership comparison. Contemporary activation accounts
and the documented safe-spot technique corroborate reuse of the same Navigator.
[CCP Operation Epiphany](https://www.eveonline.com/news/view/eve-operation-epiphany) ·
[EVE University Jove Observatory](https://wiki.eveuniversity.org/Jove_Observatory#Jovian_Symbolic_Navigators) ·
[Player observations from the 2023 event](https://www.reddit.com/r/Eve/comments/15z53zq/eve_operation_epiphany_jovian_symbolic_navigator/)

**Automated validation.** The exact `NativeNavigatorWarpsAlongCatalogVectorAndRetainsItsCargoStack` case passed in
17.46 seconds after a 30.76-second build. The `WarpVectorTests`, `WarpCapacitorTests`, `OnlyCovertCloaksPermitWarp` and
`ItemSpawningTests` dependency filter passed 52 cases in 31.82 seconds after a 1.91-second build. Both builds completed
with zero warnings and errors. Validation covers operator stocking, cargo custody, star range, field scramble, an
already-preparing warp, the native Destiny warp and retained items across checkpoint. The 21 route classifier tests
passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Activate a stocked Navigator from active ship cargo while in space, then check the
resulting warp and the retained cargo stack.

## Stargate handoff timing, November 14, 2026

Death Scout's client reported an intermittent hang after the Jachanu to Kihtaled autopilot leg. The game log recorded the
jump at 12:51:47 a.m. ET and the waypoint completion two seconds later. The 12:53 a.m. server checkpoint and the subsequent
character selection both placed the same ship in Kihtaled. Another pilot was in Kihtaled outside the arrival grid. The
available logs confirm the location change and lack a client exception or per-packet trace for the hanging transition.

In build 3662168, `SubwayService.StartJump` loads the destination scene before assigning `spaceSubwayEffect`.
`OnSessionChanged` handles `locationid` only while `InJump()` is true, so an early session change can miss the handoff.
Eden's old deadline used the whole-second stamp at call dispatch, which gave the client less time when the command arrived
near a tick boundary or output was delayed. The server now starts the three-second monotonic interval when it finishes
sending the pilot's `JumpOut`. An observer's `JumpOut` does not start the interval. During a pending gate jump, explicit
state refreshes and peer warp updates preserve the source ballpark. Destination bind still sends the destination `SetState`
and `JumpIn` in order.

The client reference is `parklife/subwaySvc.pyj` in the verified build-3662168 archive with SHA-256
`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. Reviewed the gate handoff in evejs `261108.1`,
`server/src/space/transitions.js` with SHA-256 `89AE36918B01F9A2AC4C678D9F0354B9CF58AC5D5C4068715052742758824769`.
The gameplay and movement references are [EVE University stargates](https://wiki.eveuniversity.org/Stargates) and
[Carbon Destiny Ballpark.cpp, revision 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp).

**Automated validation.** The focused regression reproduces a source `SetState` during departure on the previous code.
It holds the send open past the old deadline, checks the new deadline at the millisecond boundary, and confirms the
session delta, saved location, destination snapshot, and visibility in both directions with a pilot already on the arrival grid.
The focused run passed 142 tests in 117 seconds using `GateActivityProtocolTests`, `FlightSessionTests`, `AutoNavigationTests`,
`WormholeTravelTests`, `TranslocationTests`, `PilotServicesTests`, and `PilotBindingsTests`. The solution built without warnings
or errors in seven seconds. All eight catalog and nine formatting policy tests passed. Formatting verification passed in 33 seconds.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** After deployment, repeat the autopilot route through the final Jachanu to Kihtaled gate
with a second client in Kihtaled and check that the tunnel clears and flight controls return.

## Shared bookmark folders and access lists — November 11, 2026

The eighth service-gap milestone adds shared folders to the existing native bookmark service. Personal folders,
scan-result bookmarks and durable asteroid/object positions retain their existing paths. This supersedes the
historical shared-folder exclusion in the personal-bookmark record below.

`ownerGroupManager` owns persistent access lists, member management, names/descriptions and history. The selected
pilot sees lists they administer or manage, plus their immutable built-in corporation list. Built-in lists follow
actual saved corporation membership, survive restarts with stable IDs, and cannot be edited or deleted. Authored
lists support known Eden pilots, player/NPC corporations and Everyone. Alliance identities and membership are not
implemented by Eden and are rejected rather than inferred.

Typed rules distinguish Member (0), Manager (1), Admin (2) and Excluded (3); Excluded never implies administration.
Character entries override corporation entries, which override Everyone. Only characters may administer or manage
an authored list; Everyone can only be a Member. Managers may change ordinary/blocked entries and demote or remove
themselves, while administrators may also edit list metadata, promote members and delete lists. A creator retains
no privileged override after self-demotion or exclusion. Limits are 1,000 manageable lists and 10,000 entries per
list. Successful changes and their audit rows commit together; the native history call returns the latest 1,000
rows, including actor, FILETIME, action, member-role changes and changed text. Deleted lists remove their history.

Shared folders assign separate access lists for View (2), Use (3), Manage (4) and Admin (5), taking the highest
granted level. Assigning a list requires its Admin/Manager role. Creating a folder requires an administrator list
that actually grants its creator folder administration. View permits connected active navigation; Use adds
creation, copying and changes to one's own bookmarks/subfolders; Manage permits changing other creators' content;
Admin controls folder metadata, grants and deletion. Folder administration does not grant access-list management.
Every read, destination, copy, move, batch deletion, subfolder operation, align and warp rechecks saved permissions.
A rejected mixed-owner batch leaves all rows unchanged. Deleting a subfolder containing another creator's bookmarks
also requires Manage, so Use cannot indirectly erase other pilots' locations.

Connections and active/inactive state belong to each pilot. Non-administrators connect using a folder link;
`SearchFoldersWithAdminAccess` also discovers folders the caller administers. There are at most 30 connected
folders, five active personal folders, three active shared folders, 30 subfolders, and 500 live bookmarks per shared
folder (3,000 personal). New folder/subfolder names follow the pinned 40-character limit; historical longer names
remain readable. Expired rows release capacity transactionally. Folder creation and edits preserve native KeyVals,
contents triples and access-level replies. Shared bookmarks appear immediately; their creator can navigate
immediately, while other pilots wait exactly two minutes. The server enforces this boundary and the pinned client
uses `created` for its delayed availability presentation.

Primed sessions receive native bookmark addition/update/removal, folder/subfolder update, access-level and access-loss
notifications. Access-list changes invalidate native membership/name/description caches through
`OnOwnerGroupsUpdated`. Corporation creation/membership changes publish revisions after commit and revoke old
connections in the same transaction. Restoring a revoked grant requires reconnecting the folder. Deleting a list
clears its folder references without deleting saved locations; deleting a folder removes its bookmarks, subfolders
and all connections atomically. Unchanged monitors open no SQL connection and perform no queries or fitting work;
bookmark expiry retains an exact saved deadline. Access-list snapshots read groups and members in one transaction,
and membership batches validate against bulk owner/role reads. Personal bookmark traffic does not invalidate
access-list snapshots.

World schema **145** adds access lists, members/history, per-pilot connections, four nullable folder grants and
subfolder creator IDs. Existing folders remain personal, their IDs/states/content stay intact, and subfolder
creators are backfilled from the folder creator. Opening the upgrade twice preserves IDs and foreign-key integrity.
The immutable corporation lists are reconciled in batches on open and created transactionally for new corporations.

References: installed EveJs **261108.1**, without Git metadata, checked these files:

- `character/ownerGroupManagerService.js`, SHA-256 `a43f7e09b0064ae861a91b28d174277b428e209d306b2691bd1b4900f9d3b9fd`.
- `bookmark/bookmarkRuntimeAccess.js`, SHA-256 `a2ead43c07b9e6e1aa11f42acacfa7db6b78ea6f5bad5e34e12d3bd9bdfc5574`.
- `bookmark/bookmarkNotifications.js`, SHA-256 `4979b7e7f8d78103cc154e80c82a6df95477dcd57da89500447d85bb3eacfb3e`.

Pinned build **3662168**, original archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, was inspected inertly for
`bookmarkSvc`, `accessGroupsController`, access-group audit rows, `ownergroupConst` and `bookmarkConst`.
In particular, bookmark update entries are `(target, kind, args)` triples, access loss is a folder-ID list, changed
levels are a dictionary, group/member replies are lists of KeyVals, and audit entries are DBRows. Eden uses its
existing Blue adapters and independent typed rules; no client Python or reference implementation was executed.
Gameplay references: [EVE University bookmarks](https://wiki.eveuniversity.org/Bookmarks) and
[access lists](https://wiki.eveuniversity.org/Access_Lists).

**Automated validation:** development began with exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Persistence.SharedBookmarksTests.SharedFoldersKeepConnectionsPrivateAndRevokeNavigationImmediatelyAcrossRestart`.
The final affected filter below passed **214 tests**, including **14 new shared-bookmark cases**, with no failures or
skips, in **71.68 seconds** including runner startup. Tool restore, solution restore/build (zero warnings/errors),
eight Python catalog-policy cases, nine formatting-policy cases, formatting/width verification of 1,734 files and
`git diff --check` passed in **103.25 seconds**. Four edited Markdown files and 712 local links/anchors passed
validation. The full .NET suite was not requested or run. Evidence is retained outside version control under
`artifacts/service-gap-milestones/shared-bookmarks/` in the primary checkout.

Coverage includes personal compatibility, native replies, asteroid/scan bookmarks, shared navigation, permission
precedence, immutable corporation lists, current saved membership, atomic rejection/rollback, limits, expiry,
notifications, zero idle SQL counts and the version-144 upgrade. The initial reopen fixture used a different clock,
and the historical-schema fixture attempted to drop an EF table-level foreign-key column directly. Both fixtures
were corrected and their exact tests passed. No game or interactive server acceptance was run.

```powershell
$filter = @(
    'FullyQualifiedName~SharedBookmark'
    'FullyQualifiedName~PilotBookmarksTests'
    'FullyQualifiedName~BookmarkServiceTests'
    'FullyQualifiedName~ProbeScanningTests'
    'FullyQualifiedName~CorporationMembershipTests'
    'FullyQualifiedName~PlayerCorporationTests'
    'FullyQualifiedName~CorporationAdministrationTests'
    'FullyQualifiedName~CharacterDeletionTests'
    'FullyQualifiedName~WorldMigrationTests'
    'FullyQualifiedName~PilotServicesTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Hosting'
) -join '|'
```

**Live acceptance:** Not performed; agent client testing is disabled. Native UI display remains unverified.

**Optional maintainer checks:** connect a shared folder from a second pilot and compare Use/Manage behavior; revoke
access while its window is open; bookmark an asteroid into the shared folder and compare availability before and
after two minutes.

## Shared bookmark move notifications

Build **3662168** applies shared-folder updates to a client cache keyed by bookmark ID. When a bookmark moved to a
folder listed before its source, Eden sent an addition followed by a removal for the same ID. The second update
removed the visible destination row. An observer subscribed to both folders now gets one `bookmarksMoved` update
with the destination rows and the source and destination folder IDs. Observers subscribed to just one of the two
folders receive the appropriate addition or removal. This keeps the move visible to eligible pilots in Locations
and on the map. [EVE University bookmark folders](https://wiki.eveuniversity.org/Bookmarks#Copy_and_move)

The decompiled `eve/client/script/ui/shared/bookmarks/bookmarkSvc.py`, lines 233–267, shows the move handler
and ordinary add/remove handlers. In the original archive, the move branch starts at bytecode offset 22 and
unpacks three arguments at offset 40. The original archive SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
EVE.js **261108.1** uses the same move tuple in `services/bookmark/bookmarkNotifications.js` (SHA-256 prefix
`4979b7e7f8d7`).

`SharedBookmarkMovePreservesTheClientCacheAcrossFolderSubscriptions` covers the selected-pilot move RPC and the
serialized notification for three resident observers' subscription configurations.

## Dynamic and scan-result bookmarks — November 11, 2026

The bookmarking milestone includes the maintainer's report that asteroids and other visible objects could not be
bookmarked reliably. `ISystemObjects` contains generated asteroids and structures as well as catalog celestials;
the previous handler treated every match as a permanent catalog object. Other scenery used a combat-target lookup,
which excluded non-targetable objects and depended on the pilot's targeting readiness.

`beyonce.BookmarkLocation` now uses the existing navigation scene for visible-object resolution. Catalog objects
retain their identities; generated asteroids, ice/gas resources, scenery, ships, drones, wrecks and structures save
their authoritative coordinates. Resource visibility limits and current-system membership remain enforced.
The native structure path, `accessGroupBookmarkMgr.BookmarkStaticLocation`, also accepts known current-system
Upwell structures. The saved position remains usable after depletion, destruction, movement or removal.
Legacy bookmarks containing generated object IDs are normalized to coordinate targets in every World read/copy
projection, preserving their existing IDs, names, folders, expiry and coordinates. New writes store durable targets.
No schema migration is required.

`beyonce.BookmarkScanResult(systemID, name, note, resultID, folderID, expiry, subfolderID=...)` accepts native signature
labels and the EveJs numeric-site compatibility form. Public anomalies can be saved directly; signatures require
that selected pilot's authoritative 100% resolution and a current live site. Unknown, unresolved, expired or
wrong-system results, foreign folders, malformed arguments and forged coordinate keywords reject without creating
bookmarks. Both creation paths preserve the native eight-value reply and existing expiry/subfolder behavior.

References: installed EveJs **261108.1**, `ship/beyonceService.js` SHA-256
`5c13b78749bd02c31d7844d631fc88b818b299deff4ac49058a860eeb3f9027d`, and
`bookmark/bookmarkTargetResolver.js` SHA-256 `e878c8c807aabe5161f719c1c31b03934c089b34fe08203a2f60b9d89ebf649c`.
The installation has no Git metadata. Inert inspection of pinned build **3662168**, archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, checked
`bookmarkSvc.ACLBookmarkLocation` and `ACLBookmarkScanResult`: structures use the static service, ordinary visible
objects use the bound park, and scan results use the six positional arguments above.
[EVE University bookmarks](https://wiki.eveuniversity.org/Bookmarks) and
[mining bookmarks](https://wiki.eveuniversity.org/Mining#Bookmarks) describe the saved-location and asteroid workflows.
Existing Blue serialization and navigation are reused; no codec or Destiny wire format changes.

**Automated validation:** Tool/solution restore, solution build (zero warnings/errors), both Python policy suites
(8 catalog and 9 formatting cases), formatting verification (1,689 files and the 140-column check),
UTF-8/newline/trailing-whitespace checks, new documentation links/anchors and diff checks passed.
Final filter `FullyQualifiedName~BookmarkServiceTests|FullyQualifiedName~PilotBookmarksTests|FullyQualifiedName~ProbeScanningTests|FullyQualifiedName~CooperativeFleetTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting`,
with `xUnit.MaxParallelThreads=4`, passed **138 cases in 115.29 seconds**; the complete sequence took **218.56 seconds**.
The exact development filter
`FullyQualifiedName=Eden.Protocol.Tests.PilotSessions.BookmarkServiceTests.VisibleObjectBookmarksSaveCoordinatesAndRemainWarpableAfterTheObjectDisappears`
passed three object-category cases; a combined bookmark/new-scan development filter passed 26 cases.
Coverage checks asteroid/scenery/structure coordinate capture, legacy reads/copies, creation and warp after object
removal/reopen, native structure dispatch, off-grid/unknown rejection, invalid typed targets, native string and numeric
scan IDs, subfolders/expiry, unresolved/expired signatures, foreign folders and forged-coordinate rejection.
Existing static locations, personal/fleet warps, fitting/probe rules and session routing remain covered by the affected filter.
No full .NET suite was requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Bookmark an asteroid, warp away and return; bookmark a resolved signature from scan results.

## Aligning and native autopilot, November 11, 2026

Build **3662168** owns route selection, waypoints, autopilot toggling and the timer that chooses warp, approach, jump and
final station docking. Eden now accepts its missing `beyonce.CmdAlignTo(dstID=..., bookmarkID=...)` and
`beyonce.CmdWarpToStuffAutopilot(destinationID)` requests. No parallel server route controller is required.

Align takes no positional arguments and exactly one positive item/bookmark ID; the other native keyword may be None.
It resolves local static/global celestials or visible navigation contacts, and personal bookmarks through the existing
access, active-folder and expiry checks. Remote-system and map-only bookmarks reject. A typed gameplay operation sets a
fixed heading toward the resolved position and full throttle, retaining current velocity/inertia. It cancels following,
does not start warp, and publishes ordinary `GotoDirection`/`SetSpeedFraction` commands to owner and observers. Stop and
subsequent warp reuse the existing navigation state, including alignment readiness and travel restrictions.

Autopilot warp takes one item ID and no service keywords. Its destination must exist in the current system. It enters the
ordinary authoritative warp path, including range checks, tackle, cloak, crimewatch, mission redirects and stable retry
handling. The client then issues existing `CmdFollowBall`, `CmdStargateJump` and `CmdDock` calls as distance permits.
Gate stand-off comes from saved `Navigation.AutopilotGateLandingMeters` (default **15000**, supported **0–100000**).
Other autopilot destinations request **15000** metres. Existing hull clearance, landing offsets, gate activation range and
station docking range still apply. Settings are available under **Advanced → Navigation**, stage for restart, round-trip
through imports/exports and revision comparisons, and default safely for old documents without the new group.

Sources: inert inspection of the original pinned `code.ccp`, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, specifically
`eve/client/script/ui/services/menusvc.pyj` (`MenuSvc._AlignTo`) and
`eve/client/script/parklife/autopilot.pyj` (`AutoPilot.Update`, `AP_WarpToDestID`).
[EVE University advanced piloting](https://wiki.eveuniversity.org/Advanced_piloting_techniques) describes alignment and
[travel tips](https://wiki.eveuniversity.org/Tips_for_New_Players#Don't_use_autopilot) describe the 15 km gate approach.
[Carbon Destiny Ballpark.cpp revision 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)
confirms `GotoDirection` normalization, distant Goto mode and existing speed/warp behavior. The local older-client evejs
reference was consulted for method ownership only; its AGPL implementation was not copied. No client Python was executed.

**Automated validation:** Tool/solution restore and final solution build passed (zero warnings/errors; build **1.35 seconds**).
The affected filter below passed **205 tests**, with **110.35 seconds** from runner start to finish, after integration with
main `446ef27c`. Both Python policy suites passed (8 catalog checks in 2.795 seconds; 9 formatting checks in 0.071 seconds).
Formatting verification passed for 1,677 files and the 140-column policy. Local documentation links, encoding, whitespace
and diff checks passed. No full .NET suite was requested or run.

```text
FullyQualifiedName~AutoNavigationTests|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~FlightBoundaryTests|
FullyQualifiedName~TypedFlightTests|FullyQualifiedName~GateTravelRulesTests|FullyQualifiedName~BookmarkServiceTests|
FullyQualifiedName~PilotBookmarksTests|FullyQualifiedName~WorldSettingsPageTests|FullyQualifiedName~WorldConfigurationTests|
FullyQualifiedName~WorldTuningTests|FullyQualifiedName~CooperativeFleetTests|FullyQualifiedName~TackleTests|
FullyQualifiedName~SpatialModuleSessionTests|FullyQualifiedName~MapNavigationTests|FullyQualifiedName~ServerServicesTests|
FullyQualifiedName~AdministrationComponentTests
```

Join those lines without whitespace to reproduce the filter. Exact-method development began with
`FullyQualifiedName~AutoNavigationTests.AlignRequestUsesExclusiveNativeKeywordsAndAutopilotUsesOneItemId`.
New coverage includes exclusive native keywords, invalid points, full throttle without velocity reset, pre-aligned warp
entry, owner/observer courses, stopping, personal static/point bookmarks, bookmark rejection, gate distances **0/15000/100000**,
warp retries, approach, two gate transfers, final station docking, reopened saved locations, warp disruption, form bounds,
revision comparison, legacy imports and restart-only activation. Earlier development runs failed on fixture expectations or
were interrupted during travel catch-up; no pass is claimed for those runs. The final route fixture uses real durable
position/gate/dock operations and typed catch-up motion; existing affected flight tests cover shared-world movement.

**Live acceptance:** Not performed; agent client testing is disabled. Native controls, route timer and rendering remain unverified.

**Optional maintainer checks:** Align to a gate/bookmark and stop; enable autopilot on a multi-system station route;
save a different gate distance, restart and compare the next gate landing.

## Insider QA tab, November 21, 2026

The reported **Invalid Packet Destination** named `inventoryAssetHoldingMgr.is_item_validation_enabled`. In build **3662168**,
`InsiderService.QAMenu` calls `assetholding.client.qa.get_insider_qa_menu` synchronously. The menu immediately reads both
`is_item_validation_enabled()` and `is_item_failure_enabled()` through `AssetHoldingService.remote_inventory`. The initial
Python booleans are True and False respectively. The menu inverts the validation result to label its bypass switch. The setters
`set_item_validation_enabled(bool)` and `set_item_failure_enabled(bool)` return Python None. The server checks the authenticated
QA role and pilot selection. Connection-local flags model the entitlement QA switches. Eden's ordinary inventory validation,
consumption and creation use their normal rules.

The **Jump Clones** callback invokes `jumpCloneSvc.ResetLastCloneJumpTime()` through the current location moniker. Eden clears the
selected pilot's saved timer in a resident transaction and delivers `OnJumpCloneCacheInvalidated` after commit. The existing
checkpoint projects that change. Only the QA role can reset the timer. Other server-backed entries, including the home-station
remote-office timer, HyperNet seeding and the redeemer's test-token batch, require mechanics outside this implementation.

Source evidence comes from inert inspection of `eve/devtools/script/insider.pyj`, `assetholding/client/qa.pyj`,
`assetholding/client/assetholding_svc.pyj` and `eve/client/script/ui/services/clonejumpsvc.pyj` in the staged archive. The SHA-256 is
`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. The older EVE.js **261108.1** release was checked for its
connection-local toggle behavior and its jump-clone reset in `server/src/services/inventory/inventoryAssetHoldingMgrService.js`
and `server/src/services/station/jumpCloneRuntime.js`. Ordinary cooldown behavior is covered in the
[EVE University jump-clone guide](https://wiki.eveuniversity.org/Jump_clones).

**Automated validation** — The exact Asset Holding test passed in 10.84 s and the exact jump-clone reset test passed in 8.82 s.
The combined `InsiderQaTests`, `JumpCloneServiceTests`, `Persistence.JumpCloneTests` and
`Hosting.ServerServicesTests` filter passed all 29 cases in 15.11 s. It covers selection and authorization, native boolean
and None replies, argument validation, per-connection isolation, location binding, cache invalidation and checkpoint reopen.

**Live acceptance** — Not performed; agent client testing is disabled.

**Optional maintainer checks** — Open Insider → QA while docked, toggle both Asset Holding switches and reopen the menu, then reset an active jump-clone cooldown.

## Insider tools and reward destinations, November 9, 2026

Insider **Tools → Skill Tool** now applies profiles through `slash.SlashCmd('/giveskill me|pilotID skillTypeID level')`.
GMH authority is required; developer accounts include it. Levels zero through five use the published catalog skill's training
multiplier. A missing skill is learned without a book; existing progress is never reduced. Grants preserve unallocated SP and
atomically update skills, GM history event **39**, training deadlines and the persisted revision. Satisfied queue levels disappear;
remaining levels retain active/paused status subject to the existing clone-grade rules. Self grants refresh skills, brain,
fitting/navigation attributes and queue notifications immediately. Another saved pilot refreshes through its session monitor or
next login. Unknown pilots, unpublished/non-skill types, malformed commands and insufficient roles reject without committing changes.

Type Browser creation previously reused the narrower redemption delivery list, excluding category **5 Accessories** and its
ordinary skill injectors. Creation now also admits starbase equipment, reactions, decryptors, planetary industry items,
special-edition assets, physical SKIN/expert-system/personalization items and colony resources. Cargo, secure, audit-log and freight
containers are admitted by their celestial **group**, without admitting planets or other map objects. Ship packaging, blueprint
originals, quantities, cargo capacity and command roles retain their existing behavior. Creation establishes inventory support;
the item's separate activation, deployment, industry or entitlement mechanic may remain unsupported.

All **59 native fixed SP rewards**, ISK tokens and EverMarks tokens go to **Redeem Items** for the account, through both create and
load actions, including in space. They neither occupy cargo nor immediately credit a pilot. Startup recovery transfers earlier
personal reward stacks in NPC-station hangars and owned-ship cargo into that queue, preserving quantities. Recovery is transactional
and idempotent; inaccessible inventory, escrow, corporate items, singleton and online items are excluded. Existing pending tokens
remain pending. Ordinary skill injectors remain inventory consumables with their existing injection rules.

The maintainer also reported **Unable to acquire server slash command list** on Insider actions. Pinned `svc_slash.FetchRemoteCommandList`
discovers commands by deliberately calling `slash.SlashCmd('/')`, catching a `UserError`, splitting its `reason` at **": "** and
parsing the remainder as a Python list. Discovery now returns `SlashError` with that exact literal-list shape and only the commands
authorized for the caller's roles: `create`, `createitem`, `giveskill`, `load` and `tr` as applicable. Names omit the leading slash,
matching `MatchCmd`. The literal uses fixed server-owned names only. Discovery changes no state and is available during translocation;
unsupported mutations still reject. This is a required native discovery error response, not an ordinary command failure.

Evidence: read-only inspection of build **3662168**, archive SHA-256
**37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, confirms `insider.InsiderService.ToolMenu`
opens `trainer`; `svc_trainer.TrainerService.ApplyProfile` sends `/giveskill %s %s %d`; `Profile_ToCurrentCharacter` uses `me`;
and `appConst.skillEventGMGive` is **39**. The catalog identifies injector group **1739**, category **5**. The same archive supplied
`SlashService.FetchRemoteCommandList` and `MatchCmd`. No client Python was executed and no client patch is required.
[EVE University test-server setup](https://wiki.eveuniversity.org/SingularitySetup) supplies gameplay context for testing supplies
and accelerated skills, rather than privileged GM semantics.
[Carbon Blue at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/tree/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae)
was consulted for engine scope; existing wire, transport and Destiny adapters are reused without engine-format changes.

**Automated validation:** The combined milestone's filters, results and limitations are recorded in the
[redemption correction](characters.md#native-redemption-pairs-and-batched-training-queues-november-9-2026).

**Live acceptance:** Not performed; agent client testing is disabled. Maintainer screenshots and logs describe pre-fix failures.

**Optional maintainer checks:** After restarting the server, create/use a normal injector, redeem recovered SP rewards and apply a Skill Tool profile.

## Native Type Browser item creation, November 8, 2026

The native Insider Type Browser already searches the installed type catalog, expands categories/groups and offers type context menus. Eden now handles its inventory creation actions through the single selected-pilot `slash.SlashCmd` owner, `DeveloperCommandHandler`. No client files or browser UI are changed.

Pinned build **3662168** inert bytecode inspection of `eve/devtools/script/svc_typebrowser.pyj` shows `TypeDBEntry.GetMenu` delegates to `menusvc.GetGMTypeMenu`; the individual menu emits `/create <typeID> <quantity>` and `/load me <typeID> <quantity>`. Group actions emit `/createitem <typeID> <quantity>` and `/load me <typeID> <quantity>` once per type. `svc_slash.cmd_createitem` also forwards the numeric type and quantity. Source archive SHA-256: **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. The client was inspected as data; its Python was never executed.

`/create` and `/createitem` require WORLDMOD and a docked pilot, delivering to that pilot's current station Item Hangar. `/load me` requires GML or GMH and delivers to the active ship's cargo while docked or in space, with the existing fitted cargo capacity and packaged hull volumes. Quantity defaults to one and must fit a positive signed 32-bit integer. Commands reject extra arguments, other subjects, unknown types, null characters, excess command length, stack overflow, stale active ships and insufficient cargo capacity before committing any item change. An in-progress translocation blocks creation until the transition completes. These destination, role and capacity choices are Eden developer-tool policy.

Physical inventory categories and original blueprints can be created, including packaged ship stacks. Creating a type does not admit its hull for assembly, its module for fitting or its behavior for gameplay. NPC/entity types, map objects, SKIN licenses and other noninventory types reject. The separate `/spawn`, `/spawnN`, `/entity deploy`, `/fit` and `/unload` actions remain unsupported. Group creation is a sequence of independent native calls; a failed type does not roll back earlier successful types.

Creation merges into the oldest compatible packaged stack under the existing world transaction and identity allocator. The reply is the resulting 64-bit item identity. `OnItemChange` reports the old quantity for merged stacks and the old location/stack size for newly inserted stacks. Original blueprint creation also sends `OnBlueprintsUpdated`. Items persist through ordinary reopening and resident-world shutdown checkpoints. Wallets, markets, skills, ownership of existing ships and fittings are unaffected.

Gameplay reference: [EVE University Singularity setup](https://wiki.eveuniversity.org/SingularitySetup) documents testing supplies and player slash commands; it does not establish privileged GM command semantics. The pinned client establishes the actual Type Browser call strings. [Carbon Blue at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/tree/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae) was consulted for engine scope. This change reuses Eden's existing native inventory row and notification adapters and changes no Blue codec, transport or Destiny behavior.

**Automated validation:** Feature validation passed in **91.01 seconds**: pinned tool restore, solution restore/build (zero warnings/errors), **108 focused .NET tests** (about 65 seconds), **8 catalog-policy tests**, **9 formatting-policy tests**, full formatting/width verification and `git diff --check`. Changed documentation links, whitespace and final newlines also passed. Exact initial filter: `FullyQualifiedName=Eden.Protocol.Tests.Inventory.ItemSpawningTests.NativeBrowserCreatesStacksAndPackagedShipsWithInventoryNotifications`. Focused coverage includes item creation, packaged hull assembly, blueprint notifications, permissions, malformed requests, cargo boundaries, overflow rollback, another pilot's unchanged inventory, reopened saves, resident checkpoints and existing translocation/inventory dependencies. The full .NET suite was not requested or run.

Integration with main `a89f9863` also passed the same **108 focused tests** (about 49 seconds), both policy suites, tool/solution restore, the zero-warning solution build and formatting verification in **76.45 seconds**. The documentation-index merge retained both milestone records.

Final focused filter:

```text
FullyQualifiedName~Eden.Protocol.Tests.Inventory.ItemSpawningTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.TranslocationTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotInventoryTests|FullyQualifiedName~Eden.Protocol.Tests.Persistence.PilotFleetTests|FullyQualifiedName~Eden.Protocol.Tests.Docking.TypedInventoryTests
```

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Open Insider's Type Browser on a developer account; create a small item stack and packaged hull, then check its native inventory display. In space, load a small cargo stack and check the displayed hold usage. Native rendering and input remain unverified.

## Native slash command audit

This baseline audit covers Eden at `f319f8ef`, the signed build 3662168 archive, and the older EVE.js 261108.1 reference.
The baseline accepted six command names for selected pilots through `slash.SlashCmd`. Sending `/` yields the role-filtered
`SlashError` discovery list, which the stock console parses. [Dispatcher](../../src/Eden.Protocol/Development/DeveloperCommandHandler.cs)
· [Discovery](../../src/Eden.Protocol/Development/DeveloperCommandList.cs)

See [current implementation and open gaps](#native-slash-implementation-status) for changes since the audit.

| Implemented command | Accepted form | Authority |
| --- | --- | --- |
| `create`, `createitem` | Numeric type ID and optional quantity, delivered to the current docked hangar | World Modifier |
| `load` | `me`, numeric type ID, optional quantity, delivered to active ship cargo | Low or High GM |
| `giveskill` | `me` or pilot ID, numeric skill ID, level 0–5 | High GM |
| `tr` | `me` and an existing numeric destination ID that the resolver supports | Low GM or World Modifier |
| `structure` | State, operating timer, deploy timer, unanchoring start/cancel/timer, abandonment timer | High GM |

### Stock controls with missing or partial server support

| Stock control | Pinned command or route | Eden gap and owning gameplay |
| --- | --- | --- |
| Moon planner GM buttons | `/extraction advance mid`, `stop`, `ready`, `decay` from `moonmining/scheduling.AddGMButtons` | No slash binding. The pinned buttons check Low GM or World Modifier and omit the structure ID. Resolve the controlled/docked refinery, rebase the extraction timestamps together, preserve yield and use the regular fracture and observer paths. `stop` moves the chunk to the stage just before ready-to-fracture. [Manual extraction](structures.md#manual-moon-extraction) |
| GM: Set Skyhook State | `/skyhook state <id> <state>` from `menusvc.GetGMMenu` | Needs a Skyhook-specific combat state, deadline and slim update. The pinned states are 0 and 210–214. Eden publishes 210 for its resource-managed Skyhook slim metadata. [Skyhook authority](sovereignty.md) |
| GM fit, unload and online, DNA/Copycat, fighter-bay and ammunition menus | `/fit me <type> [quantity] [flag=N]`, `/unload me <item-or-type-or-all>`, `/online <me-or-id>`, `/getshipsetup <id>`, `/copyship <id> 1` | Neither ship creation nor cargo loading completes these flows. The native fitting, ship resource and fighter owners supply boundaries for equipment, charges, drones, fighter bays, capacity and observer changes. The Type Browser's repeated fit action runs through the client's local `/loop`. [Fitting](fitting.md) |
| GM repair, remove and attribute tools | `/heal <id>`, `/heal me capac=1`, `/heal <id> 0`, `/repairmodules`, `/dogma <target> <attribute> = <value>` | Missing. Module repair, hull/charge state, deliberate destruction and typed debug overrides are distinct operations. The same `heal` family is used for repair and for zeroing health. [Fitting](fitting.md) |
| Type Browser scene controls and Insider entity spawner | `/spawn`, `/spawnN`, `/entity deploy`, `/unspawn`; grid/QA extensions use `/fetch`, `/chowner`, `/kill`, and `/nuke` | Missing. Physical stack creation covers the browser's Create and Load buttons. Scene commands need per-family NPC, ship, deployable and inventory authority with separate rules for create, retire and normal destruction. [Item creation](#native-type-browser-item-creation-november-8-2026) |
| Skill info and console skill tools | `/removeskill`, `/givestarterskills`, `/randomizeskills`, `/skillscopy`, quoted targets forwarded by `giveskills`, and `/giveskill <target> super 5` | Numeric Grant and Skill Tool profile application work. Quotes, name targets, tier groups and the removal/copy/reset operations are missing. Removal must reconcile saved training, the queue, history, prerequisites and active skill effects. The native `noob` wrapper sends `/removeskill <target> all`. [Skill profile support](#insider-tools-and-reward-destinations-november-9-2026) |
| Character creation image picker | `/create <typeID> 1 <stationID>` from `eveImagePicker.GMCreateItem` | The fourth token is rejected by the two/three-token item grammar. The native call also refreshes available appearance types after creation. Verify when this UI has a selected pilot before choosing its routing phase. |
| GM / WM travel and console travel helpers | `/tr me <id>`, `/tr me me offset=...`, `/tr me pos=...`, `/tr <pilotID> me noblock`; the warp-vector tool uses `/getpos` and `/warptopoint` | Ordinary numeric GM travel works for supported destinations. Position/offset, other-subject, mass move and point tools are absent. A direct Upwell structure ID has no resolver branch. A target pilot docked in an Upwell structure currently resolves through the ship's saved NPC `StationId`, since the resolver ignores `StructureId` and docking sets that field independently. [Resolver](../../src/Eden.World/Flight/PilotTranslocationTargets.cs) · [Structure docking](../../src/Eden.World/Docking/SqliteWorld.Structures.cs) |
| Legacy starbase tools | `/pos anchor`, `unanchor`, `online`, `offline`, `fuel`, `reinforce`, `interrupt` from `GetGMStructureStateMenu` and `svc_poser` | Requires the legacy POS lifecycle. Eden's player Upwell implementation uses the separate modern state machine. [Structure scope](structures.md#implemented-structure-foundation) |
| GM kill-right and bounty tools | `/killright <arguments>` from `svc_slash.cmd_killright`, `bountyProxy.GMReimburseBounties` and `GMClearBountyCache` | The kill-right wrapper forwards free-form arguments and its full GM grammar is unresolved. The historical-bounty option supports [staff cache clearing](combat.md#player-bounty-cache-control) and [reimbursement of verified retired-character pools](combat.md#staff-reimbursement-of-retired-character-bounty-pools). |
| GM chat moderation | `/baniskspammer <pilotID>` and `/gagiskspammer <pilotID>`; ordinary reporting calls `userSvc.ReportISKSpammer` | All three server actions are absent. Reporting, chat restrictions and account sanctions need distinct authority and persistence. |
| Console diagnostics | `/reportdesync` from `svc_console.cmd_reportdesync` | Client collection has a separate server call. Eden has no handler for the command. |

The pinned missing-fitting dialog's **GM Create All** and **GM Load All** use the supported
`/create <typeID> <quantity>` and `/load me <typeID> <quantity>` forms. The **QA Create Missing** button in
MultiFit follows the capability path below.

Additional pinned QA callers include `/dailygoals expire|regen`, `/assetholding expire`, `/expertsystem add|remove`,
`/freelanceprojects progress`, `/communitycampaign add_objective_progress`, `/seasons challenge update|expire`,
`/moonmine chunkmove`, `/asteroid rewards`, `/bp`, `/setstanding`, `/dogmaupdate`, `/sessionchange`
and `/behavior` debug operations. The `/spacecomponent` family covers reinforcement, phase transitions/stabilization,
filament ship eligibility, mineable state/efficiency, breach-point asteroids and dungeon fractures. These are callers for
individual gameplay features. The pinned client also has QA helpers that construct commands from runtime data, so the audit
cannot recover an exhaustive list of CCP server-only verbs or all subcommand grammars.

### Related routes, authorization and discovery

- The pinned chat handlers try the public-QA client allowlist before their normal `ROLE_GML | ROLE_LEGIONEER` slash gate.
  The allowlist contains `moveme`, `copyskills`, `copyships`, `boostsov`, `booststandings`, `giveitem`,
  `shipcloak`, `shipuncloak`, `mycharid`, `giveallskills`, `givetesteventskills`, `omega`, `alpha`
  and `completeextraction`. Eden lacks `publicQaToolsServer.SlashCmd` and `MoveMeTo`, and intentionally returns false for
  `CanGiveItemForMultifit`. The Move Me picker sends a system name to its own RPC. Treat the allowlist as a client routing fact,
  with server-side policy for each operation. CCP's Singularity skill copy depends on a TQ snapshot Eden has no source for.
  [MultiFit capability](fitting.md#multifit-item-creation-capability-november-9-2026) · [CCP Singularity commands](https://support.eveonline.com/hc/en-us/articles/13172436309020-Singularity-Player-Commands)
- The client handles slash matching, abbreviations, aliases and loops locally. A leading `//` bypasses local matching and
  forwards a single-leading-slash command to `slash.SlashCmd`. The pinned `ReportSlashCommandUsage` call publishes a client
  telemetry event. EVE.js additionally exposes a server logger with the same method name, with no demonstrated pinned RPC
  dependency. Local chat emotes and keyboard shortcuts sit outside Eden's server slash registry.
  [CCP 23.02 changes to chat shortcuts](https://www.eveonline.com/news/view/patch-notes-version-23-02)
- Dispatch and discovery currently enumerate supported names and roles separately. Unsupported verbs fall into the translocation
  branch and return travel usage or an authorization error about travel. The console would benefit from one role-aware command
  registry, command-specific usage, a bounded parser for confirmed quoted arguments, and a distinct unknown-command response.
  Numeric IDs and authenticated account roles can remain explicit at each operation boundary.
  [Dispatch](../../src/Eden.Protocol/Development/DeveloperCommandHandler.cs) · [Discovery](../../src/Eden.Protocol/Development/DeveloperCommandList.cs)
- The client RPC inventory has 111 indexed sites for `slash.SlashCmd` and one for `publicQaToolsServer.SlashCmd`.
  Its candidate for the former still names the retired `TranslocationHandler` and it labels
  `CanGiveItemForMultifit` missing. Literal-string and local-wrapper inspection found additional callers, including all four
  moon buttons. The generated index is an RPC starting point. [Client route inventory](../client-routes/README.md)
- Eden mod commands use selected-pilot `edenMods.Execute` with a mod ID and command name. They have an independent protocol
  and do not participate in native slash discovery. [Mod command handler](../../src/Eden.Protocol/Modding/ModCommandHandler.cs)

### EVE.js comparison inventory

The local EVE.js 261108.1 advertised list includes 195 distinct names after resolving its four spread arrays. Six names overlap
Eden. The following 189 are absent as Eden slash names. These include the native gaps above and emulator-specific testing
presets, diagnostics, aliases and economy shortcuts. The names alone do not establish stock-client requirements or equivalent
semantics for the six shared commands.

~~~text
abyssaldebug abyssallayout abyssalrescue abyssalstatus addcorpevermarks addevermarks addisk addlp addplex allskills
allskinr allskins announce autocannon autosov backintime basilisk blue bookmarkauto bp bpauto calauto capnpc
capnpcclear capnpcfighters capnpchome capnpcinfo capnpcperf capnpcsignoff capnpcstatus capnpcsuper capnpctarget
cburst celestial ceq commandlist commands concord container container1 copyship corpcreate corpevermarks cwatch
deadwarp deathstructure deathtest deer_hunter dirt dmg dock dogma drifter effect entity events evermarks ewar
expertsystem expertsystems extraction fetch fire fire2 fit fullstandings gateconcord gaterats gateskin getshipsetup
giveitem giveme gmships gmskills gmweapons grantalliancelogo grantcorplogo grantshipemblem guardian hangar heal
heavy help hybrids interference invu item iteminfo jetcan joinalliance keepstar killmark killmarks laser lasers lco
lesmis light loadallsys loadsys lp mailme maxagentstandings miner minerals miningreset miningstatus missioncomplete
mnpc motd naughty npc npcclear npcminer npcmineraggro npcminerclear npcminerhaul npcminerpanic npcminerresume
npcminerretreat npcminerstatus npctest npctest2 npcw online orbitals orca overlayrefresh pos probe probe2
projectiles prop railgun red removeskill repairmodules reportdesync reprocesssmoke rocket rr secstatus session
setalliance setcorpevermarks setevermarks setisk setlp setplex setstanding ship sigs sigscan skinr solar sov sovauto
spawn spawncontainer spawnn spawnsite spawnwreck suicide supertitan supertitanshow sysjunkclear teal tele testclear
tidi titansupershow torp trig trigspawn typeinfo unfit unload unspawn upwell upwellauto wallet war where who wnpc
wormhole wormholes wreck yellow
~~~

Additional literal dispatch names absent from that list: `chowner`, `fireshow`, `gate`, `gateshowcase`, `giveskills`,
`isk`, `removeskills` and `voidreplay`. This count uses the advertised list and literal dispatch names. It omits dynamically
constructed aliases and subcommands. For implementation order, start with the native moon buttons, then fit/unload/online and
skill-tool variants with existing owners. Skyhook states need a real Skyhook battle lifecycle and should follow that gameplay work.
The public-QA route is a separate test-world policy decision.

Audit inputs were disassembled as data. The build 3662168 archive SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
The native entry points above were checked in `svc_slash.pyj`, the two chat handlers, `publicQaToolsClient.pyj`,
`menusvc.pyj`, `structuremenu.pyj`, and the named menu/tool modules. The local EVE.js package has no Git revision.
Its source fingerprints are:

- `services/chat/chatCommands.js`: `e8d294cc1a971f7b1a5cb3b42c7a6d28ce0ffcac1885fdae811240f27b662805`.
- `services/admin/slashService.js`: `614b6a2333427a9fe0a122bf0bebec69f6744fa2f0030ed2acdc32414c247e5e`.
- `services/support/publicQaToolsServerService.js`: `055c40ac7be99ac798bc132803606853bd2a0a974b3ea8ab9091b97cf245f066`.
- `services/structure/moonExtractionsService.js`: `b1661be2d68e60da6f2701a46d04d807a6d050a276e96b200ceacb7589479393`.

**Automated validation:** The exact `DeveloperToolsTests.SlashDiscoveryReturnsNativeRoleFilteredCommandList` filter passed
6 cases in 11.22 s. The combined `StructureGameMasterTests`, `MultifitCapabilityTests` and
`DeveloperToolsTests.InvalidSkillGrantsLeaveSavedStateUnchanged` filter passed 17 cases in 13.79 s. The builds passed without
warnings or errors. Missing routes and argument variants were classified by static comparison.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** None.

## Native GM extraction and travel commands

The four native moon planner buttons send `/extraction advance mid|stop|ready|decay`. The authorized selected pilot supplies the refinery
through the docked or control context. The resident owner checks that the pilot is still docked there, then advances the start, ready
and auto-fracture deadlines together. The operation keeps the extraction length and yield and publishes the updated native planner
event. The regular fracture path creates the ore field. The reference stop and decay previews place their deadlines one minute and
five seconds ahead, respectively. [Manual moon extraction](structures.md#manual-moon-extraction)

The QA warp vector tool can read the current position with `/getpos` and send `/warptopoint x y z` through the normal warp authority.
`/stop` uses the flight stop operation. The GM travel handler accepts the supported self coordinate and offset forms
(`/tr me pos=x,y,z`, `/tr me offset=x,y,z` and `/tr me me offset=x,y,z`). It resolves direct Upwell IDs to arrival positions
and follows a docked pilot to their actual Upwell structure. The separate Move Me picker sends an exact solar system name through
`publicQaToolsServer.MoveMeTo` and uses the existing authorized session handoff.

The command parser accepts quoted arguments, so the stock skill wrapper's quoted `me` and numeric pilot IDs work for
`/giveskill`. The character appearance picker can supply the current hangar as the fourth token in `/create`. The item store
checks the specified hangar against the active ship in the same transaction. The parser and discovery response share their role
registry. The [slash audit](#native-slash-command-audit) records the pinned client modules and EVE.js fingerprints.

**Automated validation:** The exact `MoonExtractionTests.NativeMoonButtonsAdvanceOneSavedTimelineAndKeepTheExtractionYield` check
passed in 18.74 s. The affected `TranslocationTests`, `DeveloperToolsTests`, `ItemSpawningTests`, `MoonExtractionTests` and
`StructureGameMasterTests` filter passed 160 cases in 208.39 s. The solution build had zero warnings and errors.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Use the four GM buttons on a running refinery extraction and verify the planner countdown.

## Native GM fitting and Skyhook commands

`/fit me <type> [quantity] [flag=N]`, `/unload me <item|type|all>`, `/online me|activeShipID`, and
`/getshipsetup me|shipID` use Eden's resident fitting and inventory owners. Fit takes matching cargo equipment if present
and creates any missing modules. Ammunition uses a fitted slot and the ordinary magazine rules. The drone and fighter variants
place stock in the matching bay within its capacity. Onlining follows skill, CPU and power checks. Unload returns equipment and
loaded charges together to the docked hangar or ship cargo. The GM unload path preserves removed rigs. The reply from
`getshipsetup` is the legacy `DNA:` string expected by the pinned DNA and Copycat tools.

`/skyhook state <itemID> <state>` accepts the pinned six orbital states, 0 and 210–214, through the GM menu's Low GM or
World Modifier gate. It edits the existing resident structure battle and publishes `skyhook_state`, `skyhook_timer` and
`skyhook_damage` to in-space observers. The corporation directory uses the same state mapping.

The [slash audit](#native-slash-command-audit) identifies the client menu and DNA call sites in build 3662168. The EVE.js
261108.1 `fitModule.js`, `unfitModule.js`, `onlineModules.js`, `shipSetup.js`, and `planetOrbitalReinforcement.js`
files supply the comparison behavior. [Fitting context](https://wiki.eveuniversity.org/Fitting_ships)

**Automated validation:** The two exact stock fitting and Skyhook command checks passed in 20.36 s. The 26-case follow-up
covered fitting application, ammunition restart, sovereignty boundaries, structure GM handlers, and exact slash discovery
in 19.96 s. The solution build and formatting checks passed.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Exercise the Type Browser's Fit and Unload actions, then select a Skyhook operating state.

### GM fit menu single execution

Build 3662168 `menusvc.pyj` (`GetGMTypeMenu._wrapMulti`, line 1016) defaults the GM fit action to one
`/loop` iteration. The local `svc_slash.pyj` `cmd_fit` forwards the request to `slash.SlashCmd` and returns its reply
(bytecode offsets 220–257). `_SlashCmd` returns a truthy hook reply at offsets 909–921 and sends the original command remotely
at offsets 1030–1051 when the hook reply is falsey and fallthrough is enabled. Eden's Python None reply therefore triggered
a second fit. A successful `/fit` now returns `Ok`, so each iteration fits its requested quantity once.

The bytecode was inspected from stock `code.ccp` SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`.
The local EVE.js `fitModule.js` snapshot (`1D9AF3583A6F`) returns a fitting confirmation that `slashService.js`
(`DE68B40D7E5B`) forwards as a nonempty reply.

**Automated validation.** `NativeFitAcknowledgesTheLocalHookAndFitsOneModule` reproduced the falsey reply before the change
and passed in 11.57 s afterward. The five-case GM fitting, ammunition restart, and Type Browser inventory filter passed in
15.77 s. The solution built with zero warnings and errors. Both Python policy suites and CSharpier on the changed C# files
passed. The repository-wide formatting and line-width checks flagged pre-existing issues in other files.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Choose **GM: /fit me this type** on a ship with a free compatible slot and verify one new
module. Repeat with Shift and a quantity of two on a ship with two free compatible slots.

## Native GM skill and desync commands

High GMs can use `/giveskill <pilot> <skill|all|super> <level>`, `/removeskill <pilot> <skill|all>`,
`/givestarterskills <pilot>`, and `/skillscopy <source> <destination>`. Pilot and skill selectors accept exact names,
numeric IDs, and `me` for the current pilot. The two bulk grant presets select published skills or include unpublished
catalog skills with a valid training rank. Starting skills come from the recipient's race. Copy grants the source's
completed levels without reducing the recipient's existing progress. The regular grant path settles active training first.

Skill removal settles earned training, clears the recipient's queue and records the native `skillEventSkillRemoved`
history event 177. Build 3662168 `skillsvc.OnServerSkillsRemoved` deletes cached skills when `trainedSkillPoints` is negative
and the virtual level is absent. Eden publishes that entry for previously reported skills plus the updated queue and brain.
Changes share the resident transaction and persist through the existing skill checkpoints.

The stock console's `/reportdesync` returns a pair of the visible ball motion map and the current Destiny tick. Each map
entry carries three position and three velocity components. The command uses the session's filtered scene. The pinned
`svc_console.pyj` consumer and EVE.js 261108.1 `reportDesync.js` confirm the reply format.

**Automated validation:** The exact skill lifecycle and position/desync checks passed in 9.81 s. The 65-case
`DeveloperToolsTests`, `FreeSkillPointTests` and position/desync follow-up passed in 45.38 s. The solution build
and formatting checks passed.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Remove a previously displayed skill through the developer console and verify it leaves the skill list.

## Native GM repair commands

Low GMs and World Modifiers can use `/heal me` or `/heal <activeShipID>` to restore their active hull's shield, armor,
structure and capacitor, repair fitted modules and crystals, and clear pending local repair cycles. `/heal me capac=1`
restores capacitor alone. `/repairmodules` repairs fitted modules, and `/heal <ownedModuleID>` repairs one assembled module
aboard the active ship or in its current docked hangar. The resident repair action commits before sending live Dogma and
ship damage updates. Burned-out modules retain their offline state. The destructive `/heal <target> 0` form remains open.

The pinned GM menu uses `/heal <id>` and the pinned Copycat tool uses `/heal me capac=1` and `/repairmodules`.
The EVE.js 261108.1 `shipHealth.js` reference confirms these separate repair paths. Eden also accepts capacitor repair while
docked for administrative use.

**Automated validation:** The exact native GM repair lifecycle passed in 7.15 s. The broader repair, nanite and slash-discovery
selection passed 304 cases in 155.89 s. Its one failure, `AllFiveStaticProfilesHaveImplementedHeatAndRetainExplicitHullDependencies`,
also failed at the same admission assertion on unchanged `main` at `9f1f6f51`. The solution build and formatting checks passed.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Use Copycat's capacitor action and confirm armor and hull damage remain at their previous values.

## Native GM Copycat ship cloning

Build 3662168 `svc_copycat2.DoClonePerfect` checks `ROLE_WORLDMOD` while docked and sends `/copyship <activeShipID> 1`.
Eden copies the owned docked hull into the same hangar with fresh IDs for the ship, fitted modules, ammunition and cargo.
The resident action remaps inventory locations and weapon groups together. It copies item condition, mutations and the
stored shield, armor, hull and capacitor values. Existing contract escrows, blueprints and foreign-owned contents reject the
entire command. Current ship selection, pilot services and module cycles stay with their existing owners. The EVE.js
261108.1 `copyShip.js` and `cloneDockedShipForCharacter` reference confirm the docked source and separate inventory tree.

**Automated validation:** The exact Copycat lifecycle passed in 7.30 s and checked a checkpoint with independently owned
IDs and matching fitted ammunition. The broader developer fitting, MultiFit and command discovery selection passed 29
cases in 15.09 s.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Use Copycat's Clone Perfect and board the resulting ship to inspect the fitting.

## Native slash implementation status

The developer command registry is the source of truth for names and authenticated roles in discovery. The original
structure command supports all four GM menu categories. Native follow-ups added moon extraction and Skyhook states,
fitting, Copycat cloning and repairs, skill grant/removal/copy, self translocation, position/warp/stop, desync reporting,
and the docked image picker's item destination. Public-QA has separate routes for the staff Move Me picker and the
[staff MultiFit batch](fitting.md#native-multifit-create-missing).

| Area | Open pinned-client commands or routes |
| --- | --- |
| Scene management | `/spawn`, `/spawnN`, `/entity deploy`, `/unspawn`, `/fetch`, `/chowner`, `/kill`, `/nuke` and destructive `/heal <target> 0` |
| Dogma, skills and travel | `/dogma`, `/randomizeskills` and `/tr <pilotID> me noblock` or mass translocation |
| World and moderation | Legacy `/pos` starbases, `/killright`, the direct bounty tools, `/baniskspammer` and `/gagiskspammer` |
| QA aliases and feature tools | The remaining public-QA allowlist and feature-specific callers listed in the baseline audit |

Scene commands need entity-family spawn, retirement and destruction owners. Legacy starbase commands target an older
lifecycle. The stock client forwards the kill-right command and several QA presets without specifying their server grammar.

## Runtime TR destinations, November 8, 2026

`slash.SlashCmd('/tr me <destinationID>')` now accepts positive signed 64-bit IDs. Alongside the existing solar systems, NPC stations and normalized catalog celestials, the resolver supports saved pilots, assembled ships outside containers, living NPCs, unexpired wrecks, nondepleted asteroids and deployed drones. A pilot destination uses that pilot's active ship. Docked pilot/ship destinations dock the caller in the same NPC station; space destinations use the resolved position and collision radius with Eden's existing 10 km clearance. The destination pilot, ship and contents are never moved or transferred. Existing authenticated GM/world-mod role and selected-pilot requirements remain in force. Arbitrary coordinates, names, extra flags, stored hulls, inventory-only items and unsupported structures remain outside the command.

Runtime resolution takes the resident world owner before the motion gate and reads a coherent transaction image, projecting current resident movement before inspecting saved rows. Destroyed or retired NPCs, expired wrecks, depleted asteroids and drones without an in-space item location reject before navigation cancellation. Deployed drone radius comes from the exact catalog type; asteroid radius comes from its current saved field state. The same hull/ownership checks and atomic move transaction are retained.

The command captures its destination once. A cross-system space handoff commits that snapshot after the existing three-tick delay, even if the target moves, docks, changes systems or disappears meanwhile. It does not re-resolve a moving target into a different system after announcing the destination scene. Same-system moves, direct station-to-space entry, station docking, observer updates and activity cancellation retain their existing paths. This placement/snapshot behavior is Eden developer-travel policy.

Read-only inert re-inspection of retained build **3662168** menu bytecode under `artifacts/t1-m4-audit/menu-refs` confirms `menusvc.GetGMMenu` emits `/tr me ` plus `mapItem.itemID`, `charID` or `itemID`, and `devFunctions.SlashCmdTr` forwards the string before clearing align targets. The pinned source archive hash remains the historical **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. The currently installed `E:/Eve/tq/start.ini` identifies build **3670638**; inert inspection of that archive (SHA-256 **76E969D2CDE0AC25359F0F9194725F741C5DB5D6C24F552B72B2184457DA6DC4**) independently shows the same menu arguments. No client Python was executed. [Carbon Destiny `Thunkers.cpp` at 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Thunkers.cpp) confirms signed 64-bit ball identities at its Python boundary; existing Blue, session and Destiny wire formats are reused. [EVE University’s test-server guide](https://wiki.eveuniversity.org/SingularitySetup) provides the gameplay context for privileged travel conveniences; it does not specify this GM route or Eden's arrival policy.

**Automated validation.** After integration with `7e794c9`, tool/solution restores and solution build passed with **zero warnings/errors** (**5.94 s**). The final filter `FullyQualifiedName~Eden.Protocol.Tests.Flight.TranslocationTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.FlightSessionTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.StationUndockTests|FullyQualifiedName~Eden.Protocol.Tests.Flight.FlightBoundaryTests|FullyQualifiedName~Eden.Protocol.Tests.Combat.ResidentDroneTests|FullyQualifiedName~Eden.Protocol.Tests.Capsuleers.CapsuleerLockOrderTests` passed **150 tests** in **41.43 s**. Catalog setup (**8**) and formatting-policy (**9**) Python tests passed; formatting verification checked **1,232 files**, and the 140-character width check passed (**17.86 s** for policy/format checks). TRX: `artifacts/feature-tests/results/translocation-final/tests.trx`. The final validation sequence took **65.23 s**. Coverage includes native string/ID dispatch, all added destination families, docked and space origins, same-system and delayed cross-system movement, target movement/disappearance, invalid-target unchanged state, resident drone projection, peer/hull/content preservation, restart, original rollback and role gates. Development began with exact method filter `FullyQualifiedName=Eden.Protocol.Tests.Flight.TranslocationTests.CatalogDestinationsMoveTheSameHullAndPreserveContentsWalletHomeAndRestartState` (**6 passed**, build **11.64 s**, tests **13.21 s**). The new runtime destination method initially exposed an unsupported EF Include projection and an invalid wreck fixture source; both were corrected, and its exact filter passed **8 cases** (build **4.96 s**, tests **8.29 s**). The first translocation-class expansion passed **60 of 61** cases in **33.59 s**; its remaining resident-drone fixture launched five drones while asserting one. Correcting the launch quantity passed the exact resident-position method (build **3.71 s**, tests **5.82 s**). These development results precede integration with `7e794c9`; the final results above cover that integration. No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled. Native rendering, input and gameplay feel remain unverified for the new destinations.

**Optional maintainer checks.** Use the GM menu to TR to an in-space pilot and deployed drone; check station arrival when targeting a docked pilot; check camera/input after a cross-system runtime-target move.

## Direct station-to-space TR, November 8, 2026

The maintainer reports that `d5c19f1` did **not** restore station-origin TR camera input. They also report that **Alt+2 does not restore rotation** and that the space right-click menu cannot be opened. The earlier notification-order correction is therefore not live acceptance of camera recovery.

Additional pinned-client inspection explains why forcing a cinematic camera is unsafe here. `JumpCamera.IsLocked()` returns true. `EveCommandService._IsSpaceCameraSwitchAllowed` rejects a locked camera, including the Alt+2 orbit shortcut, while `InflightLayer.OnActiveCameraChanged` assigns no mouse controller to `CAM_JUMP`. This is consistent with the reported symptoms; the running client's actual camera object was not inspected. A source jump-drive cinematic is unnecessary for a station-to-space GM relocation.

Station-origin `/tr me` now commits the ship directly at its destination and emits one station-to-destination session delta. There is no temporary source undock/ballpark, no queued transfer, and no `JumpDriveOut`/`JumpDriveIn` cinematic on this route. The native `StationToSpaceTransition` can choose its supported undock/registered space camera, and the destination ballpark binds at the destination system ID. The usual arrival protection starts with the first destination state. The undocked task counter commits once with the new position, rolls back with a failed move and does not repeat for a subsequent in-space TR. Inventory notification history retains the actual station as its previous location. Existing unbound/ready space-origin travel retains its separate lifecycle.

Sources: offline inspection of the verified build **3662168** `code.ccp`, SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`, including `ui/camera/jumpCamera.pyj`, `ui/eveCommands.pyj`, `ui/inflight/navigation.pyj`, `ui/view/transitions.pyj` and `ui/view/spaceView.pyj`. [EVE University Camera](https://wiki.eveuniversity.org/Camera) describes normal mouse orbit and the Alt+2 shortcut. Existing session, inventory and Destiny codecs are reused; the unchanged engine reference remains [Carbon Destiny Ballpark.cpp `27ee40b38a563d29054b32f64c3ebc87fabaec1f`](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp). No gameplay Python was executed or client launched by the agent.

**Automated validation:** Tool/solution restore and solution build passed (zero warnings/errors; final build 4.72 seconds). Filter `FullyQualifiedName~TranslocationTests|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~FlightBoundaryTests|FullyQualifiedName~StationUndockTests|FullyQualifiedName~TypedFlightTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~TypedSessionTests|FullyQualifiedName~TaskTrackingTests|FullyQualifiedName~Eden.Protocol.Tests.Maps|FullyQualifiedName~Eden.Protocol.Tests.Hosting.ServerServicesTests` passed **196 tests in 55.99 seconds**. No full .NET suite was requested or run. The new exact-method station regression reproduced the staged source-system behavior before implementation. Corrected cases cover a system destination, a gate, a same-system moon and EIDI-N **30000249** (pinned Z-DO53/Vale of the Silent geography). Authenticated packet coverage binds the destination ballpark, reads cyno-jammer state, checks the destination delta before the successful TR reply, and rejects the old jump-drive cinematic. Persistence tests cover one undock event, no duplicate event, transaction rollback, unchanged contents/hull and reopening; existing NPC arrival-grace tests cover the new direct route. All checks ran on main as requested. Both Python policy suites passed (8 catalog checks in 0.699 seconds; 9 formatting checks in 0.017 seconds). Formatting verification passed for 1,199 files, including the 140-column policy; combined Python/format verification took 18.61 seconds. UTF-8, final-newline, trailing-whitespace, local documentation targets, new section anchors and diff checks passed.

**Live acceptance:** The maintainer reports **"it works now"** after the direct station-to-space route was applied on main. This is maintainer-reported acceptance of the camera/menu correction; the agent did not launch or operate the client. Individual shortcut and space-origin scenarios were not separately reported.

**Optional maintainer checks:** None required for the reported station-origin camera/menu issue.

## Station-origin TR camera sequencing, November 8, 2026

**Superseded for station origins:** The maintainer reports this change did not fix their camera/menu lock. See [direct station-to-space TR](#direct-station-to-space-tr-november-8-2026). The following record is historical evidence for station origins and still describes the unbound-space preparation path.

The maintainer reports that TR from a station into sovereignty nullsec leaves the camera unresponsive. Offline inspection of pinned build **3662168** shows a sequencing race in the source-space bootstrap: Eden's first source `SetState` immediately queued `effects.JumpDriveOut` in the same Destiny update. `michelle.Park.SetState` sends `DoBallClear`, and `GameUI.DoBallClear` starts the asynchronous `_DoBallClear` task. That task finalizes any active space-to-space transition. Meanwhile `JumpTransitionTunnel.Prepare` selects `CAM_JUMP`, and `InflightLayer.OnActiveCameraChanged` assigns no mouse camera controller to that cinematic camera. A source scene reset can therefore overlap the newly started jump transition. Additional source `UpdateStateRequest` replies during departure could also finalize it before destination arrival. This is a protocol-order finding; no client exception trace or live camera recovery was captured.

Queued station/unbound-source translocations now publish the source full state separately. Only after its Destiny notification has been successfully sent may a later Destiny tick start the departure effect and its existing three-tick transfer interval. Failed writes cannot start that interval. Source full-state retries are suppressed after publication and during departure, while the destination still receives its own full state and one jump-drive arrival effect. The ready, already-bound space-origin path retains its immediate departure. Disconnect cancels pending travel and retains the actual source undock position. No database schema, client files, saved camera preferences or sovereignty state change.

Sources: verified `code.ccp` SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`, inspected offline as inert code objects: `remote/michelle.pyj`, `parklife/gameui.pyj`, `environment/effects/Jump.pyj`, `ui/view/spaceToSpaceTransition.pyj`, `ui/view/spaceView.pyj`, `ui/view/transitions.pyj`, `ui/inflight/navigation.pyj` and the undock camera/controller. [EVE University Camera](https://wiki.eveuniversity.org/Camera) establishes the expected mouse orbit controls. The unchanged Destiny snapshot/motion codec was checked against [Carbon Destiny Ballpark.cpp `27ee40b38a563d29054b32f64c3ebc87fabaec1f`](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp). No gameplay Python was executed and no game was launched.

**Automated validation:** Tool/solution restore and solution build passed (zero warnings/errors; final build 5.84 seconds). Final filter `FullyQualifiedName~TranslocationTests|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~FlightBoundaryTests|FullyQualifiedName~StationUndockTests|FullyQualifiedName~TypedFlightTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~TypedSessionTests|FullyQualifiedName~Eden.Protocol.Tests.Maps|FullyQualifiedName~Eden.Protocol.Tests.Hosting.ServerServicesTests` passed **178 tests in 50.06 seconds**, including integration with main `9b30bb1` (loyalty stores). An earlier affected run before that integration also passed 178 tests in 49.89 seconds. No full .NET suite was requested or run. The exact new sequence regression failed for both station and unbound-space origins before implementation, showing a source `SetState` and `TranslocationOut` in the same batch. The corrected regressions check successful source publication, same-tick and later-tick ordering, duplicate source-state suppression, unchanged transfer duration, destination state before the single arrival effect, failed output and disconnect preservation. Existing source-bootstrap tests now use the real notification-flush step rather than treating snapshot construction as client readiness. Both Python policy suites passed (8 catalog checks in 0.665 seconds; 9 formatting checks in 0.019 seconds). Formatting verification passed for 1,199 files, including the 140-column policy; combined Python/format verification took 18.63 seconds. UTF-8, final-newline, trailing-whitespace, local documentation targets, new section anchors and diff checks passed.

**Live acceptance:** Not performed; agent client testing is disabled. Mouse camera input and transition rendering remain unverified; successful packet-order tests do not establish live recovery.

**Optional maintainer checks:** After rebuilding/restarting, TR from a station to nullsec and check camera rotation and context menus without docking; repeat from an already-loaded space scene.

## Sovereignty nullsec cyno-jammer state, November 8, 2026

The maintainer reported `Invalid Packet Destination: Unsupported local call beyonce.GetCynoJammerState` when entering sovereignty nullsec. In pinned build **3662168**, `InfoPanelLocationInfo.DrawClaimableSystemInfo` constructs `sovDashboard.CynoJammerIcon`; `CynoJammerIcon._UpdateFromServer` calls `sm.RemoteSvc('beyonce').GetCynoJammerState()` without arguments or a bound ballpark reference. `UpdateIconState` consumes one value named `onlineSimTime`. `GetJamStatus` maps Python **None** to jammer off; numeric **zero** and elapsed timestamps mean on, while a future timestamp means pending. Returning false or zero would incorrectly indicate an active jammer.

`FlightCallHandler` owns this local state read before the general `beyonce` movement-checkpoint fallback. It requires selected-pilot authentication, rejects service arguments and keywords, and accepts the router's existing `machoVersion` transport metadata handling. It returns successful Python **None** when the service is off. The [resident Tenebrex service](capital-logistics.md#pharolux-and-tenebrex) now supplies the spool deadline and enforces the system's actual jammer state.

Evidence: offline inspection of verified build-3662168 `code.ccp`, SHA-256 `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`, including `sovDashboard/cynoJammerIcon.pyj` and `eve/client/script/ui/shared/infoPanels/infoPanelLocationInfo.pyj`. Gameplay references: [EVE University navigation structures](https://wiki.eveuniversity.org/Navigation_structures#Tenebrex_Cyno_Jammer) and its supporting [CCP Onslaught patch notes](https://www.eveonline.com/news/view/patch-notes-for-eve-online-onslaught). The wire contract comes from the pinned client. No client code was executed. This reuses the existing None adapter; the Blue codec and its [Carbon Blue `af0d65b29f951260ea09140ca11adf5d40566997` reference](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) are unchanged.

**Automated validation:** Tool/solution restore and solution build passed (zero warnings/errors; final build 5.67 seconds). Filter `FullyQualifiedName~Eden.Protocol.Tests.Maps|FullyQualifiedName~Eden.Protocol.Tests.Hosting.ServerServicesTests|FullyQualifiedName~Eden.Protocol.Tests.Exploration.CombatAnomalyTests` passed **25 tests in 14.09 seconds**, including movement/anomaly dispatch through the same flight handler. No full .NET suite was requested or run. The expanded `SovereigntyTests.NativeSovereigntyPanelPacketsReturnUnclaimedSystemInformationWithoutDestinationErrors` exact-method development filter reproduced the destination error before implementation; all five expanded sovereignty cases then passed. An earlier 11-test run covered the initial handler placement; the final 25-test run covers the direct flight-handler read before checkpointing and includes main `5563f1a` (scanners and salvage). Coverage includes exact decoded None, selected-pilot gating, repeated reads, docked/in-space contexts, current and remote nullsec system IDs, malformed arguments/keywords and unchanged saved pilot/notification state. In-space contexts now explicitly carry the requested system ID rather than only changing coordinates. These are automated snapshots and packet exchanges, not live gate-travel acceptance. Both Python policy suites passed (8 catalog checks in 0.666 seconds; 9 formatting checks in 0.018 seconds). Formatting verification passed for 1,194 files, including the 140-column policy; combined Python/format verification took 19.34 seconds. UTF-8, final-newline, trailing-whitespace, local documentation targets, new section anchors and diff checks passed.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Restart the server, enter sovereignty nullsec and inspect the location panel's inactive cyno-jammer status. Native rendering and input remain unverified.

## Sovereignty information tab, November 8, 2026

The supplied screenshot shows the null-security system Sovereignty tab failing on `sovMgr.GetSovStructuresInfoForSolarSystem`. A selected-pilot `SovereigntyHandler` now owns the complete read sequence needed by that tab. Eden has no deployed sovereignty hubs, alliance territorial claims or saved development indices; these replies describe that unclaimed state. This correction does not implement sovereignty deployment, capture, alliance ownership, upgrades or index accrual.

| Native call | Arguments | Reply |
| --- | --- | --- |
| `sovMgr.GetSovStructuresInfoForSolarSystem` | One positive 32-bit system ID | Empty Python list |
| `sovMgr.GetSovStructuresInfoForLocalSolarSystem` | None | Empty Python list |
| `sovMgr.GetInfrastructureHubInfo` | One positive 32-bit system ID | Python None |
| `sovMgr.GetSystemSovereigntyInfo` | One positive 32-bit system ID | Python None |
| `devIndexManager.GetDevelopmentIndicesForSystem` | One positive 32-bit system ID | Integer-keyed dictionary with military/industrial `utillib.KeyVal` records: `points=0`, `increasing=False` |

The router preserves character-selection gating and strips transport metadata such as `machoVersion`. The handler rejects invalid argument shapes, nonpositive/overflow IDs and service keywords, and leaves unknown methods unsupported. These reads do not change saved state or queue notifications. They do not perform catalog existence checks for the supplied system ID.

Inert inspection of pinned build **3662168** `E:/EdenDev/3662168/tq/code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, establishes the contract: `sovSvc.GetSovStructuresInfoForSolarSystem` selects the local no-argument route or the remote one-ID route, then iterates structure records. `sovDashboard.GetSovStructureInfoByTypeID` seeds a default empty hub record before iterating, so an empty list supports the unclaimed tab. `panelSov.PanelSov.Load` then calls `GetSovInfoForSolarsystem` and `GetDevelopmentIndicesForSystem`; the former obtains the military/industrial indices, hub claim time for the strategic index and system ownership. An absent hub/claim is explicitly handled as zero strategic index/no alliance owner. Military/industrial records expose `points` and `increasing` attributes. Catalog `client/dogmaattributes` confirms the keys **1583** (`devIndexMilitary`) and **1584** (`devIndexIndustrial`), now named in `DogmaAttributeId`. No client modules were executed.

Gameplay reference: [EVE University sovereignty](https://wiki.eveuniversity.org/Sovereignty) describes system claims and sovereignty hubs. Pinned-client code and the local catalog establish the wire contract rather than assuming current wiki descriptions match the client. Consulted local [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), `ReadObjectList0` / `ReadObjectDict`, against the reused Blue list/dictionary adapters. No codec or simulation changes were required.

**Automated validation.** Exact development filter `FullyQualifiedName=Eden.Protocol.Tests.Maps.SovereigntyTests.NativeSovereigntyPanelPacketsReturnUnclaimedSystemInformationWithoutDestinationErrors` passed **1 test**, with **10.39 seconds** build / **10.86 seconds** test-command elapsed time. Final root checks passed **65 affected tests** in approximately **7 seconds**, with filter `FullyQualifiedName~SovereigntyTests|FullyQualifiedName~MapStartupTests|FullyQualifiedName~HomeStationServiceTests|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` and `xUnit.MaxParallelThreads=4`. Tool/solution restores, build (**4.50 seconds**, zero warnings/errors), both Python policy suites (**8 catalog**, **9 formatting**), formatting verification (**1,163 files**), documentation links and diff checks passed. Preparation took **17.87 seconds**, and the final build/test/policy/format sequence took **32.63 seconds**, using isolated `artifacts/feature-tests` output. Coverage includes the native packet loading sequence with repeated index/hub reads, decoded list/None/dictionary/KeyVal shapes and numeric keys, selected-pilot gating, docked/in-space reads, current-system and remote null-security IDs, malformed arguments/keywords, unsupported methods and unchanged pilot/notification state. No full .NET suite was requested or run. A running server requires a rebuild/restart to load the correction.

**Live acceptance.** Not performed; agent client testing is disabled. The screenshot records the reported failure, not visual acceptance of this correction.

**Optional maintainer checks.** Restart the server with the updated build and open the Sovereignty tab for a remote null-security system, then for the current null-security system. Confirm the unclaimed status and zero development indices render.

## Null-security system information, November 8, 2026

December 3, 2026 added [CONCORD Rogue Analysis Beacon interference](combat.md#concord-rogue-analysis-beacon) on opted-in hosts.
This record describes the original quiet-map fallback, which remains available to hosts with beacons disabled.

The maintainer's screenshot shows `Invalid Packet Destination: Unsupported local call solarsystemInterferenceMgr.GetAllInterferenceBands` when opening a null-security system's information from the map. The selected-pilot map handler now owns `GetAllInterferenceBands` and `GetLocalInterferenceState`, both without arguments. Eden does not simulate CONCORD Rogue Analysis Beacon (CRAB) interference, so these return an empty Python dictionary and Python None respectively. Unknown methods remain unsupported; positional arguments and service keywords are rejected. Transport metadata such as `machoVersion` retains the router's existing handling.

Inert inspection of build **3662168** `E:/EdenDev/3662168/tq/code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, confirms `infoContentBase.InfoWindowMonolith.update_description_caption_and_sub_caption` requests an interference band for eligible systems. `solarsystemInterferenceSvc.GetSolarSystemInterferenceBand` reads the local state for the current system and otherwise performs dictionary membership/indexing against `GetAllInterferenceBands`; a missing entry or None local state falls back to `INTERFERENCE_BAND_NONE`. Both map interference color handlers iterate the dictionary with `iteritems`. No client modules were executed.

Gameplay reference: [EVE University mobile structures, CONCORD Rogue Analysis Beacon](https://wiki.eveuniversity.org/Mobile_structures#CONCORD_Rogue_Analysis_Beacon) describes system signal interference from CRAB use. This reference explains the mechanic; pinned-client inspection establishes the response contract. Consulted the local [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), `ReadObjectDict` and `ReadObjectList0`, against the unchanged explicit Blue adapters. There are no codec, persistence or simulation changes.

**Automated validation.** The exact development filter `FullyQualifiedName=Eden.Protocol.Tests.Maps.MapStartupTests.NativeMapInformationPacketsIncludeInterferenceWithoutDestinationErrors` passed **1 test** (build **9.92 seconds**, tests approximately **7 seconds**). Final root checks passed **60 affected tests** in approximately **5 seconds**, using `FullyQualifiedName~MapStartupTests|FullyQualifiedName~HomeStationServiceTests|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` with `xUnit.MaxParallelThreads=4`. Tool/solution restores, build (**3.54 seconds**, zero warnings/errors), both Python policy suites (**8 catalog**, **9 formatting**), formatting verification (**1,161 files**), documentation links and diff checks passed. Preparation took **21.00 seconds**, and the final build/test/policy/format sequence took **33.33 seconds**, using isolated `artifacts/feature-tests` output. Coverage extends the native session packet sequence with both interference calls and checks their decoded dictionary/None replies, selected-pilot gating, docked/in-space repeated reads, malformed arguments and keywords, unknown methods, unchanged saved pilot state and absent notifications. No full .NET suite was requested or run. A running server requires a rebuild/restart to load the correction.

**Live acceptance.** Not performed; agent client testing is disabled. The supplied screenshot establishes the original failure, not acceptance of this correction. Native rendering remains unverified.

**Optional maintainer checks.** Restart the server with the corrected build, then open Show Info on a remote null-security system and on the current null-security system from the map.

## NPC visibility after same-system GM translocation

Build 3662168's `Michelle.Park.FlushState` combines commands for the same tick. `Park.RealFlushState` applies `SetState` only when it is the first command and skips subsequent occurrences during dispatch. Eden's same-system TR queued position, velocity and stop commands before its snapshot. The snapshot carried the destination NPCs, so skipping it could leave the pilot on the new grid with the old overview while Eden already counted the new contacts as visible. The handler also released the client's location-bound park reference despite the solar system staying the same. This failure is reproducible from the command order. The original C-7SBM incident lacks a matching native packet or exception capture identifying its precise sequence.

Same-system TR now keeps the bound park and its previously visible contacts, moves the ship, then sends departures and additions for the destination. NPC additions carry the Destiny ball, slim identity and damage state together. The existing eight-tick arrival window now also applies to these transfers. Cross-system transfers load the full state on the destination park. These observations come from inert inspection of the pinned `michelle.pyj` methods `FlushState`, `RealFlushState` and `AddBalls`. The binary layout was compared with [Carbon Destiny's Thunkers.cpp at 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp).

**Automated validation.** Tool and solution restores, build (zero warnings/errors), 181 focused .NET tests (63 seconds), both Python suites (3 catalog and 9 formatting-policy tests), and formatting verification passed in 84 seconds overall. The filter was `FullyQualifiedName~TranslocationTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~NpcAggressionTests|FullyQualifiedName~RegionalNpcTests|FullyQualifiedName~NpcGuardTests|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~StationUndockTests` with four workers and isolated outputs. The belt-to-belt regression exercises three moves on one bound park and checks the old contact's removal, new ball/slim IDs, damage state, duplicate suppression and acquisition at tick eight. Existing station- and space-origin cross-system tests cover destination state ordering. Validation was limited to the focused suite.

**Live acceptance.** Not performed; agent client testing is disabled.

**Maintainer observation.** The supplied Vellaine screenshot shows the Outlaw Wrecker and Dire Guristas Saboteur at 14 km in the General overview, with two red brackets in space. Those names match the saved population of belt 40088018. The running server binary included the interim park-retention change and preceded the final validated build. The image establishes overview and bracket visibility at that belt. It does not record the route of arrival or resolve individual hull models.

**Optional maintainer check.** From a capsule, compare the overview and space models before and after a same-system TR between two occupied belts.

## NPC spawn and translocation follow-up

The maintainer reported an unseen attacker immediately after **TR me here!**, with no NPCs in either overview or space. Read-only inspection of the normal save identified the Ibis loss in **C-7SBM (30003995)**: its saved killer was **Blood Clone Soldier Transporter (33172)**. Its pinned direct weapon is 8 EM + 8 thermal with a 21.9375 multiplier, or **351 raw damage per 2.5-second cycle**. This special tag encounter shares ordinary asteroid cruiser group **555**, so the group-only admission rule incorrectly included it. This establishes a spawn-policy defect; it does not establish the cause of the missing native presentation.

Population policy version **2** explicitly excludes the 20 pinned Clone Soldier trainer/recruiter/transporter/negotiator IDs across five factions. On system activation, existing living pirate rows of these types retire, lose their aggression rows and have their flying NPC projectiles expired in the same population transaction. Retirement grants no kill, bounty, security reward or wreck. An emptied occupied encounter becomes immediately eligible for ordinary replacement; survivors prevent partial refill. Encounter generation and historical losses remain unchanged. No world schema migration is needed; world version remains **68**.

The native `config.GetMultiCorpTickerNamesEx` fallback now resolves requested NPC corporations from pinned corporation metadata, including before character selection, while retaining visible pilot/guest corporation results and deduplicating IDs. Unknown IDs are omitted. The reproducible 510-type fixture/export now includes the ten corresponding `client/npccorporations` records alongside its SDE records. Inert inspection of build 3662168's `EveConfig.LoadCrpTickerNames` also shows the native startup preload of NPC tickers; the missing remote fallback is corrected but is **not proven to explain the reported invisibility**.

Simulated station-origin and space-origin TR paths verify that destination NPCs enter the first SetState with their slim identity and damage state, before combat starts. No separate AddBalls is needed for those contacts. The existing eight-tick arrival interval excludes the ship from acquisition through tick seven, and acquisition resumes at tick eight. The unchanged native free-ball layout was checked against Carbon Destiny revision `114e89fa584f0e1a81eb0a679aabf41af8870072`, `Thunkers.cpp::WriteBallToStream`. Inert inspection of pinned `Michelle.Park.SetState`, `ProcessBallAdd` and `ProcessDispatchOrders` confirms the slim/ball and corporation-prime path. Code archive SHA-256 remains `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. No client code was executed.

With `EDEN_TRACE_MOTION=1`, outgoing SetState/AddBalls traces now include each NPC's viewer, tick, ID, type, group, corporation and position. This records contacts actually sent rather than merely the server visibility cache. It is diagnostic evidence, not native rendering acceptance. The running server, lost hull and normal save were left untouched by the agent; rebuild/restart is required to load these fixes. The reported missing overview/model behavior remains open pending native evidence.

Automated validation: tool/solution restore and isolated build passed with zero warnings/errors. The focused filter `FullyQualifiedName~RegionalNpcTests|FullyQualifiedName~NpcPopulationTests|FullyQualifiedName~NpcEncounterTests|FullyQualifiedName~NpcCombatTests|FullyQualifiedName~NpcAggressionTests|FullyQualifiedName~NpcMissileTests|FullyQualifiedName~NpcGuardTests|FullyQualifiedName~TranslocationTests|FullyQualifiedName~StationGuestTests|FullyQualifiedName~HomeStationServiceTests|FullyQualifiedName~CloneGradeTests|FullyQualifiedName~PilotServicesTests` ran **175 cases in 1 minute 9 seconds: 174 passed and one older notification-count assertion failed**. An isolated unchanged `fc2b12c` checkout reproduced that same clone-transfer failure. The assertion now verifies the selection/transfer brain and inventory event sequence while allowing attribute-refresh notifications. After that test-only correction, a fresh build and `FullyQualifiedName~PilotServicesTests.HomeCloneTransferSendsInventoryAndStationSessionChangeBeforeItsSuccessfulReply` passed **1/1 in 3 seconds**. Earlier development failures corrected missing fixture metadata/projectile ownership and the test's arrival-grace expectation. Both Python suites passed (**3 catalog + 9 formatting-policy tests**), formatting verification passed, and the expanded fixture re-export matched byte-for-byte. Outputs used `--artifacts-path artifacts/npc-population`; the full .NET suite was not run.

Live acceptance: **Not performed; agent client testing is disabled.** Optional maintainer checks: rebuild/restart and repeat TR to an occupied belt; if overview/models remain absent, retain the matching motion trace and native exception log. No visibility resolution is claimed from automated checks alone.

## Developer translocation

The pinned client's **GM / WM Extras → TR me here!** menu calls `menuSvcExtras.devFunctions.SlashCmdTr`, which sends `slash.SlashCmd('/tr me ' + itemID)` and then clears local align targets. Eden now owns this selected-pilot route through `TranslocationHandler`. Authorization uses the authenticated account's `ROLE_GML | ROLE_WORLDMOD` bits, matching the native menu; launcher developer accounts contain both. Ordinary player/QA-only roles, another subject, arbitrary coordinates, additional flags, unsupported slash commands, malformed IDs and unexpected keywords reject without cancelling navigation or moving inventory. Native `machoVersion` metadata is stripped by the router. This milestone implements the menu's command, not the general developer-console command registry.

`IPilotTranslocation` and typed target/result records live in Gameplay. The server resolves known solar systems, NPC stations and normalized catalog celestials, including standard gates, planets, moons and stars. Solar-system destinations use their star when available, otherwise the system origin; space arrivals start 10 km beyond the target's surface plus the ship radius and move clear of overlapping catalog bodies. NPC station targets dock the same active hull directly. Runtime targets such as another pilot, player structures and client-only secondary suns/disrupted gates are outside this initial target resolver. The radius/clearance policy is Eden's developer-travel policy, not a claim about stock server GM placement.

The SQLite operation validates the expected active hull and ownership, then updates its station/position and projects the inventory change in one transaction. Cargo, ammunition, fitted items, other hulls, clone/home state and wallet are retained. Destination initialization occurs before acquiring the move transaction because loading a system may initialize its asteroid rows through a separate writer. Failed position/ship writes roll back the move. The teleport itself does not award ordinary undock/jump task events or charge a fee; an automatic source undock uses the existing undock tracking once. Existing activity shutdown runs before a valid move, preserving paid costs/cooldowns and stopping further automatic cycles. Flight relocation clears old motion/history, warp/gate orders and location bindings. Same-system observers receive absolute position/zero-velocity/Stop commands; the owner receives a fresh full state. Cross-system observers remove the departed hull and add it after destination binding.

### Camera and input handoff

During development the maintainer reported that cross-system teleporting left the ship camera and right-click menu unresponsive; docking and undocking restored both. A bare location delta lacked the native space-to-space camera transition. Inert inspection shows `JumpTransitionTunnel.Prepare` switches to `CAM_JUMP`, while `JumpTransitionCyno.Prepare` primes a destination scene without a gate. The destination full-state path finalizes that transition, and the native camera-change event rebuilds `InflightLayer`'s camera controller. `SpaceView.LoadCamera` alone can retain an already selected camera, so a location-only automated check does not establish working input.

A ready cross-system space move now stops navigation and sends `effects.JumpDriveOut` with a None gate and destination system in `graphicInfo[0]`. It retains the source world/scene for **three Destiny ticks** (approximately three seconds), allowing the pinned one-second camera look phase to start. The session timer commits the move once, invalidates bindings and sends the destination session delta. Destination binding supplies `SetState` followed by one `effects.JumpDriveIn`; repeated state requests do not replay arrival. Navigation, targeting, module activation and another TR request are blocked during that short transfer. Disconnecting before transfer cancels the pending in-memory move and retains the source location.

The maintainer also reported the same failure when requesting another system from a station. That path now performs an actual source-system undock, announces that source session change and waits for the client's source ballpark bind. Its first source `SetState` precedes the jump effect; only then does the three-tick transfer clock start. A request made while an existing in-space ballpark is unbound likewise waits for source state. This avoids switching directly from a hangar into a remote system with no source-space camera handoff. Disconnecting during this preparation leaves the ship at its real source undock position. NPC station destinations and same-system moves retain their immediate paths. The camera/input corrections have automated protocol-order coverage; native recovery remains unverified.

References: unchanged build **3662168** `code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, inspected as inert code objects, including `ui/services/menusvc.pyj` (`GetGMMenu`), `menuSvcExtras/devFunctions.pyj`, `environment/effects/Jump.pyj` (`JumpDriveOut`, `JumpTransitionTunnel`, `JumpTransitionCyno`), `ui/view/spaceToSpaceTransition.pyj`, `spaceView.pyj`, `ui/services/viewStateSvc.pyj`, `ui/inflight/navigation.pyj`, `ui/camera/shipOrbitCamera.pyj`, `parklife/gameui.pyj`, `sceneManager.pyj` and `remote/michelle.pyj`. Consulted the locally saved [Carbon Destiny Ballpark.cpp at 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp), `SetBallPosition` / `SetBallVelocity`, which update both interpolation endpoints for explicit relocation. Existing Blue, inventory, session and Destiny adapters are reused. No game launch or gameplay Python execution occurred.

**Automated validation.** The final development filter `FullyQualifiedName~TranslocationTests` passed **27 tests** in **12 seconds**. Final root validation passed **230 affected tests** in **42 seconds**, using filter `(FullyQualifiedName~Eden.Protocol.Tests.Flight|FullyQualifiedName~Eden.Protocol.Tests.Propulsion.PropulsionTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~TypedSessionTests|FullyQualifiedName~HomeStationServiceTests|FullyQualifiedName~JumpCloneServiceTests|FullyQualifiedName~StationDirectoryTests|FullyQualifiedName~InventoryPersistenceTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~DeveloperAccountTests)&FullyQualifiedName!~HomeCloneTransferSendsInventoryAndStationSessionChangeBeforeItsSuccessfulReply` with `xUnit.MaxParallelThreads=4`. Tool/solution restores, build with zero warnings/errors, Python catalog (**3**) and formatting-policy (**9**) suites, formatting verification (**597 files**) and diff checks passed. The sequence took **57.02 seconds** overall. Coverage includes docked/in-space system, station and celestial moves; hull/contents/home/wallet preservation and reopen; ownership/argument/role rejection; transactional rollback for both station and position writes; repeated `TestClock` cycles, peer updates, authenticated native packets, disconnect cancellation, unbound/docked source-state preparation and source-effect/session-delta/destination-state ordering. Validation used isolated `--artifacts-path artifacts/map-validation` output while the development server remained running. No full .NET suite was requested or run.

Validation limitations: the first expanded affected run passed **226 of 227** cases before the station-origin refinement, failing the existing `HomeCloneTransferSendsInventoryAndStationSessionChangeBeforeItsSuccessfulReply` assertion (**expected 3 notifications, actual 9**). That failure was previously reproduced on unchanged **80db67f**, as recorded in [native map startup](#native-map-startup); the final filter excludes that one test. An initial development run was interrupted after SQLite lock failures from nested destination initialization and an inventory-location assertion mismatch; it was not a pass. Subsequent development fixed a test's missing destination bind, an unregistered timer helper and a long fixture SQL line before the final passing sequence. Ignored TRX files retain the completed development, failed expanded and final results. The running server must be rebuilt/restarted to load the correction.

**Live acceptance.** Not performed; agent client testing is disabled. The maintainer's camera/menu failure and docking workaround are reported observations of the development version, not acceptance of the revised native handoff. Rendering, camera rotation, context-menu input and transition feel remain unverified.

**Optional maintainer checks.** Rebuild/restart, TR from both a station and open space to another system, then check camera rotation and right-click menus without docking; repeat a same-system celestial move; TR to an NPC station and check the same ship's fittings/cargo.

## Map home station row

The maintainer's next November 4, 2026 screenshot reports **Invalid Packet Destination: Unsupported local call charMgr.GetHomeStationRow**. In build **3662168**, `charactersheet.GetHomeStationRow` delegates to `_GetHomeStationInfo`, which calls that remote method without arguments. `MapView._ConstructAssets` calls `ShowMyHomeStation` after loading jump bridges; that method and `LookAtHomeStation` require `stationID` and `solarSystemID`, with `stationTypeID` also used for non-NPC marker construction. The solar-system map, ore-anomaly markers and remote market purchasing share this client read. The existing `home_station.get_home_station` reply has snake-case field names and cannot serve these consumers directly.

`HomeStationHandler` now also owns `charMgr.GetHomeStationRow`. Its named `HomeStationRowReply` exposes the three camel-case attributes through the existing native `utillib.KeyVal` adapter. It reads `IPilotHomeStation` for the selected pilot, preserving the saved medical home across travel, paid changes, in-space reads and world reopen. An invalid saved destination uses the existing school-HQ fallback without repairing the saved row or charging a fee. The route accepts no arguments, rejects unexpected keywords, supports the router's normal `machoVersion` metadata stripping and remains unavailable before pilot selection. Existing modern home-station reads and changes retain their own reply fields and notifications. No persistence schema, codec or gameplay rules changed.

References: inert inspection of unchanged pinned `code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, particularly `ui/shared/neocom/charactersheet.pyj`, `ui/shared/mapView/mapView.pyj`, `mapViewSolarSystem.pyj`, `filters/mapFilterOreAnomalies.pyj` and `ui/shared/market/quote.pyj`. Consulted the local [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), `ReadObjectNewobj`, alongside the unchanged KeyVal adapter. No game launch or gameplay Python execution occurred. The screenshot establishes the reported missing call, not visual acceptance of the fix.

**Automated validation.** Development filter `FullyQualifiedName~MapStartupTests|FullyQualifiedName~HomeStationServiceTests` passed **9 tests** in approximately **four seconds**. Final root sequence passed **55 affected tests** in **six seconds**, using filter `FullyQualifiedName~MapStartupTests|FullyQualifiedName~HomeStationServiceTests|FullyQualifiedName~HomeStationTests|FullyQualifiedName~StationDirectoryTests|FullyQualifiedName~CharacterSheetServiceTests|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` with `xUnit.MaxParallelThreads=4`. Tool/solution restores, build with zero warnings/errors, both Python policy suites (**3 catalog**, **9 formatting**), formatting verification (**593 files**) and diff checks passed. The sequence took **21.59 seconds** overall. Coverage includes actual native map startup packets and ordered successful replies, exact legacy attributes, docked/in-space repeated reads, selection gating, malformed/foreign argument and keyword rejection, unchanged pilot state, separate saved-home changes, reopen and school fallback. Builds use isolated `--artifacts-path artifacts/map-validation` output because the current development server is running; that server has not loaded this correction. The previously documented unrelated clone-transfer notification-count failure is outside this filter. No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled. Native map rendering, home-marker positioning and camera focus remain unverified.

**Optional maintainer checks.** Rebuild/restart the server and reopen the map; check the home marker and **Home** camera focus while docked away from home and in space.

## Native map startup

The maintainer's November 4, 2026 screenshot shows a black **Map** window with **Invalid Packet Destination: Unsupported local call structureDirectory.GetJumpBridgesWithMyAccess**, while the selected filter is **Empire & Pirate Factions**. In pinned build **3662168**, `MapView._ConstructScene` hides the scene until asset construction finishes. `_ConstructAssetRequirements` synchronously calls `LoadAllJumpBridges`, which unpacks the remote reply into bridge endpoint pairs, accessible structure IDs and inaccessible structure IDs before iterating. The missing call aborts this initialization; returning one empty list would instead fail the three-value unpack.

`MapStartupHandler` owns that selected-pilot route and returns a Python tuple of three lists. [Resident Ansiblex links](capital-logistics.md#ansiblex-jump-gates) supply the bridge pairs and per-endpoint access. Static system positions and stargate connections come from the client's bundled `starMapCache.pickle`, independently of these optional bridges.

The same handler answers `stationSvc.GetAllianceSystems` with an empty list and `fwWarzoneSolarsystem.GetAllWarzonesOccupationStates` / `GetAllWarzonesOccupationStatesUncached` with empty dictionaries. The native `MapFilterFactionEmpire` and legacy color handler both call `MapViewData.GetAllianceSolarSystems`, which iterates alliance rows and then the nested warzone occupation dictionaries. Empty dynamic ownership leaves the client's static NPC faction ownership intact; it does not implement alliance sovereignty or faction warfare. All four reads require pilot selection, accept no gameplay arguments and reject unexpected keywords; the router removes native `machoVersion` cache metadata as usual. Unknown methods remain unsupported. No world schema or runtime-save changes are needed.

References: inert inspection of staged `E:/EdenDev/3662168/tq/code.ccp`, SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, including `ui/shared/mapView/mapView.pyj`, `mapViewData.pyj`, `filters/mapFilterFactionEmpire.pyj`, `mapViewColorHandler.pyj`, `ui/shared/maps/mapSvc.pyj`, `starMapSvc.pyj` and `ui/services/fwWarzoneSvc.pyj`. Consulted [Carbon Blue Marshal.cpp at fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp), `ReadObjectList0` and `ReadObjectTuple`, against the existing explicit Blue adapters. No codec, transport or simulation changes or gameplay Python execution were needed. The screenshot is maintainer-provided evidence of the original failure, not acceptance of this correction.

**Automated validation.** Initial focused `FullyQualifiedName~MapStartupTests` passed **3 tests** in approximately **four seconds**, covering docked/in-space repeated reads, exact native container shapes, selection gating, invalid argument/keyword rejection, unchanged pilot state and actual ordered service packets without destination errors. Final root validation passed **69 affected tests** in **12 seconds**, with filter `(FullyQualifiedName~MapStartupTests|FullyQualifiedName~StationDirectoryTests|FullyQualifiedName~StructureServiceTests|FullyQualifiedName~DockedServicesTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~BlueMarshalTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting)&FullyQualifiedName!~HomeCloneTransferSendsInventoryAndStationSessionChangeBeforeItsSuccessfulReply` and `xUnit.MaxParallelThreads=4`. Tool/solution restores, solution build with zero warnings/errors, Python catalog (**3**) and formatting-policy (**9**) suites, formatting verification (**593 files**) and diff checks passed. That sequence took **31.26 seconds** overall. No full .NET suite was requested or run.

Validation limitations: the initial expanded run passed **69 of 70** cases, failing the pre-existing `HomeCloneTransferSendsInventoryAndStationSessionChangeBeforeItsSuccessfulReply` assertion (**expected 3 notifications, actual 9**). An isolated, unchanged **80db67f** checkout reproduced that exact failure in the single-test baseline run; the final filter explicitly excludes it, and its correction remains separate work. The first default-output build failed because the running `Eden.Server` process locked its loaded Protocol assembly; subsequent validation used isolated `--artifacts-path artifacts/map-validation` output, leaving that server running. Ignored TRX artifacts retain the failed, baseline and final results. The running server has not loaded this correction.

**Live acceptance.** Not performed; agent client testing is disabled. Native stars, jump lines, faction colors, markers, input and route presentation remain unverified. Other map filters that depend on unimplemented gameplay services remain separate work.

**Optional maintainer checks.** After rebuilding/restarting the server, reopen the map and check stars, stargate connections and **Empire & Pirate Factions** colors; search for another system and check destination/route presentation; reopen while in space and compare the current-location and home markers.

## Catalog station directory

The old `map.GetStationInfo` compatibility reply contained one row for the caller's home/current station and a zero service mask. Build **3662168** `eve/client/script/ui/services/uisvc.pyj`, `UI.GetStation`, calls the method without arguments and caches the whole reply through `Index('stationID')`. Market bid lookup and nearest faction-warfare station lookup also consume this directory. Returning one station makes other stations disappear from those consumers, even though Eden can travel and dock there.

The route now returns all pinned catalog stations in stable ID order, using the existing native Rowset descriptor. Each row carries the station's type, formatted name, solar system, constellation, region, owner/corporation, operation, orbit and coordinates. It is independent of the selected pilot's position and station. `evestations/data.pyj` `get_station_service_masks` assigns `2**index` to **sorted service IDs**; `get_station_service_mask` ORs the bits belonging to the station operation's services. The adapter follows this exact rule, including gaps and repeated service IDs. Missing/empty operation services produce zero. It does not assume service IDs are bit positions. These are catalog capabilities; reporting a service does not implement its missing gameplay.

Server loads typed directory entries and service IDs from SQLite once, through a singleton lazy snapshot. Protocol owns service-bit encoding and the native descriptor. No world data or schema changes are needed; world version remains **41**. Selection gating is retained, and arguments/keywords are rejected. The installed catalog is treated as immutable until the server restarts.

References: unchanged build-3662168 archive hash and Carbon Blue revision recorded in the preceding route milestones. Inspection was inert; no gameplay Python executed. The existing Rowset/tuple adapters are unchanged.

**Automated validation.** Development filter `FullyQualifiedName~StationDirectoryTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **9 tests** in approximately **2 seconds**. Coverage includes remote-station rows, every native column, total/unique station counts, selection and request validation, docked/in-space callers, server-provider reopen, gapped service IDs, duplicate services, empty services and signed-mask boundaries. Initial development corrected missing test/model imports and escaped JSON in fixture SQL before the passing run. Final filter `FullyQualifiedName~StationDirectoryTests|FullyQualifiedName~PilotServicesTests|FullyQualifiedName~TypedCallResultTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **41 tests** in approximately **6 seconds**. Tool/solution restores, solution build (zero warnings/errors), both Python policy suites (3 catalog and 9 formatting tests), formatting and diff checks passed; final build/test/policy/format checks took approximately **19 seconds** combined. No full .NET suite was run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Inspect information for a remote station and check station/service map filters. Native rendering and interactions remain unverified.

## Player warp and undock variance

Each newly accepted player warp samples a point within **2,500 m** of its nominal landing. The exit envelope applies to the requested
range from the nominal warp-in point in every direction. The command checks the sampled course against site geometry and interdiction,
and uses the resulting endpoint for capacitor payment and Destiny observers. Site clearance can move an obstructed sample back along
the approach ray. Retries of an active order keep its original landing and capacitor payment. Authored acceleration-gate arrivals
and deterministic autonomous route replays keep their dedicated placement rules. The three-minute forced-entry rule still applies to
continuous pre-warp alignment. The native negative alignment stamp begins at -1 and the timeout compares its magnitude with 180.
[CCP system warp](https://support.eveonline.com/hc/en-us/articles/115004925685-System-Travel-Warping) ·
[CCP ship bumping](https://support.eveonline.com/hc/en-us/articles/360021692219-Ship-Bumping) ·
[Carbon alignment](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ball.cpp#L1898-L1920)

Each undock samples a catalog exit of the ship's class, with all exits eligible when the class has no dedicated locator. The launch
position uses the selected locator and its collision clearance. The launch heading independently applies yaw, pitch and roll sampled
within **0.25 radians** per axis. The owner receives `OnInvulunOnUndockingUpdated(shipID, endsAt, duration)` with a **30-second**
FILETIME deadline. Other ships cannot acquire a lock on it during that window. Movement, an accepted target lock or module activation
ends the protection early and sends `OnInvulnCancelled(shipID)`. Stop and rejected commands preserve it. This timer protects from
new locks while the ship remains visible in space. [Advanced piloting](https://wiki.eveuniversity.org/Advanced_piloting_techniques)

Build **3662168** `eve/common/lib/appConst.pyj` supplies `warpJitterRadius`, `ballparkCommon/docking.pyj` supplies the category,
locator, heading and velocity rules, and `crimewatchTimers.pyj` consumes the timer notifications. The original `code.ccp` SHA-256 is
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. EVE.js **261108.1** was consulted for the warp envelope
(`space/destiny/simulation/warpJitter.js`, SHA-256 prefix `a36935a1861d`) and notification shape (`space/transitions.js`,
`89ae36918b01`). The pinned client establishes the warp radius and consumes the chosen endpoint. Eden samples the volume uniformly.

**Automated validation** — The exact `PilotWarpSamplesTheNativeExitEnvelopeOncePerAcceptedOrder` and
`UndockingPublishesNativeLockProtectionUntilExpiryOrAMovementOrder` filters passed three cases in 23 seconds of test execution.
`PilotUndocksResampleCompatibleLocatorsAndHeading` passed its exact filter and exercised category preference and fallback.
The affected test classes passed **306 cases** in 174.23 seconds after a 14.96-second build with zero warnings or errors.
Coverage includes flight sessions, station undocking, autopilot, anomaly arrivals, site clearance, survey and combat probes,
moon mining, warp capacitor, bookmarks, mission gates and layouts, structure control, targeting, interdiction, and safe logoff.
A final exact recheck of mission redirection, rotated structures, native targeting, blocked alignment, and moon surveys passed
**11 cases** in 38.40 seconds after a 24.28-second build with zero warnings or errors.

**Live acceptance** — Not performed; agent client testing is disabled.

**Optional maintainer checks** — Undock beside a second pilot, press Stop, and check whether the second pilot can target the ship
before and after the timer expires. Repeat a warp from the same starting point and inspect the two landing positions.

## Station exit lanes and collision response

The maintainer reported immediate station obstruction and an incorrect undock spawn at **Amsen VI - AIR Laboratories** (station **60015159**, type **59956**, graphic **25047**, graphic-location **2063**). Eden had placed every hull at a fixed +X offset from the station center with zero initial velocity. Its rigid-body contact response then zeroed velocity, cleared the course, and broadcast Stop and motion resets. Even a glancing contact could strand a ship until another command.

The pilot projection now reads `client/types.graphicID`, `client/graphicids.graphicLocationID` and `client/graphiclocations.directionalLocators` from the existing catalog. Typed Gameplay rules choose the native small/large/capital/supercapital category by hull group, fall back to any available undock point, and retain the selected position/direction as an immutable station value. Multiple compatible exits are distributed deterministically by ship ID; native random selection and launch-angle jitter are not reproduced. Missing metadata uses a separated +Z fallback lane. No catalog regeneration or world migration is required.

Inert inspection of pinned build **3662168** `ballparkCommon/docking.pyj`, especially `LocationToTuples`, `GetUndockCategoryByType`, `GetUndockDirection`, `GetUndockVector` and `ShipUndockVelocity`, confirms local locator offsets, category fallback and normalized velocity **min(1.75 × effective maxVelocity, 700 m/s)**. Ordinary NPC stations have no Eden-supplied dungeon rotation, so local vectors translate directly into the station's world position. The first native snapshot now carries GOTO mode, the exit heading, full throttle and the initial launch velocity; subsequent ordinary thrust settles toward the ship's normal maximum speed.

**Geometry limitation:** Eden still uses each station's enclosing catalog sphere rather than its detailed collision mesh. To avoid spawning inside that sphere, the spawn extends the selected exit ray to the outside while retaining its lateral offset. Clearance includes the ship radius and at least 500 m, increased to one normal-speed inertia distance for turning/alignment room. This fixes the fixed +X-side launch and immediate sphere obstruction; it does **not** establish exact retail hangar-mouth placement. Detailed station collision geometry and native visual placement remain unverified.

Static contact now uses the fixed-body branch of the consulted [Carbon Destiny Ballpark.cpp at 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Ballpark.cpp), `Potential`: reflect the radial impact velocity, retain the tangential component, apply the 0.85 acceleration damping, and resolve overlap without cancelling the pilot's active order. The existing native prediction handles these contacts; owner and peer streams no longer inject collision Stop/position/zero-velocity commands. Player/NPC free-body collision rules retain their existing mass calculation. Warp alignment, Stop, docking range and explicit course changes keep their own ownership.

Reference: staged `E:/EdenDev/3662168/tq/code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. The embedded fixture includes all **44** distinct NPC-station type profiles and **120** required source records from the pinned catalog, including AIR's four small exits and one large exit. It contains no world save or client resource cache. The user report identifies the affected station; no client was launched and no new live acceptance was performed.

**Automated validation.** Final filter `FullyQualifiedName~Eden.Protocol.Tests.Flight|FullyQualifiedName~Eden.Protocol.Tests.Docking|FullyQualifiedName~Bookmark|FullyQualifiedName~TackleTests` passed **197 tests** (zero failed/skipped) in **42 seconds**. Tool/solution restores, the solution build (zero warnings/errors), both Python policy suites (**3 catalog**, **9 formatting**), formatting and diff checks passed. Final validation took **58 seconds** combined. The preceding expanded focused check passed 196 tests before the explicit glancing-contact regression was added. After a concurrent contract endpoint fix advanced main to `ba4304e`, the milestone was rebased with both README entries preserved. Integration filter `FullyQualifiedName~StationUndockTests|FullyQualifiedName~ShipCollisionTests|FullyQualifiedName~ContractSearchSessionTests|FullyQualifiedName~ContractServiceTests` passed **92 tests** in **35 seconds** on the combined tree. Build, both policy suites, formatting and diff checks passed again; integration validation took **56 seconds**. The undocking code was unchanged by that integration. The initial development filter ran 85 tests, with 68 passes and 17 failures: the new snapshot reader counted only one static ball, vector assertions compared a second normalization bit-for-bit, and older flight assertions expected stationary launches or hard-stop contacts. The correction run passed all 74 station/flight-session tests. Updated assertions retain docking reachability, persistence, collision bounds, blocked-alignment cancellation/timeout, and unchanged launch motion after rejected requests. Added direct fixed-body impulse checks and both observer tick orderings, along with all-station category/clearance cases and six-direction immediate AIR warps through saved arrival. No full .NET suite was run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** After rebuilding/restarting the server, undock at Amsen VI - AIR Laboratories and inspect the lane and initial motion. Turn and warp toward a destination behind the station, then approach and redock. Check glancing station contact and observer movement with a second pilot. Exact visible port placement, native rendering, input and gameplay feel remain unverified.

## Stargate and fixed scenery collision geometry

Stargates and operational acceleration gates retain their activation ranges. Ships can pass through openings in matching
gate and scenery hull profiles and bump against their solid surfaces. The same rigid collision children drive server
movement and native Destiny prediction. Authored yaw, pitch and roll position fixed scenery and special stargates.
Ordinary stargates face the connected system when the catalog supplies both centers. Acceleration gates orient their
colliders along the launch direction sent in the native `dunDirection` field.

Each successful player stargate transfer samples a fresh position at 12 km of surface clearance. When orientation is
available, Eden uses the 45° spherical-cap placement from the EVE.js gate transition reference. The same rotated hull
clears an intersected exit path before publishing the arrival and gate cloak. This angle is an Eden implementation
choice based on EVE.js `server/src/space/transitions.js` (SHA-256
`89AE36918B01F9A2AC4C678D9F0354B9CF58AC5D5C4068715052742758824769`).
[EVE University stargate ranges](https://wiki.eveuniversity.org/Stargates)

Rotated instances share the type's local spatial index. Collision queries transform the swept path into model axes,
and the rigid Destiny stream transforms the same primitive endpoints back into world axes. The resident site projections
bind these profiles for missions, anomalies, DED complexes, Incursions, militia sites, Ghost Sites and Sleeper sites.
Missing or changed model metadata retains the corresponding spherical or non-solid fallback. The imported visible-hull
envelopes approximate the private physical geometry. Moving hulls retain Destiny's spherical contacts.

The all-static bake contains **1,951 type bindings** backed by **660 model profiles**, including all **32 stargate** and
**21 acceleration-gate** types in the pinned catalog. The manifest names **57** types that retain their fallbacks and
records the checksum of the **4,067,965-byte** embedded payload. The installed map uses 29 of the covered stargate types.
A second export reproduced the payload and manifest byte-for-byte.

The pinned 3662168 archive SHA-256 is `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`.
Static inspection verified `stargate.LoadModel`, `warpgate.Assemble`, `spaceMgr.GetTypeData` and
`SpaceObject.SetStaticRotation` and `AlignToDirection`. The staged `carbon.json` pins Destiny `27ee40b`.
EVE.js `server/src/space/stargateOrientation.js` corroborates the neighboring-system fallback (SHA-256
`C02FB827AADAC737DB973A8CD05EF7F7A1EC7317B61530CEFE72C88739466311`). The generated manifest records the pinned graphics,
model checksums and primitive counts.
[Client setup](../development-client.md#exporting-station-and-structure-geometry) ·
[Collision provenance](static-collision-3662168.json) ·
[Carbon rigid children](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Ball.cpp) ·
[EVE University warp geometry](https://wiki.eveuniversity.org/Warp_mechanics) · [CCP acceleration gates](https://support.eveonline.com/hc/en-us/articles/203269731-Locked-Acceleration-Gates)

**Automated validation.** The exact catalog and embedded-profile checks passed both cases with the full baked payload.
They cover linked and authored orientations, unchanged gate activation distances, shared mesh indexes, and native
rigid children for all 660 profiles. The exact rotated-capsule and player arrival checks also passed.

## Personal bookmarks and saved-location warp

Replaced the fixed empty `PersonalBookmarkState` reply with saved personal folders, subfolders and locations. Inert inspection of build **3662168** `eve/client/script/ui/shared/bookmarks/bookmarkSvc.pyj` confirms `GetMyActiveBookmarks()` returns **(folders, bookmarks, subfolders)**. It caches each entry by its named ID. When no folders exist, the client calls `AddFolder(True, localizedName, '', None, None, None, None)` to create its default personal folder. Eden now saves that folder rather than fabricating a constant ID on every login. Folder replies include personal access level **1**, ownership, active state and empty ACL group references.

Implemented `AddFolder`, `UpdateFolder`, `DeleteFolder`, `GetFolderInfo`, `AddToKnownFolders`, `RemoveFromKnownFolders`, `UpdateKnownFolderState`, `SearchFoldersWithAdminAccess`, `CreateSubfolder`, `UpdateSubfolder`, `DeleteSubfolder`, `BookmarkStaticLocation`, `UpdateBookmark`, `DeleteBookmarks`, `MoveBookmarksToFolderAndSubfolder` and `CopyBookmarksToFolderAndSubfolder` on `accessGroupBookmarkMgr`, plus `BookmarkLocation` on the bound `beyonce` park. Known inactive folders remain listed without loading their contents. Administrators can rediscover shared folders in the Locations window. Subfolder/folder deletion removes its contained locations in one transaction. Moves and copies validate the entire input before committing. Move replies contain a list and message-None; copy replies contain an **ID-keyed dictionary** and message-None, matching the native `itervalues()`/cache-update path. Creation returns the native eight-field tuple `(bookmarkID, itemID, typeID, x, y, z, locationID, expiryDate)`. Named bookmark rows retain memo, note, creator, folder, subfolder, coordinates, creation time, expiry and None flag.

Static bookmarks resolve stations, catalog celestials (including gates), solar systems, constellations and regions from the pinned catalog. In-flight bookmarks require an active ballpark. Saving the selected ship uses its authoritative checkpointed position; other mobile visible targets become saved coordinate points. Client-supplied coordinates are never accepted. Static locations retain their item/type identity and use existing celestial warp points. Coordinate bookmarks use native `CmdWarpToStuff('bookmark', id, minRange=...)`, which resolves the selected pilot's saved target and enters the existing alignment, tackle, warp, motion-sync and persistence path. Point warp orders use a separate negative order ID to distinguish repeated requests from item warps. The player must already be in the bookmarked solar system; region/constellation/system destinations are map destinations, not warp targets. Deleted, expired, inactive and foreign bookmarks cannot initiate warp. Existing distance/range restrictions and landing clearance remain in force.

`appConst.pyj` defines **100-character names**, **3900-character descriptions**, **3000 locations per personal folder**, **30 created/known folders**, and **five active personal folders**. `bookmarkConst.pyj` defines expiry choices **0 = never, 1 = four hours, 2 = two days, 3 = 24 hours**. Expiry is computed from the host clock and filters reads, edits and warp at the exact deadline. Cancelling expiry persists; expired entries cannot be revived by an edit. Expired capacity is reclaimed when writing into a folder. `BookmarkLocationWindow` initializes `expiryCancel` to integer **0** and later sends the checkbox's boolean; the adapter accepts both forms. The client updates local caches after successful RPCs and `RefreshACLBookmarks` calls `RemoveExpiredBookmarks`, so personal edits and expiry do not need duplicate server notifications.

World version **42** adds `WorldBookmarkFolder`, `WorldBookmarkSubfolder` and `WorldBookmark`, with global generated IDs, owner/creator foreign keys and a composite subfolder/folder reference. All mutations run in a transaction. Version-41 migration retains contacts, settings and existing pilot progress. Every read and mutation checks selected-pilot ownership; mixed-owner batches, invalid subfolders, malformed requests, invalid text/expiry/positions, overfull folders and activation over the limit reject with unchanged state. Shared access-group folders are rejected explicitly. Probe/scan-result bookmarking awaits scanning; no temporary scan results are invented.

References: inert inspection of unchanged build-3662168 `code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**, the native bookmark service/window and `appConst`/`bookmarkConst`. Consulted [Carbon Destiny Ballpark.cpp at 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Ballpark.cpp), `Ballpark::WarpTo`'s coordinate target and finite-value handling. Eden reuses its established warp timing/landing policy and existing Blue list, set, KeyVal and tuple adapters; no codec changes or gameplay Python execution occurred.

**Automated validation.** Development filter `FullyQualifiedName~Bookmark|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~FlightBoundaryTests|FullyQualifiedName~TypedFlightTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **64 tests** in approximately **10 seconds**. Tests cover real SQLite and router/wire shapes, Unicode, exact text limits, private ownership/unchanged-state rejections, batch atomicity, copy identity, folder limits, 3000-location capacity, exact expiry/cancellation boundaries, migration/reopen, repeated warp requests, simulated point and static arrival, saved position, and rejected foreign/inactive/expired/remote targets. Initial development corrected test-side set encoding to use the existing inert `__builtin__.set` adapter. Final filter `FullyQualifiedName~Bookmark|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~FlightBoundaryTests|FullyQualifiedName~TypedFlightTests|FullyQualifiedName~TackleTests|FullyQualifiedName~WorldMigrationTests|FullyQualifiedName~Eden.Protocol.Tests.PilotSessions|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **158 tests** in approximately **22 seconds**, including the integer expiry-cancel regression. Tool/solution restores, solution build (zero warnings/errors), both Python policy suites (3 catalog and 9 formatting tests), formatting and diff checks passed. Final build/test/policy/format checks took approximately **36 seconds** combined. No full .NET suite is authorized or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Save a station and an in-space point, reconnect and warp to each. Move/copy a location between personal folders and verify the native lists. Edit expiry and confirm its native presentation/removal. Rendering, input and flight feel remain unverified.

## Bookmark approach

Use **Approach Location** on an available bookmark in the current solar system. Eden checks the active folder,
access, expiry and the client's **10,000 km** approach limit. A visible bookmarked item uses the ordinary
zero-range follow course, with the approach limit measured from its surface. A saved point uses `GotoPoint`
and the existing sublight motion and collisions.
Thrust tapers as the ship closes on the point, and the finite destination appears in observer snapshots and
course recovery. Stop or issue another movement order to cancel the approach.

Inert inspection of build **3662168**, archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, confirmed the single-argument
`beyonce.CmdGotoBookmark(bookmarkID)` call in `movementFunctions.pyj`, the menu conditions in
`bookmarkChecker.pyj` and the distance in `appConst.pyj`. EVE.js **261108.1** uses zero-range follow for
visible targets and `GotoPoint` for saved coordinates in `beyonceService.js`, SHA-256
`5c13b78749bd02c31d7844d631fc88b818b299deff4ac49058a860eeb3f9027d`.
Carbon's `EvolveGoto` and `GotoThrust` use the exact point and taper acceleration within one tick of travel.
[EVE University bookmarks](https://wiki.eveuniversity.org/Bookmark) ·
[Carbon Destiny Ballpark.cpp at 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)

**Automated validation.** `NativeApproachBookmarkHomesToTheSavedPointAndCanBeStopped` and
`NativeApproachBookmarkFollowsVisibleItemsAndRejectsUnavailableDestinations` passed all four resident-world
cases in 1.70 seconds of combined case time. They exercise the native point and follow commands, sublight
braking, stopping, the surface limit for large objects, and rejection of unavailable or malformed requests.
The follow-up `Bookmark`, `FlightSessionTests` and `ShipCollisionTests` selection passed all 104 cases in 59.61 seconds
after the static-target lookup began caching the current target for subsequent motion ticks.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Approach a nearby saved point and a visible station bookmark using the native menu.

## Bookmark warp personal fleet flag

The reported native Information dialog, **Unexpected bookmark warp arguments**, came from Eden's bookmark-only keyword allowlist. Inert inspection of pinned build **3662168** `menuSvcExtras/movementFunctions.pyj` confirms `WarpToBookmark(bookmark, warpRange=20000.0, fleet=False)` always calls Michelle with both `minRange` and `fleet`. `remote/michelle.pyj` forwards those keywords unchanged for personal warps; it adds `fleetFormationSettings` only when fleet is true. Earlier automated bookmark tests omitted the fleet option and missed this native request shape.

The dispatch boundary now accepts omitted fleet, native boolean **False**, and Python integer **0** for a personal warp. True/1 is rejected because fleet warp is not implemented, and malformed flags or unexpected keywords still reject without moving the ship or changing bookmarks. Both saved points and static bookmarks retain server-side ownership, active-folder, expiry, current-system, range and target validation. No gameplay rules, schema, codec or Destiny format change.

Reference: staged `E:/EdenDev/3662168/tq/code.ccp` SHA-256 **37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368**. Rechecked the locally saved [Carbon Destiny Ballpark.cpp at 114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Ballpark.cpp): `WarpTo` takes coordinates/minRange and ignores redundant requests to the same active destination. This correction preserves that existing simulation path. The attached screenshot is user-reported evidence of the rejection; no new live client observations were made.

**Automated validation.** Final filter `FullyQualifiedName~Bookmark|FullyQualifiedName~FlightSessionTests|FullyQualifiedName~FlightBoundaryTests|FullyQualifiedName~TypedFlightTests|FullyQualifiedName~TackleTests` passed **99 tests** (zero failed/skipped) in **25 seconds**. Tool/solution restores and the solution build passed with zero warnings/errors; both Python policy suites passed (**3 catalog**, **9 formatting**), formatting and diff checks passed. Restore/build took approximately **5 seconds**; focused tests, policies and formatting took **39 seconds** combined. The full .NET suite was not run. Regression cases cover omitted/False/0 on both point and static warps, repeated requests without duplicate updates, simulated arrival, saved position, foreign ownership, and True/1/malformed flags with unchanged flight/bookmark state. Validation uses an isolated checkout of the milestone so unrelated in-progress skill-injector changes are excluded. No full .NET suite was run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Warp to a saved point and a station bookmark using the native menu, including a selected landing distance. Native rendering, input and gameplay feel remain unverified.

## Within-system warp and braking, November 2, 2026

Each ballpark snapshot includes the current system's catalog celestials and NPC stations. Each active gate carries its destination system and gate IDs. System content supplies secondary suns and disrupted gates in systems that have them. Build 3662168 has 67 static objects in Jita, comprising one star, eight planets, 33 moons, seven gates, and 18 NPC stations. General and All Overview tabs apply the client's own type filters.

The bound flight call is `CmdWarpToStuff("item", itemID, minRange=metres)`. The host resolves the target in the current system, aligns the ship and sends Destiny's `WarpTo` with the catalog warp speed in milli-AU/s. A separate `OnSpecialFX` toggle drives the warp tunnel. Nearby clients receive the course, then lose or acquire the moving ship as it crosses the 8,000 km visibility radius. The host saves positions during flight. A stop command releases thrust, and hull mass and agility determine the remaining drift.

**Staged client observations.** On the tunnel revision, Eden Pilot accelerated to 189 m/s leaving the Perimeter gate. During the return to Jita Trade Hub the blue tunnel and **Warp Drive Active** appeared with the station still 26.2 AU away. Wing followed and saw Pilot's Ibis at 906 m from its own ship, with the station at 1,500 m. The All tab showed Jita IV as a gas planet and listed the nearby moons. Selecting the planet exposed an unsupported structure-directory call. The handler now returns the empty player-structure list for the local world.

**Automated checks on the braking revision.** Restore and build passed with zero warnings or errors. All 44 tests passed and formatting verification passed. Tests cover the system object list, packet order for warp entry, range validation, return to docking range, persisted position, and progressive braking without a final position correction. Live confirmation of the reported stop lurch and planet selection on this revision is pending.

## Shared flight ticks and celestial warp-ins, November 2, 2026

The server stamps both pilots' movement on the same one-second clock. A warp command sets the destination while the ship is still aligning. The pilot receives the warping effect immediately after the movement command. In build 3662168 the effect prepares the tunnel from the ball's destination. Its loop watches the native warp stamp before activating the camera and acceleration effects. Cancelling during alignment stops the effect. The client plays the arrival flash when it loads a remote ship already in warp.

Warp begins above 75% of hull speed with a velocity direction within the reference dot-product tolerance. A ship obstructed for 180 alignment ticks uses the reference timeout. SetState and AddBalls carry the ship's movement mode, velocity and speed fraction. An active warp also carries the original start stamp, distance, destination, minimum range and speed factor. On the first deceleration tick below the exit threshold the server carries the actual exit velocity into sublight motion. A legacy Stop tick damps vertical velocity before normal drag. Station approach recomputes thrust each tick, and sublight collision uses the first rigid surface crossed. [Destiny alignment](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ball.cpp#L1898-L1920) · [Destiny simulation](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp) · [Destiny state stream](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp#L3246-L3302)

Warp-to-zero targets a celestial's nominal warp-in point. Planets use their ID, radius and position, large moons use their radius and position, and ordinary objects use the near edge. The requested range and ship lane offset apply relative to this point. With the installed catalog the nominal altitude is 30,342 km for Jita V and 5,164 km for Jita V – Moon 16. [EVE warp-in formulas](https://developers.eveonline.com/docs/guides/useful-formulae/#warp-in-points)

**Automated checks.** Restore, build, all 54 tests and formatting verification passed. Coverage includes opposite and aligned headings, obstructed alignment and cancellation, full and incremental mid-warp records, short and long warp exits, vertical braking, an oblique approach, saved remote-body contact, and planet and moon coordinates from two origins.

**Staged client observations.** Eden Pilot warped to Jita V and back to Jita V – Moon 16. Selected Item showed 30,343 km at the planet and 5,164 km at the moon. On the tunnel-entry revision, Pilot restarted at the same moon range. On the 11.04 AU flight back to the Trade Hub, Pilot showed **Establishing Warp Vector** and then **Warp Drive Active**. Wing saw Pilot's arriving Ibis in Overview. Selecting **Approach** at the station showed **Approaching** at 37.1 m/s and the station range closed to one metre. On the 39.81 AU Perimeter flight the ship turned while establishing its vector, then the HUD showed active warp and the background streaked during acceleration. The maintainer confirmed the entry transition looked right.

After the final observer-effect change, Wing remained at 50 m from Jita Trade Hub. Pilot warped back from the Perimeter gate, appeared in Wing's Overview as an Ibis, and closed to 2,107 m from Wing during arrival.

## Stargate travel, November 2, 2026

Build 3662168 sends `beyonce.CmdStargateJump(sourceGateID, destinationGateID, shipID)`. Eden checks the reciprocal catalog link, active ship, flight state, and 2,500 m surface range. A gate's `jumps` row exposes named columns for the menu and ordered values for the camera. The gate controller reads the local and destination corruption and suppression pairs when preparing each model.

The departure `OnSpecialFX` carries the ship, source gate, `effects.JumpOut`, and the destination system in `graphicInfo[0]`. The client's `SubwayService` uses that system to select the destination scene and security lighting. The catalog gives the effect a 10,000 ms duration. The four staged resources referenced by `client/traveleffects` for JumpOut matched the build's resource index, including the transition scene, tunnel, ship hiding effect, and multi-effect.

After ten simulation ticks Eden saves the destination system and coordinates together, releases location-bound services and sends the session change. The next ballpark bind supplies the destination objects and ship, followed by `effects.JumpIn`. The client's travel service completes the camera transition. World version 7 keeps existing in-space saves relative to their home system until the first jump.

**Live Windows client.** Eden Pilot selected Jump at the Perimeter gate in Jita. The client showed **Jumping from Jita to Perimeter** and the Ibis entering the tunnel. An early revision loaded Perimeter's Overview over a blank scene. After supplying the destination to the travel effect, the maintainer flew from Perimeter to Jita and back and confirmed the scene was fixed. The server recorded both transfers. The Jita-side gate rendered during approach, and the Ibis, starfield, nebula and Overview were visible during subsequent flight in Perimeter. The final packet cleanup removes a redundant legacy GateActivity call that logged an exception on arrival.

**Automated checks on the committed revision.** Restore and build succeeded with zero warnings and errors. All 56 tests and formatting verification passed. The gate test covers a round trip, rejected requests, the destination in the departure effect, arrival after the new snapshot, approach to the return gate, and reopening the save. A migration test restores a version 6 flight in its original system.

### Observed stargate activation in build 3662168

The ship jump and gate model have separate client effects. On a witnessed departure the observer receives the departing gate controller's `Departure` event and the ship's `effects.JumpOut`. On a witnessed arrival the receiving gate controller gets `Arrival` and the arriving ship gets `effects.JumpIn`. Both gate directions use `DoDestinyUpdate` with `OnClientControllerEvent(gateID, None, eventName, 1.0, None)`. The fifth argument is the optional delay. The model controls animation timing.

In the pinned `code.ccp`, Michelle's `Park` registers `OnClientControllerEvent` among its non-Destiny-critical functions and forwards the call to `SpaceMgr.OnClientControllerEvent`. The space object sends the event to the model via `HandleControllerEvent`. The published gate debugger uses the case-sensitive names `Arrival` and `Departure`. The staged Caldari stargate effect model contains both event handlers and their arriving/departing counters. An automated replay of the pinned park and space-manager callbacks delivered both serialized controller events to a substitute gate model. Native rendering remains a maintainer check. See the [Vattuolen observer checks](capsuleers.md#galaxy-wide-station-and-gate-traffic).

## Native player Orbit and moving navigation targets

Build **3662168**'s `menuSvcExtras/movementFunctions._Ship_Orbit` calls **beyonce.CmdOrbit(targetID, followRange)**, with ordinary ranges encoded as integers and fractional ranges below ten metres encoded as floats. The client sets its indication to **DSTBALL_ORBIT** and uses that mode to distinguish an already active orbit from Keep at Range. The packaged script hash remains the build-pinned value above.

Carbon Destiny **27ee40b38a563d29054b32f64c3ebc87fabaec1f** defines Orbit as mode **4**, sends the **Orbit(shipID, targetID, float range)** command, and writes a target ID plus float surface range after the common free-ball data. Its default configuration uses the legacy orbit controller. Eden adapts that controller's precessing plane, tangent approach, seven-decimal truncation and radial correction into a pure steering calculation, then uses the existing inertial integration and rigid-body collisions. Requested surface distance includes both radii. Speed, mass and agility affect the resulting trajectory; a tight orbit can overshoot its requested range. [Carbon mode definitions](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/IDstConstants.h) · [Orbit steering and follower departure](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp) · [Native stream and command](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp) · [Reference orbit test](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/python/destiny/test/ballpark/evolve/test_orbit.py) · [Carbon license](../carbon-license.md)

Orbit and Keep at Range resolve current NPC, ship, asteroid, wreck and static-object positions, instead of retaining an old point. Targets must be local, present and within the existing **8,000 km** shared-space range. Orbit rejects the active ship and invalid/nonfinite ranges, and requires an active ballpark. The maximum surface range is **1,000 km**. When its target departs, an interactive orbiter continues along its velocity heading, following Carbon's follower-removal behavior; Keep at Range coasts to a stop. Stop, heading changes, warp, docking, jumping and hull replacement discard the old target. A ten-tick position/velocity correction bounds native drift during orbit without replacing the ballpark. Peers and join snapshots carry the same native Orbit mode and range. No schema change or economic grant is involved; reconnecting loads the saved position at rest without replaying an offline orbit. Autonomous NPC orbit tactics and dynamic-orientation/new-style orbit remain separate work.

**Automated checks.** Restore, build with **zero warnings/errors**, all **331 tests**, and formatting verification passed. Seven new cases cover the published ten-tick Carbon trajectory, inertial convergence, propulsion changes, stopping, native Orbit stream bytes, peer course changes between Orbit and Follow, departing peer behavior, moving NPC position refresh and destruction, invalid targets/ranges, warp rejection and saved position without a restarted orbit order. Native acceptance is recorded separately below.

**Live Windows client, November 2 local / November 3 UTC.** Used the Computer Use skill on an isolated copy of the completed afterburner save (`orbit-20261102`), retaining normal Rookie damage, existing skills and equipment. Selected Eden Pilot and verified the active Ibis and its **Civilian Miner plus 100 Tritanium / 6 of 125 m³** in Inventory. At **Perimeter II - Asteroid Belt 1**, chose **Orbit → 5,000 m** on the Rookie. The native indication showed **Orbiting / Guristas Rookie - 5,000 m**, the ship visibly circled it, and Overview showed angular movement. Ordinary flight settled around **5.15–5.34 km** at **302–330 m/s**. Activating the fitted afterburner increased speed to **558–574 m/s**, widening the orbit to roughly **6.2 km**; ending its paid cycle cleared the ring while Orbit continued.

Disabled gun auto-repeat and fired exactly one Iron round to provoke pursuit. The magazine changed **115 → 114**, and the Rookie pursued at about **218–220 m/s**. Orbit followed the moving ship rather than its old position, with observed separation around **4.8–5.1 km**. Chose **Keep at Range → 5,000 m** on the same target; the indication changed to **Keeping at Range** and the Ibis changed course and speed. Chose Orbit again, then clicked the HUD stop control. The indication changed to **Ship Stopping**, the Orbit label cleared, and speed decayed through **250, 45, 13 and 1 m/s**. The Rookie closed and ordinary incoming damage/miss messages appeared during this stationary interval.

Issued a new five-kilometre Orbit and restarted both host and client on the same save. The returned Ibis showed **0.0 m/s**, no movement indication, no target locks, an inactive afterburner, **114 rounds** and its original cargo. A read-only comparison retained the exact saved position, **(132939577951.85828, 5971342610.509518, 102934488351.42084)**, and every world row except the NPC encounter's ongoing return movement. The position did not advance offline and the old Orbit did not resume. Started a fresh **1,000 m** Orbit with the Selected Item button, without locking the Rookie; the native indication and acceleration returned. Then chose the Navy station's Dock action while Orbit was active.

The indication changed to **Warp Drive Active** and the Ibis docked at **Perimeter II - Moon 1 - Caldari Navy Assembly Plant**. Undocked for a short station round trip; the HUD remained at **0.0 m/s**, with no resumed orbit. Restored gun auto-repeat without firing and verified that its menu offered **Set Auto-Repeat Off**. Redocked and verified the active Ibis's retained cargo in Inventory. The acceptance save is left running there, docked.

Final read-only comparison retained every pre-existing item row except the single round fired, all **121 pilot skill rows**, skill history/queue, wallet, market records and the completed manufacturing job. Wallet remained **18,944.01 ISK**. Ordinary changes were paid capacitor/cooldowns, the fired charge, shield damage/recharge and NPC movement/combat state. Schema **27**, SQLite integrity and foreign-key checks passed; server error output was empty. Peer visuals, target destruction/departure, invalid commands and hull-loss cleanup have automated coverage; they were not repeated as a second native multiplayer or destruction scenario.

## Shared ship motion and collision correction

The supplied 2026-11-03 recording shows Eden Pilot approaching Eden Wing in two Ibises in Jita. At approximately four seconds their overviews report 245 m and 64 m, at five seconds 110 m and 27 m, and near nine seconds 0 m and 55 m. These independently refreshed labels demonstrate sustained disagreement, without identifying the exact packet responsible for an individual visual jump.

The investigation found three related causes. Player movement ran separately for each connection and considered static collision volumes, while native player/NPC records enabled Massive collisions. NPC pursuit and return movement advanced from combat calls and encounter reads. Shared player samples carried no source stamp, so an older sample could be labeled with the observer's newer simulation time. A stopped peer also bypassed periodic position reconciliation.

The shared coordinator now advances all registered players in a system from a frozen start-of-tick sample. Server persistence loads NPCs and their effective catalog attributes in the same transaction, invokes Gameplay navigation and collision rules, and commits all affected player/NPC positions and NPC velocities before publishing the result. A stopped ship remains a collision participant. The coordinator retains 32 ticks of movement history, recovers a delayed owner from a complete current sample when that history expires, and rejects old connection publications after a newer tick commits. Snapshot and peer reads share the movement lock. NPC wall-clock movement retains its existing one-second catch-up limit. Combat payments, weapon cooldowns, detection and aggression remain owned by their existing operations.

The collision adaptation uses the staged client's exact carbon_destiny revision, **27ee40b38a563d29054b32f64c3ebc87fabaec1f**, recorded in tq/carbon.json. Carbon's legacy Gradient, Potential, CollideTwoSpheres and Integrate determine moving-sphere contact, base-mass radial velocity exchange, mass-times-agility integration, the 0.85 collision acceleration multiplier and overlap recovery with one metre of clearance. Coincident centers use the reference's deterministic ID-based normal. Course orders survive a ship bump. Existing rigid-object stopping remains in the player navigation path. Ships in warp and non-solid entities are excluded from ship contact. [Carbon legacy collision response](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp#L2748-L3010) | [Sphere contact](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Collision.cpp#L106-L145) | [Legacy defaults](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Settings.h#L7-L12) | [Carbon license](../carbon-license.md)

Read-only inspection of build 3662168's michelle.Park.RealFlushState confirms SynchroniseToSimulationTime(eventStamp) precedes ordinary Destiny event application. Player samples and NPC contacts now carry their authoritative source tick. Native Destiny predicts the common collision trajectory for owners and observers, including stationary ships. Absolute position and velocity restoration is reserved for missed samples and discontinuities, so normal contact keeps the native interpolation and rotation history. Ordinary Follow/Orbit commands are sent when the course changes, with a current course replay for a viewer that missed samples. Moving NPCs receive stamped course changes and missed-sample recovery. Initial AddBalls/SetState includes the current course and velocity, including a drifting idle NPC.

Set the server process environment variable EDEN_TRACE_MOTION=1 to print committed tick-stamped surface ranges for nearby player/player and player/NPC pairs. This diagnostic is disabled by default.

During initial native acceptance the maintainer reported twitches near 0.0 m/s and sudden angle changes at contact. Carbon's SetBallVelocity calls CalculateYawPitchRoll(true), immediately snapping yaw/pitch to velocity. A zero velocity instead faces the last goto point, which can lie behind a ship that just overshot an approach. Ordinary course updates avoid SetBallVelocity, and normal predicted motion sends no periodic or per-contact position/velocity reset. Exact velocity restoration is retained for missed-history recovery, warp initialization and the pre-existing rigid-object stop. The maintainer then reported a remaining twitch in observed ships. Carbon SetBallPosition writes both mOldPos and mNewPos, collapsing the interpolation interval even when the supplied coordinate is correct. Per-contact and periodic position resets were removed too. Regression coverage asserts that ongoing bumps emit neither position nor velocity setters and that two resting ships remain quiet through 25 ticks. [Position interpolation reset](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp#L4742-L4772) [Velocity setter and orientation snap](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp#L4774-L4809) | [Legacy facing calculation](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ball.cpp#L333-L435)

The first no-reset build still diverged during live contact: the supplied side-by-side screenshot showed **98 m** in Pilot and **2,485 m** in Wing. The maintainer described Wing repeating the approach/bump sequence. Inspection found that the one-second connection timer includes operation time, so it can legitimately skip a sampled Destiny tick. Treating any two-tick sample gap as missing commands triggered an unnecessary state recovery and course replay. Inferred observer courses could also carry the later sample tick instead of the original input tick.

SharedSpace now retains sequenced, stamped navigation orders independently of movement samples. The observer consumes each original order once, at the owner's original tick. Shared simulation transitions enter the same order stream once, and owner adoption avoids republishing them. A delayed observer re-seeds only when command history was actually lost or its movement sample exceeds the retained 32-tick window. NPC sample gaps use that same retention limit. New snapshots seed the current state and the corresponding order cursor. A regression delays the observer by two ticks repeatedly and verifies original-tick delivery with no position/velocity reset.

On the event-stream build the diagnostic trace showed matching heading commands at tick **13**, Follow at **28**, Stop at **53**, and the next Follow at **56** for both clients. No position/velocity setter appeared during ordinary contact. The maintainer subsequently reported that the behavior was much better. The maintainer retained the game controls for the Perimeter NPC check, then requested that the same recovery correction be assumed to cover NPCs while this milestone is finished. NPC visual acceptance remains unverified. Automated coverage includes player/NPC and NPC/NPC contact, atomic saved positions, no duplicate NPC step from a second viewer, and benign skipped NPC samples.

Automated acceptance on 2026-11-03 passed pinned tool/solution restore, build with zero warnings/errors, and all **1,021 .NET tests** in **8 minutes 31 seconds**. The focused navigation/collision/NPC suite passed **61 cases** before the final NPC sample-gap regression extension, which is included in the full passing run. Coverage includes the Carbon head-on response, glancing/unequal-mass contact, coincident overlap, non-contact flybys, warp exclusion, stationary ships being pushed, connection update-order independence, committed peer positions, persistent player/NPC and NPC/NPC contact, repeated-tick deduplication, expired movement history, stale publication rejection, exact original command stamps, skipped observer/NPC samples and quiet settled ships.

Native acceptance used two build-3662168 clients against a copied save under the local Eden Lab collision-20261103 directory. Eden Pilot approached the stopped Eden Wing in Jita, visibly pushed it, and stopped using the native Stop Ship control. Subsequent maintainer-controlled approach/stop checks exposed and helped isolate the interpolation resets and sample-gap replay described above. The maintainer reported that the event-stream revision was much better. Perimeter NPC testing was started by the maintainer, who then explicitly asked to assume the same recovery fix applies and finish. NPC visual acceptance remains **assumed at the maintainer's request**. The final NPC-only adjustment replaces the two-tick reset trigger with the retained-history limit and is covered by the full automated run. World version remains 33.

## Shorter gate transitions and spread arrivals — November 9, 2026

The gate transition now completes after three seconds of simulation time. Eden previously used the pinned JumpOut effect's nominal ten-second resource duration as the authoritative transfer delay. The outbound ship effect and JumpOut command now carry 3,000 ms, matching the transfer deadline. The exact boundary regression verifies that transfer is unavailable at two seconds and succeeds at three, then checks the destination and reopened save.

Gate arrivals now distribute consecutive ship IDs across a deterministic spherical shell at the existing 12 km clearance. The former parity-based placement put same-hull ships onto two points. A 256-ship regression verifies distinct positions, clearance, coverage of both sides of all axes and stable repeated placement. Traffic visitors additionally wait at source stations before departure, avoiding parked queues on an unobserved gate.

Gameplay reference was checked against [EVE University stargates](https://wiki.eveuniversity.org/Stargates). The pinned effects.JumpOut resource still has its historical nominal duration. Eden sends the shorter duration through the existing native effect fields and retains the current departure, transfer, session-change and arrival sequence. Existing movement remains based on [Carbon Destiny Ball.cpp revision 27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ball.cpp).

**Automated validation.** Included in the destination-journey affected validation recorded on the [capsuleer protocol page](capsuleers.md#destination-journeys--november-9-2026).

**Live acceptance.** Not performed; agent client testing is disabled. The rendered tunnel and camera transition remain unverified.

**Optional maintainer checks.** After restarting with the new build, verify the shortened tunnel and arrival camera while following traffic through a gate.


## Faction Warfare map kills

The **Militia Ships Destroyed** filters highlight known-space systems where capsuleers lost ships while enlisted
in the last hour or 24 hours. Eden uses the victim's effective militia at the moment the loss commits. Both players
and autonomous capsuleers count. Capsules have their own general map statistic, and militia navy, complex and
mission NPC losses supply the separate NPC count in the reply.

Build **3662168** uses `map.GetHistory(5, hours)` with a one-hour or 24-hour window. Inert inspection of the pinned client archive, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`, verified `mapHistoryStatFacWarKills`
in `appConst.pyj` and the `value1 - value2` calculation in `mapFilterKills.pyj`, `mapViewColorHandler.pyj` and
`starModeHandler.pyj`. EVE.js **261108.1**'s `mapService.js`, SHA-256
`6c06a8e47c57e514381da2d0b35cc7aad6fbf39c3da480fa6d2b1baa90fafbb1`, returns the same columns with total militia
ship losses in `value1`, militia NPC ship losses in `value2` and zero in `value3`. Eden identifies NPC affiliation
from militia encounter roles and mission ownership. [EVE University Faction Warfare tactics](https://wiki.eveuniversity.org/Faction_warfare_strategy_and_tactics)

Committed combat publishes one event per loss. Militia losses use the existing resident history, retention and
checkpoint format. Ordinary map kill counts retain their existing coverage. Collection begins with this update,
so earlier events age out under their existing classifications.

**Automated validation.** `MilitiaKillHistoryUsesCommittedVictimsAndSurvivesCheckpointReopen` passed in
0.78 seconds of case time. It covers enlisted and neutral victim losses, militia navy and complex NPC losses,
rollback, native row and cache-version stability, both expiry deadlines and checkpoint reopen. A warmed native
read used zero SQL commands, connections or fitting calculations.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** After an enlisted pilot's ship is destroyed, inspect the one-hour and 24-hour
**Militia Ships Destroyed** filters in the native map.

## Star map statistics, November 20, 2026

All eight filters in the native **Statistics** menu read known-space activity. Eden samples
selected player characters and enabled, unsuspended autonomous capsuleers once a minute from
resident ship locations. The 30-minute averages use the samples available since collection
started, then roll forward. A character is counted once across simultaneous connections.
Bots contribute from observed and offscreen systems whenever capsuleer simulation is active,
including unattended operation when enabled. NPC stations and dockable structures both
contribute to the docked count.

Completed stargate transfers count once in the destination system. Committed combat records
capsuleer ship and capsule losses by victim and NPC pirate, navy, customs and CONCORD ship
losses by their system. Players and autonomous capsuleers share the same travel and combat
settlement paths. The windows are measured from the event timestamp. Recent aggregates and
samples survive checkpoint reopen. Collection begins with this update and downtime adds no
samples. Private and wormhole systems are outside the known-space filters.

Pinned build 3662168's `MapSvc.GetInfoOnPilotsBySolarSystemIDs` calls
`machoNet.GetClusterGameStatisticsForClient('EVE', ({}, {}, 0))`. The reply contains
system totals, docked totals and a positive sample divisor. The client adds 30,000,000 to
dictionary keys, subtracts docked totals and rounds each average. The map filter modules call
`map.GetHistory(1, 1)` for gate traffic and `map.GetHistory(3, 1|24)` for losses.
History uses the existing rowset with `value1` for jumps or combined ship losses,
`value2` for NPC ship losses and `value3` for capsule losses. The ship filter subtracts
`value2` from `value1`. The pirate and police filter reads `value2` over 24 hours.
The 24-hour pod history also supplies the native route planner's avoidance data.
History has a one-minute native cache and a payload checksum that changes with the rows.
Faction warfare statistic 5 retains its empty baseline.

The client contract was inspected inertly in the staged build 3662168 archive
(SHA-256 `238ef5811fcecd77db8ecdb8f143f0e74bbd337d225a2582ed25132def900d8c`), including
`mapSvc.pyj`, the map filters, `idCheckers.pyj` and Carbon `objectCaching.pyj`. Compared
evejs release 261108.1's `mapService.js` (SHA-256
`6c06a8e47c57e514381da2d0b35cc7aad6fbf39c3da480fa6d2b1baa90fafbb1`) for jump attribution,
combined kill columns and native method caching. The map guide describes the player-facing
filters. [EVE University Star Map](https://wiki.eveuniversity.org/Star_Map)

### Automated validation

Exact development filters selected
`Eden.Protocol.Tests.Maps.MapNavigationTests.GateHistoryPublishesCommittedArrivalsAndExpiresAfterCheckpointReopen`
and `Eden.Protocol.Tests.Maps.MapNavigationTests.PopulationAveragesSelectedPlayersAndOffscreenBotsAcrossSamplesAndRestart`
with `FullyQualifiedName=`. Both passed in 6.71 and 9.81 seconds of test command time after correcting
the population fixture to use the pilot's actual home system. The cases check native packets, arrival
attribution, rejected transfers, rollback, one-hour and 24-hour expiry, duplicate sessions, offscreen bots,
and checkpoint reopen. The warmed sample and jump-history read issued zero SQL commands, opened zero
connections, and made zero fitting calculations. Combat cases cover a bot hull loss, a capsule kill,
a pirate ship kill and a rejected kill transaction.

At base `6f62966d`, tool restore and solution restore took 0.15 and 0.63 seconds, and the solution built
in 24.71 seconds with zero warnings and errors. The broader affected run passed 215 and failed 11
in 57 seconds of reported test time. All 11 failures reproduced on unchanged `6f62966d`.
Ten were deliberate paused-checkpoint cases that timed out. One was a regional market rollback fixture
that left its world-owner file locked. The final focused run passed 215 tests in 65.57 seconds of
command time. Its filter uses these `FullyQualifiedName~` clauses joined by `|`.

```text
Eden.Protocol.Tests.Maps, CapsuleerHaulerTests, CapsuleerPopulationSettingsTests, GateCloakTests,
GateTravelRulesTests, GateActivityProtocolTests, PilotDroneTests, NpcCombatTests, InteractionHistoryPersistenceTests,
AreaWeaponPersistenceTests, WorldMigrationTests, LiveWorldTests, CheckpointOwnershipTests, DetachedCheckpointTests,
IncrementalCheckpointTests, RegionalMarketTests, TestingMarketTests
```

The final run excluded only the three baseline-reproduced method names
`WarmDockedCallsCompleteDuringCheckpointCopyOnFirstPeriodicPoll`,
`PausedCopyAllowsWarmFramesAndIndependentMovementWhileSqlWritersWait` and
`FailedPaymentRollsBackStockGoodsAndHistoryAndRetrySettlesOnce` with `FullyQualifiedName!~`.
Both Python policy suites passed all 17 cases in 1.66 seconds combined. Style, CSharpier, the 140-character
width check and Git whitespace verification passed. Formatting verification took 41.39 seconds.

On November 23, `FullyQualifiedName=Eden.Protocol.Tests.Maps.MapNavigationTests.PopulationSamplesOffscreenBotsWhenUnattendedSimulationIsActive`
passed two cases in 9.01 seconds. It verifies that an offscreen bot contributes before the first player selects a character
when unattended simulation is active, and that a paused world begins counting the bot after character selection.

### Live acceptance

Not performed. Agent client testing is disabled.

### Optional maintainer checks

On an updated host, open the native Star Map Statistics filters after a population sample,
a stargate jump and a combat loss. Check that the systems light up and the filter tooltips show the expected counts.

## Native map navigation support, November 9, 2026

The native route planner calls `map.GetHistory(mapHistoryStatKills, 24)` while preparing its pod-kill avoidance list, even when the intended action is ordinary map navigation. Eden now handles this read with a named native `CachedMethodCallResult`, serialized history rowset and stable version `(1, 0)`. `versionCheck="run"` matches the immutable baseline, with no personal session key. Repeated reads across statistics/pilots do not invent a new version or force the pathfinder to rebuild unchanged avoidance data. Known statistics are jumps **1**, kills **3** and faction-war kills **5**; durations must be positive 32-bit integers. Unknown statistics, malformed calls and unexpected options fail without changing saved state. Router-owned `machoVersion` remains accepted.

History rows have columns `solarSystemID`, `value1`, `value2`, `value3`. They are intentionally empty: Eden does not collect map travel/kill/visit telemetry in this milestone. Consequently the map's pod-kill avoidance input has no reported hotspots. This restores the protocol dependency; it does not implement activity heatmaps or certify safer routes. `map.GetAllRoamingWeatherSystems` also returns the native empty rowset with `locationID` and `sceneType`, because no roaming weather is simulated.

The [universal search milestone](characters.md#universal-native-search-november-9-2026) supplies the mixed constellation/system/region/station categories used by map search. Existing station directory, home station, jump bridge, structure map, interference and faction occupation replies remain in place. Simulated sessions cover searches and station result resolution while docked/in space. The client owns selection, camera movement, destinations, waypoints and route calculation. In pinned `MapSvc.GetSolarsystemItems`, ordinary celestial data comes from `cfg.GetLocationsLocalBySystem` alongside `structureDirectory.GetStructureMapData`; no `map.GetSolarsystemItems` RPC or client overlay is needed. Richer map activity, visit, agent, industry and sovereignty filters remain outside this delivery.

Reference comparison: local evejs release **261108.1**, `server/src/services/map/mapService.js`, SHA-256 **6c06a8e47c57e514381da2d0b35cc7aad6fbf39c3da480fa6d2b1baa90fafbb1**. Pinned build **3662168** was inspected inertly: `eve/client/script/util/clientPathfinderService.pyj` (`UpdatePodKillList`), `eve/common/lib/appConst.pyj` (statistic IDs), `carbon/common/script/net/objectCaching.pyj` (result/state/version), `eve/client/script/ui/shared/maps/mapSvc.pyj` (local system data) and the map color handlers (row fields). Archive SHA-256 **37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368**. Consulted the [EVE University map guide](https://wiki.eveuniversity.org/Star_Map) and [Carbon Blue Marshal.cpp revision fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp). Existing Blue serialization is reused without codec, transport or database schema changes.

**Automated validation.** Exact filter `FullyQualifiedName=Eden.Protocol.Tests.Maps.MapNavigationTests.HistoryHasStableCacheVersionAndNativeRowsWithoutChangingPilot` passed **2 cases** (5.32 seconds runner wall time). Exact packet filter `FullyQualifiedName=Eden.Protocol.Tests.Maps.MapNavigationTests.NativeMapSearchAndRoutePreparationPacketsHaveResolvableResults` passed **2 cases** (7.03 seconds runner wall time). Final filter `FullyQualifiedName~Eden.Protocol.Tests.Maps|FullyQualifiedName~UniversalSearchTests|FullyQualifiedName~CharacterSearchTests|FullyQualifiedName~StationDirectoryTests|FullyQualifiedName~HomeStationServiceTests|FullyQualifiedName~MailComposerDefaultsTests|FullyQualifiedName~Eden.Protocol.Tests.Hosting` passed **80 tests** (16 seconds test duration). Tool/solution restore and solution build passed (3.14 seconds build, zero warnings/errors); both Python suites passed (8 catalog tests, 0.734 seconds; 9 formatting tests, 0.016 seconds); formatting verification (1,463 files), 140-character width, diff and documentation anchor checks passed. Cases cover selection gating, all three statistic IDs, repeated hour/day reads with byte-identical cache versions, native row schemas, reserved metadata, malformed/rejected requests without mutation, startup baselines, mixed location searches and station resolution in docked/in-space sessions. Development runs corrected test collection-expression compilation, decoded byte-string header comparisons and a wall-clock-dependent in-space unchanged-state assertion; the packet regression now uses the existing frozen `TestClock`. The intermediate combined run had 33 passes and one timing-dependent test failure; final corrected results are above. No full .NET suite was requested or run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open the map while docked or in space; search/select a station and inspect its system; set that station as destination and inspect the route. Native rendering, camera/input behavior and destination/waypoint interaction remain unverified.

## Cloaking and standard micro-jump drives, November 9, 2026

### Implemented scope

All **14 published static cloaking devices** in group 330 and **four standard micro-jump drives** in group 1189 have catalog-validated fitting and activation support. Prototype, improved, faction, officer, storyline and covert variants retain their own attributes. The two Xarasier drives retain their smaller signature penalty, capacitor cost and cooldown. Hull restrictions and earned prerequisites remain enforced; this does not admit unrelated Tech II/capital hulls or add market/material supply.

Module cloaks hide a ship from other pilots' ballparks, targeting, ordinary NPC acquisition/combat presence and directional scanning. The owner keeps its own native cloaked ball and render effect. Local membership remains unchanged. Ordinary cloaks prohibit warp; covert cloaks permit warp and activation in warp. Fitted scan-resolution penalties and active speed modifiers use the fitting graph. Established player locks, including passive locks, and established NPC aggression prevent activation; pending player/NPC acquisitions cannot complete through a cloak. Multiple fitted cloaks prevent activation. Nearby ships, physical scenery, resource objects, drones, NPCs and wrecks enforce the 2 km surface-distance restriction. Proximity monitoring can force decloak; unobserved off-grid objects outside the currently supported scene are not an added universe-wide proximity service.

Cloaking blocks new offensive activations immediately, then other new module activations after the native five-second grace. Existing repeating controllers cannot renew their paid cycle while cloaked. The cloak/MWD first pulse is supported. Inventory moves, magazine load/unload and overload changes are rejected while cloaked. Decloaking restores visibility immediately, while the Cloaking skill reduces the saved recalibration deadline. Module reactivation and ship targeting deadlines survive offlining, restart and checkpoint reopen. Live cloak state ends with the connection; an interrupted host reconciles its saved cloak into those delays at startup. [Mobile Observatory pulses and cloak stabilization](#mobile-observatory-and-cloak-stabilization) were added in a later milestone.

Standard MJDs pay capacitor once and spool for their skill-adjusted catalog duration. Their temporary signature-radius modifier participates in the shared fitting graph. The voluntary heading is fixed during spool; throttle/stop remain available. Completion moves the authoritative ship 100 km along its captured heading, preserving activation velocity. The committed position, pending-jump consumption and retained cooldown settle together. Owner and observers receive stamped movement and native engage/jump effects. Early deactivation cannot cancel a paid spool. A warp scrambler prevents activation and interrupts completion; a warp disruptor does neither. A cloak at completion also interrupts the jump. Offlining, changing ships, docking, disconnecting and restart cancel pending displacement without refunding payment or resetting the paid cooldown. Late/repeated completion cannot replay the jump. Capital drives, micro-jump field generators and mobile jump units remain outside this milestone.

### Sources and compatibility

Inert inspection used the installed build **3662168** client package at `E:/Eve/tq/code.ccp`, SHA-256 `76E969D2CDE0AC25359F0F9194725F741C5DB5D6C24F552B72B2184457DA6DC4`. This is a repackaged archive, rather than the original archive identified by earlier records. The six inspected constant/effect/service modules have identical marshalled code bodies in the staged package (`051A2F027309AA9E806273200C9F5E969CAD8675F49EF97313FF57A6B4549BB9`); their eight-byte Python headers differ. No original-archive hash verification is claimed for this inspection. `dogma/const` confirms cloak effects 607/5945/980 and standard MJD effect 4921; `appConst.microJumpDriveDistance` is 100000. The catalog supplies group membership, prerequisites, hull selectors, modifiers, costs, delays and native GUIDs. `dogma/pythonEffects/microJumpDrive` supplies the active signature modifier, while `environment/effects/cloaking`, `environment/effects/MicroJumpDrive` and `parklife/cloakingSvc` supply native presentation consumers. Cloak HUD effects use an indefinite None duration, matching ordinary native online effects. `tools/Export-SpatialModuleCatalog.py` reproduces the inert fixture from the read-only pinned catalog.

The local eveJS package **261108.1**, targeting build **3396210**, was consulted for `space/runtime/shipCloak.js`, `space/runtime/scene/cloaking.js`, `space/modules/microJumpDriveRuntime.js` and Destiny presentation payloads. It is a source archive without Git metadata; no commit identity or runtime acceptance is claimed. Eden implements typed rules, persistence and native adapters in its existing owners.

Consulted Carbon Destiny revision [27ee40b38a563d29054b32f64c3ebc87fabaec1f](https://github.com/carbonengine/destiny/tree/27ee40b38a563d29054b32f64c3ebc87fabaec1f): `Ballpark::SetBallPosition` updates both interpolation positions and spatial partition membership, and `Ball::CheckProximity` compares radius-expanded distances. Ordinary motion and collision coordination remain in Eden's world owner. Gameplay references: [UniWiki cloaking](https://wiki.eveuniversity.org/Cloak) and [propulsion equipment](https://wiki.eveuniversity.org/Propulsion_equipment). Server-only distributions and unsupported special systems are not inferred from current wiki descriptions.

World version **134** adds ship-bound targeting deadlines, captured jump heading/velocity and a pending-jump identity. Ordinary module cooldowns remain in their existing table. Resident concealment and membership snapshots invalidate on committed module/ship/membership changes; warmed reads require no SQL, connections or fitting calculations. Directional scans apply concealment after their cached contact baseline so same-tick activation does not leak a stale contact.

### Validation

**Automated validation:** development started with exact filter `FullyQualifiedName=Eden.Protocol.Tests.Propulsion.SpatialModuleTests.JumpUsesNormalizedHeadingAndRejectsInvalidCoordinates` (one pass). The 18-, 32-, 37-, 39- and 42-case development cohorts passed as coverage expanded. Two initial protocol-test failures were fixture issues: the scanner test supplied degrees instead of radians, and its SQL measurement repeatedly queried `Fixture.ShipId`; both were corrected. The cloak/MWD fixture also needed to update its existing energy row rather than insert another. No failures were ignored.

On the isolated `7a2e164e` base, the broad affected filter below passed **2,009 tests**, with no skips, in **831.08 seconds** including runner startup (xUnit duration 13 m 43 s). Tool restore, solution restore, build with zero warnings/errors, eight Python catalog-policy cases, nine formatting-policy cases, formatting/width verification and `git diff --check` passed; that sequence took **864.63 seconds**. This result precedes the final targeting-readiness split and main integration.

After integrating main `15ad8f3a` (including public corporation information and NPC market demand), world schema 134 retains the market's schema-133 changes and adds the spatial table. The final correction separates target acquisition recalibration from ordinary flight/NPC readiness. The final filter below passed **160 tests**, including all **43 spatial-module cases**, with no skips, in **57.42 seconds** including runner startup (xUnit duration 54 s). The complete required restore/build, focused tests, both Python policy suites, formatting verification (1,518 files and 140-character width) and diff-check sequence passed in **86.80 seconds**. Documentation checks passed for five edited Markdown files and **748** local links/anchors. The full .NET suite was not requested or run. No game, Computer Use or interactive server acceptance was performed.

Broad affected filter:

```powershell
$filter = @(
    'FullyQualifiedName~Eden.Protocol.Tests.Propulsion'
    'FullyQualifiedName~Eden.Protocol.Tests.Flight'
    'FullyQualifiedName~Eden.Protocol.Tests.Targeting'
    'FullyQualifiedName~Eden.Protocol.Tests.Information'
    'FullyQualifiedName~Eden.Protocol.Tests.Ammunition'
    'FullyQualifiedName~Eden.Protocol.Tests.Repair'
    'FullyQualifiedName~Eden.Protocol.Tests.Defenses'
    'FullyQualifiedName~Eden.Protocol.Tests.Thermal'
    'FullyQualifiedName~Eden.Protocol.Tests.Inventory'
    'FullyQualifiedName~Eden.Protocol.Tests.Combat.Capacitor'
    'FullyQualifiedName~Eden.Protocol.Tests.Combat.PlayerEwar'
    'FullyQualifiedName~Eden.Protocol.Tests.Combat.Npc'
    'FullyQualifiedName~Eden.Protocol.Tests.Combat.ResidentPollingTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Combat.LiveSimulationTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Persistence.PassiveFittingTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Persistence.LiveWorldTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Persistence.ResidentReadTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Persistence.DetachedCheckpointTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Hosting'
    'FullyQualifiedName~Eden.Protocol.Tests.Serialization'
) -join '|'
```

Final integration/correction filter:

```powershell
$filter = @(
    'FullyQualifiedName~SpatialModule'
    'FullyQualifiedName~Eden.Protocol.Tests.Targeting'
    'FullyQualifiedName~Eden.Protocol.Tests.Flight.FlightSessionTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Propulsion.TackleTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Persistence.WorldMigrationTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Market.RegionalMarketTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Market.IndustrialDemandTests'
) -join '|'
```


**Live acceptance:** Not performed; agent client testing is disabled. Native render effects, HUD presentation and flight feel remain unverified.

**Optional maintainer checks:** inspect a cloak/decloak from a second pilot and compare d-scan; try the cloak/MWD pulse and covert warp; complete an MJD and interrupt one with a scrambler.

## Mobile Observatory and cloak stabilization

Mobile Observatory **58904** uses the resident deployable path. Build **3662168** defines a **600-second** activation,
**600-second** ping cadence, **40%** independent decloak chance, **6,030-second** lifetime and a limit of **10** per system.
The deployable appears system-wide and the native slim item includes `component_decloakemitter_nextPing`. Eden sends the
first ping at activation and advances saved deadlines from that time. A successful roll uses ordinary module-cloak
settlement. Deployment checks system security, wormhole and Abyssal status, and proximity to relevant deployables or
structures. Deadspace-specific deployment flags remain a navigation-system boundary.
[EVE University mobile structures](https://wiki.eveuniversity.org/Mobile_structures)

Cloaking captures the fitted stabilization duration (**3118**) at activation. Strong Veilguard **59633** supplies
**+200%**, increasing a standard **15-minute** stabilization interval to **45 minutes**. The countdown ends at its exact
deadline and the effect protects against remote Observatory pings. Gate cloak and proximity detection retain their existing
rules. The owner receives native Dogma buff collection **2113** alongside applicable command bursts. Version **259**
adds the saved cloak and ping timestamps. [CCP Mobile Observatory release](https://www.eveonline.com/news/view/mobile-observatories-available-now) ·
[CCP Strong Veilguard patch notes](https://www.eveonline.com/news/view/patch-notes-version-19-06)

Pinned evidence includes `client/spacecomponentsbytype` (`c69848594e68`), `client/dbuffcollections` (`68ebf43dab31`),
type **59633**, effect **8158**, and the original 3662168 client `code.ccp` (`37fb2af4fa0e`). EVE.js **261108.1**
`mobileObservatoryRuntime.js` (`a11ccdf013d7`) provided a comparison for deployable cadence and visibility.
[Combat booster lifecycle](characters.md#combat-boosters-and-implant-modifiers)

**Automated validation.** Exact filter
`FullyQualifiedName=Eden.Protocol.Tests.Propulsion.SpatialModuleOperationTests.ObservatoryDecloaksAtOrdinaryAndVeilguardDeadlines`
passed both cases in **35 seconds**. The expanded spatial module, gate cloak, capital deployable and migration selection
passed **68 cases** in **61 seconds**. It exercised the native slim timer through Blue, the exact 15- and 45-minute
boundaries, saved ping cadence and the targeting and reactivation deadlines applied on a forced decloak. The spatial fixture
regenerated byte-for-byte from the pinned catalog.

**Live acceptance.** Not performed; agent client testing is disabled.

## Empty-space context menu latency

The maintainer reported about two seconds to open the context menu on empty space, including immediate reopens in the
same system. Overview and ship menus opened promptly.
Build 3662168's `InflightLayer.GetMenu` uses `ListSurroundingsBtn.GetMenu` for empty space. `MapSvc.GetSolarsystemItems`
waits for both local celestial data and `structureDirectory.GetStructureMapData(systemID)` before the menu is built.
The menu also reads bookmarks and mission journal data through their own caches.

`GetStructureMapData` now wraps the existing empty structure list in a native `CachedMethodCallResult`. The pinned
`ServiceCallGPCS` and `objectCaching` modules reuse it for five minutes, keyed by character and the requested system.
The version carries the current server FILETIME because the client measures the cache age from that field. The first
lookup for a character and system and the first lookup after expiry still use the normal session path. Eden's structure
map payload remains empty. The client builds the ordinary celestial and station entries from its local data.

The inert client archive SHA-256 was `37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`.
The local evejs `structureDirectoryService.js` supplied the five-minute and character-scope reference. Blue encoding
follows the existing [Carbon Blue reference](https://github.com/carbonengine/blue/blob/fcbf0c2e7f092568adb82edb7b8fb97df75ad4ae/src/Marshal.cpp).
The [EVE University Overview guide](https://wiki.eveuniversity.org/Overview#Right-click_Menu) describes the separate Overview menu.

**Automated validation.** The exact `MapNavigationTests.StructureMapCacheUsesCurrentFileTimeOnEveryRefresh` check initially
hit Eden's receive-side reduction allowlist while decoding a proposed CRowset. The corrected reply preserves the existing
empty list, which the pinned map client iterates. The focused build and test then took 10.87 and 10.55 seconds.
The final build had zero warnings and errors. All 97 tests matched by the following filter passed in 74 seconds.
The refresh regression verifies zero SQL commands, connections and fitting calculations in the handler. Simulated sessions
verify the serialized reply during docked and in-space map requests. Both Python policy suites passed (8 catalog, 9 formatting).
Tool restore, solution restore, and formatting verification passed.

```powershell
$filter = @(
    'FullyQualifiedName~Eden.Protocol.Tests.Maps.MapNavigationTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Structures.StructureTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Docking.StructureServiceTests'
    'FullyQualifiedName~Eden.Protocol.Tests.PilotSessions.BookmarkServiceTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Agents.MissionProtocolTests'
) -join '|'
```

**Live acceptance.** Not performed; agent client testing is disabled. The reported two-second delay has no matching server trace.

**Optional maintainer checks.** After updating the server, right-click empty space twice in the same system and compare
opening times. If reopens are still slow, capture the client RPC timing and the matching server log around a click.

### Mercenary Den activity and Anomalies submenu follow-up

The maintainer still observed the delay after the structure-map change and reported an empty Anomalies submenu. The
running client's MachoNet cache contained the new `GetStructureMapData` result and cache policy. This confirms receipt
and storage of the reply. It does not measure where the remaining time was spent.

Pinned build 3662168 also calls `_GetMercenaryDenActivitiesMenu` before displaying the top-level menu. The client
repository's `activity_cache` calls `load_activities_now` while the cache is uninitialized. Its public gateway
`eve_public.sovereignty.mercenaryden.activity.api.GetAllRequest` waits up to two seconds and runs once per attempted
load. The cache becomes initialized only after a successful load. Eden previously returned its unsupported response.
The local evejs 261108.1 `mercenaryDenGatewayService.js` returns HTTP-status value 200 with the activity collection.
Eden now returns 200 and the matching `GetAllResponse` type with an empty payload, the native protobuf encoding of
an empty repeated field. This gives the client a successful cache load for a world with no Mercenary Den activities.

A read-only request through the running launcher's gateway relay received an HTTP/2 `PROTOCOL_ERROR`. The relay
copies the native cleartext HTTP/2 stream into TLS, retaining `:scheme: http`. Kestrel normally requires the
header to match the TLS transport. Eden's TLS gateway now accepts both HTTP schemes and exposes `https` to the
application on that encrypted listener. The launcher API and administration listeners have separate Kestrel
configuration. [Kestrel scheme validation](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.server.kestrel.core.kestrelserveroptions.allowalternateschemes?view=aspnetcore-10.0)

The native `ListSurroundingsBtn.GetMenu` adds Anomalies when the local Sensor Suite cache has entries. It defers
`_GetAnomaliesMenu` until expansion. `_GetAnomaliesMenuGroup` indexes `mapMarkerUtil.ICONS_BY_SCANGROUP` directly
using each site's `scanStrengthAttribute`. Eden supplied `None`, which has no entry in the icon table. Public combat
anomalies now use `attributeScanAllStrength` (1136) and ice belts use `attributeScanGravimetricStrength` (211).
These values come from pinned `dogma/const.pyj` and `probescanning/explorationSites.pyj`. The local evejs
`dungeonUniverseSiteService.js` also documents the failing icon lookup and uses the Ore group for ice. This change
uses the existing Blue encoding and preserves the pinned client archive and Carbon reference recorded above.
For context on the native menu, see the [EVE University Bookmarks guide](https://wiki.eveuniversity.org/Bookmarks#Use).

**Automated validation.** Exact development checks passed for the Mercenary Den reply, the relayed TLS gateway, the
combat signal tracker and the ice discovery response. The TLS test sends a cleartext HTTP/2 request over an actual TLS
connection to Kestrel and verifies the framed gRPC response, including status, correlation and native protobuf type.
The scanner tests decode serialized replies and notifications and verify the pinned attribute IDs.
The rebased solution built in 6.93 seconds without warnings or errors. All 161 focused tests passed in 50 seconds.
Tool and solution restore, both Python policy suites (8 catalog and 9 formatting tests), and formatting checks passed.

```powershell
$filter = @(
    'FullyQualifiedName~Eden.Protocol.Tests.Gateway'
    'FullyQualifiedName~Eden.Protocol.Tests.Maps.MapNavigationTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Exploration.CombatAnomalyTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Exploration.AgencyTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Exploration.ProbeScanning'
    'FullyQualifiedName~Eden.Protocol.Tests.Exploration.WormholeTravelTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Mining.IceMiningTests'
    'FullyQualifiedName~Eden.Protocol.Tests.Hosting'
    'FullyQualifiedName~Eden.Protocol.Tests.Launcher.LauncherApiTests'
) -join '|'
```

**Live acceptance.** Not performed; agent client testing is disabled. The updated server has not been measured in the client.

**Optional maintainer checks.** After updating the server, open the empty-space menu and expand Anomalies in a system
with combat anomalies or ice belts.

## Resident bookmarks and access lists

Personal and shared folders, subfolders, saved locations, connections and access lists use resident rows.
A shared grant removal prunes unavailable connections before the bookmark revision advances. The
checkpoint updates dependent locations before removing a referenced subfolder, so a move followed by
a subfolder deletion persists as one generation. Existing expiry and shared navigation delay checks
use the same saved timestamps.

Reference checks covered folder permissions and connected views in the local EveJS `261108.1`
`bookmarkRuntimeAccess.js` (SHA-256 prefix `A2EAD43C07B9E6E1`). [EVE University bookmarks](https://wiki.eveuniversity.org/Bookmarks)

### Automated validation

A warmed owner and guest fixture verifies immediate revocation, a move across folders, and reopened
locations and connections, with zero SQL commands, connection opens and fitting calculations.
The fixture uses a resolved coordinate target so it measures saved-world operations independently of
catalog loading. The first affected run caught a .NET array containment expression that bound to a
span method inside a file-backed access-list query. Membership checks now use a set and the pilot
identity index. [Combined validation](social.md#resident-mail-inbox-and-calendar)

### Live acceptance

Not performed. Agent client testing is disabled.

### Optional maintainer checks

None.

## Warp capacitor payment (November 16, 2026)

Ordinary warp initiation now debits the resident ship capacitor before publishing alignment and the warp effect.
The shared path covers item, coordinate, bookmark, fleet and autopilot destinations after their existing validation
and deadspace redirection. Cost is effective hull mass in kilograms multiplied by effective `warpCapacitorNeed`
(attribute 153) and actual landing distance in AU (149,597,870,700 meters). Warp Drive Operation (3455) now enters
the existing fitting dogma graph: pinned effects 234 and 494 apply its attribute-319 reduction once. Other fitted
and hull modifiers continue through the same graph. Acceleration gates retain their gate-powered travel path.

The resident operation settles recharge, pays once, and commits `ShipEnergy` through the existing economic owner
and checkpoint projection. It has no offline SQL implementation. Insufficient charge shortens the warp to the
payable distance; if that distance is below 150 km, initiation fails without spending charge or publishing a warp.
The normal landing-clearance rules still validate the requested course before payment. Rejected destinations do
not pay; native retries of an active order acknowledge it without paying again. Stopping alignment retains the
already paid cost. A named `OnModuleAttributeChanges` notification for capacitor charge is delivered before the
corresponding Destiny updates, including warps initiated by automatic travel.

References: [EVE University capacitor travel](https://wiki.eveuniversity.org/Capacitor#Travel) and
[alignment](https://wiki.eveuniversity.org/Advanced_piloting_techniques#Warping_and_alignment), reconciled with
build-3662168 catalog attributes 4/153/319 and skill 3455. The pinned Ibis profile is 1,163,000 kg and
8.66e-7 GJ/AU/kg. Consulted [Carbon Destiny Ballpark.cpp at
114e89fa584f0e1a81eb0a679aabf41af8870072](https://github.com/carbonengine/destiny/blob/114e89fa584f0e1a81eb0a679aabf41af8870072/src/Ballpark.cpp),
`Ballpark::WarpTo`: it accepts a validated coordinate course; capacitor payment belongs to Eden's gameplay/service
layer. No Destiny wire shape or engine trajectory algorithm changed. Also checked the older local evejs
`space/destiny/commands/warpCommands.js` snapshot (SHA-256
`3D0A7C9976B0A4E691D3789E11159D879A72A53921501246A2E1777A0E1465E4`), which supplies no capacitor debit;
no source was copied.

**Automated validation:** focused regressions cover mass/distance/effective-need calculations, skill levels 0/3/5,
resident payment, duplicate orders, cancelled alignment, invalid/nearby destinations, empty capacitor, paid partial
warp coordinates and arrival, notification delivery ordering and draining, and reopened checkpoint balances.
The partial-warp arrival check allows the existing subwarp motion after leaving warp and separately checks the
exact published warp destination. Tool and solution restores passed. The final solution build passed with zero
warnings/errors (1.04 s); 15 final focused cases passed (9 s), catalog policy passed 8 tests (1.27 s), and formatting
policy passed 9 tests (0.02 s). Formatting was applied and verification passed. Final focused filter:

```text
FullyQualifiedName~WarpCapacitorTests|
FullyQualifiedName~TranslocationTests.SpaceTransferStartsNativeCameraHandoffBeforeSessionChangeAndFinishesWithFreshStateAndArrival|
FullyQualifiedName~CapsuleerHandoffTests.FailedInitialSceneConstructionReleasesItsSelectionAndNativeBotScenes
```

The broader affected selection used `FullyQualifiedName~Eden.Protocol.Tests.Flight|FullyQualifiedName~PassiveFittingTests|
FullyQualifiedName~CapacitorWarfareTests|FullyQualifiedName~TargetLockSessionTests|FullyQualifiedName~CapsuleerHandoffTests`
(as one filter). It finished with 391 passes and 7 failures in 4 m 22 s. One translocation fixture that starts a warp
was then updated to supply a resident world and the pinned capacitor profile; its exact method and the final
focused selection above passed. No production code changed after the broader run.

The other six failures were five `AdmittedEnergyHullBonusesConsumeTheirEarnedModifiersOnce` cases (hulls
47269/47270/47271/49710/49711), whose operational probe helper lacks precursor weapon skills, and the
`NativeMenuPacketUsesAuthenticatedRolesAndAnnouncesDestinationBeforeTheReply` developer/in-space case, whose
offline fixture reaches resident-only Abyssal handling. Clean baseline `5f1f5f74` reproduced representative hulls
47269/49711 (missing probes 47870/3348) and the same native-menu exception; those unrelated helpers were not changed.
The full .NET suite was not requested or run.

**Live acceptance:** Not performed; agent client testing is disabled.

**Optional maintainer checks:** Observe the native capacitor gauge during a long warp and a capacitor-limited
partial warp.


## Observing a loss and a warp in the same update — November 17, 2026

A missed alignment previously caused the observer to receive a complete ballpark snapshot. Peer refresh now
removes the departed hull and sends the warping ship's timed state through a single-ship AddBalls update.
The same partial-state mechanism already handles NPC warps. The automated check exercises both events in
one refresh and checks that a second refresh emits nothing. The original in-client reset remains unconfirmed.
[Carbon Destiny state stream at 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Thunkers.cpp)

## Keyboard steering

Build 3662168's `eve/client/script/ui/services/flightControls.pyj`, `FlightControls.OnGotoDirection` at offset 24,
expands the direction vector into three arguments to `beyonce.CmdSteerDirection`. Eden feeds those components into
the existing authoritative flight heading and sends the normal Destiny heading and throttle updates. The same flight
restrictions and visibility rules apply. The [route inventory](../client-routes/README.md) records the pinned archive hash.

EVE.js 261108.1 `services/ship/beyonceService.js` (SHA-256 prefix `5c13b78749bd`) also calls the shared heading operation.
Its steering caller marks the owner's heading as locally predicted. Eden sends its usual authoritative heading update to
the owner and observers. [EVE University manual piloting](https://wiki.eveuniversity.org/Manual_piloting)

## Positional flight controls

The selected pilot can use the client's positional movement picker (**Q** by default) to fly toward a point in space.
The pinned client sends `beyonce.CmdGotoPoint(x, y, z)` after adding the current ego origin to the picked position.
Eden now handles the three positional coordinates through the same sublight course used to approach a point bookmark.
The ship slows as it approaches the destination. The server rejects nonfinite coordinates and keeps its existing flight
and module restrictions. [EVE University manual piloting](https://wiki.eveuniversity.org/Manual_piloting)

Evidence comes from the decompiled build **3662168** archive (SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`). In
`eve/client/script/ui/inflight/positionalControl.py`, `_ConvertPositionToGlobalSpace` and `_MoveSelected`
(lines 201–216, SHA-256 prefix `e4f4b1f6d55b`) construct the system coordinates. In
`eve/client/script/ui/services/menuSvcExtras/movementFunctions.py`, `_Ship_GoToPoint` (lines 321–326,
prefix `3f4d5b5d1ed3`) passes the three components to the bound ballpark. EVE.js **261108.1**
`services/ship/beyonceService.js` (prefix `5c13b78749bd`) routes those components to its point navigation.
Carbon uses the stored destination in `EvolveGoto` to compute homing thrust.
[Carbon Destiny Ballpark.cpp, revision 27ee40b](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp)

`PositionalNavigationHomesToTheAbsolutePoint` covers the bound request, the Destiny point, invalid coordinates and
sublight arrival in a simulated flight session.

## Personal agent and corporation map filters

November 29, 2026. Eden baseline `80ff0db5`, client build **3662168**.

The selected pilot's `map.GetMyExtraMapInfoAgents()` returns a native Rowset keyed by `fromID` with a `rank` column.
The client multiplies each rank by ten and uses faction, corporation and individual agent standings to determine availability.
Eden takes a snapshot of the selected pilot's committed NPC standings and divides each value by ten at the wire boundary.
The client applies its own access rules and uses zero for missing standings. [EVE University agent standings](https://wiki.eveuniversity.org/Agent#Standing)

`map.GetMyExtraMapInfo()` returns a native Rowset of `characterID` and `locationID`. The modern and legacy map filters
group pilots by solar system. Eden uses current selected-session presence and committed player-corporation membership.
It returns one row per online member with a known-space location, including the caller. Docked locations resolve to their
solar system. Offline pilots, NPC corporations, and locations outside known space are omitted. These visibility limits are
Eden policy because the client consumes locations without establishing the original server's admission rules.

REA 6.10.1 verified archive SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`
(inventory `ev_fa347db309207d151ca4f6971830531d3e8ce47e88bf0109db8610ba702a0231`, selected extraction
`ev_f419180f5f8f4dc745f830c90d34a8992ee11a9be81443c43e2bab193b54d62e`). Offline xdis 6.3.0 decoded the extracted
Python 2.7 bytecode. Both modern filters call the RPC at offsets 12–15. `MapFilterMyAgents._ConstructDataBySolarSystemID`
indexes by `fromID` at 18–24 and scales the ranks at 125–251 (bytecode SHA-256 prefix `3acacc11d6e5`).
`MapFilterMyCorpMembers._ConstructDataBySolarSystemID` reads the two columns and checks `IsSolarSystem` at 45–92
(prefix `1a59145f3847`). `starModeHandler.pyj` confirms both shapes in the legacy map. The pinned English localization
labels the filter **My Corp Members** (234108) and describes the count by current system (1025592)
in `localization_fsd_en-us.pickle` (SHA-256 prefix `3dc0ccb96870`). EVE.js **261108.1**
`mapService.js` (SHA-256 prefix `6c06a8e47c57`) supplies empty Rowsets with the same columns.

**Automated validation** — The exact regression methods are `MapAgentRanksUseOnlySelectedPilotsCommittedStandings`
and `CorporationMapShowsOnlyCurrentOnlineMembersInKnownSpace`. They exercise Blue round trips, selection gating,
malformed requests, committed and rolled-back standings, membership changes, and zero SQL and connection opens.
The three exact methods passed in 7.47 seconds. The final solution build took 6.32 seconds with zero warnings or errors.
The combined filter passed 80 tests in 19.82 seconds (17 seconds of test execution).

```text
FullyQualifiedName~Eden.Protocol.Tests.Maps|FullyQualifiedName~CharacterInteractionHistoryTests|
FullyQualifiedName~InteractionHistoryPersistenceTests|
FullyQualifiedName~CapitalTravelTests.EmptyTubeMenuReadsOnlyFighterBayStacksFromTheBoundShip|
FullyQualifiedName~CapitalTravelTests.Archon|FullyQualifiedName~TypedInventoryTests|FullyQualifiedName~InactiveShipInventoryTests|
FullyQualifiedName~StandupFighterTests
```

Both Python policy suites passed (8 catalog checks in 1.45 seconds, 9 formatting checks in 0.017 seconds).
Formatting, line width, new documentation links, and diff checks passed. Validation used the focused filter above.

**Live acceptance** — Not performed; agent client testing is disabled.

**Optional maintainer checks** — Open both map filters on a pilot with nonzero standings and an online corporation member.

## Preserving rotation during warp alignment

Starting a warp sends `SetSpeedFraction`, `WarpTo`, and the warp effect. The redundant `SetBallVelocity` in the
previous sequence forced Destiny to face the hull toward its current velocity and cleared the turn history.
A peer that is already visible receives the alignment heading and throttle from its current motion state.
Explicit displacement and missed or restarted histories still receive an absolute correction. Observers receive the authoritative
warp state when the peer enters warp, so lock eligibility follows the server's warp start.

Build **3662168** sets ship models' `rotationCurve` to their Destiny ball in `SpaceObject._SetupModelAttributes`.
The original `code.ccp` SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
The native Align menu calls `CmdAlignTo`. Eden's `GotoDirection` and `SetSpeedFraction` response already preserves
the existing velocity. EVE.js **261108.1** likewise uses course and throttle commands for Align (`subwarpCommands.js`,
SHA-256 prefix `eb1fbdfc1d5b`) and omits the velocity setter from its ordinary warp sequence (`warpCommands.js`,
prefix `3d0a7c9976b0`). Carbon's velocity setter snaps the rotation and its ordinary evolution smooths yaw and pitch.
[Carbon velocity setter](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ballpark.cpp#L4774-L4809) ·
[Carbon rotation calculation](https://github.com/carbonengine/destiny/blob/27ee40b38a563d29054b32f64c3ebc87fabaec1f/src/Ball.cpp#L333-L435) ·
[EVE University warp cycle](https://wiki.eveuniversity.org/Warp_Mechanics#Advanced_Warp_Cycle)

**Automated validation** — Exact-method checks covered `WarpWaitsForActualAlignment`,
`AlignToDistantGatePublishesHeadingToObserversCanStopAndThenWarp`, and
`PeerAlignmentStaysOnGridUntilTheServerPublishesWarpEntry`. They exercised Align while moving away from the target,
warp timing for aligned and reversing ships, and observer alignment both with continuous motion and after displacement.

The solution built with zero warnings or errors. The focused filter passed **196 tests** in **84 seconds**.
Both Python policy suites passed **9 checks** each. Style, CSharpier, line-width and diff checks passed.
CSharpier used a temporary exclusion for the ignored `.artifacts` cache after the default check found
unformatted NuGet package XML there. The final sequence took **133 seconds**.

```text
FullyQualifiedName~.FlightSessionTests.|FullyQualifiedName~.GateActivityProtocolTests.|FullyQualifiedName~.AutoNavigationTests.|FullyQualifiedName~.WarpCapacitorTests.|FullyQualifiedName~.CapsuleerTrafficNavigationTests.|FullyQualifiedName~.ShipCollisionTests.|FullyQualifiedName~.TackleTests.|FullyQualifiedName~.BookmarkServiceTests.
```

**Live acceptance** — Not performed; agent client testing is disabled.

**Optional maintainer checks** — While flying away from a gate, use Align To, then repeat with Warp To.
Observe hull rotation in both cases and from a second pilot's view during the warp approach.

## Locations window and scanner bookmark parity

Five cases in build **3662168** exposed mismatches in the bookmark service.

| Native path | Corrected behavior | Pinned consumer |
| --- | --- | --- |
| `AddToKnownFolders(folderID, True)` | Connects the linked folder inactive when all active slots are occupied. An explicit activation still requires a free slot. | `bookmarkSvc.pyj` `AddToKnownFolders`, line 328, handles the inactive folder reply and displays `FolderAddedAsInactiveFolder`. |
| `SearchFoldersWithAdminAccess()` | Returns shared folders the pilot administers, including unconnected folders. | `bookmarksPanel.pyj` `GetAdminFolders`, line 704, creates a shared admin entry for every returned row. |
| `GetFolderInfo` and `UpdateKnownFolderState` | Use `FolderAccessDenied` for revoked access and `BookmarkFolderNoLongerThere` for a deleted folder. | `bookmarkSvc.pyj` `ShowBookmarkFolderInfo`, line 507, displays the access dialog. `UpdateFolderActiveState`, line 445, evicts stale folders for either error. |
| `UpdateSubfolder` | Returns Python `False` for a missing subfolder or a subfolder in a different parent. | `bookmarkSvc.pyj` `UpdateSubfolder`, line 530, shows `BookmarkSubfolderNoLongerThere` on a false reply. |
| `BookmarkScanResult` | Looks up results in the same pilot-scoped directory presented by the scanner. Resolved career signatures can be saved. | `bookmarkSvc.pyj` `ACLBookmarkScanResult`, line 581, forwards the result ID without branching on its source. |

REA 6.10.1 extracted the pinned archive with SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. `bookmarkSvc.pyj` (`9d7c6e3a93be`)
was extracted in `ev_d75582391f9a8b8ca8514fb26cff5ffaa3d937ac72134307590b6d1dd5941421`, and `bookmarksPanel.pyj`
(`ba8032f0cfded`) in `ev_eec027df85a9365b5665fc842a1b45b007d44c92c9720a9ad151011a6b17df75`. Python 2.7 bytecode
establishes the branches above. EVE.js 261130.2 `bookmarkRuntimeState.js` (`c20ad43dbda0`) corroborates the inactive
connection, folder errors and stale rename reply. [EVE University bookmark access and limits](https://wiki.eveuniversity.org/Bookmark)

**Automated validation.** The 10-test exact-method filter passed in 12 seconds. The bookmark cases covered the
full-slot link, shared-only admin search, missing subfolder rename, stale and denied folder requests, and a resolved career signature.
The [affected-class validation](information.md#probe-scan-requests-and-ship-changes) passed 154 tests in 115.74 seconds.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** Open a fourth shared folder link, then reopen a link after its administrator revokes access.
