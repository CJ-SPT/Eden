"""Export build 3662168 rare exploration identities and reward inputs for tests."""
import argparse
import json
import re
import sqlite3
from pathlib import Path

BUILD = 3662168
CACHES = (5604, 5609, 5632)
DRONE_SITES = (2585, 2587, 2588, 2598, 2600, 2601, 2602, 2603, 2604, 2605, 2606, 2607)
LABS = (2552, 2559, 2561, 2563)
AEGIS = 9062
DEPOTS_AND_CONTROLS = (34299, 34300, 34301, 34305, 34315, 34375, 34378, 34385, 34406)
DEFENDERS = (3749, 18086, 18564, 57582, 57584)
REWARDS = (21815, 25544, 25596, 30744, 30745, 30746, 30747, 57450, 57452, 60750, 60751, 60752, 60753)
CHEMICAL_LOOT = Path(__file__).resolve().parents[1] / 'src/Eden.Gameplay/Exploration/ChemicalLabLootRules.cs'


def export(db, output):
    records = {}
    chemical_pairs = re.findall(r'new\((\d+), (\d+)\)', CHEMICAL_LOOT.read_text(encoding='utf-8'))
    chemical_types = tuple(int(item) for pair in chemical_pairs for item in pair)
    blueprints = (*range(34273, 34296, 2), *range(28263, 28310, 2), 43913, 43914, *chemical_types)

    def read(dataset, key):
        stored_key = json.dumps(str(key)) if dataset == 'client/blueprints' else str(key)
        row = db.execute('SELECT Data FROM SourceRecord WHERE Dataset=? AND Key=?', (dataset, stored_key)).fetchone()
        return json.loads(row[0]) if row else None

    def add(dataset, key):
        records[dataset, key] = read(dataset, key)
        assert records[dataset, key] is not None, (dataset, key)
        return records[dataset, key]

    if read('sde/_sde', '"sde"')['buildNumber'] != BUILD:
        raise ValueError('Expected build 3662168')
    needed = set(DEPOTS_AND_CONTROLS + DEFENDERS + REWARDS + blueprints + (57560, 57561))
    for dungeon_id in CACHES + DRONE_SITES + LABS + (AEGIS,):
        source = read('client/dungeons', dungeon_id)
        add('client/localization_fsd_en-us', source['dungeonNameID'])
        identity = {field: source[field] for field in ('dungeonNameID', 'factionID', 'archetypeID', 'difficulty')}
        if dungeon_id in DRONE_SITES + LABS:
            group = 1207 if dungeon_id in DRONE_SITES else 306
            objects = [obj['typeID'] for room in source['rooms'].values() for obj in room['objects'].values()
                       if obj.get('typeID') and read('client/types', obj['typeID']).get('groupID') == group]
            needed.update(objects)
            identity['rooms'] = {'1': {'objects': {str(i): {'typeID': item} for i, item in enumerate(objects, 1)}}}
        records['client/dungeons', dungeon_id] = identity
    add('client/factions', 500025)
    add('client/factions', 500027)
    for item in blueprints:
        add('client/blueprints', item)

    types = []
    while needed:
        item = min(needed)
        needed.remove(item)
        if ('client/types', item) in records:
            continue
        type_record = add('client/types', item)
        row = db.execute('SELECT t.Name,g.Id,g.Name,g.CategoryId,t.Mass,t.Radius,t.Capacity FROM ItemType t '
                         'JOIN ItemGroup g ON t.GroupId=g.Id WHERE t.Id=?', (item,)).fetchone()
        name, group, group_name, category, mass, radius, capacity = row
        values = db.execute('SELECT AttributeId,Value FROM TypeAttribute WHERE ItemTypeId=? ORDER BY AttributeId', (item,))
        types.append(dict(id=item, name=name, groupId=group, groupName=group_name, categoryId=category, mass=mass,
                          radius=radius, capacity=capacity, attributes=[dict(id=k, value=v) for k, v in values]))
        if type_record.get('wreckTypeID'):
            needed.add(type_record['wreckTypeID'])
        if dogma := read('client/typedogma', item):
            records['client/typedogma', item] = dogma
            for effect in dogma.get('dogmaEffects', []):
                add('client/dogmaeffects', effect['effectID'])

    records = [dict(dataset=dataset, key=key, data=data) for (dataset, key), data in sorted(records.items())]
    rows = lambda entries: ',\n'.join('    ' + json.dumps(row, ensure_ascii=False, separators=(',', ':')) for row in entries)
    output.write_text(f'{{\n  "build": {BUILD},\n  "types": [\n{rows(types)}\n  ],\n  "records": [\n{rows(records)}\n  ]\n}}\n',
                      encoding='utf-8')
    print(f'Exported {len(types)} types and {len(records)} records')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--catalog', type=Path, required=True)
    parser.add_argument('--fixture', type=Path, default=Path('tests/Eden.Protocol.Tests/Fixtures/RareExplorationCatalog.json'))
    args = parser.parse_args()
    if args.catalog.resolve() == args.fixture.resolve():
        raise ValueError('Output must not overwrite the catalog')
    with sqlite3.connect(args.catalog.resolve().as_uri() + '?mode=ro', uri=True) as catalog:
        export(catalog, args.fixture)
