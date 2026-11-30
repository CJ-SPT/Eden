using Eden.Data.World.Characters;
using Eden.Data.World.Contracts;
using Eden.Data.World.Inventory;
using Eden.Data.World.Loot;
using Eden.Data.World.Mining;
using Eden.Data.World.Planetary;
using Eden.Data.World.Structures;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Information;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Planetary;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Exploration;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;

namespace Eden.World.Information;

internal sealed partial class PilotInformationStore
{
    // Build 3662168 shipscan.py reads the signed inventory singleton markers for blueprints.
    private const int OriginalBlueprintScanQuantity = -1;
    private const int CopiedBlueprintScanQuantity = -2;

    private sealed record CargoScanContainer(
        int SystemId,
        int TypeId,
        SpacePosition Position,
        long ExpiresAt,
        PirateExplorationStore.ExplorationContainerAccess? Exploration = null
    );

    private static CargoScanContainer? FindCargoScanTarget(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        long targetId,
        long now
    )
    {
        if (HackingRules.IsContainer(targetId))
        {
            var target = PirateExplorationStore.AccessSiteContainer(world, catalog, pilot, targetId, now);
            if (target.Profile.WormholeClass > 0 && world is not EconomyTransaction)
            {
                throw new InvalidDataException("Sleeper cache scans require the resident world.");
            }
            return new(target.Site.SystemId, target.Object.TypeId, target.Object.Position, target.Site.ExpiresAt, target);
        }
        return FindCargoScanContainer(world, targetId);
    }

    private static CargoScanContainer? FindCargoScanContainer(WorldAction world, long targetId)
    {
        if (world.Set<WorldWreck>().Find(targetId) is { } wreck)
        {
            return new(wreck.SystemId, wreck.TypeId, new(wreck.X, wreck.Y, wreck.Z), wreck.ExpiresAt);
        }
        if (JetcanRules.IsJetcan(targetId) && world.Set<SavedJetcan>().Find(targetId) is { } can)
        {
            return new(can.SystemId, JetcanRules.TypeId, new(can.X, can.Y, can.Z), can.ExpiresAt);
        }
        if (AssetSafetyRules.IsLootContainer(targetId) && world.Set<SavedStructureLoot>().Find(targetId) is { } loot)
        {
            return new(loot.SystemId, AssetSafetyRules.HangarContainerType, new(loot.X, loot.Y, loot.Z), loot.ExpiresAt);
        }
        if (PlanetaryRules.IsLaunch(targetId) && world.Set<SavedPlanetaryLaunch>().Find(targetId) is { } launch)
        {
            return new(launch.SystemId, PlanetaryRules.LaunchContainerType, new(launch.X, launch.Y, launch.Z), launch.ExpiresAt);
        }
        if (CargoContainerDeployment.Find(world, targetId) is { } target)
        {
            var (deployed, item) = target;
            return new(
                deployed.SystemId,
                item.TypeId,
                new(deployed.X, deployed.Y, deployed.Z),
                CargoContainerDeployment.EffectiveExpiry(deployed) ?? long.MaxValue
            );
        }
        return null;
    }

    private static CargoScan ReadCargoScan(WorldAction world, CatalogDbContext catalog, long targetId, CargoScanContainer? container)
    {
        var exploration = container?.Exploration;
        if (exploration is { Container.Hacked: false })
        {
            return new(targetId, PreviewExplorationCargo(world, catalog, exploration));
        }
        var cargo = world
            .Filter<OwnedItem>(item => item.LocationId == targetId)
            .AsEnumerable()
            .Where(item =>
                (exploration is null || item.OwnerId == exploration.Container.OwnerId)
                && (ShipHoldRules.Definition(item.FlagId) is not null || container is not null && IsContainerContent(item.FlagId))
            )
            .OrderBy(item => item.Id)
            .SelectMany(item => CargoScanRows(world, catalog, item));
        if (exploration is not null)
        {
            return new(targetId, cargo.ToArray());
        }
        var npcCargo = world
            .Filter<WorldNpcMiningCargo>(row => row.NpcId == targetId && row.Quantity > 0)
            .OrderBy(row => row.TypeId)
            .Select(row => new ScanItem(row.TypeId, checked((int)row.Quantity)))
            .ToArray();
        var storedShips = world
            .Filter<Ship>(ship => ship.StoredInId == targetId)
            .OrderBy(ship => ship.Id)
            .Select(ship => new ScanItem(ship.TypeId, 1))
            .ToArray();
        return new(targetId, cargo.Concat(npcCargo).Concat(storedShips).ToArray());
    }

    private static ScanItem[] PreviewExplorationCargo(
        WorldAction world,
        CatalogDbContext catalog,
        PirateExplorationStore.ExplorationContainerAccess exploration
    )
    {
        var rewards = PirateExplorationStore
            .ProjectLoot(catalog, exploration.Container, exploration.Profile, world is EconomyTransaction)
            .ToArray();
        var stacks = rewards
            .Where(reward => reward.BlueprintRuns is null)
            .GroupBy(reward => reward.TypeId)
            .Select(group => new ScanItem(group.Key, group.Sum(reward => reward.Quantity)));
        var copies = rewards
            .Where(reward => reward.BlueprintRuns is not null)
            .Select(reward =>
                CargoScanItem(reward.TypeId, (int)InventoryCategory.Blueprint, reward.Quantity, true, reward.BlueprintRuns!.Value)
            );
        return stacks.Concat(copies).ToArray();
    }

    private static bool IsContainerContent(int flag) =>
        flag is (int)InventoryFlag.None or (int)InventoryFlag.Locked or (int)InventoryFlag.Unlocked;

    private static IEnumerable<ScanItem> CargoScanRows(WorldAction world, CatalogDbContext catalog, OwnedItem item)
    {
        if (item.TypeId == CourierRules.PackageType && world is EconomyTransaction && CourierCargoScanRows(world, item) is { } contents)
        {
            return contents;
        }
        var type = catalog.FittingType(item.TypeId);
        if (!CargoContainerAssemblyRules.IsContainer(item.TypeId, type?.GroupId ?? 0))
        {
            return [CargoScanItem(item.TypeId, type?.CategoryId ?? 0, item.Quantity, item.Singleton, item.BlueprintRuns)];
        }
        return world
            .Filter<OwnedItem>(child => child.LocationId == item.Id && child.OwnerId == item.OwnerId)
            .AsEnumerable()
            .Where(child => IsContainerContent(child.FlagId))
            .OrderBy(child => child.Id)
            .Select(child =>
                CargoScanItem(
                    child.TypeId,
                    catalog.FittingType(child.TypeId)?.CategoryId ?? 0,
                    child.Quantity,
                    child.Singleton,
                    child.BlueprintRuns
                )
            );
    }

    private static ScanItem[]? CourierCargoScanRows(WorldAction world, OwnedItem package)
    {
        if (
            !package.Singleton
            || package.Quantity != 1
            || world.Filter<SavedContract>(row => row.PackageId == package.Id).SingleOrDefault()
                is not { Type: ContractType.Courier, Status: ContractStatus.InProgress or ContractStatus.Failed } courier
        )
        {
            return null;
        }
        // An accepted package points to escrow by identity. Its manifest roots are the complete first layer.
        // Child rows can contain fitted hardware or other contents that the scanner must not disclose.
        var cargo = world
            .Filter<SavedContractItem>(row => row.ContractId == courier.Id && row.Offered && row.ParentId == null && row.Quantity > 0)
            .OrderBy(row => row.Id)
            .AsEnumerable()
            .Where(row => world.Set<SavedContractEscrow>().Find(row.ItemId)?.ContractId == courier.Id)
            .Select(row => CargoScanItem(row.TypeId, row.CategoryId, row.Quantity, row.Singleton, row.BlueprintRuns))
            .ToArray();
        return cargo.Length == 0 ? null : cargo;
    }

    private static ScanItem CargoScanItem(int typeId, int categoryId, int quantity, bool singleton, int blueprintRuns) =>
        new(
            typeId,
            singleton && categoryId == (int)InventoryCategory.Blueprint
                ? blueprintRuns >= 0
                    ? CopiedBlueprintScanQuantity
                    : OriginalBlueprintScanQuantity
                : quantity
        );
}
