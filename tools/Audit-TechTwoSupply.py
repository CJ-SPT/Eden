"""Audit how an economy world can obtain the inputs to build-3662168 T2 industry."""

import argparse
from collections import Counter, defaultdict, deque
import json
import re
from pathlib import Path
import sqlite3

BUILD = 3662168
JITA = 30000142
MARKET_SERVICE = 7
# Ordinary ore groups in MiningResourceGroup, excluding moon deposits.
ORE_GROUPS = {
    450, 451, 452, 453, 454, 455, 456, 457, 458, 459, 460, 461, 462, 467, 469,
    1911, 2006, 2024, 4029, 4030, 4031, 4161, 4513, 4514, 4515, 4516, 4568,
    4755, 4756, 4757, 4758, 4759, 4857, 5083, 5084, 5085, 5086,
}
ICE_GROUP = 465
MERCOXIT_GROUP = 468
MOON_ORE_GROUPS = {1884, 1920, 1921, 1922, 1923}
PLANETARY_RESOURCE_CATEGORY = 42
INDUSTRIAL_CATALOG_PRICES = {11395, 12109, 36977, 36978, 37032, 37034, 45540, 45541, 45542}
ENCRYPTION_LOOT_FACTIONS = {21790: (500010,), 21791: (500011,), 23087: (500012, 500019), 23121: (500020,)}
CONDENSER_LOOT_FACTIONS = {
    57445: (500012, 500019), 57446: (500010, 500019),
    57447: (500010, 500011, 500020), 57448: (500011, 500020),
}
RACIAL_MOLECULAR_FORMULAS = set(range(57496, 57500)) | set(range(57503, 57507))
COMPOSITE_FORMULAS = 1888
HYBRID_FORMULAS = 1889
BIOCHEMICAL_FORMULAS = 1890
MOLECULAR_FORGED_FORMULAS = 4097
COMPRESSED_PRISMATICITE = 90307
PRISMATICITE = 90041
PHASED_FIELD = 13447
CURRENT = 6
PLAYER_SUPPLIED_TYPES = {11399, 57443, *range(57445, 57449), 57452}
PLAYER_SUPPLIED_GROUPS = {
    2: {711},
    4: {427, 428, 429, 712, 974, 4096, 4915, 4932},
    17: {334, 913},
    25: MOON_ORE_GROUPS | {MERCOXIT_GROUP},
    2143: {4729},
}
RESEARCH_AGENT = 4
EMPIRE_MILITIAS = {1000179, 1000180, 1000181, 1000182}
DATACORE_GROUP = 333
REQUIRED_SKILL = 182
TECH_LEVEL = 422
BOOTSTRAP_NAMES = (
    "Athanor", "Tatara", "Athanor Upwell Quantum Core", "Tatara Upwell Quantum Core",
    "Standup Reprocessing Facility I", "Standup Moon Drill I", "Standup Composite Reactor I",
    "Standup Hybrid Reactor I", "Standup Biochemical Reactor I",
    "Survey Probe Launcher I", "Discovery Survey Probe I", "Deep Core Mining Laser I",
    "Helium Fuel Block", "Hydrogen Fuel Block", "Oxygen Fuel Block", "Nitrogen Fuel Block",
    "Deep Core Mining", "Reactions", "Mass Reactions", "Advanced Mass Reactions",
)
SAMPLE_NAMES = ("Miner II", "Ishtar", "Acolyte II", "Ark", "Anshar", "Nomad", "Rhea")
REPOSITORY = Path(__file__).resolve().parents[1]


def records(db, dataset):
    return {int(key.strip('"')): json.loads(data) for key, data in db.execute(
        "SELECT Key, Data FROM SourceRecord WHERE Dataset=? ORDER BY CAST(trim(Key, '""') AS INTEGER)", (dataset,)
    )}


def reachable_systems(db):
    gates = defaultdict(list)
    for origin, destination in db.execute(
        "SELECT a.SolarSystemId,b.SolarSystemId FROM Stargate a JOIN Stargate b ON b.Id=a.DestinationId"
    ):
        gates[origin].append(destination)
    reachable = {JITA}
    pending = deque(reachable)
    while pending:
        for destination in gates[pending.popleft()]:
            if destination not in reachable:
                reachable.add(destination)
                pending.append(destination)
    return reachable


def audit(db, production, market, mining):
    types = records(db, "client/types")
    blueprints = records(db, "client/blueprints")
    type_materials = records(db, "client/typematerials")
    names = dict(db.execute("SELECT Id,Name FROM ItemType"))
    ids = {name: type_id for type_id, name in names.items()}
    groups = dict(db.execute("SELECT Id,GroupId FROM ItemType"))
    categories = dict(db.execute("SELECT Id,CategoryId FROM ItemGroup"))
    tech = dict(db.execute("SELECT ItemTypeId,Value FROM TypeAttribute WHERE AttributeId=?", (TECH_LEVEL,)))
    skill_requirements = dict(db.execute(
        "SELECT ItemTypeId,Value FROM TypeAttribute WHERE AttributeId=?", (REQUIRED_SKILL,)
    ))
    reachable = reachable_systems(db)
    if production["build"] != BUILD or mining["build"] != BUILD:
        raise ValueError(f"Expected build {BUILD} production and mining data")
    dataset_names = (
        "client/blueprints", "client/types", "client/typedogma", "client/typematerials", "client/schematics",
        "client/npccorporations", "client/asteroidcountbytypeidbeltid", "sde/mapMoons", "sde/npcCharacters",
        "client/npccharacters", "client/stationoperations", "client/solarsystemcontent", "client/systems",
    )
    fingerprints = dict(db.execute(
        "SELECT Name,Sha256 FROM SourceDataset ORDER BY Name"
    ))
    if any(fingerprints.get(name) != expected for name, expected in production["sourceFingerprints"].items()):
        raise ValueError("The catalog fingerprints differ from the production audit")

    paths = defaultdict(list)

    def add(output, source, reference, inputs=(), milestone=1):
        paths[output].append({
            "source": source, "reference": reference, "inputs": sorted(set(inputs)), "milestone": milestone,
        })

    def inputs(activity):
        return [m["typeID"] for m in activity.get("materials", []) + activity.get("skills", [])]

    def describe(type_id):
        return {"typeId": type_id, "name": names[type_id]}

    def reachable_market_stations():
        operations = records(db, "client/stationoperations")
        stations = {}
        for station, owner, system, operation in db.execute(
            "SELECT Id,OwnerId,SolarSystemId,OperationId FROM Station ORDER BY Id"
        ):
            if system in reachable and MARKET_SERVICE in operations.get(operation, {}).get("services", []):
                stations.setdefault(owner, station)
        return stations

    market_stations = reachable_market_stations()
    data_sites = json.loads(
        (REPOSITORY / "src/Eden.Data/Catalog/Exploration/pirate-exploration-3662168.json").read_text(encoding="utf-8")
    )["sites"]
    if not market_stations:
        raise ValueError("The pinned catalog has no reachable market stations")
    sell_quotes = {q["typeId"] for q in market["quotes"] if q.get("sellCents", 0) and q["sellCents"] > 0}
    npc_offers = {}
    for corporation, data in records(db, "client/npccorporations").items():
        if corporation not in market_stations:
            continue
        for type_key, amount in data.get("corporationTrades", {}).items():
            type_id = int(type_key)
            definition = types.get(type_id, {})
            if amount > 0 and definition.get("published") == 1 and definition.get("marketGroupID"):
                npc_offers.setdefault(type_id, market_stations[corporation])
    for type_id, station in sorted(npc_offers.items()):
        definition = types[type_id]
        manufactured = blueprints.get(type_id, {}).get("activities", {}).get("manufacturing", {})
        product_levels = [tech.get(p["typeID"], 0) for p in manufactured.get("products", [])]
        can_supply = (
            categories[groups[type_id]] != 9 or bool(product_levels) and all(level == 1 for level in product_levels)
            or tech.get(type_id, 0) <= 1 and all(level <= 1 for level in product_levels)
        )
        group = groups[type_id]
        category = categories[group]
        if (can_supply and group not in {30, 659} and category not in {3, 91, 2118}
                and type_id not in PLAYER_SUPPLIED_TYPES and group not in PLAYER_SUPPLIED_GROUPS.get(category, ())):
            if type_id in sell_quotes or definition.get("basePrice", 0) > 0:
                add(type_id, "catalog NPC supplier", station, milestone=CURRENT)
        if (tech.get(type_id, 0) > 1 and type_id in blueprints) or any(
            tech.get(p["typeID"], 0) > 1 for p in manufactured.get("products", [])
        ):
            continue
        if type_id in sell_quotes:
            add(type_id, "institutional sell offer", station)
        elif definition.get("basePrice", 0) > 0 and (
            type_id in INDUSTRIAL_CATALOG_PRICES or (categories[groups[type_id]] == 9 and manufactured.get("products"))
        ):
            add(type_id, "institutional sell offer at catalog price", station)

    data_factions = {site["factionId"] for site in data_sites if site["kind"] == 0}
    if data_factions:
        for type_id, group in groups.items():
            if group == DATACORE_GROUP and types.get(type_id, {}).get("published") == 1:
                add(type_id, "pirate data site datacore pool", None)
    # Derive the salvage pools from the same typed rule the hacking path uses.
    salvage_source = (REPOSITORY / "src/Eden.Gameplay/Information/SalvageLootRules.cs").read_text(encoding="utf-8")
    salvage_ids = {name: int(value) for name, value in re.findall(r"^    (\w+) = (\d+),$", salvage_source, re.MULTILINE)}
    salvage_families = {
        "Caldari": 500010, "Minmatar": 500011, "BloodRaider": 500012, "Sansha": 500019, "Gallente": 500020,
    }
    relics = {(site["factionId"], site["band"]) for site in data_sites if site["kind"] == 1}
    for family, faction in salvage_families.items():
        pools = re.findall(rf"\bSalvageFamily\.{family}\b[^=]*=>\s*\[([^\]]+)\]", salvage_source)
        if len(pools) != 2:
            raise ValueError(f"Missing salvage pools for {family}")
        for advanced, pool in enumerate(pools[::-1]):
            if not any(f == faction and (not advanced or band == 2) for f, band in relics):
                continue
            for name in re.findall(r"SalvageMaterial\.(\w+)", pool):
                type_id = salvage_ids[name]
                if types.get(type_id, {}).get("published") == 1:
                    add(type_id, "pirate relic site salvage pool", faction)

    for skillbook, factions in ENCRYPTION_LOOT_FACTIONS.items():
        if types[skillbook].get("published") == 1:
            for faction in factions:
                add(skillbook, "pirate data site", faction)

    for condenser, factions in CONDENSER_LOOT_FACTIONS.items():
        if types[condenser].get("published") == 1:
            for faction in factions:
                add(condenser, "pirate data Info Shard", faction, milestone=5)

    loot_directory = REPOSITORY / "src/Eden.Gameplay/Exploration"
    ghost = (loot_directory / "GhostSiteRules.cs").read_text(encoding="utf-8")
    ghost_pools = ghost.split("s_blueprintPools =", 1)[1].split(";", 1)[0]
    for type_id in set(map(int, re.findall(r"\d{5}", ghost_pools))) | {33539, 57443, 57449, 57450}:
        add(type_id, "covert research facility", None, milestone=CURRENT)
    lab = (loot_directory / "ChemicalLabLootRules.cs").read_text(encoding="utf-8")
    for type_id in {int(item) for pair in re.findall(r"new\((\d+), (\d+)\)", lab) for item in pair}:
        add(type_id, "chemical lab", None, milestone=CURRENT)
    for type_id in {21815, *range(28263, 28310, 2)}:
        add(type_id, "rogue drone research site", None, milestone=CURRENT)
    for type_id in (43913, 43914):
        add(type_id, "Gallente rogue drone research site", 2600, milestone=CURRENT)
    for type_id in range(28361, 28367):
        add(type_id, "rogue drone commander loot", None, milestone=CURRENT)
    for type_id in {57452, *range(34273, 34296, 2)}:
        add(type_id, "Sleeper cache", None, milestone=CURRENT)
    sleeper_research = (loot_directory / "SleeperExplorationLoot.cs").read_text(encoding="utf-8")
    for type_id in map(int, re.findall(r"^    \w+ = (\d+),$", sleeper_research, re.MULTILINE)):
        add(type_id, "Sleeper data or relic site", None, milestone=CURRENT)
    add(34575, "Drifter Response Battleship wreck", 37473, milestone=CURRENT)
    for type_id in {17893, 17894, 17895, 41535, 41536}:
        add(type_id, "pirate data analyzer inputs", None, milestone=CURRENT)
    add(33195, "pirate relic site scanning component", None, milestone=CURRENT)
    abyssal_source = (REPOSITORY / "src/Eden.World/Exploration/AbyssalLootCatalog.cs").read_text(encoding="utf-8")
    abyssal_blueprints = set(map(int, re.findall(r"^        new\((\d+), \d+, \d+\),$", abyssal_source, re.MULTILINE)))
    for type_id in abyssal_blueprints | {47975, 48112, 48121}:
        add(type_id, "Abyssal cache", None, milestone=CURRENT)

    ore_systems = dict(db.execute("SELECT Id,SolarSystemId FROM Celestial WHERE GroupId=9"))
    for belt, deposits in records(db, "client/asteroidcountbytypeidbeltid").items():
        if ore_systems.get(belt) not in reachable:
            continue
        for ore_key, count in deposits.items():
            ore = int(ore_key)
            group = groups.get(ore)
            if count > 0 and (group in ORE_GROUPS or group == MERCOXIT_GROUP) and not paths.get(ore):
                add(ore, "asteroid belt", belt, milestone=4 if group == MERCOXIT_GROUP else 1)
    region_systems = defaultdict(list)
    for system_id, region_id in db.execute(
        "SELECT s.Id,c.RegionId FROM SolarSystem s JOIN Constellation c ON c.Id=s.ConstellationId"
    ):
        if system_id in reachable:
            region_systems[region_id].append(system_id)
    system_records = records(db, "client/solarsystemcontent")
    # The three paired connections in WormholeTravelStore give access to C2, C3 and C5.
    wormhole_routes = {30002813: 31000356, 30001398: 31000881, 30005000: 31001880}
    wormhole_systems = records(db, "client/systems")
    wormhole_classes = {
        wormhole_systems.get(target, {}).get("wormholeClassID")
        for source, target in wormhole_routes.items() if source in reachable
    }
    for site in mining["sites"]:
        if site["dungeonId"] == PHASED_FIELD and site["deposits"]:
            add(PRISMATICITE, "low- and null-security Phased Field", PHASED_FIELD, milestone=CURRENT)
            add(COMPRESSED_PRISMATICITE, "fleet ore compression", PRISMATICITE, [PRISMATICITE], CURRENT)
        if site["family"] == 1 and any(system in reachable for system in site["systems"]):
            for deposit in site["deposits"]:
                ore = deposit["typeId"]
                if groups.get(ore) == ICE_GROUP and not paths.get(ore):
                    add(ore, "ice field", site["dungeonId"])
        if site["family"] == 2 and any(
            system_id in system_records and (
                not site.get("lowSecurityOnly") or 0 < system_records[system_id].get("security", 1) < 0.45
            )
            for region in site["regions"] for system_id in region_systems[region]
        ):
            for deposit in site["deposits"]:
                gas = deposit["typeId"]
                if not paths.get(gas):
                    add(gas, "gas signature", site["dungeonId"], milestone=5 if site.get("lowSecurityOnly") else 1)
        if wormhole_classes.intersection(site.get("wormholeClasses", ())):
            for deposit in site["deposits"]:
                add(deposit["typeId"], "wormhole gas site", site["dungeonId"], milestone=5)

    for type_id, data in types.items():
        if data.get("published") != 1:
            continue
        if groups.get(type_id) in MOON_ORE_GROUPS and data.get("variationParentTypeID", type_id) == type_id:
            if not names.get(type_id, "").startswith("Compressed "):
                add(type_id, "moon extraction", groups[type_id], milestone=2)
        if categories.get(groups.get(type_id)) == PLANETARY_RESOURCE_CATEGORY:
            add(type_id, "planetary extraction", None)

    for schematic, data in records(db, "client/schematics").items():
        required = [int(type_id) for type_id, row in data["types"].items() if row["isInput"] == 1]
        for type_id, row in data["types"].items():
            if row["isInput"] == 0:
                add(int(type_id), "planetary schematic", schematic, required)

    character_skills = records(db, "client/npccharacters")
    datacores = {skill_requirements[type_id]: type_id for type_id in sorted(groups, reverse=True)
                 if groups[type_id] == DATACORE_GROUP and type_id in skill_requirements
                 and types[type_id].get("published") == 1}
    station_systems = dict(db.execute("SELECT Id,SolarSystemId FROM Station"))
    for character, data in records(db, "sde/npcCharacters").items():
        agent = data.get("agent") or {}
        if agent.get("agentTypeID") != RESEARCH_AGENT or station_systems.get(data.get("locationID")) not in reachable:
            continue
        for row in character_skills.get(character, {}).get("skills", []):
            skill = row["typeID"]
            if skill in datacores and not any(p["source"] == "R&D agent" for p in paths[datacores[skill]]):
                add(datacores[skill], "R&D agent", character, [skill])

    # LP copy delivery uses admitted manufacturing definitions. Require a reachable
    # station and a basic agent issuing that corporation's loyalty points.
    lp_offers = json.loads(
        (REPOSITORY / "src/Eden.World/Market/loyalty-offers.json").read_text(encoding="utf-8")
    )
    lp_stations = defaultdict(set)
    operations = records(db, "client/stationoperations")
    for station, owner, system, operation in db.execute(
        "SELECT Id,OwnerId,SolarSystemId,OperationId FROM Station ORDER BY Id"
    ):
        if system in reachable and 25 in operations.get(operation, {}).get("services", []):
            lp_stations[owner].add(station)
    issuers = {
        data.get("corporationID")
        for data in records(db, "sde/npcCharacters").values()
        if (data.get("agent") or {}).get("agentTypeID") == 2 and station_systems.get(data.get("locationID")) in reachable
    }
    offers = {offer["id"]: offer for offer in lp_offers["offers"]}
    admitted = {recipe["blueprintId"] for recipe in production["recipes"] if recipe["admitted"]}
    for issuer, offer_ids in lp_offers["stores"].items():
        corporation = int(issuer)
        if corporation not in issuers | EMPIRE_MILITIAS or not lp_stations[corporation]:
            continue
        for offer_id in offer_ids:
            offer = offers[offer_id]
            type_id = offer["typeId"]
            if offer["analysisKredits"] != 0 or offer["quantity"] <= 0:
                continue
            required = [item["typeId"] for item in offer["requiredItems"]]
            if type_id in admitted:
                add(type_id, "earned LP blueprint copy", offer_id, required, 1 if corporation in issuers else CURRENT)
            elif types.get(type_id, {}).get("published") == 1 and categories[groups[type_id]] in {4, 16, 17}:
                add(type_id, "earned LP material or skill", offer_id, required, CURRENT)

    for recipe in production["recipes"]:
        if recipe["admitted"]:
            blueprint = recipe["blueprintId"]
            add(recipe["productId"], "manufacturing", blueprint, [blueprint, *inputs(recipe["activity"])])

    moon_alchemy_outputs = set()
    counts = Counter()
    reaction_inputs = {}
    for blueprint, data in blueprints.items():
        if types.get(blueprint, {}).get("published") != 1:
            continue
        activities = data["activities"]
        if invention := activities.get("invention"):
            for product in invention.get("products", []):
                add(product["typeID"], "invention", blueprint, [blueprint, *inputs(invention)])
        if not (reaction := activities.get("reaction")):
            continue
        required = inputs(reaction)
        group = groups[blueprint]
        if group == COMPOSITE_FORMULAS and COMPRESSED_PRISMATICITE not in required:
            milestone = 3
            label = "moon composite reaction"
        elif group == HYBRID_FORMULAS:
            milestone = 5
            label = "hybrid reaction"
        elif blueprint in RACIAL_MOLECULAR_FORMULAS:
            milestone = 5
            label = "racial molecular-forged reaction"
        elif group == BIOCHEMICAL_FORMULAS:
            milestone = CURRENT
            label = "booster reaction"
        elif group == MOLECULAR_FORGED_FORMULAS:
            milestone = CURRENT
            label = "specialty molecular-forged reaction"
        else:
            milestone = CURRENT
            if group != COMPOSITE_FORMULAS or COMPRESSED_PRISMATICITE not in required:
                raise ValueError(f"Unknown published reaction family for formula {blueprint}")
            label = "Prismaticite reaction"
        counts[label] += 1
        reaction_inputs[blueprint] = (label, {blueprint, *required})
        for product in reaction["products"]:
            output = product["typeID"]
            add(output, label, blueprint, [blueprint, *required], milestone)
            if milestone == 3 and names[output].startswith("Unrefined "):
                moon_alchemy_outputs.add(output)

    for source, data in type_materials.items():
        if data.get("randomizedMaterials") or source not in paths:
            continue
        if not any(p["source"] in {"asteroid belt", "ice field", "moon extraction"} for p in paths[source]):
            if source not in moon_alchemy_outputs:
                continue
        for material in data.get("materials", []):
            if material["quantity"] > 0 and types[source].get("portionSize", 0) > 0:
                add(material["materialTypeID"], "reprocessing", source, [source],
                    milestone=3 if source in moon_alchemy_outputs else 1)

    def acquisition(limit):
        # A route only closes once all its dependencies have independent paths.
        available = set()
        while True:
            added = {item for item, routes in paths.items() if any(
                p["milestone"] <= limit and available.issuperset(p["inputs"]) for p in routes
            )} - available
            if not added:
                return available
            available.update(added)

    def blockers(item, available, seen=frozenset()):
        if item in available:
            return set()
        if item in seen:
            return {item}
        routes = [p for p in paths[item] if p["milestone"] <= CURRENT]
        if not routes:
            return {item}
        alternatives = [set().union(*(blockers(i, available, seen | {item}) for i in p["inputs"])) for p in routes]
        return min(alternatives, key=lambda candidate: (len(candidate), sorted(candidate)))

    milestones = {str(m): acquisition(m) for m in range(1, CURRENT + 1)}
    baseline, current = milestones["1"], milestones[str(CURRENT)]
    t2 = sorted({r["productId"] for r in production["recipes"] if r["admitted"] and tech.get(r["productId"]) == 2})
    incomplete = {product: blockers(product, current) for product in t2 if product not in current}
    blocked_reactions = {formula: blockers(formula, current) | set().union(*(blockers(item, current) for item in required))
                         for formula, (_, required) in reaction_inputs.items() if not required <= current}
    roots = sorted(set(t2) | {ids[name] for name in BOOTSTRAP_NAMES} | {item for _, required in reaction_inputs.values()
                                                                        for item in required})
    relevant = set(roots)
    queue = deque(roots)
    while queue:
        for path in paths[queue.popleft()]:
            for item in path["inputs"]:
                if item not in relevant:
                    relevant.add(item)
                    queue.append(item)
    return {
        "build": BUILD,
        "model": "Recipe reachability at the historical milestones and with the current hosted acquisition paths. "
                 "Invention includes access to a copy source.",
        "scope": "Catalog and modeled acquisition paths. Travel, fitted equipment, standings, prices and throughput "
                 "still require gameplay validation. Unmodeled sources appear as blockers.",
        "sourceFingerprints": {dataset: fingerprints[dataset] for dataset in dataset_names},
        "reactionCounts": dict(sorted(counts.items())),
        "currentReachableReactionFormulas": len(reaction_inputs) - len(blocked_reactions),
        "remainingReactionFormulas": [{**describe(formula), "blockers": sorted(required)}
                                     for formula, required in sorted(blocked_reactions.items())],
        "reachableSystems": len(reachable),
        "techTwoProducts": len(t2),
        "techTwoDirectMorphite": sum(11399 in path["inputs"] for product in t2
                                    for path in paths[product] if path["source"] == "manufacturing"),
        "closedTechTwoPathsByMilestone": {m: len(available.intersection(t2)) for m, available in milestones.items()},
        "bootstrap": [{**describe(ids[name]), "closed": ids[name] in baseline,
                       "blockers": [describe(i) for i in sorted(blockers(ids[name], baseline))]}
                      for name in BOOTSTRAP_NAMES],
        "samples": [{**describe(ids[name]), "closedAfterMilestone": next(
            (int(m) for m, available in milestones.items() if ids[name] in available), None
        ), "blockers": [describe(i) for i in sorted(blockers(ids[name], current))]} for name in SAMPLE_NAMES],
        "remainingBlockers": [describe(item) for item in sorted(set().union(*incomplete.values()))],
        "remainingProducts": [{**describe(product), "blockers": sorted(required)} for product, required in incomplete.items()],
        "acquisition": [{**describe(item), "paths": sorted(
            paths[item], key=lambda p: (p["milestone"], p["source"], p["reference"] or 0)
        )}
                        for item in sorted(relevant)],
    }


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--catalog", type=Path, required=True)
    parser.add_argument("--output", type=Path, default=REPOSITORY / "docs/tech-two-supply-audit.json")
    args = parser.parse_args()
    production = json.loads((REPOSITORY / "docs/production-catalog.json").read_text(encoding="utf-8"))
    market = json.loads((REPOSITORY / "src/Eden.World/Market/market-prices.json").read_text(encoding="utf-8"))
    mining = json.loads((REPOSITORY / "src/Eden.World/Mining/mining-sites-3662168.json").read_text(encoding="utf-8"))
    with sqlite3.connect(args.catalog.resolve().as_uri() + "?mode=ro", uri=True) as catalog:
        result = audit(catalog, production, market, mining)
    # Each acquisition record stays on one line for reviewing catalog diffs.
    acquisition = result.pop("acquisition")
    header = json.dumps(result, indent=2, ensure_ascii=False)
    rows = ",\n".join("    " + json.dumps(row, ensure_ascii=False) for row in acquisition)
    output = header.removesuffix("\n}") + ',\n  "acquisition": [\n' + rows + "\n  ]\n}\n"
    args.output.write_text(output, encoding="utf-8", newline="\n")
