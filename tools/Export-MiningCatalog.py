"""Export pinned mining equipment, crystals, type lists and skill prerequisites for automated tests."""
import argparse
import json
import math
from pathlib import Path
import sqlite3


BUILD = 3662168
MERCOXIT = {11396, 17869, 17870}
PHASED_FIELD = 13447
PRISMATICITE = 90041
# Pinned phase asteroid sizes have zero static dungeon stock. These are Eden's hosted stock quantities.
PHASED_STOCK = {90042: 500, 90445: 1000, 90446: 2000}
GROUPS = {54, 464, 483, 482, 663, 737, 2004, 4138}

# Positive high-security locations from the four UniWiki ice-belt pages, November 9, 2026.
ICE_SYSTEMS = {
    5496: '''Actee Deninard Antollare Ardallabier Aydoteaux Carirgnottin Jaschercis Tolle Vaurent
             Brapelille Chelien Misneden Stegette Niballe'''.split(),
    5497: '''Uchomida Halaima Kamio Uotila Ahtulaima Gekutami Hentogaira Hurtoken Mitsolen Osmon Outuni
             Silen Sirseshin Vattuolen Wuos Aakari Elonaya Jotenen Kiskoken Oishami Piekura Yoma'''.split(),
    5498: '''Abudban Emolgranlan Endrulf Aderkan Asgeir Barkrik Dantbeinn Eygfe Finanar Gedugaud Hodrold
             Nakugard Nein Oppold Teonusude Varigne'''.split(),
    5499: '''Avada Gamis Gelhan Ihal Moh Orva Serad Arveyil Dihra Esescama Riavayed Afivad Arera Arshat Azizora
             Bashakru Clarelam Esteban Fabum Gosalav Isamm Jerma Knophtikoo Luromooh Martha Nalu Pedel Raren Warouh
             Agal Avyuh Hadji Iderion Manatirid Sigga Ervekam Geztic Gidali Keberz Molea Moniyyuku Moro Saloti Talidal
             Chanoun Dantan Jakri Kamda Koona Kothe Miah Munory Neburab Rayeret Turba Choga Ordion Anjedin Goram Ivih
             Jarzalad Kari Moutid Seil Erkinen'''.split(),
}

# Low-security observations from the four UniWiki ice-belt pages and the EVE.js ice system reference.
# Nullsec and former-empire Pochven location facts from the DOTLAN observations archived by that reference.
# Shattered locations come from UniWiki and are resolved against the build-3662168 catalog.
ADDITIONAL_ICE_SYSTEMS = {
    5500: '''Aeschee Agoze Alachene Alparena Alsavoinon Aubenall Avaux Cadelanne Carrou Costolle Cumemare Eugales
             Atlulle Fliet Gallusiene Hulmate Indregulle Lamadent Mannar Maut Mercomesier Palmon Rancer Ratillose Ruerrotta
             Thelan Uphallant Vevelonel'''.split(),
    5501: '''Dantumi Fuskunen Hallanen Hasama Hysera Kehjari Obe Oto Passari Pavanakka Prism Reitsato Teimo'''.split(),
    5502: '''Egmar Eszur Hegfunden Helgatild Hrokkur Oddelulf Osvetur Sirekur Todifrauan Turnur Uisper Vard Weld Wiskeber'''.split(),
    5503: '''Access Anath Angur Assez Astabih Bordan Bourar Cabeki Claini Enal Faspera Feshur Futzchag Gasavak Gemodi Gonditsa
             Haras Hezere Hoseen Illi Kamih Kenobanala Keri Lilmad Mahti Majamar Menai Menri Modun Naguton Nakah
             Nardiarang Nebian Oberen Partod Pemsah Petidu Sadana Schmaeel Sosala Sosan Tannakan Tisot Upt Ussad Vezila
             Yahyerer Yishinoon Zatamaka Zazamye Zorenyen'''.split(),
    5504: '''0-4VQL 00TY-J 1-NW2G 1A8-6G 2-WNTD 2AUL-X 2B-UUQ 2FL-5W 2P-4LS 2Q-I6Q 2WU-XT 35-RK9 38IA-E 3HQC-6 3VL6-I
             4T-VDE 5-FGQI 57-YRU 5LAJ-8 6-GRN7 63-7Q6 6A-FUY 6E-578 863P-X 87XQ-0 8V-SJJ 9-7SRQ 9-VO0Q 91-KD8 98Q-8O
             9D6O-M 9G5J-1 9Z-XJN A-0IIQ AK-QBU AN-G54 B-7LYC B-DBYQ B0C-LD B9N2-2 BYXF-Q C-BHDN C-C99Z CBY8-J CT7-5V
             CUT-0V D-Q04X D5IW-F DK0-N8 DO6H-Q DS3-6A DUV-5Y E-9ORY EH2I-P EPCD-D F-816R F-WZYG FD53-H FIO1-8 FO9-FZ
             FV1-RQ FVQF-W G-W1ND G-YT55 GTB-O4 GZM-KB H-29TM H-MHWF H-S80W HIK-MC I-HRX3 I-YGGI I0AB-R IGE-RI IS-OBW
             IZ-AOB J-D5U7 J-QOKQ J5A-IX JL-ZUQ JNG7-K JUE-DX JXQJ-B K4UV-G K4YZ-Y K5-JRD KCT-0A KH-EWC KTHT-O L-1SW8
             L-WG68 L-Z9NB L4X-1V LBV-Q1 LGUZ-1 LIWW-P ND-X7X NG-C6Y NWX-LI O-F4SN O-O2GN O-QKSM O-RIDF O31W-6 OP7-BP
             ORB4-J OTJ-4W P-33KR P-NI4K PA-ALN Q-UA3C QBZO-R QYT-X8 R-BGSU RAI-0E RF-GGF RIU-GC RQOO-U RZ3O-K SR-10Z
             Serpentis_Prime T-8GWA TDP-T3 TFPT-U TQ-RR8 TU-Y2A U-3FKL U0V6-T UAJ5-K UFXF-C V2-GZS VAF1-P VJ0-81
             VSIG-K VV-VCR W-4NUU W-Z3HW W9-TFD WW-OVQ X-M9ON X1W-AL XKM-DE XM-RMD XTJ-5Q Y-BIPM Y-RAW3 YI-8ZM YVSL-2
             Z-Y7R7 Z19-B8 ZOPZ-6'''.split(),
    5505: '''0-BFTQ 0-XIDJ 1W-0KS 33CE-7 39-DGG 3KNA-N 4-7IL9 4-BE0M 5T-KM3 65V-RH 6L78-1 6ZJ-SC 7G-H7D 9SL-K9 AW1-2I
             BDV3-T BWI1-9 D-I9HJ D2-HOS DK-FXK E-OGL4 EK2-ET EOA-ZC F-D49D FO8M-2 G06-8Y GIH-ZG H-PA29 HJO-84 I-7JR4
             IG-ZAM JI-1UQ JTAU-5 K42-IE KLY-C0 KQK1-2 KR-V6G KRUN-N KU5R-W L-1HKR LR-2XT LX-ZOJ LZ-6SU M-OEE8 MI6O-6
             MJI3-8 MQ-O27 NV-3KA O-BY0Y O-N8XZ O-VWPB O1-FTD O36A-P OE-9UF OJ-A8M OY-UZ1 PBD-0G PKG4-7 PNDN-V PYY3-5
             R6XN-9 R8S-1K S-1ZXZ S-NJBB S8-NSQ SS-GED SZ6-TA U-L4KS U-O2DA U54-1L UNAG-6 V-MZW0 V-OJEN V0DF-2 VI2K-J
             XW-2XP Y-4CFK Y-C3EQ Y-W1Q3 Y0-BVN YN3-E3 Z0-TJW ZJ-QOO'''.split(),
    5506: '''0-6VZ5 0DD-MH 0IF-26 0PI4-E 168-6H 4-MPSJ 4OIV-X 4S0-NP 5-MQQ7 5E-CMA 5NQI-E 5OJ-G2 6-I162 6E-MOW 6O-XIO
             7KIK-H 7Q-8Z2 8EF-58 8Q-T7B 92-B0X A-REKV AAM-1A AF0-V5 AGCP-I AXDX-F AZ3F-N B8HU-Z C-WPWH CL-1JE DG-8VJ
             DW-N2S Doril E1F-LK E7VE-V F-5FDA F-ZBO0 F8K-WQ FE-6YQ FN-DSR FR46-E FYD-TO G-B3PR G-EURJ G1-0UI G3D-ZT
             GBT4-J GF-3FL GRHS-B GXK-7F GZ1-A1 H-93YV H5N-V7 HZ-O18 Hemin I-2705 J-RXYN J7A-UR JEQG-7 JMH-PT K-MGJ7
             L-5JCJ LMM7-L LN-56V LP1M-Q LQ-AHE M-4KDB M-CMLV M-CNUD M-MBRT M-MD3B MMUF-8 MSG-BZ MWA-5Q N-6Z8B NB-ALM
             O-8SOC O3-4MN OJOS-T OX-S7P OXC-UL PMV-G6 PO-3QW PPFB-U QFEW-K QXE-1N RH0-EG SHBF-V SL-YBS SN9-3Z SPBS-6
             SY-UWN T2-V8F TSG-NO TY2X-C U104-3 U3SQ-X UZ-QXW V-S9YY V7D-JD VBPT-T WE-KK2 WV0D-1 XD-JW7 YALR-F YE1-9S
             YKE4-3 Z-2Y2Y Z8-81T ZD1-Z2 ZFJH-T ZMV9-A'''.split(),
    5507: '''02V-BK 08Z-JJ 1DH-SX 1M4-FK 29YH-V 2B-3M4 2IGP-1 373Z-7 37S-KO 3GD6-8 3PPT-9 4-GJT1 40GX-P 42-UOW 49GC-R
             4J-ZC9 4Y-OBL 5-6QW7 5-CSE3 5AQ-5H 6-TYRX 8KR9-5 9-HM04 9ES-SI 9U6-SV A-CJGE A-DZA8 A2-V27 B-WPLZ D-W7F0
             DIBH-Q DP-JD4 DTX8-M E-VKJV E-YCML E3OI-U ED-L9T EOT-XL F-UVBV F4R2-Q FC-3YI FSW-3C FWST-8 G1D0-G GE-8JV
             GMLH-K GR-J8B H-GKI6 H6-CX8 HP-64T HT4K-M I-3FET I-ME3L INQ-WR J-AYLV JI-K5H JP4-AA JS-E8E JVJ2-N JWZ2-V
             K-L690 K4-RFZ KDF-GY KP-FQ1 LB0-A1 MB-NKE N-8BZ6 N8XA-L O1Q-P1 OGL8-Q OOO-FS P4-3TJ QFGB-E QXQ-I6 R-ARKN
             R3-K7K R5-MM8 RP-H66 RRWI-5 S25C-K SI-I89 Shintaht T-J6HT TG-Z23 TPAR-G U-HYMT U-WLT9 UCG4-B UF-KKH
             V-XANH VNPF-7 W-IIYI W-Q233 WAC-HW X-4WZD Y-MPWL Y5C-YD YAP-TN Z-XMUC ZH-KEV'''.split(),
    5508: '''01B-88 2-84WC 24I-FE 3LL-O0 4AZV-W 4F9Y-3 4O-ZRI 58Z-IH 5ED-4E 6-8QLA 7F-2FB 86L-9F 87-1PM 8RL-OG A-J6SN
             A-YB15 A2V6-6 Ala Angymonne Archee C6CG-W CHA2-Q DJ-GBH E-B957 EF-QZK F-HQWV G-GRSZ G95F-H HB-5L3 J-OAH2
             KIG9-K LBGI-2 MK-YNM NSI-MW P-ZWKH PVF-N9 QCGG-Q R3P0-Z S-R9J2 SN-DZ6 U-RELP VEQ-3V X-9ZZR Y-2ANO Y-770C
             Y8K-5B'''.split(),
    5509: '''04-LQM 2-3Q2G 2O9G-D 2R-CRW 3F-JZF 5-0WB9 5-P1Y2 52G-NZ 8S28-3 AH-B84 AZBR-2 Arvasaras B-GC1T B3QP-K
             BU-IU4 C-FP70 CZDJ-1 D4R-H7 E-FIC0 GY5-26 J1AU-9 JU-OWQ JZV-F4 Kino M-UC0S N2IS-B O-2RNZ O-JPKH O94U-A
             OWXT-5 Otanuomi Otela QFF-O6 RG9-7U SH1-6P T-ZWA1 V-NL3K V7-MID WLF-D3 YJ3-UT YXIB-I Z3U-GI ZD4-G9'''.split(),
    5510: '''0-G8NO 08-N7Q 0OYZ-G 27-HP0 2X7Z-L 3AE-CP 4-CM8I 5IH-GL 7-8EOE AZN-D2 B-T6BT D-P1EH D6SK-L HYPL-V I-NGI8
             JK-Q77 K-9UG4 KZ9T-C Krirald LVL-GZ NG-M8K O5Q7-U OK-6XN PQRE-W Q7-FZ8 R-ORB7 R-ZUOL RIT-A7 VD-8QY
             X1-IZ0 X2-ZA5 ZS-2LT'''.split(),
    5511: '''0-HDC8 16P-PX 39P-1J 48I1-X 7G-QIG 8F-TK3 BUZ-DB BY-MSY C-7SBM C-VZAK CNC-4V EX6-AO F-NXLQ F-TE1T H74-B0
             Ignebaener Kuharah LNVW-K LX5K-W MO-GZ5 QY6-RK Raravoss U-HYZN UVHO-F W-KQPI WX-6UX Y-CWQY YAW-7M ZDYA-G
             ZXJ-71'''.split(),
    5633: '''J000102 J000186 J000214 J000304 J000313 J000327 J000353 J000427 J000452 J000461 J000487 J000522 J000528
             J000551 J000595 J000621 J000630 J000652 J000685 J000687 J000719 J000726 J000844 J000895 J000965 J001025
             J001057 J001302 J001348 J001398 J001670 J001694 J001769 J001820 J001890 J002216 J002423 J002625 J002757
             J002838 J002964 J003382 J003546 J003789 J003793 J003941 J004128 J004150 J004283 J004317 J004470 J004686
             J004791 J004921 J004998 J005070 J005223 J005259 J005280 J005299 J005482 J005663 J005724 J005834 J005872
             J005900 J005923 J005926 J005969 J010000 J010247 J010366 J010556 J010569 J010811 J010951 J011195 J011321
             J011339 J011355 J011376 J011563 J011778 J011790 J011824 J012157 J012402 J012475 J012578 J012635 J012686
             J012735 J012773 J012794 J013070 J013123 J013146 J014348 J015092 J015227 Thera'''.split(),
}


# Positive locations from UniWiki Gas_cloud_harvesting, read November 9, 2026.
# The source explicitly says these lists are incomplete; omitted regions are not a retail exclusion claim.
MYKO_REGIONS = {
    'Sister Nebula': ['Aridia', 'Curse', 'Derelik', 'Kador', 'Khanid', 'Kor-Azor', 'Omist', 'Solitude', 'Wicked Creek'],
    'Helix Nebula': ['Aridia', 'Curse', 'Derelik', 'Khanid', 'Kor-Azor', 'Solitude'],
    'Wild Nebula': ['Aridia', 'Insmother', 'Kor-Azor', 'Curse', 'Omist', 'Solitude', 'Tash-Murkon'],
    'Blackeye Nebula': ['Aridia', 'Curse', 'Khanid', 'Kor-Azor', 'Omist', 'Scalding Pass', 'Solitude'],
    'Sunspark Nebula': ['Black Rise', 'Lonetrek', 'Outer Passage', 'Sinq Laison', 'The Citadel', 'The Forge', 'The Spire'],
    'Diablo Nebula': ['Black Rise', 'Everyshore', 'Lonetrek', 'Outer Passage', 'Sinq Laison', 'The Citadel', 'The Forge',
                     'Vale of the Silent'],
    'Smoking Nebula': ['Black Rise', 'Etherium Reach', 'Everyshore', 'Lonetrek', 'Outer Passage', 'Perrigen Falls',
                      'Sinq Laison', 'The Citadel', 'The Spire'],
    'Ring Nebula': ['Black Rise', 'Etherium Reach', 'Everyshore', 'Lonetrek', 'Malpais', 'Outer Passage', 'Perrigen Falls',
                   'Sinq Laison', 'The Citadel'],
    'Calabash Nebula': ['Domain', 'Genesis', 'Placid', 'Solitude'],
    'Glass Nebula': ['Domain', 'Essence', 'Solitude', 'Pure Blind', 'Placid', 'Genesis'],
    'Bright Nebula': ['Essence', 'Fountain', 'Placid', 'Tenal', 'Venal'],
    'Sparking Nebula': ['Domain', 'Essence', 'Fountain', 'Genesis', 'Placid', 'Pure Blind', 'Tenal'],
    'Ghost Nebula': ['Curse', 'Derelik', 'Devoid', 'The Bleak Lands', 'Heimatar', 'Molden Heath'],
    'Eagle Nebula': ['Curse', 'Derelik', 'The Bleak Lands', 'Devoid', 'Heimatar', 'Insmother', 'Metropolis', 'Molden Heath',
                    'Tenerifis'],
    'Flame Nebula': ['Curse', 'Derelik', 'Devoid', 'The Bleak Lands', 'Great Wildlands', 'Detorid', 'Heimatar', 'Insmother',
                    'Metropolis', 'Omist', 'Tenerifis'],
    'Pipe Nebula': ['Curse', 'Derelik', 'Devoid', 'The Bleak Lands', 'Heimatar', 'Immensea', 'Metropolis', 'Tenerifis'],
}


# Positive low-security locations for the eight undefended nebula templates.
CYTO_REGIONS = {
    'Bandit Nebula': 'The Forge',
    'Rapture Nebula': 'Molden Heath',
    'Profiteer Nebula': 'Lonetrek',
    'Forgotten Nebula': 'Placid',
    'Phoenix Nebula': 'Solitude',
    'Saintly Nebula': 'Heimatar',
    'Emerald Nebula': 'Derelik',
    'Crimson Nebula': 'Aridia',
}

# Positive nullsec Cytoserocin constellations or regions from observed nebula locations.
NULL_CYTO_LOCATIONS = {
    1351: 10000045, 1352: 10000003, 1353: 20000665, 1354: 10000051, 1355: 10000060, 1356: 10000056,
    1357: 10000014, 1358: 10000006, 1359: 20000527, 1360: 20000044, 1361: 20000665, 1362: 20000702,
    1363: 20000646, 1364: 20000175, 1365: 20000086, 1366: 20000527, 1367: 20000044, 1368: 20000665,
    1369: 20000594, 1370: 20000594, 1371: 20000702, 1372: 20000646, 1373: 20000175, 1374: 20000086,
    1414: 10000056, 1415: 10000006, 1416: 10000045, 1417: 10000003, 1418: 10000014, 1419: 10000051,
    1420: 10000058, 1421: 10000060, 1427: 20000646, 1440: 20000527, 1441: 20000702, 1442: 20000665,
    1444: 20000086, 1445: 20000175, 1446: 20000594, 1447: 20000044, 1569: 20000044,
}

# Damage observations from UniWiki by dungeon, with per-site evidence in the protocol guide.
# Some catalog layouts have no reported damage, and a few have no damage observation.
EM_THERMAL = {'em': 1000, 'thermal': 1000}
CYTO_BLASTS = {
    **{dungeon: EM_THERMAL for dungeon in (1359, 1360, 1361, 1362, 1363, 1364, 1365, 1427, 1440, 1441, 1442,
                                         1445, 1446, 1447, 1569)},
    **{dungeon: {'thermal': 1000} for dungeon in (1357, 1369, 1414, 1416, 1417, 1419, 1420)},
    1352: {'thermal': 2500},
    1366: {'em': 700, 'thermal': 700},
    1367: {'thermal': 1400},
    1368: {'thermal': 800},
    1370: {'thermal': 800},
    1371: {'em': 800, 'thermal': 700},
    1372: {'em': 700, 'thermal': 700},
    1373: {'explosive': 1400},
    1374: {'em': 700, 'thermal': 700},
    1415: {'thermal': 400},
    1421: {'em': 800, 'thermal': 800},
    1444: {'em': 6000, 'thermal': 1000},
}


# Native Fullerite reservoir templates, grouped by documented wormhole access.
# CCP's Thera and the Shattered Wormholes gives all Fullerite reservoirs to Thera.
RESERVOIRS = {
    **{dungeon: [1, 2, 3, 4, 5, 6, 12, 13] for dungeon in range(3555, 3560)},
    **{dungeon: [3, 4, 5, 6, 12, 13] for dungeon in range(3560, 3562)},
    **{dungeon: [5, 6, 12] for dungeon in range(3562, 3564)},
}

# Public, ungated ore layouts. The three security pools follow the documented ordinary deposits.
# The same pinned dungeon can also be selected in a listed border, Wolf-Rayet or Pochven system.
ORE_POOLS = {
    1: (1345, 1347, 1349, 1413, 1448, 1456),
    2: (1344, 1348, 1350, 1464, 1465, 1466, 1482, 1499, 1505, 1521, 1527, 1533, 1540, 1555),
    3: (1455, 1556, 1557, 1558, 1559, 1560, 1562, 1563, 1564, 1565, 12986),
}
WORMHOLE_ORES = {
    **{dungeon: [1, 2, 3, 4, 5, 6, 12, 13] for dungeon in (3807, 3811, 3814, 3815)},
    **{dungeon: [5, 6] for dungeon in (3813, 3817, 3818, 3820, 3822, 3823)},
}
GUARDED_MINING = {3811, 3814, 3815, 3817, 3818, 3820, 3822, 3823, 5605, 5633}
SMALL_BLUE_STAR = 3801
POCHVEN_REGION = 10000070
POCHVEN_HOME = {30001372, 30002702, 30003504}


def ore_locations(system_data, shattered):
    warzone = {row['systemId'] for row in json.loads(
        (Path(__file__).resolve().parents[1] / 'src/Eden.Data/Catalog/FactionWarfare/warzone-roster-3662168.json')
        .read_text(encoding='utf-8'))}
    locations = {dungeon: [] for dungeon in (10021, 10022, 10023, 10024, 12246, 10828, 8974, 8987, 8988, 8989, 8990, 8991)}
    locations[5605] = sorted(shattered)
    for system, data in system_data.items():
        if not data:
            continue
        security = data.get('securityStatus', 0)
        region = data.get('regionID', 0)
        if region == POCHVEN_REGION:
            locations[8974].append(system)
            border = any(
                (other := system_data.get(gate['solarSystemID'], {})).get('regionID') == POCHVEN_REGION
                and other.get('constellationID') != data.get('constellationID')
                for gate in data.get('neighbours', [])
            )
            for dungeon in (8991,) if system in POCHVEN_HOME else (8987, 8988) if border else (8989, 8990):
                locations[dungeon].append(system)
        elif 10000001 <= region <= 10000069:
            neighbors = [system_data.get(gate['solarSystemID'], {}).get('securityStatus', 1)
                         for gate in data.get('neighbours', [])]
            if 0.45 <= security < 0.55 and any(0 < neighbor < 0.45 for neighbor in neighbors):
                locations[10021].append(system)
                locations[12246].append(system)
            if 0 < security < 0.45 and system not in warzone:
                locations[10828].append(system)
            if security <= 0:
                if any(neighbor > 0 for neighbor in neighbors):
                    locations[10023].append(system)
                if data.get('sunTypeID') == SMALL_BLUE_STAR:
                    locations[10024].append(system)
        elif 31000000 <= system <= 31999999 and data.get('sunTypeID') == SMALL_BLUE_STAR:
            locations[10022].append(system)
    return {dungeon: sorted(systems) for dungeon, systems in locations.items()}


def null_cyto_locations(system_data):
    return {
        dungeon: sorted(system for system, data in system_data.items()
                        if data.get('securityStatus', 1) <= 0
                        and location in (data.get('regionID'), data.get('constellationID')))
        for dungeon, location in NULL_CYTO_LOCATIONS.items()
    }


def export(catalog_path, output, sites_output):
    if catalog_path.resolve() in (output.resolve(), sites_output.resolve()) or output.resolve() == sites_output.resolve():
        raise ValueError('The output must not overwrite the source catalog')
    with sqlite3.connect(catalog_path.resolve().as_uri() + '?mode=ro', uri=True) as catalog:
        def record(dataset, key):
            row = catalog.execute('SELECT Data FROM SourceRecord WHERE Dataset=? AND Key=?',
                                  (dataset, str(key))).fetchone()
            return json.loads(row[0]) if row else {}

        if record('sde/_sde', '"sde"').get('buildNumber') != BUILD:
            raise ValueError('Expected the pinned build-3662168 catalog')
        pending = {type_id for type_id, group in catalog.execute('SELECT Id,GroupId FROM ItemType')
                   if group in GROUPS and record('client/types', type_id).get('published') == 1}
        pending.update({601, 1230, 1223, 17478, 17480, 17476, 32880, 32918, 3410, 90727, 90728, 25268, 91174, 33697, 28444})
        pending.update(MERCOXIT | {11546})
        pending.update({PRISMATICITE, 90040, 90307})
        for ore in MERCOXIT:
            pending.update(material['materialTypeID'] for material in record('client/typematerials', ore)['materials'])
        regions = {name: region_id for region_id, name in catalog.execute('SELECT Id,Name FROM Region')}
        systems = {name: system_id for system_id, name in catalog.execute('SELECT Id,Name FROM SolarSystem')}
        system_data = {system: record('client/systems', system) for system in systems.values()}
        ice_systems = {dungeon: [systems[s.replace('_', ' ')] for s in names]
                       for dungeon, names in (ICE_SYSTEMS | ADDITIONAL_ICE_SYSTEMS).items()}
        shattered = set(ice_systems[5633])
        ordinary_shattered = shattered - {systems['Thera']}
        distribution = {dungeon: band for band, pool in ORE_POOLS.items() for dungeon in pool}
        ore_systems = ore_locations(system_data, shattered)
        null_cyto_systems = null_cyto_locations(system_data)
        ore_dungeons = set(distribution) | set(ore_systems) | set(WORMHOLE_ORES)
        sites = []
        for key, raw in catalog.execute("SELECT Key,Data FROM SourceRecord WHERE Dataset='client/dungeons' ORDER BY CAST(Key AS INTEGER)"):
            dungeon = json.loads(raw)
            name_id = dungeon.get('dungeonNameID', 0)
            name = record('client/localization_fsd_en-us', name_id).get('text', '')
            dungeon_id = int(key)
            ice = dungeon_id in ice_systems
            ore = dungeon_id in ore_dungeons
            phased = dungeon_id == PHASED_FIELD
            cyto = name in CYTO_REGIONS
            null_cyto = dungeon_id in null_cyto_systems
            reservoir = RESERVOIRS.get(dungeon_id)
            if ((not (ice or ore or phased or cyto or null_cyto or reservoir or name in MYKO_REGIONS))
                    or dungeon.get('archetypeID') != (81 if phased else 28 if ice else 27 if ore else 30)
                    or len(dungeon.get('rooms', {})) != 1):
                continue
            objects = list(next(iter(dungeon['rooms'].values())).get('objects', {}).values())
            has_defenders = any(o.get('entities') for o in objects)
            if reservoir is None and not (ore or phased or null_cyto) and dungeon_id not in GUARDED_MINING and has_defenders:
                raise ValueError('Unexpected defenders in ' + name)
            entry = next(o['position'] for o in objects if o.get('objectID') == dungeon.get('entryObjectID'))
            deposits = []
            for obj in sorted(objects, key=lambda o: o['objectID']):
                type_id = obj.get('typeID', 0)
                row = catalog.execute(
                    'SELECT t.Name,t.GroupId,t.Radius,g.CategoryId FROM ItemType t JOIN ItemGroup g ON g.Id=t.GroupId WHERE t.Id=?',
                    (type_id,)).fetchone()
                if not row:
                    continue
                group, category = row[1], row[3]
                if phased:
                    if type_id in PHASED_STOCK:
                        deposits.append(dict(typeId=type_id, quantity=PHASED_STOCK[type_id], radius=row[2],
                                             position={axis: obj['position'].get(axis, 0) - entry.get(axis, 0) for axis in 'xyz'}))
                        pending.add(type_id)
                    continue
                resource = category == 25 and group != 465 if ore else group == (465 if ice else 711)
                if not resource:
                    continue
                gas_kind = 'Fullerite' if reservoir else 'Cytoserocin' if cyto or null_cyto else 'Mykoserocin'
                if ore and obj.get('radius', 0) == 0:
                    continue
                if (not (ice or ore) and gas_kind not in row[0]) or obj.get('radius', 0) <= 0:
                    raise ValueError('Unexpected resource in ' + name)
                quantity = int(obj['radius'])
                if not (ice or ore) and quantity != obj['radius']:
                    raise ValueError('Nonintegral gas deposit')
                # Eden projects native dungeon stock to whole units and uses its asteroid geometry rule.
                volume = record('client/types', type_id).get('volume', 0)
                radius = math.sqrt(quantity * volume) if ice or ore else row[2] or 0
                deposits.append(dict(typeId=type_id, quantity=quantity, radius=radius,
                                     position={axis: obj['position'].get(axis, 0) - entry.get(axis, 0) for axis in 'xyz'}))
                if dungeon_id in CYTO_BLASTS and (dungeon_id != 1360 or quantity == 2000):
                    deposits[-1]['gasBlast'] = CYTO_BLASTS[dungeon_id]
                pending.add(type_id)
            site = dict(dungeonId=dungeon_id, nameId=name_id, name=name, family=4 if phased else 1 if ice else 0 if ore else 2,
                        difficulty=dungeon.get('difficulty', 1),
                        regions=[] if ice or ore or phased or reservoir or null_cyto else
                        [regions[r] for r in ([CYTO_REGIONS[name]] if cyto else MYKO_REGIONS[name])],
                        deposits=deposits)
            if cyto:
                site['lowSecurityOnly'] = True
            if reservoir:
                site['wormholeClasses'] = reservoir
            if ice:
                site['systems'] = ice_systems[dungeon_id]
            if ore and dungeon_id in distribution:
                site['distribution'] = distribution[dungeon_id]
            if phased:
                site['distribution'] = 4
            if ore and dungeon_id in ore_systems:
                site['systems'] = ore_systems[dungeon_id]
            classes = WORMHOLE_ORES.get(dungeon_id)
            if classes:
                site['wormholeClasses'] = classes
            if (classes or reservoir) and 5 in (classes or reservoir) and min(classes or reservoir) == 5:
                site['systems'] = sorted(ordinary_shattered)
            if null_cyto:
                site['systems'] = null_cyto_systems[dungeon_id]
            if dungeon_id in GUARDED_MINING or null_cyto and has_defenders:
                site['guarded'] = True
            sites.append(site)
        expected = 1 + sum(map(len, (MYKO_REGIONS, CYTO_REGIONS, ice_systems, RESERVOIRS, ore_dungeons, NULL_CYTO_LOCATIONS)))
        if len(sites) != expected or any('systems' in site and not site['systems'] for site in sites):
            raise ValueError('Missing or ambiguous mining site templates')
        types, records, attributes, effects = [], {}, set(), set()
        while pending:
            type_id = min(pending)
            pending.remove(type_id)
            if ('client/types', type_id) in records:
                continue
            row = catalog.execute('SELECT t.Name,t.GroupId,g.Name,g.CategoryId,t.Mass,t.Radius,t.Capacity '
                                  'FROM ItemType t JOIN ItemGroup g ON g.Id=t.GroupId WHERE t.Id=?', (type_id,)).fetchone()
            name, group, group_name, category, mass, radius, capacity = row
            values = list(catalog.execute('SELECT AttributeId,Value FROM TypeAttribute WHERE ItemTypeId=? ORDER BY AttributeId',
                                         (type_id,)))
            types.append(dict(id=type_id, name=name, groupId=group, groupName=group_name, categoryId=category,
                              mass=mass, radius=radius, capacity=capacity, attributes=[dict(id=a, value=v) for a, v in values]))
            attributes.update(a for a, _ in values)
            for a, v in values:
                if a in (182, 183, 184, 1285, 1289, 1290) and v:
                    pending.add(int(v))
                if a == 3148 and v:
                    records['client/typelist', int(v)] = record('client/typelist', int(v))
            for dataset in ('client/types', 'client/typedogma'):
                records[dataset, type_id] = record(dataset, type_id)
            if type_id in MERCOXIT:
                records['client/typematerials', type_id] = record('client/typematerials', type_id)
            effects.update(e['effectID'] for e in records['client/typedogma', type_id].get('dogmaEffects', []))
        for effect in sorted(effects):
            data = record('client/dogmaeffects', effect)
            records['client/dogmaeffects', effect] = data
            for modifier in data.get('modifierInfo', []):
                attributes.update(modifier[key] for key in ('modifiedAttributeID', 'modifyingAttributeID') if key in modifier)
        while attributes:
            attribute = attributes.pop()
            if ('client/dogmaattributes', attribute) in records:
                continue
            data = record('client/dogmaattributes', attribute)
            records['client/dogmaattributes', attribute] = data
            attributes.update(data[key] for key in ('minAttributeID', 'maxAttributeID') if data.get(key) is not None)
        data = dict(build=BUILD, types=sorted(types, key=lambda t: t['id']),
                    records=[dict(dataset=d, key=k, data=v) for (d, k), v in sorted(records.items())])
        output.parent.mkdir(parents=True, exist_ok=True)
        output.write_text(json.dumps(data, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')
        sites_output.parent.mkdir(parents=True, exist_ok=True)
        sites_output.write_text(json.dumps(dict(build=BUILD, sites=sites), indent=2) + '\n', encoding='utf-8')
        print('Exported', len(types), 'mining types and', len(sites), 'resource sites')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--catalog', required=True, type=Path)
    parser.add_argument('--output', type=Path, default=Path('tests/Eden.Protocol.Tests/Fixtures/MiningCatalog.json'))
    parser.add_argument('--sites', type=Path, default=Path('src/Eden.World/Mining/mining-sites-3662168.json'))
    args = parser.parse_args()
    export(args.catalog, args.output, args.sites)
