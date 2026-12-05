using Eden.Data.World.Capsuleers;
using Eden.Data.World.Combat;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Ships;
using Eden.Server;
using Eden.Server.Maintenance;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Inventory;
using Eden.World.Market;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Capsuleers;

public sealed partial class CapsuleerAmmunitionSupplyTests
{
    [Fact]
    public void HighsecCombatPilotChoosesReachableSuppliedCorporateStaging()
    {
        const int source = 30000142;
        using CapsuleerHaulerTests.Fixture fixture = new(legacyFounders: false, isolateRoute: true);
        PrepareRegionalTrade(fixture);
        using (var edit = new CatalogDbContext(fixture.Database.CatalogPath, writable: true))
        {
            TestCatalog.SetSystemSecurity(edit, Home, -0.2);
            TestCatalog.SetSystemSecurity(edit, source, 0.9);
        }
        UseLocalOrders(fixture, earnedPatrol: true);
        WorldInitialization.Initialize(fixture.Database, fixture.Clock);
        using CatalogDbContext catalog = new(fixture.Database.CatalogPath);
        using var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true);
        using var world = host.GetRequiredService<LiveWorld>().Economy.Begin();
        var agents = world
            .Set<SavedCapsuleerAgent>()
            .Where(agent => agent.Career == CapsuleerCareer.Hauling)
            .OrderBy(a => a.PilotId)
            .Take(2)
            .ToArray();
        var leader = world.Pilots.Find(agents[0].PilotId)!;
        leader.ActiveShip.StationId = Depot;
        int corporation = Charter(world, catalog, leader.Id, "Staging Patrol", "STGP", fixture.Clock.Now);
        var fighter = world.Pilots.Find(agents[1].PilotId)!;
        CorporationMembershipStore.Move(world, fighter, corporation, fixture.Clock.Now);
        fighter.ActiveShip.StationId = FactoryStation;
        world.RemoveRange(world.Filter<OwnedItem>(item => item.OwnerId == fighter.Id).ToArray());
        var fit = TrafficSnapshotTests.Profile() with
        {
            HullTypeId = (int)TechOneHullType.Merlin,
            Equipment =
            [
                new((int)CombatWeaponType.GatlingRailgun75mm, (int)InventoryFlag.HighSlot0, 1),
                new(CapsuleerAmmunitionSupplyRules.ChargeType, (int)InventoryFlag.HighSlot0, 200),
            ],
        };
        TrafficFitting.Apply(world, catalog, fighter.Id, fighter.ActiveShipId, fit, fixture.Clock.Now);
        var pilot = host.GetRequiredService<SqliteWorld>().FindPilot(world, -1, fighter.Id)!;
        var organization = CapsuleerCorporations.Organization(world, pilot.PilotId);
        Assert.False(CapsuleerIndustry.CanSeekCombatStaging(world, catalog, pilot, organization));
        organization = organization with { EarnedPvpShipId = fighter.ActiveShipId };
        CapsuleerCorporations.SaveOrganization(world, fighter.Id, organization);
        Assert.True(CapsuleerIndustry.CanSeekCombatStaging(world, catalog, pilot, organization));
        Assert.Null(CapsuleerIndustry.CombatStaging(world, catalog, pilot, new HashSet<int>()));
        foreach (var part in CapsuleerReplacementRules.MerlinParts)
        {
            InventoryPersistence.MergeOutput(
                world,
                catalog,
                corporation,
                Depot,
                CorporationStorageRules.MarketDeliveriesFlag,
                part.TypeId,
                part.Quantity
            );
        }
        Assert.Null(CapsuleerIndustry.CombatStaging(world, catalog, pilot, new HashSet<int> { Home }));
        var move = Assert.IsType<CapsuleerRelocation>(CapsuleerIndustry.CombatStaging(world, catalog, pilot, new HashSet<int>()));
        Assert.Equal(Depot, move.DestinationId);
        CapsuleerCorporations.SaveOrganization(world, fighter.Id, organization with { Relocation = move });
        var route = Assert.IsType<CapsuleerTrafficRoute>(CapsuleerCorporations.StartRelocation(world, catalog, pilot, fixture.Clock.Now));
        Assert.Equal(new[] { source, Home }, route.Systems);
        Assert.Equal(fighter.ActiveShipId, CapsuleerCorporations.Organization(world, fighter.Id).Relocation?.ShipId);
    }

    [Fact]
    public async Task PaidForwardDepotRestocksAfterCourierLossAndPersistsReadiness()
    {
        const int supplierSystem = 30000142;
        const int forwardSystem = 31000001;
        const int forward = 63000001;
        const long treasury = 100_000_000L * MarketDefinitions.CentsPerIsk;
        const long ask = MarketDefinitions.CentsPerIsk;
        var kit = CapsuleerReplacementRules.MerlinParts;
        using CapsuleerHaulerTests.Fixture fixture = new(legacyFounders: false, isolateRoute: true);
        PrepareRegionalTrade(fixture);
        using (var edit = new CatalogDbContext(fixture.Database.CatalogPath, writable: true))
        {
            TestCatalog.SetSystemSecurity(edit, Home, -0.2);
            TestCatalog.SetSystemSecurity(edit, supplierSystem, -0.2);
            TestCatalog.SetSystemSecurity(edit, forwardSystem, -0.2);
        }
        UseLocalOrders(fixture, freightSurvival: 0, fundRefits: false, earnedPatrol: true);
        WorldInitialization.Initialize(fixture.Database, fixture.Clock);
        using CatalogDbContext catalog = new(fixture.Database.CatalogPath);
        Assert.Equal(forwardSystem, catalog.RequireStation(forward).SolarSystemId);

        int corporation;
        long firstCourier;
        long backupCourier;
        long patrol;
        long lostShip;
        FreightManifest lostFreight;
        long[] lostBidIds;
        long balanceAfterFirstLoad;
        using (var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true))
        {
            var live = host.GetRequiredService<LiveWorld>();
            using (var setup = live.Economy.Begin())
            {
                var economy = setup.Set<SavedWorldEconomy>().Find(WorldEconomySettings.SingletonId)!;
                economy.TestingMarket = false;
                economy.TestingGrants = false;
                var agents = setup.Set<SavedCapsuleerAgent>().OrderBy(agent => agent.PilotId).ToArray();
                var crew = agents.Where(agent => agent.Career == CapsuleerCareer.Hauling).Take(3).ToArray();
                Assert.Equal(3, crew.Length);
                firstCourier = crew[0].PilotId;
                backupCourier = crew[1].PilotId;
                patrol = crew[2].PilotId;
                corporation = Charter(setup, catalog, firstCourier, "Forward Depot Patrol", "FDPT", fixture.Clock.Now);
                setup.Set<SavedCorporation>().Find(corporation)!.BalanceCents = treasury;
                foreach (var agent in agents.Except(crew))
                {
                    setup.Add(new SavedCapsuleerSuspension { PilotId = agent.PilotId });
                }

                foreach (long courier in new[] { firstCourier, backupCourier })
                {
                    var pilot = setup.Pilots.Find(courier)!;
                    if (courier == backupCourier)
                    {
                        CorporationMembershipStore.Move(setup, pilot, corporation, fixture.Clock.Now);
                    }
                    pilot.ActiveShip.StationId = Depot;
                    pilot.ActiveShip.TypeId = (int)FreightHull.Tayra;
                    var row = setup.Set<SavedCapsuleerHauler>().Single(hauler => hauler.PilotId == courier);
                    row.SourceStationId = Depot;
                    row.DestinationStationId = FactoryStation;
                    row.RouteSystems = [Home, supplierSystem];
                    row.Progress = null;
                }
                var fighter = setup.Pilots.Find(patrol)!;
                CorporationMembershipStore.Move(setup, fighter, corporation, fixture.Clock.Now);
                fighter.ActiveShip.StationId = forward;
                var patrolRow = setup.Set<SavedCapsuleerHauler>().Single(hauler => hauler.PilotId == patrol);
                patrolRow.SourceStationId = forward;
                patrolRow.DestinationStationId = Depot;
                patrolRow.RouteSystems = [forwardSystem, Home];
                setup.RemoveRange(setup.Filter<OwnedItem>(item => item.OwnerId == patrol).ToArray());
                TrafficFitting.Apply(
                    setup,
                    catalog,
                    patrol,
                    fighter.ActiveShipId,
                    TrafficSnapshotTests.Profile() with
                    {
                        HullTypeId = (int)TechOneHullType.Merlin,
                        Equipment =
                        [
                            new((int)CombatWeaponType.GatlingRailgun75mm, (int)InventoryFlag.HighSlot0, 1),
                            new(CapsuleerAmmunitionSupplyRules.ChargeType, (int)InventoryFlag.HighSlot0, 200),
                            new((int)CombatWeaponType.GatlingRailgun75mm, (int)InventoryFlag.HighSlot0 + 1, 1),
                            new(CapsuleerAmmunitionSupplyRules.ChargeType, (int)InventoryFlag.HighSlot0 + 1, 200),
                        ],
                    },
                    fixture.Clock.Now
                );
                var organization = CapsuleerCorporations.Organization(setup, patrol);
                CapsuleerCorporations.SaveOrganization(setup, patrol, organization with { EarnedPvpShipId = fighter.ActiveShipId });
                foreach (long waiting in new[] { backupCourier, patrol })
                {
                    setup.Set<SavedCapsuleerJob>().Find(waiting)!.DueTicks = TimeSpan.FromDays(1).Ticks;
                }

                var seller = setup.Pilots.Find(Customer)!;
                seller.ActiveShip.StationId = FactoryStation;
                if (setup.Positions.Find(seller.ActiveShipId) is { } position)
                {
                    setup.Remove(position);
                }
                var wallet = setup.Set<PilotWallet>().Find(Customer) ?? setup.Add(new PilotWallet { PilotId = Customer }).Entity;
                wallet.Cents = treasury;
                foreach (var part in kit)
                {
                    AddStock(setup, Customer, FactoryStation, part.TypeId, 2 * part.Quantity);
                }
                var types = kit.Select(part => part.TypeId).ToHashSet();
                var offers = setup
                    .Filter<OwnedItem>(item => item.OwnerId == Customer && item.LocationId == FactoryStation)
                    .AsEnumerable()
                    .Where(item => types.Contains(item.TypeId))
                    .Select(item => new MarketSale(item.Id, FactoryStation, item.TypeId, ask, item.Quantity))
                    .ToArray();
                Assert.Equal(kit.Count, offers.Length);
                host.GetRequiredService<PilotMarketStore>().ExecuteSell(setup, catalog, Customer, offers, 7);
                setup.Commit();
            }

            var loaded = Advance(host, firstCourier, Loaded);
            lostShip = loaded.Pilot.ShipId;
            lostFreight = loaded.Work.Freight!;
            lostBidIds = loaded.Work.CorporationSupply?.RegionalStock?.OrderIds ?? [];
            using (var world = live.Economy.Begin())
            {
                AssertLoad(world, loaded);
                AssertDepot(world, 0);
                AssertReady(host, world, expected: false);
                balanceAfterFirstLoad = AssertSettlement(world, 1);
            }
            await live.FlushAsync();
        }

        long[] retryBidIds;
        using (var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true))
        {
            var live = host.GetRequiredService<LiveWorld>();
            using (var loss = live.Economy.Begin())
            {
                var row = loss.Set<SavedCapsuleerHauler>().Single(hauler => hauler.PilotId == firstCourier);
                var work = Assert.IsType<HaulerProgress>(HaulerCheckpoint.Read(row.Progress));
                Assert.Equal(forward, work.CorporationSupply?.RegionalStock?.DeliveryStation);
                Assert.Equal(lostBidIds, work.CorporationSupply?.RegionalStock?.OrderIds);
                Assert.Equal(lostFreight.Stacks, work.Freight?.Stacks);
                AssertReady(host, loss, expected: false);
                Assert.NotEqual(lostShip, DestroyBotShip(loss, catalog, firstCourier, fixture.Clock.Now));
                loss.Set<SavedCapsuleerJob>().Find(backupCourier)!.DueTicks = checked(loss.ActiveTicks + TimeSpan.TicksPerSecond);
                Assert.Single(loss.Filter<ShipLoss>(entry => entry.ShipId == lostShip));
                AssertDepot(loss, 0);
                Assert.Equal(balanceAfterFirstLoad, AssertSettlement(loss, 1));
                loss.Commit();
            }

            var reloaded = Advance(host, backupCourier, Loaded);
            retryBidIds = reloaded.Work.CorporationSupply?.RegionalStock?.OrderIds ?? [];
            Assert.Empty(lostBidIds.Intersect(retryBidIds));
            using (var world = live.Economy.Begin())
            {
                AssertLoad(world, reloaded);
                AssertDepot(world, 0);
                AssertReady(host, world, expected: false);
                Assert.True(AssertSettlement(world, 2) < balanceAfterFirstLoad);
            }
            Advance(
                host,
                backupCourier,
                observation => observation.Work.CorporationSupply is null && observation.Pilot is { StationId: forward, Position: null }
            );
            using (var world = live.Economy.Begin())
            {
                AssertDepot(world, 1);
                AssertReady(host, world, expected: true);
            }
            await live.FlushAsync();
        }

        using var reopened = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true);
        var restoredWorld = reopened.GetRequiredService<LiveWorld>();
        using (var restored = restoredWorld.Economy.Begin())
        {
            AssertDepot(restored, 1);
            AssertReady(reopened, restored, expected: true);
            Assert.All(
                lostBidIds.Concat(retryBidIds),
                id => Assert.Equal(PersonalOrderStatus.Filled, restored.Set<SavedPersonalOrder>().Find(id)!.Status)
            );
            AssertSettlement(restored, 2);
            restored.Set<SavedCapsuleerJob>().Find(patrol)!.DueTicks = checked(restored.ActiveTicks + TimeSpan.TicksPerSecond);
            restored.Commit();
        }
        Advance(
            reopened,
            patrol,
            observation =>
                observation.Pilot is { SystemId: forwardSystem, Position: not null }
                && observation.Work.Ratting is { StationId: forward, Patrol.Kind: PatrolKind.Roam }
        );
        restoredWorld.Economy.Inspect(world =>
        {
            AssertDepot(world, 1);
            return 0;
        });

        static bool Loaded(HaulerObservation observation) =>
            observation.Work is { CorporationSupply.RegionalStock.DeliveryStation: forward, Freight.Stacks.Length: > 0 }
            && observation.Pilot.Position is not null;

        void AssertLoad(WorldAction world, HaulerObservation loaded)
        {
            var trip = Assert.IsType<RegionalStockTrip>(loaded.Work.CorporationSupply?.RegionalStock);
            Assert.Equal((Depot, FactoryStation, forward), (trip.Headquarters, trip.Supplier, trip.DeliveryStation!.Value));
            var freight = Assert.IsType<FreightManifest>(loaded.Work.Freight);
            Assert.Equal(forward, freight.Destination);
            Assert.Equal(
                kit.Select(part => (part.TypeId, part.Quantity)).Order(),
                freight.Stacks.Select(stack => (stack.TypeId, stack.Quantity)).Order()
            );
            Assert.All(
                freight.Stacks,
                stack =>
                    Assert.Equal(
                        (loaded.Pilot.PilotId, loaded.Pilot.ShipId),
                        (world.Set<OwnedItem>().Find(stack.ItemId)!.OwnerId, world.Set<OwnedItem>().Find(stack.ItemId)!.LocationId)
                    )
            );
            Assert.Equal(kit.Count, trip.OrderIds?.Length);
        }

        void AssertDepot(WorldAction world, int kits)
        {
            foreach (var part in kit)
            {
                Assert.Equal(0, CapsuleerIndustry.DepotStockQuantity(world, corporation, Depot, part.TypeId));
                Assert.Equal(kits * part.Quantity, CapsuleerIndustry.DepotStockQuantity(world, corporation, forward, part.TypeId));
            }
        }

        void AssertReady(ServiceProvider host, EconomyTransaction world, bool expected)
        {
            var staged = host.GetRequiredService<SqliteWorld>().FindPilot(world, -1, patrol)!;
            Assert.Equal(forward, staged.StationId);
            var ceo = world.Set<SavedCorporation>().Find(corporation)!.CeoId;
            Assert.Equal(
                new CapsuleerForwardDepot(corporation, forward, patrol),
                CapsuleerCorporations.Organization(world, ceo).ForwardDepot
            );
            Assert.Equal(expected, CapsuleerIndustry.CanLaunchOffensiveFleet(world, catalog, staged, fixture.Clock.Now));
        }

        long AssertSettlement(WorldAction world, int paidKits)
        {
            var buys = world
                .Filter<MarketExecution>(entry => entry.IsBuy && (entry.PilotId == firstCourier || entry.PilotId == backupCourier))
                .Where(entry => entry.CounterpartyId == Customer && entry.StationId == FactoryStation)
                .ToArray();
            Assert.Equal(paidKits * kit.Count, buys.Length);
            Assert.All(
                buys,
                trade =>
                {
                    Assert.Equal(Customer, trade.CounterpartyId);
                    Assert.Equal(FactoryStation, trade.StationId);
                    Assert.Equal(ask, trade.PriceCents);
                }
            );
            var fees = world
                .Filter<SavedWalletLedger>(entry => entry.OwnerId == corporation)
                .Where(entry => entry.EntryType == WalletEntryType.BrokersFee)
                .Sum(entry => entry.AmountCents);
            long escrow = world
                .Filter<SavedPersonalOrder>(order => order.CorporationId == corporation)
                .Where(order => order.Bid && order.Status == PersonalOrderStatus.Open)
                .Sum(order => order.EscrowCents);
            long balance = world.Set<SavedCorporation>().Find(corporation)!.BalanceCents;
            Assert.Equal(treasury - buys.Sum(trade => trade.PriceCents * trade.Quantity) + fees - escrow, balance);
            return balance;
        }

        HaulerObservation Advance(ServiceProvider host, long courier, Func<HaulerObservation, bool> ready)
        {
            host.GetRequiredService<CapsuleerActivitySource>().StartUnattended();
            var scheduler = host.GetRequiredService<CapsuleerScheduler>();
            scheduler.PopulationPrepared(Home);
            var maintenance = host.GetRequiredService<CapsuleerMaintenance>();
            HaulerObservation? last = null;
            for (int turn = 0; turn < 1600; turn++)
            {
                fixture.Clock.Seconds++;
                maintenance.Tick();
                last = scheduler.Hauler(courier);
                if (last is not null && ready(last))
                {
                    Assert.Equal(0, scheduler.Read().Failures);
                    return last;
                }
            }
            throw new InvalidOperationException(
                $"Courier {courier} at {last?.Pilot.SystemId}/{last?.Pilot.StationId}. "
                    + $"{last?.Work.Activity}: {last?.Work.WaitingReason}. {scheduler.Read().LastFailure}"
            );
        }
    }
}
