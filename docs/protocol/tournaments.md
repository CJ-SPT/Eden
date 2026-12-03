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

The hosted flow uses ordinary in-system movement and combat. Automatic scoring, fleet-boss invitations, captain
autobans, scene cleanup and tournament-specific flight controls are outside this implementation.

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

| Native call | Result |
| --- | --- |
| `GetTourneySetup()` | Tuple containing tournament names by ID, arena anchor lists by system and the active systems. |
| `GetPotentialMatches(tournamentID)`, `GetAllCurrentSeriesMatchDetails(tournamentID)` | Pending series by ID with team names and any assigned arena, plus the first and only match number for each series. |
| `QueryTournamentDetails(tournamentID)`, `QueryShipList(tournamentID)` | Host rules and permitted hull types, or the hull list alone. |
| `MachoResolveObject(systemID)`, `MachoBindObject(systemID, firstCall)` | Node ID and a connection-scoped arena reference with an optional nested reply. |
| `CreateMatch`, `BanShipType`, `UnBanShipType`, `FinalizeBans` | Attach or open a scheduled match, revise its manual bans, and proceed to roster review. Creation returns match ID, beacon IDs and captain IDs. Adding a ban returns that side's current ban list. |
| `UpdateFleetDetails`, `LockMemberList`, `UnlockMemberList`, `AddPlayer`, `RemovePlayer` | Refresh the roster and control its confirmed membership. Successful operations return Python `None` and publish a match update. |
| `CompletePregameChecks`, `StartCountdown`, `AbortCountdown`, `MatchCompleted`, `ResetMatch` | Advance, abort, finish or cancel valid phases. The abort call returns whether it stopped the countdown. |
| `GetActiveMatchForCamera`, `GetMatchSystem`, `GetTeamMembers` | Active match identity, bound system, and two native team lists with pilot, hull, ship and point values. |
| `IsOtherMatchInProgress`, `RemoveSelfFromReferees` | Check for an active match other than the referee's watched match, and stop the current connection's match updates. |
| `TeleportPlayers(matchID, side, beaconIndex)`, `ReturnTeamPlayers(matchID, side)`, `ReturnAllPlayers(matchID)` | Stage one locked team, return the named team, or restore all recorded team departures after the match. Successful requests return Python `None`. |
| `TeleportToArena()`, `TeleportToStation()`, `TeleportRefHome(matchID)` | Move the referee from an approved staging station and restore their own recorded station. The postgame call requires a finished or closed match. |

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

Local EVE.js `261130.2` `server/src/services/tournament/tourneyMgrService.js` SHA-256
`7c304a4abea688fa7fb1a1496251444f076b6c268bc6b6caa18e02236987476a` independently shows the directory and rules
payload shapes. Eden's configured points, roster checks, phase transitions and persistence are host functionality.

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

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.
