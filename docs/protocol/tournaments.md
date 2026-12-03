# Hosted tournaments

Eden's tournament referee tool manages a host's own scheduled matches. Set `EDEN_TOURNAMENT_CONFIG` to the path of a
host-controlled JSON file on a resident server. Each arena uses an existing known-space solar system and actual static
object IDs from that system as its approach anchors. The arena center and radius control admission to the start
countdown. Pilots reach the arena through ordinary flight.

The host provisions tournament and series IDs, team names, corporation IDs, captain character IDs, allowed hulls and
point values, and match limits and durations. A series is one match. Example settings for an Eden practice event
follow. Replace the identities and anchors with the host's actual objects and characters.

```json
{
  "refereeAccounts": [1000001],
  "arenas": [
    { "systemId": 30000142, "centerBeaconId": 50001249, "beacons": [50001249], "radiusMeters": 45000 }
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
autobans, scene cleanup, referee teleports and tournament-specific flight controls are outside this implementation.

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

## Source evidence

The original Thunderdome guide describes the referee tool flow for ship bans, fleet checks, warp-in, match tracking
and camera views. The public tournament record describes hull values, pre-match bans and spatial arena use.
[CCP Thunderdome tool guide](https://cdn1.eveonline.com/community/thunderdome/Thunderdome_Tool_Guide_1.0.pdf#page=5) ·
[EVE University tournament record](https://wiki.eveuniversity.org/Alliance_Tournament)

Pinned build `3662168` archive SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
`tournamentRefereeTools.pyj` reads the directory tuple, calls `CreateMatch` through the system moniker, and consumes
team tuples and phase updates. `form_tournament.pyj` consumes the spectator roster. `tournamentmanagement/const.pyj`
defines the phase numbers and `carbon/common/script/sys/serviceConst.pyj` supplies the referee role bit.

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

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.
