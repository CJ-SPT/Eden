# Loyalty store offer coverage

Eden uses its embedded November 8, 2026 CCP ESI snapshot with the pinned build **3662168** catalog. The cross-check found
**3,222 distinct offers, 31,869 issuer/offer associations, and 181 issuers**. All captured reward and required-item types
resolve in the pinned catalog. The 624 blueprint offers resolve to supported manufacturing recipes and the 112 physical
SKIN offers resolve to published license definitions. Paragon's 830 ship emblem listings resolve to the 830 records in
`client/shipcosmeticlicenses`. The base counts exclude Eden's optional same-empire sharing of militia datacore offers.
[Embedded snapshot](../../src/Eden.World/Market/loyalty-offers.json) ·
[CCP loyalty offers route](https://esi.evetech.net/latest/loyalty/stores/1000035/offers/) ·
[CCP Loyalty Points](https://support.eveonline.com/hc/en-us/articles/14141831188636-Loyalty-Points) ·
[EVE University Loyalty Points](https://wiki.eveuniversity.org/Loyalty_Points)

## Analysis Kredits and Paragon emblems

All 26 old Sisters of EVE Analysis Kredit offers return their captured `akCost`. The pinned `lpStoreSvc.pyj` reads the
selected pilot's balance through `ProjectDiscovery.get_player_analysis_kredits()` and clears the LP window's cached balance
on `OnAnalysisKreditsChange()`. A store purchase checks that balance and commits the debit with any LP, ISK and item
requirements, delivery and the wallet receipt. World operators can load a legacy balance with
`--grant-analysis-kredits <json-path>` while the world is offline. The file takes a positive whole-number `Amount` and
the target `PilotId`. This supports spending archived or locally granted balances. The historic Project Discovery
activity remains outside LP store scope. [CCP's original Analysis Kredit offer announcement](https://www.eveonline.com/news/view/patch-notes-for-march-2016-release)

The pinned `paragonLpStorePanel.pyj`, `lpOfferEntry.pyj` and `lpStoreSvc.pyj` open the native EverMarks tab and buy a
single emblem of each kind per pilot and hull. Eden grants each corporation or alliance emblem to the selected pilot in the same
resident transaction as its EverMarks debit. Corporate wallet attempts, bulk emblem attempts and duplicate purchases
reject. The authenticated `eve_public.entitlement.character.GetAllRequest` returns the pilot's durable hull and logo
identifiers, and the corresponding `GrantedNotice` refreshes the open Paragon tab. Ship-fitting display and toggles are
a separate ship-cosmetics workflow. [CCP Heraldry and Emblems](https://support.eveonline.com/hc/en-us/articles/6807979979036-Heraldry-and-Emblems)

## Special outlets and navy blueprint crates

The pinned `loyaltypoints/lpUtil.pyj` replaces the station owner's store at The Fulcrum in Zarzakh with the Malakim
Zealots and Commando Guri stores. The pinned `resourcewars/client/rwservice.pyj` makes the four empire Resource Wars
stores available from NPC LP stations in their empire's high-security systems even without an active site. Eden keeps
that purchase access for saved balances. The four ORE subsidiaries without stations share their 26 offers with Outer
Ring Excavations. Eden accepts their existing issuer balances at Outer Ring Excavations' LP stations. Issuer balances
and offer prices remain separate. New Resource Wars sites and pirate campaign payouts belong to their respective
activity features.

The four militia Navy Scanning Upgrade Blueprint Crate offers retain their ESI input quantities and prices.
Build 3662168 `client/crates` records **1156–1159** identify the crate types and their hacking presentation.
`crateService.GetCrateLocation`, `OpenCrate`, `ClaimLoot` and `ClaimLootFromCrateStack` handle those items in the
current NPC station's personal Item Hangar. A single open returns the copy's item ID, type ID and signed quantity.
Eden chooses uniformly among the three pinned Navy Scan Array blueprint types and delivers one licensed run per crate.
This local reward distribution preserves the three published outcomes. Opening commits consumption and delivery in one
transaction, so disconnecting during presentation keeps the copy. Claiming an already delivered copy at that location
does not mint a second copy. [CCP Legion expansion notes](https://www.eveonline.com/news/view/legion-expansion-notes)

Client evidence is from the inert build 3662168 source and catalog, using `code.ccp` SHA-256
`37FB2AF4FA0EC5C8FA320F34CD28C8B7DBF4917418336B38CBA20A7860DB0368`. The local EVE.js **261108.1**
`lpStoreMgrService.js` and `lpStoreOfferCatalog.js` were checked for static offer settlement and catalog custody.
The existing Blue codec and gateway envelope carry the new replies and notices.

## Automated validation

The production offer predicate admitted **3,222 of 3,222 distinct offers** and **31,869 of 31,869 issuer/offer
associations** in a read-only sweep of the installed build 3662168 catalog. The sweep covered all 181 issuers
and took 8.52 seconds including its build.

The exact `LegacyAnalysisKreditOfferSpendsPersonalBalanceAcrossCheckpoint` case passed in 13 seconds. The four
`EventIssuerSettlesOnlyAtItsPinnedLoyaltyOutlet` cases passed in 12 seconds. The combined
`Market.LoyaltyStore`, `PilotSessions.LoyaltyWalletServiceTests`, `PilotSessions.CorporationLoyaltyTests` and
`OwnedShipLogoEntitlementReadReturnsAnEmptyAuthenticatedCollection` filter passed **50 tests in 45 seconds**.
It covers the native calls and wire replies, funds and issuer checks, private entitlement notices, blueprint copy
delivery and checkpoint reopen. The catalog access policy and nine catalog setup checks passed.

## Live acceptance

Not performed; agent client testing is disabled.

## Optional maintainer checks

- Buy a Paragon emblem and verify that its offer changes to Acquired in the same window.
- Spend a funded Analysis Kredit balance in the Sisters of EVE store and confirm the refreshed balance and Item Hangar result.
- Buy and open a navy blueprint crate through the native single-open and bulk-open controls.
