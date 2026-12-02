# Upwell markets

## Orders and access

A fitted and online Standup Market Hub (type 35892) exposes a player order book. Docking access, structure service availability
and the market fee access groups are checked for every pilot reading or trading in the book. Structure profile setting 4
accepts a broker rate from 0% to 11.5%. Eden uses the EVE.js default of 1% when the owner has no configured rates.
The structure owner receives the broker fee. The SCC surcharge is separately journaled at 0.5% with a 25 ISK minimum.
Relisting uses the existing Advanced Broker Relations formula for both fees. For resting buy, sell and physical PLEX
orders, the resident owner checks the submitted broker quote before moving ISK or items. A difference of at least
0.10 percentage points returns the native `MktBrokersFeeUnexpected2` error for personal and corporation wallets.

The native Regional Market and local Station and System ask views include eligible Upwell orders. New buy and sell orders
use existing Procurement, Marketing, Visibility and Daytrading rules. Immediate remote purchases require regional access
and deliver at the selling location. Items already at an Upwell market can fulfill bids at that location. Cancelled and
expired buy orders release ISK escrow, while unsold goods return to the selling location. An offline module hides the book
and blocks new trading until it returns to service. On destruction or completed unanchoring, Eden closes orders within
the structure departure transaction, publishes order and wallet updates after commit, and includes returned sell escrow
in the structure's asset safety or loot rules.

Structure and station IDs share the existing 64-bit SQLite market location columns and native Blue descriptors. Schema 268
adds the market fee profile table. Regional, system and station summary caches retain the shared NPC-station results and
merge Upwell results only after applying the reader's current permissions. NPC demand and courier automation continue to
use catalog stations.

## Client evidence

Build **3662168** `code.ccp` SHA-256 `37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`.
The pinned `marketsvc.pyj` uses `GetOrders(typeID)` for regional details, `GetStationAsks()` and `GetSystemAsks()` for
local best asks, and `PlaceBuyOrder`, `BuyMultipleItems`, `PlaceMultiSellOrder`, `ModifyCharOrder` and `CancelCharOrder`
with the corresponding station or structure ID. `SkipBidDueToStructureRestrictions` forces a sell from a structure
to use a bid at that structure. `GetMarketTaxAtStructure` reads the percentage from
`structureSettings.CharacterGetService(structureID, SERVICE_MARKET)`. The fee calculations follow `marketutil/brokerFee.pyj`,
`marketutil/skilllimits.pyj`, `marketutil/const.pyj`, `structures/settings.pyj` and `appConst.pyj` in the same build.

EVE.js **261108.1** `marketProxyService.js` SHA-256 `f457cb1b181ceb570a5fa346c718d71a7ce7b84b8734c88cee7f2546a8ce175b`
provides a comparison for order filtering and owner credits. Its `marketRules.js` SHA-256
`3891fedb315d5ff92e841f85458d3362f7631894e2000d2f8f658a40a145905d` confirms the minimum surcharge and separate fee components.
The existing row codec follows [Carbon Blue af0d65b](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp).
[CCP broker fee and sales tax](https://support.eveonline.com/hc/en-us/articles/203218962-Broker-Fee-and-Sales-Tax) ·
[EVE University Upwell structure services](https://wiki.eveuniversity.org/Upwell_structure#Upwell_Structure_Services)

## Automated validation

Four exact Upwell and structure service cases passed in 15.20 seconds. They cover broker fees and owner credits,
private book filtering, rejected offline trades, a checkpoint reopen, settlement at the structure, PLEX vault
withdrawal, fuel use, and release of sell and buy escrow on unanchoring. The follow-up unanchoring check passed
with the native market monitor observing the committed order notifications. The stale-quote check passed in
18.42 seconds and covers all six combinations of personal or corporation funding and buy, sell or PLEX placement.

## Live acceptance

Not performed; agent client testing is disabled.
