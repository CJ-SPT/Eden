using Eden.Data.World.Contracts;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Market;

internal sealed partial class HypernetStore
{
    public int SeedQaOffers(long pilotId, int requested)
    {
        if (requested is < 1 or > HypernetRules.MaximumQaRequestCount)
        {
            throw new InvalidDataException("Choose between one and 10,000 HyperNet offers.");
        }
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            throw new InvalidDataException("HyperNet test offers require a running world.");
        }
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        if (
            world.Pilots.Find(pilotId)?.ActiveShip is not { Position: null, StructureId: null, StoredInId: null } ship
            || ship.OwnerId != pilotId
        )
        {
            throw new InvalidDataException("Dock at an NPC station to seed HyperNet offers from your Item Hangar.");
        }
        const int nodes = HypernetRules.MinimumTicketCount;
        const long ticketPrice = (HypernetRules.MinimumPriceIsk + nodes - 1) / nodes;
        int limit = Math.Min(requested, HypernetRules.MaximumQaBatch);
        int stationId = ship.StationId;
        using CatalogDbContext catalog = new(database.CatalogPath);
        int fee = RequiredCores(catalog, ticketPrice * nodes);
        Queue<OwnedItem> prizes = new(QaStock(world, pilotId, stationId, HypernetRules.QaPrizeTypeId, 1, limit));
        Queue<OwnedItem> fees = new(QaStock(world, pilotId, stationId, HypernetRules.CoreTypeId, fee, limit));
        long now = Now;
        int created = 0;
        while (created < limit && prizes.TryPeek(out var prize) && fees.TryPeek(out var cores))
        {
            long prizeId = prize.Id;
            InventoryChange? remainder = null;
            if (prize.Quantity == 1)
            {
                prizes.Dequeue();
            }
            else
            {
                var separated = InventoryPersistence.SplitTransfer(
                    world,
                    catalog,
                    prize,
                    PilotInventoryStore.Read(catalog, prize),
                    stationId,
                    (int)InventoryFlag.Hangar,
                    1
                );
                remainder = separated[0];
                prizeId = separated[1].Item.Id;
            }
            var draft = new HypernetDraft(
                pilotId,
                prizeId,
                HypernetRules.QaPrizeTypeId,
                stationId,
                cores.Id,
                stationId,
                nodes,
                ticketPrice,
                false
            );
            var action = CreateOffer(world, catalog, pilotId, draft, now);
            if (remainder is not null)
            {
                // The newly split unit entered custody in this transaction. Only the source stack was visible in the hangar.
                action = action with
                {
                    InventoryChanges = [remainder, action.InventoryChanges[1]],
                };
            }
            Publish(world, HypernetUpdateKind.Created, action);
            if (cores.Quantity < fee)
            {
                fees.Dequeue();
            }
            created++;
        }
        world.Commit();
        return created;
    }

    private static IEnumerable<OwnedItem> QaStock(WorldAction world, long pilotId, int station, int type, int quantity, int limit) =>
        world
            .Filter<OwnedItem>(item => item.OwnerId == pilotId && item.LocationId == station)
            .Where(item =>
                item.TypeId == type
                && item.FlagId == (int)InventoryFlag.Hangar
                && item.Quantity >= quantity
                && !item.Singleton
                && !item.Online
                && item.BlueprintRuns == -1
                && item.MaterialEfficiency == 0
                && item.TimeEfficiency == 0
                && item.VolumeOverride == null
                && item.CrystalDamage == 0
            )
            .OrderBy(item => item.Id)
            .AsEnumerable()
            .Where(item => world.Set<SavedContractEscrow>().Find(item.Id) is null && world.ContainedInventoryIds(item.Id).Count == 0)
            .Take(limit);
}
