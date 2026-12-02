# Planetary colony templates

[Documentation index](../README.md) / [Protocol index](../protocol.md) / [Planetary industry](planetary.md)

## Native colony templates

Build 3662168 provides **Save as template** and **Show template window** in the planetary Build panel. The template library saves
layouts under the client's `Documents/EVE/PlanetaryInteractionTemplates` directory. Pilots can rename layouts, copy or import JSON,
or drag a layout into chat as a native `colonytemplate:` link. Use JSON to share a layout that exceeds the client's chat editor
limit. Deploy and submit the destination command center first, then preview and rotate or compress the layout, confirm its
placement, and submit the staged colony edits. [EVE University PI Templates](https://wiki.eveuniversity.org/PI_Templates) ·
[CCP template announcement](https://www.eveonline.com/news/view/try-out-planetary-industry-templates)

Templates carry pin types and positions, processor products, factory routes, link levels and the required command center level.
The client converts compatible pins to the destination planet type and uses the existing fitting and skill checks. The pinned
client's standard template workflow excludes links to the command center and requires resurveying extractors and installing new
programs after placement. Inventory, production and orbital cargo remain with the original colony.

The signed client adapter retains JSON escaping through native save, rename and clipboard operations. Quotes, backslashes
and non-ASCII template names round-trip between the client library, clipboard and files. It also validates link shape,
endpoints and levels and requires routes to follow the template graph before preview. Import failures use the existing
`PITemplateVerificationFailed` error. The client applies edits through `planetMgr.UserUpdateNetwork`. Eden's resident edit
transaction still enforces ownership, planet restrictions, skills, fitting, link bandwidth and ISK charges on submission.
The resulting colony uses the ordinary checkpoint and retry behavior.

### Pinned evidence

| Build 3662168 module | Decompressed SHA-256 | Observed functions and bytecode offsets |
| --- | --- | --- |
| `planetEditModeContainer.pyj` | `1649d89d432233d9be2f6bdc56c1040eb93bd813c2ae3833628e17f194c6f102` | `_ConstructTemplateButtons` adds Save and Show at 63 and 120. `_GetJsonInfoToStore` reads `radius` at 753 and decodes the JSON escapes at 825–828. |
| `colonyTemplateWindow.pyj` | `d6c04f3565283fd1678b44a304a988ef71ca38d69f56ae4988daa827d74e72a1` | `CopyToClipboard` decodes the escapes at 18–21. `UpdateDescription` decodes at 186–189. `LoadFromClipboard` previews at 214 and `_handle_link` saves locally at 21. |
| `colonyTemplateLoading.pyj` | `df071d8b6edc94e0e2ee4318eb22e7de7faaa9b2b90776f6ef2fb5babe078a6e` | `_LoadPiTemplate` calls `PlacePinType` at 932, `InstallSchematic` at 1203, `SetLinkChild` and `UpgradeLink` at 1554 and 1595, and `CreateRoute` at 1945. |
| `eveplanet/client/templates/verification.pyj` | `fb0365b49e4e550c70b9af37787d4dc3864a7a4125cd9b5f0e55ad8b2e1b1b14` | `_VerifyTemplate` calls pin and route verifiers at 120 and 130 and omits `_VerifyLinks`. `_VerifyDiamater` requires `float` at 27. |
| `clientPlanet.pyj` | `9ef4ad5d728aa85daa6d5745ab876adcac005fceaeaffcdd0dbd26d54aa6958d` | `PreparePlanet` stores the bound reply radius at 48. `_SubmitChanges` serializes edits at 84 and calls `UserUpdateNetwork` at 102. |

EVE.js 261108.1 `planetMgrService.js` (`726ee5e88e5b`) explicitly marshals the planet radius as a Python float for
the native writer's Python 2 division. Eden already preserves the radius as a double on the wire. EVE.js likewise
uses `UserUpdateNetwork` to apply the resulting command stream in `planetRuntimeStore.js` (`cb74256d55a9`).

### Automated validation

The signed adapter's isolated harness exercises malformed JSON from the native decoding sequence, export, library copy,
rename, UTF-8 imports and invalid graph references. The resident regression exercises native command tuples through Blue
marshalling, rejection without charges or partial edits, link upgrades and routed production layout, then a repeat submit
and checkpoint reopen. The pinned Python 2 full-login harness runs the original verifier functions inertly and demonstrates
that a missing endpoint is caught after the signed adapter installs.

The exact test methods are `PlanetaryClientTests.ColonyTemplatesPreserveJsonAndRejectInvalidNetworkReferences`,
`PlanetaryProtocolTests.NativeColonyTemplateSubmitsAtomicallyAndPersistsItsProductionLayout` and
`ConcordOverviewTests.NativeNpcOverviewKeepsConcordBlueAndUsesAdvertisedNpcBounties` with `EDEN_TEST_CLIENT_ROOT` set.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Save a layout with a quoted or multilingual name, then copy it from the library and import it on another colony.
- Share a small layout in chat and open the link on another pilot.
- Preview, install and submit a factory layout with upgraded links and input/output routes.
