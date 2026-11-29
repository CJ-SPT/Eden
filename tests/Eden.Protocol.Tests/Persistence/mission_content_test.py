"""Admission regressions for catalog-backed mission content."""
import copy
import csv
import json
import pathlib
import sqlite3
import sys
import unittest
from contextlib import closing

ROOT = pathlib.Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'tools'))
from mission_content import (
    career_mission_ids, courier_chain_definitions, delivery_rejection, drone_gas_mining_definitions, epic_mission_ids,
    militia_mission_ids, mining_variant_definition, special_agent_mission, trade_definitions, war_situation_definitions,
)
from mission_fixed_agents import data_center_definitions


class MissionAdmissionTests(unittest.TestCase):
    def test_pirate_mining_variants_share_reviewed_pockets_and_reject_catalog_drift(self):
        fixture = json.loads((ROOT / 'tests/Eden.Protocol.Tests/Fixtures/MissionCatalog.json').read_text(encoding='utf-8'))
        manifest = json.loads((ROOT / 'src/Eden.World/Agents/missions-3662168.json').read_text(encoding='utf-8'))
        missions = {m['missionId']: m for m in manifest['missions']}
        records = {(r['dataset'], r['key']): r['data'] for r in fixture['records']}
        with closing(sqlite3.connect(':memory:')) as db:
            db.execute('CREATE TABLE SourceRecord (Dataset TEXT, Key TEXT, Data TEXT, PRIMARY KEY(Dataset,Key))')
            db.executemany('INSERT INTO SourceRecord VALUES (?,?,?)',
                           [(dataset, str(key), json.dumps(data)) for (dataset, key), data in records.items()])
            for variant, original in [(15600, 4813), (15601, 4811), (15602, 4803)]:
                with self.subTest(variant=variant):
                    mission = records['client/missions', variant]
                    name = records['sde/missions', variant]['name']['en']
                    definition = mining_variant_definition(db, variant, mission, name)
                    self.assertEqual(original, definition['pirateVariantOf'])
                    self.assertEqual(missions[original]['level'], definition['level'])
                    self.assertEqual(missions[variant], definition)
                    for change in [dict(expirationTime=0), dict(nodeGraphID=1),
                                   dict(killMission={**mission['killMission'], 'objectiveQuantity': 1})]:
                        with self.subTest(change=change), self.assertRaises(ValueError):
                            mining_variant_definition(db, variant, {**mission, **change}, name)

    def test_like_drones_to_a_cloud_admits_reviewed_variants_and_rejects_drift(self):
        fixture = json.loads((ROOT / 'tests/Eden.Protocol.Tests/Fixtures/MissionCatalog.json').read_text(encoding='utf-8'))
        manifest = json.loads((ROOT / 'src/Eden.World/Agents/missions-3662168.json').read_text(encoding='utf-8'))
        mission_ids = {4860, 4861, 4868, 15603}
        records = {(r['dataset'], r['key']): r['data'] for r in fixture['records']}
        types = {(t['name'], t['groupId']): t['id'] for t in fixture['types']}

        def group(names, count, distance, npc_group, **flags):
            return dict(types=[types[name, npc_group] for name in names.split('/')], count=count, range=distance, **flags)

        with closing(sqlite3.connect(':memory:')) as db:
            db.execute('CREATE TABLE SourceRecord (Dataset TEXT, Key TEXT, Data TEXT, PRIMARY KEY(Dataset,Key))')
            db.executemany('INSERT INTO SourceRecord VALUES (?,?,?)',
                           [(dataset, str(key), json.dumps(data)) for (dataset, key), data in records.items()])
            definitions = drone_gas_mining_definitions(db, group)
            self.assertEqual([m for m in manifest['missions'] if m['missionId'] in mission_ids], definitions)
            self.assertEqual({15603: 4861}, {m['missionId']: m['pirateVariantOf'] for m in definitions if 'pirateVariantOf' in m})
            for definition in definitions:
                with self.subTest(mission=definition['missionId']):
                    waves = definition['waves']
                    self.assertTrue(definition['mining'])
                    self.assertFalse(definition['deadspace'])
                    self.assertEqual([3, 2, 2, 3, 2], [sum(g['count'] for g in w['groups']) for w in waves])
                    self.assertEqual([True, True, True, True, False], [all(g['required'] for g in w['groups']) for w in waves])
                    self.assertEqual([3_000_000_000 * i for i in range(1, 6)], [w['delayTicks'] for w in waves])
                    self.assertTrue(all(w['trigger'] == 'RoomArrivalDelay' for w in waves))
            for dataset, key, path, value in [
                ('client/missions', 15603, '$.expirationTime', 0),
                ('client/missions', 4868, '$.killMission.dungeonID', 2475),
                ('client/dungeons', 2475, '$.entryObjectID', 868521),
                ('client/dungeons', 2476, '$.rooms."19553".objects."868526".entities."112507".triggerSpawn', 0),
            ]:
                with self.subTest(dataset=dataset, key=key, path=path):
                    db.execute('UPDATE SourceRecord SET Data=json_set(Data,?,?) WHERE Dataset=? AND Key=?',
                               (path, value, dataset, str(key)))
                    with self.assertRaises(ValueError):
                        drone_gas_mining_definitions(db, group)
                    db.execute('UPDATE SourceRecord SET Data=? WHERE Dataset=? AND Key=?',
                               (json.dumps(records[dataset, key]), dataset, str(key)))

    def test_complete_data_center_family_binds_all_native_agents_and_rejects_catalog_drift(self):
        fixture = json.loads((ROOT / 'tests/Eden.Protocol.Tests/Fixtures/MissionCatalog.json').read_text(encoding='utf-8'))
        with closing(sqlite3.connect(':memory:')) as db:
            db.execute('CREATE TABLE SourceRecord (Dataset TEXT, Key TEXT, Data TEXT, PRIMARY KEY(Dataset,Key))')
            db.execute('CREATE TABLE ItemType (Id INTEGER, GroupId INTEGER, Name TEXT)')
            db.executemany('INSERT INTO SourceRecord VALUES (?,?,?)',
                           [(r['dataset'], str(r['key']), json.dumps(r['data'])) for r in fixture['records']])
            db.executemany('INSERT INTO ItemType VALUES (?,?,?)', [(t['id'], t['groupId'], t['name']) for t in fixture['types']])
            definitions = data_center_definitions(db)
            self.assertEqual(50, len(definitions))
            self.assertEqual(57, sum(len(m['fixedAgentIds']) for m in definitions))
            manifest = json.loads((ROOT / 'src/Eden.World/Agents/missions-3662168.json').read_text(encoding='utf-8'))
            self.assertEqual(definitions, [m for m in manifest['missions'] if m.get('fixedAgentIds')])
            cases = [('client/missions', '1752', '$.courierMission.objectiveTypeID', 34),
                     ('client/missions', '1752', '$.expirationTime', 0),
                     ('client/missions', '1752', '$.nodeGraphID', 1),
                     ('client/missions', '1752', '$.missionRewards.reward.rewardTypeID', 29),
                     ('client/npccharacters', '3018480', '$.agent.agentType', 2),
                     ('client/agentsinspace', '3018480', '$.typeID', 34)]
            for dataset, key, path, value in cases:
                with self.subTest(dataset=dataset, key=key, path=path):
                    original = db.execute('SELECT Data FROM SourceRecord WHERE Dataset=? AND Key=?', (dataset, key)).fetchone()[0]
                    db.execute('UPDATE SourceRecord SET Data=json_set(Data,?,?) WHERE Dataset=? AND Key=?',
                               (path, value, dataset, key))
                    with self.assertRaises(ValueError):
                        data_center_definitions(db)
                    db.execute('UPDATE SourceRecord SET Data=? WHERE Dataset=? AND Key=?', (original, dataset, key))

    def setUp(self):
        self.mission = dict(contentTemplate='agent.missionTemplatizedContent_BasicCourierMission',
                            courierMission=dict(objectiveSingleton=0, objectiveTypeID=16044, objectiveQuantity=10))

    def test_supported_stack_delivery_is_admitted(self):
        self.assertIsNone(delivery_rejection(self.mission, 'A delivery', 100))
        self.mission['contentTemplate'] = 'agent.missionTemplatizedContent_GenericStorylineCourierMission'
        self.assertIsNone(delivery_rejection(self.mission, 'A delivery', 100))

    def test_special_agent_lifecycles_and_chains_remain_excluded(self):
        for template in ['StorylineCourierMission', 'EpicArcCourierMission', 'ResearchCourierMission']:
            with self.subTest(template=template):
                self.mission['contentTemplate'] = 'agent.missionTemplatizedContent_' + template
                self.assertIsNotNone(delivery_rejection(self.mission, 'A delivery', 100))
        self.setUp()
        self.assertIsNotNone(delivery_rejection(self.mission, 'Cargo - The Delivery (2 of 5)', 100))
        self.mission['messages'] = {'messages.mission.completed.nextmission.agentsays': 100}
        self.assertIsNotNone(delivery_rejection(self.mission, 'A delivery', 100))

    def test_scripts_gifts_and_item_rewards_remain_excluded(self):
        changes = [dict(nodeGraphID=1), dict(clientObjectives=[1]), dict(contentTags=[1]),
                   dict(initialAgentGiftTypeID=23),
                   dict(missionRewards=dict(reward=dict(rewardTypeID=23, rewardQuantity=1)))]
        for change in changes:
            with self.subTest(change=change):
                mission = copy.deepcopy(self.mission)
                mission.update(change)
                self.assertIsNotNone(delivery_rejection(mission, 'A delivery', 100))

    def test_reviewed_chains_do_not_bypass_scripts_inventory_or_deadline_rejections(self):
        for change in [dict(nodeGraphID=1), dict(expirationTime=0),
                       dict(courierMission=dict(objectiveTypeID=16044, objectiveQuantity=2, objectiveSingleton=1))]:
            mission = copy.deepcopy(self.mission)
            mission.update(change)
            self.assertIsNotNone(delivery_rejection(mission, 'A delivery (1 of 3)', 100, reviewed_chain=True))

    def test_complete_courier_chain_bindings_fail_closed_on_catalog_drift(self):
        fixture = json.loads((ROOT / 'tests/Eden.Protocol.Tests/Fixtures/MissionCatalog.json').read_text(encoding='utf-8'))
        with closing(sqlite3.connect(':memory:')) as db:
            db.execute('CREATE TABLE SourceRecord (Dataset TEXT, Key TEXT, Data TEXT, PRIMARY KEY(Dataset,Key))')
            db.executemany('INSERT INTO SourceRecord VALUES (?,?,?)',
                           [(r['dataset'], str(r['key']), json.dumps(r['data'])) for r in fixture['records']])
            self.assertEqual(14, len(courier_chain_definitions(db)))
            for key, field, value in [
                ('4839', 'factionID', 500003),
                ('4839', 'courierMission.objectiveTypeID', 34),
                ('4839', 'courierMission.objectiveSingleton', 0),
                ('1382', 'messages."messages.mission.completed.nextmission.agentsays"', 127962),
                ('1382', 'expirationTime', 60),
                ('1383', 'hasStandingRewards', 0),
                ('1383', 'courierMission.objectiveSingleton', 0),
            ]:
                with self.subTest(key=key, field=field):
                    original = db.execute("SELECT Data FROM SourceRecord WHERE Dataset='client/missions' AND Key=?", (key,)).fetchone()[0]
                    db.execute("UPDATE SourceRecord SET Data=json_set(Data,?,?) WHERE Dataset='client/missions' AND Key=?",
                               ('$.' + field, value, key))
                    with self.assertRaises(ValueError):
                        courier_chain_definitions(db)
                    db.execute("UPDATE SourceRecord SET Data=? WHERE Dataset='client/missions' AND Key=?", (original, key))
            db.execute("DELETE FROM SourceRecord WHERE Dataset='client/missions' AND Key='4839'")
            with self.assertRaises(ValueError):
                courier_chain_definitions(db)

    def test_chain_manifest_preserves_all_ordered_links_and_excludes_unreviewed_chains(self):
        manifest = json.loads((ROOT / 'src/Eden.World/Agents/missions-3662168.json').read_text(encoding='utf-8'))
        missions = {m['missionId']: m for m in manifest['missions']}
        chains = [(1, (4838, 4839, 4840)), (1, (4841, 4842, 4843)), (1, (4844, 4845, 4846)),
                  (1, (4847, 4849, 4853)), (4, (1382, 1383))]
        self.assertEqual(14, sum('chain' in m and not m['waves'] for m in missions.values()))
        for level, parts in chains:
            for index, mid in enumerate(parts):
                mission = missions[mid]
                self.assertEqual(dict(rootMissionId=parts[0], previousMissionId=parts[index - 1] if index else 0,
                                      nextMissionId=parts[index + 1] if index < len(parts) - 1 else 0), mission['chain'])
                self.assertEqual(level, mission['level'])
                self.assertFalse(mission['storyline'])
        self.assertEqual([1382], [m['missionId'] for m in missions.values() if m.get('pickupFromRemoteStation')])
        for mid in [1280, 1285, 2091, 13516, 13517, 13519]:
            self.assertNotIn(mid, missions)

    def test_war_situation_admits_the_two_combat_parts_and_rejects_layout_drift(self):
        fixture = json.loads((ROOT / 'tests/Eden.Protocol.Tests/Fixtures/MissionCatalog.json').read_text(encoding='utf-8'))
        manifest = json.loads((ROOT / 'src/Eden.World/Agents/missions-3662168.json').read_text(encoding='utf-8'))
        records = {(record['dataset'], record['key']): record['data'] for record in fixture['records']}

        def group(name, count, distance, npc_group=None, **flags):
            matches = [item['id'] for item in fixture['types'] if item['name'] == name
                       and (npc_group is None or item['groupId'] == npc_group)]
            self.assertEqual(1, len(matches))
            return dict(types=matches, count=count, range=distance, **flags)

        with closing(sqlite3.connect(':memory:')) as db:
            db.execute('CREATE TABLE SourceRecord (Dataset TEXT, Key TEXT, Data TEXT, PRIMARY KEY(Dataset,Key))')
            db.executemany('INSERT INTO SourceRecord VALUES (?,?,?)',
                           [(dataset, str(key), json.dumps(data)) for (dataset, key), data in records.items()])
            scout, finale = war_situation_definitions(db, group)
            self.assertEqual([scout, finale], [m for m in manifest['missions'] if m['missionId'] in (1384, 1388)])
            self.assertEqual(dict(rootMissionId=1384, previousMissionId=0, nextMissionId=1388), scout['chain'])
            self.assertEqual(dict(rootMissionId=1384, previousMissionId=1384, nextMissionId=0), finale['chain'])
            self.assertEqual(748600, scout['rooms'][0]['entryObjectId'])
            self.assertEqual([748610], [gate['fromObjectId'] for m in (scout, finale) for gate in m['gates'] if gate['requiresClear']])
            self.assertEqual([dict(objectId=748605, required=True)], scout['structures'])
            self.assertEqual([dict(objectId=748625, required=True)], finale['structures'])
            waves = [*scout['waves'], *finale['waves']]
            self.assertEqual([8, 9, 13], [sum(g['count'] for g in w['groups']) for w in waves])
            self.assertTrue(all(g.get('required', True) for w in waves for g in w['groups']))
            self.assertEqual([([20373], 20374, 1)], [(g['types'], g['lootTypeId'], g['lootQuantity'])
                             for w in waves for g in w['groups'] if g.get('lootTypeId')])
            self.assertEqual("General's Quarters", records['client/localization_fsd_en-us', 187689]['text'])
            self.assertTrue(any(item['id'] == 20374 for item in fixture['types']))

            for dataset, key, path, value in [
                ('client/missions', 1388, '$.killMission.objectiveQuantity', 1),
                ('client/dungeons', 401, '$.entryObjectID', 748601),
                ('client/dungeons', 404, '$.rooms."16960".objects."748625".objectNameID', 0),
            ]:
                with self.subTest(dataset=dataset, key=key, path=path):
                    db.execute('UPDATE SourceRecord SET Data=json_set(Data,?,?) WHERE Dataset=? AND Key=?',
                               (path, value, dataset, str(key)))
                    with self.assertRaises(ValueError):
                        war_situation_definitions(db, group)
                    db.execute('UPDATE SourceRecord SET Data=? WHERE Dataset=? AND Key=?',
                               (json.dumps(records[dataset, key]), dataset, str(key)))

    def test_trade_admission_binds_four_storylines_and_five_implants_per_grade(self):
        manifest = json.loads((ROOT / 'src/Eden.World/Agents/missions-3662168.json').read_text(encoding='utf-8'))
        trades = [m for m in manifest['missions'] if m.get('trade') and not m.get('fixedAgentIds')]
        self.assertEqual([15553, 15554, 15555, 15556], [m['missionId'] for m in trades])
        for level, mission in enumerate(trades, 1):
            self.assertEqual(level, mission['level'])
            self.assertTrue(mission['storyline'])
            self.assertEqual([], mission['waves'])
            self.assertEqual(1, mission['itemReward']['quantity'])
            self.assertEqual(5, len(set(mission['itemReward']['types'])))
        self.assertNotIn(15552, [m['missionId'] for m in manifest['missions']])

    def test_trade_export_rejects_changed_cargo_rewards_deadlines_and_scripts(self):
        fixture = json.loads((ROOT / 'tests/Eden.Protocol.Tests/Fixtures/MissionCatalog.json').read_text(encoding='utf-8'))
        with closing(sqlite3.connect(':memory:')) as db:
            db.execute('CREATE TABLE SourceRecord (Dataset TEXT, Key TEXT, Data TEXT, PRIMARY KEY(Dataset,Key))')
            db.execute('CREATE TABLE ItemType (Id INTEGER, GroupId INTEGER, Name TEXT)')
            db.executemany('INSERT INTO SourceRecord VALUES (?,?,?)',
                           [(r['dataset'], str(r['key']), json.dumps(r['data'])) for r in fixture['records']])
            db.executemany('INSERT INTO ItemType VALUES (?,?,?)', [(t['id'], t['groupId'], t['name']) for t in fixture['types']])
            self.assertEqual(4, len(trade_definitions(db)))
            original = db.execute("SELECT Data FROM SourceRecord WHERE Dataset='client/missions' AND Key='15553'").fetchone()[0]
            for field, value in [('courierMission.objectiveQuantity', 1), ('expirationTime', 0),
                                 ('missionRewards.reward.rewardTypeID', 29), ('nodeGraphID', 1)]:
                with self.subTest(field=field):
                    db.execute("UPDATE SourceRecord SET Data=json_set(Data,?,?) WHERE Dataset='client/missions' AND Key='15553'",
                               ('$.' + field, value))
                    with self.assertRaises(ValueError):
                        trade_definitions(db)
                    db.execute("UPDATE SourceRecord SET Data=? WHERE Dataset='client/missions' AND Key='15553'", (original,))
    def test_singleton_delivery_requires_exactly_one_item(self):
        cargo = self.mission['courierMission']
        cargo.update(objectiveSingleton=1, objectiveQuantity=1)
        self.assertIsNone(delivery_rejection(self.mission, 'A delivery', 100))
        for quantity in [0, -1, 2, 2147483648, None, True, 1.0]:
            with self.subTest(quantity=quantity):
                cargo['objectiveQuantity'] = quantity
                self.assertIsNotNone(delivery_rejection(self.mission, 'A delivery', 100))

    def test_other_singleton_forms_remain_excluded(self):
        for singleton in [-1, 2, None, True, '1']:
            with self.subTest(singleton=singleton):
                self.mission['courierMission'].update(objectiveSingleton=singleton, objectiveQuantity=1)
                self.assertIsNotNone(delivery_rejection(self.mission, 'A delivery', 100))


    def test_finite_catalog_deadlines_are_admitted(self):
        for minutes in [1, 120, 240, 480, 720, 10080]:
            with self.subTest(minutes=minutes):
                self.mission['expirationTime'] = minutes
                self.assertIsNone(delivery_rejection(self.mission, 'A delivery', 100))

    def test_unsupported_deadline_lifecycles_are_excluded(self):
        for minutes in [0, -1, 10081, None, 1.5, True, '120']:
            with self.subTest(minutes=minutes):
                self.mission['expirationTime'] = minutes
                self.assertIsNotNone(delivery_rejection(self.mission, 'A delivery', 100))

    def test_invalid_cargo_is_not_admitted(self):
        for quantity in [0, -1, 2147483648]:
            with self.subTest(quantity=quantity):
                self.mission['courierMission']['objectiveQuantity'] = quantity
                self.assertIsNotNone(delivery_rejection(self.mission, 'A delivery', 100))
        self.setUp()
        self.assertIsNotNone(delivery_rejection(self.mission, 'A delivery', 0))

    def test_audit_covers_the_pinned_catalog_and_exactly_matches_supported_missions(self):
        with (ROOT / 'docs/data/mission-support-3662168.csv').open(encoding='utf-8', newline='') as stream:
            audit = list(csv.DictReader(stream))
        manifest = json.loads((ROOT / 'src/Eden.World/Agents/missions-3662168.json').read_text(encoding='utf-8'))
        self.assertEqual(2892, len(audit))
        self.assertEqual(len(audit), len({row['missionId'] for row in audit}))
        admitted = {int(row['missionId']) for row in audit if row['status'] == 'admitted'}
        fixture = json.loads((ROOT / 'tests/Eden.Protocol.Tests/Fixtures/MissionCatalog.json').read_text(encoding='utf-8'))
        hulls = {t['id'] for t in fixture['types'] if t['categoryId'] == 6}
        special = {r['key']: special_agent_mission(r['key'], r['data'], hulls)
                   for r in fixture['records'] if r['dataset'] == 'client/missions'}
        self.assertEqual(41, sum(reason == 'Paragon packaged hull exchange' for reason in special.values()))
        self.assertEqual(5, sum(reason == 'Research bonus assignment' for reason in special.values()))
        militia = militia_mission_ids()
        self.assertEqual(16, len(militia))
        career = career_mission_ids()
        self.assertEqual(180, len(career))
        epic = epic_mission_ids()
        self.assertEqual(227, len(epic))
        expected = {m['missionId'] for m in manifest['missions']} | {mid for mid, reason in special.items() if reason} | militia | career | epic
        self.assertEqual(expected, admitted)
        self.assertTrue(all(row['reason'] for row in audit))

    def test_avenge_variants_keep_report_objectives_and_exclude_unverified_reinforcements(self):
        manifest = json.loads((ROOT / 'src/Eden.World/Agents/missions-3662168.json').read_text(encoding='utf-8'))
        missions = {m['missionId']: m for m in manifest['missions']}
        for mid in [1177, 1179, 1180, 1181, 1199, 1201, 1566]:
            with self.subTest(mission=mid):
                mission = missions[mid]
                self.assertEqual(2, len(mission['rooms']))
                self.assertEqual(1, len(mission['gates']))
                self.assertEqual(1, len(mission['structures']))
                self.assertTrue(mission['structures'][0]['required'])
                self.assertTrue(mission['structures'][0]['completesMission'])
                self.assertNotIn('drop', mission['structures'][0])
                self.assertTrue(all(not g['required'] for w in mission['waves'] for g in w['groups']))
        for mid in [1200, 1565]:
            self.assertNotIn('structures', missions[mid])
            self.assertEqual(6, sum(g['count'] for w in missions[mid]['waves'] for g in w['groups']))
        for mid in [1178, 1182, 1183, 1184, 1198]:
            self.assertNotIn(mid, missions)

    def test_retribution_uses_reviewed_outposts_and_keeps_unverified_factions_blocked(self):
        manifest = json.loads((ROOT / 'src/Eden.World/Agents/missions-3662168.json').read_text(encoding='utf-8'))
        missions = {m['missionId']: m for m in manifest['missions']}
        for mid, target, guards in [(1186, 593786, 17), (1189, 593786, 17),
                                    (1187, 60753, 16), (1188, 60799, 20),
                                    (1190, 56336, 21), (1191, 56336, 21)]:
            with self.subTest(mission=mid):
                mission = missions[mid]
                self.assertEqual(3, mission['level'])
                self.assertEqual(2, len(mission['rooms']))
                self.assertEqual(1, len(mission['gates']))
                self.assertEqual([dict(objectId=target, required=True, completesMission=True)], mission['structures'])
                self.assertEqual(guards, sum(g['count'] for w in mission['waves'] for g in w['groups']))
                self.assertTrue(all(not g['required'] for w in mission['waves'] for g in w['groups']))
                self.assertTrue(mission['source'].startswith('https://wiki.eveuniversity.org/Retribution_'))
        for mid in [1186, 1189]:
            elite = [g for w in missions[mid]['waves'] for g in w['groups'] if g['types'] == [16568, 16567]]
            self.assertEqual(1, len(elite))
            self.assertEqual(2, elite[0]['count'])
        for mid in [1192, 1194, 1196, 1197]:
            self.assertNotIn(mid, missions)

    def test_spy_objectives_keep_report_groups_and_resolve_display_aliases(self):
        manifest = json.loads((ROOT / 'src/Eden.World/Agents/missions-3662168.json').read_text(encoding='utf-8'))
        missions = {m['missionId']: m for m in manifest['missions']}
        for mid, level, required, optional in [(888, 2, 4, 6), (893, 3, 3, 4), (898, 3, 8, 6), (899, 4, 8, 7),
                                               (902, 2, 2, 9), (901, 3, 2, 9), (900, 4, 4, 15), (1065, 4, 6, 13)]:
            with self.subTest(mission=mid):
                mission = missions[mid]
                groups = mission['waves'][0]['groups']
                self.assertEqual(level, mission['level'])
                self.assertEqual(1, len(mission['waves']))
                self.assertEqual(2, len(mission['rooms']))
                self.assertEqual(1, len(mission['gates']))
                self.assertEqual(mission['rooms'][1]['roomId'], mission['waves'][0]['roomId'])
                self.assertEqual(required, sum(g['count'] for g in groups if g.get('required', True)))
                self.assertEqual(optional, sum(g['count'] for g in groups if not g.get('required', True)))
                self.assertTrue(all(not g.get('completesMission') and not g.get('trigger') for g in groups))
                self.assertNotIn('structures', mission)
        # Report display aliases identify explicit hulls, rather than arbitrary NPC substitutes.
        for mid, expected in [(893, [[24014]]), (899, [[23994, 23995], [24026], [24027], [17036]]),
                              (902, [[23989]]), (901, [[24019]]), (900, [[24021, 24020], [24158, 24157]]),
                              (1065, [[23983, 23982], [24013]])]:
            groups = missions[mid]['waves'][0]['groups']
            self.assertEqual(expected, [g['types'] for g in groups if g.get('required', True)])
        for mid in [891, 895, 903, 1062, 1063, 1064]:
            self.assertNotIn(mid, missions)

    def test_level_three_seek_objectives_use_report_blitz_groups(self):
        manifest = json.loads((ROOT / 'src/Eden.World/Agents/missions-3662168.json').read_text(encoding='utf-8'))
        missions = {m['missionId']: m for m in manifest['missions']}
        for mid, required, optional in [(924, 5, 6), (927, 9, 0), (930, 4, 6), (936, 7, 0)]:
            with self.subTest(mission=mid):
                mission = missions[mid]
                groups = mission['waves'][0]['groups']
                self.assertEqual(3, mission['level'])
                self.assertEqual(1, len(mission['waves']))
                self.assertEqual(2, len(mission['rooms']))
                self.assertEqual(required, sum(g['count'] for g in groups if g['required']))
                self.assertEqual(optional, sum(g['count'] for g in groups if not g['required']))
                self.assertTrue(all(not g.get('completesMission') and not g.get('trigger') for g in groups))
                self.assertNotIn('structures', mission)
        # These catalog pockets differ from the reviewed Sansha level-one dungeon;
        # the level-three report cannot establish their difficulty/roster binding.
        for mid in [933, 939]:
            self.assertNotIn(mid, missions)


if __name__ == '__main__':
    unittest.main()
