using Eden.Data.World.Contracts;
using Eden.Data.World.Structures;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Market;
using Eden.World.Catalog;
using Eden.World.Runtime.Economy;
using Eden.World.Structures;

namespace Eden.World.Contracts;

internal sealed partial class PilotContractStore
{
    internal static void CloseStructureContracts(EconomyTransaction world, CatalogDbContext catalog, SavedStructure structure, long now)
    {
        long location = structure.Id;
        var contracts = world
            .Filter<SavedContract>(c => c.StationId == location && !c.Reclaimed)
            .Concat(world.Filter<SavedContract>(c => c.EndStationId == location && c.StationId != location && !c.Reclaimed))
            .OrderBy(c => c.Id)
            .ToArray();
        bool changed = false;
        foreach (var contract in contracts)
        {
            if (contract.Status == ContractStatus.InProgress && contract.EndStationId == location)
            {
                if (AssetSafetyStore.SafetyEnabled(catalog, structure.SystemId))
                {
                    var destination = ContractLocation.Resolve(
                        world,
                        catalog,
                        AssetSafetyStore.NearestStation(catalog, structure.SystemId)
                    );
                    contract.EndStationId = destination.StationId;
                    contract.EndSystemId = destination.SystemId;
                    contract.EndConstellationId = destination.ConstellationId;
                    contract.EndRegionId = destination.RegionId;
                }
                else
                {
                    SettleCourierFailure(world, catalog, contract, now);
                }
            }
            else if (contract.Type == ContractType.Auction && contract.AcceptorId is { } winner && contract.Expires <= now)
            {
                if (!contract.WinnerCollected)
                {
                    DeliverAuctionGoods(world, catalog, contract, winner);
                    contract.WinnerCollected = true;
                }
                if (!contract.IssuerCollected)
                {
                    ClaimAuctionProceeds(world, contract, now);
                }
                contract.Accepted ??= contract.Expires;
                contract.Status = ContractStatus.Finished;
                contract.Completed = now;
                contract.Reclaimed = true;
                ChangeParty(world, contract, true, ContractChangeKind.Completed, []);
                ChangeParty(world, contract, false, ContractChangeKind.Completed, []);
            }
            else if (contract.Status is ContractStatus.Outstanding or ContractStatus.Rejected)
            {
                if (contract.Type == ContractType.Auction && contract.AcceptorId is not null)
                {
                    PayAcceptor(
                        world,
                        contract,
                        MarketDefinitions.SccCorporationId,
                        WalletEntryType.ContractAuctionBidRefund,
                        contract.CurrentBidCents,
                        now
                    );
                    ChangeParty(world, contract, false, ContractChangeKind.AuctionOutbid, [], balance: true);
                }
                Reclaim(world, catalog, contract, now, notifyInventory: contract.StationId != location);
            }
            else
            {
                continue;
            }
            changed = true;
        }
        if (changed)
        {
            world.ContractsChanged();
        }
    }
}
