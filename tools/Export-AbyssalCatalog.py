"""Export the build-3662168 Abyssal fixture from the read-only catalog."""
import argparse
import json
import sqlite3
from pathlib import Path


def export(catalog, output):
    with sqlite3.connect(catalog.resolve().as_uri() + '?mode=ro', uri=True) as db:
        records = {}

        def add(dataset, key):
            source_key = json.dumps(str(key)) if dataset == 'client/blueprints' else str(key)
            row = db.execute('SELECT Data FROM SourceRecord WHERE Dataset=? AND Key=?', (dataset, source_key)).fetchone()
            if not row:
                raise ValueError(f'Missing {dataset}/{key}')
            records[dataset, key] = json.loads(row[0])
            return records[dataset, key]

        needed = {56132, 47458, 47685, 47686, 47951, 48120, 47847, 47848, 47849, 48112, 48121, 621, 670,
                  47472, 47440, 80876, 47437, 47438, 47469, 47470, 47465, 210, *range(47378, 47393)}
        needed.update(row[0] for row in db.execute("SELECT Id FROM ItemType WHERE GroupId=1979"))
        needed.update({527, 48964, 49689, 49692, 47876, 47877, 47878, 47879, 47880, 56213, 47699, 47700, 47701, 587, 16242})
        # Optional extraction structures and pinned Bioadaptive/Biocombinative cache rewards.
        needed.update({23, 49661, 49662, 49663, 47975, 47909, 49774, 83709,
                       *range(47867, 47876), 49742, 49743})
        copies = {47966, 47967, 47968, 49714, 49715, 49716, 47969, 47971, 47973, *range(48469, 48475), 48095,
                  49775, 49776, 49777, 48097, 48098, 48099, 48102, 48103, 48104, 48107, 48108, 48109,
                  52348, 52349, 52350, 49779, 53031, 53303, 53304, *range(85940, 85943), *range(86044, 86047)}
        for blueprint in copies:
            add('client/blueprints', blueprint)
        needed.update(copies)
        # Pinned Abyssal encounter hulls and scenery used by the hosted formations.
        needed.update({
            47847, 47848, 47849, 47851, 47852, 47854, 47855, 47856, 47857, 47860,
            47953, 47958, 47959, 47960, 48086, 48087, 48088, 48089, 48090, 48091,
            48092, 48122, 48124, 48125, 48234, 48235, 48236, 48237, 48238, 48239,
            48240, 48241, 48245, 48246, 48247, 48248, 48249, 48250, 48251, 48252,
            48255, 48256, 48257, 48258, 48259, 48260, 48261, 48262, 48263, 48264,
            48265, 56138, 56148, 56150, 56151, 56152, 56159, 56160, 56161, 56162,
            56163, 56164, 56165, 56166, 56167, 56168, 56170, 56171, 56172, 56173,
            56174, 56175, 56176, 56177, 56178, 56188, 56189, 56200, 56295, 56315,
            56316, 56346, 56347, 56348, 56349, 56350, 56351, 56352,
            47938, 47939, 47940, 47941,
        })
        for list_id in (36, 50, 57, 92, 142, 233):
            add('client/typelist', list_id)
        for mutator in (47699, 47700, 47701, 47746, 47747, 47748, *range(85464, 85467), *range(85557, 85560)):
            dynamic = add('client/dynamicitemattributes', mutator)
            needed.add(mutator)
            for mapping in dynamic['inputOutputMapping']:
                needed.add(mapping['resultingType'])
                needed.add(min(mapping['applicableTypes']))
        types = []
        for faction in (500011, 500019, 500024, 500025, 500026, 500027):
            add('client/factions', faction)
        for system in (32000001, 32000002):
            add('client/systems', system)
        for graphic in (*range(22042, 22049), *range(22207, 22215)):
            add('client/graphicids', graphic)
        for dungeon in (6204, 6207, 6205):
            add('client/dungeons', dungeon)
        while needed:
            type_id = min(needed)
            needed.remove(type_id)
            if ('client/types', type_id) in records:
                continue
            source = add('client/types', type_id)
            name, group, group_name, category, mass, radius, capacity = db.execute(
                'SELECT t.Name,g.Id,g.Name,g.CategoryId,t.Mass,t.Radius,t.Capacity '
                'FROM ItemType t JOIN ItemGroup g ON t.GroupId=g.Id WHERE t.Id=?', (type_id,)
            ).fetchone()
            values = db.execute('SELECT AttributeId,Value FROM TypeAttribute WHERE ItemTypeId=? ORDER BY AttributeId',
                                (type_id,)).fetchall()
            if category == 11:
                # Pinned NPC missile type (DogmaAttributeId.EntityMissileType).
                needed.update(int(value) for attribute, value in values if attribute == 507 and value > 0)
            types.append(dict(id=type_id, name=name, groupId=group, groupName=group_name, categoryId=category,
                              mass=mass, radius=radius, capacity=capacity,
                              attributes=[dict(id=k, value=v) for k, v in values]))
            dogma = add('client/typedogma', type_id) if db.execute(
                "SELECT 1 FROM SourceRecord WHERE Dataset='client/typedogma' AND Key=?", (str(type_id),)
            ).fetchone() else {}
            for effect in dogma.get('dogmaEffects', []):
                add('client/dogmaeffects', effect['effectID'])
            if source.get('wreckTypeID'):
                needed.add(source['wreckTypeID'])
        data = dict(build=3662168, types=sorted(types, key=lambda t: t['id']),
                    records=[dict(dataset=d, key=k, data=v) for (d, k), v in sorted(records.items())])
        output.write_text(json.dumps(data, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
        print(f'Exported {len(types)} types and {len(records)} pinned records')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--catalog', type=Path, required=True)
    parser.add_argument('--output', type=Path, default=Path('tests/Eden.Protocol.Tests/Fixtures/AbyssalCatalog.json'))
    args = parser.parse_args()
    export(args.catalog, args.output)
