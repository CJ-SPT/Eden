# Travel filaments

[Protocol index](../protocol.md) · [Flight and navigation](navigation.md)

## Native deployment and fleet jump

Build **3662168** sends `randomJumpMgr.ActivateRandomJumpFilament(itemID)` from the inventory activation window. The owner
uses `beyonce.CallComponentFromClient(traceID, 'filamentSpoolup', 'JumpThroughRandomFilamentGate')` once the trace is ready.
Both calls return Python `None` on success. The client handles `RandomJumpError` as a list of `(code, args)` tuples and
reads the trace's `ownerID` and `component_activate=(ready, timestamp)` slim fields to offer the jump. Probe scan group
**14** covers filament traces. Nearby observers see the trace on grid. Directional scan and combat probes can find it
off grid, subject to the normal range and scan geometry. [CCP trace mechanics](https://www.eveonline.com/news/view/patch-notes-version-22-02)

Deployment uses one unit from the active ship's cargo. Eden checks ship class, safety, capsuleer log-off timer, eligible
origin, deadspace, proximity and fleet capacity before consumption. Deadspace admission uses the room grids shared with
mission, DED, Incursion and gated militia content. Nearby eligible fleet members are linked at deployment.
A pilot unlinks upon cloaking, changing ships or leaving the 30 km link radius. The trace closes when its owner unlinks or
the 15-minute lifetime ends. At the end of the spool-up, the owner can jump with the remaining eligible links. An owner
who is warp disrupted cannot jump. When a linked passenger cannot jump, the owner can confirm leaving that pilot behind.
Confirmation rechecks the trace and eligibility. The shared transfer commits all eligible pilots in one resident action,
recovers probes, records map travel, applies a 15-minute capsuleer log-off timer, and publishes arrivals after commit.
Checkpoint recovery preserves open traces, their deadlines, consumption and completed travel. Fleets keep their normal
connection lifetime. [EVE University Needlejack overview](https://wiki.eveuniversity.org/Needlejack_filaments)

The pinned catalog has **33 published travel filaments** in this cohort. Six Needlejacks use the eligible nullsec pool
with low or high resident in-space activity. Seventeen Pochven filaments cover three clades, Border, Internal and Home
conduits, Devana Minor Victory exits, and the 2.5-light-year Extraction exits. Nine Ice Storm filaments use their matching
security bands during Eden's recurring December 9 to January 12 Winter Nexus window. Eden chooses storm centers from the
connected map with a daily rotation. The one Exordium filament returns a highsec pilot under 35 days old with at most two
million skill points to Manifest. The old unpublished DSHR-01H Ice Storm filament (`85282`) still has an active
dogma profile. Expired filaments and QA-only keys lack supported profiles. The reference market snapshot stocks 32 of the
33 published types. Hosts can supply the AIR celebration Exordium filament through administrator redemption. [CCP Pochven
filaments](https://support.eveonline.com/hc/en-us/articles/360016789619-Triglavian-Space-Filaments) · [CCP Exordium
geography](https://support.eveonline.com/hc/en-us/articles/27939780240924-Exordium-Starter-Space) · [CCP Winter Nexus](https://www.eveonline.com/news/view/winter-nexus-is-here-2025)

The sealed client archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. Inert inspection
covered `randomJump/client/randomJumpSvc.pyj`, `randomJump/client/randomJumpController.pyj`, `randomJump/error.pyj`,
`menuSvcExtras/movementFunctions.pyj`, `menucheckers/celestialCheckers.pyj`, `spacecomponents/client/components/activate.pyj`,
`probescanning/const.pyj` and `station/agents/agents.pyj` for the confirmation callback. `client/spacecomponentsbytype`
maps trace types **53451**, **56693** and **56879** to the
spool-up component and the proximity sensor. The travel-key dogma records supply the capacity, initial fleet range,
spool-up, Pochven location-list IDs, Extraction distance and Exordium limits. The EVE.js 261108.1
`services/activity/randomJumpMgrService.js` reference, SHA-256
`64b38eeffa51dc242d85dcc96d7b36944a82aab4f8c862108799817feff04c59`, validates item ownership and group before rejecting
trace creation. Eden reuses its existing Blue, Destiny and session-change paths. [CCP spool-up revision](https://www.eveonline.com/news/view/patch-notes-version-23-02)
· [Pochven conduit classes](https://support.eveonline.com/hc/en-us/articles/360017005339-Triglavian-Space) · [EDI Minor Victory roster](https://edencom.space/systems.php#tmv)
· [Carbon Destiny](https://github.com/carbonengine/destiny)

**Automated validation**

The `TravelFilamentTests` fixture exercises native calls and contact rows, single-unit consumption, the exact spool-up and
expiry boundaries, fleet confirmation, checkpoint reopening, secondary-grid deadspace rejection, and Pochven and Exordium
eligibility. Warm trace reads assert zero SQL commands, connections and fitting rebuilds.
The exact filter `FullyQualifiedName=Eden.Protocol.Tests.Flight.TravelFilamentTests.FleetTraceConsumesOneSpoolsAndMovesLinkedFleetAtomically`
passed three cases. The build took 36.34 seconds after Windows file-copy retries, and tests took 12.92 seconds.
The final isolated run passed 12 cases in 9 seconds after a clean 11.84-second build. The filter combined
`TravelFilamentTests`, `NativeCombatProbeScanWarpsToTheLatestPerfectContactOnly`,
`DirectionalWarmReadsUseResidentSourceAndTargetPositionsWithoutSqlOrFitting` and `CovertMobileBeaconSupportsFleetPortalWithHostFuel`.

**Live acceptance**

Not performed; agent client testing is disabled.

**Optional maintainer checks**

- Deploy a Needlejack from an open-space grid and jump with a linked fleet member after the bracket timer reaches zero.
- Scan a trace from another grid with d-scan and combat probes.
