using Eden.Data.World.Inventory;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;

namespace Eden.World.Capsuleers;

internal sealed partial class CapsuleerMiner
{
    private readonly record struct PreparedLaser(string Revision, long Ship, int Type, long Item);

    private readonly record struct PreparedReach(string Revision, long Ship, long Station, long Item, double Range);

    private PreparedLaser? _preparedLaser;
    private PreparedReach? _preparedReach;

    private long[] MiningOreAboard(WorldAction world, CatalogDbContext catalog) =>
        world
            .Filter<OwnedItem>(item => item.OwnerId == pilotId && item.LocationId == Pilot.ShipId)
            .AsEnumerable()
            .Where(item =>
                ShipHoldRules.IsHold(item.FlagId) && catalog.FittingType(item.TypeId)?.CategoryId == AsteroidDefinitions.Category
            )
            .Select(item => item.Id)
            .Order()
            .ToArray();

    private void PrepareMiningLaser(MiningLaserType laser)
    {
        var world = _operation.World;
        var catalog = _operation.Catalog;
        int type = (int)laser;
        string? revision = world.FitRevision(pilotId);
        var selected = FindMiningLaser(world, type, revision);
        if (selected is null)
        {
            var kit =
                world
                    .Filter<OwnedItem>(item => item.OwnerId == pilotId && item.LocationId == Pilot.DockedLocationId && item.TypeId == type)
                    .AsEnumerable()
                    .MinBy(item => item.Id)
                ?? throw new InvalidDataException("Waiting for a mining laser.");
            PilotFittingStore.Fit(world, catalog, pilotId, [kit.Id], Pilot.DockedLocationId, (int)InventoryFlag.AutoFit, Now);
            selected =
                world.Set<OwnedItem>().Find(kit.Id) ?? throw new InvalidOperationException("The fitted mining laser is unavailable.");
            revision = world.FitRevision(pilotId);
        }
        if (!selected.Online)
        {
            PilotFittingStore.SetOnline(world, catalog, pilotId, Pilot.ShipId, selected.Id, true, Now);
            revision = world.FitRevision(pilotId);
        }
        _laser = PilotInventoryStore.Read(catalog, selected);
        _miningReach = MiningReach(world, catalog, _laser, revision);
    }

    private OwnedItem? FindMiningLaser(WorldAction world, int type, string? revision)
    {
        long ship = Pilot.ShipId;
        if (
            revision is not null
            && _preparedLaser is { } prepared
            && prepared.Revision == revision
            && prepared.Ship == ship
            && prepared.Type == type
            && world.Set<OwnedItem>().Find(prepared.Item) is { } installed
            && installed.OwnerId == pilotId
            && installed.LocationId == ship
            && installed.TypeId == type
            && InventoryDefinitions.IsHighSlot(installed.FlagId)
        )
        {
            return installed;
        }

        // Preserve the oldest compatible item that the inventory listing selected.
        var selected = world
            .FittedItems(pilotId, ship)
            .Where(item => item.TypeId == type && InventoryDefinitions.IsHighSlot(item.FlagId))
            .MinBy(item => item.Id);
        if (selected is not null && revision is not null)
        {
            _preparedLaser = new(revision, ship, type, selected.Id);
        }
        return selected;
    }

    private double MiningReach(WorldAction world, CatalogDbContext catalog, InventoryItem laser) =>
        MiningReach(world, catalog, laser, world.FitRevision(pilotId));

    private double MiningReach(WorldAction world, CatalogDbContext catalog, InventoryItem laser, string? revision)
    {
        bool reusable = revision is not null && Pilot.Position is null;
        if (
            reusable
            && _preparedReach is { } prepared
            && prepared.Revision == revision
            && prepared.Ship == Pilot.ShipId
            && prepared.Station == Pilot.DockedLocationId
            && prepared.Item == laser.Id
        )
        {
            return prepared.Range;
        }

        using var phase = SessionPerformance.Phase("traffic.minerReach");
        var pilot = world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Unknown pilot.");
        // A pending equipment or skill change cannot use a committed fit. Build its private graph once for both reads.
        var pending = revision is null ? FittingCalculation.Read(world, catalog, pilot) : null;
        var ship = PilotFittingStore.ShipAttributes(world, catalog, pilot, calculation: pending);
        // Mining's yield modifiers do not change the fitted module's maximum range.
        var module = PilotFittingStore.ReadModuleAttributes(world, catalog, pilotId, laser, pending);
        double range = Math.Min(
            ship.GetValueOrDefault(DogmaAttributeId.MaxTargetRange),
            module.GetValueOrDefault(DogmaAttributeId.MaxRange)
        );
        // Account for the final subwarp step and lock before reaching the edge of the laser's range.
        double reach = range > 0 ? range * 0.8 : ApproachRange * 2;
        if (reusable)
        {
            _preparedReach = new(revision!, Pilot.ShipId, Pilot.DockedLocationId, laser.Id, reach);
        }
        return reach;
    }
}
