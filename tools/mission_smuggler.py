"""Reviewed Smuggler Interception layouts and convoy objectives."""

from math import dist


def smuggler_interception_definitions(db, group, source):
    serpentis = (500020, 'Serpentis')
    blood = (500012, 'Blood_Raiders')
    angel = (500011, 'Angel_Cartel')
    guristas = (500010, 'Guristas_Pirates')
    cargo, quantity = 25373, 10
    # The level-three Serpentis connection rows both carry the same ship filter.
    serpentis_gate_ships = 451
    # ID, dungeon, level, faction, report revisions, room entries, and gates.
    # A gate tuple identifies the native object and whether the source requires a clear.
    sites = [
        (2541, 969, 1, serpentis, 231155, '1se', [(15299, 669470), (15300, 669472)], [(669471, False)]),
        (2543, 973, 3, serpentis, 212819, '3se', [(10628, 332250), (10629, 332252), (10630, 332310)],
         [(332802, False), (332803, False)]),
        (2544, 975, 4, angel, 213658, '4an', [(14957, 650814), (14958, 650816), (14959, 650838)],
         [(650815, False), (921342, True)]),
        (2545, 968, 1, blood, 191940, '1br', [(15040, 653808), (15041, 653810)], [(653809, False)]),
        (2547, 972, 3, guristas, 214690, '3gu', [(18407, 810748), (18408, 810750), (18409, 810808)],
         [(810749, False), (810751, True)]),
        (2548, 974, 4, blood, 216684, '4br', [(14927, 649743), (14928, 649745), (14929, 649767)],
         [(649744, False), (921343, True)]),
    ]
    serpentis_transport = 'Serpentis Personnel Transport'
    angel_transport = 'Angel Cartel Personnel Transport'
    blood_transport = 'Blood Raider Personnel Transport'
    guristas_transport = 'Guristas Personnel Transport'
    carriers = {2541: 16168, 2543: 16168, 2544: 16165, 2545: 16166, 2547: 16169, 2548: 16166}
    serpentis_destroyers = 'Corelior Infantry/Corelior Soldier'
    serpentis_frigates = 'Coreli Spy/Coreli Agent/Coreli Guard/Coreli Safeguard'
    serpentis_cruisers = 'Corelum Chief Defender/Corelum Chief Protector'
    angel_frigates = 'Gistii Ambusher/Gistii Raider'
    angel_battlecruisers = 'Gistatis Tribunus/Gistatis Praefectus'
    angel_battleships = 'Gist Commander/Gist General/Gist War General'
    blood_light_frigates = 'Corpii Herald/Corpii Upholder'
    blood_frigates = 'Corpii Diviner/Corpii Raider/Corpii Herald'
    blood_cruisers = 'Corpum Arch Sage/Corpum Arch Priest'
    blood_elite_cruisers = 'Corpum Revenant/Corpum Arch Templar'
    blood_battleships = 'Corpus Prophet/Corpus Archon'
    guristas_frigates = 'Pithi Infiltrator/Pithi Invader/Pithi Wrecker/Pithi Plunderer'
    guristas_cruisers = 'Pithum Killer/Pithum Murderer'

    # Roster rows bind (anchor, count, eligible hull names, required).
    rosters = {
        2541: [
            (15300, [(669482, 3, serpentis_destroyers + '/Corelior Trooper', True), (669482, 2, serpentis_transport, True)]),
            (15300, [(669473, 2, 'Coreli Spy', False), (669473, 2, 'Coreli Agent', False)]),
            (15300, [(669482, 2, 'Coreli Spy', False), (669482, 2, 'Coreli Agent', False)]),
        ],
        2543: [
            (10629, [(332262, 6, serpentis_frigates, False),
                     (332262, 1, 'Corelum Chief Guard/Corelum Chief Safeguard', False),
                     (332307, 4, 'Coreli Guard/Coreli Safeguard', False), (332307, 2, serpentis_cruisers, False)]),
            # Only the "Corelior" destroyer forms of Infantry and Soldier
            # are present in the pins. The reports abbreviate the hull names.
            (10630, [(332403, 3, serpentis_destroyers, False), (332403, 2, serpentis_cruisers, False),
                     (332315, 5, 'Corelum Chief Watchman/Corelum Chief Patroller', True),
                     (332315, 1, 'Corelatis Platoon Leader/Corelatis Squad Leader', True), (332315, 2, serpentis_transport, True),
                     (332418, 9, serpentis_frigates, False), (332418, 3, serpentis_destroyers, False)]),
        ],
        2544: [
            (14958, [(650818, 2, 'Gistii Ambusher', True), (650818, 2, 'Gistum Liquidator', True),
                     (650818, 1, 'Gistum Marauder', True), (650818, 2, 'Gist Commander', True),
                     (650837, 3, 'Gistum Breaker/Gistum Centurion/Gistum Defeater', True),
                     (650831, 3, 'Gistum Breaker/Gistum Defeater', True), (650831, 2, 'Gistatis Legionnaire', True),
                     (650817, 3, 'Gistum Crusher/Gistum Smasher', True), (650817, 3, angel_battleships, True)]),
            (14959, [(650867, 2, 'Gistii Impaler', False), (650867, 2, 'Arch Gistii Rogue', False),
                     (650867, 2, 'Gistior Defiler', False), (650840, 2, angel_frigates, False),
                     (650840, 2, angel_battlecruisers, False), (650854, 2, 'Gistatis Tribuni', True),
                     (650854, 4, 'Gist Commander/Gist War General', True), (650854, 2, angel_transport, True),
                     (650848, 2, 'Gistatis Praefectus', False), (650848, 4, 'Gist Commander/Gist General', False)]),
        ],
        2545: [
            (15041, [(653820, 4, blood_light_frigates, True), (653820, 1, 'Corpior Converter/Corpior Visionary', True),
                     (653820, 2, blood_transport, True), (653811, 2, 'Corpior Templar/Corpior Converter', False)]),
            (15041, [(653811, 4, blood_light_frigates, False)]),
        ],
        # Use the detailed EVE-Survival trigger sequence. The reports include
        # other possible rosters. Keep one documented branch to make its gate
        # prerequisites and optional final waves reproducible.
        2547: [
            (18408, [(810805, 4, 'Pithi Wrecker/Pithi Plunderer', True), (810760, 6, guristas_frigates, True),
                     (810760, 1, 'Pithum Mortifier', True)]),
            (18408, [(810751, 3, 'Pithum Silencer', True)]),
            (18408, [(810751, 4, guristas_frigates, True), (810751, 2, guristas_cruisers, True)]),
            (18409, [(810813, 2, guristas_transport, True), (810813, 1, 'Pithatis Assaulter', True)]),
            (18409, [(810913, 5, 'Pithum Ascriber/Pithum Silencer/' + guristas_cruisers, True),
                     (810898, 5, guristas_frigates, True)]),
            (18409, [(810898, 1, 'Pithum Mortifier', False), (810898, 1, 'Pithum Inferno', False)]),
            (18409, [(810913, 4, 'Pithum Mortifier/Pithum Inferno/' + guristas_cruisers, False)]),
        ],
        # The detailed Blood Raider report documents a larger roster than the
        # latest Wiki page. Both agree on the locked gate and required convoy.
        2548: [
            (14928, [(649747, 2, blood_frigates, True), (649747, 2, blood_cruisers, True),
                     (649747, 2, blood_battleships, True), (649760, 3, blood_cruisers, True),
                     (649760, 2, 'Corpatis Bishop/Corpatis Seer', True),
                     (649746, 3, blood_elite_cruisers, True), (649746, 3, blood_battleships + '/Corpus Oracle', True),
                     (649766, 3, 'Corpum Priest/Corpum Sage/Corpum Shadow Sage', True)]),
            (14929, [(649792, 8, 'Corpii Upholder/' + blood_frigates, False), (649792, 2, 'Elder Corpii Worshiper', False),
                     (649777, 10, blood_cruisers + '/' + blood_elite_cruisers, False),
                     (649777, 2, blood_battleships, False), (649779, 6, blood_cruisers, True),
                     (649779, 4, blood_battleships + '/Corpus Oracle/Corpus Apostle', True),
                     (649779, 2, blood_transport, True), (649769, 4, blood_light_frigates, False),
                     (649769, 5, 'Corpum Sage', False)]),
        ],
    }

    def coordinates(obj):
        return tuple(obj['position'][axis] for axis in 'xyz')

    definitions = []
    for mission_id, dungeon_id, level, (faction, faction_title), revision, suffix, rooms, gates in sites:
        mission = source(db, 'client/missions', mission_id) or {}
        sde = source(db, 'sde/missions', mission_id) or {}
        if (sde.get('name', {}).get('en') != 'Smuggler Interception'
                or mission.get('contentTemplate') != 'agent.missionTemplatizedContent_BasicKillMission'
                or mission.get('killMission') != dict(dungeonID=dungeon_id, objectiveTypeID=cargo, objectiveQuantity=quantity)
                or any(key in mission for key in ('nodeGraphID', 'clientObjectives', 'contentTags', 'initialAgentGiftTypeID'))
                or any('nextmission' in key for key in mission.get('messages', {}))):
            raise ValueError(f'Unreviewed Smuggler Interception mission {mission_id}')

        dungeon = source(db, 'client/dungeons', dungeon_id) or {}
        raw_rooms = dungeon.get('rooms', {})
        connections = [dict(fromObjectID=gate) for gate, _ in gates]
        if mission_id == 2543:
            for connection in connections:
                connection['allowedShipsList'] = serpentis_gate_ships
        if (dungeon.get('factionID') != faction or dungeon.get('difficulty') != level or dungeon.get('entryObjectID') != rooms[0][1]
                or set(raw_rooms) != {str(room) for room, _ in rooms} or dungeon.get('connections') != connections):
            raise ValueError(f'Unreviewed Smuggler Interception dungeon {dungeon_id}')
        objects = {room: {o['objectID']: o for o in raw_rooms[str(room)]['objects'].values()} for room, _ in rooms}
        entries = dict(rooms)
        for index, (room, entry) in enumerate(rooms):
            by_id = objects[room]
            expected_gate = [gates[index][0]] if index < len(gates) else []
            if (by_id.get(entry, {}).get('typeID') != 10124 or not by_id[entry].get('position')
                    or [oid for oid, obj in by_id.items() if obj.get('typeID') == 17831] != expected_gate):
                raise ValueError(f'Unreviewed Smuggler Interception room {room}')

        waves = []
        carrier_count = 0
        for room, roster in rosters[mission_id]:
            members = []
            arrival = coordinates(objects[room][entries[room]])
            for anchor, count, names, required in roster:
                obj = objects[room].get(anchor, {})
                if not obj.get('position') or not obj.get('entities'):
                    raise ValueError(f'Unreviewed Smuggler Interception spawn anchor {anchor}')
                member = group(names, count, round(dist(arrival, coordinates(obj))), required=required, anchorObjectId=anchor)
                if member['types'] == [carriers[mission_id]]:
                    member.update(lootTypeId=cargo, lootQuantity=quantity)
                    if mission_id in (2541, 2543):
                        member['lootEachMember'] = True
                    carrier_count += count
                members.append(member)
            waves.append(dict(roomId=room, groups=members))
        if carrier_count != 2:
            raise ValueError(f'Smuggler Interception mission {mission_id} needs two cargo carriers')
        if mission_id == 2541:
            transport_group = 1
            # The exact threshold is unreported. Use the 15 km guard range
            # on the adjacent native reinforcement anchor for the approach.
            for wave in waves[1:]:
                wave.update(trigger='NpcApproach', approachTrigger=dict(sourceWave=0, sourceGroup=transport_group, range=15000))
        if mission_id == 2545:
            optional_destroyers = 3
            waves[1].update(trigger='NpcHealthThreshold',
                            healthTrigger=dict(sourceWave=0, npcTypeId=0, sourceGroup=optional_destroyers,
                                               layer='Shield', remainingFraction=1.0))
        if mission_id == 2547:
            def health_wave(target_wave, source_wave, source_group, layer, fraction):
                waves[target_wave].update(trigger='NpcHealthThreshold',
                                          healthTrigger=dict(sourceWave=source_wave, npcTypeId=0, sourceGroup=source_group,
                                                             layer=layer, remainingFraction=fraction))

            health_wave(1, 0, 2, 'Armor', 1.0)  # Pithum Mortifier
            health_wave(2, 1, 0, 'Armor', 1.0)  # Any of the three Pithum Silencers
            health_wave(4, 3, 1, 'Hull', 1.0)  # Pithatis Assaulter
            waves[5].update(trigger='NpcDestroyed', deathTrigger=dict(sourceWave=4, npcTypeId=0, killCount=10))
            health_wave(6, 5, 1, 'Armor', 0.3)  # The single Pithum Inferno

        definitions.append(dict(
            missionId=mission_id, level=level, difficulty=500, storyline=False, deadspace=True, offerOrder=1,
            source=f'https://wiki.eveuniversity.org/Smuggler_Interception_({faction_title})_(Level_{level})',
            sourceRevision=f'oldid={revision}; EVE-Survival SmugglerInterception{suffix}; build-3662168',
            rooms=[dict(roomId=room, entryObjectId=entry) for room, entry in rooms],
            gates=[dict(fromObjectId=gate, destinationRoomId=rooms[index + 1][0], requiresClear=clear)
                   for index, (gate, clear) in enumerate(gates)],
            waves=waves,
        ))
    return definitions
