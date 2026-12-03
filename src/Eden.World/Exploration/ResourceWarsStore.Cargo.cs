using Eden.Data.World.Characters;
using Eden.Data.World.Economy;
using Eden.Data.World.Exploration;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Exploration;

internal sealed partial class ResourceWarsStore
{
    public MissionContainerInventory ReadCargo(ResourceWarsPilot pilot, long haulerId)
    {
        var geometry = Layout(pilot.SystemId) ?? throw new InvalidDataException("This expedition hauler is unavailable.");
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("This expedition hauler is unavailable.");
        using CatalogDbContext catalog = new(database.CatalogPath);
        return live.Economy.Inspect(
            world =>
            {
                var row = RequireHauler(world, live, pilot, haulerId, geometry, Now);
                return new MissionContainerInventory(
                    Describe(catalog, haulerId, ResourceWarsRules.HaulerType, row.SystemId, 1, true),
                    row.Run.Delivered > 0 ? [Cargo(catalog, row.Run)] : []
                )
                {
                    DepositCapacity = ResourceWarsRules.OreTarget * ResourceWarsRules.OreVolume,
                };
            },
            new(systems: [pilot.SystemId], pilots: [pilot.PilotId], ships: [pilot.ShipId])
        );
    }

    public IReadOnlyList<InventoryChange> Deposit(ResourceWarsPilot pilot, long haulerId, InventoryMoveRequest request)
    {
        if (
            request.SourceId != pilot.ShipId
            || request.FlagId is not ((int)InventoryFlag.Cargo or (int)InventoryFlag.None)
            || request.ItemIds.Count == 0
            || request.ItemIds.Count != request.ItemIds.Distinct().Count()
            || request.Quantity is <= 0
            || request.Quantity.HasValue && request.ItemIds.Count != 1
        )
        {
            throw new InvalidDataException("Choose expedition ore from your active ship to deliver.");
        }
        var geometry = Layout(pilot.SystemId) ?? throw new InvalidDataException("This expedition hauler is unavailable.");
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("This expedition hauler is unavailable.");
        using var world = live.Economy.Begin(new(systems: [pilot.SystemId], pilots: [pilot.PilotId], ships: [pilot.ShipId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = Now;
        var row = RequireHauler(world, live, pilot, haulerId, geometry, now);
        var run = row.Run;
        var member = run.Participants[pilot.PilotId];
        var items = request.ItemIds.Select(id => world.Set<OwnedItem>().Find(id)).OfType<OwnedItem>().ToArray();
        if (
            items.Length != request.ItemIds.Count
            || items.Any(item =>
                item.OwnerId != pilot.PilotId
                || item.LocationId != pilot.ShipId
                || !ShipHoldRules.IsHold(item.FlagId)
                || item.TypeId != ResourceWarsRules.OreType
                || request.Quantity > item.Quantity
            )
        )
        {
            throw new InvalidDataException("Only Polycrase from your active ship can be delivered to this hauler.");
        }
        long deliver = Math.Min(
            Math.Min(member.Mined, ResourceWarsRules.OreTarget - run.Delivered),
            items.Sum(item => (long)(request.Quantity ?? item.Quantity))
        );
        if (deliver <= 0)
        {
            throw new InvalidDataException("Mine fresh Polycrase during this expedition before delivering it.");
        }
        List<InventoryChange> changes = [];
        long remaining = deliver;
        foreach (var item in items)
        {
            if (remaining == 0)
            {
                break;
            }
            var previous = PilotInventoryStore.Read(catalog, item);
            int moved = checked((int)Math.Min(request.Quantity ?? item.Quantity, remaining));
            int quantity = item.Quantity - moved;
            if (quantity == 0)
            {
                world.Remove(item);
            }
            else
            {
                item.Quantity = quantity;
            }
            remaining -= moved;
            changes.Add(new(previous with { Quantity = quantity }, previous));
        }
        row.Run = run with
        {
            Delivered = run.Delivered + deliver,
            LastHauler = pilot.PilotId,
            LastDelivery = deliver,
            Participants = run.Participants.SetItem(
                pilot.PilotId,
                member with
                {
                    Mined = member.Mined - deliver,
                    Delivered = member.Delivered + deliver,
                }
            ),
        };
        if (row.Run.Delivered == ResourceWarsRules.OreTarget)
        {
            Reward(world, row, now);
            Close(world, row, now);
        }
        changes.Add(new(Cargo(catalog, row.Run), run.Delivered > 0 ? Cargo(catalog, run) : null));
        world.Commit();
        return changes;
    }

    private static SavedResourceWarsExpedition RequireHauler(
        WorldAction world,
        LiveWorld live,
        ResourceWarsPilot pilot,
        long haulerId,
        Geometry layout,
        long now
    )
    {
        var row = world.Set<SavedResourceWarsExpedition>().Find(pilot.SystemId);
        if (
            row?.Run is not { StartedAt: not null } run
            || !Open(run, now)
            || ResourceWarsRules.HaulerId(run.Id) != haulerId
            || CurrentPosition(live, pilot) is not { } at
            || at.DistanceTo(layout.Hauler.Position) > ResourceWarsRules.AccessRange + layout.Hauler.Radius + pilot.Radius
            || run.Participants.GetValueOrDefault(pilot.PilotId)?.ShipId != pilot.ShipId
            || world.Pilots.Find(pilot.PilotId)?.ActiveShipId != pilot.ShipId
        )
        {
            throw new InvalidDataException("Enter the active expedition and approach its hauler to open the cargo bay.");
        }
        world.RequireUncloaked(pilot.ShipId);
        return row;
    }

    private static InventoryItem Cargo(CatalogDbContext catalog, ResourceWarsRun run) =>
        Describe(catalog, run.Id + 6, ResourceWarsRules.OreType, ResourceWarsRules.HaulerId(run.Id), (int)run.Delivered, false);

    private static InventoryItem Describe(CatalogDbContext catalog, long id, int typeId, long location, int quantity, bool singleton)
    {
        var type = catalog.RequireItem(typeId);
        return new(
            id,
            typeId,
            ResourceWarsRules.IssuerId,
            location,
            (int)InventoryFlag.Cargo,
            quantity,
            type.GroupId,
            type.CategoryId,
            PilotInventoryStore.Volume(catalog, typeId, singleton),
            singleton
        );
    }

    private static void Reward(WorldAction world, SavedResourceWarsExpedition row, long now)
    {
        var participants = row.Run.Participants;
        foreach (var (id, member) in participants)
        {
            if (member.Delivered == 0 || world.Pilots.Find(id) is null)
            {
                continue;
            }
            int issuer = ResourceWarsRules.IssuerId;
            long amount = ResourceWarsRules.IskReward * MarketDefinitions.CentsPerIsk;
            var wallet = world.Set<PilotWallet>().Find(id) ?? world.Add(new PilotWallet { PilotId = id }).Entity;
            wallet.Cents = checked(wallet.Cents + amount);
            world.Add(
                new SavedServicePayment
                {
                    PilotId = id,
                    CounterpartyId = issuer,
                    ContextId = row.Run.Id,
                    Kind = WalletEntryType.ResourceWarsReward,
                    AmountCents = amount,
                    BalanceCents = wallet.Cents,
                    Time = now,
                }
            );
            var lp =
                world.Set<SavedLoyaltyBalance>().Find(id, issuer)
                ?? world.Add(new SavedLoyaltyBalance { PilotId = id, IssuerCorporationId = issuer }).Entity;
            lp.Points = checked(lp.Points + ResourceWarsRules.LoyaltyReward);
            var standing =
                world.Set<SavedNpcStanding>().Find(id, issuer)
                ?? world.Add(new SavedNpcStanding { PilotId = id, SourceId = issuer }).Entity;
            double before = standing.Value;
            standing.Value = MissionRules.Gain(before, ResourceWarsRules.StandingFraction);
            world.Add(
                new SavedStandingTransaction
                {
                    PilotId = id,
                    SourceId = issuer,
                    Time = now,
                    Event = StandingEvent.ResourceWarsCompleted,
                    Before = before,
                    After = standing.Value,
                    SystemId = row.SystemId,
                }
            );
            participants = participants.SetItem(id, member with { StandingGain = standing.Value - before });
        }
        row.Run = row.Run with { Participants = participants };
    }
}
