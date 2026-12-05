# Bot development milestones

Eden's world setup starts with an established economy seeded from Standard market orders. Bots use the same wallets, orders,
ships and inventories as other capsuleers. Ordinary work earns the ISK they need for a fitted PvP ship. Existing firms
can still earn income through production, trade and deliveries, and alliances can fund claims and defense.
[Population guide](capsuleer-population.md) · [World settings](world-configuration.md)

## Server web tuning

Extend **Settings → Player bots** so administrators can choose which simulated capsuleer routines run and set their
frequency, operating ranges, budgets and limits. Use the existing **Save for restart** workflow, revision comparison
and JSON import/export. Keep the current defaults for older saves and retain the established-world setup defaults.
[Current web settings](world-configuration.md#autonomous-population)

### Routine inventory

The values below record the baseline used when each routine gains an editor. See the administrator guide for
the controls available in the current server. [Player bot settings](world-configuration.md#autonomous-population)

- **Population and access.** The existing settings cover the master switch, active cap (0 means unlimited),
  unattended work and preparation in unvisited systems (both on), and work access. System overrides take
  precedence over region overrides and the default. Station density defaults to 1× and gate visitors to four
  per watched gate. Plan to expose the preparation order and the bot mix used within eligible communities.
  At restart, preserve saved identities and remaining work when cap, access or enablement pauses pilots. Turning
  off unvisited preparation limits new preparation to occupied systems.
- **Civilian travel and awareness.** Plan controls for local, regional and long-distance trip mix and range,
  station layovers, danger memory and shelter time. Current routes span 0–2, 3–7 and 8–20 jumps respectively.
  Local and visitor layovers use base times of two and ten minutes before the dwell and individual pace adjustments.
  Threats are remembered for 30 minutes, and shelter lasts 5–15 minutes. Keep committed routes and waits when
  changing numeric values. Use the existing work-access rules when a route needs a permitted destination.
- **Mining.** Mining and threat awareness already have switches. Plan controls for crew size and hull progression,
  belt choice and cooldown, ore, ice, moon and Mercoxit trips, and the retry when work is unavailable. The standard
  roster supports up to three miners and requires three belts for the larger crew. Danger memory for belts is
  12 minutes. Disabling miners pauses dedicated miners and prevents new mining handoffs. For each optional mining
  routine, define how ships already flying return and how a paid collection or cargo delivery settles.
- **Hauling and civilian trade.** Existing options cover trade-good freight, regional hull variety, cargo types,
  budget ranges, courier chance (8%), empty later trips (14%) and wreck survival (50% per stack). Ordinary budgets
  default to 150,000–750,000 ISK and courier budgets to 800,000–4,000,000 ISK. Plan separate controls for market
  hauling and corporate delivery frequency, range, shipment size and budget. Turning off civilian trade goods
  limits new shipments. Preserve freight already aboard, supply commitments and their saved terms.
- **Ratting and salvage.** Belt ratting, anomaly ratting and NPC wreck salvage already have switches, and pirate
  damage reduction defaults to 25%. Plan controls for departure cadence, targets, sortie and clear windows,
  resupply and salvage cadence. Ordinary ratting uses a deterministic one-in-three departure draw, up to three
  belts, a ten-minute sortie and a two-minute clear assessment. When belt ratting is also enabled, ordinary anomaly
  scouting considers every third activity sequence and still requires the departure draw to pass. Disabling ratting
  ends the affected sortie when the pilot next runs. Disabling salvage stops pending cycles and allows ordinary looting.
- **Exploration.** Data and relic exploration requires both the bot switch and NPC pirate population. Plan controls
  for eligible explorers, site choice, sortie duration and retry cadence. The current sortie is ten minutes, with
  a five-minute retry. Turning the routine off returns underway explorers to their departure stations.
- **Solo PvP, expeditions and camps.** Roams, independent expeditions and temporary gate camps already have
  switches. The 75% roam chance also affects independent roaming and gang formation. Camps default to a 20%
  departure chance and four-minute shifts, with a 12% interdictor share for generated nullsec combat fits, a
  separate lowsec toggle and a separate fitted-probe toggle. The generated lowsec and nullsec combat fit share
  defaults to 80%. Plan controls for solo patrol cadence, route and grid range, hunt time and independent
  expedition choices. The current independent route range is 1–8 jumps, with a
  10% deterministic draw for eligible ratting expeditions. Disabling a routine stops new departures and uses the
  existing return path for committed trips or sorties. Lowsec targets remain subject to legal engagement rules.
- **Faction warfare and roaming gangs.** Faction warfare patrols and gangs already have switches. Militia patrols
  are enabled by established-world setup and allow two pilots per faction per Frontline. Gangs require **Roaming
  PvP** and the current formation chance uses the roam setting. Gang size defaults to four, within 3–6. Plan
  controls for Frontline caps and sorties, gang rally distance and time, scout lead, sortie duration and recovery.
  Current gang baselines are two rally jumps, three sortie jumps, a four-minute rally and a ten-minute sortie.
  Size and pacing edits affect new formations. Disabling patrols or gangs recalls eligible active pilots.
- **Combat reactions and self-defense.** Plan controls for civilian threat response, engagement and pursuit,
  logistics and electronic warfare priorities, repair, capacitor reserve, retreat and resupply thresholds.
  Combat retreat uses thresholds of 35% remaining effective health or 75% remaining structure. Apply thresholds
  at the next decision and preserve cycles and legal target checks.
- **Regional conflict.** The switch controls raids, interception, escorts and defensive response. The operations
  limit defaults to one per group, within 1–3. Plan controls for response range, pressure and decay, reporting,
  deployment and recovery windows. Current baselines include three jumps for regional operations, two minutes
  between launches and five minutes of loss recovery. Lower limits govern new assignments. Disabling regional
  operations stops new orders and lets already-loaded shipments clear through their delivery or return paths.
- **Industry and supply chains.** Plan controls for assignment priority and for demand-driven production, research
  and invention, reprocessing, planetary production, moon extraction and reactions, and local or regional
  procurement. Cover production runs, depot stock targets, reorder amounts and shipment ranges for ammunition,
  hulls, fittings, materials and structure supplies. Current manufacturing demand batches cap at five runs.
  Factory sourcing searches three jumps, research up to twelve, and planetary and refinery supply up to eight.
  Stop new commitments when disabled and let installed jobs, funded orders and loaded cargo settle.
- **Career training, refit and replacement.** The earned-PvP switch buys a dedicated ship from actual market offers
  and established-world setup enables it. Refit funding defaults on. Plan controls for career training, fitting
  selection, wallet reserves, resupply, loss recovery, supplier searches and paid replacement cadence. Existing
  baselines include two complete replacement kits for hunt readiness outside the dedicated PvP ship path, a
  five-minute PvP fit review and a five-minute replacement stock retry. Funding changes affect new purchases and
  preserve existing ships, skills and paid orders.
- **Corporations and alliances.** Recruitment and alliance automation already have switches. Plan controls for
  founding, target membership, recruitment range and scoring, tenure, retention, relocation and alliance growth.
  A corporation currently starts with a six-pilot founding roster and targets twelve, and its default bounty tax
  is 10%. Recruitment searches seven jumps, with eight hours of minimum tenure, 30 minutes of sustained interest
  and a two-hour application lifetime. Alliances start with two corporations and target three. Disabling automation
  stops new initiations and retains the existing handling of applications, relocations, membership and dues.
- **Sovereignty.** The new-claims switch controls first claims and is also required with regional conflicts for
  rival attacks. Plan controls for target range, campaign and defense pacing, upkeep, upgrade supply and
  replacement stock. First claims currently search up to three jumps and hub bids last seven days. Preserve
  active bids, first-claim expeditions and home defense under the existing claims switch. Specify the handling
  of underway attacks separately from the choice to stop new attacks.

### Delivery order

1. Add typed, default-preserving routine policies and grouped web controls. Validate units, bounds, related inputs
   and catalog choices. Check that every setting reaches a runtime decision and appears by name in revision history.
2. Wire population, travel, mining, PvE, exploration and freight. Exercise the same policy in observed and offscreen
   work and save/reopen tests.
3. Wire PvP, faction warfare, gangs, combat reactions and regional operations. Test recall, ship loss and replacement
   eligibility with existing combat and route rules.
4. Wire industry, career progression, replacement, corporations, alliances and sovereignty. Verify ledgers, inventory,
   orders and existing commitments through checkpoint reopen. Compare warmed workloads at equivalent defaults.

Use additive defaults so older revisions resolve to the same behavior. Keep runtime ceilings on scheduler work and
path searches, saved identity and seed schemes, native module timing, catalog mechanics and engagement legality
enforced by the current owners. The separate **NPCs & exploration** controls continue to govern conventional NPC
populations. Per-world bot controls apply after restart with the existing geographic work-access overrides.
Live pause and resume remains a follow-up.

## Activity income and paid PvP

1. **Earn ISK doing ordinary work.** Ratting pays NPC bounties. Miners and producers earn ISK when their goods sell.
   A bot can put spendable earnings toward a separate combat fit while retaining its work ship. Track net wallet gains
   after fees, ammunition and other costs when measuring how long the first fit takes.
2. **Buy, fit and fly a ship.** Choose from affordable zKillboard fits the pilot can fly and bring online. Buy the hull,
   modules, rigs and charges through ordinary market matching. Check that an insufficient balance or missing component
   lets the bot keep working, and that the purchase consumes the actual stock. Use the existing roam, camp and gang
   behavior after the pilot has boarded its paid fit.
3. **Recover after loss.** A pilot can reboard its parked work ship when it returns to the same station. Verify that
   another fit costs ISK, the new purchase uses real stock, and the pilot can return to combat after a checkpoint reopen.
   Measure fleet losses and recovery before increasing fleet size.

[Earned PvP ships](protocol/capsuleers.md#activity-funded-pvp-ships) ·
[Paid replacement and loss settlement](protocol/capsuleers.md#dynamic-paid-ship-replacement)

## Follow-up milestones

| Milestone | Acceptance |
| --- | --- |
| Income and replacement pacing | Observe miners, ratters and producers earning and spending through the normal world. Record time to first PvP purchase, sortie and replacement, the effect of local market prices and stock, and the time a pilot spends working again after a loss. Use those timings to tune the seeded economy. |
| Paid PvP variety | Add further catalog-valid fits only where pilots can train, find stock and save the operating cost. Exercise solo patrols, gangs and camps with actual paid losses and replacements. |
| Regional operations | Use existing ships, orders, freight and corporate funding to support patrols and defense away from headquarters. Base operations on reachable stock, shipping risk and operating reserves. |
| Dedicated-server capacity | Compare sustained, matched workloads with economic activity and combat. Measure complete session frames, backlog age, distant work, memory and checkpoint phases on the existing dedicated server. |

## Existing economic and territorial work

- Bot procurement and production use funded station orders, owned materials and paid industrial jobs. Regional routes
  buy or deliver ammunition, ship parts and production inputs. Current routes include research, planetary production,
  Mercoxit, and Athanor mining and reactions. [Regional procurement](protocol/capsuleers.md#regional-procurement-for-bot-corporations) ·
  [Demand-driven manufacturing](protocol/capsuleers.md#demand-driven-bot-manufacturing) ·
  [Offscreen work](protocol/capsuleers.md#offscreen-mining-belt-ratting-and-industry)
- Bot corporations can recruit, form alliances and finance a first claim. Qualified pilots can deploy a hub, run paid
  Entosis cycles, defend the home system and supply supported upgrades. [First claims](protocol/sovereignty.md#autonomous-first-claims) ·
  [Home defense and upkeep](protocol/sovereignty.md#bot-home-defense-and-upkeep)

## Validation and publishing

Use focused resident replays through the existing gameplay owners. Check inventory, wallet, orders, useful work,
combat and loss across checkpoint reopen. Record the catalog build, exact test filter, elapsed time and limitations.
Verify milestones against the remote branch and report native client acceptance separately. [Contributor guide](../AGENTS.md#testing)
