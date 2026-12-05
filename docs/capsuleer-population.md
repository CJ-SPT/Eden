# Capsuleer encounters

[Documentation index](README.md) / [Implementation evidence](protocol/capsuleers.md#galaxy-wide-station-and-gate-traffic)

## Inspecting bots and organizations

In server administration, open **Population** and choose **Bots**, **Corporations**, or **Alliances**. Search by
name or ID, or by ticker for organizations. Open a result to inspect it, follow links between related entries,
and use **Refresh population** to update the current view.

- **Bots** show their current activity, recorded objective, waiting reason when available, location, ship, wallet,
  next scheduled action, training queue, and career or PvP hull goal when recorded. A PvP fit blocker explains why a
  purchase is pending. In active simulation time, the inspector shows time to first purchase, first sortie, and first
  personal income and PvP redeparture after the latest earned PvP ship loss. If an action is waiting
  to retry after an error, the inspector shows the action and its error message.
- **Corporations** show the CEO, headquarters, wallet, roster, pending applications, relocating bots, open
  industry jobs, the forward depot when one is assigned, and sovereignty assignments for bot-founded corporations.
- **Alliances** show the executor, member corporations, due bills, claimed systems, and bot sovereignty assignments
  for alliances founded by a bot or containing a bot-founded corporation.

Enabled bots can retain an assignment while the simulation is paused. Time until a bot's next action is measured in
active simulation time. Skill queue timestamps are in UTC. [Implementation record](protocol/capsuleers.md#population-inspector)

## Population controls

Open **Player bots** in the server web editor. **Bot population** sets the world-wide cap. Under **Where bots work**,
choose a region or solar system to set work access, station traffic density or mining crew size. A blank field inherits
its value from the region or the world settings. Enter zero to pause that part of the home roster. Visitors and pilots
based in other systems can still pass through under the usual access rules. Expand **Ambient traffic** for the world
station traffic default and watched-gate visitors. Save for restart and restart the server to apply the revision.

Reducing a limit pauses excess pilots and preserves their identities, ships, possessions, losses and activity. When
slots reopen, Eden reuses eligible saved pilots before preparing new ones.

UUA-F4, J7HZ-F, and A821-A are excluded from bot work and transit. Saved bots based or physically present there
are suspended during startup and free their active slots for eligible pilots.

Station traffic and gate visitors have independent limits. A zero station density can still admit configured gate visitors;
the main population switch pauses both, including miners. Reciprocal gate observers share visitor identities.
Suspended jobs retain their remaining timing and cannot produce offline rewards or duplicate starter grants.
See [configuration details](world-configuration.md#autonomous-population).

The station-traffic multiplier scales each established system's geography-based traveler roster. With **Prepare bots in
unvisited systems** enabled, occupied systems get first call on available slots. Eden then rotates new pilots between
nullsec, lowsec and highsec stations. It starts with lowsec and nullsec communities on opposite ends of a usable gate
so rival crews can form within reach of one another. Within each security band, the next full crew goes to a different
region before another station in the first region. A world with a full cap needs an open slot for a new founder.
Pilots already admitted can still travel. The regional work permissions apply to all three bands.
Existing travelers can continue through empty systems and dedicated miners can work the belts in their home systems.

Watching either end of a stargate can bring additional visitors through it. Those pilots use the same ships, station
waits and gate transfers throughout their trips. An established visitor can continue when players move away from the
gate. Players on the receiving side see arrivals appear in Local. Active roaming gangs and escorted shipments can also
cross empty systems.

**Run bots without players** is on by default. Background travel and work continue while the server runs. Turning it off pauses
the bot clock whenever no player has selected a character. Server restarts resume from saved time without replaying downtime.
[Eligible lowsec and nullsec patrols and gangs](protocol/capsuleers.md#lowsec-and-nullsec-border-patrols)
can start in unobserved systems. Active bots also contribute to the star map's sampled in-space and docked populations.
[Unattended capsuleer traffic](protocol/capsuleers.md#unattended-capsuleer-simulation--november-23-2026)

A failed community expansion rolls back that community while others continue. Completed communities survive and are reused on restart.
Unexpected system and gate-visitor preparation failures retry automatically while the system remains eligible for
preparation, with backoff from one to thirty seconds. Already committed founders and visitors are reused. Membership
changes wake retry waits early, and a busy system can defer its turn while others prepare.
See the [retry implementation record](protocol/capsuleers.md#population-preparation-retries---november-16-2026).

New traffic ships are prepared in a separate memory workspace and written in bounded community batches.
Matching ship setups reuse validated blueprints. Background hauler validation releases the live world owner;
each committed community registers its new jobs with the running scheduler.
See the [startup performance record](protocol/capsuleers.md#batched-population-startup--november-10-2026)
for measurements and automated persistence checks. A running server must be rebuilt and restarted to use these changes.


The **Population** page shows active cap usage, region and system access, effective home roster limits, and counts for
saved, enabled, paused, scheduled and watched-system pilots. Prepared totals include saved communities in empty systems. Deferred systems keep a
pending-preparation label. Use **Refresh population** while pilots travel. Local shows pilots currently in your
system. Delayed Local keeps its normal privacy rules.

## Activity-funded PvP ships

A new established world starts with the Standard market and **Buy dedicated PvP fits from the market** enabled.
**Fund bot refits** defaults on for new and existing saves. The server pays for available fits, replacements, ammunition,
drones and qualifying skillbooks at purchase. Bots with empty wallets can still re-equip. Find both controls under
**Player bots → PvP roams & regional conflicts**.

An eligible pilot chooses a complete fit from the installed zKillboard traffic snapshot and saves that goal. It trains
the hull and fitting skills at dock and earns ISK in its current ship. Ratters earn bounties, and miners can sell surplus
ore after checking production and moon-supply needs. With refit funding off, the pilot spends only personal ISK above
its starting cash on PvP fits. It can shop at a reachable market for the full fit. After boarding, it looks for a
higher-stage hull or a better-equipped fit at the same stage and keeps its previous ships.
After losing its PvP ship, a surviving capsule can return through stargates to its parked work ship. A blocked route
or unavailable work station sends the capsule to an ordinary refuge.
When local allies already have suitable ships, a bot can choose its first fit to fill a missing tackle or logistics role.
The station needs stock for the whole fit and another ammunition load within the pilot's budget.
[Import zKillboard traffic](#zkill-backed-travelers) · [Fit progression and validation](protocol/capsuleers.md#bot-pvp-fit-progression-and-rat-damage)

## Mining fleets

With simulated miners enabled, entering an eligible high-security system forms a local mining fleet. A Venture and a
Covetor, Retriever or Procurer work the same belt. Systems with at least three usable ore belts also receive a Hulk,
Mackinaw or Skiff when the catalog supports one. Saved Ventures keep their existing pilots and ships. New barges and
exhumers train the prerequisite skills and use Strip Miner I. A catalog without the required kit supports a solo Venture.

Fleet members join a belt already being worked, pick separate rocks where available, and start locking within their
fitted range. They share reports of empty and threatened belts. Miners take their own ore home when their holds fill.
When the home belts are stripped, an idle crew member can take a gate to a usable highsec belt and bring the ore
back to its current base.
Mining crews use the same population switch and local activity rules as solo miners.
[Implementation and validation](protocol/capsuleers.md#capsuleer-mining-fleets)

## Bot-led player corporations

Docked school-corporation bots can found or apply to corporations during their normal active-play work. A founder needs
six eligible simulated pilots whose communities are at most one jump from its station. Pilots compare openings by
career, station services, taxes and travel. They can discover nearby employers while docked and look farther within
the region for corporations with paid advertisements. An application, an offer and acceptance happen on separate reviews.

Look up a member in Local or station guests and open its corporation in Show Info to see the CEO, ticker and headquarters.
Membership persists across restarts, density changes and ship loss. Pilots with prior player-corporation employment
keep their employment choices. The first bot founder in each headquarters system receives
Corporation Management I and a one-time allowance for the normal 1,599,800 ISK fee. Later founders need the skill and pay from their own wallets. [Autonomous recruitment](protocol/capsuleers.md#autonomous-corporation-recruitment)

New charters draw from several naming styles and save their chosen name, ticker and logo at founding. Existing
charters retain their names unless an administrator confirms a refresh for a legacy-generated bot charter with
no human members. [Bot corporation identities](protocol/capsuleers.md#bot-corporation-identities)

### Recruiting and joining

Open a bot corporation in Show Info and use **Apply to Join**. If applications are open and the corporation has room,
the bot CEO sends a normal offer. Accept it in the corporation application window to join. A human CEO handles
applications manually after taking over the corporation.

A CEO, Director or Personnel Manager can invite a bot through the normal character invitation menu. A bot reviews the
invitation on a later NPC station dock once its assignments allow it to move. The destination needs a route of at most
seven jumps that the ship can fly. A loaded hauler waits for its destination. A bot already employed by a human-led
corporation stays with that corporation. Normal CEO and role restrictions apply to departures.

Some recruits then take their ship and supplies to company headquarters or to a station suited to their career.
The ship travels through gates, and the pilot starts its regular work from the new base after docking. The first destination
can be seen in the pilot's ordinary travel. [Relocation and checkpoint behavior](protocol/capsuleers.md#bot-corporation-relocation)

Established members of bot-led corporations consider changing employers after eight hours of active play and at least
30 minutes of continued interest in a materially better offer. A corporate headquarters change can trigger another
move. A successful freight escort can introduce pilots to a friendly corporation. [Retention and roster diagnostics](protocol/capsuleers.md#bot-corporation-retention)

Roaming gangs, escorts and gate camps use current corporation and alliance membership. When a roster splits across
unaffiliated corporations, a roaming gang cancels its patrol and returns home. Corporate and alliance mates are
excluded from autonomous patrol targeting. [Recruitment and gang implementation](protocol/capsuleers.md#bot-corporation-recruitment-and-gangs)

### Autonomous alliances

Established bot corporations can combine with a neighboring bot corporation under a shared alliance ticker. Each corporation
needs six active simulated members. The founder uses existing ISK for the normal registration fee and needs enough left in its
bill division for the proposed monthly dues. A partner joins through the standard 24-hour application process. A funded executor
can recruit a third corporation. Once admitted, members share the alliance affiliation used by roaming gangs and escorts.
[Alliance policy and validation](protocol/alliances.md#autonomous-bot-alliances)

### Corporation industry

Miners in bot-led corporations can manufacture catalog products to fill local buy orders. They can use an original or a
licensed copy from their hangar, refine suitable ore, and buy missing ingredients or an original locally. The corporation
funds purchases and factory charges from its wallet and receives the proceeds from the completed goods. The bot checks
the recipe's skills, facility restrictions, expected proceeds and available funds before installing a job.
[Manufacturing policy and validation](protocol/capsuleers.md#demand-driven-bot-manufacturing)

When local stock and offers cannot cover the batch, a corpmate can collect the remainder from another station within
three jumps. The hauler combines needed materials sold at the same station, carries what fits, and unloads into the
manufacturer's factory hangar. Cargo and the return trip survive a restart.
[Nearby procurement](protocol/capsuleers.md#nearby-procurement-for-bot-factories)

At stations with a laboratory, a funded corporation can buy the inputs for Miner II, copy the Miner I original,
invent a licensed copy and manufacture up to five modules for public sale. The ordinary job deadlines and invention
outcomes survive restart. [Miner II production](protocol/capsuleers.md#autonomous-miner-ii-production)

When local sellers cannot supply the invention datacores, corporate haulers visit reachable R&D agents, earn research
points and pay the ordinary redemption fees from the corporation's wallet. They can take other jobs while research
advances. The research projects and paid deliveries survive restart.
[Miner II datacore supply](protocol/capsuleers.md#miner-ii-datacores-from-rd-agents)

Factories can also refine ore already in the operator's hangar and manufacture missing Miner II components from owned
materials and an available blueprint. The component job delivers back to the operator for assembly.
[Miner II component production](protocol/capsuleers.md#miner-ii-components-from-owned-materials)

Venture specialists stage from market stations, reach nearby nullsec Mercoxit belts and sell their mined ore.
They try alternate systems when the closest deposit is depleted or already has two assigned expeditions.
A factory short of Morphite can send a corporate hauler to collect the ore in enough trips to run a refining portion.
[Mercoxit mining and factory freight](protocol/capsuleers.md#mercoxit-mining-and-factory-freight)

Corporate haulers can run planetary colonies for missing factory inputs. They plan from the catalog, supply the
colony through customs and carry the finished product to the factory. Miner II's first planetary input is Mechanical Parts.
[Bot planetary production](protocol/capsuleers.md#bot-planetary-production-and-factory-freight)

A Miner II factory short of reaction-based components can build a corporate Athanor. A hauler deploys it at a reachable
moon, delivers the core, service modules and fuel, and starts a native extraction once the refinery is ready.
[Bot moon refineries](protocol/capsuleers.md#bot-moon-refineries)

#### Corporation ammunition supply

Bot corporations can produce and trade **Iron Charge S**. A miner docked at an NPC factory with a market can refine owned
ore or buy missing minerals. It can also buy a blueprint original from the local market. The factory uses the catalog recipe
and normal job time. Delivered ammunition enters corporate Market Deliveries, and the corporation pays to list it on the usual
public market. Player orders participate at the normal price priority.

A separate bot corporation with a compatible patrol fit can send a hauler up to three jumps to collect an available order when
its headquarters reserve falls below 100 rounds. The hauler buys up to 200 rounds, subject to funds and actual cargo capacity.
It delivers the surviving cargo to the buyer's corporate reserve. Compatible corpmates can draw rounds from that reserve
on their regular resupply stops. [Ammunition supply implementation](protocol/capsuleers.md#corporation-ammunition-supply)

<a id="paid-merlin-replacement"></a>

### Paid ship replacement

A bot in a bot-led corporation uses its loss record to replace the ship and fit at the NPC market station where its
capsule docks. The corporation funds the missing parts, and players or other corporations can fill its local buy orders.
After 30 minutes, the bot cancels unfilled bids, reclaims the remaining escrow and looks for a complete fit it can
afford from local stock. [Replacement policy and validation](protocol/capsuleers.md#dynamic-paid-ship-replacement)

## Temporary gate camps

Eligible combat pilots can form a three-ship camp at a local gate. A scout reports visible ships, a fitted tackler can
hold a target, and a damage pilot fires after locking. Camp members share recent sightings and disperse when outnumbered.
Nullsec camps are enabled by default, with a 20% chance per eligible departure during an open shift. The default
shift lasts 240 seconds, followed by an equally long closed period. Operators can set the chance to 0–100% and the
duration to 30–1,800 seconds. **Gate camp routine settings** can set a different closed period and withdrawal threshold.
The separate lowsec option defaults off and permits only legal targets when enabled.

Bubble use defaults on. With the full catalog, 12% of newly generated nullsec combat fits can be interdictors.
Change the percentage or disable bubble launches in the simulated pilot settings. New camp Sabres have an autocannon,
a scrambler and three real disruption probes. Simulated travelers obey bubble drag and catch geometry and can burn clear.

## Faction warfare patrols

New established worlds enable **Faction warfare patrols**. On an existing world, check **Player bots → PvP roams & regional
conflicts → Faction warfare patrols** and save for restart to enable it.
Eligible pilots look for reachable current Frontlines in either empire warzone. They select a staging station and
an eligible complex based on their faction, standing, fit, and access, and use normal stargates and acceleration
gates. By default each faction can send up to two pilots to each reachable Frontline. The faction warfare routine
settings allow administrators to set that cap, patrol range and duration. Changes in the front, access, or site
availability can end a sortie and send the pilot back to an accessible dock.
[Patrol operations and rewards](protocol/faction-warfare.md#dynamic-faction-warfare-patrols)

<a id="independent-nullsec-expeditions"></a>

## Independent lowsec and nullsec expeditions

Armed pilots can leave a highsec home by stargate. Hunters prefer nullsec when scouting reports and committed hunters
give nearby destinations equal priority. Independent belt-ratting trips require nullsec. Route selection accounts
for ammunition and remembered threats. A pilot who needs a dedicated combat fit can visit a stocked trade hub, buy the
ship and fittings, and bring them home for a sortie. Refit funding or the pilot's own earnings cover the purchase.
A stationless system can be the destination when the pilot has a reachable return dock. After a quiet sweep, the hunter
can search up to two more systems on neighboring gates within the same ten-minute hunt.
The Population inspector shows the recorded journey while it is active.
[Expedition selection and persistence](protocol/capsuleers.md#independent-nullsec-expeditions)

## PvP roams

Lowsec and nullsec PvP roams default on. The default roam chance is 75% per eligible departure, and 80% of new eligible traffic
pilots are selected for combat fits. The roam chance applies to local patrols, gang formation and independent
roaming expeditions. Independent belt-ratting expeditions use a separate 10% draw and yield to a selected roam when
the pilot can do both. Both configurable percentages accept 0 to 100.

Existing worlds retain their saved values. Set **Roam chance per departure (%)** to 75 and **Combat fits for new
lowsec and nullsec pilots (%)** to 80 in **Player bots** to adopt those defaults on restart. The combat-fit share
applies to new pilots. Existing pilots use the combat ships they already own or can acquire through their work.
Local patrols visit up to four belts and gates, hold briefly on each grid and return to their station.
Equipped hunters consider a gang first and reserve one third of solo departures for local patrols or camps. On their
other solo departures they can take the expedition draw before checking for a local patrol.
An eligible highsec combat pilot can also stage at its corporation's lowsec or nullsec headquarters or forward depot
after the destination has a replacement hull and kit in stock.
Armed travelers also use the roam chance at outbound lowsec and nullsec gates, including in stationless systems. A pilot selected
to hunt waits 18–40 seconds for a visible target, can stay longer in a fight, then continues the original trip.
Pilots delivering freight, shopping for supplies or retreating continue through the gate. In lowsec a hunter
needs a legal target under Crimewatch, such as an opposing militia pilot while enlisted.

Solo patrols and roaming gangs draw from the same combat fits. The Catalyst carries blasters, the Thrasher
autocannons, the Cormorant railguns and the Corax light missiles. Catalysts and Thrashers use scramblers.
The Cormorant and Corax carry warp disruptors. All four destroyers carry an afterburner, damage control and local repair.

Cruisers carry 10MN afterburners and medium local repair modules. The Caracal uses rapid light missiles and
the Moa uses dual 150mm rails, both with warp disruptors. The Stabber uses autocannons and the Thorax uses
blasters, both with scramblers.

The Drake uses heavy missiles and the Raven uses cruise missiles, both with warp disruptors and large shield
boosters. The Hurricane uses medium autocannons and the Megathron uses large blasters, both with scramblers
and armor repairers. Battlecruisers carry 10MN afterburners and battleships carry 100MN afterburners.

New combat pilots can fly all 296 combat-capable frigate through battleship hulls supported by the pinned
build. Of eligible non-interdictor combat draws, 40% use the sixteen authored fits and 40% choose among the
280 additional hulls. The remaining 20% can use an armed combat fit from the traffic snapshot, with a Merlin
fallback if the imported choice is absent or fitted for mining. Pilots keep the ships assigned to them. See the
[catalog coverage and sixteen exceptions](protocol/capsuleers.md#catalog-wide-frigate-through-battleship-patrols).
[Battlecruiser and battleship fits and combat checks](protocol/capsuleers.md#battlecruisers-and-battleships-for-solo-patrols-and-gangs),
[Patrol cruiser fits and combat checks](protocol/capsuleers.md#cruisers-for-solo-patrols-and-gangs),
[destroyer fits](protocol/capsuleers.md#destroyers-for-solo-patrols-and-gangs) and
[Tech II frigate fits](protocol/capsuleers.md#tech-ii-frigates-in-bot-gangs).

New miner and traveler warp orders wait four to eight active seconds before issuing warp alignment. Ships continue
ordinary subwarp movement during preparation and can be locked and tackled. The saved deadline survives checkpoints
and pauses with the pilot's active clock; repeated reads do not extend it. A warp already in progress completes normally.
Offensive regional raids and interceptions can engage suitable neutral pilots in nullsec without waiting to be attacked;
escorts and defensive objectives retain their narrower targeting policy. Friendship and normal combat legality still apply.
[Tactical implementation and evidence](protocol/capsuleers.md#milestone-3-nullsec-engagement-and-warp-preparation).

### Persistent roaming gangs

With **Persistent roaming gangs** enabled (default on), eligible lowsec and nullsec pilots can assemble existing ships into a
three-to-six-ship hunting gang. **Roaming gang size** defaults to four. Formation follows the ordinary roam chance
unless a separate chance is set in **Roaming gang routine settings**.
A gang needs at least three available combat ships, including separate scout and tackle pilots, and a connected lowsec or nullsec
station route or a witnessed local defensive objective. By default the route reaches up to three jumps and
wingmates can rally from docks up to two lowsec or nullsec jumps away. The gang returns if its members miss the rally
deadline. Sparse communities continue using solo roams.

Gangs retain their home, roster, leader, roles and route across checkpoints and restarts. The scout departs first;
the main body regroups at gates and shares short-lived target reports. A fitted scout can hold a player or rival bot
when damage support is near the target or is already in warp and can arrive before the scout expects to lose tackle.
Logistics pilots can lock and repair a damaged wingmate with fitted remote armor or shield modules.
A lone scout reports the contact and can wait briefly for backup. The gang returns after reaching its endpoint, suffering
losses, or exhausting its sortie time. Individual pilots use their own fits, damage application, health, ammunition and
capacitor to decide how to engage. Kiting ships preserve range while tacklers close. Lost hulls remain lost.

Active gangs keep traveling in unoccupied systems when unattended simulation is enabled. They pause while the
server is stopped or when unattended simulation is disabled and the last human leaves. Their combat contacts use
resident state. Disabling gangs orders surviving active members home after restart;
disabling all player bots pauses the entire population. New settings follow the ordinary save-and-restart workflow.
[Implementation and automated evidence](protocol/capsuleers.md#smarter-pilots-and-persistent-roaming-gangs--november-17-2026).

### Regional conflicts

**Regional conflicts** defaults on. Lowsec and nullsec communities share a patrol affiliation with others in their
constellation. They can discover a rival across a regional border. Gangs use existing ships for raids at rival extraction
sites, interception of transport corridors, escorts for real loaded freight, and responses to witnessed attacks or rival incursions. Reports
expire; pilots still need visible, legal targets. Regional groups do not confer sovereignty or faction-warfare membership.

Defenders watch the reported grid for up to two minutes while both fleets arrive. When a scout reports a rival at the
far end of a gate, its wing can cross after regrouping. A bot that moves or starts a target lock after jumping drops
its gate cloak. [Fleet interception and visibility checks](protocol/capsuleers.md#rival-gang-interception-at-gates).

An operation needs available crew and a public objective. The default range is three jumps through lowsec or nullsec.
**Regional operations per group** accepts 1–3, default 1. By default the launch interval is two minutes and losses
delay further offensive launches for five active minutes. **Regional conflict routine settings** sets these values;
defense and escort work remain available. Pressure, rivalries, losses, kills, objectives and deadlines survive restart.
Corporations stage offensive deployments during staggered UTC shifts. Escorts and defenses can launch at any hour,
including gate screens around an allied hub under attack. Recent combat sightings can divert a gang to exposed freight.
Sparse groups continue their ordinary individual routines.

With **Start new sovereignty claims** also on, bot alliances with a home claim can dispatch an Entosis pilot to an
eligible rival hub or campaign node. The expedition uses the executor's supplies and leaves its dues reserve in place.
[Bot attacks on rival sovereignty](protocol/sovereignty.md#bot-attacks-on-rival-sovereignty).

Escorts are assigned to existing owned freight at the start of its real route. The freighter waits for guards at gates;
the operation succeeds when the original cargo is actually delivered. Missing cargo, lost guards, retreat and finite
rendezvous or sortie deadlines can abort it. Escorted shipments share the active-gang exception for unoccupied systems.
Disabling regional conflicts returns its gangs home and releases freight to normal
travel after restart. Population shows regional groups, pressure and operation outcomes.
[Implementation and automated evidence](protocol/capsuleers.md#regional-bot-conflicts--november-17-2026).

## Pilot awareness

World Configuration exposes situational awareness, belt ratting and combat anomaly ratting independently. All three default
on. Cautious miners can leave a threatened belt in dangerous space. Bolder miners finish their paid cycle. Loaded haulers
remember danger and may turn back. Ratters with usable weapons select from suitable belts and ordinary public combat anomalies.
Roaming hunters recheck fresh reports from their own group between grids. A report can point them to an unvisited belt or gate
when their current directional scan has no better lead.
[Scouting and encounter replay](protocol/capsuleers.md#independent-nullsec-encounters-and-late-scouting-reports)

## Hauler freight

The ordinary generated fleet includes fast, bulk and specialist haulers. Cargo follows the trip and hull.
Scan a mineral hauler for minerals, an ammunition transport for charges or a local courier for supplies.
Cargo is finite and can survive in the wreck. An empty return leg is possible.
Untouched legacy Badgers with the original 100 units of ore convert at their next safe dock.
[Implementation and old-save coverage](protocol/capsuleers.md#generated-hauler-hulls-and-freight).

In **Player bots → Hauler freight**, set the ordinary and courier budget ranges in ISK. Ordinary trips default to
150,000-750,000 ISK and eligible courier trips to 800,000-4,000,000 ISK. Defaults are 8% courier selection among
eligible hulls, 14% empty subsequent trips and 50% wreck survival per freight stack. Actual loads can fall below
budget due to hold capacity, unit volume or indivisible items. Valuation uses the bundled sell-price snapshot,
then catalog base price. Unpriced items are skipped.

Leave the cargo type list blank for standard goods or enter up to 64 distinct published inventory type IDs.
Materials, modules, charges, commodities, drones, asteroids and planetary goods are accepted where the hold permits them.
An explicit list replaces the default pool. An empty compatible pool produces an empty hold. A zero minimum and maximum
disable that budget. Disable regional hulls to select the Badger where available. Changes activate on restart.
Onboard freight retains its identity until delivery or destruction. Wreck survival uses the active setting at loss.

## zKill-backed travelers

An optional local `traffic.sqlite` beside the world database supplies real pilot names, varied supported ships and complete victim fits. It is loaded at startup, and gameplay makes no network requests. An absent, incompatible or corrupt snapshot uses generated Tech I freighters with regional hull and shipment variety. Saved imported pilots keep their local identity, ship, equipment and losses even when the snapshot changes or disappears.

In server administration, open **Optional data** and choose **Import zKillboard traffic**. The page shows the
installed UTC range, counts, and import status. Use **Re-import zKillboard traffic** to download a new weekly snapshot,
then wait for **Import complete** before restarting Eden to adopt it. The import keeps running if you close the page.
If Eden stops during an import, it resumes on startup and reuses compatible cache entries for the latest published week.

Create or refresh the snapshot from the repository root:

```powershell
dotnet run --project src/Eden.Server --configuration Release -- --import-traffic data/traffic.sqlite
```

The default window is the latest **seven published complete UTC days** in zKill's archive totals. Publication can lag the UTC day boundary. `--from yyyy-MM-dd` and `--through yyyy-MM-dd` select an explicit range; both dates are inclusive. `--catalog <path>` selects the pinned catalog, defaulting to `catalog.sqlite` beside the output. Restart the server separately to adopt the new snapshot. Importing does not open or alter a saved world and may run while gameplay continues using the previous snapshot.

Completed archives, resolved names and fitting-validation decisions are cached in `<output>.cache`. Downloaded archives retain their SHA-256 checksums in the snapshot manifest. Fit decisions are keyed by catalog fingerprint, validator assembly and equipment configuration; every ammunition quantity still receives an individual capacity check. Failed downloads, cancellation, unsupported-only samples and failed validation preserve the installed snapshot. The command refuses to replace a world or catalog database.

Selection prefers the route's region and security band, then the same security band elsewhere, then compatible global observations. Each pool samples unique characters using the saved world seed. The importer retains the newest supported observation for each character, hull, region and security band; older observations of that same combination cannot improve the available selection and are counted as superseded. Unsupported newer fits do not hide older supported observations. Each imported character is reserved once per world, including after loss or deletion. Conflicting local names are skipped without modifying either name.

Every selected hull must be published and admitted by build 3662168's existing support policy. A complete fit must reproduce every fitted module, rig, subsystem and loaded charge at its recorded slot. Unsupported subsystems and other equipment reject their entire record. Normal fitting rules check skills, slots, hardpoints, CPU, power, calibration, module limits and ammunition compatibility. Required skills and supported fitting/navigation skills are granted at level V. Every module must remain legally online; rigs apply their normal fitted effects. No equipment is substituted or omitted.

Imported travelers receive no recorded cargo, drones, implants, corporations or alliances. Supported fitted equipment retains its normal statistics. Travelers now defend themselves with that equipment and receive the finite starter supplies described below. True capitals cannot use routes entering high security, and supercapitals are excluded. Existing build support restrictions can narrow this pool further.

Schema 121 saves each imported pilot's source character, kill and snapshot identity. Untouched generated Badger traffic can convert once while docked and undamaged, preserving the pilot and ship IDs, wallet, owned cargo, route and saved timing. Customized names, altered equipment and lost ships are retained. A smaller hull is deferred when existing cargo cannot fit. Grants, conversion and source reservation share the owning transaction. Miners and traffic density remain unchanged.

See the [implementation and automated evidence](protocol/capsuleers.md#zkill-backed-traffic--november-8-2026).

## Galaxy-wide station and gate traffic

### Deadline-driven background work

Maintenance sleeps until its next due job or a relevant input change. Quiet background retry waits retain their
saved deadline; observed and defending pilots keep timely checks. Player arrival and committed aggression can wake
an already-running traveler early without replaying paid work. Some local encounters still require an observer.
See the
[scheduling replay and validation](protocol/capsuleers.md#deadline-driven-maintenance-november-9-2026).

### Belt ratting, ship variety and paid resupply

Under **Player bots → PvE combat & salvage**, **Rat damage reduction (%)** defaults to 25%. It reduces the turret and
missile damage pirate NPCs deal to bot ships. The ratting encounter assessment uses the same reduction. Set it to
0 for full damage or 100 to prevent pirate NPC weapon damage to bot ships.

Existing combat-fit travelers can choose a local belt-ratting sortie on one third of eligible dock departures while
any human pilot is selected, including when the traveler's system has no human observer.
The saved pilot/sequence draw survives restarts. Rookie ships, shuttles, mining fits and transports do not initiate ratting.
A sortie visits at most three distinct real belts or lasts ten human-active minutes, then returns to its departure station.
Ordinary destination journeys finish at a dock before adopting an activity.

Pilots discover pirates on their current grid. Only ordinary belt pirates are candidates; mission/anomaly NPCs, civilians,
empire forces and capsuleers are excluded. An assessment checks the entire visible belt-pirate group against the actual
usable fitted weapons, available ammunition, legal combat drones, tracking/range or missile application, enemy resistances,
maximum repairs and shield recharge. It requires a clear within two minutes and twice that time in conservative tank margin.
It reserves capacitor for offensive safety and fitted support, gives no credit for future player repairs or capacitor
recharge, and rejects unsupported estimates, including NPC electronic warfare. A combat hull alone is insufficient.
Changes to enemies, health, fitting, drones or supplies trigger reassessment; ordinary locks, payment, retreat and losses apply.

After a clear, pilots approach owned NPC wrecks, take only cargo that fits using normal loot rights and transfer rules,
and unload the collected items into their own hangar when docking. They leave other pilots' wrecks alone. Loot sales,
salvage modules, missions and anomaly running are not autonomous activities in this milestone.

Belt ratting pauses when the last human logs out or deselects their pilot. Remaining activity, lock and controller-cycle
timing survives empty-world pauses and checkpoints. Already committed effects retain their normal settlement rules.
Offscreen launches use the belt policy. Anomaly scouting, roaming patrols and gate camps keep their existing launch rules.

At a dock, travelers use owned station stock before buying fitted consumables toward five reserve magazines and supported
missing drones toward one legal flight. Empty magazines reload through the normal ammunition owner, respecting paid cooldowns.
A visit's budget is frozen at 25% of its arrival wallet; purchases and retries share it. Ammunition precedes drones, partial
fills are allowed, and each unit's ceiling is twice the bundled sell-price reference. Missing references are skipped.
There are no recurring supply or wallet grants. Insufficient supplies suppress ratting while ordinary travel remains possible.

If local stock is insufficient, a pilot may choose actual affordable offers in its current region, at most three real jumps
away, respecting hull restrictions and remembered threats. Selection orders by distance, supply coverage, price and station ID.
Purchases occur only after docking; normal seller payment, stock depletion and market notifications apply.

New imported traffic chooses compatible hull groups before individual characters rather than weighting classes by killmail
volume. Rookie ships and shuttles together may occupy at most 10% of a community roster after a new selection, including its
visitors. Tiny rosters and unsupported-only pools retain compatible generated traffic instead of filling with rookies.
Existing customized ships and losses remain untouched.

An untouched imported rookie can receive one docked starter correction using a complete validated non-rookie combat-fit template.
Its pilot/ship IDs, names, wallet, cargo, drones and original identity provenance remain. The template and original hull are
recorded separately. Customized, damaged or lost ships are excluded; insufficient cargo/drone capacity defers correction.
The original snapshot observation must still be available to verify the starter fit. A correction never repeats starter supplies.

See [the implementation and automated record](protocol/capsuleers.md#belt-ratting-resupply-and-ship-variety--november-9-2026).

### Self-defense and finite supplies

Simulated pilots respond to committed attacks, including misses, offensive launches, tackle and electronic warfare.
Targeting alone does not provoke them. Combat ships engage on their current grid. Miners and transports escape first
and use offensive defenses while warp disrupted. An active tackler has priority, followed by the most recent attacker
and stable ship identity. They stop when the attacking ship leaves or is lost; they do not follow gates or attack its capsule.

Defense uses actual usable fitted turrets, launchers, mobile combat drones, tackle, electronic and capacitor warfare,
propulsion, local repairs, hardeners, boosters, emergency defenses and local targeting/tracking support. Ordinary locks,
range, jamming, legality, timers, capacitor, cooldowns, ammunition, damage and loss settlement apply. Shared target locks
and native module contacts keep observers coherent. Unsupported or unpaid actions are rejected by their existing owners.

Local repairs begin below 80% of their layer; boosters below 30% capacitor; emergency defenses below 40% of the selected
tank layer. Defense and escape precede optional offensive support. Combat ships retreat below 35% effective health,
below 75% structure, or after exhausting usable damage sources. Offensive repeats stop on retreat. Drones return as
individual owned items, with at most ten seconds of waiting before an available escape takes priority.

At creation, or an existing original ship's next dock, one durable grant provides up to five magazines of loaded consumable
combat charges and one legal homogeneous flight of supported T1 mobile combat drones. Available cargo, bay, bandwidth
and control limits bound grants. Existing cargo and drones remain owned and are preserved. Further supplies require the
paid resupply above. Eligible ship losses can use [paid replacement](#paid-ship-replacement). Losses, abandoned
drones and charge consumption remain real. Ordinary restart behavior
clears sustained bonuses; saved paid deadlines prevent another charge before a new cycle is due.

Peaceful reads, ordinary navigation, turret/drone combat, standard local repair cycles and sustained local-module renewal
use resident state. Initial activations, ammunition loading, missile operations and remote module operations reuse their
established transaction owners. Fitting profiles are cached per pilot and invalidated by the actual fitting dependencies.
The [defense validation record](protocol/capsuleers.md#simulated-pilot-retaliation--november-9-2026) records complete-frame
database counts, timings and checkpoint costs. Automated evidence does not establish native rendering or gameplay feel.

On the first human visit, Eden looks for real stations and usable reciprocal gates in the build-3662168 catalog. Routes connect real stations in one system or across reciprocal gates. Stationless transit systems can carry through-travelers. Stationless dead ends stay quiet. All security bands use the same traffic policy. Isolated systems need at least two usable stations for local traffic. Gate-free systems with no station pair stay quiet.

The following table gives the number of **home haulers** a system can acquire when a route exists. The first matching row applies. The saved seed chooses within each range. Miners and visiting haulers can increase the number of pilots seen in Local.

| System geography | Home haulers |
| --- | ---: |
| At least 6 gate connections or 8 stations | 5–6 |
| At least 4 gate connections or 4 stations | 3–4 |
| At least 3 gate connections or 3 stations | 2–3 |
| Two gate connections, or a gate-free system with a station pair | 1–2 |
| Other supported branches | 0–1 |

The first station approach in Jita, Amarr, Rens, Dodixie and Hek favors the established trade-hub undock when the catalog offers that route. [EVE University trade hubs](https://wiki.eveuniversity.org/Trade_Hubs)

Busy routes can first appear with a traveler inbound at a gate, another closing on a station, and others docked. Two observers share the same ships and Local membership.

### Persistent traveler routines

Travelers acquire a saved pace and station affinities at their next dock. Trip selection uses an independent deterministic draw,
reduces the weight of recently visited systems and stations, and retains the local, regional, long-distance and home roster
policies. Brisk, regular and leisurely pilots use half, normal and double layovers with 20% per-visit variation. Hull-restricted
searches retain compatible detours. Security status adds no travel preference.

An attacked traveler remembers up to four systems for thirty human-active minutes. After retreat, its next dock shelters it
for five to fifteen human-active minutes. Compatible alternatives avoid remembered systems; topology without an alternative
retains ordinary travel. Shelter, affinities and threats survive checkpoints without changing existing in-flight deadlines.
See [the validation record](protocol/capsuleers.md#persistent-traveler-routines--november-9-2026).

### Destination journeys

Locals travel zero to two jumps from their saved home station and can return after docking. Regional visitors favor three to seven jumps. Long-distance visitors favor eight to twenty. A topology that cannot support the preferred distance uses a shorter compatible station route. Each new route has distinct station endpoints and visits each system once.

Home roster slots reserve recurring locals alongside regional and long-distance travelers. Busy station systems use a local/regional/long-distance cycle across their slots. Ordinary station systems reserve two local slots per three. Locals prefer trips between stations in their home system when available. Each reachable system in the preferred distance band gets one weighted entry in the trip draw. The pilot then chooses a station in the selected system using station affinities and trade-hub preference. Trips vary their gates where several shortest paths exist. The entire path must admit the selected hull, including restrictions on capitals entering high security.
[Traffic distribution validation](protocol/capsuleers.md#bot-traffic-distribution).

A watched reciprocal gate pair introduces at most four durable visitors with staggered departures and distinct owned ships. The first visitor can already be finishing a moving approach on the unobserved source side. Remaining visitors wait docked at their real source stations and fly the full departure route. New visitors spread their first stops across eligible station systems in each distance band. Gate arrivals use a stable spread around the arrival shell. Both ends share those identities. Watching the opposite side preserves each traveler's direction and deadline. Subsequent trips begin at the pilot's actual docked station and favor a destination other than the previous origin when alternatives exist. Visitors make an onward stop before routing home, keeping a continuing circuit. Homeward legs follow real compatible paths.

Established travelers continue on the shared simulation clock through unobserved systems. Background alignment, analytic warp, approach, docking and gate-transfer deadlines retain the same navigation and ownership checks. Observed systems use ordinary flight samples. A witnessed departure completes once. Tackle, retreat, loss, cargo and equipment retain their normal effects.

Locals wait 135–165 seconds at stations. Visitors wait 615–645 seconds. First departures use the busy/quiet gate cadence to stagger the four visitors across successive intervals. The first arrival includes the actual station-to-gate flight. Waiting and navigation progress survive restarts.

Journey metadata lives in the existing version-125 hauler checkpoint payload. Existing pilots finish their current route to a safe dock before selecting a new destination. A roster's paused legacy travelers resume on system activation. Previously misassigned locals return to their community before beginning local trips. Legacy paused arrivals preserve their remaining delay when enrolled into continuous travel. Provisioning policy version 4 refreshes visited-system eligibility while retaining roster slots and assets.

The administration performance page reports the last complete traffic update, simulation/preparation and scene/Local publication separately. The complete update includes gate watching and presentation capture. Checkpoint capture, projection and writing remain separate measurements.

World schema 120 retains prior pilots in their original roster slots. Generated names get natural replacements and custom pilot or ship names are preserved. Missing roster members are granted on visits. A gate or station count determines traffic independently of mining eligibility, local ore availability and regional market activity.

See [destination-journey validation](protocol/capsuleers.md#destination-journeys--november-9-2026) and [historical traffic evidence](protocol/capsuleers.md#galaxy-wide-station-and-gate-traffic).

## Observed encounters — November 8, 2026

The encounter lifecycle supersedes the global autonomous economy below. First human entry prepares local supported mining and hauling encounters. New miners can start docked, returning from a deposit, or in a paid cycle at an actual deposit. New haulers receive a finite owned cargo once. Ordinary navigation, gate travel, damage, losses and immutable checkpoints remain authoritative while observed. Multiple observers share one scene and identity.

Unobserved pilots retain compact progress and owned assets. Their jobs remain dormant. Re-entry rebases remaining activity time without replaying the absence. A witnessed gate transfer can finish once after its source loses its observers. After fifteen human-active minutes, a familiar hauler can reappear at its other connected endpoint, selected deterministically by identity and active hour. Cargo and losses remain saved. Lost ships are never granted again. Entry dispatch has no job-draining barrier.

Startup no longer provisions every eligible catalog system or a first-human founder. Eligibility and new actors are prepared on visits. Existing founder identities, personal orders, assets and paid progress become remembered encounters. Native scenes and loaded role navigation are released when their system becomes unobserved. All saves adopt this lifecycle. The old global-provisioning switch no longer grants a global population.

The initial November 8 profile, superseded by the galaxy-wide traffic rules above, used the supported high-security Venture/Badger cohort and reciprocal station routes. Systems with three or more gate connections receive a hauler. Half of quieter systems receive a hauler, determined by the saved seed. A connected market system without belts can receive hauling independently of mining. Other systems can remain empty. Regional progressive markets now develop independently. Encounter mining and ordinary freight travel do not place market orders; paid resupply above purchases existing offers.

See the [implementation and validation record](protocol/capsuleers.md#observed-capsuleer-encounters--november-8-2026).

## Previous global simulation

The following sections record the schema 116–118 rollout and its historical measurements. Use
[population controls](#population-controls) for current admission and [bot development milestones](bot-development-plan.md)
for the current established-world direction.

## Agreed outcome

Build a persistent population of autonomous economic pilots across New Eden. Start with one Venture miner and one Badger hauler per eligible system. Schema 118 provisions one pair per eligible system by default. The installed catalog measurement registered 8,490 systems, validated 902 eligible communities and created 1,804 pilots in an isolated world.

Eligibility requires supported high-security mining, a market station and a reciprocal route to another supported market. Unsupported systems receive explicit deferral reasons rather than fabricated jobs. The eventual system registry covers every catalog system.

Any selected human pilot activates their system, including while docked. Multiple human pilots keep a system active until the last one leaves.
Established miners and haulers can work in unobserved systems. Existing bounded batches admit background roles.
Mining and belt sorties use their normal resource, navigation and combat rules. Factories run at eligible NPC stations and fitted player
structures the operator can access. An industrial pilot can carry owned supplies to a local structure, mine from it between jobs, and
deliver completed production to the structure's Item Hangar. Scheduled bot factory jobs count time on the shared simulation clock.
[Offscreen operations](protocol/capsuleers.md#offscreen-mining-belt-ratting-and-industry) ·
[Player-structure bot factories](protocol/capsuleers.md#player-structure-bot-factories)

## Implementation increments

| Increment | Scope | State |
| --- | --- | --- |
| 1. Durable foundation | Register existing founders by source system, add saved jobs and bounded scheduling rules, track selected humans independently of chat, checkpoint a monotonic human-active clock. | Implemented in schema 116; validation is recorded in the protocol notes. |
| 2. Role execution | Generalize the miner and hauler into per-agent action handlers; migrate remaining paid/travel durations onto clock deadlines; commit feature mutations and job advancement together. | Implemented in schema 117; both founders now run through the shared job scheduler. |
| 3. Simulation handoff | Settle due work before commands and system entry, preserve encounter/projectile/effect state, materialize active systems and release inactive scenes. | Implemented: world-owned modes, command/entry barriers, background warp/gate events and native scene release. |
| 4. Global rollout | Register all catalog systems and reasons, resumably seed eligible communities, expose diagnostics, and measure the actual population and larger workloads. | Implemented in schema 118; eligibility, atomic grants, saved seeds and diagnostics. Actual-catalog measurement passed; final sustained/larger-load checks remain pending. |

This sequence keeps the existing miner and hauler available while the common runtime is introduced. Completing the foundation does not establish completion of the global-population milestone.

## Foundation contracts

`ICapsuleerPopulation` returns community and founder metadata without loading fits, navigation, NPC encounters or native scenes. Communities use their source system as the stable key. Founders reference ordinary saved pilot identities and record their original ship, module and wallet grant. The unique community/career key prevents duplicate founders. Migration records existing grants without issuing goods or funds, and leaves the authoritative miner/hauler progress in its existing saved record.

`IHumanPresence` holds a lease for each selected flight session. Selection registers docked and undocked pilots; system changes transfer the lease; logoff, disposal and disconnect remove it. Chat authentication, channel membership and chat transport disconnections do not control the activity clock. An explicit session update entry point supports simulated sessions and future coordination. Presence is an internal trusted host contract, not a client request.

The simulation clock accumulates monotonic elapsed time once, regardless of player count. It retains fractions between timestamp
samples and stores whole .NET ticks. Startup resumes the saved elapsed value without offline catch-up. The resident owner captures
the clock and related world state together, then projects and writes the checkpoint outside the owner. Failed saves retain the
current state for retry. The maintenance loop admits due jobs against this clock and drains delayed work in bounded turns.
When **Run bots without players** is off, the clock accrues time only while at least one human has selected a pilot.

`CapsuleerJobQueue` orders current jobs by due time, pilot ID and action sequence. It keeps one ordered entry per agent, replaces externally revised jobs in logarithmic time, and rejects stale revisions. A turn admits at most 64 actions with a 10 ms soft budget; an atomic action finishes before yielding. The host runner uses the defined 50 ms wake interval. Exceptions leave the failed action due. The turn result reports completed work, registered jobs, oldest due time and an overrun flag.

The job table stores the current action, due clock ticks, revision and action sequence. `CapsuleerPopulationStore.Settle` compares the expected identity and complete job version before invoking a feature mutation. The mutation and next job share one transaction. Duplicate callbacks do no work; rollback preserves both the old job and feature data. Callers use a fresh operation context after failure and update the resident queue only after commit. Mining and hauling now each have a saved job. Their role operations synchronize the resident expected revision and commit the next job with feature mutations in one explicit transaction. Ordinary navigation and nonfatal combat retain resident execution; their job/progress records project at checkpoints and mutation boundaries.

## Shared role execution

`ICapsuleerScheduler` owns the due queue under the resident owner and dispatches to workers keyed by pilot ID. Factories provide the existing mining and hauling rules to each worker; aggression uses a ship-to-pilot index. There is no separate role advancement API. Maintenance publishes committed miner/hauler batches through the existing native scene and chat adapters.

Schema 117 seeds missing jobs once and maps saved local phase deadlines onto the saved human-active clock. Local navigation stamps are derived from a saved clock offset. Paid laser cycles retain their funded work, and their native cooldown is rebased on resume without another capacitor payment. Warp navigation, jump progress, current ships, cargo, wallets and founder identities survive restart. Docked retries sleep until due. Subwarp navigation and danger retain one-second samples, with shorter locking/mining deadlines preserved. Background warp and gate handling and native scene lifetime are described below.

Each economic or travel action opens its world transaction lazily. The same inventory, fitting, market, docking, gate, mining and NPC-disengagement operations serve humans and jobs. Goods, payments, progress and next-job version commit together. Failed loading now rolls back its purchase too. Rejected gameplay actions persist a waiting state after rollback; unexpected failures leave the old action due for retry. Resident navigation, targets and positions restore after failed settlement. Checkpoints capture every worker's immutable progress and current job with the same world generation.

World access precedes `WorldDatabase.MotionLock` in NPC contacts, anomalies, electronic warfare, movement and translocation. The scheduler already owns the world before requesting these views. Reversing that order lets a human login/update and a bot hold one lock each and wait indefinitely. A live server stack captured during the reported login freeze established this inversion; automated contention regressions cover the competing read paths. An already-deadlocked server requires a restart after rebuilding.

## Active and background handoff

The world-owned `SystemSimulationRegistry` moves observed systems through Background, Activating, Active, Deactivating and back to Background. Any selected human, including a docked pilot, keeps their system active. Multiple leases share one activation generation; only the first arrival or last departure changes it. All systems begin unobserved after restart. Connection modes and presentation generations are transient; saved job revisions, deadlines and the existing checkpoint generation remain the durable replay guards. Startup now registers every catalog system, including explicit reasons for unsupported locations.

`ICapsuleerHandoff` settles relevant system work before selected-human service dispatch, initial snapshots, selections and system transfers. Account and roster dispatch do not advance autonomous jobs. System barriers include the community haulers whose saved source or destination is that system, including inbound gate transfers. Other systems retain their own overdue work for maintenance. Its asynchronous barrier captures one simulation deadline at entry, releases the owner and yields between bounded queue turns, then performs the synchronous command under the same owner as the final due check. Each system retains a monotonic settled boundary while the global maintenance watermark catches up. Later wall-clock advancement cannot extend that request indefinitely. Maintenance immediately yields into another bounded turn while overdue, returning to the normal wake interval once current. It never holds a monitor across a network write or an asynchronous yield. A failed entry retains the previous membership. A disconnect removes its lease even if a due action fails and keeps the failed action retryable.

Native flight motion and autonomous mutations enter the same `IWorldSynchronization` owner. The separate database motion gate retains owner-first ordering. This avoids a new scene/world inversion around login or snapshots. The factory acquires selection before loading its initial objects and releases the lease if construction fails. Transfers publish the settled destination before its native snapshot.

One set of canonical jobs, ships, inventory, funded cycles and combat records serves both modes. Background navigation reads immutable collision/route geometry and resource rows without calling the native system-scene loader. Background NPC checks use compact identity/position/warp records; native `NpcContact` construction remains an observer operation. Existing shared acquisition, weapon, missile, repair and electronic-warfare operations retain their authoritative state. Webs and warp disruption affect both autonomous careers through the shared tackle attributes.

Background warps schedule the first strict exit sample of the existing analytic `WarpCourse`, and gate delays schedule the saved transfer deadline. Entry during warp samples that original course into resident position/navigation and the ordinary checkpoint without advancing the arrival job. Alignment, subwarp collisions, locking, mining danger and threatened work conservatively retain one-second samples. This increment establishes the handoff; it does not claim a fully sparse combat scheduler or global-population capacity.

Presentation batches carry increasing revisions and system generations. Applying a newer batch prevents an older captured batch from rematerializing a departed system. Deactivation removes autonomous native contacts, movement orders and NPC observer caches, while retaining canonical encounter membership, targets, health, missiles and effect deadlines. Local chat and station guests continue to follow canonical membership in background systems. Activation reconstructs native warp/beam/health presentation from current authoritative progress. Checkpoints continue capturing canonical jobs, role progress, clock and combat state together; no second active/background state is merged or substituted.

## Global provisioning and diagnostics

The following records the earlier global-provisioning design. Current encounter creation and suspension use the
[population controls](#population-controls) above; the old global-provisioning preference is retained only for compatibility.

Startup reconciles catalog eligibility before the host listens. The saved world seed and versioned policy determine stable unique names, valid school/bloodline/race origins and initial job deadlines spread over 30 active seconds. Each community has its own transaction: actual generated deposits, both pilots, starting skills, ordinary owned ships/equipment/wallets, fitted miner laser, founder records and jobs commit together. A failed second founder rolls the pair back; restart resumes missing pairs. Existing founders, ownership, cargo, routes, funded work and job deadlines are preserved. A depleted saved field does not receive new ore through provisioning.

The restart-only global-provisioning setting controls additional grants. Disabling it retains established pilots and jobs. Eligibility records cover disabled systems, unsupported security, missing markets/belts/usable ore, reciprocal routes, origins and equipment, with the catalog fingerprint and policy version saved for reconciliation. Runtime reconciliation is rejected while the resident world owns the save.

The local administration population page (`/population`) and authenticated `/api/admin/population` endpoint expose coverage and per-system reasons. Performance diagnostics report observed systems, jobs, backlog age, completed actions, waiting reasons, failures, turn duration and native pilot scenes. Routine performance reads use an immutable published snapshot. Static population summaries are warmed once and reused without SQL or fitting work. System-mode updates visit observed systems rather than rebuilding all 8,490 entries each wake. Resident cache allowances include the registered population, so ordinary visitor limits do not evict every autonomous pilot in turn.

NPC population invalidation is scoped to the affected system. Calm, stationary NPC mining fleets with funded beams sleep until their next collection or pickup boundary. Ore and standings changes invalidate that deadline; movement, alarms, hostile standings, hauling and incomplete mining work retain conservative polling. This preserves the existing shared mining and combat operations while avoiding a database poll for every calm fleet every second.

## Measurement limits and future work

The protocol record reports an actual-catalog diagnostic and the default synthetic regression, including initial preparation, warm observer SQL/connection/fitting counts, due-action work, memory, background scene count and separate checkpoint phases. The final sustained rerun and larger synthetic workload remain pending after the user requested an immediate push. These are automated isolated-world measurements, not native-client acceptance or a general combat capacity guarantee. Detailed subwarp and danger sampling remains; broader combat-heavy equivalence and fully sparse combat scheduling remain future work.

Gameplay references are [EVE University NPC mining operations](https://wiki.eveuniversity.org/NPC_Mining_Operations), [mining](https://wiki.eveuniversity.org/Mining) and [hauling](https://wiki.eveuniversity.org/Hauling). Build-specific mechanics and historical Carbon/native observations remain in the [capsuleer protocol records](protocol/capsuleers.md).

## Startup and database cost

Provisioning reuses complete eligibility records when the catalog source fingerprint, file revision, policy version and provisioning setting match. Missing founders are checked in bulk, and deferred depleted fields are reconsidered when saved ore becomes available. A catalog edit invalidates the eligibility cache even when it retains the original import fingerprint. Full eligibility scans batch system metadata and share the belt-count dataset. Saved-world station and hull checks use the catalog indexes.

NPC hydration batches rows, mining membership, incoming electronic warfare and damage contributions for missing or changed members of a system. Position-only changes invalidate position and acquisition reads without reloading ship health, energy, ammunition and contributions. Background miner presentation omits observer health loading. Mining computes cargo volume once within each operation and updates it after extraction.

Checkpoint capture compares resident capsuleer jobs and progress with versions already committed to the resident SQL image. Detached projection batches role updates and job upserts. A successful file save does not clear a difference from the resident SQL image, because subsequent checkpoints copy that same image. Failed transactions do not advance the projected versions.
