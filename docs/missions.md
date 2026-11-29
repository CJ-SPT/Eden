# Supported mission content

[Documentation index](README.md) / [Implementation and validation record](protocol/agents.md#supported-mission-content-expansion--november-9-2026)

The build-3662168 audit admits **996 definitions**. That includes **155 combat encounters, 196 ordinary deliveries, 92 delivery
storylines, four trade storylines, 50 Data Center missions, 30 mining definitions, 41 Paragon hull exchanges, five R&D bonus
missions, 16 militia encounters, 180 career stages, and 227 epic arc stages**.
The [complete catalog audit](data/mission-support-3662168.csv) lists all **2,892** records and explains why the other
**1,896** are blocked. Militia missions use their own [enlistment and offer rules](protocol/faction-warfare.md).

Ordinary offers with a base ISK reward include a timed bonus of **50% of the quoted base reward** for turn-in within **six hours of acceptance**.
The base reward remains available after that window. Existing saved offers keep their original rewards.
See [timed bonus rules and validation](protocol/agents.md#timed-mission-bonuses--november-14-2026).
To quit an accepted ordinary or storyline mission, return to the issuing agent and confirm **Quit Mission**.
[Quit confirmations](protocol/agents.md#quit-confirmation-at-mission-agents--november-29-2026)
Agents use catalog dialogue for mission offers and outcomes when a stage supplies it.
[Authored mission dialogue](protocol/agents.md#authored-mission-dialogue--november-29-2026)

## Career agents

All **100** career agents in the pinned catalog offer their faction's chain. Each of the five divisions has one version per
empire. Find an agent through the Agency and return to that agent's station to turn in each completed stage.

| Division | Stages per empire | Objectives |
| --- | ---: | --- |
| Enforcer | 10 | Clear sequential waves, recover cargo, approach landmarks and destroy a designated installation |
| Soldier of Fortune | 10 | Combat waves, frigate losses, tackle and remote repair, a damaging approach, and a hostage rescue |
| Explorer | 5 | Find an anomaly, tour training rooms, resolve private data, relic and gas signatures, and return their proofs |
| Industrialist (Entrepreneur) | 10 | Mine, salvage, recover mission cargo, hack containers, make deliveries, and acquire or produce requested goods |
| Industrialist (Producer) | 10 | Mine and refine ore, manufacture from finite-run copies, deliver goods, and recover supplies |

Each chain is once per pilot per agent. Offers and accepted career missions have no expiry. Declining or quitting ends that
agent's chain. Failing a required training objective permits a retry after the next 11:00 UTC downtime. Career bonuses still
have deadlines. The chain supplies catalog gifts such as ships, training equipment and blueprint copies, and the final
turn-in grants direct empire standing. Bring the required hull or module where the briefing calls for it.
[Career agent implementation record](protocol/agents.md#career-agent-chains--november-22-2026)

## Epic arcs

Find the starting agent in the Agency and open a conversation to request the entry offer before travelling.
The agent will tell you if you need to visit to accept it. Follow the agent conversations and Epic Journal.
Accepted missions and unaccepted offers have no expiry. Confirming a branch choice accepts the chosen mission
immediately in the same conversation. Each choice is final for the current run. A referral to another agent opens an offer at the
receiving contact. Supported stages show **Accept Remotely** or **Complete Remotely** in the issuing agent's
conversation when you are away. The mission journal marks those permissions with a speech balloon. Travel to
the required contact or delivery point for physical hand-ins. Return to a starting agent 90 days after
completion and choose **Yes** to begin a new run. In *Angel Sound* and *Smash and Grab*, confirming a decline
or quit also starts the 90-day wait, including a decline of the first offer. Every starting contact observes that wait.
The starting agents of the other five narrative arcs can immediately reoffer a declined entry mission. A repeat
decline from the same agent within four hours costs agent and corporation standings.

| Arc | Level | Starting contact | Stages across all branches |
| --- | ---: | --- | ---: |
| The Blood-Stained Stars | 1 | Sister Alitura in Arnon | 64 |
| Fractured Legacy | 1 | Elias Peltonnen in Kisogo | 3 |
| Visions of Greatness | 1 | Cassandra Ahfrim in Manifest | 8 |
| Angel Sound | 3 | Angel, Amarr or Minmatar contacts | 22 |
| Smash and Grab | 3 | Guristas, Caldari or Gallente contacts | 20 |
| Penumbra | 4 | Aursa Kunivuri in Josameto | 40 |
| Right to Rule | 4 | Karde Romu in Kor-Azor Prime | 24 |
| Syndication | 4 | Roineron Aviviere in Dodixie | 27 |
| Wildfire | 4 | Arsten Takalo in Frarn | 19 |

The higher-level entry contacts use effective standings. Later contacts unlock through the chain. Epic arc payouts
use the catalog's ISK, item and timed rewards. Faction rewards apply directly to the faction designated by the branch.
Each completed stage in the seven narrative arcs counts toward a storyline invitation for its issuing agent's faction
and the mission's level. The tally excludes the ORE and AIR training arcs.
[Storyline progress and completion standings](protocol/agents.md#storyline-progress-and-completion-standings--november-29-2026) ·
[Epic arc implementation record](protocol/agents.md#epic-arc-chains--november-22-2026) ·
[Branch acceptance](protocol/agents.md#epic-arc-branch-acceptance--november-29-2026) ·
[Remote actions](protocol/agents.md#epic-arc-remote-actions--november-29-2026) ·
[Remote entry offers](protocol/agents.md#remote-epic-arc-entry-offers--november-29-2026) ·
[Pirate Epic Arc decline and quit](protocol/agents.md#pirate-epic-arc-decline-and-quit--november-29-2026) ·
[Repeat entry declines](protocol/agents.md#repeat-epic-arc-entry-declines--november-29-2026) ·
[Confirming Epic Arc replays](protocol/agents.md#confirming-epic-arc-replays--november-29-2026)

## Mining content

| Level | Admitted definitions |
| --- | --- |
| 1 | Eight ore definitions, including Starting Simple, Bountiful Banidine, Asteroid Catastrophe and the pirate-agent version of Oh, the Augumene! |
| 2 | Ten ore definitions, including three Mercium Belt layouts, Unknown Events, and pirate-agent versions of Mercium Belt and I Don't Ask |
| 3 | Stay Frosty (ice), available through eligible Minmatar agents |
| 4 | Five ore missions, Cheap Chills (ice), Gas Injections, and four Like Drones to a Cloud definitions |

Request and accept an offer from a Mining division agent. Warp to the pocket from the mission tracker, harvest every
objective deposit, and return the required stack quantity to the agent's station. Turn-in accepts cargo from the active
ship's eligible holds and the personal station hangar. Bring the appropriate ore laser, ice harvester, or gas tool.
Each deposit retains its saved quantity across visits and restarts. Eden suppresses residue and critical bonus units on
these deposits so the exact stock can satisfy the objective. See the [implementation record](protocol/agents.md#mining-missions---november-12-2026).
*Like Drones to a Cloud* requires harvesting all 425 units of Chartreuse Cytoserocin and clearing four required drone
waves before turn-in. A fifth wave can arrive if the mission is still active.
[Like Drones to a Cloud encounter record](protocol/agents.md#like-drones-to-a-cloud--november-29-2026)
The pirate-agent records for *Oh, the Augumene!*, *Mercium Belt* and *I Don't Ask* use the same mining pockets and
offer slots as their older counterparts. [Pirate-agent mining variants](protocol/agents.md#pirate-agent-mining-variants--november-29-2026)

## Combat content

| Family | Admitted variants | Definitions |
| --- | --- | --- |
| Avenge a Fallen Comrade | Angel level 1 (two templates), Guristas level 2, Serpentis level 2 (two templates), DED levels 1–2 (two templates each) | 9 |
| Retribution | Angel, Guristas, Sansha (two templates) and Serpentis (two templates); level 3 | 6 |
| Angel Cartel Spies | Levels 1–4 | 4 |
| Guristas Spies | Levels 1–3 | 3 |
| Serpentis Spies | Levels 2–4 | 3 |
| Sansha Spies | Levels 2–4 | 3 |
| Blood Raider Spies | Level 4 | 1 |
| Attack the Angel Hideout | Level 2 | 1 |
| The Seven's Brothel and The Seven's Prison Facility | Levels 2 and 3, respectively | 2 |
| Eliminate a Pirate Nuisance | Angel, Blood, Guristas, Sansha, Serpentis; level 1 | 5 |
| The Blockade | Guristas levels 1–3, Sansha levels 1 and 3, Angel and Blood Raiders level 3, and the original level-one reconstruction | 8 |
| The Assault | Guristas, level 4 | 1 |
| The Mordus Headhunters | Level 4, three templates sharing the reviewed dungeon | 3 |
| Dread Pirate Scarlet | Both catalog templates, level 4, same reviewed dungeon | 2 |
| Stop the Thief | Mercenaries, levels 2–4 | 3 |
| War Situation | Amarr targets, two level-four Minmatar Security stages | 2 |
| The Black Market Hub | Mercenaries, two level-three catalog variants | 2 |
| The Disgruntled Employee | Mixed mercenary and drone pocket, two level-one catalog variants | 2 |
| The Spy Stash | Guristas, level 3 | 1 |
| The Hidden Stash | Angel, Blood, Guristas, Sansha, Serpentis; levels 1 and 2 | 10 |
| Duo of Death | Angel, Blood, Guristas, Sansha, Serpentis; levels 3 and 4 | 10 |
| Eliminate the Pirate Campers | Sansha and Serpentis level 1; Thukker level 2; Angel level 3 | 4 |
| Eliminate the Stargate Campers | DED levels 2–3 (two templates each) | 4 |
| The Small Armory | Angel Cartel, level 3 | 1 |
| Ritualist Raids | Blood Raiders, level 4 | 1 |
| Seek and Destroy | Angel and Guristas levels 1–3; Sansha levels 1–2; Blood levels 1 and 3; Serpentis levels 2–3; two Thukker-supplier templates using the same Sansha dungeons | 14 |
| The Score | Angel and Guristas level 1, Blood and Serpentis level 2, Guristas level 3 | 5 |
| The Roving Rogue Drones and The Drone Infestation | Level 1 | 2 |
| Rogue Drone Harassment | Levels 2 and 3, four templates per level | 8 |
| Attack of the Drones | Rogue Drones, level 4 | 1 |
| Cargo Delivery | Angel levels 1–2, Blood levels 1–4, Serpentis levels 3–4 | 16 |
| Unauthorized Military Presence | Levels 1–4 across seven factions | 10 |
| Smuggler Interception | Eight faction variants across levels 1–4 | 8 |

Avenge a Fallen Comrade requires destruction of the **Habitat** in the Angel, Guristas, Serpentis and level-two DED pockets; guards are optional and no cargo is required. Level-one DED instead requires all six DED soldiers. Each variant retains its empty entrance room and acceleration gate. The remaining variants with unverified reinforcement triggers stay blocked. See the [evejs comparison and validation](protocol/agents.md#avenge-a-fallen-comrade--november-14-2026).

The [spy-content milestone](protocol/agents.md#verified-spy-objectives--november-15-2026) adds Guristas level two
(destroy group 2), Serpentis level three (destroy group 3), and Sansha levels two through four.
Sansha levels two and three require the spy hulls; level four requires the entire third group, including its battleship.
Other guards and sentries are optional. Sansha spies display their pinned hull names: Centior Cannibal, Centatis Specter,
and Centatis Devil/Wraith, respectively. Report-specific group aggro and custom spy labels are not reconstructed.
Level-three Guristas Spies requires the three spies in its first group. Level-four Serpentis Spies requires all eight
ships in its combat pocket and permits all seven sentries to survive. Both retain the catalog's empty entrance gate.
[Higher-level spy reports and bindings](protocol/agents.md#higher-level-guristas-and-serpentis-spies--november-23-2026)

Retribution completes when the **outpost** is destroyed; clearing its guards alone does not complete the mission.
The empty entrance and acceleration gate remain present. Optional armory loot and report-specific group aggro are
not reconstructed. See the [verified outpost bindings and evejs comparison](protocol/agents.md#retribution-outpost-missions--november-15-2026).
The [second combat-content milestone](protocol/agents.md#level-three-combat-content-and-sansha-outposts--november-15-2026)
adds the Sansha outposts and four level-three Seek and Destroy variants. Guristas/Blood Seek requires only the
reported second group; Angel/Serpentis requires every initial enemy. Serpentis's optional post-completion Chief Guard
spawn remains excluded because the report supplies no timing or quantity.

The numeric definitions and report revisions are in [the embedded manifest](../src/Eden.World/Agents/missions-3662168.json). The [exporter](../tools/Export-MissionCatalog.py) and [additional content compiler](../tools/mission_content.py) bind report names to exact pinned catalog types, factions, geometry, objective types and quantities. Unknown or ambiguous names fail export. Mixed rogue-drone groups use their own faction. The Pirate Nuisance Angel/Guristas definitions now match the catalog's actual faction assignments: **920 Angel, 916 Guristas**.

The Hidden Stash permits the warehouse blitz: guards remain optional, the warehouse releases **15 Small Sealed Cargo Containers**, and turn-in consumes the recovered **150 m³** objective. Optional scenery loot remains excluded. The Sansha level-two report lists duplicated structures; the pinned dungeon has one objective warehouse, and that catalog geometry takes precedence.

Duo of Death requires both named combatants, with optional sentries/spider drones. Only the last objective carrier releases **one Special Delivery**, type **11068**, through ordinary personally owned wreck inventory. The Guristas level-three report's nonexistent `Pithatis Usurper` alternative is excluded; the catalog resolves its reported Death Dealer and Revolter alternatives. The required Seek and Destroy groups follow the reports' blitz descriptions; unspecified reinforcement scripts are not fabricated.

Each encounter selects one deterministic alternative from each reported group. Variable counts use a recorded roster when available and otherwise use the report's upper bound. Reported distances guide selection among the pinned room's native NPC anchors; missing distances retain explicit Eden hints (typically 20–25 km). Fixed batteries use their own catalog positions, and ship groups use deterministic spacing around the selected anchors. See [mission layout corrections](protocol/agents.md#mission-layout-corrections--november-9-2026) for placement policy and save compatibility. Catalog twins are admitted only when their full `killMission` payload matches a reviewed encounter and they do not declare chains or extra scripts. This is a content reconstruction, not recovery of CCP's hidden mission selection or NPC-group tables.

The Blockade uses four kill-triggered reinforcements. The final wave's leader completes the objective in the
level-one and level-two variants and the level-three Angel and Sansha variants. The level-three Guristas and Blood Raider
variants require all five final battlecruisers. Earlier defenders can survive in each case.
[Level-three evidence](protocol/agents.md#level-three-blockade-variants--november-23-2026) ·
[Other Blockade variants](protocol/agents.md#the-blockade-variants--november-23-2026)

The level-three Guristas Score locks the second gate behind the first combat pocket's guards. The four ships
at the radio telescope complete the final objective. The Drone Infestation requires destroying its Drone Silo.
In both level-two Smuggler Interception variants the last of two destroyed transports drops ten Militants for turn-in.
[Encounter evidence and validation](protocol/agents.md#mission-gap-expansion--november-22-2026)

The level-four Mordus Headhunters requires clearing the first combat pocket to open the second gate. The final objective
requires the full Mammoth group in pocket two. The three other groups are optional. [Encounter evidence](protocol/agents.md#level-four-mordus-headhunters--november-23-2026)

The Scarlet entrance gate lets fleetmates follow for ten seconds after a pilot uses the reusable Gate Key.
[Fleet follow windows](protocol/agents.md#fleet-follow-windows-on-keyed-mission-gates--november-29-2026)

In *Stop the Thief*, destroy The Thief at levels two and three. At level four, destroy the opening Mercenary
Overlord to bring in Shadow, then destroy Shadow. The target sends one unit of Reports to the mission owner's
ship on grid if it has room. Otherwise the wreck holds the Reports. Return the Reports to the issuing agent.
[Encounter evidence](protocol/agents.md#stop-the-thief--november-29-2026)

*War Situation* requires destroying the Amarr Lookout and its defenders in part one. In part two, clear the
first combat pocket to unlock the inner gate, then destroy the General's Quarters and the remaining defenders.
[War Situation encounter record](protocol/agents.md#war-situation--november-29-2026)

In *The Black Market Hub*, destroy all ten mercenary ships in the first combat pocket to open the second gate.
The four missile batteries can survive. Destroy the Docked Bestower in the final pocket and return its ten Small
Sealed Cargo Containers. In *The Disgruntled Employee*, take the entrance gate and destroy The Ex-Employee.
The two Rogue Drones can survive. [Encounter records](protocol/agents.md#black-market-hub-and-disgruntled-employee--november-29-2026)

The Blood Raider Spies requires the six ships in the third group. Attack the Angel Hideout requires the Angel cruiser
and its five escorts. The Seven's Brothel and Prison Facility each require a named leader and one bodyguard.
[Encounter evidence](protocol/agents.md#reported-security-mission-targets--november-23-2026)

Rogue Drone Harassment locks the second gate until the initial combat pocket is clear. Level two requires the Wrecker Alvum
in the final pocket. Level three uses the reported variant that requires the first two final groups, with the separate Bomber
Alvum optional. [Encounter evidence](protocol/agents.md#rogue-drone-harassment--november-23-2026)

In *Attack of the Drones*, each of the four opening ships brings in a separate reinforcement group. Destroy all four
opening ships and their reinforcements to finish the mission. [Encounter record](protocol/agents.md#attack-of-the-drones--november-29-2026)

In *Cargo Delivery*, take the shipment from the mission warehouse about 39 km from the warp-in and return it to the agent.
The Blood Raider level-one and level-two patrols respond when your ship approaches. The other ambushes respond when you
take cargo. The level-four Serpentis defenders are already on grid when you arrive. All combat is optional.
[Encounter record](protocol/agents.md#cargo-delivery-warehouse-ambushes--november-29-2026)

In *Unauthorized Military Presence*, recover ten Marines or Militants from the transport wreck and return them to the
agent. Level-one Gallente requires both combat pockets. Level-four Angel requires clearing the entrance gate. In the
level-two Angel and level-four Blood Raider variants, wait for the convoy to arrive after entering the transport pocket.
[Encounter record](protocol/agents.md#unauthorized-military-presence--november-29-2026)

In *Smuggler Interception*, recover ten Militants from the transport wrecks. Both level-four variants and level-three
Guristas lock the second gate until the first combat pocket is clear. Approaching the level-one Serpentis transports
or damaging a level-one Blood Raider patrol destroyer brings in optional reinforcements.
[Encounter record](protocol/agents.md#smuggler-interception--november-29-2026)

Eliminate the Stargate Campers requires defeating the DED patrol in a single normal-space pocket.
The Small Armory and Ritualist Raids require clearing the ships guarding the second gate. Destroy the
Small Armory to finish its mission. Ritualist Raids also requires the six destroyers and two battleships
in the cathedral pocket. Sentries are optional in both complexes.
[Encounter evidence](protocol/agents.md#stargate-campers-and-guarded-structures--november-23-2026)

## Paragon hull exchanges

Visit IRIS at a Paragon station and bring the requested packaged hull. The issuing station's personal hangar and
the active ship's Cargo Hold are eligible. Acceptance issues no hull. The pinned catalog sets each hull's Alpha and
Omega payouts. Completion credits the pilot's EverMarks wallet and matches the amount for their player corporation.

Offers and accepted missions each have a 24-hour window. The character can decline and request another hull without
a penalty. A completed turn-in closes the character's other Paragon offers and starts the same 23-hour cooldown at
every IRIS location. Eden rotates through the verified hulls by mission ID for each agent. The 32 ammunition, four
standing-reward, and one singleton Heraldry records remain blocked pending gameplay evidence.
[CCP's Paragon mission rules](https://support.eveonline.com/hc/en-us/articles/6807979979036-Heraldry-and-Emblems)

## R&D bonus assignments

With a research project running, request a bonus assignment from the R&D agent. Mineral Acquisition consumes
300, 900, 2,700, or 8,100 Tritanium for levels one through four. The Special Delivery issues one singleton package
for delivery to the marked station. Eden alternates between the two and starts the next assignment's deterministic
12–23-hour cooldown when the current one ends. An assignment is available immediately when starting eligible research
without prior assignment history.

Turn-in grants one day's research points at the current project rate, direct agent and corporation standing,
and one completion toward the ordinary storyline tally. Passive research and datacore purchases use the same
project as before. Cancelling research closes its current mission and cancels any pending invitation.
The agent posts an invitation in Notification History after one day on a new project, or after the cooldown for a finished assignment.
Requesting the mission early takes the place of that invitation.
[Invitation delivery](protocol/agents.md#research-and-storyline-invitation-history--november-29-2026) ·
[Invitation schedule](protocol/agents.md#scheduled-research-mission-invitations--november-29-2026) ·
[Research assignment reports](https://wiki.eveuniversity.org/index.php?title=Research_missions&oldid=216855)

## Trade missions and item rewards

Materials For War Preparation joins the ordinary sixteen-completion storyline pool at levels one through four.
Its level comes from the completed missions, while the storyline agent itself remains level one.

| Level | Catalog mission | Required ore | Normal item reward |
| --- | --- | --- | --- |
| 1 | 15553 | 1,000 Veldspar | One random +1 Limited attribute implant |
| 2 | 15554 | 1,500 Scordite | One random +2 Limited Beta attribute implant |
| 3 | 15555 | 10,000 Omber | One random +3 Basic attribute implant |
| 4 | 15556 | 8,000 Kernite | One random +4 Standard attribute implant |

Mine or buy the exact regular ore. Acceptance issues no ore. Deliver personally owned packaged stacks from the
active ship's Cargo Hold or the agent station's personal hangar and dock at that station to turn in. Other owners,
stations, specialized holds, nested containers, singleton lookalikes and different ore types do not qualify.
Eligible split stacks combine, only the required quantity is consumed, and excess ore remains.

The offer quotes one of the five attribute implants uniformly and saves its type and quantity immediately. Reads,
acceptance and restarts retain that exact quote. Turn-in atomically consumes ore, pays the mission and adds the
implant to the issuing pilot's personal hangar at the agent station. Duplicate turn-in cannot grant it twice.
The implant is a normal reward and remains payable after the six-hour ISK bonus expires, until mission expiry.
Decline, quit and expiry grant nothing. Native objectives use fetch, with no acceptance gift or dungeon bookmark.

The report supplies the ore and implant grades. Completion pays the existing ISK and time bonus, grants
corporation and faction standing, and gives no personal agent standing or LP. Item rewards are personal.
Storyline faction gains also apply capped, single-hop derived changes for known faction relationships.
Quitting an accepted storyline or letting its completion timer expire costs standing with the issuing faction
and its friends.
[Storyline progress and completion standings](protocol/agents.md#storyline-progress-and-completion-standings--november-29-2026) ·
[Storyline failure standings](protocol/agents.md#storyline-failure-standings--november-29-2026)

Level-five storylines, other special-agent trade lifecycles, blueprint-copy rewards and timed item rewards remain unavailable.
See the [trade engine and reward checkpoint record](protocol/agents.md#resident-trade-objectives-and-item-rewards--november-15-2026).

Trade templates account for 460 catalog definitions. This milestone supplies shared player-sourced fetch objectives
and saved normal item rewards. Four generic storylines and the 50 Data Center definitions below are admitted;
the remaining 406 retain their additional blockers.

## Data Center agents

All **50** native Keeping Crime In Check tag-turn-in definitions are available through their **57** assigned agents.
These are one-time offers tied to those agents, rather than missions in the ordinary sixteen-completion storyline pool.
Find the public Data Center beacon in the agent's actual solar system, then approach the named agent ship.
Its catalog home station does not provide this mission service.

| Pirate tag family | Grades | Required quantity |
| --- | --- | --- |
| Angel, Blood, Guristas, Sansha and Serpentis | Copper | 3 tags |
| Each of the same five families | Bronze, Silver, Brass, Palladium, Gold, Electrum, Crystal, Platinum and Diamond | 20 tags |

The agent's level sets effective standing thresholds of **0 / 1 / 3 / 5** for levels one through four, under existing
standing-skill and clone-grade rules. Request, accept and turn in within **2,500 m of the agent hull surface**.
Bring personally owned packaged tags in the active ship's Cargo Hold. Remote hangars, other ships and foreign cargo
do not qualify. Acceptance issues no free tags. Only the required quantity is consumed, and excess remains.

Completion, decline, quitting and offer/accepted expiry permanently end that pilot's assignment with that agent.
Reopening the conversation or restarting the server cannot reset it. Agents sharing a Copper mission definition
still have separate one-time assignments. Existing Eden base ISK, six-hour bonus and direct corporation/faction
standing gains apply, with zero LP and personal rewards. Accepted quits and expirations apply the Eden direct
agent and corporation loss baseline. Data Center assignments apply direct standing changes only.

Ordinary pirates now supply all 50 required tag types through lootable wrecks. Eden uses a stable **25%** chance of
one matching-faction tag: frigates supply Copper/Bronze, destroyers Silver/Brass, cruisers Palladium/Gold,
battlecruisers Electrum/Crystal and battleships Platinum/Diamond. These are explicit Eden drop rules; hidden CCP
drop tables are not reproduced. Rogue drones and unrelated factions do not supply pirate tags.

Native agent hulls and offsets from each Data Center beacon are preserved. Each public dungeon has one stable Eden
system placement shared by all visitors. Other COSMOS, career, research and epic-arc assignments retain their own
blockers. See the [complete-family implementation and validation record](protocol/agents.md#data-center-family-and-one-time-space-agents--november-15-2026).

## Mission chains

Five Distribution chains contribute **14 delivery stages**. *War Situation* contributes two combat stages.

| Chain | Ordered catalog mission IDs | Level | Agent division | Supplier faction |
| --- | --- | --- | --- | --- |
| Save the Trees | 4838 → 4839 → 4840 | 1 | Distribution | Minmatar |
| Hauling Fur | 4841 → 4842 → 4843 | 1 | Distribution | Gallente |
| Hunting a Heretic | 4844 → 4845 → 4846 | 1 | Distribution | Amarr |
| For the Troops | 4847 → 4849 → 4853 | 1 | Distribution | Caldari |
| Tidings of Conflict | 1382 → 1383 | 4 | Distribution | Minmatar |
| War Situation | 1384 → 1388 | 4 | Security | Minmatar |

Only the first stage enters the ordinary offer pool. Completing a stage atomically pays its rewards, consumes any
required cargo and offers the next stage through the same agent. Reopen the conversation or request the next mission to view
that saved offer. Courier cargo is issued on acceptance. Later stages require the immediately preceding completed
stage for the same pilot and agent; they cannot be rolled independently. Missing or ineligible later content excludes
the whole chain. Checkpoints retain offers, progression and exactly-once settlement.

Declining, quitting or expiring a stage ends that run; the agent returns to its ordinary root pool. Existing Eden
reward, supplier and route rules apply per stage. Each completed ordinary
stage advances the storyline counter once. Each stage uses its own seven-day offer and acceptance deadline and
six-hour bonus; shared chain timers and alternate branches are not inferred from mission titles.
See the [engine, evidence and validation record](protocol/agents.md#resident-mission-chain-progression--november-15-2026).

In *Tidings of Conflict*, collect packaged Reports from the nearby pickup station and return them to the issuing agent.
The second stage issues singleton Reports in the agent's station for delivery to a nearby station.
[Route evidence](protocol/agents.md#tidings-of-conflict--november-29-2026)

The remaining ordinary chains require verified bindings or additional mechanics for their parts. Special agents and epic
arcs use their own progression rules and eligibility.

## Singleton courier cargo

Ten definitions require a single indivisible item:

| Mission | Catalog IDs | Definitions | Cargo |
| --- | --- | --- | --- |
| Transaction Data Delivery | 2305–2312 | 8 delivery storylines | One Transaction And Salary Logs |
| Salve for Sis | 4837 | 1 ordinary delivery | One Secure Coded Package |
| Tidings of Conflict (2 of 2) | 1383 | 1 ordinary delivery | One Reports |

Acceptance creates a distinct item in the issuing station's personal hangar. It cannot be stacked or repackaged.
Move it through the normal ship cargo inventory and deliver it from the active ship's Cargo Hold or the personal
destination hangar. Packaged lookalikes, foreign-owned items, nested containers and specialized holds do not satisfy
these objectives. Its identity and singleton state survive checkpoints; turn-in consumes one eligible item once.

The volume-based level policy puts the first two families at level one. Tidings of Conflict uses its reported level four.
All three use Eden's station route, ISK/LP/standing rewards and six-hour bonus. Transaction Data Delivery still requires sixteen completed missions of
the same faction and level. Published reports also describe different pickup routes, collateral and random implant
rewards; those are not implemented by this inventory milestone. See the [implementation record](protocol/agents.md#singleton-mission-cargo--november-14-2026),
[Transaction Data Delivery report](https://wiki.eveuniversity.org/Transaction_Data_Delivery) and
[distribution mission list](https://wiki.eveuniversity.org/Distribution_mission_reports).

## Short-deadline deliveries

Four previously blocked catalog definitions now use their authored deadlines:

| Mission | Catalog ID | Eden level | Offer / completion window |
| --- | --- | --- | --- |
| A Change in Management | 2723 | 1 | 2 hours |
| A Change in Management | 2742 | 4 | 4 hours |
| Medical Delivery | 13771 | 1 | 8 hours |
| Wee Bug Problem | 13773 | 2 | 12 hours |

The completion window starts at acceptance. Turn-in must occur strictly before its deadline; restart does not extend it.
Levels retain the cargo-volume policy below. Timed ISK bonuses still use the separate Eden six-hour policy; the mission's
completion deadline always takes precedence. See [deadline validation](protocol/agents.md#catalog-mission-deadlines--november-14-2026).

## Delivery policy

All standalone stack-based or single-item singleton `BasicCourierMission` and `GenericStorylineCourierMission` records whose cargo and lifecycle fit the existing implementation are admitted. The catalog supplies the exact item and quantity. Original names, briefing localization and supplier faction/corporation restrictions are retained. Supplier restrictions apply both to generating offers and accepting saved offers; combat offers also exclude attacks against the issuing agent's faction.

The client catalog omits courier agent-level assignments. Existing eight level assignments remain unchanged. Additional deliveries use this explicit **Eden policy**, based on total cargo volume:

| Cargo volume | Agent level |
| --- | --- |
| Up to 320 m³ | 1 |
| Above 320 through 1,000 m³ | 2 |
| Above 1,000 through 5,000 m³ | 3 |
| Above 5,000 m³ | 4 |

These bands are not CCP level assignments. Rewards use Eden's existing level/difficulty/social-skill rules. Outbound cargo starts at the issuing agent's station. Eden first selects a neighboring station, preferring the corporation, then checks for another station in the same system. When neither is available, it selects a station at the shortest reachable gate distance, preferring the corporation among equally distant stations. The inbound part of Tidings of Conflict uses this selection for its pickup. Missing catalog deadlines retain seven days. Authored positive deadlines apply to both the offer and the completion window; acceptance starts a fresh window. The existing twenty definitions stay first in their eligible offer pools, followed by the expansion in stable order. Supplier restrictions mean an individual agent offers only a subset of the total pool. Generic delivery storylines still require sixteen completed missions for the same faction and level.

Chain parts outside the complete reviewed sequences above, scripted objectives/node graphs, initial gifts, other singleton forms, non-expiring or longer-than-seven-day lifecycles and fixed item rewards are excluded from the ordinary courier pool. Specialized lifecycles use their own agents and eligibility. Non-Data-Center COSMOS and level-five combat remain unavailable. Many excluded combat records reference hidden `npcGroupingID` values without publishing roster contents or objective triggers. Those need verified reports and explicit bindings.

Gameplay references: [University distribution reports](https://wiki.eveuniversity.org/Distribution_mission_reports), [agent types and divisions](https://wiki.eveuniversity.org/Agent), and the revision-specific encounter links recorded per definition. The source reports describe gameplay; pinned catalog records determine build-specific identities. Source inspection and automated checks do not establish native client acceptance.

## Reproducing the content

Run from the repository root against the read-only catalog:

```powershell
python tools/Export-MissionCatalog.py --catalog src/Eden.Server/data/catalog.sqlite
python tools/Export-MissionFixture.py --catalog src/Eden.Server/data/catalog.sqlite
python tests/Eden.Protocol.Tests/Persistence/mission_content_test.py
```

The first command emits the runtime manifest and exhaustive CSV audit. The second captures **1,025 types and 6,209 source records**, plus Data Center system geography, for automated tests. These include authored NPC alternatives, objective cargo, reward alternatives, geometry, faction and corporation references, Paragon and R&D missions, and loot dependencies. SDE mission records retain the English name fallback. The fixture captures native English messages separately. Chain, trade, Data Center, Paragon, and R&D execution tests use the resident world.
