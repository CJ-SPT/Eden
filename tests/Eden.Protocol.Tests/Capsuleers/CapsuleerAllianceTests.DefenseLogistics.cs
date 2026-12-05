using Eden.Data.World.Alliances;
using Eden.Data.World.Capsuleers;
using Eden.Data.World.Combat;
using Eden.Data.World.Corporations;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Sovereignty;
using Eden.Data.World.Structures;
using Eden.Gameplay.Alliances;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Ships;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Structures;
using Eden.Protocol.Tests.Sovereignty;
using Eden.Server;
using Eden.Server.Maintenance;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Inventory;
using Eden.World.Market;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Sovereignty;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Capsuleers;

public sealed partial class CapsuleerAllianceTests
{
    private const int DefenseFuelSupplier = 60003760;
    private const int DefenseFuelType = SovereigntyCaptureFixture.Strontium;
    private const long DefenseFuelPrice = 100;

    [Fact]
    public async Task DryGuardStocksFuelWhileClaimsAreQuietAndRespondsAcrossRestart()
    {
        const int shipment = 4;
        long reserve = AllianceBillingRules.Amount(1);
        long funded = reserve + 100_000 * MarketDefinitions.CentsPerIsk;
        using CapsuleerHaulerTests.Fixture fixture = new(legacyFounders: false, isolateRoute: true);
        PrepareHeldClaims(fixture, regionalSupplier: true);

        int corporation;
        int headquarters;
        long pilot;
        long ship;
        SovereigntyClaim oldest;
        SovereigntyClaim later;
        using (var seeded = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true))
        {
            var live = seeded.GetRequiredService<LiveWorld>();
            var claims = seeded.GetRequiredService<ISovereignty>();
            (corporation, headquarters, pilot, _) = SeedHeldClaims(seeded, fixture, primaryFuel: 0, backupFuel: 0, treasury: funded);
            oldest = Assert.IsType<SovereigntyClaim>(claims.Read(OldestDefenseSystem));
            later = Assert.IsType<SovereigntyClaim>(claims.Read(LaterDefenseSystem));
            using CatalogDbContext catalog = new(fixture.Database.CatalogPath);
            long sellerStock;
            using (var setup = live.Economy.Begin(TransactionParticipants.None))
            {
                var economy = setup.Set<SavedWorldEconomy>().Find(WorldEconomySettings.SingletonId)!;
                economy.TestingMarket = false;
                economy.TestingGrants = false;
                ship = setup.Pilots.Find(pilot)!.ActiveShipId;
                var legacy = new HaulerProgress(HaulerActivity.Docked, 0, 0, ship, headquarters, 0, new NavigationState().Capture())
                {
                    HomeDefenseAllianceId = later.AllianceId,
                };
                new HaulerCheckpoint(pilot, legacy).Apply(setup);
                sellerStock = StockDefenseFuel(setup, catalog, funded, shipment);
                setup.Commit();
            }
            ListDefenseFuel(seeded, sellerStock, shipment);
            await live.FlushAsync();
        }

        long purchase;
        long chargedBalance;
        int readyFuel;
        int fuelPerCycle;
        using (var resupplying = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true))
        {
            var live = resupplying.GetRequiredService<LiveWorld>();
            var entosis = resupplying.GetRequiredService<IPilotEntosis>();
            var scheduler = resupplying.GetRequiredService<CapsuleerScheduler>();
            using CatalogDbContext catalog = new(fixture.Database.CatalogPath);
            var profile = EntosisCatalog.Module(catalog.FittingAttributes(CapsuleerAllianceRules.ExpeditionLink), 1);
            long duration = EntosisCatalog.Defense(catalog, false).Duration;
            fuelPerCycle = profile.FuelQuantity;
            int minimumFuel = CapsuleerHauler.RequiredExpeditionCycles(duration, profile) * fuelPerCycle;
            live.Economy.Read(world =>
            {
                var legacy = Assert.IsType<HaulerProgress>(HaulerCheckpoint.Read(world, live, pilot));
                Assert.Equal((ship, (int?)later.AllianceId, 0), (legacy.ShipId, legacy.HomeDefenseAllianceId, FuelInHold(world, ship)));
                Assert.Null(legacy.SovereigntyExpedition);
                Assert.Empty(DefenseFuelFills(world, pilot));
                return true;
            });
            Assert.Equal(1d, entosis.Hub(oldest.SystemId)!.Conflict!.Capture.Value);
            Assert.Equal(1d, entosis.Hub(later.SystemId)!.Conflict!.Capture.Value);

            StartDefenseReplay(resupplying);
            AdvanceDefenseReplay(
                resupplying,
                fixture,
                pilot,
                750,
                () => scheduler.Hauler(pilot)?.Work.CorporationSupply?.RegionalStock is not null
            );
            var supply = scheduler.Hauler(pilot)!.Work;
            Assert.Equal(DefenseFuelSupplier, supply.CorporationSupply!.RegionalStock!.Supplier);
            Assert.Null(supply.HomeDefenseAllianceId);
            Assert.Null(supply.SovereigntyExpedition);
            Assert.Empty(entosis.Cycles(pilot));

            AdvanceDefenseReplay(
                resupplying,
                fixture,
                pilot,
                1700,
                () =>
                    scheduler.Hauler(pilot)
                        is { Pilot.Position: null, Work: { CorporationSupply: null, SovereigntyExpedition: null } } guard
                    && guard.Pilot.DockedLocationId == headquarters
                    && guard.Work.HomeDefenseAllianceId == later.AllianceId
                    && live.Economy.Read(world => FuelInHold(world, ship)) >= minimumFuel
            );
            Assert.Empty(entosis.Cycles(pilot));
            Assert.Equal(1d, entosis.Hub(oldest.SystemId)!.Conflict!.Capture.Value);
            Assert.Equal(1d, entosis.Hub(later.SystemId)!.Conflict!.Capture.Value);
            (purchase, chargedBalance, readyFuel) = live.Economy.Read(world =>
            {
                var execution = Assert.Single(DefenseFuelFills(world, pilot));
                Assert.Equal((DefenseFuelPrice, shipment), (execution.PriceCents, execution.Quantity));
                var order = Assert.Single(
                    world.Filter<SavedPersonalOrder>(entry => entry.CorporationId == corporation),
                    entry => entry.Bid && entry.StationId == DefenseFuelSupplier && entry.TypeId == DefenseFuelType
                );
                Assert.Equal((PersonalOrderStatus.Filled, 0), (order.Status, order.Remaining));
                long fee = PilotMarketStore.SupplyBrokerFee(world, catalog, pilot, DefenseFuelSupplier, order.PriceCents, order.Entered);
                long balance = world.Set<SavedCorporation>().Find(corporation)!.BalanceCents;
                Assert.Equal(funded - DefenseFuelPrice * shipment - fee, balance);
                Assert.True(balance >= reserve);
                int fuel = FuelInHold(world, ship);
                Assert.Equal(shipment, DefenseDepotFuel(world, corporation, headquarters) + fuel);
                return (execution.Id, balance, fuel);
            });
            await live.FlushAsync();
        }

        using var defending = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true);
        var restored = defending.GetRequiredService<LiveWorld>();
        var restoredEntosis = defending.GetRequiredService<IPilotEntosis>();
        var restoredClaims = defending.GetRequiredService<ISovereignty>();
        restored.Economy.Read(world =>
        {
            var guard = Assert.IsType<HaulerProgress>(HaulerCheckpoint.Read(world, restored, pilot));
            Assert.Equal((ship, (int?)later.AllianceId, readyFuel), (guard.ShipId, guard.HomeDefenseAllianceId, FuelInHold(world, ship)));
            Assert.Null(guard.SovereigntyExpedition);
            Assert.Equal(purchase, Assert.Single(DefenseFuelFills(world, pilot)).Id);
            return true;
        });

        Assert.Equal(1d, restoredEntosis.Hub(later.SystemId)!.Conflict!.Capture.Value);
        using (var disruption = restored.Economy.Begin(TransactionParticipants.None))
        {
            var conflict = disruption.Set<SavedSovereigntyConflict>().Find(later.SystemId)!;
            conflict.Value = 0.05;
            conflict.UpdatedAt = fixture.Clock.Now;
            disruption.Commit();
        }
        StartDefenseReplay(defending);
        AdvanceDefenseReplay(defending, fixture, pilot, 900, () => restoredEntosis.Cycles(pilot).Any(cycle => cycle.HubId == later.HubId));
        var cycle = Assert.Single(restoredEntosis.Cycles(pilot));
        Assert.Equal((ship, later.HubId), (cycle.ShipId, cycle.HubId));
        Assert.Equal(readyFuel - fuelPerCycle, restored.Economy.Read(world => FuelInHold(world, ship)));
        AdvanceDefenseReplay(defending, fixture, pilot, 1300, () => restoredEntosis.Hub(later.SystemId)!.Conflict!.Capture.Value == 1);
        Assert.Equal(oldest, restoredClaims.Read(oldest.SystemId));
        Assert.Equal(later, restoredClaims.Read(later.SystemId));
        restored.Economy.Read(world =>
        {
            Assert.Equal(chargedBalance, world.Set<SavedCorporation>().Find(corporation)!.BalanceCents);
            Assert.Equal(purchase, Assert.Single(DefenseFuelFills(world, pilot)).Id);
            return true;
        });
        AssertUnattended(defending);
    }

    [Fact]
    public async Task LostDefenderReplenishesAllianceFromRegionalFuelAcrossRestart()
    {
        const int supplier = DefenseFuelSupplier;
        const int strontium = DefenseFuelType;
        const int shipment = 3;
        const long unitPrice = DefenseFuelPrice;
        long reserve = AllianceBillingRules.Amount(1);
        long funded = reserve + 100_000 * MarketDefinitions.CentsPerIsk;
        using CapsuleerHaulerTests.Fixture fixture = new(legacyFounders: false, isolateRoute: true);
        PrepareHeldClaims(fixture, regionalSupplier: true);

        int corporation;
        int headquarters;
        long primary;
        long backup;
        long lostShip;
        long backupShip;
        long chargedBalance;
        SovereigntyClaim oldest;
        SovereigntyClaim later;
        FreightStack loaded;
        long purchase;
        using (var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true))
        {
            var live = host.GetRequiredService<LiveWorld>();
            var scheduler = host.GetRequiredService<CapsuleerScheduler>();
            var entosis = host.GetRequiredService<IPilotEntosis>();
            var claims = host.GetRequiredService<ISovereignty>();
            (corporation, headquarters, primary, backup) = SeedHeldClaims(host, fixture, primaryFuel: 16, backupFuel: 0, treasury: reserve);
            oldest = Assert.IsType<SovereigntyClaim>(claims.Read(OldestDefenseSystem));
            later = Assert.IsType<SovereigntyClaim>(claims.Read(LaterDefenseSystem));
            using CatalogDbContext catalog = new(fixture.Database.CatalogPath);
            Assert.NotEqual(catalog.RequireStation(headquarters).RegionId, catalog.RequireStation(supplier).RegionId);
            _ = entosis.Hub(later.SystemId);
            using (var disruption = live.Economy.Begin(TransactionParticipants.None))
            {
                disruption.Set<SavedWorldEconomy>().Find(WorldEconomySettings.SingletonId)!.TestingMarket = false;
                disruption.Set<SavedWorldEconomy>().Find(WorldEconomySettings.SingletonId)!.TestingGrants = false;
                var conflict = disruption.Set<SavedSovereigntyConflict>().Find(later.SystemId)!;
                conflict.Value = 0.05;
                conflict.UpdatedAt = fixture.Clock.Now;
                disruption.Commit();
            }
            StartDefenseReplay(host);
            Advance(host, 600, () => entosis.Cycles(primary).Any(cycle => cycle.HubId == later.HubId));
            var lostCycle = Assert.Single(entosis.Cycles(primary));
            lostShip = lostCycle.ShipId;
            Assert.Equal(later.HubId, lostCycle.HubId);
            Assert.Equal(15, live.Economy.Read(world => FuelInHold(world, lostShip)));

            long sellerStock;
            using (var loss = live.Economy.Begin(TransactionParticipants.None))
            {
                var victim = loss.Pilots.Find(primary)!;
                var seller = loss.Pilots.Find(Observer)!;
                var position = Assert.IsType<FlightPosition>(victim.ActiveShip.Position);
                Assert.Equal(later.SystemId, position.SystemId);
                ShipLossPersistence.Apply(
                    loss,
                    catalog,
                    victim,
                    null,
                    lostShip,
                    later.SystemId,
                    position,
                    fixture.Clock.Now,
                    new LostDefenseCargo(),
                    PilotInteractionHistoryStore.Player(loss, seller, seller.ActiveShipId)
                );
                loss.Add(new SavedCapsuleerSuspension { PilotId = primary });
                sellerStock = StockDefenseFuel(loss, catalog, funded, shipment);
                backupShip = loss.Pilots.Find(backup)!.ActiveShipId;
                loss.Commit();
            }
            ListDefenseFuel(host, sellerStock, shipment);
            scheduler.PopulationPrepared(HeadquartersSystem);
            entosis.Advance(later.SystemId, fixture.Clock.Now);
            live.Economy.Read(world =>
            {
                var loss = Assert.IsType<ShipLoss>(world.Set<ShipLoss>().Find(lostShip));
                Assert.Equal((primary, later.SystemId, (long?)Observer), (loss.PilotId, loss.SystemId, loss.AttackerPilotId));
                Assert.Null(world.Ships.Find(lostShip));
                Assert.Equal(FleetDefinitions.CapsuleType, world.Pilots.Find(primary)!.ActiveShip.TypeId);
                Assert.Single(CapsuleerCorporations.Organization(world, primary).FleetLosses!, entry => entry.ShipId == lostShip);
                Assert.Equal(0, FuelInHold(world, backupShip));
                Assert.DoesNotContain(
                    world.Filter<SavedEntosisCycle>(cycle => cycle.PilotId == primary),
                    cycle => cycle.ShipId == lostShip && cycle.Contributing
                );
                return true;
            });
            Assert.Equal(later, claims.Read(later.SystemId));
            Assert.Null(scheduler.Hauler(backup)?.Work.CorporationSupply?.RegionalStock);
            Assert.Null(scheduler.Hauler(backup)?.Work.SovereigntyExpedition);
            Assert.Empty(entosis.Cycles(backup));
            Assert.Equal(reserve, CorporationBalance(live));
            Assert.Empty(live.Economy.Read(world => SupplierFills(world)));
            Assert.Empty(
                live.Economy.Read(world => world.Filter<SavedPersonalOrder>(entry => entry.CorporationId == corporation).ToArray())
            );
            Assert.Equal(0, live.Economy.Read(world => DepotFuel(world)));

            using (var funding = live.Economy.Begin(TransactionParticipants.None))
            {
                funding.Remove(funding.Set<SavedCapsuleerSuspension>().Find(backup)!);
                var courier = host.GetRequiredService<SqliteWorld>().FindPilot(funding, -1, backup)!;
                var avoided = new HashSet<int>();
                Assert.Null(
                    host.GetRequiredService<CapsuleerIndustry>()
                        .PlanRegionalStock(funding, catalog, live, courier, avoided, fixture.Clock.Now)
                );
                funding.Set<SavedCorporation>().Find(corporation)!.BalanceCents = funded;
                Assert.NotNull(
                    host.GetRequiredService<CapsuleerIndustry>()
                        .PlanRegionalStock(funding, catalog, live, courier, avoided, fixture.Clock.Now)
                );
                funding.Commit();
            }
            scheduler.PopulationPrepared(HeadquartersSystem);
            Advance(host, 1100, () => scheduler.Hauler(backup)?.Work.CorporationSupply?.RegionalStock is not null);
            var supplierTrip = scheduler.Hauler(backup)!.Work;
            var regional = supplierTrip.CorporationSupply!.RegionalStock!;
            Assert.Equal((headquarters, supplier), (regional.Headquarters, regional.Supplier));
            var requested = Assert.Single(regional.Purchases);
            Assert.Equal((strontium, shipment + 1), (requested.TypeId, requested.Quantity));
            Assert.Equal(new[] { HeadquartersSystem, ObserverSystem }, supplierTrip.Journey!.Systems);
            Advance(host, 850, () => scheduler.Hauler(backup) is { Pilot.Position: not null, Work.Freight.Stacks.Length: 1 });
            var outbound = scheduler.Hauler(backup)!;
            loaded = Assert.Single(outbound.Work.Freight!.Stacks);
            Assert.Equal((strontium, shipment, headquarters), (loaded.TypeId, loaded.Quantity, outbound.Work.Freight.Destination));
            Assert.Equal(new[] { ObserverSystem, HeadquartersSystem }, outbound.Work.Journey!.Systems);
            (purchase, chargedBalance) = live.Economy.Read(world =>
            {
                Assert.Equal(0, DepotFuel(world));
                var cargo = Assert.IsType<OwnedItem>(world.Set<OwnedItem>().Find(loaded.ItemId));
                Assert.Equal((backup, backupShip, shipment), (cargo.OwnerId, cargo.LocationId, cargo.Quantity));
                var execution = Assert.Single(SupplierFills(world));
                Assert.Equal((unitPrice, shipment, 0L), (execution.PriceCents, execution.Quantity, execution.WalletAmountCents));
                var sellerFill = Assert.Single(
                    world.Filter<MarketExecution>(entry => entry.PilotId == Observer),
                    entry => !entry.IsBuy && entry.TypeId == strontium && entry.StationId == supplier
                );
                Assert.Equal(
                    ((long)corporation, unitPrice, shipment),
                    (sellerFill.CounterpartyId, sellerFill.PriceCents, sellerFill.Quantity)
                );
                var order = Assert.Single(
                    world.Filter<SavedPersonalOrder>(entry => entry.CorporationId == corporation),
                    entry => entry.Bid && entry.StationId == supplier && entry.TypeId == strontium
                );
                Assert.Equal((PersonalOrderStatus.Filled, 0, 0L), (order.Status, order.Remaining, order.EscrowCents));
                long fee = PilotMarketStore.SupplyBrokerFee(world, catalog, backup, supplier, order.PriceCents, order.Entered);
                long balance = world.Set<SavedCorporation>().Find(corporation)!.BalanceCents;
                Assert.Equal(funded - unitPrice * shipment - fee, balance);
                Assert.True(balance >= reserve);
                return (execution.Id, balance);
            });
            Assert.Empty(entosis.Cycles(backup));
            await live.FlushAsync();
        }

        using var reopened = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true);
        var restored = reopened.GetRequiredService<LiveWorld>();
        var restoredScheduler = reopened.GetRequiredService<CapsuleerScheduler>();
        var restoredEntosis = reopened.GetRequiredService<IPilotEntosis>();
        var restoredClaims = reopened.GetRequiredService<ISovereignty>();
        restored.Economy.Read(world =>
        {
            var work = Assert.IsType<HaulerProgress>(HaulerCheckpoint.Read(world, restored, backup));
            Assert.Equal(loaded, Assert.Single(work.Freight!.Stacks));
            Assert.Equal(backupShip, world.Set<OwnedItem>().Find(loaded.ItemId)!.LocationId);
            Assert.Equal(purchase, Assert.Single(SupplierFills(world)).Id);
            return true;
        });
        StartDefenseReplay(reopened);
        Advance(reopened, 850, () => restored.Economy.Read(world => DepotFuel(world)) == shipment);
        Assert.Equal(chargedBalance, CorporationBalance(restored));
        Assert.Empty(restoredEntosis.Cycles(backup));
        Advance(reopened, 900, () => restoredEntosis.Cycles(backup).Any(cycle => cycle.HubId == later.HubId));
        var paid = Assert.Single(restoredEntosis.Cycles(backup));
        Assert.Equal((backupShip, later.HubId), (paid.ShipId, paid.HubId));
        var restoredDefense = Assert.IsType<SovereigntyExpedition>(restoredScheduler.Hauler(backup)?.Work.SovereigntyExpedition);
        Assert.Equal((SovereigntyDuty.Defend, (int?)later.SystemId), (restoredDefense.Duty, restoredDefense.HomeSystemId));
        Assert.Equal(shipment - 1, restored.Economy.Read(world => DepotFuel(world) + FuelInHold(world, backupShip)));
        Advance(reopened, 1300, () => restoredEntosis.Hub(later.SystemId)!.Conflict!.Capture.Value == 1);
        Advance(
            reopened,
            1300,
            () =>
                restoredScheduler.Hauler(backup) is { Work.SovereigntyExpedition.Returning: true, Pilot.Position: null } worker
                && worker.Pilot.DockedLocationId == headquarters
                && restoredEntosis.Cycles(backup).Count == 0
        );
        Advance(reopened, 120, () => restoredScheduler.Hauler(backup) is { Work.SovereigntyExpedition: null });
        Assert.Null(restoredScheduler.Hauler(backup)!.Work.HomeDefenseAllianceId);
        Assert.Equal(oldest, restoredClaims.Read(oldest.SystemId));
        Assert.Equal(later, restoredClaims.Read(later.SystemId));
        Assert.InRange(restored.Economy.Read(world => DepotFuel(world) + FuelInHold(world, backupShip)), 0, 1);
        Assert.Equal(chargedBalance, CorporationBalance(restored));
        Assert.Equal(purchase, restored.Economy.Read(world => Assert.Single(SupplierFills(world)).Id));
        AssertUnattended(reopened);

        void Advance(ServiceProvider host, int seconds, Func<bool> ready) => AdvanceDefenseReplay(host, fixture, backup, seconds, ready);

        int DepotFuel(WorldAction world) => DefenseDepotFuel(world, corporation, headquarters);

        MarketExecution[] SupplierFills(WorldAction world) => DefenseFuelFills(world, backup);

        long CorporationBalance(LiveWorld live) =>
            live.Economy.Read(world => world.Set<SavedCorporation>().Find(corporation)!.BalanceCents);
    }

    [Fact]
    public async Task SecondaryHubReceivesPaidRegionalReagentsAcrossRestart()
    {
        const int upgradeType = 81615;
        const int supplier = DefenseFuelSupplier;
        const long price = DefenseFuelPrice;
        const int localStock = 1;
        long reserve = AllianceBillingRules.Amount(1);
        long funded = reserve + 6_000_000 * MarketDefinitions.CentsPerIsk;
        using CapsuleerHaulerTests.Fixture fixture = new(legacyFounders: false, isolateRoute: true);
        PrepareHeldClaims(fixture, regionalSupplier: false);
        using CatalogDbContext catalog = new(fixture.Database.CatalogPath);
        var upgrade = SovereigntyResourceCatalog.Upgrades(catalog).Single(definition => definition.TypeId == upgradeType);
        int reagent = upgrade.FuelTypeId;
        int shipment = checked((int)(upgrade.StartupFuel + 3 * upgrade.HourlyFuel));
        int requested = checked((int)(upgrade.StartupFuel + 4 * upgrade.HourlyFuel));
        Assert.True(shipment < requested);

        int corporation;
        int headquarters;
        long pilot;
        long ship;
        long purchase;
        long chargedBalance;
        SovereigntyClaim oldest;
        SovereigntyClaim later;
        FreightStack loaded;
        using (var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true))
        {
            var live = host.GetRequiredService<LiveWorld>();
            var scheduler = host.GetRequiredService<CapsuleerScheduler>();
            var claims = host.GetRequiredService<ISovereignty>();
            (corporation, headquarters, pilot, _) = SeedHeldClaims(host, fixture, primaryFuel: 16, backupFuel: 0, treasury: reserve);
            oldest = Assert.IsType<SovereigntyClaim>(claims.Read(OldestDefenseSystem));
            later = Assert.IsType<SovereigntyClaim>(claims.Read(LaterDefenseSystem));
            Assert.Equal(catalog.RequireStation(headquarters).RegionId, catalog.RequireStation(supplier).RegionId);
            long sellerStock;
            using (var setup = live.Economy.Begin(TransactionParticipants.None))
            {
                var economy = setup.Set<SavedWorldEconomy>().Find(WorldEconomySettings.SingletonId)!;
                economy.TestingMarket = false;
                economy.TestingGrants = false;
                ship = setup.Pilots.Find(pilot)!.ActiveShipId;
                // The replay suspends the rest of the founding roster to isolate the courier.
                long ceo = setup.Set<SavedCorporation>().Find(corporation)!.CeoId;
                Assert.True(CorporationBillingStore.DefaultAllianceMaintenance(setup, ceo));
                var planet = SovereigntyResourceCatalog
                    .System(catalog, later.SystemId)
                    .Planets.First(row => row.Workforce >= upgrade.Workforce);
                long hook = setup.NextItemId();
                setup.Add(
                    new SavedStructure
                    {
                        Id = hook,
                        TypeId = SovereigntyResourceRules.SkyhookTypeId,
                        Name = "Secondary claim workforce skyhook",
                        CorporationId = corporation,
                        SystemId = later.SystemId,
                        State = StructureState.ShieldVulnerable,
                    }
                );
                setup.Add(
                    new SavedSovereigntySkyhook
                    {
                        Id = hook,
                        SystemId = later.SystemId,
                        PlanetId = planet.PlanetId,
                        CorporationId = corporation,
                        Active = true,
                        OnlineAt = fixture.Clock.Now,
                        UpdatedAt = fixture.Clock.Now,
                    }
                );
                setup.Add(
                    new SavedSovereigntyUpgrade
                    {
                        Id = setup.Next("WorldSovereigntyUpgrade"),
                        HubId = later.HubId,
                        SystemId = later.SystemId,
                        TypeId = upgradeType,
                        ConfiguredOnline = true,
                        PowerState = SovereigntyUpgradePower.Pending,
                    }
                );
                SovereigntyResourcePersistence.Refresh(setup, catalog, fixture.Clock.Now);
                Assert.Equal(SovereigntyUpgradePower.Pending, Assert.Single(HubUpgrades(setup)).PowerState);
                Assert.Empty(OwnedReagents(setup));
                sellerStock = StockDefenseFuel(setup, catalog, funded, shipment, reagent);
                setup.Commit();
            }
            ListDefenseFuel(host, sellerStock, shipment, reagent);
            using (var funding = live.Economy.Begin(TransactionParticipants.None))
            {
                var courier = host.GetRequiredService<SqliteWorld>().FindPilot(funding, CapsuleerCommunityStore.MinerAccountId, pilot)!;
                Assert.Null(
                    host.GetRequiredService<CapsuleerIndustry>()
                        .PlanRegionalStock(funding, catalog, live, courier, new HashSet<int>(), fixture.Clock.Now)
                );
                funding.Set<SavedCorporation>().Find(corporation)!.BalanceCents = funded;
                funding.Commit();
            }

            StartDefenseReplay(host);
            AdvanceDefenseReplay(
                host,
                fixture,
                pilot,
                750,
                () => scheduler.Hauler(pilot)?.Work.CorporationSupply?.RegionalStock is not null
            );
            var supplierTrip = scheduler.Hauler(pilot)!.Work;
            var regional = supplierTrip.CorporationSupply!.RegionalStock!;
            Assert.Equal((headquarters, supplier), (regional.Headquarters, regional.Supplier));
            var demand = Assert.Single(regional.Purchases);
            Assert.Equal((reagent, price, shipment), (demand.TypeId, demand.LimitPriceCents, demand.Quantity));
            Assert.Equal(new[] { HeadquartersSystem, ObserverSystem }, supplierTrip.Journey!.Systems);

            AdvanceDefenseReplay(
                host,
                fixture,
                pilot,
                1000,
                () => scheduler.Hauler(pilot) is { Pilot.Position: not null, Work.Freight.Stacks.Length: 1 }
            );
            var returning = scheduler.Hauler(pilot)!.Work;
            loaded = Assert.Single(returning.Freight!.Stacks);
            Assert.Equal((reagent, shipment, headquarters), (loaded.TypeId, loaded.Quantity, returning.Freight.Destination));
            Assert.Equal(new[] { ObserverSystem, HeadquartersSystem }, returning.Journey!.Systems);
            (purchase, chargedBalance) = live.Economy.Read(world =>
            {
                var cargo = Assert.Single(OwnedReagents(world));
                Assert.Equal((loaded.ItemId, pilot, ship, shipment), (cargo.Id, cargo.OwnerId, cargo.LocationId, cargo.Quantity));
                var trade = Assert.Single(ReagentPurchases(world));
                Assert.Equal((supplier, Observer), (trade.StationId, trade.CounterpartyId));
                Assert.Equal((price, shipment, 0L), (trade.PriceCents, trade.Quantity, trade.WalletAmountCents));
                var order = Assert.Single(
                    world.Filter<SavedPersonalOrder>(entry => entry.CorporationId == corporation),
                    entry => entry.Bid && entry.StationId == supplier && entry.TypeId == reagent
                );
                Assert.Equal(
                    (PersonalOrderStatus.Filled, shipment, 0, 0L),
                    (order.Status, order.Entered, order.Remaining, order.EscrowCents)
                );
                long fee = PilotMarketStore.SupplyBrokerFee(world, catalog, pilot, supplier, order.PriceCents, order.Entered);
                long balance = Balance(world);
                Assert.Equal(funded - price * shipment - fee, balance);
                Assert.True(balance >= reserve);
                return (trade.Id, balance);
            });
            await live.FlushAsync();
        }

        using var reopened = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true);
        var restored = reopened.GetRequiredService<LiveWorld>();
        var restoredScheduler = reopened.GetRequiredService<CapsuleerScheduler>();
        var restoredClaims = reopened.GetRequiredService<ISovereignty>();
        restored.Economy.Read(world =>
        {
            var work = Assert.IsType<HaulerProgress>(HaulerCheckpoint.Read(world, restored, pilot));
            Assert.Equal(loaded, Assert.Single(work.Freight!.Stacks));
            Assert.Equal(loaded.ItemId, Assert.Single(OwnedReagents(world)).Id);
            Assert.Equal(purchase, Assert.Single(ReagentPurchases(world)).Id);
            return true;
        });
        using (var local = restored.Economy.Begin(TransactionParticipants.None))
        {
            InventoryPersistence.MergeOutput(local, catalog, pilot, headquarters, (int)InventoryFlag.Hangar, reagent, localStock);
            local.Commit();
        }
        StartDefenseReplay(reopened);
        AdvanceDefenseReplay(
            reopened,
            fixture,
            pilot,
            1800,
            () => restoredScheduler.Hauler(pilot)?.Work.SovereigntyExpedition is { Duty: SovereigntyDuty.ReagentDelivery, Returning: false }
        );
        var delivery = restoredScheduler.Hauler(pilot)!.Work.SovereigntyExpedition!;
        int delivered = shipment + localStock;
        Assert.Equal(((long?)later.HubId, later.SystemId, delivered), (delivery.HubId, delivery.TargetSystemId, delivery.CargoQuantity));
        restored.Economy.Read(world =>
        {
            var cargo = Assert.Single(OwnedReagents(world));
            Assert.Equal((delivery.CargoId, pilot, ship, delivered), (cargo.Id, cargo.OwnerId, cargo.LocationId, cargo.Quantity));
            return true;
        });

        AdvanceDefenseReplay(
            reopened,
            fixture,
            pilot,
            1200,
            () => restored.Economy.Read(world => HubUpgrades(world).Any(row => row.PowerState == SovereigntyUpgradePower.Online))
        );
        restored.Economy.Read(world =>
        {
            var fuel = Assert.Single(world.Filter<SavedSovereigntyFuel>(row => row.HubId == later.HubId));
            Assert.Equal((reagent, 3 * upgrade.HourlyFuel + localStock), (fuel.TypeId, fuel.Amount));
            Assert.True(Assert.Single(HubUpgrades(world)).StartupPaid);
            Assert.Empty(world.Filter<SavedSovereigntyFuel>(row => row.HubId == oldest.HubId));
            Assert.Empty(OwnedReagents(world));
            Assert.Equal(purchase, Assert.Single(ReagentPurchases(world)).Id);
            Assert.Equal(chargedBalance, Balance(world));
            return true;
        });

        var billing = reopened.GetRequiredService<CorporationMaintenance>();
        billing.Tick();
        var bill = restored.Economy.Read(world =>
        {
            var alliance = world.Set<SavedAlliance>().Find(later.AllianceId)!;
            Assert.True(alliance.AutomaticMaintenancePayment);
            Assert.Equal(corporation, alliance.ExecutorCorporationId);
            return Assert.Single(world.Filter<SavedAllianceBill>(row => row.AllianceId == later.AllianceId), row => row.PaidAt == null);
        });
        Assert.Equal(reserve, bill.AmountCents);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(bill.DueAt - fixture.Clock.Now));
        Assert.Equal(bill.DueAt, fixture.Clock.Now);
        billing.Tick();
        billing.Tick();
        restored.Economy.Read(world =>
        {
            var paid = world.Set<SavedAllianceBill>().Find(bill.Id)!;
            Assert.Equal((corporation, bill.DueAt), (paid.PaidByCorporationId, paid.PaidAt));
            Assert.Equal(chargedBalance - reserve, Balance(world));
            Assert.Equal(purchase, Assert.Single(ReagentPurchases(world)).Id);
            return true;
        });
        Assert.Equal(oldest, restoredClaims.Read(oldest.SystemId));
        Assert.Equal(later, restoredClaims.Read(later.SystemId));
        AssertUnattended(reopened);

        IEnumerable<SavedSovereigntyUpgrade> HubUpgrades(WorldAction world) =>
            world.Filter<SavedSovereigntyUpgrade>(row => row.HubId == later.HubId);

        IEnumerable<OwnedItem> OwnedReagents(WorldAction world) =>
            world.Filter<OwnedItem>(item => item.TypeId == reagent).Where(item => item.OwnerId == corporation || item.OwnerId == pilot);

        IEnumerable<MarketExecution> ReagentPurchases(WorldAction world) =>
            world.Filter<MarketExecution>(entry => entry.PilotId == pilot).Where(entry => entry.IsBuy && entry.TypeId == reagent);

        long Balance(WorldAction world) => world.Set<SavedCorporation>().Find(corporation)!.BalanceCents;
    }

    private static long StockDefenseFuel(
        EconomyTransaction world,
        CatalogDbContext catalog,
        long balance,
        int shipment,
        int type = DefenseFuelType
    )
    {
        var seller = world.Pilots.Find(Observer)!;
        if (world.Positions.Find(seller.ActiveShipId) is { } sellerPosition)
        {
            world.Remove(sellerPosition);
        }
        seller.ActiveShip.StationId = DefenseFuelSupplier;
        var wallet = world.Set<PilotWallet>().Find(Observer) ?? world.Add(new PilotWallet { PilotId = Observer }).Entity;
        wallet.Cents = balance;
        return InventoryPersistence
            .MergeOutput(world, catalog, Observer, DefenseFuelSupplier, (int)InventoryFlag.Hangar, type, shipment)
            .Item.Id;
    }

    private static void ListDefenseFuel(ServiceProvider host, long stock, int shipment, int type = DefenseFuelType) =>
        host.GetRequiredService<IPersonalMarket>()
            .PlaceSell(Observer, [new(stock, DefenseFuelSupplier, type, DefenseFuelPrice, shipment)], 7);

    private static int FuelInHold(WorldAction world, long ship) =>
        world
            .Filter<OwnedItem>(item => item.LocationId == ship)
            .Where(item => item.TypeId == DefenseFuelType && item.FlagId == (int)InventoryFlag.Cargo)
            .Sum(item => item.Quantity);

    private static int DefenseDepotFuel(WorldAction world, int corporation, int headquarters) =>
        world
            .Filter<OwnedItem>(item => item.OwnerId == corporation)
            .Where(item =>
                item.LocationId == headquarters
                && item.FlagId == CorporationStorageRules.MarketDeliveriesFlag
                && item.TypeId == DefenseFuelType
            )
            .Sum(item => item.Quantity);

    private static MarketExecution[] DefenseFuelFills(WorldAction world, long buyer) =>
        world
            .Filter<MarketExecution>(entry => entry.PilotId == buyer)
            .Where(entry =>
                entry.IsBuy && entry.TypeId == DefenseFuelType && entry.StationId == DefenseFuelSupplier && entry.CounterpartyId == Observer
            )
            .ToArray();

    private static void StartDefenseReplay(ServiceProvider host)
    {
        StartAllianceActivity(host, unattended: true);
        host.GetRequiredService<CapsuleerScheduler>().PopulationPrepared(HeadquartersSystem);
    }

    private static void AdvanceDefenseReplay(
        ServiceProvider host,
        CapsuleerHaulerTests.Fixture fixture,
        long pilot,
        int seconds,
        Func<bool> ready
    )
    {
        var maintenance = host.GetRequiredService<CapsuleerMaintenance>();
        for (int step = 0; step < seconds && !ready(); step++)
        {
            fixture.Clock.Seconds++;
            maintenance.Tick();
        }
        AssertUnattended(host);
        if (!ready())
        {
            var scheduler = host.GetRequiredService<CapsuleerScheduler>();
            var worker = scheduler.Hauler(pilot);
            Assert.Fail(
                $"Timed out at {fixture.Clock.UtcNow}. Pilot {pilot} in {worker?.Pilot.SystemId}, "
                    + $"work {worker?.Work.Activity} {worker?.Work.WaitingReason}, expedition {worker?.Work.SovereigntyExpedition}, "
                    + $"supply {worker?.Work.CorporationSupply}, scheduler failure {scheduler.Read().LastFailure}."
            );
        }
    }

    private sealed class LostDefenseCargo : IShipLootRoll
    {
        public bool Survives() => false;
    }
}
