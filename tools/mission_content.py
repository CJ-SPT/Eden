"""Additional report-backed encounters and exhaustive, fail-closed delivery admission.

Level bands, reward weights and offer order are Eden reconstruction policy. The
client does not publish agent-level assignments or NPC grouping contents.
"""
import csv
import copy
import json
import re
from collections import Counter
from math import dist
from pathlib import Path
from mission_fixed_agents import data_center_definitions
from mission_smuggler import smuggler_interception_definitions
from mission_unauthorized import unauthorized_military_presence_definitions

# Build-3662168 destructible Habitat; the similarly named scenery is not an objective.
HABITAT_TYPE = 19715
# Build-3662168 item group for the five basic attribute implant families.
ATTRIBUTE_ENHANCER_GROUP = 745
# Explicit Eden placement hint when a report supplies no NPC-group distances.
UNREPORTED_GROUP_RANGE = 25000

KNOWN_BLOCKERS = {
    891: 'Requires timed reinforcements',
    895: 'Requires timed reinforcements',
    903: 'Requires a verified Sansha Spy type and completion objective',
    1062: 'Requires pinned hull identity for the Blood Raider Spy frigates',
    1063: 'Requires pinned hull identity for the Blood Raider Spy destroyers',
    1064: 'Requires pinned hull identity for the Blood Raider Spy battlecruisers',
    929: 'Requires a verified reinforcement trigger',
    934: 'Requires a verified reinforcement trigger',
    1215: 'Requires a verified reinforcement trigger',
    2252: 'Report and pinned dungeon level disagree',
    2253: 'Requires a verified reinforcement trigger',
    15552: 'Requires level-five storyline reward policy',
}

# Reviewed standalone mining records. Alternate records for the same
# pockets need an explicit binding, and scripted or chained pockets need their own evidence.
MINING_MISSIONS = {
    4800, 4801, 4802, 4803, 4804, 4805, 4806, 4807, 4808, 4809, 4810, 4811, 4812, 4813, 4814,
    4859, 4862, 4863, 4864, 4865, 4866, 4884, 13822,
}

# The four variants in CCP's Incarna pirate-agent expansion.
MINING_PIRATE_VARIANTS = {15600: 4813, 15601: 4811, 15602: 4803, 15603: 4861}
MINING_PIRATE_VARIANT_LIFETIME_MINUTES = 7 * 24 * 60
DRONE_GAS_MINING_MISSIONS = {4860: 2476, 4861: 2475, 4868: 2476, 15603: 2475}

# Complete, unambiguous native sequences. The first three reports independently
# describe each part; Hauling Fur's numbered records and next-mission messages
# identify its sequence, under the University's general mission-chain contract.
TIDINGS_OF_CONFLICT_ROOT = 1382
COURIER_CHAINS = [
    ('Save the Trees', 'Save_the_Trees', 215978, 500002, 1,
     [(4838, 45, True), (4839, 28972, True), (4840, 28973, False)]),
    ('Hauling Fur', 'Missions', 230834, 500004, 1,
     [(4841, 11068, True), (4842, 2653, False), (4843, 28975, True)]),
    ('Hunting a Heretic', 'Hunting_a_Heretic', 192145, 500003, 1,
     [(4844, 28827, True), (4845, 28996, False), (4846, 28886, True)]),
    ('For the Troops', 'For_the_Troops', 231115, 500001, 1,
     [(4847, 2610, False), (4849, 28995, False), (4853, 22208, False)]),
    ('Tidings of Conflict', 'Making_Money_with_Hauling_-_Level_4_Cargo_Missions', 231079, 500002, 4,
     [(TIDINGS_OF_CONFLICT_ROOT, 3814, False), (1383, 3814, True)]),
]


def source(db, dataset, key):
    row = db.execute('SELECT Data FROM SourceRecord WHERE Dataset=? AND Key=?', (dataset, str(key))).fetchone()
    return json.loads(row[0]) if row else None


def ship_types(db):
    return {key for key, in db.execute('SELECT t.Id FROM ItemType t JOIN ItemGroup g ON g.Id=t.GroupId WHERE g.CategoryId=6')}


def militia_mission_ids():
    bindings = Path(__file__).resolve().parent.parent / 'src/Eden.Data/Catalog/FactionWarfare/MilitiaMissionBindings.cs'
    return {int(key) for key in re.findall(r'^\s+new\((\d+), \d+, MilitiaFaction\.', bindings.read_text(encoding='utf-8'), re.MULTILINE)}


def career_mission_ids():
    return mission_manifest_ids('career-missions-3662168.json')


def epic_mission_ids():
    return mission_manifest_ids('epic-arc-missions-3662168.json')


def mission_manifest_ids(name):
    manifest = Path(__file__).resolve().parent.parent / 'src/Eden.World/Agents' / name
    return {row['missionId'] for row in json.loads(manifest.read_text(encoding='utf-8'))['missions']}


def special_agent_mission(mid, data, hulls):
    template = data['contentTemplate'].rsplit('_', 1)[-1]
    if (2792 <= mid <= 2795 and template == 'ResearchTradeMission') or (mid == 2804 and template == 'ResearchCourierMission'):
        return 'Research bonus assignment'
    cargo = data.get('courierMission') or {}
    if (template == 'HeraldryMission' and data.get('agentTypeID') == 13 and data.get('corporationID') == 1000419
            and data.get('hasStandingRewards') == 0 and not data.get('killMission')
            and 0 < data.get('expirationTime', 0) <= 10080
            and data.get('fixedLpRewardAlpha', 0) > 0 and data.get('fixedLpRewardOmega', 0) > 0
            and cargo.get('objectiveSingleton') == 0 and cargo.get('objectiveTypeID') in hulls
            and cargo.get('objectiveQuantity') == 1):
        return 'Paragon packaged hull exchange'
    return None


def trade_definitions(db):
    # University revision 229167 supplies the ore amounts, levels and five-attribute
    # implant grades. The catalog omits rewardTypeID for this random reward family.
    attributes = ['Ocular Filter', 'Memory Augmentation', 'Neural Boost', 'Cybernetic Subprocessor', 'Social Adaptation Chip']
    definitions = []
    for mid, level, ore, quantity in [(15553, 1, 1230, 1000), (15554, 2, 1228, 1500),
                                      (15555, 3, 1227, 10000), (15556, 4, 20, 8000)]:
        mission = source(db, 'client/missions', mid)
        expected_cargo = dict(objectiveSingleton=0, objectiveTypeID=ore, objectiveQuantity=quantity)
        if (not mission or mission['contentTemplate'] != 'agent.missionTemplatizedContent_GenericStorylineTradeMission'
                or mission.get('courierMission') != expected_cargo or mission.get('expirationTime') != 10080
                or mission.get('missionRewards') != dict(reward=dict(rewardQuantity=1))
                or any(mission.get(k) for k in ['nodeGraphID', 'clientObjectives', 'contentTags', 'initialAgentGiftTypeID'])):
            raise ValueError(f'Unreviewed trade objective or reward family for mission {mid}')
        names = [('Limited ' + name + (' - Beta' if level == 2 else '')) if level <= 2
                 else name + (' - Basic' if level == 3 else ' - Standard') for name in attributes]
        reward_types = []
        for name in names:
            rows = db.execute('SELECT Id,GroupId FROM ItemType WHERE Name=?', (name,)).fetchall()
            if len(rows) != 1 or rows[0][1] != ATTRIBUTE_ENHANCER_GROUP:
                raise ValueError(f'Implant reward must resolve to one pinned attribute enhancer: {name}')
            reward_types.append(rows[0][0])
        definitions.append(dict(missionId=mid, level=level, difficulty=500, storyline=True, trade=True, offerOrder=1,
                                source='https://wiki.eveuniversity.org/Materials_For_War_Preparation',
                                sourceRevision='oldid=229167; build-3662168 cargo and implant types', waves=[],
                                itemReward=dict(types=reward_types, quantity=1)))
    return definitions


def delivery_rejection(mission, name, volume, reviewed_chain=False):
    template = mission['contentTemplate'].rsplit('_', 1)[-1]
    if template not in ('BasicCourierMission', 'GenericStorylineCourierMission'):
        return 'Requires another mission or agent lifecycle'
    if not reviewed_chain and (re.search(r'\b\d+\s+of\s+\d+\b', name, re.IGNORECASE)
                               or any('nextmission' in k for k in mission.get('messages', {}))):
        return 'Requires complete mission-chain bindings or additional part mechanics'
    if any(mission.get(k) for k in ('nodeGraphID', 'clientObjectives', 'contentTags', 'initialAgentGiftTypeID')):
        return 'Requires authored scripts, objectives or initial gifts'
    cargo = mission.get('courierMission', {})
    singleton = cargo.get('objectiveSingleton', 0)
    quantity = cargo.get('objectiveQuantity')
    if (type(singleton) is not int or singleton not in (0, 1)
            or singleton == 1 and (type(quantity) is not int or quantity != 1)):
        return 'Requires another objective inventory form'
    if not cargo.get('objectiveTypeID') or not 0 < cargo.get('objectiveQuantity', 0) <= 2147483647 or volume <= 0:
        return 'Missing usable cargo definition'
    expiration = mission.get('expirationTime', 10080)
    if type(expiration) is not int or not 0 < expiration <= 10080:
        return 'Requires another mission deadline lifecycle'
    for reward in mission.get('missionRewards', {}).values():
        if isinstance(reward, dict) and reward.get('rewardTypeID', 29) != 29:
            return 'Requires fixed item rewards'
    return None


def courier_chain_definitions(db):
    definitions = []
    for family, report, revision, faction, level, parts in COURIER_CHAINS:
        root = parts[0][0]
        for index, (mid, cargo_type, singleton) in enumerate(parts):
            mission = source(db, 'client/missions', mid)
            sde = source(db, 'sde/missions', mid) or {}
            name = sde.get('name', {}).get('en', '')
            cargo = (mission or {}).get('courierMission', {})
            item = source(db, 'client/types', cargo_type) or {}
            volume = item.get('volume', 0) * cargo.get('objectiveQuantity', 0)
            next_message = any('nextmission' in k for k in (mission or {}).get('messages', {}))
            part = f'({index + 1} of {len(parts)})'
            # Tidings binds its two numbered native records without a next-mission message.
            if (not mission or not name.startswith(family) or part not in name
                    or mission['contentTemplate'] != 'agent.missionTemplatizedContent_BasicCourierMission'
                    or mission.get('factionID') != faction or mission.get('corporationID')
                    or cargo != dict(objectiveTypeID=cargo_type, objectiveQuantity=1, objectiveSingleton=int(singleton))
                    or next_message != (index < len(parts) - 1 and root != TIDINGS_OF_CONFLICT_ROOT)
                    or not 0 < volume <= 320 or delivery_rejection(mission, name, volume, reviewed_chain=True)):
                raise ValueError(f'Unreviewed courier chain part {mid}: {family}')
            if (root == TIDINGS_OF_CONFLICT_ROOT and (name != f'{family} {part}' or mission.get('agentTypeID')
                    or mission.get('expirationTime') != 10080 or mission.get('hasStandingRewards') != 1)):
                raise ValueError(f'Unreviewed Tidings of Conflict metadata for mission {mid}')
            definition = dict(missionId=mid, level=level, difficulty=500, storyline=False, offerOrder=1,
                              source='https://wiki.eveuniversity.org/' + report,
                              sourceRevision=f'oldid={revision}; build-3662168 numbered chain and cargo', waves=[],
                              chain=dict(rootMissionId=root, previousMissionId=parts[index - 1][0] if index else 0,
                                         nextMissionId=parts[index + 1][0] if index < len(parts) - 1 else 0))
            if mid == TIDINGS_OF_CONFLICT_ROOT:
                definition['pickupFromRemoteStation'] = True
            definitions.append(definition)
    return definitions


def war_situation_definitions(db, group):
    root, finale = 1384, 1388
    minmatar, amarr = 500002, 500003
    battleship = 667
    # Akip's two reports give exact rosters. The distances are the room-local
    # pinned guard anchors, and EVE-Survival confirms the final gate's kill lock.
    scout = [group('Imperial Navy Soldier', 4, 31624), group('Imperial Navy Maller', 2, 31624),
             group('Imperial Navy Apocalypse', 2, 31624, npc_group=battleship)]
    approach = [group('Imperial Navy Scout', 1, 34903), group('Imperial Navy Crucifer', 2, 34903),
                group('Imperial Navy Maller', 3, 34903), group('Imperial Navy Armageddon', 1, 34903, npc_group=battleship),
                group('Imperial Navy Gamma I Support Frigate', 1, 34903), group('Imperial Navy Gamma II Support Frigate', 1, 34903)]
    quarters = [group('Imperial Navy Scout', 1, 43681), group('Imperial Navy Soldier', 5, 43681),
                group('Imperial Navy Maller', 4, 43681), group('Imperial Navy Apocalypse', 2, 43681, npc_group=battleship),
                group("General 'Buck' Turgidson", 1, 43681, lootTypeId=20374, lootQuantity=1)]
    # Dungeon 401 uses its acceleration gate itself as the lobby arrival anchor.
    parts = [
        (root, 401, [(16956, 748600, 17831), (16957, 748603, 10124)], [748600],
         [(748605, 16751, [28412, 30848, 28557])], [scout]),
        (finale, 404, [(16958, 748608, 10124), (16959, 748609, 10124), (16960, 748617, 10124)], [748607, 748610],
         [(748616, 16751, [32036, 31474, 29895, 28081]), (748625, 16748, [28557, 30219, 28412, 29732, 28847])],
         [approach, quarters]),
    ]
    definitions = []
    for index, (mid, dungeon_id, rooms, gates, guards, waves) in enumerate(parts, 1):
        mission = source(db, 'client/missions', mid) or {}
        name = (source(db, 'sde/missions', mid) or {}).get('name', {}).get('en')
        if (name != f'War Situation ({index} of 2)' or mission.get('factionID') != minmatar
                or mission.get('contentTemplate') != 'agent.missionTemplatizedContent_BasicKillMission'
                or mission.get('killMission') != dict(dungeonID=dungeon_id, objectiveQuantity=0)
                or mission.get('expirationTime') != 10080 or mission.get('hasStandingRewards') != 1
                or mission.get('corporationID') or mission.get('agentTypeID')):
            raise ValueError(f'Unreviewed War Situation mission {mid}')
        dungeon = source(db, 'client/dungeons', dungeon_id) or {}
        native_rooms = dungeon.get('rooms', {})
        if (dungeon.get('difficulty') != 4 or dungeon.get('factionID') != amarr
                or dungeon.get('entryObjectID') != rooms[0][1] or set(native_rooms) != {str(rid) for rid, _, _ in rooms}
                or dungeon.get('connections') != [dict(fromObjectID=gate) for gate in gates]):
            raise ValueError(f'Unreviewed War Situation layout for mission {mid}')
        for rid, entry, type_id in rooms:
            if native_rooms[str(rid)]['objects'].get(str(entry), {}).get('typeID') != type_id:
                raise ValueError(f'Wrong War Situation room entry for mission {mid}')
        for (rid, _, _), gate in zip(rooms, gates):
            if native_rooms[str(rid)]['objects'].get(str(gate), {}).get('typeID') != 17831:
                raise ValueError(f'Wrong War Situation gate for mission {mid}')
        for (rid, _, _), (object_id, type_id, groupings) in zip(rooms[1:], guards):
            anchor = native_rooms[str(rid)]['objects'].get(str(object_id), {})
            entities = sorted(anchor.get('entities', {}).values(), key=lambda entity: entity['entityID'])
            if (anchor.get('typeID') != type_id or [entity['npcGroupingID'] for entity in entities] != groupings
                    or any(entity['triggerSpawn'] != 0 for entity in entities)
                    or object_id == 748625 and anchor.get('objectNameID') != 187689):
                raise ValueError(f'Unreviewed War Situation guard or structure for mission {mid}')
        definitions.append(dict(
            missionId=mid, level=4, difficulty=500, storyline=False, offerOrder=1,
            source='https://wiki.eveuniversity.org/War_Situation',
            sourceRevision='oldid=193407; Akip EVE Info 279/280; EVE-Survival 2017-06-07; build-3662168',
            rooms=[dict(roomId=rid, entryObjectId=entry) for rid, entry, _ in rooms],
            gates=[dict(fromObjectId=gate, destinationRoomId=room[0], requiresClear=gate == 748610)
                   for gate, room in zip(gates, rooms[1:])],
            structures=[dict(objectId=guards[-1][0], required=True)],
            waves=[dict(roomId=room[0], groups=groups) for room, groups in zip(rooms[1:], waves)],
            chain=dict(rootMissionId=root, previousMissionId=0 if mid == root else root, nextMissionId=finale if mid == root else 0)))
    return definitions


def mining_definition(db, mission_id, mission, waves=()):
    objective = mission['killMission']
    dungeon = source(db, 'client/dungeons', objective['dungeonID'])
    level = dungeon['difficulty']
    rooms = dungeon['rooms']
    if not 1 <= level <= 4 or len(rooms) != 1 or dungeon.get('connections'):
        raise ValueError(f'Mining mission {mission_id} needs unsupported room or level handling')
    objects = next(iter(rooms.values()))['objects'].values()
    rocks = [o for o in objects if o.get('typeID') == objective['objectiveTypeID']]
    if (not rocks or any(o.get('entities') for o in objects) != bool(waves)
            or any(not o.get('position') or not 0 < o.get('radius', 0) == int(o['radius']) for o in rocks)
            or sum(o['radius'] for o in rocks) != objective['objectiveQuantity']):
        raise ValueError(f'Mining mission {mission_id} needs verified deposits or encounters')
    return dict(missionId=mission_id, level=level, difficulty=500, storyline=False, mining=True, deadspace=False,
                source='build-3662168 client/missions and client/dungeons; Eden mining reward policy',
                sourceRevision='3662168', waves=list(waves))


def mining_variant_definition(db, mission_id, mission, name, waves=()):
    original_id = MINING_PIRATE_VARIANTS[mission_id]
    original = source(db, 'client/missions', original_id) or {}
    original_name = (source(db, 'sde/missions', original_id) or {}).get('name', {}).get('en')
    metadata = {'nameID', 'messages', 'expirationTime'}
    objective_fields = {'contentTemplate', 'hasStandingRewards', 'fixedLpRewardAlpha', 'fixedLpRewardOmega', 'killMission'}
    messages = mission.get('messages', {})
    if (name != original_name or mission.keys() - metadata != objective_fields or original.keys() - metadata != objective_fields
            or mission.get('expirationTime') != MINING_PIRATE_VARIANT_LIFETIME_MINUTES
            or original.get('expirationTime', MINING_PIRATE_VARIANT_LIFETIME_MINUTES) != MINING_PIRATE_VARIANT_LIFETIME_MINUTES
            or any(mission[field] != original[field] for field in objective_fields)
            or messages.keys() != original.get('messages', {}).keys() or any('nextmission' in key for key in messages)):
        raise ValueError(f'Unreviewed pirate mining variant {mission_id} for mission {original_id}')
    definition = mining_definition(db, mission_id, mission, waves)
    definition.update(pirateVariantOf=original_id, source='https://www.eveonline.com/news/view/patch-notes-for-incarna-1-1',
                      sourceRevision='Incarna availability and build-3662168 matching catalog objectives')
    return definition


def drone_gas_mining_definitions(db, group):
    cargo = 28630  # Chartreuse Cytoserocin
    rogue_drones = 500025
    frigate, destroyer, cruiser = 805, 804, 803
    # Use the 2009-08-23 player's complete five-wave count and hull mix. Let the
    # known alternatives from the dated reports vary within each hull group.
    rosters = [
        [('Hunter Alvi/Silverfish Alvi/Devilfish Alvi/Barracuda Alvi', 2, frigate),
         ('Shatter Alvior/Ripper Alvior', 1, destroyer)],
        [('Infester Alvi/Splinter Alvi', 2, frigate)],
        [('Destructor Alvum/Wrecker Alvum', 2, cruiser)],
        [('Hunter Alvi/Devilfish Alvi/Barracuda Alvi', 2, frigate), ('Destructor Alvum/Wrecker Alvum', 1, cruiser)],
        [('Shatter Alvior/Ripper Alvior', 2, destroyer)],
    ]
    # UniWiki reports five-minute intervals. Eden starts the first interval at
    # room arrival and treats the reported optional fifth spawn as nonrequired.
    interval_ticks = 5 * 60 * 10_000_000
    grouping_ids = [2418, 1204, 1194, 1648, 2413]
    sites = {
        2475: (19552, 868509, 868508, 868514, 83479, 112502, 33112),
        2476: (19553, 868521, 868520, 868526, 64174, 112507, 24500),
    }
    waves_by_site = {}
    for dungeon_id, (room_id, entry, cloud, anchor, anchor_type, first_entity, distance) in sites.items():
        dungeon = source(db, 'client/dungeons', dungeon_id) or {}
        rooms = dungeon.get('rooms', {})
        objects = {o['objectID']: o for o in rooms.get(str(room_id), {}).get('objects', {}).values()}
        anchor_object = objects.get(anchor, {})
        actors = sorted(anchor_object.get('entities', {}).values(), key=lambda e: e['entityID'])
        expected = [dict(entityID=first_entity + i, npcGroupingID=npc_grouping, objectID=anchor, triggerSpawn=1)
                    for i, npc_grouping in enumerate(grouping_ids)]
        if (dungeon.get('difficulty') != 4 or dungeon.get('entryObjectID') != entry
                or list(rooms) != [str(room_id)] or not objects.get(entry, {}).get('position')
                or objects.get(cloud, {}).get('typeID') != cargo or anchor_object.get('typeID') != anchor_type
                or not anchor_object.get('position') or actors != expected or dungeon.get('connections')
                or {oid for oid, obj in objects.items() if obj.get('entities')} != {anchor}):
            raise ValueError(f'Unreviewed Like Drones to a Cloud pocket {dungeon_id}')
        waves_by_site[dungeon_id] = [
            dict(trigger='RoomArrivalDelay', delayTicks=index * interval_ticks,
                 groups=[group(name, count, distance, npc_group=hull_group, enemyFaction=rogue_drones, required=index < len(rosters))
                         for name, count, hull_group in roster])
            for index, roster in enumerate(rosters, 1)
        ]

    definitions = []
    for mission_id, dungeon_id in DRONE_GAS_MINING_MISSIONS.items():
        mission = source(db, 'client/missions', mission_id) or {}
        name = (source(db, 'sde/missions', mission_id) or {}).get('name', {}).get('en')
        if (name != 'Like Drones to a Cloud'
                or mission.get('contentTemplate') != 'agent.missionTemplatizedContent_BasicMiningMission'
                or mission.get('killMission') != dict(dungeonID=dungeon_id, objectiveTypeID=cargo, objectiveQuantity=425)
                or any(key in mission for key in ('nodeGraphID', 'clientObjectives', 'contentTags', 'initialAgentGiftTypeID'))
                or any('nextmission' in key for key in mission.get('messages', {}))):
            raise ValueError(f'Unreviewed Like Drones to a Cloud mission {mission_id}')
        waves = waves_by_site[dungeon_id]
        definition = (mining_variant_definition(db, mission_id, mission, name, waves) if mission_id in MINING_PIRATE_VARIANTS
                      else mining_definition(db, mission_id, mission, waves))
        definition.update(source='https://wiki.eveuniversity.org/Like_Drones_to_a_Cloud',
                          sourceRevision='oldid=212301; EVE-Survival reports 2009-08-23 and 2009-10-20; build-3662168')
        definitions.append(definition)
    return definitions


def cargo_delivery_definitions(db, group):
    angel = (500011, 'Angel_Cartel')
    blood = (500012, 'Blood_Raiders')
    serpentis = (500020, 'Serpentis')
    # Original and equivalent mission, dungeon/room/entry, warehouse and its
    # type, objective, invisible trigger cloud, named spawn and report revisions.
    sites = [
        ((2959, 2960), 1982, 13727, 576959, 576942, 26975, 2652, 1, 1022883, 118133, 'Mitylen Likk', 1, angel, 230790, '1an'),
        ((2961, 2962), 1983, 13728, 577050, 577033, 26975, 2652, 1, 1022884, 118134, 'Kazem Tatha', 1, blood, 218047, '1br'),
        ((2963, 2966), 1984, 13726, 576868, 576851, 26977, 2732, 1, 1022885, 118135, 'Irmur Filara', 2, angel, 231122, '2an'),
        ((2964, 2965), 1986, 13730, 577232, 577215, 26977, 2732, 1, 1022886, 118136, 'Zorenyen Zitil', 2, blood, 216597, '2br'),
        ((2968, 2969), 1987, 13732, 577414, 577397, 26976, 42, 10, 1022887, 118137, 'Shecon Pouta', 3, blood, 204018, '3br'),
        ((2967, 2970), 1989, 13737, 577869, 577852, 26976, 42, 10, 1022890, 118139, 'Amone Veal', 3, serpentis, 204017, '3se'),
        ((2971, 2973), 1988, 13733, 577505, 577488, 26978, 12865, 10, 1022889, 118138, 'Kubi Gayar', 4, blood, 191606, '4br'),
        ((2972, 2974), 1990, 15290, 669036, 669019, 26978, 12865, 10, 1022891, 118140, 'Dune Conal', 4, serpentis, 223305, '4se'),
    ]
    # Each tuple is (count, pinned spawn anchor ordinal, reported alternatives).
    # Ordinal 7 is the native named actor. Its published base hull is used
    # where known, otherwise a same-class hull from the report's faction.
    rosters = {
        1982: [
            [(6, 0, 'Gistii Outlaw/Gistii Thug/Gistii Raider'), (1, 1, 'Gistii Ambusher/Gistii Raider')],
            [(10, 4, 'Gistii Hijacker/Gistii Rogue/Gistii Thug/Gistii Outlaw'), (1, 7, 'Gistii Rogue')],
        ],
        1983: [
            [(8, 0, 'Corpii Herald/Corpii Upholder'), (2, 1, 'Corpii Raider')],
            [(8, 4, 'Corpii Worshipper'), (1, 7, 'Corpii Reaver')],
        ],
        1984: [
            [(2, 0, 'Arch Gistii Ambusher/Arch Gistii Raider'), (1, 1, 'Gistii Ambusher/Gistii Impaler/Gistii Raider'),
             (3, 2, 'Gistior Defiler/Gistior Haunter/Gistior Seizer'), (2, 3, 'Gistum Depredator/Gistum Predator')],
            [(6, 4, 'Gistii Ambusher/Gistii Hunter/Gistii Impaler/Gistii Raider'),
             (4, 5, 'Gistior Seizer/Gistior Shatterer/Gistior Trasher'), (1, 7, 'Arch Gistii Impaler')],
        ],
        1986: [
            # The report lists a Corpii Devoter frigate. That name exists
            # only for destroyers in the pins. Use a same-class Corpii Diviner.
            [(2, 0, 'Corpii Engraver'), (4, 1, 'Corpii Diviner'), (4, 2, 'Corpior Templar')],
            [(6, 4, 'Corpior Converter/Corpior Friar/Corpior Templar'),
             (2, 5, 'Corpum Arch Engraver'), (1, 7, 'Elder Corpii Engraver')],
        ],
        1987: [
            [(2, 0, 'Elder Corpii Collector/Elder Corpii Seeker'), (2, 1, 'Corpior Cleric/Corpior Friar'),
             (3, 2, 'Corpum Arch Priest/Corpum Arch Sage'), (4, 3, 'Corpatis Fanatic/Corpatis Shade')],
            [(4, 4, 'Corpior Cleric/Corpior Friar/Corpior Templar'), (2, 5, 'Corpum Priest/Corpum Sage'),
             (3, 6, 'Corpatis Bishop/Corpatis Seer'), (1, 7, 'Elder Corpum Dark Priest')],
        ],
        1989: [
            [(2, 0, 'Coreli Guardian Patroller/Coreli Guardian Watchman'), (1, 1, 'Corelior Artillery/Corelior Infantry'),
             (1, 2, 'Corelum Guardian Chief Guard/Corelum Guardian Chief Safeguard'), (2, 3, 'Corelum Chief Infantry'),
             (1, 3, 'Corelatis Platoon Leader')],
            [(4, 4, 'Corelior Sentinel'), (5, 5, 'Corelum Chief Infantry/Corelum Chief Sentinel'),
             (1, 7, 'Corelum Guardian Chief Safeguard')],
        ],
        1988: [
            # The report's trigger note and roster name Friar and Cleric
            # respectively. Treat the first of the opening destroyers as the trigger.
            [(2, 0, 'Elder Corpii Herald'), (2, 1, 'Corpior Cleric/Corpior Friar'),
             (3, 2, 'Elder Corpum Shadow Sage/Elder Corpum Dark Priest'), (3, 3, 'Corpatis Exorcist/Corpatis Phantom')],
            [(3, 4, 'Elder Corpii Diviner/Elder Corpii Engraver'), (2, 5, 'Corpum Arch Priest/Corpum Arch Sage'),
             (1, 6, 'Corpatis Exorcist'), (5, 6, 'Corpus Archbishop/Corpus Harbinger'), (1, 7, 'Corpus Pope')],
        ],
        1990: [
            [(2, 0, 'Core Port Admiral/Core Rear Admiral'), (1, 1, 'Corelum Chief Infantry')],
            [(2, 2, 'Corelatis High Captain'), (1, 3, 'Corelum Guardian Chief Guard'),
             (1, 3, 'Core Rear Admiral'), (1, 4, 'Coreli Guardian Watchman')],
            [(4, 5, 'Corelum Guardian Chief Defender/Corelum Guardian Chief Protector'),
             (2, 6, 'Core Port Admiral/Core Rear Admiral'), (1, 7, 'Core Rear Admiral')],
        ],
    }
    # Trigger group indices in the opening wave. An empty selection means
    # any opening casualty. The Serpentis L4 kill and loot waves are independent.
    death_groups = {1982: [], 1983: [1], 1984: [2, 3], 1986: [], 1987: [1], 1989: [1], 1988: [1], 1990: [1]}
    anchor_offsets = [32, 36, 47, 53, 65, 69, 75, 85]
    cargo_title = 'Cargo Delivery'
    localization = 'client/localization_fsd_en-us'

    def coordinates(obj):
        return tuple(obj['position'][axis] for axis in 'xyz')

    definitions = []
    for (mission_ids, dungeon_id, room, entry, warehouse, warehouse_type, cargo, quantity, cloud, name_id, alias,
         level, (faction, faction_title), revision, survival_suffix) in sites:
        for mission_id in mission_ids:
            mission = source(db, 'client/missions', mission_id) or {}
            sde = source(db, 'sde/missions', mission_id) or {}
            if (sde.get('name', {}).get('en') != cargo_title
                    or mission.get('contentTemplate') != 'agent.missionTemplatizedContent_BasicKillMission'
                    or mission.get('killMission') != dict(dungeonID=dungeon_id, objectiveTypeID=cargo, objectiveQuantity=quantity)
                    or any(key in mission for key in ('nodeGraphID', 'clientObjectives', 'contentTags', 'initialAgentGiftTypeID'))
                    or any('nextmission' in key for key in mission.get('messages', {}))):
                raise ValueError(f'Unreviewed Cargo Delivery mission {mission_id}')

        dungeon = source(db, 'client/dungeons', dungeon_id) or {}
        rooms = dungeon.get('rooms', {})
        objects = {o['objectID']: o for o in rooms.get(str(room), {}).get('objects', {}).values()}
        holder = objects.get(warehouse, {})
        trigger_cloud = objects.get(cloud, {})
        actors = sorted((e for o in objects.values() for e in o.get('entities', {}).values()), key=lambda e: e['entityID'])
        anchors = [warehouse + offset for offset in anchor_offsets]
        if (dungeon.get('factionID') != faction or dungeon.get('difficulty') != level
                or dungeon.get('entryObjectID') != entry or list(rooms) != [str(room)] or dungeon.get('connections')
                or not objects.get(entry, {}).get('position') or not holder.get('position') or holder.get('typeID') != warehouse_type
                or (source(db, localization, holder.get('objectNameID')) or {}).get('text') != 'Warehouse'
                or trigger_cloud.get('typeID') != 2894
                or trigger_cloud.get('guardCommand', {}).get('objectTriggerSpawn') != int(dungeon_id != 1990)
                or [e.get('objectID') for e in actors] != anchors or any(e.get('triggerSpawn') != 1 for e in actors)
                or any(not objects.get(a, {}).get('position') for a in anchors)
                or [e['entityNameID'] for e in actors if 'entityNameID' in e] != [name_id]
                or actors[-1].get('entityNameID') != name_id or (source(db, localization, name_id) or {}).get('text') != alias):
            raise ValueError(f'Unreviewed Cargo Delivery pocket {dungeon_id}')

        waves = []
        arrival = coordinates(objects[entry])
        for roster in rosters[dungeon_id]:
            groups = []
            for count, ordinal, names in roster:
                anchor = anchors[ordinal]
                flags = dict(nameId=name_id) if ordinal == len(anchors) - 1 else {}
                groups.append(group(names, count, round(dist(arrival, coordinates(objects[anchor]))), required=False,
                                    anchorObjectId=anchor, **flags))
            waves.append(dict(groups=groups))

        inspect_wave = waves[1] if dungeon_id == 1990 else waves[0]
        if dungeon_id in (1983, 1986):
            # The L1 player report specifies 15 km. Apply the same threshold
            # to the L2 approach ambush, whose native site has the same geometry.
            inspect_wave.update(trigger='ContainerApproach', triggerObjectId=warehouse, triggerRange=15000)
        else:
            inspect_wave.update(trigger='ContainerLooted', triggerObjectId=warehouse)
        types = [npc_type for index in death_groups[dungeon_id] for npc_type in waves[0]['groups'][index]['types']]
        death = dict(sourceWave=0, npcTypeId=types[0] if len(types) == 1 else 0, killCount=1)
        if len(types) > 1:
            death['npcTypeIds'] = types
        waves[-1].update(trigger='NpcDestroyed', deathTrigger=death)

        definitions.append(dict(
            missionId=mission_ids[0], level=level, difficulty=500, storyline=False, offerOrder=1, deadspace=True,
            source=f'https://wiki.eveuniversity.org/Cargo_Delivery_({faction_title})_(Level_{level})',
            sourceRevision=f'oldid={revision}; EVE-Survival CargoDelivery{survival_suffix}; build-3662168',
            containers=[dict(objectId=warehouse, typeId=cargo, quantity=quantity, completesOnTake=True)], waves=waves,
        ))
    return definitions


def extend(db, missions, group):
    def encounter(mid, faction, title, revision, groups, entry=None, warehouse=False, delivery=False, deadspace=True,
                  habitat=False, structure_type=None):
        mission = source(db, 'client/missions', mid)
        dungeon = source(db, 'client/dungeons', mission['killMission']['dungeonID'])
        if dungeon['factionID'] != faction:
            raise ValueError(f'Wrong report faction for mission {mid}')
        rooms = dungeon['rooms']
        definition = dict(missionId=mid, level=dungeon['difficulty'], difficulty=500, storyline=False,
                          source='https://wiki.eveuniversity.org/' + title, sourceRevision=f'oldid={revision}',
                          offerOrder=1, deadspace=deadspace, waves=[dict(groups=groups)])
        if entry:
            lobby = next(int(rid) for rid, room in rooms.items()
                         if any(o['objectID'] == dungeon['entryObjectID'] for o in room['objects'].values()))
            destination = next(int(rid) for rid, room in rooms.items()
                               if any(o['objectID'] == entry for o in room['objects'].values()))
            if len(rooms) != 2 or lobby == destination or len(dungeon['connections']) != 1:
                raise ValueError(f'Unreviewed gate topology for mission {mid}')
            gate = dungeon['connections'][0]['fromObjectID']
            if not any(o['objectID'] == gate for o in rooms[str(lobby)]['objects'].values()):
                raise ValueError(f'Wrong entrance gate for mission {mid}')
            definition['rooms'] = [dict(roomId=lobby, entryObjectId=dungeon['entryObjectID']),
                                   dict(roomId=destination, entryObjectId=entry)]
            definition['gates'] = [dict(fromObjectId=gate, destinationRoomId=destination)]
            definition['waves'][0]['roomId'] = destination
        elif len(rooms) != 1 or dungeon.get('connections'):
            raise ValueError(f'Missing room binding for mission {mid}')
        if warehouse:
            structures = [o for r in rooms.values() for o in r['objects'].values()
                          if db.execute('SELECT GroupId FROM ItemType WHERE Id=?', (o['typeID'],)).fetchone()[0] == 319]
            targets = [o for o in structures if o['typeID'] == 17787]
            if len(targets) != 1:
                raise ValueError(f'Unreviewed warehouse objective for mission {mid}')
            target = targets[0]['objectID']
            definition['structures'] = [dict(objectId=target, required=True, completesMission=True,
                                             drop=dict(typeId=mission['killMission']['objectiveTypeID'],
                                                       quantity=mission['killMission']['objectiveQuantity'])),
                                        *[dict(objectId=o['objectID']) for o in structures if o['objectID'] != target]]
        if delivery:
            carriers = [g for g in groups if g.get('required', True)]
            if len(carriers) != 1:
                raise ValueError('One explicit objective carrier group is required')
            carriers[0].update(lootTypeId=mission['killMission']['objectiveTypeID'],
                               lootQuantity=mission['killMission']['objectiveQuantity'])
        objective_type = HABITAT_TYPE if habitat else structure_type
        if objective_type is not None:
            # Bind the reviewed destructible type, not similarly named decorative scenery.
            targets = [o for r in rooms.values() for o in r['objects'].values() if o['typeID'] == objective_type]
            if len(targets) != 1 or mission['killMission'].get('objectiveTypeID'):
                raise ValueError(f'Unreviewed structure objective for mission {mid}')
            definition['structures'] = [dict(objectId=targets[0]['objectID'], required=True, completesMission=True)]
        missions.append(definition)

    # Both reports identify group three as the objective. The spies are Corpatis Exorcists.
    encounter(1065, 500012, 'The_Blood_Raider_Spies_(Level_4)', 208031,
              [group('Corpatis Bishop/Corpatis Seer', 3, 5000, required=False),
               group('Corpus Harbinger/Corpus Oracle', 1, 5000, required=False),
               group('Corpior Visionary/Corpior Converter', 3, 35000, required=False),
               group('Corpum Shadow Sage/Corpum Dark Priest', 3, 35000, required=False),
               group('Corpus Archon/Corpus Prophet', 3, 35000, required=False),
               group('Corpior Cleric/Corpior Friar', 3, 55000),
               group('Corpatis Exorcist', 3, 55000)], 70433)

    # EVE-Survival identifies the named Angel ships and the optional Rogue Drone group.
    drone_faction = 500025
    infester_group = 805
    cleaners = group('Belphegor Apis/Mammon Apis', 2, 30000, required=False, enemyFaction=drone_faction)
    cleaners['types'].extend(group('Infester Alvi', 2, 30000, npc_group=infester_group)['types'])
    encounter(1084, 500011, 'Attack_the_Angel_Hideout', 191574,
              [cleaners,
               group('Gistii Outlaw/Gistii Thug', 3, 60000),
               group('Gistii Ambusher/Gistii Raider', 2, 60000),
               group('Gistum Predator', 1, 60000)])

    # The reports allow direct warp in normal space and require the boss and escort.
    encounter(909, 500021, 'The_Seven%27s_Brothel', 232779,
              [group('Tower Sentry Drone I', 1, 30000, required=False),
               group('Seven Grunt/Seven Death Dealer', 2, 40000, required=False),
               group('Rogue Mercenary Thorn', 1, 60000),
               group('Kruul/Sarrah', 1, 60000),
               group('Seven Grunt/Seven Death Dealer', 2, 70000, required=False)], deadspace=False)
    encounter(910, 500021, 'The_Seven%27s_Prison_Facility', 205377,
              [group('Tower Sentry Angel I', 2, 45000, required=False),
               group('Tower Sentry Angel II', 1, 50000, required=False),
               group('Seven Grunt/Seven Death Dealer/Seven Deathguard', 3, 40000, required=False),
               group('Seven Assassin/Seven Thug', 1, 55000),
               group('Olufami/Elena Gazky/Schmidt', 1, 55000)], deadspace=False)

    def reports_carrier(mid, dungeon_id, name, distance, **flags):
        objective = source(db, 'client/missions', mid)['killMission']
        if objective != dict(dungeonID=dungeon_id, objectiveTypeID=3814, objectiveQuantity=1):
            raise ValueError(f'Unreviewed Stop the Thief objective for mission {mid}')
        return group(name, 1, distance, lootTypeId=objective['objectiveTypeID'],
                     lootQuantity=objective['objectiveQuantity'], lootToPilotCargo=True, **flags)

    # Preserve the pinned 25 km anchor and the exact escort counts of the dated level-two run.
    encounter(913, 500021, 'Stop_the_Thief_(Level_2)', 191949,
              [reports_carrier(913, 205, 'The Thief', 25000),
               group('Mercenary Fighter', 5, 25000, required=False),
               group('Mercenary Elite Fighter', 6, 25000, required=False)], deadspace=False)
    missions[-1]['sourceRevision'] += '; EVE-Survival StoptheThief2 2012-07-27 23:54 UTC'
    encounter(914, 500021, 'Stop_the_Thief_(Level_3)', 197207,
              [reports_carrier(914, 206, 'The Thief', 25000),
               group('Mercenary Commander', 5, 25000, required=False)], deadspace=False)
    missions[-1]['sourceRevision'] += '; EVE-Survival StoptheThief3 2013-12-16 18:54 UTC'

    # The opening Overlord summons the reinforcement. Only its leader carries the Reports.
    overlord = group('Mercenary Overlord', 1, 23000)
    encounter(915, 500021, 'Stop_the_Thief_(Level_4)', 229435,
              [overlord, group('Mercenary Wingman', 6, 95000, required=False),
               group('Mercenary Lieutenant', 4, 125500, required=False)], deadspace=False)
    missions[-1]['sourceRevision'] += '; EVE-Survival StoptheThief4 2017-10-16 08:49 UTC'
    missions[-1]['waves'].append(dict(
        trigger='NpcDestroyed', deathTrigger=dict(sourceWave=0, npcTypeId=overlord['types'][0], killCount=1),
        groups=[group('Mercenary Wingman', 4, 22500, required=False, nameId=118117),
                group('Mercenary Commander', 6, 22500, required=False, nameId=118115),
                group('Mercenary Overlord', 2, 22500, required=False, nameId=118116),
                reports_carrier(915, 1970, 'Mercenary Overlord', 22500, nameId=118114)]))

    # Each pair shares the full native kill objective and the same reported DED roster.
    for ids, dungeon_id, level, revision, roster in [
        ((2256, 2257), 785, 2, 191678,
         [('DED Soldier 3rd Class', 3), ('DED Special Ops Piranha', 3), ('DED Special Ops Panther', 1)]),
        ((2250, 2251), 780, 3, 191679,
         [('DED Soldier 1st Class/DED Special Ops Piranha', 5), ('DED Officer 1st Class/DED Special Ops Raptor', 3)]),
    ]:
        for mid in ids:
            objective = source(db, 'client/missions', mid)['killMission']
            if objective != dict(dungeonID=dungeon_id, objectiveQuantity=0):
                raise ValueError(f'Unreviewed Eliminate the Stargate Campers objective for mission {mid}')
            encounter(mid, 500006, f'Eliminate_the_Stargate_Campers_(Level_{level})', revision,
                      [group(name, count, UNREPORTED_GROUP_RANGE) for name, count in roster], deadspace=False)

    def guarded_structure(mid, faction, title, revision, rooms, gates, objective, first, second):
        mission = source(db, 'client/missions', mid)
        kill = mission['killMission']
        dungeon = source(db, 'client/dungeons', kill['dungeonID'])
        native_rooms = dungeon['rooms']
        if (dungeon['factionID'] != faction or kill['objectiveQuantity'] != 0 or kill.get('objectiveTypeID')
                or len(native_rooms) != len(rooms) or dungeon['entryObjectID'] != rooms[0][1]
                or [g['fromObjectID'] for g in dungeon['connections']] != list(gates)
                or any(str(entry) not in native_rooms[str(rid)]['objects'] for rid, entry in rooms)
                or any(str(gate) not in native_rooms[str(rid)]['objects'] for (rid, _), gate in zip(rooms, gates))):
            raise ValueError(f'Unreviewed guarded mission topology for mission {mid}')
        room_id, _ = rooms[2]
        object_id, type_id = objective
        target = native_rooms[str(room_id)]['objects'].get(str(object_id), {})
        if target.get('typeID') != type_id:
            raise ValueError(f'Unreviewed structure objective for mission {mid}')
        missions.append(dict(
            missionId=mid, level=dungeon['difficulty'], difficulty=500, storyline=False, offerOrder=1,
            source='https://wiki.eveuniversity.org/' + title, sourceRevision=f'oldid={revision}',
            rooms=[dict(roomId=rid, entryObjectId=entry) for rid, entry in rooms],
            gates=[dict(fromObjectId=gates[0], destinationRoomId=rooms[1][0]),
                   dict(fromObjectId=gates[1], destinationRoomId=room_id, requiresClear=True)],
            structures=[dict(objectId=object_id, required=True)],
            waves=[dict(roomId=rooms[1][0], groups=first), dict(roomId=room_id, groups=second)]))

    guarded_structure(
        1256, 500011, 'The_Small_Armory', 203906,
        [(3330, 63951), (3331, 63953), (3332, 63973)], (63950, 63952), (63988, 16215),
        [group('Gistatis Legionnaire/Gistatis Primus', 2, 42500),
         group('Angel Heavy Missile Battery', 2, 42500, required=False),
         group('Tower Sentry Angel II', 2, 42500, required=False),
         group('Gistii Hunter/Gistii Impaler', 3, 30000),
         group('Gistior Shatterer/Gistior Defacer', 2, 30000),
         group('Gistum Marauder/Gistum Liquidator/Gistum Phalanx', 2, 30000),
         group('Gistii Hunter/Gistii Impaler', 3, 77500),
         group('Gistum Marauder/Gistum Liquidator', 1, 77500),
         group('Gistatis Primus/Gistatis Tribuni', 1, 77500)],
        [group('Gistior Shatterer/Gistior Defacer', 4, 65000, required=False),
         group('Gistum Breaker/Gistum Defeater', 2, 65000, required=False),
         group('Angel Webifier/Angel Viper', 2, 115000, required=False),
         group('Gistum Breaker/Gistum Defeater/Gistum Centurion', 2, 115000, required=False)])

    # The dated player report confirms that the first-pocket batteries may survive the gate passage.
    guarded_structure(
        1398, 500012, 'Ritualist_Raids', 222184,
        [(19092, 845142), (19093, 845143), (19094, 845166)], (845141, 845144), (845167, 16727),
        [group('Corpii Collector/Corpii Seeker', 3, 32500),
         group('Corpior Cleric/Corpior Devoter/Corpior Friar/Corpior Templar', 9, 32500),
         group('Corpatis Bishop/Corpatis Shade/Corpatis Fanatic/Corpatis Seer', 4, 32500),
         group('Corpus Monsignor/Corpus Harbinger/Corpus Oracle', 2, 32500),
         group('Blood Cruise Missile Battery', 2, 32500, required=False)],
        [group('Corpii Engraver/Corpii Reaver', 3, 27500, required=False),
         group('Corpior Devoter/Corpior Cleric/Corpior Friar', 6, 27500),
         group('Corpatis Bishop/Corpatis Seer/Corpatis Shade', 9, 27500, required=False),
         group('Corpus Patriarch/Corpus Pope', 2, 27500),
         group('Blood Raider Sentry Gun', 6, 27500, required=False),
         group('Blood Heavy Missile Battery', 6, 27500, required=False)])

    black_market = source(db, 'client/missions', 1236)['killMission']
    dungeon = source(db, 'client/dungeons', black_market['dungeonID'])
    first_pocket, second_pocket = 15376, 15375
    rooms = [(15374, 673101), (first_pocket, 673150), (second_pocket, 673102)]
    gates = (673100, 673162)
    tower, bestower = 673103, 673146
    native_rooms = dungeon['rooms']
    targets = native_rooms.get(str(second_pocket), {}).get('objects', {})
    if (black_market != dict(dungeonID=325, objectiveTypeID=16044, objectiveQuantity=10)
            or dungeon['difficulty'] != 3 or dungeon['factionID'] != 500021
            or dungeon['entryObjectID'] != rooms[0][1] or len(native_rooms) != len(rooms)
            or [g['fromObjectID'] for g in dungeon['connections']] != list(gates)
            or any(str(entry) not in native_rooms[str(rid)]['objects'] for rid, entry in rooms)
            or any(str(gate) not in native_rooms[str(rid)]['objects'] for (rid, _), gate in zip(rooms, gates))
            or targets.get(str(tower), {}).get('typeID') != 17778 or targets.get(str(bestower), {}).get('typeID') != 17626):
        raise ValueError('Unreviewed Black Market Hub topology or retrieval objective')
    missions.append(dict(
        missionId=1236, level=3, difficulty=500, storyline=False, offerOrder=1,
        source='https://wiki.eveuniversity.org/The_Black_Market_Hub',
        sourceRevision='oldid=205335; EVE-Survival BlackMarketHub3',
        rooms=[dict(roomId=rid, entryObjectId=entry) for rid, entry in rooms],
        gates=[dict(fromObjectId=gates[0], destinationRoomId=first_pocket),
               dict(fromObjectId=gates[1], destinationRoomId=second_pocket, requiresClear=True)],
        structures=[dict(objectId=tower), dict(objectId=bestower, required=True, completesMission=True,
                                              drop=dict(typeId=black_market['objectiveTypeID'],
                                                        quantity=black_market['objectiveQuantity']))],
        waves=[
            dict(roomId=first_pocket, groups=[
                group('Mercenary Elite Fighter', 2, 11000), group('Mercenary Commander', 2, 11000),
                group('Mercenary Commander', 3, 57500), group('Mercenary Commander', 3, 62500),
                group('Caldari Heavy Missile Battery', 4, 60000, required=False)]),
            dict(roomId=second_pocket, groups=[
                group('Mercenary Elite Fighter', 2, 22000, required=False),
                group('Mercenary Commander', 2, 22000, required=False),
                group('Tower Sentry Caldari I', 1, 22000, required=False),
                group('Tower Sentry Caldari II', 1, 22000, required=False)]),
        ]))

    hidden = [
        (1227, 500020, 'Serpentis', 1, 192024, 590136, [('Coreli Initiate', 12, 15000)]),
        (1228, 500010, 'Guristas_Pirates', 1, 192019, 590184, [('Pithi Arrogator/Pithi Imputor', 5, 20000)]),
        (1229, 500012, 'Blood_Raiders', 1, 192017, 590232, [('Corpii Upholder/Corpii Herald', 4, 12000)]),
        (1230, 500019, "Sansha's_Nation", 1, 192022, 590280, [('Centii Servant', 12, 20000)]),
        (1231, 500011, 'Angel_Cartel', 2, 229335, 84372,
         [('Gistior Defacer/Gistior Haunter', 2, 20000), ('Gistum Breaker/Gistum Defeater', 1, 25000)]),
        (1232, 500010, 'Guristas_Pirates', 2, 192021, 590088,
         [('Pithi Despoiler/Pithi Saboteur', 5, 20000), ('Pithum Killer', 1, 25000)]),
        (1233, 500020, 'Serpentis', 2, 192025, 590326, [('Corelior Soldier/Corelior Infantry', 5, 20000)]),
        (1234, 500012, 'Blood_Raiders', 2, 192018, 590376,
         [('Corpii Seeker/Corpii Collector', 2, 20000), ('Corpum Arch Engraver', 1, 25000)]),
        (1235, 500019, "Sansha's_Nation", 2, 192023, 590424,
         [('Centii Manslayer/Centii Butcher/Centii Slavehunter/Centii Savage', 7, 20000)]),
    ]
    for mid, faction, variant, level, revision, entry, roster in hidden:
        encounter(mid, faction, f'The_Hidden_Stash_({variant})_(Level_{level})', revision,
                  [group(*g, required=False) for g in roster], entry, warehouse=True)

    duo = [
        (1238, 500011, 'Angel_Cartel', 3, 203789, 62932, 'Gistatis Legatus/Gistatis Tribunus', 50000, []),
        (1239, 500011, 'Angel_Cartel', 4, 209368, 115038, 'Gist Seraphim', 50000,
         [('Spider Drone I', 2, 50000), ('Angel Heavy Missile Battery', 4, 60000)]),
        (1240, 500020, 'Serpentis', 3, 191665, 63073, 'Corelatis Captain/Corelatis High Captain', 18000, []),
        (1241, 500020, 'Serpentis', 4, 191666, 115157, 'Core Lord Admiral', 25000,
         [('Spider Drone II', 2, 15000), ('Tower Sentry Serpentis III', 3, 63000)]),
        (1242, 500012, 'Blood_Raiders', 3, 191659, 63605, 'Corpatis Exorcist/Corpatis Phantom', 20000, []),
        (1243, 500012, 'Blood_Raiders', 4, 226697, 115212, 'Corpus Pope', 55000, [('Spider Drone I', 6, 55000)]),
        (1245, 500010, 'Guristas_Pirates', 3, 191661, 63291,
         'Pithatis Death Dealer/Pithatis Revolter', 55000, [('Tower Sentry Guristas II', 2, 55000)]),
        (1246, 500010, 'Guristas_Pirates', 4, 215960, 115070, 'Pith Usurper', 18000,
         [('Spider Drone I', 2, 18000), ('Guristas Cruise Missile Battery', 3, 18000)]),
        (1247, 500019, "Sansha's_Nation", 3, 191663, 184243, 'Centatis Daemon/Centatis Behemoth', 18000,
         [('Spider Drone I', 2, 18000), ('Tower Sentry Sansha I', 2, 18000)]),
        (1254, 500019, "Sansha's_Nation", 4, 229683, 184197, 'Centus Tyrant', 50000,
         [('Spider Drone I', 2, 50000), ('Tower Sentry Sansha III', 4, 75000)]),
    ]
    for mid, faction, variant, level, revision, entry, targets, distance, escorts in duo:
        encounter(mid, faction, f'Duo_of_Death_({variant})_(Level_{level})', revision,
                  [group(targets, 2, distance), *[group(*g, required=False) for g in escorts]], entry, delivery=True)

    encounter(917, 500012, 'Eliminate_a_Pirate_Nuisance_(Blood_Raiders)', 191668,
              [group('Splinter Alvi', 1, 5000, npc_group=805, enemyFaction=500025),
               group('Corpii Seeker/Corpii Follower', 2, 5000)], 53230)
    encounter(918, 500019, "Eliminate_a_Pirate_Nuisance_(Sansha's_Nation)", 218038,
              [group('Belphegor Apis/Mammon Apis', 2, 25000, enemyFaction=500025),
               group('Infester Alvi', 1, 25000, npc_group=805, enemyFaction=500025),
               group('Centii Savage/Centii Servant/Centii Slavehunter', 2, 50000)], 46891)
    encounter(919, 500020, 'Eliminate_a_Pirate_Nuisance_(Serpentis)', 191671,
              [group('Coreli Initiate', 2, 4000), group('Coreli Agent/Coreli Spy', 2, 40000)], 53120)
    # The dated run observed exactly these two optional rogue drones.
    encounter(921, 500021, 'The_Disgruntled_Employee', 209817,
              [group('Infester Alvi', 1, 15540, npc_group=805, required=False, enemyFaction=500025),
               group('Belphegor Apis', 1, 15540, required=False, enemyFaction=500025),
               group('The Ex-Employee', 1, 36778)], 96977)
    missions[-1]['sourceRevision'] += '; EVE-Survival DisgruntledEmployee1'
    encounter(894, 500020, 'The_Serpentis_Spies_(Level_2)', 192058,
              [group('Coreli Agent/Coreli Initiate/Coreli Safeguard', 5, 20000), group('Coreli Spy', 3, 70000)], 53179)
    encounter(888, 500010, 'The_Guristas_Spies_(Level_2)', 192010,
              [group('Pithi Despoiler', 5, 30000, required=False),
               group('Pithior Guerilla', 1, 30000, required=False),
               group('Pithi Demolisher/Pithi Destructor', 2, 57000),
               group('Pithior Renegade/Pithior Anarchist', 2, 57000)], 53018)
    # Three Ferox spies pay the pinned Pithatis Enforcer bounty in EVEInfo's level-three run reports.
    encounter(893, 500010, 'The_Guristas_Spies_(Level_3)', 192011,
              [group('Pithatis Enforcer', 3, 30000), group('Pithior Anarchist', 3, 60000, required=False),
               group('Pithatis Assaulter', 1, 60000, required=False)], 53027)
    # The report's "Infanty" is a typo for the pinned Corelior Infantry type.
    encounter(898, 500020, 'The_Serpentis_Spies_(Level_3)', 223606,
              [group('Corelior Infantry/Corelior Soldier', 3, 30000, required=False),
               group('Corelum Chief Infantry/Corelum Chief Sentinel', 1, 30000, required=False),
               group('Tower Sentry Serpentis I', 2, 62000, required=False),
               group('Coreli Agent/Coreli Spy', 5, 71000), group('Serpentis Spy', 3, 71000)], 53182)
    # EVE-Survival's single ship group matches the native 137 km anchor and EVEInfo identifies the Brutix hulls.
    encounter(899, 500020, 'The_Serpentis_Spies_(Level_4)', 192060,
              [group('Tower Sentry Serpentis I', 3, 60000, required=False),
               group('Tower Sentry Serpentis II', 2, 60000, required=False),
               group('Tower Sentry Serpentis III', 2, 60000, required=False),
               group('Corelior Soldier/Corelior Infantry', 4, 137000), group('Corelatis Captain', 2, 137000),
               group('Corelatis Captain Sentry', 1, 137000), group('Core Port Admiral', 1, 137000)], 70406)
    # University reports give the spy display names. The corresponding EVE-Survival
    # SanshaSpies2/3/4 reports explicitly identify their underlying catalog hulls:
    # Centior Cannibal; Centatis Specter; and Centatis Devil/Wraith, respectively.
    # Native dungeon sentry types also resolve the level-two "Sansha Sentry I" alias.
    encounter(902, 500019, 'The_Sansha_Spies_(Level_2)', 192040,
              [group('Tower Sentry Sansha I', 2, 60000, required=False),
               group('Centii Servant', 7, 60000, required=False), group('Centior Cannibal', 2, 60000)], 53098)
    encounter(901, 500019, 'The_Sansha_Spies_(Level_3)', 192041,
              [group('Tower Sentry Sansha I', 1, 55000, required=False),
               group('Centii Plague/Centii Enslaver', 3, 55000, required=False),
               group('Centior Cannibal/Centior Devourer/Centior Abomination', 5, 70000, required=False),
               group('Centatis Specter', 2, 80000)], 51807)
    encounter(900, 500019, 'The_Sansha_Spies_(Level_4)', 193406,
              [group('Tower Sentry Sansha I', 1, 42000, required=False),
               group('Tower Sentry Sansha II', 4, 42000, required=False),
               group('Centior Devourer/Centior Abomination', 4, 75000, required=False),
               group('Centum Hellhound/Centum Fiend', 4, 75000, required=False),
               group('Centus Savage Lord/Centus Mutant Lord', 2, 75000, required=False),
               group('Centatis Devil/Centatis Wraith', 3, 80000),
               group('Centus Dark Lord/Centus Overlord', 1, 80000)], 70402)
    encounter(2248, 500019, "Eliminate_the_Pirate_Campers_(Sansha's_Nation)", 203023,
              [group('Centii Servant/Centii Minion', 6, 10000)], deadspace=False)
    encounter(2249, 500020, 'Eliminate_the_Pirate_Campers_(Serpentis)', 203018,
              [group('Coreli Initiate/Coreli Scout/Coreli Spy/Coreli Agent', 4, 10000)], deadspace=False)
    encounter(2254, 500015, 'Eliminate_the_Pirate_Campers_(Thukker_tribe)', 191677,
              [group('Thukker Mercenary Fighter', 3, 10000), group('Thukker Mercenary Elite Fighter', 4, 10000)], deadspace=False)
    encounter(2255, 500011, 'Eliminate_the_Pirate_Campers_(Angel_Cartel)', 203561,
              [group('Gistior Defacer/Gistior Shatterer', 5, 5000),
               group('Gistum Depredator/Gistum Predator/Gistum Smasher/Gistum Crusher', 3, 5000)], deadspace=False)

    # The level-one reports identify the center group by the Ghost Ship. The level-two
    # objective is the group around the monument. Other groups can be left alive.
    score = [
        (2407, 500011, '(Angel_Cartel)_(Level_1)', 209646, 653506,
         [('Gistii Raider/Gistii Hunter', 2, 45000, False), ('Gistii Nomad/Gistii Ambusher', 1, 45000, False),
          ('Gistii Nomad/Gistii Ambusher', 1, 48000, True), ('Gistii Hunter/Gistii Raider', 1, 48000, True),
          ('Gistii Ruffian', 1, 48000, True), ('Gistior Defacer/Gistior Haunter', 1, 48000, True),
          ('Gistii Nomad/Gistii Ambusher', 3, 45000, False)]),
        (2391, 500010, '(Guristas_Pirates)_(Level_1)', 192048, 653574,
         [('Pithi Saboteur/Pithi Despoiler', 3, 40000, False),
          ('Pithi Saboteur/Pithi Despoiler/Pithi Wrecker', 3, 50000, True),
          ('Pithior Renegade/Pithior Anarchist', 1, 50000, True),
          ('Pithi Plunderer/Pithi Wrecker/Pithi Destructor', 3, 40000, False)]),
        (2416, 500012, '(Blood_Raiders)', 192046, 652800,
         [('Corpii Collector/Corpii Seeker', 2, 40000, False), ('Corpior Converter', 1, 40000, False),
          ('Corpii Follower/Corpii Seeker', 5, 48000, False), ('Corpii Herald/Corpii Upholder', 3, 62000, True),
          ('Corpior Templar', 1, 62000, True), ('Corpum Arch Reaver', 1, 62000, True)]),
        (2449, 500020, '(Serpentis)_(level_2)', 192055, 652824,
         [('Coreli Initiate/Coreli Scout/Coreli Watchman/Coreli Patroller', 5, 40000, False),
          ('Coreli Initiate/Coreli Scout', 4, 50000, False), ('Corelior Soldier/Corelior Infantry', 1, 50000, False),
          ('Coreli Spy/Coreli Agent', 3, 62000, True), ('Corelior Trooper', 2, 62000, True),
          ('Corelum Chief Spy', 1, 62000, True)]),
    ]
    for mid, faction, variant, revision, entry, roster in score:
        encounter(mid, faction, f'The_Score_{variant}', revision,
                  [group(names, count, distance, required=required) for names, count, distance, required in roster], entry)

    # The Guristas level-three variant locks the second gate until its first
    # pocket is cleared. Only the radio telescope group is required in pocket two.
    first_pocket, second_pocket = 14777, 14778
    missions.append(dict(
        missionId=2470, level=3, difficulty=500, storyline=False, offerOrder=1,
        source='https://wiki.eveuniversity.org/The_Score_(Guristas_Pirates)_(Level_3)', sourceRevision='oldid=223423',
        rooms=[dict(roomId=14776, entryObjectId=642754), dict(roomId=first_pocket, entryObjectId=642757),
               dict(roomId=second_pocket, entryObjectId=642866)],
        gates=[dict(fromObjectId=642755, destinationRoomId=first_pocket),
               dict(fromObjectId=642756, destinationRoomId=second_pocket, requiresClear=True)],
        waves=[
            dict(roomId=first_pocket, groups=[
                group('Pithi Destructor', 1, 50000), group('Pithum Mortifier/Pithum Inferno', 2, 50000),
                group('Pithi Destructor', 1, 54000), group('Pithum Mortifier/Pithum Inferno', 2, 54000),
                group('Pithi Demolisher', 1, 62000), group('Pithior Terrorist', 1, 62000)]),
            dict(roomId=second_pocket, groups=[
                group('Pithi Plunderer', 1, 62000, required=False), group('Pithum Inferno', 2, 62000, required=False),
                group('Pithi Destructor/Pithi Demolisher', 2, 64000, required=False),
                group('Pithum Eraser', 1, 64000, required=False),
                group('Pithi Destructor/Pithi Demolisher', 2, 70000), group('Pithum Mortifier', 1, 70000),
                group('Pithatis Enforcer/Pithatis Assaulter', 1, 70000)]),
        ]))

    # Both reports identify clearing pocket one and defeating pocket two's third group.
    # Keep one Mammoth in that group and use native room anchors for reported ranges.
    first_pocket, second_pocket = 14937, 14938
    missions.append(dict(
        missionId=2561, level=4, difficulty=500, storyline=False, offerOrder=1,
        source='https://wiki.eveuniversity.org/The_Mordus_Headhunters_(Level_4)', sourceRevision='oldid=231829',
        rooms=[dict(roomId=14936, entryObjectId=649926), dict(roomId=first_pocket, entryObjectId=649928),
               dict(roomId=second_pocket, entryObjectId=649991)],
        gates=[dict(fromObjectId=649927, destinationRoomId=first_pocket),
               dict(fromObjectId=649979, destinationRoomId=second_pocket, requiresClear=True)],
        waves=[
            dict(roomId=first_pocket, groups=[
                group('Mordus Leopard/Mordus Lion', 5, 22000),
                group('Mordus Phanti/Mordus Gigamar/Mordus Sequestor', 3, 22000),
                group('Mordus Gladius', 4, 78000), group('Mordus Bounty Hunter', 2, 78000),
                group('Mordus Puma/Mordus Lion', 5, 78000),
                group('Mordus Katana/Mordus Gladius', 6, 83000), group('Mordus Bobcat', 4, 83000),
                group('Mordus Sequestor', 2, 83000)]),
            dict(roomId=second_pocket, groups=[
                group('Mordus Sabre/Mordus Katana', 8, 18000, required=False),
                group('Mordus Bounty Hunter', 2, 18000, required=False),
                group('Mordus Gladius', 5, 50000, required=False),
                group('Mordus Bobcat/Mordus Cheetah/Mordus Leopard/Mordus Lion/Mordus Puma', 12, 50000, required=False),
                group('Mordus Sequestor/Mordus Phanti/Mordus Gigamar', 5, 50000, required=False),
                group('Mordus Katana', 4, 80000), group('Mordus Leopard/Mordus Lion', 5, 80000),
                group('Mordus Sequestor', 2, 80000), group('Mordus Mammoth', 1, 80000),
                group('Mordus Katana/Mordus Bounty Hunter', 5, 100000, required=False),
                group('Mordus Bounty Hunter', 2, 100000, required=False),
                group('Mordus Cheetah/Mordus Puma', 8, 100000, required=False)]),
        ]))

    militants = 25373
    for mid, faction, title, revision, entry, carrier, groups in [
        (2542, 500011, '(Angel_Cartel)_(Level_2)', 231043, 671874, 'Angel Cartel Personnel Transport',
         [group('Gistii Hijacker/Gistii Rogue/Gistii Ruffian/Gistii Nomad', 6, 35000, required=False),
          group('Gistii Hijacker/Gistii Rogue', 8, 50000), group('Gistior Defacer/Gistior Haunter', 1, 50000),
          group('Gistum Depredator/Gistum Predator', 1, 50000)]),
        (2546, 500019, "(Sansha's_Nation)", 191943, 653071, 'Sanshas Personnel Transport',
         [group('Centii Butcher/Centii Manslayer/Centii Minion/Centii Servant', 3, 40000, required=False),
          group('Centii Slavehunter/Centii Savage/Centii Minion', 6, 45000),
          group('Centum Ravager', 1, 45000)]),
    ]:
        objective = source(db, 'client/missions', mid)['killMission']
        if objective.get('objectiveTypeID') != militants or objective.get('objectiveQuantity') != 10:
            raise ValueError(f'Unreviewed transport cargo for mission {mid}')
        transport = group(carrier, 2, groups[-1]['range'], lootTypeId=militants, lootQuantity=objective['objectiveQuantity'])
        encounter(mid, faction, f'Smuggler_Interception_{title}', revision, [*groups, transport], entry)

    # These dungeons use the generic mission faction in the pinned catalog. The
    # encounter actors are Rogue Drones. The Silo is the localized name of type 18012.
    def drone_group(names, count, distance, npc_group, **flags):
        return group(names, count, distance, npc_group=npc_group, enemyFaction=drone_faction, **flags)

    for mid, level, revision, rooms, gate_ids, rosters in [
        (1219, 2, 191890, [(13916, 585972), (13917, 585975), (13918, 586052)], [585971, 586019], [
            [drone_group('Infester Alvi/Splinter Alvi/Sunder Alvi/Raider Alvi', 6, 20000, infester_group),
             drone_group('Splinter Alvi/Render Alvi', 5, 64000, infester_group)],
            [drone_group('Wrecker Alvum', 1, 12000, 803)]]),
        (1222, 3, 201909, [(13903, 585561), (13904, 585564), (13905, 585641)], [585560, 585608], [
            [drone_group('Annihilator Alvum', 4, 19000, 803), drone_group('Devastator Alvum', 4, 22000, 803),
             drone_group('Raider Alvi/Sunder Alvi', 2, 45000, infester_group),
             drone_group('Violator Alvum', 2, 45000, 803), drone_group('Viral Infector Alvum', 3, 65000, 803)],
            [drone_group('Devastator Alvum/Violator Alvum/Viral Infector Alvum', 8, 20000, 803),
             drone_group('Defeater Alvatis/Enforcer Alvatis', 1, 32000, 801),
             drone_group('Violator Alvum/Viral Infector Alvum/Disintegrator Alvum', 1, 32000, 803),
             drone_group('Bomber Alvum', 1, 32000, 803, required=False)]]),
    ]:
        # Level three uses the reported variant that requires both objective groups in pocket two.
        missions.append(dict(missionId=mid, level=level, difficulty=500, storyline=False, offerOrder=1,
                             source=f'https://wiki.eveuniversity.org/Rogue_Drone_Harassment_(Level_{level})',
                             sourceRevision=f'oldid={revision}',
                             rooms=[dict(roomId=room_id, entryObjectId=entry_id) for room_id, entry_id in rooms],
                             gates=[dict(fromObjectId=gate_id, destinationRoomId=rooms[i + 1][0], requiresClear=i > 0)
                                    for i, gate_id in enumerate(gate_ids)],
                             waves=[dict(roomId=room_id, groups=groups) for (room_id, _), groups in zip(rooms[1:], rosters)]))

    encounter(1237, 500021, 'The_Roving_Rogue_Drones', 203054,
              [group('Belphegor Apis/Mammon Apis', 4, 55000, enemyFaction=drone_faction),
               group('Infester Alvi', 1, 55000, npc_group=infester_group, enemyFaction=drone_faction)], 59191)

    attack = source(db, 'client/missions', 3060)
    attack_dungeon = source(db, 'client/dungeons', 2022)
    room_id, entry = 14355, 611858
    opening = [
        (611864, 27735, 'Bomber Alvum', 803), (611879, 27975, 'Bomber Alvum', 803),
        (611894, 29490, 'Defeater Alvatis', 801), (611910, 23045, 'Defeater Alvatis', 801),
    ]
    reinforcements = [
        (611866, 23695, 3677, 'Strain Infester Alvi/Strain Splinter Alvi', 805, 2),
        (611882, 26516, 3687, 'Predator Alvior/Marauder Alvior', 804, 2),
        (611899, 26708, 3727, 'Nuker Alvum', 803, 3),
        (611915, 26814, 3657, 'Striker Alvatis/Enforcer Alvatis', 801, 3),
    ]
    expected_anchors = {anchor: 30914 for anchor, *_ in opening}
    expected_anchors.update({anchor: grouping for anchor, _, grouping, *_ in reinforcements})
    native_rooms = attack_dungeon['rooms']
    native_objects = native_rooms.get(str(room_id), {}).get('objects', {})
    actual_anchors = {o['objectID']: [(entity['npcGroupingID'], entity['triggerSpawn']) for entity in o['entities'].values()]
                      for o in native_objects.values() if o.get('entities')}
    if (attack['contentTemplate'] != 'agent.missionTemplatizedContent_BasicKillMission'
            or attack['killMission'] != dict(dungeonID=2022, objectiveQuantity=0)
            or attack_dungeon['difficulty'] != 4 or attack_dungeon['factionID'] != 500021
            or attack_dungeon['entryObjectID'] != entry or set(native_rooms) != {str(room_id)} or attack_dungeon.get('connections')
            or actual_anchors != {anchor: [(grouping, 1)] for anchor, grouping in expected_anchors.items()}):
        raise ValueError('Unreviewed Attack of the Drones topology or trigger anchors')
    # Arrival starts the four triggers because the reports do not quantify the opening delay.
    # The source-slot order is Eden's fixed association for the reported variable waves.
    encounter(3060, 500021, 'Attack_of_the_Drones', 223905,
              [drone_group(name, 1, distance, npc_group, anchorObjectId=anchor) for anchor, distance, name, npc_group in opening],
              deadspace=False)
    missions[-1]['sourceRevision'] += '; EVE-Survival AttackoftheDrones4 2021-12-04 11:50 UTC'
    missions[-1]['rooms'] = [dict(roomId=room_id, entryObjectId=entry)]
    for slot, (anchor, distance, _, name, npc_group, battleships) in enumerate(reinforcements):
        missions[-1]['waves'].append(dict(
            trigger='NpcDestroyed', deathTrigger=dict(sourceWave=0, npcTypeId=0, sourceSlot=slot, killCount=1),
            groups=[drone_group(name, 3, distance, npc_group, anchorObjectId=anchor),
                    drone_group('Supreme Alvus Parasite/Alvus Ruler', battleships, distance, 802, anchorObjectId=anchor)]))

    encounter(1214, 500021, 'The_Drone_Infestation_(Level_1)', 230772,
              [group('Belphegor Apis/Mammon Apis', 2, 30000, required=False, enemyFaction=drone_faction),
               group('Infester Alvi', 1, 30000, npc_group=infester_group, required=False, enemyFaction=drone_faction),
               group('Belphegor Apis/Mammon Apis', 2, 45000, required=False, enemyFaction=drone_faction),
               group('Infester Alvi', 1, 45000, npc_group=infester_group, required=False, enemyFaction=drone_faction),
               group('Drone Point Defense Battery', 1, 45000, required=False, enemyFaction=drone_faction)],
              582811, structure_type=18012)

    seek = [
        (931, 500011, 'Angel_Cartel', 1, 191907, 758908,
         [('Gistii Hijacker', 6, 55000, True), ('Gistii Hijacker', 6, 95000, False)]),
        (926, 500011, 'Angel_Cartel', 2, 191908, 758919,
         [('Gistii Ambusher/Gistii Raider', 4, 30000, False), ('Gistior Shatterer/Gistior Defacer', 1, 30000, False),
          ('Gistii Hijacker/Gistii Rogue', 5, 67000, True), ('Gistum Depredator/Gistum Predator', 1, 67000, True)]),
        (928, 500012, 'Blood_Raiders', 1, 191910, 758933,
         [('Corpii Follower', 5, 35000, True), ('Corpii Follower', 4, 70000, False)]),
        (922, 500010, 'Guristas_Pirates', 1, 191913, 776444,
         [('Pithi Arrogator', 3, 20000, True), ('Pithi Arrogator', 3, 40000, True)]),
        (923, 500010, 'Guristas_Pirates', 2, 191914, 758905,
         [('Pithi Wrecker/Pithi Plunderer', 4, 30000, True), ('Pithum Ascriber/Pithum Silencer', 1, 30000, True)]),
        (925, 500019, "Sansha's_Nation", 1, 219387, 758948,
         [('Centii Servant', 4, 35000, True), ('Centii Servant', 5, 65000, False)]),
        (932, 500019, "Sansha's_Nation", 2, 191917, 758955,
         [('Centii Butcher/Centii Manslayer', 4, 20000, False), ('Centii Ravener/Centii Scavenger', 3, 50000, True),
          ('Centum Ravager/Centum Ravisher', 1, 50000, True)]),
        (935, 500020, 'Serpentis', 2, 191920, 758969,
         [('Coreli Guard/Coreli Safeguard', 4, 25000, False),
          ('Coreli Guard/Coreli Safeguard/Coreli Protector/Coreli Defender', 4, 75000, True)]),
        (924, 500010, 'Guristas_Pirates', 3, 218636, 758889,
         [('Pithi Wrecker/Pithi Plunderer', 4, 50000, False),
          ('Pithum Mortifier/Pithum Inferno', 2, 50000, False),
          ('Pithi Plunderer/Pithi Wrecker', 4, 110000, True), ('Pithatis Assaulter', 1, 110000, True)]),
        (927, 500011, 'Angel_Cartel', 3, 201875, 758924,
         [('Angel Viper/Angel Webifier', 1, 25000, True), ('Gistior Defacer/Gistior Haunter', 2, 25000, True),
          ('Gistum Liquidator/Gistum Marauder', 1, 25000, True),
          ('Gistii Ambusher/Gistii Raider', 4, 55000, True), ('Gistatis Primus', 1, 55000, True)]),
        (930, 500012, 'Blood_Raiders', 3, 211495, 758998,
         [('Blood Disciple', 1, 40000, False), ('Corpior Devoter/Corpior Templar', 4, 40000, False),
          ('Corpum Dark Priest', 1, 40000, False), ('Corpii Engraver/Corpii Reaver', 3, 50000, True),
          ('Corpatis Fanatic', 1, 50000, True)]),
        # The report's optional post-completion Chief Guard has no timing/count contract.
        # Admit its verified initial objective, without inventing that later spawn.
        (936, 500020, 'Serpentis', 3, 193399, 758984,
         [('Guardian Veteran', 2, UNREPORTED_GROUP_RANGE, True),
          ('Corelum Chief Safeguard', 4, UNREPORTED_GROUP_RANGE, True),
          ('Corelatis Squad Leader', 1, UNREPORTED_GROUP_RANGE, True)]),
    ]
    for mid, faction, variant, level, revision, entry, roster in seek:
        encounter(mid, faction, f'Seek_and_Destroy_({variant})_(Level_{level})', revision,
                  [group(names, count, distance, required=required) for names, count, distance, required in roster], entry)

    # Independently bind the report facts to the pinned catalog. The evejs packs
    # select these reports but label their generic kill-all completion provisional.
    # These variants have no reported reinforcement triggers; other variants stay blocked.
    for mid, entry in [(1180, 55664), (1181, 55688)]:
        encounter(mid, 500011, 'Avenge_a_Fallen_Comrade_(Angel_Cartel)_(Level_1)', 209636,
                  [group('Gistii Hijacker', 2, 2000, required=False),
                   group('Gistii Hijacker/Gistii Rogue', 3, 50000, required=False),
                   group('Gistii Raider/Gistii Ambusher', 1, 60000, required=False),
                   group('Gistii Hijacker', 8, 60000, required=False)], entry, habitat=True)
    encounter(1177, 500010, 'Avenge_a_Fallen_Comrade_(Guristas_Pirates)_(Level_2)', 203235,
              [group('Pithi Arrogator/Pithi Imputor', 4, 10000, required=False),
               group('Pithi Infiltrator/Pithi Invader', 5, 40000, required=False),
               group('Pithior Nihilist', 1, 40000, required=False),
               group('Pithi Infiltrator/Pithi Invader', 3, 40000, required=False),
               group('Pithum Silencer', 1, 40000, required=False),
               group('Pithi Despoiler/Pithi Saboteur', 5, 60000, required=False)], 595380, habitat=True)
    encounter(1179, 500020, 'Avenge_a_Fallen_Comrade_(Serpentis)_(Level_2)', 193385,
              [group('Coreli Safeguard', 2, 2000, required=False),
               group('Coreli Initiate', 4, 40000, required=False),
               group('Corelior Soldier', 1, 40000, required=False),
               group('Coreli Agent/Coreli Spy', 3, 50000, required=False),
               group('Corelum Chief Patroller', 1, 50000, required=False),
               group('Coreli Watchman/Coreli Patroller', 7, 25000, required=False)], 55616, habitat=True)
    encounter(1200, 500006, 'Avenge_a_Fallen_Comrade_(DED)_(Level_1)', 191580,
              [group('DED Soldier 3rd Class', 6, 25000)], 56845)
    encounter(1201, 500006, 'Avenge_a_Fallen_Comrade_(DED)_(Level_2)', 191581,
              [group('DED Soldier 1st Class/DED Soldier 3rd Class', 7, 45000, required=False),
               group('DED Special Ops Piranha', 4, 55000, required=False),
               group('DED Soldier 2nd Class', 4, 55000, required=False),
               group('DED Officer 1st Class', 1, 55000, required=False)], 57908, habitat=True)

    # Retribution completes on the outpost alone. The evejs Guristas kill-all
    # objective is provisional; the University's explicit blitz takes precedence.
    # Outpost type IDs below are build-3662168 mission objects (group 319).
    encounter(1188, 500011, 'Retribution_(Angel_Cartel)', 201368,
              [group('Gistii Nomad/Gistii Ruffian', 2, 30000, required=False),
               group('Gistum Breaker/Gistum Defeater', 2, 30000, required=False),
               group('Gistum Centurion/Gistum Phalanx', 3, 45000, required=False),
               group('Gistii Hijacker/Gistii Rogue', 6, 50000, required=False),
               group('Gistum Depredator/Gistum Predator', 3, 50000, required=False),
               group('Angel Viper/Angel Webifier', 3, 75000, required=False),
               group('Gistatis Legionnaire/Gistatis Primus', 1, 75000, required=False)],
              60787, structure_type=16859)
    encounter(1187, 500010, 'Retribution_(Guristas_Pirates)', 218717,
              [group('Pithum Killer/Pithum Murderer', 4, 30000, required=False),
               group('Pithum Ascriber/Pithum Silencer', 5, 40000, required=False),
               group('Pithum Inferno/Pithum Mortifier', 3, 40000, required=False),
               group('Guristas Kyoukan/Guristas Webifier', 3, 75000, required=False),
               group('Pithatis Enforcer', 1, 75000, required=False)],
              60741, structure_type=17382)
    encounter(1190, 500020, 'Retribution_(Serpentis)', 207699,
              [group('Coreli Guard/Coreli Safeguard', 2, 33000, required=False),
               group('Corelum Chief Defender/Corelum Chief Protector', 2, 33000, required=False),
               group('Guardian Veteran', 2, 40000, required=False),
               group('Corelum Chief Scout/Corelum Chief Spy', 2, 40000, required=False),
               group('Coreli Patroller/Coreli Watchman', 8, 51000, required=False),
               group('Coreli Protector/Coreli Defender', 3, 77000, required=False),
               group('Guardian Veteran', 1, 77000, required=False),
               group('Corelatis Squad Leader/Corelatis Wing Leader', 1, 77000, required=False)],
              56324, structure_type=16855)
    # The report omits the possessive apostrophe. Bind the actual elite types,
    # not evejs's provisional Centii Butcher substitute for the same aliases.
    encounter(1186, 500019, "Retribution_(Sansha's_Nation)", 191886,
              [group('Centii Plague/Centii Enslaver', 2, 35000, required=False),
               group('Centum Slaughterer/Centum Execrator', 2, 35000, required=False),
               group('Centii Butcher/Centii Manslayer', 1, 45000, required=False),
               group("Sansha's Berserker/Sansha's Demon", 2, 45000, required=False),
               group('Centum Execrator/Centum Slaughterer', 1, 45000, required=False),
               group('Centii Butcher/Centii Manslayer', 1, 45000, required=False),
               group('Centum Torturer/Centum Mutilator', 2, 45000, required=False),
               group('Centii Butcher/Centii Manslayer', 4, 75000, required=False),
               group('Centum Fiend/Centum Hellhound', 2, 75000, required=False)],
              593785, structure_type=17381)

    missions.extend(courier_chain_definitions(db))
    missions.extend(trade_definitions(db))
    missions.extend(data_center_definitions(db))
    missions.extend(drone_gas_mining_definitions(db, group))
    missions.extend(war_situation_definitions(db, group))
    missions.extend(cargo_delivery_definitions(db, group))
    missions.extend(smuggler_interception_definitions(db, group, source))
    missions.extend(unauthorized_military_presence_definitions(db, group, source))
    admitted = {m['missionId'] for m in missions}
    encounters = {tuple(sorted(source(db, 'client/missions', m['missionId'])['killMission'].items())): m
                  for m in missions if m['waves'] and not m.get('mining') and not m.get('chain')}
    audit = []
    hulls = ship_types(db)
    militia = militia_mission_ids()
    career = career_mission_ids()
    epic = epic_mission_ids()
    for key, raw in db.execute("SELECT Key,Data FROM SourceRecord WHERE Dataset='client/missions' ORDER BY CAST(Key AS INTEGER)"):
        mid, data = int(key), json.loads(raw)
        sde = source(db, 'sde/missions', mid)
        name = sde.get('name', {}).get('en', str(mid))
        template = data['contentTemplate'].rsplit('_', 1)[-1]
        special_agent = special_agent_mission(mid, data, hulls)
        if mid in militia:
            if template != 'BasicKillMission' or not data.get('killMission', {}).get('dungeonID'):
                raise ValueError(f'Militia binding {mid} needs a catalog encounter')
            special_agent = 'Existing faction warfare mission binding'
        if mid in career:
            special_agent = 'Pinned career agent chain stage'
        if mid in epic:
            special_agent = 'Pinned epic arc graph stage'
        if mid in KNOWN_BLOCKERS:
            reason = KNOWN_BLOCKERS[mid]
        elif mid in admitted:
            reason = None
        elif special_agent:
            reason = None
        elif template == 'HeraldryMission':
            reason = 'Requires evidence for Paragon ammunition, singleton or standing rewards'
        elif template == 'BasicMiningMission':
            if mid in MINING_MISSIONS:
                missions.append(mining_definition(db, mid, data))
                reason = None
            elif mid in MINING_PIRATE_VARIANTS:
                missions.append(mining_variant_definition(db, mid, data, name))
                reason = None
            else:
                reason = 'Requires verified mining scripts, chain progression or a distinct pocket'
        elif 'CourierMission' in template:
            cargo = data.get('courierMission', {})
            item = source(db, 'client/types', cargo.get('objectiveTypeID', 0)) or {}
            volume = item.get('volume', 0) * cargo.get('objectiveQuantity', 0)
            reason = delivery_rejection(data, name, volume)
            if reason is None:
                level = 1 if volume <= 320 else 2 if volume <= 1000 else 3 if volume <= 5000 else 4
                missions.append(dict(missionId=mid, level=level, difficulty=500,
                                     storyline=template == 'GenericStorylineCourierMission', offerOrder=1,
                                     source='build-3662168 client/missions; Eden delivery volume-band policy',
                                     sourceRevision='3662168', waves=[]))
        elif template == 'BasicKillMission':
            dungeon = source(db, 'client/dungeons', data.get('killMission', {}).get('dungeonID', 0)) or {}
            equivalent = encounters.get(tuple(sorted(data.get('killMission', {}).items())))
            special = any(data.get(k) for k in ('nodeGraphID', 'clientObjectives', 'contentTags', 'initialAgentGiftTypeID'))
            chain = re.search(r'\b\d+\s+of\s+\d+\b', name, re.IGNORECASE) or any('nextmission' in k for k in data.get('messages', {}))
            if equivalent and not special and not chain:
                definition = copy.deepcopy(equivalent)
                definition.update(missionId=mid, offerOrder=1)
                missions.append(definition)
                reason = None
            else:
                reason = ('Requires level-five encounter policy' if dungeon.get('difficulty') == 5
                          else 'Requires complete mission-chain bindings or additional part mechanics' if chain
                          else 'Requires authored scripts or initial gifts' if special
                          else 'Requires verified NPC roster and objective scripts')
        elif template.endswith('TradeMission'):
            reason = 'Requires verified trade content or another agent lifecycle'
        else:
            reason = 'Requires another mission or agent lifecycle'
        audit.append(dict(missionId=mid, name=name, template=template, status='blocked' if reason else 'admitted',
                          reason=reason or special_agent or ('Reviewed pirate mining variant' if mid in MINING_PIRATE_VARIANTS
                                            else 'Reviewed mining encounter' if mid in DRONE_GAS_MINING_MISSIONS
                                            else 'Catalog mining deposits' if template == 'BasicMiningMission'
                                            else 'Catalog cargo or reviewed encounter')))
    return audit


def write_audit(path, audit):
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open('w', encoding='utf-8', newline='') as stream:
        writer = csv.DictWriter(stream, fieldnames=['missionId', 'name', 'template', 'status', 'reason'], lineterminator='\n')
        writer.writeheader()
        writer.writerows(audit)
    print('Mission audit:', dict(Counter(row['status'] for row in audit)))
