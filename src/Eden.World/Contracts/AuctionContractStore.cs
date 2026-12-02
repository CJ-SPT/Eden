using Eden.Data.World.Contracts;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.World.Catalog;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Contracts;

internal sealed partial class PilotContractStore
{
    public void Bid(long pilotId, long contractId, long amountCents, bool forCorporation = false) =>
        Write(
            (world, catalog) =>
            {
                var pilot = Pilot(world, pilotId);
                var contract = Contract(world, pilotId, contractId);
                var corporation = forCorporation ? RequireManager(world, pilotId) : null;
                long bidder = corporation?.Id ?? pilotId;
                int? key = corporation is null ? null : ContractWallet(world, pilotId, corporation);
                long now = Now;
                if (
                    contract.Type != ContractType.Auction
                    || IssuerOwner(contract) == bidder
                    || (!IsAssigned(world, contract, pilot) && (!Public(contract) || CanManageIssuer(world, contract, pilotId)))
                    || contract.Status != ContractStatus.Outstanding
                    || contract.Expires <= now
                )
                {
                    throw new InvalidDataException("This auction is unavailable for bidding.");
                }
                AuctionRules.CheckBid(contract.PriceCents, contract.CurrentBidCents, contract.BuyoutCents, amountCents);
                long previousAmount = contract.CurrentBidCents;
                long previous = AcceptorOwner(contract);
                // A leading bidder only tops up the existing hold. A replacement bidder
                // funds its whole bid before the previous hold is returned atomically.
                bool sameWallet = previous == bidder && contract.AcceptorWalletKey == key;
                long debit = sameWallet ? amountCents - previousAmount : amountCents;
                PayParty(world, contract, bidder, key, MarketDefinitions.SccCorporationId, WalletEntryType.ContractAuctionBid, -debit, now);
                if (previous != 0 && !sameWallet)
                {
                    PayAcceptor(
                        world,
                        contract,
                        MarketDefinitions.SccCorporationId,
                        WalletEntryType.ContractAuctionBidRefund,
                        previousAmount,
                        now
                    );
                    if (previous != bidder)
                    {
                        ChangeParty(world, contract, issuer: false, ContractChangeKind.AuctionOutbid, [], balance: true);
                    }
                }
                world.Add(
                    new SavedContractBid
                    {
                        ContractId = contractId,
                        BidderId = pilotId,
                        BidderCorporationId = corporation?.Id,
                        AmountCents = amountCents,
                        Time = now,
                    }
                );
                contract.CurrentBidCents = amountCents;
                SetAcceptor(contract, pilotId, corporation, key);
                bool buyout = amountCents == contract.BuyoutCents;
                IReadOnlyList<InventoryChange> delivered = [];
                if (buyout)
                {
                    // Native collection buttons become available once dateExpired passes.
                    // A buyout delivers goods immediately; the issuer still claims proceeds.
                    contract.Expires = now;
                    contract.Accepted = now;
                    delivered = DeliverAuctionGoods(world, catalog, contract, pilotId);
                    contract.WinnerCollected = true;
                    contract.Status = ContractStatus.FinishedContractor;
                    ChangeParty(world, contract, issuer: true, ContractChangeKind.AuctionBuyout, []);
                }
                else
                {
                    contract.Expires = AuctionRules.ExpiryAfterBid(now, contract.Expires);
                }
                ChangeParty(
                    world,
                    contract,
                    issuer: false,
                    buyout ? ContractChangeKind.AuctionBuyout : ContractChangeKind.AuctionBid,
                    delivered,
                    balance: true
                );
                return true;
            }
        );

    public void FinishAuction(long pilotId, long contractId, bool issuer) =>
        Write(
            (world, catalog) =>
            {
                var contract = Contract(world, pilotId, contractId);
                long now = Now;
                if (
                    contract.Type != ContractType.Auction
                    || contract.AcceptorId is not { } winner
                    || contract.Expires > now
                    || !(issuer ? CanManageIssuer(world, contract, pilotId) : CanManageAcceptor(world, contract, pilotId))
                    || contract.Status
                        is not (
                            ContractStatus.Outstanding
                            or ContractStatus.FinishedIssuer
                            or ContractStatus.FinishedContractor
                            or ContractStatus.Finished
                        )
                )
                {
                    throw new InvalidDataException("Only the issuer or winning bidder can collect an ended auction.");
                }
                if (issuer ? contract.IssuerCollected : contract.WinnerCollected)
                {
                    return true;
                }
                contract.Accepted ??= contract.Expires;
                if (issuer)
                {
                    ClaimAuctionProceeds(world, contract, now);
                }
                else
                {
                    var delivered = DeliverAuctionGoods(world, catalog, contract, winner);
                    contract.WinnerCollected = true;
                    ChangeParty(world, contract, issuer: false, ContractChangeKind.Reclaimed, delivered);
                }
                contract.Status = (contract.IssuerCollected, contract.WinnerCollected) switch
                {
                    (true, true) => ContractStatus.Finished,
                    (true, false) => ContractStatus.FinishedIssuer,
                    _ => ContractStatus.FinishedContractor,
                };
                if (contract.Status == ContractStatus.Finished)
                {
                    contract.Completed = now;
                    contract.Reclaimed = true;
                    ChangeParty(world, contract, issuer: true, ContractChangeKind.Completed, []);
                    ChangeParty(world, contract, issuer: false, ContractChangeKind.Completed, []);
                }
                return true;
            }
        );

    private static void ClaimAuctionProceeds(WorldAction world, SavedContract contract, long now)
    {
        long tax = Public(contract) ? ContractRules.SalesTax(contract.CurrentBidCents, contract.AuctionAccountingLevel) : 0;
        PayIssuer(world, contract, AcceptorOwner(contract), WalletEntryType.ContractAuctionSold, contract.CurrentBidCents, now);
        PayIssuer(world, contract, MarketDefinitions.SccCorporationId, WalletEntryType.ContractDepositRefund, contract.DepositCents, now);
        PayIssuer(world, contract, MarketDefinitions.SccCorporationId, WalletEntryType.ContractSalesTax, -tax, now);
        contract.SalesTaxCents = tax;
        contract.IssuerCollected = true;
        ChangeParty(world, contract, issuer: true, ContractChangeKind.Reclaimed, [], balance: true);
    }

    private static IReadOnlyList<InventoryChange> DeliverAuctionGoods(
        WorldAction world,
        CatalogDbContext catalog,
        SavedContract contract,
        long winner
    )
    {
        List<InventoryChange> delivered = [];
        long owner = AcceptorOwner(contract);
        var custody = contract.AcceptorCorporationId is null
            ? new ContractCustody(winner, contract.StationId, (int)InventoryFlag.Hangar)
            : CorporateDelivery(owner, contract.StationId);
        var roots = OfferedRoots(world, contract.Id);
        foreach (var entry in world.Set<SavedContractEscrow>().Where(e => e.ContractId == contract.Id).ToArray())
        {
            delivered.Add(
                new(
                    Transfer(world, catalog, entry.ItemId, IssuerOwner(contract), owner, roots.Contains(entry.ItemId) ? custody : null),
                    null
                )
            );
            world.Remove(entry);
        }
        return delivered;
    }

    private static IQueryable<SavedContract> Bidding(WorldAction world, long owner) =>
        world
            .Set<SavedContract>()
            .Where(c =>
                c.Type == ContractType.Auction
                && world
                    .Set<SavedContractBid>()
                    .Any(b => b.ContractId == c.Id && (b.BidderCorporationId ?? b.BidderId) == owner && !b.Dismissed)
            );

    public IReadOnlyList<ContractDetails> Bids(long pilotId, bool forCorporation = false) =>
        Read(
            (world, _) =>
            {
                var pilot = Pilot(world, pilotId);
                if (forCorporation && !IsManager(world, pilotId, pilot.CorporationId))
                {
                    return Array.Empty<ContractDetails>();
                }
                return Bidding(world, forCorporation ? pilot.CorporationId : pilotId)
                    .OrderByDescending(c => c.Id)
                    .AsEnumerable()
                    .Select(c => Details(world, c))
                    .ToArray();
            }
        );

    public void ForgetAuction(long pilotId, long contractId, bool forCorporation = false) =>
        Write(
            (world, _) =>
            {
                Pilot(world, pilotId);
                long owner = forCorporation ? RequireManager(world, pilotId).Id : pilotId;
                var contract = Contract(world, pilotId, contractId);
                if (
                    contract.Type != ContractType.Auction
                    || (AcceptorOwner(contract) == owner && !contract.WinnerCollected && !contract.Reclaimed)
                )
                {
                    throw new InvalidDataException("Collect your winning auction goods before dismissing it.");
                }
                var bids = world
                    .Set<SavedContractBid>()
                    .Where(b => b.ContractId == contractId && (b.BidderCorporationId ?? b.BidderId) == owner)
                    .ToArray();
                if (bids.Length == 0)
                {
                    throw new InvalidDataException("This pilot has no bid on this auction.");
                }
                foreach (var bid in bids)
                {
                    bid.Dismissed = true;
                }
                return true;
            }
        );
}
