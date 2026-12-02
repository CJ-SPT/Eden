"""Bind community-mapped static connections and Observatory locations to the pinned catalog."""

import argparse
import csv
import hashlib
import json
from pathlib import Path
import sqlite3


BUILD = 3662168
WANDERER = "9e36a42a880fe197e9af57a51945b5b97e56cb8b"
STATIC_SOURCE = (
    f"https://github.com/wanderer-industries/wanderer/blob/{WANDERER}/priv/repo/data/wormholeSystems.json"
)
STATIC_SOURCE_SHA = "e0f8b31d3fa2f44a7aa5c039bf096e4a0c5acfe0736968d91f79029ebdb2719d"
OBSERVATORY_SOURCE = "https://jambeeno.com/jo.txt"
OBSERVATORY_SOURCE_SHA = "dd29d9596198ae56699413647c3909e399b660001e791467d3e075d94e965b8e"
THERA = 31000005
DRIFTER_STATICS = ["Z647", "D382", "O477", "Y683", "N062", "R474"]
# Build 3662168's five Observatory-side dungeons and the common hive-side K162 dungeon.
UNIDENTIFIED_DUNGEONS = {35650: 5643, 35651: 5684, 35652: 5685, 35653: 5686, 35654: 5687, 30831: 5681}


def unidentified_dungeons(db):
    result = {}
    for type_id, dungeon_id in UNIDENTIFIED_DUNGEONS.items():
        raw, = db.execute(
            "SELECT Data FROM SourceRecord WHERE Dataset='client/dungeons' AND Key=?", (str(dungeon_id),)
        ).fetchone()
        data = json.loads(raw)
        objects = [obj for room in data["rooms"].values() for obj in room["objects"].values()]
        entry, = (obj["position"] for obj in objects if obj["objectID"] == data["entryObjectID"])
        hole, = (obj["position"] for obj in objects if obj["typeID"] == type_id)
        result[type_id] = {
            "id": data["dungeonID"],
            "nameId": data["dungeonNameID"],
            "factionId": data["factionID"],
            "difficulty": data["difficulty"],
            "archetypeId": data["archetypeID"],
            "warpOffset": {axis: entry[axis] - hole[axis] for axis in ("x", "y", "z")},
        }
    return result


def import_routes(args):
    raw_statics = args.statics.read_bytes()
    raw_observatories = args.observatories.read_bytes()
    if hashlib.sha256(raw_statics).hexdigest() != STATIC_SOURCE_SHA:
        raise ValueError("Static roster does not match the documented Wanderer revision")
    if hashlib.sha256(raw_observatories).hexdigest() != OBSERVATORY_SOURCE_SHA:
        raise ValueError("Observatory list does not match the documented snapshot")
    known_systems = {}
    space = {}
    with sqlite3.connect(args.catalog.resolve().as_uri() + "?mode=ro", uri=True) as db:
        for system, name, raw in db.execute(
            "SELECT s.Id,s.Name,r.Data FROM SolarSystem s JOIN SourceRecord r ON r.Key=CAST(s.Id AS TEXT) "
            "WHERE r.Dataset='client/systems'"
        ):
            data = json.loads(raw)
            space[system] = data.get("wormholeClassID")
            known_systems[name] = system
        types = dict(db.execute(
            "SELECT substr(t.Name,10), t.Id FROM ItemType t "
            "JOIN TypeAttribute a ON a.ItemTypeId=t.Id WHERE t.GroupId=988 AND a.AttributeId=1381"
        ))
        unidentified = unidentified_dungeons(db)

    slots = {}
    for row in json.loads(raw_statics):
        system = row["solarSystemID"]
        cls = space[system]
        codes = row["statics"]
        if system == THERA:
            if set(codes) != {"Q063", "V898", "E587"}:
                raise ValueError("Unexpected Thera static types")
            # EVE.js's recorded Thera multiplicities for the three community-mapped types.
            codes = ["Q063"] * 2 + ["V898"] * 3 + ["E587"] * 3
        elif 14 <= cls <= 18:
            # Each hive's six departure classes are independently surveyed by Signal Cartel.
            if set(row["wanderers"]) != set(DRIFTER_STATICS):
                raise ValueError(f"Unexpected Drifter departures in {system}")
            codes = DRIFTER_STATICS
        elif not (1 <= cls <= 6 or cls == 13) or not codes or len(codes) != len(set(codes)):
            raise ValueError(f"Unexpected static roster in {system}")
        if system in slots:
            raise ValueError(f"Duplicate system {system}")
        slots[system] = [types[code] for code in codes]
    expected = {system for system, cls in space.items() if cls in (1, 2, 3, 4, 5, 6, 12, 13, 14, 15, 16, 17, 18)}
    if slots.keys() != expected:
        raise ValueError(f"Missing static roster entries for {sorted(expected - slots.keys())}")

    observatories = []
    for row in csv.DictReader(raw_observatories.decode("utf-8-sig").splitlines()):
        system = known_systems[row["System"]]
        if space[system] != 25:
            observatories.append(system)
    if len(observatories) != len(set(observatories)):
        raise ValueError("Duplicate Observatory system")
    observatories.sort()
    document = {
        "build": BUILD,
        "staticSource": STATIC_SOURCE,
        "staticSourceSha256": STATIC_SOURCE_SHA,
        "observatorySource": OBSERVATORY_SOURCE,
        "observatorySourceSha256": OBSERVATORY_SOURCE_SHA,
        "unidentified": unidentified,
    }
    lines = [json.dumps(document, indent=2)[:-2] + ",", '  "statics": {']
    lines.append(",\n".join(f'    "{system}": {json.dumps(slots[system])}' for system in sorted(slots)))
    lines.extend(["  },", '  "observatories": ['])
    lines.append(",\n".join(
        "    " + ", ".join(map(str, observatories[i:i + 10])) for i in range(0, len(observatories), 10)
    ))
    lines.extend(["  ]", "}", ""])
    args.output.write_text("\n".join(lines), encoding="utf-8")
    print(f"{len(slots)} systems, {sum(map(len, slots.values()))} statics, {len(observatories)} Observatory systems")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--catalog", required=True, type=Path)
    parser.add_argument("--statics", required=True, type=Path, help="Wanderer wormholeSystems.json at the documented revision")
    parser.add_argument("--observatories", required=True, type=Path, help="Jambe's Region,System CSV at the documented hash")
    parser.add_argument("--output", type=Path, default=Path("src/Eden.Data/Catalog/Exploration/wormhole-routes-3662168.json"))
    import_routes(parser.parse_args())
