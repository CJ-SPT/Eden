using Eden.Data.World.Fittings;
using Eden.Data.World.Information;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.Information;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Targeting;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Information;

public sealed partial class InformationTests
{
    [Theory]
    [InlineData(442, "cargoScan", "OnCargoScanComplete", 2)]
    [InlineData(443, "shipScan", "OnShipScanCompleted", 4)]
    public void NativeScannerReportsTheLockedEjectedHullOnlyToTheOperator(int type, string effect, string notification, int arity)
    {
        const int tritanium = 34;
        const int damageControl = 2046;
        const int cargoQuantity = 19;
        const double targetCharge = 20;
        using Fixture f = Prepare();
        PassiveCatalogFixture.LoadCapitalTravel(f.CatalogPath);
        long module = f.Fit(type);
        Space(f);
        var owner = f.Db.Store.FindPilot(1000002)!;
        var operatorPilot = f.Db.Store.FindPilot(1000001)!;
        var departure = owner.Position!;
        long targetChargeAt = f.Clock.Now;
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }, residentReads: true);
        using (var world = live.Economy.Begin(new(pilots: [owner.PilotId], ships: [owner.ShipId])))
        {
            world.RemoveRange(world.FittedItems(owner.PilotId, owner.ShipId));
            Add(tritanium, InventoryFlag.Cargo, cargoQuantity, false);
            Add(damageControl, InventoryFlag.LowSlot0, 1, true);
            world.Add(
                new ShipEnergy
                {
                    ShipId = owner.ShipId,
                    Charge = targetCharge,
                    UpdatedAt = targetChargeAt,
                }
            );
            world.Commit();

            void Add(int itemType, InventoryFlag flag, int quantity, bool singleton) =>
                world.Add(
                    new OwnedItem
                    {
                        Id = world.NextItemId(),
                        TypeId = itemType,
                        OwnerId = owner.PilotId,
                        LocationId = owner.ShipId,
                        FlagId = (int)flag,
                        Quantity = quantity,
                        Singleton = singleton,
                    }
                );
        }

        var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();
        var ejected = boarding.Eject(owner.PilotId, owner.ShipId, new(owner.SystemId, departure, SpacePosition.Zero));
        Assert.Equal(owner.ShipId, Assert.IsType<VacantShipContact>(ejected.Vacated).Id);
        f.Db.Store.SetPosition(ejected.Pilot.ShipId, departure + new SpacePosition(0, 1000, 0), owner.SystemId);
        using var recipient = Client(f, 1000002);
        Assert.Equal(ejected.Pilot.ShipId, recipient.Pilot.ShipId);
        var space = f.Db.Services.GetRequiredService<SharedSpace>();
        using PilotCallContext source = new(
            1000001,
            operatorPilot.Account,
            [operatorPilot],
            pilot => new(f.Db.Store, pilot, f.Clock, space, [], spaceBoarding: boarding),
            1000001,
            SignedSettings.Empty
        );
        source.Select(operatorPilot);
        source.Flight.Snapshot();
        Assert.Contains(source.Flight.VisiblePeers, contact => contact.Vacant && contact.Pilot.ShipId == owner.ShipId);

        using var scope = f.Db.Services.CreateScope();
        var targeting = scope.ServiceProvider.GetRequiredService<TargetingHandler>();
        var handler = scope.ServiceProvider.GetRequiredService<InformationHandler>();
        var activation = scope.ServiceProvider.GetRequiredService<ModuleActivationHandler>();
        Lock(f, source, targeting, owner.ShipId);
        Assert.IsType<PilotCallResult.Success>(activation.Call(source, "dogmaIM", "Activate", [module, effect, owner.ShipId, 99L]));
        var active = Assert.IsType<DogmaActiveEffect>(handler.ActiveEffect(source.Pilot, module));
        Assert.Equal(0, active.Repeats);
        long duration = (long)Math.Ceiling(active.DurationMilliseconds!.Value * TimeSpan.TicksPerMillisecond);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(duration - 1));
        handler.Advance(source);
        Assert.DoesNotContain(source.Notifications, item => item.Name == notification);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        handler.Advance(source);
        handler.Advance(source);

        var result = Assert.Single(source.Notifications, item => item.Name == notification);
        var arguments = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(result.Arguments)), arity);
        Assert.Equal(owner.ShipId, arguments[0]);
        var rows = Assert.IsType<List<object?>>(arguments[^1]).Select(row => BlueRead.Tuple(row, 2)).ToArray();
        if (effect == "cargoScan")
        {
            Assert.Contains(rows, row => row.SequenceEqual(new object?[] { (long)tritanium, (long)cargoQuantity }));
            Assert.DoesNotContain(rows, row => Equals(row[0], (long)damageControl));
        }
        else
        {
            Assert.Equal(new object?[] { (long)damageControl, 1L }, Assert.Single(rows));
            using CatalogDbContext catalog = new(f.CatalogPath);
            var attributes = catalog.FittingAttributes(owner.ShipTypeId);
            double capacity = attributes[DogmaAttributeId.CapacitorCapacity];
            double rechargeTime = attributes[DogmaAttributeId.CapacitorRechargeTime];
            double elapsed = TimeSpan.FromTicks(f.Clock.Now - targetChargeAt).TotalMilliseconds;
            double expected = ChargedResource.Recharged(targetCharge, capacity, rechargeTime, elapsed);
            Assert.InRange(expected, targetCharge, Math.BitDecrement(capacity));
            Assert.Equal(expected, Assert.IsType<double>(arguments[1]), 10);
            Assert.Equal(capacity, Assert.IsType<double>(arguments[2]));
        }
        Assert.DoesNotContain(recipient.Notifications, item => item.Name == notification);
        Assert.Null(handler.ActiveEffect(source.Pilot, module));
        Assert.Null(live.Economy.Inspect(world => world.Set<SavedInformationCycle>().Find(module)));
    }
}
