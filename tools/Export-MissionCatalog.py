"""Bind curated numeric mission facts to the read-only build-3662168 catalog.

Encounter quantities come from the linked EVE-Survival reports. Alternative
names represent alternatives, not additional ships. Offer pools, reward weights
and courier level assignments are explicit Eden policy, not recovered CCP rules.
No gameplay network access or client code execution is involved.
"""
import argparse
import json
import pathlib
import sqlite3
from mission_content import extend, write_audit


def export(catalog, output, audit_output):
    db = sqlite3.connect(catalog.resolve().as_uri() + '?mode=ro', uri=True)

    def group(names, count, distance, npc_group=None, **flags):
        ids = []
        for name in names.split('/'):
            rows = db.execute('SELECT Id FROM ItemType WHERE Name=? AND (? IS NULL OR GroupId=?)',
                              (name, npc_group, npc_group)).fetchall()
            if len(rows) != 1:
                raise ValueError(f'NPC name must resolve unambiguously: {name}: {rows}')
            ids.append(rows[0][0])
        return dict(types=ids, count=count, range=distance, **flags)

    missions = []

    def combat(mid, level, weight, report, revision, waves):
        missions.append(dict(missionId=mid, level=level, difficulty=weight, storyline=False,
                             source=f'https://eve-survival.org/?wakka={report}', sourceRevision=revision,
                             waves=[dict(groups=w) for w in waves]))

    combat(896, 1, 700, 'AngelCartelSpies1', '2017-11-17 14:30 UTC',
           [[group('Gistii Hijacker', 9, 25000)]])
    combat(897, 2, 500, 'AngelCartelSpies2', '2012-07-14 05:27 UTC',
           [[group('Gistii Impaler/Gistii Rogue/Gistii Hijacker/Gistii Raider/Gistii Hunter', 8, 48000)]])
    combat(890, 3, 500, 'AngelCartelSpies3', '2013-04-14 02:15 UTC',
           [[group('Gistior Defacer/Gistior Shatterer', 3, 30000), group('Gistum Smasher/Gistum Crusher', 4, 35000)]])
    combat(892, 4, 500, 'AngelCartelSpies4', '2017-04-12 02:00 UTC',
           [[group('Angel Stasis Tower', 1, 50000, required=False), group('Angel Heavy Missile Battery', 2, 50000, required=False),
             group('Gistatis Praefectus/Gistatis Tribunus', 4, 50000), group('Gist Warlord/Gist Saint/Gist Nephilim', 3, 50000)]])
    combat(920, 1, 0, 'EliminateaPirateNuisance1an', '2012-07-14 06:24 UTC',
           [[group('Gistii Nomad/Gistii Hijacker', 2, 20000)]])
    combat(916, 1, 0, 'EliminateaPirateNuisance1gu', '2017-11-17 13:40 UTC',
           [[group('Pithi Arrogator', 1, 45000), group('Pithi Imputor', 1, 45000)]])
    def guristas_blockade_level_one(tower):
        return [
            [group(tower, 1, 25000, required=False), group('Pithi Arrogator', 4, 25000),
             group('Pithi Plunderer/Pithi Wrecker', 1, 25000, trigger=True)],
            [group('Pithi Arrogator/Pithi Imputor', 6, 120000), group('Pithi Infiltrator', 1, 120000, trigger=True)],
            [group('Pithi Arrogator', 6, 115000), group('Pithi Despoiler/Pithi Saboteur', 1, 115000, trigger=True)],
            [group('Pithi Imputor/Pithi Arrogator', 8, 100000), group('Pithi Saboteur/Pithi Despoiler', 1, 100000, trigger=True)],
            [group('Pithi Saboteur/Pithi Despoiler', 4, 100000), group('Pithi Plunderer', 1, 100000, completesMission=True)],
        ]

    # Mission 2924 retains the original Eden roster for outstanding offers. The pinned Guristas
    # pocket is mission 2925, where the fixed Stasis Tower at warp-in is the Gallente type.
    combat(2924, 1, 1000, 'Blockade1gu', '2017-10-16 08:49 UTC', guristas_blockade_level_one('Minmatar Stasis Tower'))
    combat(2925, 1, 1000, 'Blockade1gu', '2017-10-16 08:49 UTC; EVE University oldid=191985',
           guristas_blockade_level_one('Gallente Stasis Tower'))

    # The two reports agree on the five-wave example. A separate observation in the Survival
    # comments identifies the last Plague as the completion target.
    combat(2926, 1, 1000, 'Blockade1sa', '2017-10-16 08:49 UTC; 2010-10-18 completion; EVE University oldid=191987', [
        [group('Minmatar Stasis Tower', 1, 25000, required=False), group('Centii Minion', 3, 25000),
         group('Centii Plague', 1, 25000, trigger=True)],
        [group('Centii Minion', 4, 120000), group('Centii Servant', 2, 120000), group('Centii Ravener', 1, 120000, trigger=True)],
        [group('Centii Servant', 6, 120000), group('Centii Savage', 1, 120000, trigger=True)],
        [group('Centii Minion', 4, 120000), group('Centii Servant', 3, 120000), group('Centii Slavehunter', 1, 120000, trigger=True)],
        [group('Centii Savage', 4, 120000), group('Centii Plague', 1, 120000, completesMission=True)],
    ])
    missions[-1]['deadspace'] = False

    combat(2940, 2, 1000, 'Blockade2gu', '2012-07-14 05:36 UTC; EVE University oldid=193403', [
        [group('Caldari Stasis Tower', 1, 25000, required=False), group('Pithi Demolisher', 4, 25000),
         group('Pithior Anarchist', 3, 25000), group('Pithior Nihilist', 1, 25000, trigger=True)],
        [group('Pithi Saboteur', 1, 60000), group('Pithi Demolisher', 3, 60000), group('Pithior Nihilist', 6, 60000),
         group('Pithum Ascriber', 3, 60000), group('Pithum Silencer', 1, 60000, trigger=True)],
        [group('Dire Pithi Despoiler', 4, 65000), group('Pithior Renegade', 3, 65000), group('Pithior Nihilist', 3, 65000),
         group('Pithum Silencer', 1, 65000, trigger=True)],
        [group('Pithi Wrecker', 3, 70000), group('Dire Pithi Demolisher', 3, 70000), group('Pithior Nihilist', 2, 70000),
         group('Pithum Ascriber', 1, 70000, trigger=True)],
        [group('Pithi Destructor', 4, 50000), group('Pithior Terrorist', 3, 50000),
         group('Pithum Eraser', 1, 50000, completesMission=True)],
    ])
    combat(875, 1, 500, 'GuristaSpies1', '2012-07-14 06:31 UTC',
           [[group('Pithi Arrogator', 4, 20000), group('Pithi Arrogator', 3, 60000), group('Pithi Invader', 1, 60000)]])
    missions[-1]['rooms'] = [dict(roomId=2711, entryObjectId=53017), dict(roomId=2710, entryObjectId=53011)]
    missions[-1]['gates'] = [dict(fromObjectId=53016, destinationRoomId=2710)]
    missions[-1]['waves'][0]['roomId'] = 2710

    # The dated report describes variable reinforcement quantities. Use its upper bounds.
    # Select a highest-bounty battleship as the trigger deterministically, then bind that
    # identity explicitly rather than treating every alternative as a separate trigger.
    def trigger(names, count, distance, required=True):
        roster = group(names, count, distance, required=required)
        bounty_attribute = 481
        ids = roster['types']
        highest = max(ids, key=lambda tid: db.execute(
            'SELECT Value FROM TypeAttribute WHERE ItemTypeId=? AND AttributeId=?', (tid, bounty_attribute)).fetchone()[0])
        return [dict(types=[highest], count=1, range=distance, trigger=True, required=required),
                dict(types=[tid for tid in ids if tid != highest], count=count-1, range=distance, required=required)]

    def blockade_level_three(mid, report, revision, waves):
        for wave in waves[:-1]:
            for group_data in wave:
                group_data['required'] = False
        combat(mid, 3, 1000, report, revision, waves)

    # The Angel report identifies one of the opening destroyers, a singleton in each marked
    # battlecruiser group, and the final Tribunus. Use one roster within its reported bounds.
    blockade_level_three(2933, 'Blockade3an', '2015-06-16 08:52 UTC; EVE University oldid=205299', [
        [group('Minmatar Stasis Tower', 1, 17500), group('Arch Gistii Nomad/Arch Gistii Ruffian', 4, 17500),
         group('Gistior Defiler/Gistior Haunter', 3, 17500), group('Gistior Defiler/Gistior Haunter', 1, 17500, trigger=True)],
        [group('Gistatis Praefectus/Gistatis Tribunus', 2, 115000), group('Gistum Centurion/Gistum Phalanx', 3, 115000),
         group('Gistior Defacer/Gistior Haunter/Gistior Trasher/Gistior Defiler', 3, 115000),
         group('Gistatis Praefectus/Gistatis Primus/Gistatis Tribunus', 3, 115000),
         group('Gistatis Legionnaire', 1, 115000, trigger=True)],
        [group('Arch Gistum Liquidator/Arch Gistum Marauder', 3, 107500), group('Gistatis Legionnaire/Gistatis Primus', 3, 107500),
         group('Gistior Defacer/Gistior Defiler/Gistior Haunter/Gistior Shatterer', 4, 107500),
         group('Gistatis Legionnaire/Gistatis Primus/Gistatis Tribunus', 4, 107500),
         group('Gistatis Praefectus', 1, 107500, trigger=True)],
        [group('Gistum Centurion/Gistum Marauder/Gistum Phalanx', 3, 120000), group('Gistatis Praefectus', 3, 120000),
         group('Arch Gistum Breaker/Arch Gistum Crusher', 4, 120000), group('Gistatis Legionnaire/Gistatis Primus', 4, 120000),
         group('Gistatis Tribunus', 1, 120000, trigger=True)],
        [group('Arch Gistii Nomad/Arch Gistii Ruffian', 4, 35000, required=False),
         group('Gistatis Legatus', 4, 35000, required=False), group('Gistatis Tribunus', 1, 35000, completesMission=True)],
    ])

    # The last-wave Guristas objective is the entire reported battlecruiser group.
    blockade_level_three(2934, 'Blockade3gu', '2016-05-17 00:16 UTC; EVE University oldid=214891', [
        [group('Caldari Stasis Tower', 1, 25000), group('Pithior Renegade', 1, 25000, trigger=True),
         group('Dire Pithum Abolisher/Dire Pithum Eraser/Dire Pithum Mortifier', 4, 25000),
         group('Pithatis Enforcer/Pithatis Executor', 4, 25000)],
        [group('Pithi Plunderer/Pithi Wrecker', 2, 65000),
         group('Pithior Anarchist/Pithior Nihilist/Pithior Renegade/Pithior Supremacist/Pithior Terrorist', 6, 65000),
         *trigger('Pithatis Assassin/Pithatis Assaulter/Pithatis Enforcer/Pithatis Executor', 9, 65000, required=False)],
        [group('Pithior Anarchist/Pithior Nihilist/Pithior Renegade/Pithior Supremacist', 4, 115000),
         group('Dire Pithum Mortifier', 2, 115000),
         *trigger('Pithatis Assassin/Pithatis Death Dealer/Pithatis Enforcer/Pithatis Executor', 7, 115000, required=False)],
        [group('Dire Pithi Plunderer/Dire Pithi Wrecker', 4, 100000), group('Pithum Abolisher/Pithum Eraser', 3, 100000),
         *trigger('Pithatis Assassin/Pithatis Assaulter/Pithatis Enforcer', 8, 100000, required=False)],
        [group('Dire Pithi Despoiler/Dire Pithi Saboteur', 4, 22500, required=False),
         group('Pithatis Death Dealer/Pithatis Revolter', 5, 22500)],
    ])

    # The October 2009 Sansha roster records one named trigger per wave. A September 2010
    # pilot confirmed the trigger identities and completion on one of the four final Daemons.
    blockade_level_three(2935, 'Blockade3sa', 'EVE-Survival comments 2009-10-21 and 2010-09-04', [
        [group('Amarr Stasis Tower', 1, 25000), group('Centum Loyal Fiend', 4, 25000),
         group('Centatis Phantasm', 3, 25000), group('Centior Devourer', 1, 25000, trigger=True)],
        [group('Centatis Phantasm', 6, 120000), group('Centii Enslaver', 1, 120000),
         group('Centior Cannibal', 2, 120000), group('Centior Devourer', 4, 120000),
         group('Centatis Wraith', 1, 120000, trigger=True)],
        [group('Centatis Phantasm', 6, 120000), group('Centior Misshape', 3, 120000),
         group('Centum Loyal Torturer', 2, 120000), group('Centatis Devil', 1, 120000, trigger=True)],
        [group('Centatis Phantasm', 6, 122500), group('Centii Loyal Plague', 4, 122500),
         group('Centum Hellhound', 2, 122500), group('Centatis Wraith', 1, 122500, trigger=True)],
        [group('Centii Loyal Slavehunter', 4, 30000, required=False), group('Centatis Behemoth', 1, 30000, required=False),
         group('Centatis Daemon', 3, 30000, required=False), group('Centatis Daemon', 1, 30000, completesMission=True)],
    ])
    missions[-1]['source'] = 'https://eve-survival.org/?show_comments=3&wakka=Blockade3sa'

    # Survival names the four triggers. The University report separates the first Fanatic
    # from the other battlecruisers and identifies the last battlecruisers as the objective.
    blockade_level_three(2937, 'Blockade3br', '2017-10-16 08:49 UTC; EVE University oldid=191981', [
        [group('Amarr Stasis Tower', 1, 20000), group('Elder Corpii Diviner', 4, 20000),
         group('Corpatis Exorcist', 4, 20000), group('Corpior Devoter', 1, 20000, trigger=True)],
        [group('Corpii Raider', 1, 110000), group('Corpior Visionary/Corpior Templar', 4, 110000),
         group('Corpatis Seer/Corpatis Shade', 7, 110000), group('Corpatis Fanatic', 1, 110000, trigger=True)],
        [group('Corpior Templar', 4, 105000), group('Elder Corpum Arch Sage', 2, 105000),
         group('Corpatis Seer/Corpatis Bishop', 6, 105000), group('Corpatis Fanatic', 1, 105000, trigger=True)],
        [group('Elder Corpii Raider', 3, 118000), group('Corpum Arch Priest', 2, 118000),
         group('Corpatis Bishop', 4, 118000), group('Corpatis Shade', 1, 118000, trigger=True)],
        [group('Elder Corpii Raider', 4, 20000, required=False), group('Corpatis Exorcist/Corpatis Phantom', 5, 20000)],
    ])

    combat(2537, 4, 1000, 'Assault4gu', '2017-10-16 08:49 UTC; completion clarification 2018-03-01 04:27 UTC', [
        [group('Dire Pithi Wrecker/Dire Pithi Plunderer', 2, 31000, required=False),
         *trigger('Pith Dismantler/Pith Obliterator/Pith Destroyer/Pith Eliminator', 4, 31000, required=False),
         group('Dire Pithum Inferno/Dire Pithum Mortifier', 4, 85000, required=False),
         group('Pithatis Assassin/Pithatis Assaulter', 3, 85000, required=False)],
        [group('Pithatis Assassin/Pithatis Enforcer/Pithatis Executor/Pithatis Revolter', 4, 120000, required=False),
         group('Pith Conquistador/Pith Eliminator/Pith Exterminator/Pith Destroyer', 4, 120000, required=False)],
        [group('Dire Pithi Invader/Dire Pithi Infiltrator', 2, 60000),
         group('Dire Pithum Abolisher/Dire Pithum Eraser', 2, 60000),
         group('Pith Dismantler/Pith Extinguisher', 3, 60000),
         group('Dire Pithum Annihilator/Dire Pithum Killer/Dire Pithum Murderer/Dire Pithum Nullifier', 2, 70000),
         *trigger('Pith Extinguisher/Pith Destroyer/Pith Eliminator/Pith Conquistador', 5, 70000),
         group('Dire Pithi Infiltrator/Dire Pithi Invader', 2, 110000),
         group('Pithior Guerilla/Pithior Renegade', 3, 110000),
         group('Pithatis Assaulter/Pithatis Enforcer', 3, 110000),
         group('Pith Exterminator/Pith Extinguisher/Pith Destroyer/Pith Conquistador', 2, 110000)],
        [group('Pithum Eraser/Pithum Inferno/Pithum Mortifier/Pithum Abolisher', 4, 40000),
         group('Pith Eliminator/Pith Exterminator/Pith Conquistador', 4, 40000)],
        [group('Pithum Eraser/Pithum Inferno/Pithum Mortifier', 2, 40000)]])
    missions[-1]['rooms'] = [dict(roomId=17283, entryObjectId=761873), dict(roomId=17284, entryObjectId=761876),
                             dict(roomId=17285, entryObjectId=761945)]
    missions[-1]['gates'] = [dict(fromObjectId=761874, destinationRoomId=17284),
                             dict(fromObjectId=761944, destinationRoomId=17285)]
    for index, wave in enumerate(missions[-1]['waves']):
        wave['roomId'] = 17284 if index < 2 else 17285

    # One explicit report variant per room; early Scarlet escape/implant scripts remain excluded.
    gate_key = db.execute("SELECT Id FROM ItemType WHERE Name='Gate Key'").fetchone()[0]
    serpentis, guristas, blood, angels, scarlet_faction = 500020, 500010, 500012, 500011, 500021
    combat(15237, 4, 1000, 'DreadPirateScarlet4', '2020-10-20 15:52 UTC', [
        [group('Corelatis Squad Leader', 3, 55000, required=False, enemyFaction=serpentis),
         group('Corelum Chief Safeguard', 2, 55000, required=False, enemyFaction=serpentis),
         group('Core Admiral/Core High Admiral', 4, 55000, required=False, enemyFaction=serpentis,
               lootTypeId=gate_key, lootQuantity=1)],
        [group('Pithatis Enforcer/Pithatis Death Dealer/Pithatis Revolter/Pithatis Assassin/Pithatis Executor/Pithatis Assaulter',
               5, 60000, required=False, enemyFaction=guristas),
         group('Pith Exterminator/Pith Eliminator', 4, 60000, required=False, enemyFaction=guristas)],
        [group('Corelior Artillery/Corelior Cannoneer', 3, 33000, required=False, trigger=True, enemyFaction=serpentis),
         group('Pith Conquistador/Pith Massacrer', 4, 33000, required=False, trigger=True, enemyFaction=guristas)],
        [group('Pith Eliminator/Pith Extinguisher', 4, 35000, required=False, enemyFaction=guristas)],
        [group('Anire Scarlet', 1, 84000, completesMission=True, enemyFaction=scarlet_faction),
         group('Angel Heavy Missile Battery', 1, 84000, required=False, enemyFaction=angels),
         group('Blood Heavy Missile Battery', 1, 84000, required=False, enemyFaction=blood),
         group('Guristas Cruise Missile Battery', 1, 84000, required=False, enemyFaction=guristas),
         group('Serpentis Cruise Missile Battery', 1, 84000, required=False, enemyFaction=serpentis),
         group('Dire Pithi Imputor', 2, 62000, required=False, enemyFaction=guristas),
         group('Dire Pithum Abolisher/Dire Pithum Annihilator', 3, 62000, required=False, enemyFaction=guristas),
         group('Pithatis Enforcer/Pithatis Executor', 4, 62000, required=False, enemyFaction=guristas),
         group('Corelatis Squad Leader/Corelatis Wing Leader', 4, 112000, required=False, enemyFaction=serpentis),
         group('Core Baron/Core Commodore', 4, 112000, required=False, trigger=True, enemyFaction=serpentis)],
        [group('Core Port Admiral/Core Rear Admiral', 4, 105000, required=False, trigger=True, enemyFaction=serpentis)],
        [group('Core Grand Admiral/Core High Admiral', 5, 106000, required=False, enemyFaction=serpentis)]])
    scarlet = missions[-1]
    scarlet['deadspace'] = False  # Report explicitly allows direct fleet warps into its normal-space pockets.
    scarlet['rooms'] = [dict(roomId=22286, entryObjectId=969328), dict(roomId=22287, entryObjectId=969330),
                         dict(roomId=22288, entryObjectId=969332), dict(roomId=22289, entryObjectId=969339)]
    scarlet['gates'] = [dict(fromObjectId=969329, destinationRoomId=22287,
                             key=dict(typeId=gate_key, quantity=1, consume=False, fleetUnlockSeconds=10)),
                         dict(fromObjectId=969331, destinationRoomId=22288),
                         dict(fromObjectId=969333, destinationRoomId=22289)]
    for wave, room in zip(scarlet['waves'], [22286, 22287, 22288, 22288, 22289, 22289, 22289]):
        wave['roomId'] = room

    # The updated University roster gives three elite frigates; the older report gives four.
    combat(1770, 3, 700, 'SpyStash3gu', '2017-02-22 13:34 UTC; EVE University oldid=218641 (2024-09-07)', [
        [group('Pithatis Assassin/Pithatis Death Dealer', 2, 35000, required=False),
         group('Pithum Inferno/Pithum Mortifier', 2, 35000, required=False),
         group('Dire Pithi Wrecker/Dire Pithi Plunderer', 3, 30000, required=False),
         group('Pithior Terrorist/Pithior Guerilla', 3, 30000, required=False),
         group('Guristas Light Missile Battery', 3, 35000, required=False)],
        [group('Pithatis Assassin', 2, 40000), group('Pithum Murderer', 1, 40000),
         group('Pithior Terrorist/Pithior Guerilla', 2, 35000),
         group('Guristas Heavy Missile Battery', 2, 40000, required=False),
         group('Tower Sentry Guristas II', 2, 40000, required=False)]])
    stash = missions[-1]
    stash['rooms'] = [dict(roomId=18410, entryObjectId=810929), dict(roomId=18411, entryObjectId=810931),
                      dict(roomId=18412, entryObjectId=810941)]
    stash['gates'] = [dict(fromObjectId=810928, destinationRoomId=18411),
                      dict(fromObjectId=810930, destinationRoomId=18412)]
    stash['containers'] = [dict(objectId=810942, typeId=22222, quantity=5, requiresClear=True)]
    for wave, room in zip(stash['waves'], [18411, 18412]):
        wave['roomId'] = room

    # The catalog retains an empty gate lobby omitted by the single-pocket gameplay report.
    combat(1226, 1, 500, 'HiddenStash1an', 'EVE University oldid=192015 (2022-08-27 15:59 UTC)', [
        [group('Gistii Hijacker', 8, 20000, required=False), group('Gistii Hijacker', 4, 25000, required=False)]])
    hidden = missions[-1]
    hidden['rooms'] = [dict(roomId=3399, entryObjectId=66426), dict(roomId=3400, entryObjectId=66471)]
    hidden['gates'] = [dict(fromObjectId=66425, destinationRoomId=3400)]
    hidden['waves'][0]['roomId'] = 3400
    hidden['structures'] = [dict(objectId=66472, required=True, completesMission=True,
                                 drop=dict(typeId=16044, quantity=15)),
                            *[dict(objectId=oid) for oid in [66431, 66432, 66433, 66434]]]

    for level, mid in enumerate([2912, 2913, 2914, 2915], 1):
        missions.append(dict(missionId=mid, level=level, difficulty=500, storyline=False,
                             source='build-3662168 client/missions; Eden courier offer policy', sourceRevision='3662168', waves=[]))
    for level, mid in enumerate([2919, 2920, 2921, 2922], 1):
        missions.append(dict(missionId=mid, level=level, difficulty=500, storyline=True,
                             source='build-3662168 client/missions; Eden storyline offer policy', sourceRevision='3662168', waves=[]))
    audit = extend(db, missions, group)
    if len({m['missionId'] for m in missions}) != len(missions):
        raise ValueError('Duplicate mission definitions')
    for m in missions:
        row = db.execute("SELECT Data FROM SourceRecord WHERE Dataset='client/missions' AND Key=?", (str(m['missionId']),)).fetchone()
        if not row:
            raise ValueError(f'Missing catalog mission {m["missionId"]}')
        data = json.loads(row[0])
        if m['waves'] or m.get('mining'):
            dungeon = json.loads(db.execute("SELECT Data FROM SourceRecord WHERE Dataset='client/dungeons' AND Key=?",
                                           (str(data['killMission']['dungeonID']),)).fetchone()[0])
            if len(dungeon['rooms']) != len(m.get('rooms', [None])) or dungeon['difficulty'] != m['level']:
                raise ValueError(f'Mission {m["missionId"]} needs unsupported room or level handling')
        elif not data.get('courierMission'):
            raise ValueError(f'Mission {m["missionId"]} is not a courier mission')
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(dict(build=3662168, missions=missions), indent=2) + '\n', encoding='utf-8')
    write_audit(audit_output, audit)
    print(f'Exported {len(missions)} mission definitions')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--catalog', required=True, type=pathlib.Path)
    parser.add_argument('--output', type=pathlib.Path, default=pathlib.Path('src/Eden.World/Agents/missions-3662168.json'))
    parser.add_argument('--audit-output', type=pathlib.Path, default=pathlib.Path('docs/data/mission-support-3662168.csv'))
    args = parser.parse_args()
    export(args.catalog, args.output, args.audit_output)
