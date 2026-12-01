"""Export build-3662168 implant or booster profiles from Eden's read-only catalog."""

import argparse
import json
from pathlib import Path
import sqlite3


BUILD = 3662168
IMPLANT_CATEGORY = 20
BOOSTER_GROUP = 303
CYBERNETICS_SKILL = 3411
BIOLOGY_SKILL = 3405
NEUROTOXIN_RECOVERY_SKILL = 25530
NEUROTOXIN_CONTROL_SKILL = 25538
LEARNING_GROUP = 745


def export(catalog_path, output, boosters=False):
    with sqlite3.connect(catalog_path.resolve().as_uri() + '?mode=ro', uri=True) as catalog:
        def record(dataset, key):
            row = catalog.execute(
                'SELECT Data FROM SourceRecord WHERE Dataset=? AND Key=?', (dataset, str(key))
            ).fetchone()
            return json.loads(row[0]) if row else {}

        if record('sde/_sde', '"sde"').get('buildNumber') != BUILD:
            raise ValueError('Expected the pinned build-3662168 catalog')

        types, records, effects, attributes = [], [], set(), set()
        where, parameters = (
            ('g.Id=? OR t.Id IN (?,?,?)', (BOOSTER_GROUP, BIOLOGY_SKILL, NEUROTOXIN_RECOVERY_SKILL, NEUROTOXIN_CONTROL_SKILL))
            if boosters
            else ('(g.CategoryId=? AND g.Id<>?) OR t.Id=?', (IMPLANT_CATEGORY, BOOSTER_GROUP, CYBERNETICS_SKILL))
        )
        rows = catalog.execute(
            'SELECT t.Id,t.Name,g.Id,g.Name,g.CategoryId '
            'FROM ItemType t JOIN ItemGroup g ON g.Id=t.GroupId '
            f'WHERE {where} ORDER BY t.Id', parameters,
        )
        for type_id, name, group_id, group_name, category_id in rows:
            source = record('client/types', type_id)
            if source.get('published') != 1 and group_id != LEARNING_GROUP:
                continue
            values = list(catalog.execute(
                'SELECT AttributeId,Value FROM TypeAttribute WHERE ItemTypeId=? ORDER BY AttributeId', (type_id,)
            ))
            types.append(dict(
                id=type_id, name=name, groupId=group_id, groupName=group_name, categoryId=category_id,
                attributes=[dict(id=attribute, value=value) for attribute, value in values],
            ))
            records.append(dict(
                dataset='client/types', key=type_id,
                data={field: source[field] for field in ('groupID', 'published', 'volume') if field in source},
            ))
            dogma = record('client/typedogma', type_id).get('dogmaEffects', [])
            records.append(dict(dataset='client/typedogma', key=type_id, data=dict(dogmaEffects=dogma)))
            effects.update(effect['effectID'] for effect in dogma)
            attributes.update(attribute for attribute, _ in values)

        for effect in sorted(effects):
            source = record('client/dogmaeffects', effect)
            fields = ('effectID', 'effectCategory', 'modifierInfo')
            if boosters:
                fields += ('fittingUsageChanceAttributeID',)
            records.append(dict(
                dataset='client/dogmaeffects', key=effect,
                data={field: source[field] for field in fields if field in source},
            ))
            for modifier in source.get('modifierInfo', []):
                attributes.update(
                    modifier[field] for field in ('modifiedAttributeID', 'modifyingAttributeID') if field in modifier
                )
        seen = set()
        while attributes:
            attribute = min(attributes)
            attributes.remove(attribute)
            seen.add(attribute)
            source = record('client/dogmaattributes', attribute)
            fields = ('attributeID', 'stackable', 'defaultValue', 'dataType', 'maxAttributeID', 'minAttributeID')
            records.append(dict(
                dataset='client/dogmaattributes', key=attribute,
                data={field: source[field] for field in fields if field in source},
            ))
            attributes.update(
                source[field] for field in ('maxAttributeID', 'minAttributeID') if field in source and source[field] not in seen
            )

    def lines(rows):
        return ',\n'.join('    ' + json.dumps(row, ensure_ascii=False, separators=(',', ':')) for row in rows)

    output.write_text(
        f'{{\n  "build": {BUILD},\n  "types": [\n{lines(types)}\n  ],\n  "records": [\n{lines(records)}\n  ]\n}}\n',
        encoding='utf-8',
        newline='\n',
    )


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--catalog', required=True, type=Path)
    parser.add_argument('--boosters', action='store_true')
    parser.add_argument('--output', type=Path)
    args = parser.parse_args()
    filename = 'CombatBoosterCatalog.json' if args.boosters else 'ImplantCatalog.json'
    export(args.catalog, args.output or Path('tests/Eden.Protocol.Tests/Fixtures') / filename, args.boosters)
