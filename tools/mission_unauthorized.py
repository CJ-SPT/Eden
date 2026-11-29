from math import dist


def unauthorized_military_presence_definitions(db, group, source):
    definitions = []
    marines = 3810
    militants = 25373
    quantity = 10

    def on_arrival_delay(seconds):
        return dict(trigger='RoomArrivalDelay', delayTicks=seconds * 10_000_000)

    def on_death(source_wave, trigger_name):
        trigger_type, = group(trigger_name, 1, 0)['types']
        return dict(trigger='NpcDestroyed', deathTrigger=dict(sourceWave=source_wave, npcTypeId=trigger_type))

    def coordinates(obj):
        return tuple(obj['position'][axis] for axis in 'xyz')

    def encounter(mid, dungeon_id, level, faction, cargo, transport, rooms, gates, waves, citation):
        mission = source(db, 'client/missions', mid) or {}
        sde = source(db, 'sde/missions', mid) or {}
        if (sde.get('name', {}).get('en') != 'Unauthorized Military Presence'
                or mission.get('contentTemplate') != 'agent.missionTemplatizedContent_BasicKillMission'
                or mission.get('killMission') != dict(dungeonID=dungeon_id, objectiveTypeID=cargo, objectiveQuantity=quantity)
                or any(key in mission for key in ('nodeGraphID', 'clientObjectives', 'contentTags', 'initialAgentGiftTypeID'))
                or any('nextmission' in key for key in mission.get('messages', {}))):
            raise ValueError(f'Unreviewed Unauthorized Military Presence cargo or progression for mission {mid}')
        dungeon = source(db, 'client/dungeons', dungeon_id) or {}
        native_rooms = dungeon.get('rooms', {})
        if (dungeon.get('difficulty') != level or dungeon.get('factionID') != faction
                or dungeon.get('entryObjectID') != rooms[0][1] or set(native_rooms) != {str(room) for room, _ in rooms}
                or dungeon.get('connections') != [dict(fromObjectID=gate) for gate, _ in gates]):
            raise ValueError(f'Unreviewed Unauthorized Military Presence topology for mission {mid}')
        room_objects = {room: {o['objectID']: o for o in native_rooms[str(room)]['objects'].values()} for room, _ in rooms}
        entries = {}
        beacon_type, gate_type = 10124, 17831
        for index, (room, entry) in enumerate(rooms):
            objects = room_objects[room]
            expected_gates = [gates[index][0]] if index < len(gates) else []
            if (objects.get(entry, {}).get('typeID') != beacon_type or not objects[entry].get('position')
                    or [oid for oid, obj in objects.items() if obj['typeID'] == gate_type] != expected_gates):
                raise ValueError(f'Invalid Unauthorized Military Presence room {room} for mission {mid}')
            entries[room] = coordinates(objects[entry])

        timed_rooms = {room for room, cue, _ in waves if cue and cue['trigger'] == 'RoomArrivalDelay'}
        authored_waves = []
        for room, cue, roster in waves:
            groups = []
            for anchor, count, names, required in roster:
                obj = room_objects[room].get(anchor, {})
                entities = obj.get('entities')
                if (not obj.get('position') or not entities
                        or timed_rooms and any(e.get('triggerSpawn') != int(room in timed_rooms) for e in entities.values())):
                    raise ValueError(f'Unreviewed Unauthorized Military Presence anchor {anchor} for mission {mid}')
                spawn = group(names, count, round(dist(entries[room], coordinates(obj))), required=required, anchorObjectId=anchor)
                if spawn['types'] == [transport]:
                    spawn.update(lootTypeId=cargo, lootQuantity=quantity)
                groups.append(spawn)
            authored_waves.append(dict(roomId=room, groups=groups, **(cue or {})))

        cargo_groups = [spawn for wave in authored_waves for spawn in wave['groups'] if spawn.get('lootTypeId')]
        if len(cargo_groups) != 1 or not cargo_groups[0]['required']:
            raise ValueError(f'Unauthorized Military Presence mission {mid} needs one required transport cohort')
        title, revision = citation
        definitions.append(dict(
            missionId=mid, level=level, difficulty=500, storyline=False, deadspace=True, offerOrder=1,
            source='https://wiki.eveuniversity.org/Unauthorized_Military_Presence_' + title, sourceRevision=revision,
            rooms=[dict(roomId=room, entryObjectId=entry) for room, entry in rooms],
            gates=[dict(fromObjectId=gate, destinationRoomId=rooms[index + 1][0], requiresClear=clear)
                   for index, (gate, clear) in enumerate(gates)],
            waves=authored_waves,
        ))

    gallente = (500004, 'Gallente_Federation')
    angel = (500011, 'Angel_Cartel')
    blood = (500012, 'Blood_Raiders')
    # Bind the native rooms in traversal order. The raw dungeon room map for the
    # Gallente level-one pocket orders "Room 2" before "Room 1".
    sites = [
        (2392, 945, 1, gallente, marines, 230472, '1ga',
         [(14843, 645565), (14845, 645668), (14844, 645567)], [645566, 645669]),
        (2396, 873, 2, angel, militants, 231149, '2an',
         [(14974, 651561), (14975, 651562)], [651560]),
        (2397, 939, 2, blood, militants, 230474, '2br',
         [(15060, 654595), (15061, 654596)], [654594]),
        (2402, 902, 4, blood, militants, 230477, '4br',
         [(14980, 652083), (14981, 652140)], [652084]),
        (2404, 960, 4, gallente, marines, 198221, '4ga',
         [(14984, 652251), (14985, 652269)], [652252]),
    ]
    gallente_frigates = 'Federation Hastile/Federation Clavis'
    blood_near = 'Corpii Herald/Corpii Upholder/Corpii Seeker/Corpii Collector'
    blood_far = 'Corpii Seeker/Corpii Collector/Corpii Raider/Corpii Diviner'
    blood_destroyers = 'Corpior Templar/Corpior Devoter'
    blood_battlecruisers = 'Corpatis Bishop/Corpatis Seer'
    blood_frigates = 'Corpii Reaver/Corpii Engraver'
    gallente_elite_frigates = 'Federation Praktor Harpago/Federation Praktor Belos'
    gallente_cruisers = 'Federation Praktor Ouragos/Federation Praktor Optioon'
    gallente_battlecruisers = 'Federation Pezos/Federation Praeco'
    transports = {2392: 16160, 2396: 16165, 2397: 16166, 2402: 16166, 2404: 16160}
    # Each wave specifies the room, optional trigger and
    # (native anchor, count, report alternatives, required for completion).
    rosters = {
        2392: [
            (14845, None, [(645761, 6, gallente_frigates, True), (645669, 6, gallente_frigates, True)]),
            (14844, None, [(645665, 6, gallente_frigates, True),
                        (645661, 6, gallente_frigates + '/Federation Kontos', True),
                        (645661, 1, 'Gallente Personnel Transport', True)]),
        ],
        2396: [
            # The dated pilot report gives one exact roster. The current
            # UniWiki observes the convoy delay and limits the required kills
            # to its escorts and the transport.
            (14975, None, [(651680, 4, 'Gistii Ambusher/Gistii Raider', False),
                        (651680, 2, 'Gistior Defiler/Gistior Haunter', False),
                        (651709, 6, 'Gistior Defacer/Gistior Haunter', False)]),
            (14975, on_arrival_delay(20), [(651655, 6, 'Gistii Ruffian/Gistii Nomad/Gistii Ambusher/Gistii Raider', True),
                         (651655, 1, 'Angel Cartel Personnel Transport', True)]),
        ],
        2397: [
            (15061, None, [(654653, 6, blood_near, False), (654684, 6, blood_near, False),
                        (654683, 6, blood_far, True), (654683, 1, 'Blood Raider Personnel Transport', True)]),
        ],
        2402: [
            (14980, None, [(652084, 2, blood_destroyers, False), (652084, 3, 'Corpum Arch Sage/Corpum Arch Priest', False),
                        (652090, 2, blood_battlecruisers, False)]),
            (14981, None, [(652194, 3, blood_frigates, False), (652194, 2, 'Elder Corpii Seeker/Elder Corpii Collector', False),
                        (652194, 3, 'Corpum Dark Priest/Corpum Shadow Sage', False), (652194, 3, blood_battlecruisers, False),
                        (652194, 4, 'Corpus Archon/Corpus Oracle/Corpus Prophet', False)]),
            # Reports describe the later groups arriving within a few seconds
            # and give only the aggregate Holy Dome roster. Keep the whole
            # optional group at the Dome and stage the convoy after 5 seconds.
            (14981, on_arrival_delay(5), [(652191, 3, blood_frigates, True), (652191, 2, blood_destroyers, True),
                        (652191, 3, 'Corpum Shadow Sage', True), (652191, 2, 'Corpus Apostle/Corpus Archon/Corpus Oracle', True),
                        (652191, 1, 'Blood Raider Personnel Transport', True)]),
        ],
        2404: [
            (14984, None, [(652252, 2, 'Federation Arcus', False), (652252, 3, gallente_cruisers, False),
                        (652268, 2, gallente_battlecruisers, False)]),
            (14985, None, [(652315, 2, gallente_elite_frigates, False), (652315, 3, gallente_cruisers, False),
                        (652315, 3, gallente_battlecruisers, False),
                        (652282, 1, 'Federation Libertus', False), (652282, 2, 'Elite Federation Phalarica', False),
                        (652282, 8, 'Federation Misthios/Federation Hastatus/' + gallente_cruisers, False),
                        (652282, 4, 'Federation Triarius/Federation Xenan', False),
                        (652279, 3, gallente_elite_frigates, True), (652279, 1, 'Federation Pelekus', True),
                        (652279, 6, 'Federation Nauclarius/Federation Praktor Legionarius/Federation Praktor Centurion/'
                                   'Federation Praktor Hippeus', True),
                        # The pinned Arcus is a destroyer. The report transposes
                        # the letters of the battleship Covinus.
                        (652279, 1, 'Federation Arcus', True), (652279, 1, 'Federation Covinus', True),
                        (652279, 1, 'Gallente Personnel Transport', True)]),
        ],
    }

    for mid, dungeon, level, (faction, title), cargo, revision, suffix, rooms, gates in sites:
        encounter(mid, dungeon, level, faction, cargo, transports[mid], rooms, [(gate, False) for gate in gates], rosters[mid],
                  (f'({title})_(Level_{level})', f'oldid={revision}; EVE-Survival UnauthorizedMilitaryPresence{suffix}; build-3662168'))

    encounter(2389, 943, 1, 500010, militants, 16169,
              [(14879, 647162), (14881, 647318), (14880, 647164)], [(647163, False), (647319, False)], [
        (14881, None, [
            (647411, 3, 'Pithi Arrogator', False),
            (647411, 1, 'Pithi Imputor', False),
            (647411, 1, 'Pithi Invader', False),
        ]),
        (14881, on_death(0, 'Pithi Invader'), [
            (647319, 4, 'Pithi Arrogator', False),
            (647319, 2, 'Pithi Imputor', False),
        ]),
        (14880, None, [
            (647223, 1, 'Pithi Despoiler', False),
            (647223, 1, 'Pithi Saboteur', False),
        ]),
        (14880, on_death(2, 'Pithi Saboteur'), [
            (647317, 2, 'Pithi Imputor', False),
            (647317, 2, 'Pithi Arrogator', False),
            (647317, 1, 'Pithi Infiltrator', False),
            (647317, 1, 'Pithi Invader', False),
            (647317, 1, 'Guristas Personnel Transport', True),
        ]),
    ], ('(Guristas_Pirates)_(Level_1)', 'oldid=192175; EVE-Survival 2012-07-14 roster and 2018-07-27 transport blitz'))

    ammatar_frigates = 'Ammatar Navy Scout/Ammatar Navy Inquisitor/Ammatar Navy Soldier'
    encounter(2395, 940, 2, 500007, marines, 16164,
              [(14978, 651944), (14979, 651945)], [(651943, False)], [
        (14979, None, [
            (652060, 6, ammatar_frigates, False),
            (652082, 6, ammatar_frigates, False),
            (652038, 6, ammatar_frigates, True),
            (652038, 1, 'Ammatar Personnel Transport', True),
        ]),
    ], ('(Ammatar_Mandate)_(Level_2)', 'oldid=230469; build-3662168 Marines objective and native briefing'))

    serpentis_frigates = 'Coreli Patroller/Coreli Watchman'
    encounter(2399, 953, 3, 500020, militants, 16168,
              [(15048, 654043), (15049, 654044)], [(654042, False)], [
        (15048, None, [
            (654042, 4, serpentis_frigates, False),
        ]),
        (15049, None, [
            (654251, 4, serpentis_frigates, False),
            (654251, 4, 'Corelum Chief Guard/Corelum Chief Safeguard/Corelum Chief Scout/Corelum Chief Spy', False),
            (654225, 5, serpentis_frigates, False),
            (654225, 4, 'Corelum Chief Defender/Corelum Chief Patroller/Corelum Chief Protector/Corelum Chief Watchman', False),
            (654225, 1, 'Serpentis Personnel Transport', True),
            (654224, 5, serpentis_frigates, False),
            (654224, 4, 'Corelum Chief Guard/Corelum Chief Scout/Corelum Chief Spy', False),
        ]),
    ], ('(Serpentis)', 'oldid=231945; EVE-Survival UnauthorizedMilitaryPresence3se 2021-11-08'))

    encounter(2403, 961, 4, 500011, militants, 16165,
              [(15052, 654472), (15053, 654490)], [(654473, True)], [
        (15052, None, [
            (654473, 2, 'Gistior Defiler/Gistior Haunter', True),
            (654473, 2, 'Gistatis Primus/Gistatis Legionnaire', True),
            (654489, 3, 'Gistum Liquidator/Gistum Marauder', True),
        ]),
        (15053, None, [
            (654503, 2, 'Gistii Nomad', False),
            (654503, 1, 'Arch Gistii Impaler/Arch Gistii Hunter', False),
            (654503, 6, 'Gistum Crusher', False),
            (654503, 1, 'Gistatis Legionnaire', False),
            (654503, 4, 'Gist Commander/Gist General', False),
            (654506, 2, 'Gistii Nomad', False),
            (654506, 3, 'Gistum Smasher', False),
            (654506, 2, 'Gistatis Primus/Gistatis Legionnaire', False),
            (654500, 3, 'Gistii Hunter', True),
            (654500, 6, 'Gistum Phalanx/Gistum Breaker/Gistum Defeater', True),
            (654500, 2, 'Gist Warlord/Gist War General', True),
            (654500, 1, 'Angel Cartel Personnel Transport', True),
        ]),
    ], ('(Angel_Cartel)_(Level_4)', 'oldid=230471; EVE-Survival UnauthorizedMilitaryPresence4an'))

    encounter(2405, 959, 4, 500001, marines, 16162,
              [(14982, 652201), (14983, 652219)], [(652202, False)], [
        (14982, None, [
            (652218, 2, 'State Wakizashi', False),
            (652218, 2, 'State Daito', False),
            (652218, 1, 'State Shuriken', False),
            (652202, 1, 'State Shukuro Chugen', False),
            (652202, 1, 'State Kissaki', False),
            (652202, 1, 'State Daito', False),
            (652202, 2, 'State Shuriken', False),
            (652202, 1, 'State Tsuba', False),
        ]),
        (14983, None, [
            (652232, 1, 'Taibu State Wakizashi', False),
            (652232, 2, 'State Shukuro Ashigaru', False),
            (652232, 2, 'State Ashigaru', False),
            (652232, 2, 'State Fudai', False),
            (652232, 4, 'State Shuriken', False),
            (652232, 2, 'State Tenkyu', False),
            (652232, 1, 'Taibu State Katana', False),
            (652233, 1, 'State Shukuro Shuriken', False),
            (652233, 5, 'State Shuriken', False),
            (652233, 1, 'State Shukuro Shinai', False),
            (652233, 4, 'State Shukuro Ashigaru', False),
            (652233, 1, 'State Ronin', False),
            (652233, 1, 'State Shukuro Chugen', False),
            (652229, 2, 'State Kissaki', True),
            (652229, 1, 'State Tsuba', True),
            (652229, 2, 'State Buke', True),
            (652229, 2, 'State Shukuro Shuriken', True),
            (652229, 1, 'State Shukuro Shinai', True),
            (652229, 1, 'State Shukuro Buke', True),
            (652229, 1, 'State Shukuro Ashura', True),
            (652229, 2, 'State Chugen', True),
            (652229, 1, 'State Yojimbo', True),
            (652229, 2, 'Caldari Personnel Transport', True),
        ]),
    ], ('(Caldari)', 'oldid=198472; EVE-Survival 2022-06-05 group rule and militarypresence4ca-2.jpg transport cohort'))

    return definitions
