# Hosted tournaments

Eden's tournament referee tool manages a host's own scheduled matches. Set `EDEN_TOURNAMENT_CONFIG` to the path of a
host-controlled JSON file on a resident server. Each arena uses an existing known-space solar system and actual static
object IDs from that system as its approach anchors. The arena center and radius control admission to the start
countdown. Pilots can reach the arena through ordinary flight or from the host's approved staging stations.

The host provisions tournament and series IDs, team names, corporation IDs, captain character IDs, allowed hulls and
point values, and match limits and durations. A series is one match. Example settings for an Eden practice event
follow. Replace the identities and anchors with the host's actual objects and characters.

```json
{
  "refereeAccounts": [1000001],
  "arenas": [
    {
      "systemId": 30000142,
      "centerBeaconId": 50001249,
      "beacons": [50001249],
      "radiusMeters": 45000,
      "stagingStations": [60003760]
    }
  ],
  "tournaments": [
    {
      "id": 71,
      "name": "Harbor Cup",
      "maximumPoints": 32,
      "matchSeconds": 120,
      "overtimeSeconds": 0,
      "maximumPilots": 3,
      "bansPerTeam": 1,
      "shipPoints": { "601": 7, "587": 9 },
      "series": [
        {
          "id": 0,
          "red": { "name": "Stonewake", "corporationId": 98000000, "captainId": 90000001 },
          "blue": { "name": "Northlight", "corporationId": 98000001, "captainId": 90000002 }
        }
      ]
    }
  ]
}
```

Referee privileges use the authenticated account role `ROLE_TOURNAMENT` (`1 << 36`). Eden advertises it to accounts
named in the host file and recognizes it on accounts that already hold it. The direct ship list is available to selected
pilots. Tournament administration and camera data require a referee. A bound match tool also requires the referee to
be in space in its arena system. The binding is local to the connection and can carry the first call. A new bind for
the same open series and arena reattaches to the saved match.

## Match lifecycle

Referees create the next available series in a published arena, apply the tournament's manual bans, and finalize them.
The pregame roster includes each registered captain and eligible pilot members of their actual fleet. Refreshing an
unlocked roster picks up eligible fleet changes. A locked roster retains its pilot identities, and eligible additional
corporation members can be added explicitly. Roster reads show the current hull, ship, location, points and any
corporation, eligibility or ban errors. A match only proceeds when both rosters are locked, their actual ships are
online in the arena system and their points fit the limits. An account can field one pilot across the two teams.

Teams then move within the configured arena radius. The referee starts a ten-second countdown. The saved match
captures the entering pilot, ship and live connection IDs. Resident maintenance rechecks eligibility on its first tick
at or after the deadline, including when no referee is observing. A failed recheck or a restart during countdown
returns the match to warp-in. A referee can abort an unexpired countdown, cancel a pregame match or complete an
active match. The configured match plus overtime duration also completes the match. An active referee session sends
a native `ProcessTournamentMatchUpdate` dictionary when the revision changes. The camera uses the recorded entrants
once play starts, including after checkpoint reopen.

## Referee controls and participant prompts

In warp-in and countdown, a referee can prevent the two match rosters in that system from moving, warping, locking
targets or launching drones. Throttle restrictions stop an active sublight course on its next flight update. A warp
restriction cancels alignment to warp and blocks new warp orders. Ships already in warp finish their current flight.
The lock restriction cancels outgoing pending and completed locks and prevents new acquisition. Drones already in
space can be recovered. The four flags appear in the native referee update and clear when the countdown succeeds,
the match closes, or the process restarts. Referees outside either roster and other pilots in the system are unaffected.

A referee can invite one eligible pilot from each team corporation to submit bans during the ban phase. The client
gets `OnTournamentPerformBan` with its prompt ID, allowance, current bans by side, deadline, node and tournament.
Each pilot can submit catalog-backed bans or pass before the 60-second deadline. The owner checks the current ban
allowance when accepting a response and commits the entire selection at once. The referee can finalize the bans and
close outstanding prompts. Submitted bans persist across checkpoints.

In pregame, a referee can nominate a qualified member of an unlocked team's corporation through `OverrideFleetBossID`.
The nominee sees `OnChangeFleetBoss` with the nominating referee and must accept using that same selected session.
The native response has no prompt ID, so a session receives at most one captain prompt. An unaccepted or declined
nomination expires in 60 seconds. On acceptance, the match records the new captain and rebuilds the roster from their
actual fleet, subject to corporation, account and roster limits. Outstanding prompts end when the process restarts.

With `allowBannedFlagships` enabled in the hosted tournament rules, a referee can approve one banned-hull exception
per team. The exception applies to the recorded pilot and individual hull. The hull retains its catalog point value
and must pass all other roster, location and eligibility checks. The exception and accepted captain are saved with the
match. Automatic scoring is outside the hosted implementation.

## Fancy UI combat telemetry

The bound referee and camera tools can read the two enrolled fleets during countdown and combat. Eden samples the
ships on the configured grid, with one shared snapshot per arena per second. Remaining effective hit points use the
current fitted shield, armor and hull resistances against an even mix of the four damage types. Nominal damage capacity
uses fitted online turrets, loaded missile launchers and deployed damage drones. Recent damage per second comes from
successful damage settlements against the opposing roster. The repair bar measures actual hit points restored by
remote assistance within the same roster. Both measured rates use the latest five one-second buckets.

Control shows fitted target-control modules and the effective tackle and electronic warfare currently applied to the
opposing roster. Match telemetry follows the exact entering ships and limits both ends of a measured action to the
published arena radius. The bounded combat window starts empty at match start and after process restart. The native
clock displays the full configured hosted duration at the normal simulation speed, including any overtime minutes.

## Arena travel and restoration

`stagingStations` enables travel for the arena and lists the actual NPC stations that may originate a trip. The host
may provide `redBeacons` and `blueBeacons` to select distinct approach lists of up to four entries per side. Each ID
must already belong to the arena's `beacons` list. A side without its own list uses the first four shared anchors.
Pilots arrive at separated positions near the chosen anchor, cleared against the known arena geometry.

Only a referee in the arena can move a team. Every pilot in the locked pregame roster must use their active owned
approved ship, be selected and docked at an approved staging station, and satisfy the normal travel checks. The move
and its per-pilot departure receipts commit together. Normal session transitions and inventory notifications announce
the new locations. A referee can move only their own selected ship to the center approach from an approved dock.

The departure receipt identifies the original pilot, ship, station, arena and, for a team, its match and side. A return
restores that exact station. The eligible ship must be inside the original arena's return corridor and either be the
original owned ship or the capsule named by its recorded arena loss. A subsequent pod loss can retire the receipt
without moving the replacement clone or issuing a ship. The corridor extends four configured arena radii around
the published anchors. Normal docking, mobility and weapons restrictions still apply, and existing combat timers,
wallet balances and item ownership stay with their original owners. A failed team return rolls back the batch. A
committed receipt survives checkpoint reopen and can restore a qualifying ship after its player disconnects.

Team returns are available in pregame and warp-in, or after a match closes or completes. Return outstanding team
journeys before resetting the match or opening another match in that arena.

After a completed match, `CleanupGrid` clears empty wrecks of the recorded entrants that the opposing team destroyed
within the arena radius and combat interval. It preserves the losses, eligible wrecks still holding loot or a stored
ship, and wrecks outside that match or grid.

| Native call | Result |
| --- | --- |
| `GetTourneySetup()` | Tuple containing tournament names by ID, arena anchor lists by system and the active systems. |
| `GetPotentialMatches(tournamentID)`, `GetAllCurrentSeriesMatchDetails(tournamentID)` | Pending series by ID with team names and any assigned arena, plus the first and only match number for each series. |
| `QueryTournamentDetails(tournamentID)`, `QueryShipList(tournamentID)` | Host rules and permitted hull options, or the options alone. Each option is a tuple with its catalog name and type ID. |
| `MachoResolveObject(systemID)`, `MachoBindObject(systemID, firstCall)` | Node ID and a connection-scoped arena reference with an optional nested reply. |
| `CreateMatch`, `BanShipType`, `UnBanShipType`, `FinalizeBans` | Attach or open a scheduled match, revise its manual bans, and proceed to roster review. Creation returns match ID, beacon IDs and captain IDs. Adding a ban returns that side's current ban list. |
| `StartAutobanning(matchID, tournamentID, redCharID=…, blueCharID=…, totalNumBans=…)`, `BanShip(banID, shipTypeIDs)` | Request bounded bans through the arena binding, and submit the recipient's complete selection through the direct service. |
| `UpdateFleetDetails`, `LockMemberList`, `UnlockMemberList`, `AddPlayer`, `RemovePlayer` | Refresh the roster and control its confirmed membership. Successful operations return Python `None` and publish a match update. |
| `OverrideFleetBossID(matchID, side, pilotID)`, `ExecuteMemberChange()` | Invite a corporation member through the arena binding. The selected nominee's direct acknowledgement changes the roster. |
| `OverrideError(matchID, pilotID, error)` | Approve the host-enabled flagship exception for a hull whose only outstanding error is the match ban. |
| `OverrideMoveRestrict`, `OverrideWarpRestrict`, `OverrideLockRestrict`, `OverrideDroneRestrict` | Accept a match ID and a Python boolean. `True` restricts that action. The native match update publishes the four named flags. |
| `CompletePregameChecks`, `StartCountdown`, `AbortCountdown`, `MatchCompleted`, `ResetMatch` | Advance, abort, finish or cancel valid phases. The abort call returns whether it stopped the countdown. |
| `GetActiveMatchForCamera`, `GetMatchSystem`, `GetTeamMembers` | Active match identity, bound system, and two native team lists with pilot, hull, ship and point values. |
| `GetFancyDetails(matchID)` | Two six-field fleet telemetry tuples, native phase and timing fields, and the two ban lists. Fleet bars are Python `None` outside countdown and combat. |
| `IsOtherMatchInProgress`, `RemoveSelfFromReferees` | Check for an active match other than the referee's watched match, and stop the current connection's match updates. |
| `TeleportPlayers(matchID, side, beaconIndex)`, `ReturnTeamPlayers(matchID, side)`, `ReturnAllPlayers(matchID)` | Stage one locked team, return the named team, or restore all recorded team departures after the match. Successful requests return Python `None`. |
| `TeleportToArena()`, `TeleportToStation()`, `TeleportRefHome(matchID)` | Move the referee from an approved staging station and restore their own recorded station. The postgame call requires a finished or closed match. |
| `CleanupGrid(matchID)` | Remove eligible empty match wrecks after completion and return Python `None`. |

## Source evidence

The original Thunderdome guide describes the referee tool flow for ship bans, fleet checks, docked team transfers,
warp-in, match tracking, and postgame returns. The public tournament record describes hull values, pre-match bans
and spatial arena use.
[CCP Thunderdome tool guide](https://cdn1.eveonline.com/community/thunderdome/Thunderdome_Tool_Guide_1.0.pdf#page=5) ·
[EVE University tournament record](https://wiki.eveuniversity.org/Alliance_Tournament)

Pinned build `3662168` archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
`tournamentRefereeTools.pyj` reads the directory tuple, calls `CreateMatch` through the system moniker, and consumes
team tuples and phase updates. Its travel buttons use the same system moniker, zero-based side and approach indices,
and no client-supplied destination coordinates. `form_tournament.pyj` consumes the spectator roster.
`tournamentmanagement/const.pyj` defines the phase numbers and `carbon/common/script/sys/serviceConst.pyj` supplies
the referee role bit.

Pinned `tournamentRefereeTools.pyj` passes restriction booleans and reads `moveRestrict`, `warpRestrict`,
`lockRestrict` and `droneRestrict` in match updates. It also shows the autoban keyword names, captain nomination,
flagship error and postgame cleanup arguments. `tourneyUISvc.pyj` and `tourneyBanUI.pyj` show both notifications and
the node-addressed direct acknowledgement calls. Both ban selectors consume named `(label, typeID)` options from
the hull directory. `ServiceCallGPCS.pyj` connects a direct service to the supplied node.
`form_tournament.pyj` reads six live fleet statistics for each side in `GetFancyDetails`, plus timing and ban lists.
The Fancy UI refreshes every 100 simulated milliseconds, with a repair bar scaled as one minute of repair throughput.
`tournamentmanagement/tournamentTimerFormatter.pyj` reads the overtime slowdown index and durations. The client
defines the tuple layout and chart scale. Eden derives its hosted measurements from the resident fitting and combat owners.

Local EVE.js `261130.2` `server/src/services/tournament/tourneyMgrService.js` SHA-256
`7c304a4abea688fa7fb1a1496251444f076b6c268bc6b6caa18e02236987476a` independently shows the directory and rules
payload shapes. Eden's configured points, roster checks, phase transitions and persistence are host functionality.
The donor's autoban and membership acknowledgement methods have no active match state. Eden verifies their effects
against its own resident rules and the pinned client arguments.

## Validation

**Automated validation.**
`FullyQualifiedName=Eden.Protocol.Tests.Tournaments.HostedTournamentTests.RefereeBindsOneHostedSeriesAndRunsActualRostersThroughPersistentMatchPhases`
passed in 27.87 seconds (45.07-second build, 31.65-second test invocation). It covers the role and binding boundary,
actual corporation and ship roster checks, bans and countdown abort, exact maintenance start, restart during a
pending countdown with reconnected ships, and in-progress checkpoint recovery through completion. Five focused
neighbor cases passed for character logoff, safe logoff, world migration and ESS reserve payouts. All nine catalog
setup checks passed.

`FullyQualifiedName=Eden.Protocol.Tests.Tournaments.TournamentTravelTests.NativeArenaJourneysOnlyMoveLockedOwnedShipsAndRestoreTheirRecordedStationsAcrossCheckpoint`
passed in 22.53 seconds alongside the original lifecycle test (66.88-second build, 25.47-second invocation). It
checks all six travel requests, the staging and referee boundaries, replay, group-return rollback under a weapons
timer, preserving PvP timer expiry and wallet balances, and returning the same ships to their recorded stations after
checkpoint reopen. Nine focused neighbor cases passed for ordinary translocation, station undock and character logoff.

The referee rules and prompt changes passed six exact method filters in a clean baseline with the tournament changes
applied, with a 40.75-second build and 20.82-second test invocation. The lifecycle test ran in 15.11 seconds and also
checks the four restriction flags, denied flight and combat operations, cancellation of an outgoing lock while an
unrelated incoming lock remains, release at the countdown deadline, and cleanup that preserves loot and loss records.
`FullyQualifiedName=Eden.Protocol.Tests.Tournaments.HostedTournamentTests.NativeOffersAuthorizeRecipientsEnforceExactExpiryAndPersistCaptainAndFlagship`
passed in 1.93 seconds. It covers the native prompt arguments, cross-pilot and replay rejection, the last accepted
pre-deadline ban, rejection at the deadline, captain consent and checkpoint recovery of the captain, bans and hull
exception. The other four exact filters selected the arena travel test above and the following cases.

- `AutoNavigationTests.AlignToDistantGatePublishesHeadingToObserversCanStopAndThenWarp`
- `TargetingTests.LockUsesScanTimeAndNotifiesBothPilotsUntilUnlocked`
- `CombatDroneTests.PartialLaunchConservesStackAndFiveDroneLimitAcrossRepeatedRequests`

All nine catalog setup checks and `Format.ps1 -Check` passed in the tournament validation checkout.

The Fancy UI changes passed five exact test methods in the tournament validation checkout. The build took 12.27
seconds and the test command took 14.49 seconds. The hosted lifecycle test above ran in 11.99 seconds and checks the
native telemetry shape, referee access, the shared sample, a real PvP hit and webifier, damage expiry and updated
effective health. The arena travel case above and the following exact cases also passed.

- `TournamentTelemetryTests.FleetRatesIncludeOnlyCommittedEligibleDamageAndRepairsUntilTheWindowCloses`
- `RemoteRepairTests.WarmRemoteRepairPaysAndSettlesOnceOnResidentWorld`
- `TackleTests.ResidentMonitorTackleViewsKeepUnrelatedSnapshotsAndRemoveCommittedEffectsWithoutSql`

The related cases cover arena and roster attribution, timed rolling rates, the committed amount and source of a
remote repair, repeat settlement, and authoritative tackle visibility without SQL. All nine catalog setup checks and
`Format.ps1 -Check` passed.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.
