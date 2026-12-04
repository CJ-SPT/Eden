using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Flight;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Ships;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Loot;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;

namespace Eden.World.Flight;

internal sealed partial class PilotCapitalTravelStore
{
    public bool IsMobileDisruptor(long itemId) =>
        LiveWorld.Find(database.Path) is { Economy: var economy }
        && (
            economy.IsLoaded
                ? economy.Peek<SavedCynoDeployable>(itemId)
                : economy.Inspect(world => world.Set<SavedCynoDeployable>().Find(itemId))
        )
            is { } row
        && InterdictionRules.MobileDisruptor(row.TypeId);

    public void SetDisruptorAnchoring(long pilotId, long shipId, long itemId, bool anchor)
    {
        using var world = Live.Economy.Begin(new(pilots: [pilotId], ships: [shipId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = Now;
        var pilot = ActivePilot(world, pilotId, shipId);
        var row = RequireDisruptor(world, catalog, pilot, itemId, now, CargoContainerAnchorRules.ConfigurationRange);
        if (row.CorporationOwnerId == 0 ? row.PilotId != pilotId : row.CorporationOwnerId != pilot.CorporationId)
        {
            throw new InvalidDataException("Configure a mobile warp disruptor owned by you or your corporation.");
        }
        var profile = catalog.Definition(s_mobileProfiles, row.TypeId);
        var state = DisruptorAnchoring(row, profile.Activation, now);
        if (state.Anchoring.HasValue || anchor == state.Fixed)
        {
            throw new InvalidDataException("The mobile warp disruptor is already in that state or changing state.");
        }
        PilotSkillReader.CheckRequirements(world, catalog, pilotId, row.TypeId);
        long completion = checked(now + profile.Activation);
        if (anchor)
        {
            row.OnlineAt = completion;
            row.UnanchorsAt = 0;
        }
        else
        {
            row.UnanchorsAt = completion;
        }
        world.Commit();
    }

    public InventoryChange ScoopDisruptor(long pilotId, long shipId, long itemId, InventoryFlag hold)
    {
        if (hold is not (InventoryFlag.Cargo or InventoryFlag.FleetHangar))
        {
            throw new InvalidDataException("Choose the active ship's cargo or fleet hangar.");
        }
        using var world = Live.Economy.Begin(new(pilots: [pilotId], ships: [shipId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = Now;
        var pilot = ActivePilot(world, pilotId, shipId);
        var row = RequireDisruptor(world, catalog, pilot, itemId, now, WreckDefinitions.TransferRange);
        var profile = catalog.Definition(s_mobileProfiles, row.TypeId);
        var status = DisruptorAnchoring(row, profile.Activation, now);
        if (status.Fixed || status.Anchoring.HasValue)
        {
            throw new InvalidDataException("Scoop the mobile warp disruptor after it is fully unanchored.");
        }
        if (world.Set<OwnedItem>().Find(itemId) is not null)
        {
            throw new InvalidDataException("The mobile warp disruptor is already in inventory.");
        }
        var item = new OwnedItem
        {
            Id = itemId,
            OwnerId = pilotId,
            TypeId = row.TypeId,
            LocationId = shipId,
            FlagId = (int)hold,
            Quantity = 1,
            Singleton = true,
        };
        var inventory = PilotInventoryStore.Read(catalog, item);
        double capacity = PilotInventoryStore.HoldCapacity(world, catalog, pilotId, shipId, (int)hold);
        if (capacity <= 0 || ShipHoldRules.Definition((int)hold)?.Allows(inventory) != true)
        {
            throw new InvalidDataException("The selected hold cannot accept this mobile warp disruptor.");
        }
        double used = InventoryPersistence.UsedVolume(world, catalog, pilotId, shipId, (int)hold);
        ItemSpawnRules.CheckCapacity(inventory.Volume, 1, used, capacity);
        bool theft = SpaceLootRights.CheckTake(world, catalog, pilot, row.SystemId, new(row.PilotId, row.CorporationOwnerId, false), now);
        if (theft)
        {
            SpaceLootRights.RecordTheft(world, pilot, row.SystemId, now);
        }
        world.Remove(row);
        world.Add(item);
        world.Commit();
        return new(inventory, null);
    }

    private static SavedCynoDeployable RequireDisruptor(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        long id,
        long now,
        double range
    )
    {
        if (
            MobileTarget(world, id, now) is not { } row
            || !InterdictionRules.MobileDisruptor(row.TypeId)
            || CrimewatchPersistence.System(catalog, pilot.ActiveShip) != row.SystemId
        )
        {
            throw new InvalidDataException("Choose a mobile warp disruptor in your current solar system.");
        }
        RequireReady(world, catalog, pilot, now, allowSkyhookRaidLink: true);
        var ship = pilot.ActiveShip.Position!;
        double radii = (catalog.RequireItem(pilot.ActiveShip.TypeId).Radius ?? 0) + (catalog.RequireItem(row.TypeId).Radius ?? 0);
        if (MobilePosition(row).DistanceTo(new(ship.X, ship.Y, ship.Z)) - radii > range)
        {
            throw new InvalidDataException("Approach closer to the mobile warp disruptor.");
        }
        return row;
    }

    private static InterdictionAnchoring DisruptorAnchoring(SavedCynoDeployable row, long delay, long now) =>
        row.OnlineAt > now ? new(false, true, row.OnlineAt - delay, row.OnlineAt)
        : row.UnanchorsAt > now ? new(true, false, row.UnanchorsAt - delay, row.UnanchorsAt)
        : new(DisruptorFixed(row, now), null, 0, 0);

    private static bool DisruptorFixed(SavedCynoDeployable row, long now) =>
        row.OnlineAt > 0 && row.OnlineAt <= now && (row.UnanchorsAt == 0 || row.UnanchorsAt > now);

    internal static IReadOnlyList<SavedCynoDeployable> AnchoredDisruptors(WorldAction world, int system, long now) =>
        MobileDisruptors(world, system, now).Where(row => DisruptorFixed(row, now)).ToArray();

    internal static IEnumerable<SavedCynoDeployable> MobileDisruptors(WorldAction world, int system, long now) =>
        MobileRows(world, system, now).AsEnumerable().Where(row => InterdictionRules.MobileDisruptor(row.TypeId));

    internal static SavedCynoDeployable? MobileDisruptorTarget(WorldAction world, long id, int system, long now) =>
        world is EconomyTransaction
        && MobileTarget(world, id, now) is { } row
        && row.SystemId == system
        && InterdictionRules.MobileDisruptor(row.TypeId)
            ? row
            : null;

    private static void CheckDisruptorSystem(int system, double? security)
    {
        InterdictionRules.CheckSystem(system, security ?? double.NaN);
        if (AbyssalRules.IsSystem(system))
        {
            throw new InvalidDataException("A mobile warp disruptor cannot deploy in Abyssal space.");
        }
    }

    private static MobileCynoProfile DisruptorProfile(CatalogDbContext catalog, CatalogItemDefinition type, long lifetime)
    {
        var dogma = catalog.FittingAttributes(type.Id);
        long delay = checked((long)dogma.GetValueOrDefault(DogmaAttributeId.AnchoringDelay) * TimeSpan.TicksPerMillisecond);
        if (
            type.GroupId != InterdictionRules.MobileDisruptorGroup
            || delay <= 0
            || lifetime <= delay
            || dogma.GetValueOrDefault(DogmaAttributeId.WarpScrambleRange) <= 0
        )
        {
            throw new InvalidDataException("The mobile warp disruptor has an invalid catalog profile.");
        }
        // EveJS places these 2.5 km from the launching ship. Build 3662168 controls the anchoring and decay deadlines.
        const double launchRange = 2500;
        return new(type.GroupId, type.Name, (float)(type.Radius ?? 0), null, delay, lifetime, 0, launchRange, 0, 0, 0, 0, 0, 0, 0, 0);
    }
}
