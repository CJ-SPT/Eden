# Planetary resource geography

[Planetary industry](planetary.md) · [Protocol index](../protocol.md)

Every planet and native resource has a deterministic field with several concentrations at different scales.
The pinned solar-system security rating scales average richness from high to low security. Planet and
commodity seeds still make individual planets differ. A smaller concentration appears and fades over each
UTC day, with a different location on the next day. The scan and extraction quote sample the same field.
Proximity and planetology continue to limit the displayed bands. The server uses the full 30 bands when
it quotes and installs an extraction program.

## Shared depletion and recovery

Each completed extractor cycle increases localized depletion around its heads. The effect is shared by
pilots surveying or installing new programs for that resource on the planet. Nearby ECUs in the same
colony also retain their existing direct overlap penalty while their programs are active. The installed
forecast determines cycle yields and deadlines for the life of the program. Removing an extractor,
replacing its program, stopping it, or abandoning its colony starts recovery from the harvest completed
by that time. Recovery halves accumulated pressure every two days. The server discards the remaining
pressure at 14 days.

The resident world saves extraction footprints with colony edits. The resource field depends on saved
program deadlines and the requested time, so offline and stepped observation produce the same pressure.
Recent or active programs from older saves seed the new pressure table on its first creation. Checkpoints
preserve the shared layer, including the pressure left by abandoned colonies.
Simulated capsuleers survey within their existing ECU's range before installing a program. Larger orders can use
a second head with separation between uptake areas. Their route and cycle quotes use the same current field.

## Pinned client and reference evidence

Build **3662168** consumes little-endian float32 spherical-harmonic coefficients in
`ClientPlanet.GetResourceData`. The client keeps a scan for 30 minutes at its current scan resolution.
`SurveyWindow.GetResourceLayerValueForHead` samples the same harmonic at `(2π − theta, phi)`. The `GetPlanetResourceInfo`
dictionary still uses the native quality scale. Its cache wrapper revalidates against the current payload
checksum so refreshed abundance bars include depletion and temporary concentrations. The wire shape
and skill-based band limits described in [Planetary industry](planetary.md#resource-scan-intensity-and-extraction-previews--november-16-2026) still apply.

The SHA-256 values identify the decompiled build 3662168 sources.

| Module | SHA-256 |
| --- | --- |
| `eve/client/script/environment/planet/clientPlanet.py` | `2ad081b2c06932100bc6606d147cea1745c0fe7a4c54c4e9f1cd0d93e9c0579b` |
| `eve/client/script/ui/shared/planet/surveyUI.py` | `47175004593ae841163b391c0a967e0a062ee0c4ce7510624a18ef80347f4b4d` |
| `eve/common/script/util/planetCommon.py` | `54c88ed06e23a0dea9521ac817befd1cecc79ee191e091784b5fb6efbe4ab153` |

CCP describes geographic baselines, temporary resource concentrations, competition through the shared
depletion layer, and recovery after extractors leave a spot. EVE University documents the association
between security and overall abundance. The local EVE.js `planetRuntimeStore.js` was checked for its
resource response, harmonic order and coordinate convention. Its SHA-256 is
`cb74256d55a9add0fa5fedd022362118a1fe0d67b27caaff302f30a7a8ce45da`.
Peak distributions, nugget timing, cycle pressure and recovery constants are Eden simulation policy.
[CCP planetary changes](https://www.eveonline.com/news/view/planetary-interaction-changes-brought-with-incursion-1.1.0-1) ·
[EVE University planet abundance](https://wiki.eveuniversity.org/Identifying_valuable_planets)

## Automated validation

The exact methods under `PlanetaryResourceTests` cover multiple field scales, security, moving concentrations,
shared cycle-boundary depletion, untouched neighboring resource layers, recovery, in-flight forecasts,
abandonment, checkpoint, and migration. A focused run of those methods plus the immediate survey, wire, overlap,
and configuration tests passed **24 cases** in **7 seconds**.
The exact filters `BotsProduceAndHaulPlanetaryInputsAcrossRestarts`,
`ExtractsProcessesAndPersistsWithoutReplayingCycles`, and
`BotProductionSitesBatchPlanetRecordsAndRetainTheCatalogResults` passed **4 cases** in **15.67 seconds**.

## Live acceptance

Not performed; agent client testing is disabled.

## Optional maintainer checks

Survey a resource on two pilots. Install an extraction program on one of them and compare the next refreshed
scan and program quote near the heads after a cycle completes.
