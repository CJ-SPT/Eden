# Customs office combat

## Pinned combat and presentation

Build 3662168 assigns the planetary customs office type `2233` to group `1025`. Its catalog supplies 10,000,000 shield HP,
2,500,000 armor HP, 2,000,000 hull HP and existing dogma resistances and shield recharge. `dogma.const` gives the reinforcement
minimum and variance as attributes `1612` and `1613`, with values of 86,400 and 3,600 seconds on that type. Gantries use type `3962`
and their own catalog defenses.

`entityConst.py` (SHA-256 prefix `0935aa6a1cd89891`) defines the orbital states. `selectedItemTimers.py` (`72352a7212741997`)
and `inSpaceBracket.py` (`4f5771cfdb9b309a`) read the integer `orbitalState`, the absolute FILETIME `orbitalTimestamp` and the
nullable hacker fields. `notificationUtil.py` (`727dcbb400d42012`) decodes owner notifications `93` and `94`, including a
fractional shield value and the reinforcement exit time. Eden uses those names and units in the slim and inbox models.

[CCP's original player office announcement](https://www.eveonline.com/news/view/player-owned-customs-office) describes the
25% shield threshold, protection until the scheduled exit, zero shield at that exit and a new cycle only after the shield
recovers past 25%. [CCP's Rubicon notes](https://www.eveonline.com/news/view/player-owned-customs-offices-in-hi-sec) distinguish
legal attacks on Interbus and active war targets from criminal attacks in high security. [CCP's war eligibility rules](https://support.eveonline.com/hc/en-us/articles/360001975920-War-Eligibility)
include player customs offices and gantries. [UniWiki's POCO reference](https://wiki.eveuniversity.org/Player_Owned_Customs_Office)
also describes the vulnerability of an unfinished gantry and the single attack phase of an Interbus office.

The local EVE.js `261108.1` reference `planetOrbitalReinforcement.js` (`906a8a787a5f45f4`) uses the same trigger, a bounded
offset about the owner's UTC hour and the native timer fields. Eden saves a reproducible offset with the first hit that
crosses the threshold. It uses the pinned recharge curve between hits and resumes that curve from zero at the exact saved
exit. Orbital inventory and surface colonies have separate custody. Destruction clears cargo at the orbital ID, keeps the
surface colony, and frees the orbit for a fresh gantry. An Interbus office can be destroyed directly.

Ship turrets, physical missile impacts and drone and fighter attacks use the resident structure-target path. Orbital damage
is visible in the initial and incremental ballpark damage dictionaries. Reinforcement blocks hostile damage and ordinary target
lock, while office use follows the orbital access policy. Player losses publish kill reports and, during qualifying wars,
record the loss against the owning organization. Crossing the attack and reinforcement thresholds sends the owning corporation
the corresponding native inbox notices after commit.

An available office can receive remote shield, armor and hull repairs from locked modules on a nearby ship. Shield transfers
apply at activation, armor and hull repairs apply at completion, and both use existing capacitor, fuel, cooldown and range rules.
Reinforcement cancels subsequent repair settlement until the exit. During an active war, a pilot outside the defending
organization assisting an office under attack uses Eden's neutral-assistance safety and CONCORD rules. Completed repairs are
visible through the same damage snapshot as incoming hits.

The focused combat tests exercise an actual resident turret against Interbus, the shield threshold and exact exit for a player
office, native orbital damage and inbox data, checkpoint reload, terminal destruction and cargo cleanup. The remote-repair
cases exercise all three layers and verify cycle idempotency alongside the existing resident ship-to-ship repair contract.
