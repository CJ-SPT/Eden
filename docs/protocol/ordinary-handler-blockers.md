# Pinned MachoNet handler dependencies

These findings use client build **3662168**, original archive SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. Offsets are bytecode offsets in the named
functions. The findings leave the [pinned inventory](../client-routes/routes.json) and its 1,364-pair denominator intact.

## Cluster and private service calls

`carbon/common/script/sys/sessions.pyj`, `SessionKillah` offset **424**, sends `RemoveSessionsFromServer(nodeID, sessionIDs)`
to a proxy. The destination checks that it is running in proxy mode before removing server-side sessions. In
`carbon/common/script/net/machoNet.pyj`, `ForwardCharacterNotification` at offset **209** and `OnClientCodeUpdated` at
offset **15** call `ForwardCharacterNotification` and `ReloadClientCodeHash` through cluster services. The export table
requires `ROLE_SERVICE` for both methods. These contracts need the corresponding peer and role to act on cluster state.
[Existing Polaris and proxy findings](compatibility.md#machonet-coverage)

`monolithconfig/__init__.pyj`, `_cache_get` offset **47**, reaches `cache.Setting` through `_get_cache_service`, which returns
no cache service in client mode. The other pinned site, `carbon/common/script/net/httpService.pyj`,
`_GetDownloadableFileExtensions` offset **57**, reads the internal `zsystem/SP-Allowed-Extensions` setting.
The existing [route-recognition record](compatibility.md#pinned-client-route-recognition-november-29-2026) documents
the `NoBlock` property and its forwarding call.

## Third-party commerce and surveys

`contextualOffers/client/contextualOffersSvc.pyj`, `ContextualOfferService.TrackOfferPurchaseClicked` offset **12**, reports
the click before the UI opens `purchaseStep.PurchaseURL`. `OnContextualOfferPurchased` is a separate incoming notice.
`eve/common/script/util/urlUtil.pyj`, `get_url_with_token_and_parameters` offset **15**, obtains `userSvc.GetUserToken` and
adds it to the destination URL. In `eve/client/script/ui/services/surveySvc.pyj`, `AccessSurvey` uses that helper to launch
the survey, and survey checks and reward claims depend on that external workflow. Eden's in-game PLEX offers and resident
reward receipts have different authorities.
[Checkout and settlement scope](characters.md#pilot-services-subscription-and-checkout-november-8-2026)

## Optic character selection

`eve/client/script/ui/login/charSelection/characterSelectionUtils.pyj`, `IsMonochromeStyleEnabled` offset **31**, calls
`kiringMgr.IsMonochromeStyleEnabled` only if `localization/util.pyj` finds `boot.region == 'optic'`. The shipped
`tq/start.ini` has `region = ccp`. [The development launcher](../../tools/DevelopmentClient.ps1) overrides the server
and settings profile while retaining the boot region. Pinned `GPS.pyj` rejects a codename and region mismatch before
authentication. Eden advertises `V24.01@ccp` in the compatibility handshake and `ccp` in the secure login reply.
The Optic client reaches the regional configuration and age-check workflow before selecting a character. Serving the
monochrome setting needs a supported Optic profile and those transport and login owners. EVE.js **261130.2**
`kiringMgrService.js` (SHA-256 prefix `d5f66189f7d0`) confirms the boolean reply.

## Character creator validation toggle

Both pinned `charcreation` and `charcreation_new` versions of `steps/characterCustomization.pyj` call
`charUnboundMgr.ToggleValidation()` from `CharacterCustomization.ToggleValidation` at offset **12**. The button consumes
the returned boolean as its label state. The local `character.pyj` clothing check still calls `HasRequiredClothing`.
EVE.js **261130.2** `charService.js` (SHA-256 prefix `ea6eb3d53d7d`) changes a debug session flag with no reader in its save flow.
The pinned calls provide no evidence of which server-side appearance checks the flag controls.
[Eden's hosted appearance validation](characters.md#post-creation-character-appearance)

## Legacy POS facility taxes

`eve/client/script/industry/facilitySvc.pyj`, `FacilityService.SetFacilityTaxes` offset **6**, sends the facility ID,
session corporation ID and a named rate dictionary. `menucheckers/celestialCheckers.pyj`, `OfferConfigureFacility`,
requires the corporation's Station Manager role and a listed, corporation-owned assembly array or mobile laboratory.
`eve/client/script/ui/inflight/facilityTaxWindow.pyj`, `Submit`, sends a fractional `taxCorporation` and Python `None`
for the other six rates.

Mounted item type **24658**, Ammunition Assembly Array, has POS group **397** and online, anchor and unanchor effects
**901**, **1022** and **1023**. Mounted `sde/industryInstallationTypes[24658]` selects `sde/industryAssemblyLines[25]`.
That line supports manufacturing activity **1**, ammunition category **8**, and group **1136**, with multipliers of 1.0.
EVE.js **261130.2** `starbaseAssemblyProfiles.json` (SHA-256 prefix `ffbd6297d275`) corroborates the profile.
The [hosted Ammunition Assembly Array](industry.md#legacy-ammunition-assembly-array) satisfies these prerequisites for
type 24658 with its first corporation division and the Antimatter Charge S recipe. Other array and laboratory profiles remain open.

## Automated validation

Read-only comparison of the pinned call sites, mounted catalog rows and cited source. No runtime or build tests were run.

## Live acceptance

Not performed; agent client testing is disabled.

## Optional maintainer checks

None.
