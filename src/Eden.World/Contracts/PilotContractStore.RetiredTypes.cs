using Eden.Data.World.Contracts;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Market;
using Eden.World.Catalog;
using Eden.World.Runtime.Economy;

namespace Eden.World.Contracts;

internal sealed partial class PilotContractStore
{
    internal static void ConvertRetiredContracts(
        WorldAction world,
        CatalogDbContext catalog,
        int[] typeIds,
        IReadOnlyDictionary<int, int> replacements,
        long now
    )
    {
        var manifests = world.Filter<SavedContractItem>(item => typeIds.Contains(item.TypeId)).ToLookup(item => item.ContractId);
        Dictionary<long, SavedContract> cancelled = [];
        foreach (long id in manifests.Select(manifest => manifest.Key))
        {
            if (world.Set<SavedContract>().Find(id) is not { Reclaimed: false } contract)
            {
                continue;
            }
            if (!CanCancel(contract))
            {
                ConvertEscrowedManifest(world, catalog, manifests[id], replacements);
                continue;
            }
            List<SavedContract> chain = [contract];
            var enclosing = EnclosingContract(world, contract);
            while (enclosing is not null && CanCancel(enclosing))
            {
                chain.Add(enclosing);
                enclosing = EnclosingContract(world, enclosing);
            }
            if (enclosing is null)
            {
                foreach (var entry in chain)
                {
                    cancelled.TryAdd(entry.Id, entry);
                }
            }
            else
            {
                // A partially collected auction can still owe the winner this intact package.
                ConvertEscrowedManifest(world, catalog, manifests[id], replacements);
            }
        }
        // A forwarding contract is created after the enclosed courier contract.
        foreach (var contract in cancelled.Values.OrderByDescending(c => c.Id))
        {
            if (contract.Status == ContractStatus.InProgress && contract.Type == ContractType.Courier)
            {
                if (contract.PackageId is long packageId)
                {
                    if (world.Set<OwnedItem>().FindUnfiltered(new(packageId)) is { TypeId: CourierRules.PackageType } package)
                    {
                        world.Remove(package);
                    }
                    if (world.Set<SavedContractEscrow>().Find(packageId) is { } forwarding)
                    {
                        world.Remove(forwarding);
                    }
                }
                PayAcceptor(
                    world,
                    contract,
                    MarketDefinitions.SccCorporationId,
                    WalletEntryType.ContractCollateralRefund,
                    contract.CollateralCents,
                    now
                );
                ChangeParty(world, contract, issuer: false, ContractChangeKind.Reclaimed, [], balance: true);
            }
            else if (contract.Type == ContractType.Auction && contract.AcceptorId is not null)
            {
                PayAcceptor(
                    world,
                    contract,
                    MarketDefinitions.SccCorporationId,
                    WalletEntryType.ContractAuctionBidRefund,
                    contract.CurrentBidCents,
                    now
                );
                ChangeParty(world, contract, issuer: false, ContractChangeKind.Reclaimed, [], balance: true);
            }
            PayIssuer(
                world,
                contract,
                MarketDefinitions.SccCorporationId,
                WalletEntryType.ContractDepositRefund,
                contract.DepositCents,
                now
            );
            Reclaim(world, catalog, contract, now, notifyInventory: false);
            contract.Status = ContractStatus.Cancelled;
            contract.PackageId = null;
            world.SaveChanges();
        }
    }

    private static bool CanCancel(SavedContract contract) =>
        !contract.Reclaimed && contract.Status is ContractStatus.Outstanding or ContractStatus.Rejected or ContractStatus.InProgress;

    private static SavedContract? EnclosingContract(WorldAction world, SavedContract contract) =>
        contract.Status == ContractStatus.InProgress
        && contract.PackageId is long packageId
        && world.Set<SavedContractEscrow>().Find(packageId) is { } forwarding
            ? world.Set<SavedContract>().Find(forwarding.ContractId)
            : null;

    private static void ConvertEscrowedManifest(
        WorldAction world,
        CatalogDbContext catalog,
        IEnumerable<SavedContractItem> manifest,
        IReadOnlyDictionary<int, int> replacements
    )
    {
        foreach (var item in manifest)
        {
            if (!item.Offered || world.Set<SavedContractEscrow>().Find(item.ItemId)?.ContractId != item.ContractId)
            {
                continue;
            }
            var replacement = catalog.RequireItem(replacements[item.TypeId]);
            item.TypeId = replacement.Id;
            item.GroupId = replacement.GroupId;
            item.CategoryId = replacement.CategoryId;
        }
    }
}
