# HyperNet Relay

## Native offer and ticket workflows

Build **3662168** exposes `raffleProxy` through `raffles/client/raffle_service.pyj`. Eden handles the account availability
check, global offer browse, filtered browse, detail links, active tickets, cursor-paged personal history, and personal
and item price statistics. Native ticket and offer subscriptions receive committed changes. The selected pilot can
create an offer, buy one numbered HyperNode or a batch of random available HyperNodes, and claim a prize from its origin
station. Browse returns the newest matching public offers first. Private offers can be opened by their opaque
`hyperNet:` link.

| Workflow | Calls and events |
| --- | --- |
| Availability | `AmIBanned()` and the Macho session `countryCode` |
| Discovery | `Grab()`, `FilteredGrab(filters=..., constraints=..., size=...)`, `GetRaffle(raffleID)` |
| History and statistics | `GetMyRaffleHistory(running_id=...)`, `GetMyActiveTickets()`, `GetCreatedParticipated()`, `GetActiveHistoricPrices(typeID)` |
| Listing and purchase | `CreateRaffle(creationData)`, `BuyTicket(raffleID, number)`, `BuyRandomTickets(raffleID, count)`, `AwardItem(raffleID)` |
| Live updates | `SubscribeToTickets()`, `UnSubscribeFromTickets()`, `SubscribeToRaffle(raffleID)`, `UnsubscribeFromRaffle(raffleID)` |
| Notices | `OnRaffleCreatedServer`, `OnTicketsUpdatedServer`, `OnRaffleUpdatedServer`, `OnRaffleFinishedServer` |

The client sends the new-style `raffles.common.raffle_data.RaffleCreationData` object. The Blue decoder admits only its
inert field dictionary. Eden derives location and ownership from the authenticated pilot and existing inventory data.
Offer and ticket replies expose the attributes read by the client using native KeyVal objects. Offer IDs are text,
ticket indices are zero-based, durations use Windows FILETIME, and `GetMyRaffleHistory` returns a `(list, pageSize)`
tuple. `CreateRaffle` returns the offer ID before the asynchronous creation event. Synchronous failures return native
raffle exceptions. Local accounts provide the non-geographic country value `ZZ` so the client's availability gate opens.

## Custody, refunds, and acquisition

The resident market verifies the pinned eligibility lists **36**, **133**, **134**, and **142**. It accepts one valid
personal hangar item at an NPC station outside Triglavian space and preserves the identity and instance state of blueprint
copies and mutated items throughout escrow. It consumes HyperCores **52568** according to the native five-percent fee
and PLEX reference price. The number of HyperNodes is **8**, **16**, **48**, or **512**. Tokens, item custody, wallet
journals, and offer state change under the same world owner. A blueprint committed to an industry job stays with that job.

Eden draws one random paid node when the last node sells. The seller receives the proceeds less five-percent sales tax.
The winner can claim the original item into their personal hangar at the origin station. Expiration at exactly three days
returns an unsold prize to its seller and refunds the ticket holders. The HyperCore fee is consumed when the offer opens.
The checkpoint retains custody, the deadline, the purchased nodes, the draw, and delivery status. The inbox uses native
types **243–245**, and the personal wallet uses the native HyperNet references **143–146**. Pilots with live offers,
active tickets, or a prize to claim must settle those commitments before biomass.

HyperCores can be traded on the market. The Eden New Eden Store publishes a local pack of ten HyperCores for one vault
PLEX and delivers it through account redemption. The store offer identity and the pack size are Eden policy.

## Inventory-backed QA seeding

The Insider tool sends `raffleMgr.QA_SeedRaffles(count)` with one integer from 1 to 10,000. An authenticated QA or GM
using a selected pilot docked at an eligible NPC station can create up to 64 offers per request using that pilot's
plain Tritanium and HyperCores in the station hangar. Each offer escrows one unit of Tritanium, consumes the standard
HyperCore fee, and lists eight HyperNodes at 125 ISK each. The reply integer reports the number created, including
zero if owned stock cannot fund an offer. Public listings, seller notifications, paid purchases, custody, cancellation
by expiry at three days, refunds and completed draws use the same resident lifecycle as other HyperNet offers.

## Evidence

Inert inspection used the build **3662168** source export from original `code.ccp`, SHA-256
`37fb2af4fa0ec5c8fa320f34cd28c8b7dbf4917418336b38cba20a7860db0368`. The relevant members are
`raffles/client/raffle_service.pyj`, `storage.pyj`, `create/controller.pyj`, `browse/filter_controller.pyj`, `link.pyj`,
`raffles/common/raffle_data.pyj`, `raffle.pyj`, `ticket.pyj`, `util.pyj`, `const.pyj` and `errors.pyj`, plus
`eve/common/lib/appConst.pyj` and `eve/common/script/util/notificationUtil.pyj`. The catalog records verify the four
eligibility lists and HyperCore type.

The stock QA caller is `raffles/client/insider.pyj`, decompressed SHA-256
`952cabdf1083881331831121ef4eb4af87eff1fb7354bb4f4656f381ea3fb530`. The EVE.js 261130.2 implementations of
`raffleMgrService.js`, `raffleRuntime.js` and `raffleSeedManager.js` corroborate the role gate and count reply. Their
SHA-256 values are `a4d6b37a6281da3383c7bfdc8d0bcfa4776447fe06dc318fb5c9b82bebba1a97`,
`92e71764dbd4249953a6dda6f57178a97b2bba1743291089dd0b2e581507aadc` and
`d99df3ec7791ed0eaeeed4a4008bd8969abb78cdbaed736a2a9bca94da2df438` respectively.
[EVE.js transport reference](https://github.com/evejs-emu/evejs/tree/a57aa32437710af8e2eb2e1360fbc88b8b65c42f/server/src/services/raffles) ·
[Carbon Blue NEWOBJ and reduction](https://github.com/carbonengine/blue/blob/af0d65b29f951260ea09140ca11adf5d40566997/src/Marshal.cpp) ·
[CCP HyperNet Relay](https://support.eveonline.com/hc/en-us/articles/360010743940-HyperNet-Relay) ·
[EVE University HyperNet Relay](https://wiki.eveuniversity.org/HyperNet_Relay)

## Automated validation

`HypernetTests` exercises native creation and notification, filtered and private discovery, numbered and random ticket
purchases, rejected duplicate tickets, settlement and prize claim across a checkpoint, exact expiry and a single
refund across a checkpoint, job and biomass eligibility, and the New Eden Store purchase and redemption of HyperCores.
`TypedSessionTests.AccountAndLoginSessionKeepDictionaryOrderAndNumericValues` verifies the local session country value.

The exact filter matched `HypernetTests.NativeQaSeedSpendsOwnedStockAndExpiresPersistedOffersWithoutMintingPrizes`,
`NativeRelaySettlesOneWinnerAndPreservesPrizesAcrossCheckpoint`, and
`PrivateLinkedOfferRefundsAtExactDeadlineOnceAndReturnsOriginalItem`. Isolated validation passed **3/3** with a 13.90s
build and 13.91s test run.

**Live acceptance.** Not performed; agent client testing is disabled.

**Optional maintainer checks.** None.
