using Eden.Data.Catalog.Capsuleers;
using Eden.Data.Catalog.Market;
using Eden.Data.World.Capsuleers;
using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Ships;
using Eden.Protocol.Tests.Market;
using Eden.Server;
using Eden.Server.Maintenance;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Configuration;
using Eden.World.Corporations;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Capsuleers;

public sealed partial class CapsuleerAmmunitionSupplyTests
{
    [Theory]
    [InlineData(PvpRole.Tackle, true)]
    [InlineData(PvpRole.Tackle, false)]
    [InlineData(PvpRole.Logistics, true)]
    [InlineData(PvpRole.Logistics, true, true)]
    public async Task FirstPaidFitFillsLocalGangNeedOnlyWhenItCanBeSupplied(PvpRole needed, bool stocked, bool damagedPeer = false)
    {
        const int incursus = (int)TechOneHullType.Incursus;
        const int railgun = (int)CombatWeaponType.GatlingRailgun75mm;
        const int charge = CapsuleerAmmunitionSupplyRules.ChargeType;
        const int scrambler = 447;
        const int remoteRepair = 11355;
        const int high = (int)InventoryFlag.HighSlot0;
        const int medium = (int)InventoryFlag.MediumSlot0;
        const long opening = 100_000 * MarketDefinitions.CentsPerIsk;
        const long balance = opening + 1_000_000 * MarketDefinitions.CentsPerIsk;
        PvpRole? expectedRole = stocked && !damagedPeer ? needed : null;

        using CapsuleerHaulerTests.Fixture fixture = new(legacyFounders: false, isolateRoute: true);
        CapsuleerCorporationTests.PrepareExistingSave(fixture);
        PassiveCatalogFixture.Load(fixture.Database.CatalogPath);
        PrepareCatalog(fixture);
        PassiveCatalogFixture.LoadTackleTiers(fixture.Database.CatalogPath, new HashSet<int> { scrambler });
        PassiveCatalogFixture.LoadRemoteRepairs(fixture.Database.CatalogPath);
        PassiveCatalogFixture.LoadStarterMarket(fixture.Database.CatalogPath, new HashSet<int> { 3426, 3435, 3449 });
        using (var edit = new CatalogDbContext(fixture.Database.CatalogPath, writable: true))
        {
            TestCatalog.SetSystemSecurity(edit, Home, -0.2);
            TestCatalog.SetSystemSecurity(edit, 30000142, -0.2);
        }
        using CatalogDbContext catalog = new(fixture.Database.CatalogPath);
        var station = catalog.RequireStation(Depot);
        int magazine = checked((int)Math.Floor(catalog.RequireItem(railgun).Capacity!.Value / PilotInventoryStore.Volume(catalog, charge)));
        TrafficProfile damage = TrafficSnapshotTests.Profile(name: "Damage fitting") with
        {
            HullTypeId = incursus,
            SystemId = Home,
            RegionId = station.RegionId,
            SecurityBand = TrafficSecurityBand.Null,
            Equipment = [new(railgun, high, 1), new(charge, high, magazine)],
        };
        var tackle = damage with
        {
            CharacterId = damage.CharacterId + 1,
            KillId = damage.KillId + 1,
            Equipment = [.. damage.Equipment, new(scrambler, medium, 1)],
        };
        var logistics = damage with
        {
            CharacterId = damage.CharacterId + 2,
            KillId = damage.KillId + 2,
            Equipment = [new(remoteRepair, high, 1)],
        };
        TrafficSnapshotTests.Install(fixture.Database, damage, tackle, logistics);
        (int Type, int Units, long Price)[] stock =
        [
            (incursus, 1, 10_000),
            (railgun, 1, 1_000),
            (charge, stocked ? 2 * magazine : magazine, 10),
            (scrambler, 1, 1_200),
            (remoteRepair, 1, 1_300),
        ];
        LiveMarketOrder[] orders = stock
            .Select(
                (item, index) =>
                    new LiveMarketOrder(
                        index + 1,
                        Depot,
                        Home,
                        station.RegionId,
                        item.Type,
                        Bid: false,
                        item.Price,
                        item.Units,
                        item.Units,
                        fixture.Clock.Now,
                        MarketDefinitions.NpcOrderDays,
                        MarketDefinitions.StationRange,
                        MinimumVolume: 1
                    )
            )
            .ToArray();
        StandardMarketTests.WriteSnapshot(fixture.Database, fixture.Clock, orders);
        var configurations = new WorldConfigurationStore(fixture.Database, fixture.Clock);
        var saved = configurations.Read();
        var draft = saved.Active.Draft;
        var settings = draft.Settings;
        configurations.Save(
            saved.Generation,
            draft with
            {
                Settings = settings with
                {
                    Capsuleers = settings.Capsuleers with
                    {
                        EarnedPvpShips = true,
                        FundRefits = false,
                        RoamingPvp = true,
                        RoamingGangs = true,
                        RoamingGangSize = 3,
                        RoamPercent = 100,
                        RegionalConflicts = false,
                        BeltRatting = false,
                        AnomalyRatting = false,
                        Exploration = false,
                        GateCamps = false,
                        NullsecExpeditions = false,
                        RunWithoutPlayers = true,
                    },
                    Economy = settings.Economy with
                    {
                        StandardMarket = true,
                        ProgressiveMarkets = false,
                        RegionalHubSupply = false,
                        BeginnerMarketSupply = false,
                    },
                    DevelopmentSupply = settings.DevelopmentSupply with { TestingMarket = false, TestingGrants = false },
                },
            },
            "Paid gang fittings"
        );
        WorldInitialization.Initialize(fixture.Database, fixture.Clock);

        long buyer;
        long workHull;
        long purchasedHull;
        using (var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true))
        {
            var live = host.GetRequiredService<LiveWorld>();
            long? damagedPilot = null;
            using (var setup = live.Economy.Begin())
            {
                var agents = setup.Set<SavedCapsuleerAgent>().OrderBy(agent => agent.PilotId).ToArray();
                var active = agents.Where(agent => agent.Career == CapsuleerCareer.Hauling).Take(3).ToArray();
                Assert.Equal(3, active.Length);
                buyer = active[0].PilotId;
                int corporation = Charter(setup, catalog, buyer, "Paid gang fixtures", "PGFT", fixture.Clock.Now);
                var pilot = setup.Pilots.Find(buyer)!;
                workHull = pilot.ActiveShipId;
                setup.RemoveRange(
                    setup.Filter<OwnedItem>(item => item.LocationId == workHull && ShipHoldRules.IsHold(item.FlagId)).ToArray()
                );
                active[0].StartingCents = opening;
                setup.Set<PilotWallet>().Find(buyer)!.Cents = balance;
                foreach (int type in stock.Select(item => item.Type))
                {
                    CapsuleerCommunityStore.GrantRequirements(setup, catalog, buyer, type, []);
                }
                foreach (var agent in agents.Except(active))
                {
                    setup.Add(new SavedCapsuleerSuspension { PilotId = agent.PilotId });
                }
                foreach (var agent in active)
                {
                    var row = setup.Set<SavedCapsuleerHauler>().Single(hauler => hauler.PilotId == agent.PilotId);
                    row.SourceStationId = Depot;
                    row.DestinationStationId = FactoryStation;
                    row.RouteSystems = [Home, 30000142];
                    row.Progress = null;
                }
                for (int index = 1; index < active.Length; index++)
                {
                    long peerId = active[index].PilotId;
                    var peer = setup.Pilots.Find(peerId)!;
                    CorporationMembershipStore.Move(setup, peer, corporation, fixture.Clock.Now);
                    setup.RemoveRange(setup.Filter<OwnedItem>(item => item.OwnerId == peerId).ToArray());
                    TrafficFitting.Apply(
                        setup,
                        catalog,
                        peerId,
                        peer.ActiveShipId,
                        needed == PvpRole.Logistics && index == 1 ? tackle : damage,
                        fixture.Clock.Now
                    );
                    if (damagedPeer && index == 2)
                    {
                        var state =
                            setup.Set<ShipHealthState>().Find(peer.ActiveShipId)
                            ?? setup.Add(new ShipHealthState { ShipId = peer.ActiveShipId }).Entity;
                        state.StructureDamage = catalog.FittingAttributes(incursus)[DogmaAttributeId.StructureHitPoints] * 0.7;
                        state.UpdatedAt = fixture.Clock.Now;
                        damagedPilot = peerId;
                    }
                    var organization = CapsuleerCorporations.Organization(setup, peerId);
                    CapsuleerCorporations.SaveOrganization(setup, peerId, organization with { EarnedPvpShipId = peer.ActiveShipId });
                    setup.Set<SavedCapsuleerJob>().Find(peerId)!.DueTicks = TimeSpan.FromMinutes(2).Ticks;
                }
                setup.Commit();
            }
            if (damagedPilot is long damaged)
            {
                var health = host.GetRequiredService<IPilotHealth>().Read(damaged, fixture.Clock.Now);
                Assert.True(CapsuleerDefenseRules.Retreat(health, hasDamage: true));
            }

            host.GetRequiredService<CapsuleerActivitySource>().StartUnattended();
            var scheduler = host.GetRequiredService<CapsuleerScheduler>();
            scheduler.PopulationPrepared(Home);
            var maintenance = host.GetRequiredService<CapsuleerMaintenance>();
            for (int turn = 0; turn < 90; turn++)
            {
                fixture.Clock.Seconds++;
                maintenance.Tick();
                var organization = CapsuleerCorporations.ReadOrganization(live.Economy.Peek<SavedCapsuleerOrganization>(buyer));
                if (organization.EarnedPvpShipId.HasValue && (expectedRole is null || live.HaulerCheckpoints[buyer].Work.Gang is not null))
                {
                    break;
                }
            }
            Assert.Equal(0, scheduler.Read().Failures);
            using (var world = live.Economy.Begin())
            {
                var organization = CapsuleerCorporations.Organization(world, buyer);
                purchasedHull = Assert.IsType<long>(organization.EarnedPvpShipId);
                Assert.NotEqual(workHull, purchasedHull);
                Assert.Equal(workHull, organization.PvpWorkShipId);
                Assert.Equal(CapsuleerPvpPurchaseFunding.PilotEarnings, organization.PvpPacing?.FirstPurchaseFunding);
                Assert.Equal((buyer, Depot), (world.Ships.Find(workHull)!.OwnerId, world.Ships.Find(workHull)!.StationId));
                Assert.Equal(incursus, world.Ships.Find(purchasedHull)!.TypeId);

                var fitted = world.FittedItems(buyer, purchasedHull).ToArray();
                Assert.Equal(expectedRole != PvpRole.Logistics, fitted.Any(item => item.TypeId == railgun && item.Online));
                Assert.Equal(expectedRole == PvpRole.Tackle, fitted.Any(item => item.TypeId == scrambler && item.Online));
                Assert.Equal(expectedRole == PvpRole.Logistics, fitted.Any(item => item.TypeId == remoteRepair && item.Online));
                var purchases = world.Filter<MarketExecution>(row => row.PilotId == buyer && row.IsBuy).ToArray();
                Assert.Contains(purchases, row => row.TypeId == incursus && row.Quantity == 1);
                Assert.Equal(balance - purchases.Sum(row => row.PriceCents * row.Quantity), world.Set<PilotWallet>().Find(buyer)!.Cents);
                foreach (var fills in purchases.GroupBy(row => row.OrderId))
                {
                    var remaining = world.Set<NpcMarketOrder>().Find(fills.Key)!;
                    var source = orders.Single(order => order.SourceOrderId == remaining.SourceOrderId);
                    Assert.Equal(NpcMarketKind.Standard, remaining.Kind);
                    Assert.Equal(source.Remaining - fills.Sum(row => row.Quantity), remaining.Remaining);
                    Assert.All(fills, row => Assert.Equal(source.PriceCents, row.PriceCents));
                }
                if (expectedRole is { } role)
                {
                    var gang = Assert.IsType<RoamingGang>(live.HaulerCheckpoints[buyer].Work.Gang);
                    var member = Assert.Single(gang.Members, candidate => candidate.PilotId == buyer);
                    Assert.Equal((purchasedHull, role), (member.ShipId, member.Role));
                }
                else
                {
                    Assert.Null(live.HaulerCheckpoints[buyer].Work.Gang);
                    Assert.DoesNotContain(purchases, row => row.TypeId is scrambler or remoteRepair);
                }
            }
            await live.FlushAsync();
        }
        using var reopened = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true);
        reopened
            .GetRequiredService<LiveWorld>()
            .Economy.Read(world =>
            {
                Assert.Equal(purchasedHull, CapsuleerCorporations.Organization(world, buyer).EarnedPvpShipId);
                var checkpoint = world.Set<SavedCapsuleerHauler>().Single(row => row.PilotId == buyer);
                Assert.Equal(
                    expectedRole,
                    HaulerCheckpoint.Read(checkpoint.Progress)?.Gang?.Members.Single(member => member.PilotId == buyer).Role
                );
                return 0;
            });
    }
}
