using Eden.Data.Catalog;
using Eden.Data.World.Combat;
using Eden.Data.World.Fittings;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Repair;
using Eden.Data.World.Skills;
using Eden.Data.World.Structures;
using Eden.Data.World.Thermal;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Repair;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Ammunition;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Market;
using Eden.World.Repair;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Client = Eden.Protocol.Tests.PilotSessions.CourierServiceTests.Client;
using StructureFixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Repair;

public sealed class RepairTests
{
    private static readonly long s_now = DateTime.UtcNow.ToFileTimeUtc();
    private const long SpareShip = 2_000_000_000_500;

    private sealed class Fixture : IDisposable
    {
        public TestWorld Db { get; } = new();
        public DockedPilot Pilot => Db.Store.FindPilot(1000001)!;
        public IPilotRepair Store => Db.Services.GetRequiredService<IPilotRepair>();

        public Fixture()
        {
            using CatalogDbContext catalog = new(new WorldDatabase(Db.Path).CatalogPath, writable: true);
            catalog.Database.ExecuteSqlRaw("INSERT INTO SourceRecord VALUES ('client/stationoperations','14','{{\"services\":[13,17]}}')");
            using WorldDbContext world = new(Db.Path);
            world.Add(new PilotWallet { PilotId = Pilot.PilotId, Cents = 100000 });
            world.Add(
                new ShipHealthState
                {
                    ShipId = Pilot.ShipId,
                    ShieldCharge = 77,
                    ArmorDamage = 10,
                    StructureDamage = 20,
                    UpdatedAt = s_now,
                }
            );
            world.Add(
                new ShipEnergy
                {
                    ShipId = Pilot.ShipId,
                    Charge = 9,
                    UpdatedAt = s_now,
                }
            );
            world.SaveChanges();
        }

        public RepairResult Run(long payment = 100000, params long[] ids) =>
            Store.Repair(Pilot.PilotId, Pilot.StationId, ids.Length == 0 ? [Pilot.ShipId] : ids, payment, s_now);

        public void Dispose() => Db.Dispose();
    }

    [Fact]
    public void NativeGmRepairSeparatesShipCapacitorAndFittedModuleDamage()
    {
        using AmmunitionTests.Fixture f = new(liveWorld: true);
        using (CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw("INSERT INTO TypeAttribute VALUES (561,9,40)");
        }
        var pilot = f.Pilot;
        var live = LiveWorld.Find(f.Db.Path)!;
        using (var edit = live.Economy.Begin(new(pilots: [pilot.PilotId], ships: [pilot.ShipId])))
        {
            var health = edit.Set<ShipHealthState>().Find(pilot.ShipId) ?? edit.Add(new ShipHealthState { ShipId = pilot.ShipId }).Entity;
            health.ArmorDamage = 30;
            health.StructureDamage = 20;
            health.ShieldCharge = 10;
            health.UpdatedAt = f.Clock.Now;
            ShipResources.SetCapacitor(edit, pilot.ShipId, 10, f.Clock.Now);
            edit.Add(new SavedModuleCondition { ModuleId = f.Gun, Damage = 15 });
            edit.Commit();
        }
        using (Client player = new(f.Db, f.Clock, 1000001))
        {
            player.Refresh();
            Assert.IsType<PilotCallResult.Failure>(player.Call("SlashCmd", ["/heal me"], "slash"));
        }
        using Client gm = new(f.Db, f.Clock, 1000001, PilotRole.GameMasterLow);
        gm.Refresh();
        Assert.Equal(PilotCallResult.None, gm.Call("SlashCmd", ["/heal me capac=1"], "slash"));
        Verify(30, 20, 15, fullShield: false);
        Assert.Equal(PilotCallResult.None, gm.Call("SlashCmd", ["/repairmodules"], "slash"));
        Verify(30, 20, 0, fullShield: false);
        using (var edit = live.Economy.Begin(new(pilots: [pilot.PilotId], ships: [pilot.ShipId])))
        {
            edit.Add(new SavedModuleCondition { ModuleId = f.Gun, Damage = 5 });
            edit.Commit();
        }
        Assert.Equal(PilotCallResult.None, gm.Call("SlashCmd", [$"/heal {f.Gun}"], "slash"));
        Verify(30, 20, 0, fullShield: false);
        Assert.Equal(PilotCallResult.None, gm.Call("SlashCmd", [$"/heal {pilot.ShipId}"], "slash"));
        Verify(0, 0, 0, fullShield: true);

        void Verify(double armor, double hull, double moduleDamage, bool fullShield)
        {
            using var probe = live.Economy.Begin(new(pilots: [pilot.PilotId], ships: [pilot.ShipId]));
            var health = probe.Set<ShipHealthState>().Find(pilot.ShipId)!;
            var attributes = probe.Attributes(pilot.PilotId);
            Assert.Equal(armor, health.ArmorDamage);
            Assert.Equal(hull, health.StructureDamage);
            Assert.Equal(moduleDamage, probe.Set<SavedModuleCondition>().Find(f.Gun)?.Damage ?? 0);
            Assert.Equal(fullShield ? attributes[DogmaAttributeId.ShieldCapacity] : 10, health.ShieldCharge);
            Assert.Equal(attributes[DogmaAttributeId.CapacitorCapacity], probe.Set<ShipEnergy>().Find(pilot.ShipId)!.Charge);
        }
    }

    [Fact]
    public void QuoteUsesBothDamageLayersAndDoesNotChangeHealthOrMoney()
    {
        using Fixture f = new();
        var quote = Assert.Single(f.Store.Quotes(f.Pilot.PilotId, f.Pilot.StationId, [f.Pilot.ShipId])[f.Pilot.ShipId]);
        Assert.Equal(30, quote.Damage);
        Assert.Equal(300, quote.MaxHealth);
        Assert.Equal(601, quote.TypeId);
        Assert.Empty(f.Store.Payments(f.Pilot.PilotId));
        using WorldDbContext world = new(f.Db.Path);
        Assert.Equal(100000, world.Set<PilotWallet>().Single().Cents);
        Assert.Equal(10, world.Set<ShipHealthState>().Single().ArmorDamage);
    }

    [Fact]
    public void FullRepairAndReceiptSurviveRestartWithoutRefillingShieldOrCapacitor()
    {
        using Fixture f = new();
        var before = f.Db.Services.GetRequiredService<IPilotInventory>().List(f.Pilot.PilotId, f.Pilot.StationId);
        var repaired = f.Run();
        Assert.Equal(97000, repaired.BalanceCents);
        Assert.Equal(new ShipRepair(f.Pilot.ShipId, 10, 20), Assert.Single(repaired.Ships));
        _ = WorldInitialization.Open(f.Db.Path);
        var paid = Assert.Single(f.Store.Payments(f.Pilot.PilotId));
        Assert.Equal(3000, paid.AmountCents);
        Assert.Equal(97000, paid.BalanceCents);
        Assert.Equal(before, f.Db.Services.GetRequiredService<IPilotInventory>().List(f.Pilot.PilotId, f.Pilot.StationId));
        using WorldDbContext world = new(f.Db.Path);
        var saved = world.Set<ShipHealthState>().Single();
        Assert.Equal(0, saved.ArmorDamage);
        Assert.Equal(0, saved.StructureDamage);
        Assert.Equal(77, saved.ShieldCharge);
        Assert.Equal(s_now, saved.UpdatedAt);
        Assert.Equal(9, world.Set<ShipEnergy>().Single().Charge);
        Assert.Contains("ArmorRepaired", world.Set<StationRepairPayment>().Single().RepairsJson, StringComparison.Ordinal);
        Assert.Empty(f.Run().Ships);
        Assert.Single(f.Store.Payments(f.Pilot.PilotId));
    }

    [Fact]
    public void PartialBudgetRepairsTheSameFractionOfEachLayerAndRoundsTheNativeQuote()
    {
        using Fixture f = new();
        using (WorldDbContext world = new(f.Db.Path))
        {
            var saved = world.Set<ShipHealthState>().Single();
            saved.ArmorDamage = 10.2;
            saved.StructureDamage = 20.1;
            world.SaveChanges();
        }
        var half = Assert.Single(f.Run(1550).Ships);
        Assert.Equal(5.1, half.ArmorRepaired, 8);
        Assert.Equal(10.05, half.StructureRepaired, 8);
        var quote = Assert.Single(f.Store.Quotes(f.Pilot.PilotId, f.Pilot.StationId, [f.Pilot.ShipId])[f.Pilot.ShipId]);
        Assert.Equal(15.15, quote.Damage, 8);
        Assert.Equal(96850, f.Run().BalanceCents);
        Assert.Equal(new long[] { 1600, 1550 }, f.Store.Payments(f.Pilot.PilotId).Select(p => p.AmountCents));
    }

    [Fact]
    public void ZeroBudgetAndInsufficientFundsDoNotHealOrCreateReceipts()
    {
        using Fixture f = new();
        Assert.Empty(f.Run(0).Ships);
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Set<PilotWallet>().Single().Cents = 100;
            world.SaveChanges();
        }
        Assert.Throws<InvalidDataException>(() => f.Run(3000));
        Assert.Empty(f.Store.Payments(f.Pilot.PilotId));
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(10, saved.Set<ShipHealthState>().Single().ArmorDamage);
        Assert.Equal(20, saved.Set<ShipHealthState>().Single().StructureDamage);
        Assert.Equal(100, saved.Set<PilotWallet>().Single().Cents);
    }

    [Fact]
    public async Task CompetingStaleFullPaymentsRepairAndChargeOnlyOnce()
    {
        using Fixture f = new();
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() => f.Run())));
        Assert.Single(results, r => r.Ships.Count > 0);
        Assert.All(results, r => Assert.Equal(97000, r.BalanceCents));
        Assert.Single(f.Store.Payments(f.Pilot.PilotId));
    }

    [Fact]
    public void MultipleOwnedHullsUseTheirTrainedHealthWithoutChangingTheActiveShip()
    {
        using Fixture f = new();
        using (CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                "INSERT INTO ItemType(Id,Name,GroupId) VALUES (3392,'Mechanics',257); INSERT INTO TypeAttribute VALUES (3392,275,1)"
            );
        }
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Add(
                new PilotSkill
                {
                    PilotId = f.Pilot.PilotId,
                    TypeId = (int)DefenseSkill.Mechanics,
                    Points = 8000,
                }
            );
            world.Ships.Add(
                new()
                {
                    Id = SpareShip,
                    OwnerId = f.Pilot.PilotId,
                    TypeId = 601,
                    StationId = f.Pilot.StationId,
                    Name = "Spare",
                }
            );
            world.Add(
                new ShipHealthState
                {
                    ShipId = SpareShip,
                    ShieldCharge = 1,
                    ArmorDamage = 40,
                    StructureDamage = 30,
                    UpdatedAt = s_now,
                }
            );
            world.SaveChanges();
        }
        long active = f.Pilot.ShipId;
        var quote = Assert.Single(f.Store.Quotes(f.Pilot.PilotId, f.Pilot.StationId, [SpareShip])[SpareShip]);
        Assert.Equal(70, quote.Damage);
        Assert.Equal(326.25, quote.MaxHealth, 8);
        var result = f.Run(5000, active, SpareShip);
        Assert.Equal(2, result.Ships.Count);
        Assert.Equal(active, f.Pilot.ShipId);
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(5, saved.Set<ShipHealthState>().Find(active)!.ArmorDamage);
        Assert.Equal(15, saved.Set<ShipHealthState>().Find(SpareShip)!.StructureDamage);
    }

    [Fact]
    public void UndamagedAssembledModulesHaveZeroQuotesAndCannotConsumePayment()
    {
        using Fixture f = new();
        long module;
        using (WorldDbContext world = new(f.Db.Path))
        {
            var item = world
                .Set<OwnedItem>()
                .Single(i => i.OwnerId == f.Pilot.PilotId && i.TypeId == InventoryDefinitions.CivilianMinerType);
            module = item.Id;
            Assert.Throws<InvalidDataException>(() => f.Store.Quotes(f.Pilot.PilotId, f.Pilot.StationId, [module]));
            item.Singleton = true;
            world.SaveChanges();
        }
        Assert.Equal(0, Assert.Single(f.Store.Quotes(f.Pilot.PilotId, f.Pilot.StationId, [module])[module]).Damage);
        Assert.Empty(f.Run(100000, module).Ships);
        Assert.Empty(f.Store.Payments(f.Pilot.PilotId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StationRepairsUseTheLocationOfTheCarrierHoldingTheHull(bool carrierDocked)
    {
        using Fixture f = new();
        var database = new WorldDatabase(f.Db.Path);
        const int orca = 28606;
        PassiveCatalogFixture.LoadUtilityHull(database.CatalogPath, orca);
        using LiveWorld live = new(database, new TestClock(), _ => { });
        var pilot = f.Pilot;
        var carrier = f.Db.Store.FindPilot(1000002)!;
        long module;
        using (var action = live.Economy.Begin(new(pilots: [pilot.PilotId, carrier.PilotId])))
        {
            action.Ships.Find(carrier.ShipId)!.TypeId = orca;
            action.Add(
                new Ship
                {
                    Id = SpareShip,
                    OwnerId = pilot.PilotId,
                    TypeId = pilot.ShipTypeId,
                    StationId = pilot.StationId,
                    StoredInId = carrier.ShipId,
                    StorageFlagId = (int)InventoryFlag.ShipMaintenanceBay,
                    Name = "Carried repair hull",
                }
            );
            action.Add(
                new ShipHealthState
                {
                    ShipId = SpareShip,
                    ArmorDamage = 10,
                    UpdatedAt = s_now,
                }
            );
            var miner = action
                .Set<OwnedItem>()
                .Single(i => i.OwnerId == pilot.PilotId && i.TypeId == InventoryDefinitions.CivilianMinerType);
            miner.Singleton = true;
            miner.LocationId = SpareShip;
            miner.FlagId = (int)InventoryFlag.HighSlot0;
            module = miner.Id;
            action.Commit();
        }
        if (carrierDocked)
        {
            var quote = f.Store.Quotes(pilot.PilotId, pilot.StationId, [SpareShip, module]);
            Assert.Equal(10, Assert.Single(quote[SpareShip]).Damage);
            Assert.Equal(0, Assert.Single(quote[module]).Damage);
            Assert.Equal(99_000, f.Run(100_000, SpareShip, module).BalanceCents);
            return;
        }

        f.Db.Store.SetPosition(carrier.ShipId, new(1_000_000, 0, 0));
        Assert.Throws<InvalidDataException>(() => f.Store.Quotes(pilot.PilotId, pilot.StationId, [SpareShip]));
        Assert.Throws<InvalidDataException>(() => f.Store.Quotes(pilot.PilotId, pilot.StationId, [module]));
        Assert.Throws<InvalidDataException>(() => f.Run(100_000, pilot.ShipId, SpareShip));
        Assert.Empty(f.Store.Payments(pilot.PilotId));
        Assert.Equal(100_000, live.Economy.Inspect(world => world.Set<PilotWallet>().Find(pilot.PilotId)!.Cents));
        Assert.Equal(10, live.Economy.Inspect(world => world.Set<ShipHealthState>().Find(SpareShip)!.ArmorDamage));
    }

    [Fact]
    public void OwnershipLocationAndServiceFailuresRejectTheWholeBatch()
    {
        using Fixture f = new();
        var wing = f.Db.Store.FindPilot(1000002)!;
        Assert.Throws<InvalidDataException>(() => f.Run(100000, f.Pilot.ShipId, wing.ShipId));
        Assert.Throws<InvalidDataException>(() => f.Run(100000, f.Pilot.ShipId, f.Pilot.ShipId));
        Assert.Throws<InvalidDataException>(() => f.Store.Repair(f.Pilot.PilotId, f.Pilot.StationId + 1, [f.Pilot.ShipId], 100000, s_now));
        f.Db.Store.SetPosition(f.Pilot.ShipId, new(1, 2, 3));
        Assert.Throws<InvalidDataException>(() => f.Run());
        f.Db.Store.SetPosition(f.Pilot.ShipId, null);
        using (CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath, writable: true))
        {
            TestCatalog.SetSystemSecurity(catalog, f.Pilot.SystemId, 0.4);
            catalog.Database.ExecuteSqlRaw("UPDATE SourceRecord SET Data='{{\"services\":[17]}}' WHERE Dataset='client/stationoperations'");
        }
        Assert.Throws<InvalidDataException>(() => f.Run());
        Assert.Empty(f.Store.Payments(f.Pilot.PilotId));
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(100000, saved.Set<PilotWallet>().Single().Cents);
        Assert.Equal(10, saved.Set<ShipHealthState>().Single().ArmorDamage);
    }

    [Theory]
    [InlineData(0.4499, false, false)]
    [InlineData(0.4499, true, true)]
    [InlineData(0.45, false, true)]
    [InlineData(1, false, true)]
    public void NativeNpcRepairUsesCatalogAndHighSecurityFallback(double security, bool catalogRepair, bool expected)
    {
        using Fixture f = new();
        var pilot = f.Pilot;
        var database = new WorldDatabase(f.Db.Path);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            TestCatalog.SetSystemSecurity(catalog, pilot.SystemId, security);
            if (!catalogRepair)
            {
                catalog.Database.ExecuteSqlRaw(
                    "UPDATE SourceRecord SET Data='{{\"services\":[17]}}' WHERE Dataset='client/stationoperations'"
                );
            }
        }
        using LiveWorld live = new(database, TimeProvider.System, _ => { });
        using var scope = f.Db.Services.CreateScope();
        var services = scope.ServiceProvider;
        var router = services.GetRequiredService<PilotCallRouter>();
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            services.GetRequiredService<Eden.Protocol.Flight.FlightSessionFactory>().Create,
            2,
            SignedSettings.Empty
        );
        context.Select(pilot);
        var standing = Call("corpStationMgr", "DoStandingCheckForStationService", [(long)StationService.Repair]);
        var ids = new List<object?> { pilot.ShipId };
        var quote = Call("repairSvc", "GetRepairQuotes", [ids]);
        var payment = Call("repairSvc", "RepairItemsInStation", [ids, 1000d]);
        if (expected)
        {
            Assert.Same(PilotCallResult.None, standing);
            Assert.IsType<PilotCallResult.Success>(quote);
            Assert.Same(PilotCallResult.None, payment);
            Assert.Single(f.Store.Payments(pilot.PilotId));
        }
        else
        {
            Assert.IsType<PilotCallResult.Failure>(standing);
            Assert.IsType<PilotCallResult.Failure>(quote);
            Assert.IsType<PilotCallResult.Failure>(payment);
            Assert.Empty(f.Store.Payments(pilot.PilotId));
            Assert.Equal(100000, live.Economy.Inspect(world => world.Set<PilotWallet>().Find(pilot.PilotId)!.Cents));
            Assert.Equal(10, live.Economy.Inspect(world => world.Set<ShipHealthState>().Find(pilot.ShipId)!.ArmorDamage));
        }

        PilotCallResult Call(string service, string method, object?[] arguments) =>
            router.Call(context, service, method, BlueMarshal.Decode(BlueMarshal.Encode(arguments)), _ => { });
    }

    [Fact]
    public void VersionTwentyOneUpgradePreservesDamageInventoryAndWalletWithoutRepairing()
    {
        using Fixture f = new();
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Database.ExecuteSqlRaw(
                TestWorld.DropTestingMarketSchema
                    + TestWorld.DropNpcNavigationColumns
                    + "DROP TABLE WorldWreck; DROP TABLE WorldRepairPayment; ALTER TABLE WorldShipLoss DROP COLUMN "
                    + "DroppedItemIdsJson; ALTER TABLE WorldWeaponCooldown DROP COLUMN Kind; PRAGMA user_version=21"
            );
        }
        _ = WorldInitialization.Open(f.Db.Path);
        _ = WorldInitialization.Open(f.Db.Path);
        Assert.Empty(f.Store.Payments(f.Pilot.PilotId));
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(WorldMigration.CurrentVersion, saved.Database.SqlQueryRaw<int>("PRAGMA user_version").AsEnumerable().Single());
        Assert.Equal(100100000, saved.Set<PilotWallet>().Find(90000001L)!.Cents);
        Assert.Equal(10, saved.Set<ShipHealthState>().Single().ArmorDamage);
        Assert.Equal(20, saved.Set<ShipHealthState>().Single().StructureDamage);
    }

    [Fact]
    public void NativeQuotesPartialPaymentsHealthNotificationsAndRepairJournalUseSelectedPilot()
    {
        using Fixture f = new();
        var pilot = f.Pilot;
        using var scope = f.Db.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(f.Db.Store, p, TimeProvider.System, new(), f.Db.Objects),
            2,
            SignedSettings.Empty
        );
        object? Call(string service, string method, params object?[] args) => router.CallWire(context, service, method, args, _ => { });
        List<object?> ids = [pilot.ShipId];
        Assert.Same(PilotCallResult.Unsupported, Call("repairSvc", "GetRepairQuotes", ids));
        context.Select(pilot);
        object?[] bind = [(long)pilot.StationId, (long)pilot.StationId, (long)RepairDefinitions.StationGroup];
        var binding = Assert.IsType<object?[]>(Call("repairSvc", "MachoBindObject", bind, null));
        var reference = Assert.IsType<BlueObjectReference>(binding[0]);
        Assert.Equal("repairSvc", context.ResolveReference(reference.Id));
        var quotes = Assert.IsType<Dictionary<long, object?>>(Call("repairSvc", "GetRepairQuotes", ids));
        var quote = Assert.IsType<BlueInstance>(Assert.Single(Assert.IsType<List<object?>>(quotes[pilot.ShipId])));
        var fields = Assert.IsType<Dictionary<string, object?>>(quote.State);
        Assert.Equal(30d, fields["damage"]);
        Assert.Equal(1d, fields["costToRepairOneUnitOfDamage"]);
        Assert.NotEmpty(BlueMarshal.Encode(quotes));
        Assert.Null(Call("repairSvc", "RepairItemsInStation", ids, 15d));
        Assert.Contains(context.Notifications, n => n.Name == "OnAccountChange" && Equals(n.Arguments[2], 985d));
        var attributes = Assert.IsType<List<object?>>(
            Assert.Single(context.Notifications, n => n.Name == "OnModuleAttributeChanges").Arguments[0]
        );
        Assert.Equal(new[] { 5d, 10d }, attributes.Cast<object?[]>().Select(a => (double)a[5]!));
        var journal = Assert.IsType<List<object?>>(Call("account", "GetTransactions", (long)WalletAccountKey.Cash, null, null, false));
        var row = Assert.IsType<Dictionary<string, object?>>(Assert.IsType<BlueInstance>(Assert.Single(journal)).State);
        Assert.Equal((int)WalletEntryType.RepairBill, row["entryTypeID"]);
        Assert.Equal(-15d, row["amount"]);
        Assert.Equal(985d, row["balance"]);
        context.ReleaseLocationReferences();
        Assert.Null(context.ResolveReference(reference.Id));
        Assert.Same(
            PilotCallResult.Unsupported,
            Call(
                "repairSvc",
                "MachoBindObject",
                new object?[] { (long)pilot.StationId + 1, (long)pilot.StationId + 1, (long)RepairDefinitions.StationGroup },
                null
            )
        );
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-1d)]
    public void InvalidPaymentsCannotReachTheWallet(double payment) =>
        Assert.Throws<InvalidDataException>(() => RepairDefinitions.PaymentCents(payment));

    [Fact]
    public async Task UpwellRepairMonikerQuotesAndRepairsForFreeThroughTheResidentWorld()
    {
        using StructureFixture f = new(liveWorld: true);
        var structure = f.Online();
        var docked = f.Db.Services.GetRequiredService<IStationDocking>().Dock(f.PilotId, f.ShipId, structure.Id);
        var live = f.Db.Services.GetRequiredService<LiveWorld>();
        using (var transaction = live.Economy.Begin(new(pilots: [f.PilotId], ships: [docked.ShipId])))
        {
            var damage =
                transaction.Set<ShipHealthState>().Find(docked.ShipId)
                ?? transaction.Add(new ShipHealthState { ShipId = docked.ShipId }).Entity;
            damage.ArmorDamage = 10;
            damage.StructureDamage = 20;
            damage.UpdatedAt = f.Clock.Now;
            transaction.Commit();
        }
        var repair = f.Db.Services.GetRequiredService<IPilotRepair>();
        var wallets = f.Db.Services.GetRequiredService<IPilotWalletReader>();
        long balance = wallets.Balance(f.PilotId);
        using var scope = f.Db.Services.CreateScope();
        using PilotCallContext context = new(
            1000001,
            docked.Account,
            [docked],
            p => new(f.Db.Store, p, f.Clock, new(), f.Db.Objects),
            42,
            SignedSettings.Empty
        );
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        context.Select(docked);
        List<object?> ids = [docked.ShipId];
        const long systemGroup = 5;
        object?[] nativeBind = [structure.Id, (long)docked.SystemId, systemGroup];
        Assert.Same(PilotCallResult.Unsupported, Bind([structure.Id, structure.Id, (long)RepairDefinitions.StationGroup], null));
        Assert.Same(PilotCallResult.Unsupported, Bind([structure.Id, (long)docked.SystemId + 1, systemGroup], null));

        var binding = Assert.IsType<BoundPilotReply>(
            Assert.IsType<PilotCallResult.Success>(Bind(nativeBind, ["GetRepairQuotes", new object?[] { ids }])).Reply
        );
        Assert.Equal("repairSvc", context.ResolveReference(binding.Reference.Id));
        var quotes = Assert.IsType<Dictionary<long, object?>>(Wire(binding.Reply));
        var quote = Assert.IsType<BlueInstance>(Assert.Single(Assert.IsType<List<object?>>(quotes[docked.ShipId])));
        var fields = BlueRead.Fields(quote.State);
        Assert.Equal(30d, fields["damage"]);
        Assert.Equal(0d, fields["costToRepairOneUnitOfDamage"]);
        Assert.IsType<PilotCallResult.Failure>(Call([ids, 1L]));
        Assert.IsType<PilotCallResult.Failure>(Call([new List<object?> { docked.ShipId, long.MaxValue }]));
        Assert.Equal(30d, Assert.Single(repair.Quotes(f.PilotId, structure.Id, [docked.ShipId])[docked.ShipId]).Damage);

        using (var action = live.Economy.Begin(new(systems: [structure.SystemId])))
        {
            action.Set<SavedStructure>().Find(structure.Id)!.HasCore = false;
            action.Commit();
        }
        Assert.IsType<PilotCallResult.Failure>(Call([ids]));
        using (var action = live.Economy.Begin(new(systems: [structure.SystemId])))
        {
            action.Set<SavedStructure>().Find(structure.Id)!.HasCore = true;
            action.Commit();
        }

        var repaired = Assert.IsType<PilotCallResult.Success>(Bind(nativeBind, ["RepairItemsInStructure", new object?[] { ids }]));
        Assert.Null(Wire(Assert.IsType<BoundPilotReply>(repaired.Reply).Reply));
        Assert.Equal(0d, Assert.Single(repair.Quotes(f.PilotId, structure.Id, [docked.ShipId])[docked.ShipId]).Damage);
        Assert.Equal(balance, wallets.Balance(f.PilotId));
        Assert.Empty(repair.Payments(f.PilotId));
        Assert.DoesNotContain(context.Notifications, note => note.Name == "OnAccountChange");
        Assert.Contains(context.Notifications, note => note.Name == "OnModuleAttributeChanges");
        await live.FlushAsync();
        using var file = WorldConnections.FileConnection(f.Db.Path);
        using WorldDbContext saved = new(file);
        var condition = saved.Set<ShipHealthState>().Find(docked.ShipId)!;
        Assert.Equal(0d, condition.ArmorDamage);
        Assert.Equal(0d, condition.StructureDamage);

        PilotCallResult Call(object?[] args) => router.Call(context, "repairSvc", "RepairItemsInStructure", args, _ => { });
        PilotCallResult Bind(object?[] bind, object?[]? first) =>
            router.Call(context, "repairSvc", "MachoBindObject", new object?[] { bind, first }, _ => { });

        static object? Wire(BlueModel model) => BlueMarshal.Decode(BlueMarshal.Encode(model));
    }
}
