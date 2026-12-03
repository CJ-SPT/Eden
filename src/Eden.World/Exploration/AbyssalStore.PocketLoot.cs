using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Exploration;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Information;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;

namespace Eden.World.Exploration;

internal sealed partial class AbyssalStore
{
    private static void SpawnExtractionNodes(CatalogDbContext catalog, WorldAction world, SavedAbyssalRun run, int room, long now)
    {
        int count = AbyssalLootRules.ExtractionCount(run.Tier, room, run.Seed);
        for (int index = 0; index < count; index++)
        {
            SpawnRoomNpc(
                world,
                catalog,
                run,
                now,
                AbyssalLootRules.ExtractionType(run.Tier, room, index, run.Seed),
                AbyssalLootRules.FirstExtractionSlot + index,
                NpcRole.MissionStructure,
                AbyssalLootRules.ExtractionPosition(room, index, run.Seed)
            );
        }
    }

    private static void DropPocketLoot(WorldAction world, CatalogDbContext catalog, WorldNpc npc, Pilot pilot, long now)
    {
        bool extraction = AbyssalLootRules.IsExtraction(npc.TypeId);
        if (!extraction && npc.TypeId is not (AbyssalRules.CacheType or AbyssalRules.CooperativeCacheType))
        {
            return;
        }
        var run = world.Set<SavedAbyssalRun>().Find(npc.EncounterId);
        if (run is null || run.Status != (int)AbyssalStatus.Active || run.ExpiresAt <= now)
        {
            return;
        }
        int room = npc.SpawnSlot / AbyssalRules.ObjectsPerRun;
        int slot = npc.SpawnSlot % AbyssalRules.ObjectsPerRun;
        long id = checked(WreckDefinitions.FirstWreckId + npc.Id - NpcEncounterDefinitions.FirstNpcId);
        if (world.Set<WorldWreck>().Find(id) is not null)
        {
            return;
        }
        IReadOnlyList<AbyssalReward> rewards = extraction
            ? AbyssalLootRules.ExtractionRewards(run.Tier, (AbyssalMode)run.Mode, room, slot, run.Seed, npc.TypeId)
            : AbyssalLootCatalog.Rewards(catalog, run, room, now);
        long? wreckType = catalog.Require(CatalogData.Client.Types, (long)npc.TypeId).WreckTypeID;
        var wreck = wreckType is long type
            ? catalog.RequireItem(checked((int)type))
            : throw new InvalidDataException("Missing Abyssal wreck.");
        string? salvage = null;
        if (!extraction && run.ContentVersion > 0)
        {
            int amount = 1 + run.Tier / 3;
            ScanItem[] materials = [new(AbyssalLootRules.CrystallineIsogen, amount), new(AbyssalLootRules.ZeroPointCondensate, amount)];
            salvage = JsonSerializer.Serialize(materials);
        }
        world.Add(
            new WorldWreck
            {
                Id = id,
                NpcId = npc.Id,
                OwnerId = pilot.Id,
                CorporationId = pilot.CorporationId,
                TypeId = wreck.Id,
                SystemId = run.SystemId,
                Name = wreck.Name,
                X = npc.X,
                Y = npc.Y,
                Z = npc.Z,
                CreatedAt = now,
                ExpiresAt = run.ExpiresAt,
                SalvageJson = salvage,
            }
        );
        foreach (var reward in rewards)
        {
            _ = catalog.RequireItem(reward.TypeId);
            world.Add(
                new OwnedItem
                {
                    Id = InventoryPersistence.NextId(world),
                    OwnerId = pilot.Id,
                    LocationId = id,
                    FlagId = (int)InventoryFlag.Cargo,
                    TypeId = reward.TypeId,
                    Quantity = reward.Quantity,
                    Singleton = reward.BlueprintRuns is not null,
                    BlueprintRuns = reward.BlueprintRuns ?? -1,
                }
            );
        }
    }
}
