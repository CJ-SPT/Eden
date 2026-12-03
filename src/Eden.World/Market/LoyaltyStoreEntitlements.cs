using Eden.Data.World.Market;
using Eden.Gameplay.Market;
using Eden.Gameplay.Redemption;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Market;

[Injectable]
internal sealed class LoyaltyStoreEntitlements(WorldDatabase database) : IAnalysisKreditWallet, IShipEmblemLicenses
{
    public long Balance(long pilotId) =>
        WorldActionScope.Inspect(database, world => world.Set<SavedAnalysisKreditWallet>().Find(pilotId)?.Balance ?? 0);

    public long Grant(long pilotId, long amount)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        if (!world.PilotExists(pilotId))
        {
            throw new InvalidDataException("Unknown Analysis Kredit wallet owner.");
        }
        var wallet =
            world.Set<SavedAnalysisKreditWallet>().Find(pilotId) ?? world.Add(new SavedAnalysisKreditWallet { PilotId = pilotId }).Entity;
        wallet.Balance = CurrencyRewardRules.Credit(wallet.Balance, amount);
        transaction.Commit();
        return wallet.Balance;
    }

    public IReadOnlyList<ShipEmblemLicense>? ReadOwned(long accountId, long pilotId) =>
        WorldActionScope.Inspect(
            database,
            world =>
                world.Pilots.Find(pilotId)?.AccountId == accountId
                    ? world
                        .Filter<SavedShipEmblemLicense>(row => row.PilotId == pilotId)
                        .OrderBy(row => row.HullTypeId)
                        .ThenBy(row => row.Kind)
                        .Select(row => new ShipEmblemLicense(row.HullTypeId, row.Kind))
                        .ToArray()
                    : null
        );
}
