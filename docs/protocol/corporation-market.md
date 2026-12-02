# Corporation market orders

## Resting corporation orders

Native Regional Market supports corporation buy and sell listings with the same order durations, price-time priority,
range, minimum quantities, listing slots, and relist delay as personal orders. The issuer needs Trader and withdrawal
access to the selected corporation wallet division. A seller may list packaged stock from their Item Hangar or take it
from an accessible corporation office division. Physical PLEX uses the single-item PLEX sell call.

The issuer and wallet division persist on the order. Broker fees and buy escrow are charged to that division at placement.
Changing the active division leaves the order's funding intact. The issuer may change or cancel an open corporation order
while they remain a Trader in the owning corporation. A price change also requires withdrawal access to the order's division.
Fills use the original division and remain valid after a membership or role change. The corporation's journal records proceeds and sales
tax separately. Purchases and returned sale stock enter Corporation Market Deliveries at the trade or listing location.
Cancellation and expiry refund the remaining buy escrow to the original division. Corporation closure releases its player
orders in the same transaction as the closure.
[Market Deliveries](inventory.md#corporation-market-delivery-withdrawal) ·
[CCP roles](https://support.eveonline.com/hc/en-us/articles/203217712-Roles-Listing) ·
[CCP corporation orders and deliveries](https://support.eveonline.com/hc/en-us/articles/203280351-Corporation-Orders-and-Market-Deliveries)

For build **3662168**, `marketsvc.pyj` sends the corporation flag in argument eight of `PlaceBuyOrder` and argument two of
`PlaceMultiSellOrder` and `PlacePlexSellOrder`. It uses `ModifyCharOrder` and `CancelCharOrder` for corporation listings too.
`marketOrdersWnd.pyj` shows the native Corporation Orders tab to accountants. `orders.pyj` offers the modify and cancel
menu to the issuer identified by `charID`, and `quote.pyj` resolves the wallet name from `keyID`. The corporation CRowset
supplies both fields. `OnOwnOrdersChanged` carries the corporation flag, and permitted corporation observers receive order
updates. The resident store projects closed player-managed corporation orders in the combined native history for accountants.

The pinned `code.ccp` SHA-256 is `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. EVE.js **261108.1**
`marketProxyService.js` (SHA-256 `f457cb1b181ceb570a5fa346c718d71a7ce7b84b8734c88cee7f2546a8ce175b`) corroborates the
same market routes, corporation ownership, and use of the original division for a relist. The corporation row fields
follow the pinned client readers. World schema **265** adds the optional order division and retains existing autonomous
corporation orders on their prior funding and fulfillment path.
[EVE University trading](https://wiki.eveuniversity.org/Trading) ·
[EVE University corporation roles](https://wiki.eveuniversity.org/Managing_corporation_members) ·
[Carbon Blue `Marshal.cpp`, `af0d65b`](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp)

### Automated validation

The exact methods `CorporationRestingBidPersistsDivisionAndUsesEscrowThroughModifyFillAndCancel`,
`CorporationRestingSaleUsesOfficeAuthorityAndReturnsExpiredStockToMarketDeliveries`, and
`CorporationPlexSaleUsesTheDedicatedNativeRouteAndReturnsPhysicalStockOnCancellation` passed all three cases. The build
took 29.29 seconds with zero warnings or errors, and the test runner took 18.41 seconds. The tests cover native placement,
corporation order rows and notices, permissions, custody, escrow, division switching, relist, matching, sales tax, expiry,
cancellation, physical PLEX, and checkpoint reopen.

The affected selection covered `CorporationMarket`, `PersonalMarketTests`, `RangedMarketTests`, `ResidentEconomyTests`,
`CorporationLeadershipTests`, and `CharacterDeletion`. All 100 cases passed. The build took 32.12 seconds with zero
warnings or errors, and the runner took 56.57 seconds. Reports are under `artifacts/market-corporation/results/`.

### Live acceptance

Not performed; agent client testing is disabled.

### Optional maintainer checks

- Place a corporation order from a non-master division. Use Corp Orders to change the price and cancel it after selecting
  another division. Check the order's issuer, original division, and wallet journal.
