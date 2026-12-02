# Metenox moon harvesting

The Metenox Moon Drill deploys at an eligible moon mining point in low-security, null-security or wormhole space. It shares
the moon's exclusive placement slot with an Athanor or Tatara. Its integrated armature and Standup Metenox Moon Drill are
installed at deployment. A corporation station manager can board the structure from a nearby capsule and online its drill
through the fitting window. The capsule remains the pilot's underlying ship for release from control.

The native Cargo Deposit accepts fuel blocks and Magmatic Gas into the corporation's fuel bay. Onlining consumes 1,000
blocks. Each completed hour consumes five blocks and 200 units of Magmatic Gas. Each paid cycle processes the equivalent
of 30,000 m³ of the moon's composition at 40% efficiency. The drill uses the catalog ore volumes, refining portions and
material quantities. It sums each Moon Material's contributions before rounding down. The capacity-limited Moon Material
Bay receives the resulting inventory. The first unfunded deadline takes the drill offline without charging either fuel
input for that hour. Catch-up settles all fully funded deadlines in order and uses the same capacity limits as regular
settlement. The resident structure transaction commits fuel, output and the next deadline together.

Structure access governs the details window and bay, with the owning corporation's station managers retaining access.
The bay is output-only. An eligible pilot within 2,500 m of the structure surface can pull authorized stacks into ship
cargo, subject to cargo capacity. Reinforcement blocks bay access and takes the drill offline. The stored moon materials
and integrated armature drop on destruction.

## Build 3662168 evidence

- `moonmining/autoMoonMining/client/auto_moon_miner_service.pyj` (`5982ac76588a`) forwards `(solarSystemID, structureID)` to
  `autoMoonMining.RequestMiningDetails` and `RequestMiningCycleOutput`. `auto_moon_miner_window.pyj` (`37d90fd927d3`) reads `moonID`,
  `nextHarvestTime`, `availableFuel`, `outputMaterials` and `remainingOutputBayCapacity`. It polls details and caches the
  cycle-output dictionary. Type keys and quantities are Python integers, and the deadline is a FILETIME or None.
- `inventorycommon/const.pyj` defines output flag 186. `inventoryFlagsCommon.pyj` sets capacity attribute 5693.
  `invControllers.pyj` opens the bay through the structure inventory and uses `maxCargoContainerTransferDistance`.
  `spacecomponents/client/components/autoMoonMiner.pyj` (`49588b2bddea`) reads `moonID`, `timeAddedToSpace` and
  `component_autoMoonMiner_lastHarvest` for the drill beam.
- `eve/client/script/ui/services/structure/structureControl.pyj` (`bf68729e55f9`) requests `BoardStructure(structureID)`
  and uses `EjectFromStructure(None)` to return to a capsule.
- The pinned CCP SDE `metenoxMoonDrill.jsonl` row 81826 contains the 3,600-second cycle, 0.4 efficiency and 200-unit
  reagent cost. The archive SHA-256 is `2114F82F41C390F3DF43D6F94277AC6D658C03F13C7E255DCBE3D86E5A523751`.
  Client dogma for integral, unpublished type 82941 supplies fuel block group 1136 and block costs 1,000 and five.
  [CCP SDE archive](https://developers.eveonline.com/static-data/tranquility/eve-online-static-data-3662168-jsonl.zip)
- EVE.js 261108.1 `metenoxHarvest.js` (`9f1501394ba3`) derives per-cycle output and limits the final mixed batch to free
  bay volume. `structureAutoMoonFuelRuntime.js` (`9edf3c481153`) supplies the reference fuel and reinforcement behavior.
  `autoMoonMiningService.js` (`cbb07f048816`) matches the pinned details and output reply shapes.
  [CCP support](https://support.eveonline.com/hc/en-us/articles/14341380413212-Metenox-Moon-Drill) · [EVE University](https://wiki.eveuniversity.org/Metenox_Moon_Drill)

## Automated validation

The 23-case Metenox and adjacent structure run passed in 34.59 seconds, including the exact funded-hour and
native material-transfer cases. `MetenoxBoardingPrimesTheDrillAndRestoresTheCapsuleOnExit` passed separately in
10 seconds and covers the active ball, the native fitting toggle and return to the capsule. See the
[feature audit](../feature-audit-3662168.md#mining-compression-and-salvage-update-december-2-2026) for integrated results.

## Automated validation

The resident harvesting and native details/bay methods passed with the existing deployment and integral equipment
recovery methods, 23 cases in 31 seconds of test case time. The native boarding, onlining and capsule return method
passed separately in 10 seconds. Catalog runtime source policy and targeted formatting checks passed.

## Live acceptance

Not performed; agent client testing is disabled.
