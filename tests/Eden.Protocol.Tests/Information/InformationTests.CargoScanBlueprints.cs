using Eden.Data.World.Information;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Information;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Targeting;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Information;

public sealed partial class InformationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeCargoScanPreservesBlueprintQuantitiesInShipAndWreckHolds(bool scanWreck)
    {
        const int ironBlueprint = 1130;
        const int tungstenBlueprint = 1131;
        const int iridiumBlueprint = 1132;
        const int secureContainer = 17363;
        const int standardContainer = 3297;
        using var f = Prepare();
        using (CatalogDbContext catalog = new(f.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemCategory(Id,Name) VALUES (9,'Blueprint');
                INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES
                    (12,'Cargo Container',2),(167,'Hybrid Charge Blueprint',9),(448,'Audit Log Secure Container',2);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Capacity) VALUES
                    (3297,'Small Standard Container',12,120),(17363,'Small Audit Log Secure Container',448,120),
                    (1130,'Iron Charge S Blueprint',167,0),(1131,'Tungsten Charge S Blueprint',167,0),
                    (1132,'Iridium Charge S Blueprint',167,0);
                """
            );
        }
        long scanner = f.Fit(442);
        Space(f);
        var wing = f.Db.Store.FindPilot(1000002)!;
        long target = scanWreck ? Wreck(f) : wing.ShipId;
        long owner = scanWreck ? f.PilotId : wing.PilotId;
        WorldDatabase database = f.Db.Services.GetRequiredService<WorldDatabase>();
        using LiveWorld live = new(database, f.Clock, _ => { });
        long copy;
        long original;
        long stack;
        long outer;
        long nestedCopy;
        long inner;
        long hiddenCopy;
        using (WorldActionScope setup = new(database, new(pilots: [owner], ships: [target])))
        {
            copy = Add(ironBlueprint, target, InventoryFlag.Cargo, 1, true, runs: 5);
            original = Add(ironBlueprint, target, InventoryFlag.Cargo, 1, true);
            stack = Add(ironBlueprint, target, InventoryFlag.Cargo, 3, false);
            outer = Add(secureContainer, target, InventoryFlag.Cargo, 1, true);
            nestedCopy = Add(tungstenBlueprint, outer, InventoryFlag.Locked, 1, true, runs: 0);
            inner = Add(standardContainer, outer, InventoryFlag.Unlocked, 1, true);
            hiddenCopy = Add(iridiumBlueprint, inner, InventoryFlag.None, 1, true, runs: 2);
            setup.World.Add(new SavedCargoContainer { ItemId = outer, GeneralPassword = "fixture" });
            setup.Commit();

            long Add(int type, long location, InventoryFlag flag, int quantity, bool singleton, int runs = -1)
            {
                long id = setup.World.NextItemId();
                setup.World.Add(
                    new OwnedItem
                    {
                        Id = id,
                        TypeId = type,
                        OwnerId = owner,
                        LocationId = location,
                        FlagId = (int)flag,
                        Quantity = quantity,
                        Singleton = singleton,
                        BlueprintRuns = runs,
                    }
                );
                return id;
            }
        }

        using var source = Client(f, 1000001);
        using var recipient = Client(f, 1000002);
        using var services = f.Db.Services.CreateScope();
        var targeting = services.ServiceProvider.GetRequiredService<TargetingHandler>();
        var handler = services.ServiceProvider.GetRequiredService<InformationHandler>();
        Lock(f, source, targeting, target);
        Assert.IsType<PilotCallResult.Success>(handler.CallModule(source, "Activate", [scanner, "cargoScan", target, 0L]));
        long deadline = live.Economy.Inspect(world => world.Set<SavedInformationCycle>().Find(scanner)!.ReadyAt);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - f.Clock.Now - 1));
        handler.Advance(source);
        Assert.Empty(source.Notifications.OfType<CargoScanCompleted>());
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        handler.Advance(source);
        handler.Advance(source);

        var result = Assert.Single(source.Notifications.OfType<CargoScanCompleted>());
        var arguments = BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(result.Arguments)), 2);
        Assert.Equal(target, arguments[0]);
        var cargo = Assert.IsType<List<object?>>(arguments[1]).Select(item => BlueRead.Tuple(item, 2)).ToArray();
        Assert.Equal(
            new long[] { -2, -1, 3 },
            cargo.Where(row => Equals(row[0], (long)ironBlueprint)).Select(row => (long)row[1]!).Order()
        );
        Assert.Equal(-2L, Assert.Single(cargo, row => Equals(row[0], (long)tungstenBlueprint))[1]);
        Assert.Equal(1L, Assert.Single(cargo, row => Equals(row[0], (long)standardContainer))[1]);
        Assert.DoesNotContain(cargo, row => Equals(row[0], (long)secureContainer) || Equals(row[0], (long)iridiumBlueprint));
        Assert.Empty(recipient.Notifications.OfType<CargoScanCompleted>());

        live.Economy.Inspect(world =>
        {
            CheckItem(copy, target, 1, true, 5, InventoryFlag.Cargo);
            CheckItem(original, target, 1, true, -1, InventoryFlag.Cargo);
            CheckItem(stack, target, 3, false, -1, InventoryFlag.Cargo);
            CheckItem(nestedCopy, outer, 1, true, 0, InventoryFlag.Locked);
            CheckItem(hiddenCopy, inner, 1, true, 2, InventoryFlag.None);
            Assert.Equal("fixture", world.Set<SavedCargoContainer>().Find(outer)!.GeneralPassword);
            return true;

            void CheckItem(long id, long location, int quantity, bool singleton, int runs, InventoryFlag flag)
            {
                var item = world.Set<OwnedItem>().Find(id)!;
                Assert.Equal(
                    (owner, location, quantity, singleton, runs, (int)flag),
                    (item.OwnerId, item.LocationId, item.Quantity, item.Singleton, item.BlueprintRuns, item.FlagId)
                );
            }
        });
    }
}
