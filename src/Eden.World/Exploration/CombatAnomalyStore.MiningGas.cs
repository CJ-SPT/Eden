using Eden.Data.World.Exploration;
using Eden.Data.World.Mining;
using Eden.World.Catalog;
using Eden.World.Mining;
using Eden.World.Runtime.Economy;

namespace Eden.World.Exploration;

internal sealed partial class CombatAnomalyStore
{
    // Frosty reports a delayed response to harvesting, and Snowy Owl reports one at around 500 units removed.
    private const long FrostyGuardDelay = 15 * TimeSpan.TicksPerMinute;
    private const long SnowyOwlResponseQuantity = 500;

    internal static void StartMiningDefenders(WorldAction world, CatalogDbContext catalog, long parent, long now)
    {
        if (Guarded(world, parent) is not { CompletedAt: null, Wave: < 0 } site)
        {
            return;
        }
        if (site.DungeonId == MiningGasGuardCatalog.SnowyOwl)
        {
            long stock = MiningSiteCatalog.Find(site.DungeonId)!.Deposits.Sum(deposit => deposit.Quantity);
            long remaining = world
                .Filter<SavedMiningDeposit>(d => d.SiteId == parent)
                .AsEnumerable()
                .Sum(d => world.Set<WorldAsteroid>().Find(d.Id)?.Quantity ?? 0);
            if (stock - remaining < SnowyOwlResponseQuantity)
            {
                return;
            }
        }
        StartGasDefenders(world, catalog, site, now, harvesting: true);
    }

    private static void StartGasDefenders(WorldAction world, CatalogDbContext catalog, WorldCombatAnomaly site, long now, bool harvesting)
    {
        bool triggeredByMining = site.DungeonId is MiningGasGuardCatalog.Frosty or MiningGasGuardCatalog.SnowyOwl;
        if (
            !world.Settings.NpcPopulation.Pirates
            || triggeredByMining != harvesting
            || site.CompletedAt.HasValue
            || site.Wave >= 0
            || MiningGasGuardCatalog.Find(catalog, site.DungeonId) is null
            || SleeperState(world, site) is not { ActivatedAt: null } state
            || state.ParentSiteId is not long parent
            || world.Set<SavedMiningSite>().Find(parent) is not { ReplaceAt: null } mining
            || mining.ExpiresAt <= now
        )
        {
            return;
        }
        state.ActivatedAt = now;
        state.ExpiresAt = mining.ExpiresAt;
        if (site.DungeonId == MiningGasGuardCatalog.Frosty)
        {
            site.NextWaveAt = checked(now + FrostyGuardDelay);
        }
        else
        {
            NextWave(world, catalog, site, now);
        }
        Invalidate(world, site.SystemId);
    }
}
