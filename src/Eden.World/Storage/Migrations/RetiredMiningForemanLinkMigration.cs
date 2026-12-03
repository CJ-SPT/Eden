using Eden.Data.World.Combat;
using Eden.Data.World.Fittings;
using Eden.Data.World.Industry;
using Eden.Data.World.Inventory;
using Eden.Data.World.Redemption;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Contracts;
using Eden.World.Market;
using Eden.World.Runtime.Economy;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Storage.Migrations;

internal static class RetiredMiningForemanLinkMigration
{
    internal const int Version = 282;

    internal static void Convert(WorldDbContext world, CatalogDbContext catalog, long now)
    {
        var replacements = RetiredMiningForemanLinks.Replacements;
        int[] retired = replacements.Keys.ToArray();
        var action = new SqlWorldAction(world);
        PilotMarketStore.CancelRetiredOrders(action, catalog, retired, now);
        PilotContractStore.ConvertRetiredContracts(action, catalog, retired, replacements, now);
        HypernetStore.ConvertRetiredOffers(action, catalog, retired, replacements, now);
        // Settlement returns escrow using the original identity. Convert the resulting assets in the same startup transaction.
        world.SaveChanges();
        var items = world.Set<OwnedItem>().IgnoreQueryFilters().Where(item => retired.Contains(item.TypeId)).ToArray();
        foreach (var item in items)
        {
            item.TypeId = replacements[item.TypeId];
            if (!InventoryDefinitions.IsFittedSlot(item.FlagId))
            {
                continue;
            }
            // The replacement remains in its slot. It must be onlined against its new skills and burst limits.
            item.Online = false;
            if (world.Set<ActiveFittedModule>().Find(item.Id) is { } cycle)
            {
                world.Remove(cycle);
            }
            if (world.Set<ModuleCooldown>().Find(item.Id) is { } cooldown)
            {
                world.Remove(cooldown);
            }
        }
        var jobs = world
            .Set<IndustryJob>()
            .Where(job =>
                (
                    job.Status == IndustryJobStatus.Installed
                    || job.Status == IndustryJobStatus.Paused
                    || job.Status == IndustryJobStatus.Ready
                ) && (retired.Contains(job.BlueprintTypeId) || retired.Contains(job.ProductTypeId))
            )
            .ToArray();
        foreach (var job in jobs)
        {
            job.BlueprintTypeId = replacements.GetValueOrDefault(job.BlueprintTypeId, job.BlueprintTypeId);
            job.ProductTypeId = replacements.GetValueOrDefault(job.ProductTypeId, job.ProductTypeId);
        }
        var tokens = world
            .Set<SavedRedeemToken>()
            .Where(token =>
                token.State == RedeemTokenState.Pending
                && (token.ExpiresAt == null || token.ExpiresAt > now)
                && retired.Contains(token.TypeId)
            );
        foreach (var token in tokens)
        {
            token.TypeId = replacements[token.TypeId];
        }
        world.SaveChanges();
    }
}
