using Eden.Data.Catalog.Capsuleers;
using Eden.Data.Catalog.Market;
using Eden.Data.World.Capsuleers;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Skills;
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
using Eden.World.Combat.Npcs;
using Eden.World.Configuration;
using Eden.World.Docking;
using Eden.World.Inventory;
using Eden.World.Market;
using Eden.World.Runtime;
using Eden.World.Skills;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Capsuleers;

public sealed partial class CapsuleerAmmunitionSupplyTests
{
    [Fact]
    public async Task CareerSupplierReviewKeepsItsSavedDeadlineWhenTheNewIntervalChanges()
    {
        using CapsuleerHaulerTests.Fixture fixture = new(isolateRoute: true);
        var policy = CapsuleerCareerRoutinePolicy.Default with { PvpSupplierReviewSeconds = 46 };
        Apply(policy);
        long pilotId;
        long savedReview;
        using (var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true))
        {
            var live = host.GetRequiredService<LiveWorld>();
            using (var world = live.Economy.Begin())
            {
                pilotId = world.Set<SavedCapsuleerAgent>().First().PilotId;
                long now = fixture.Clock.Now;
                CapsuleerIndustry.DelayPvpSupplierReview(world, pilotId, now);
                savedReview = CapsuleerCorporations.Organization(world, pilotId).PvpSupplierReviewAt;
                Assert.Equal(now + TimeSpan.FromSeconds(46).Ticks, savedReview);
                world.Commit();
            }
            await live.FlushAsync();
        }

        Apply(policy with { PvpSupplierReviewSeconds = 11 });
        using var reopened = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true);
        using var resumed = reopened.GetRequiredService<LiveWorld>().Economy.Begin();
        Assert.Equal(savedReview, CapsuleerCorporations.Organization(resumed, pilotId).PvpSupplierReviewAt);
        fixture.Clock.Seconds += 46;
        CapsuleerIndustry.DelayPvpSupplierReview(resumed, pilotId, fixture.Clock.Now);
        Assert.Equal(
            fixture.Clock.Now + TimeSpan.FromSeconds(11).Ticks,
            CapsuleerCorporations.Organization(resumed, pilotId).PvpSupplierReviewAt
        );
        resumed.Commit();

        void Apply(CapsuleerCareerRoutinePolicy current)
        {
            WorldConfigurationStore store = new(fixture.Database, fixture.Clock);
            var state = store.Read();
            var settings = state.Active.Draft.Settings;
            store.Save(
                state.Generation,
                state.Active.Draft with
                {
                    Settings = settings with { Capsuleers = settings.Capsuleers with { CareerRoutine = current } },
                },
                "career fixture"
            );
            WorldInitialization.Initialize(fixture.Database, fixture.Clock);
        }
    }

    [Fact]
    public async Task FundedReplacementBuysAndBoardsFromStationStockWithAnEmptyWallet()
    {
        const int venture = (int)CapsuleerMiningHull.Venture;
        const int laser = (int)Eden.Gameplay.Mining.MiningLaserType.MinerI;
        using CapsuleerHaulerTests.Fixture fixture = new(legacyFounders: false, isolateRoute: true);
        CapsuleerCorporationTests.PrepareExistingSave(fixture);
        PrepareCatalog(fixture);
        UseLocalOrders(fixture);
        WorldInitialization.Initialize(fixture.Database, fixture.Clock);
        using CatalogDbContext catalog = new(fixture.Database.CatalogPath);
        long minerId;
        long replaced;
        using (var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true))
        {
            var live = host.GetRequiredService<LiveWorld>();
            long personalOrderId;
            using (var setup = live.Economy.Begin())
            {
                long buyer = setup.Set<SavedCapsuleerAgent>().Single(agent => agent.Career == CapsuleerCareer.Mining).PilotId;
                var station = catalog.RequireStation(Depot);
                long issued = fixture.Clock.Now;
                personalOrderId = setup.Next("WorldPersonalOrder", PersonalMarketRules.FirstOrderId);
                setup.Add(
                    new SavedPersonalOrder
                    {
                        Id = personalOrderId,
                        PilotId = buyer,
                        StationId = Depot,
                        SystemId = Home,
                        RegionId = station.RegionId,
                        TypeId = Tritanium,
                        PriceCents = 1,
                        Entered = 1,
                        Remaining = 1,
                        Issued = issued,
                        Modified = issued,
                        Expires = issued + TimeSpan.TicksPerDay,
                        DurationDays = 1,
                        Bid = true,
                        EscrowCents = 1,
                    }
                );
                setup.Commit();
            }
            using (var world = live.Economy.Begin())
            {
                world.Set<SavedWorldEconomy>().Find(WorldEconomySettings.SingletonId)!.TestingMarket = false;
                var agent = world.Set<SavedCapsuleerAgent>().Single(agent => agent.Career == CapsuleerCareer.Mining);
                minerId = agent.PilotId;
                var miner = world.Pilots.Find(minerId)!;
                var seller = world.Pilots.Find(Customer)!;
                seller.ActiveShip.StationId = Depot;
                if (world.Positions.Find(seller.ActiveShipId) is { } sellerPosition)
                {
                    world.Remove(sellerPosition);
                }
                world.Add(new PilotWallet { PilotId = Customer, Cents = 10 * PersonalMarketRules.MinimumBrokerFeeCents });
                AddStock(world, Customer, Depot, venture, 1);
                AddStock(world, Customer, Depot, laser, 1);
                var listings = world
                    .Filter<OwnedItem>(item => item.OwnerId == Customer)
                    .Where(item => item.LocationId == Depot && (item.TypeId == venture || item.TypeId == laser))
                    .Select(item => new MarketSale(item.Id, Depot, item.TypeId, 100, 1))
                    .ToArray();
                Assert.Equal(2, listings.Length);
                host.GetRequiredService<PilotMarketStore>().ExecuteSell(world, catalog, Customer, listings, 30);
                long sellerBalance = world.Set<PilotWallet>().Find(Customer)!.Cents;
                var station = SystemObjects.Geometry(catalog, Home).Single(body => body.Id == Depot);
                SqliteWorld.SetPosition(world, catalog, miner.ActiveShipId, station.Position, Home, fixture.Clock.Now);
                long capsule = DestroyBotShip(world, catalog, minerId, fixture.Clock.Now);
                world.Set<PilotWallet>().Find(minerId)!.Cents = 0;
                var shipStore = host.GetRequiredService<SqliteWorld>();
                var docked = shipStore.Dock(world, catalog, minerId, capsule, Depot);
                Assert.Null(CapsuleerIndustry.Employer(world, minerId, docked.CorpId));
                var result = host.GetRequiredService<CapsuleerIndustry>()
                    .ReplaceShip(world, catalog, docked, CapsuleerCareer.Mining, fixture.Clock.Now, null, null);
                Assert.True(result.Boarded);
                replaced = world.Pilots.Find(minerId)!.ActiveShipId;
                Assert.Equal(venture, world.Ships.Find(replaced)!.TypeId);
                Assert.Equal(0, world.Set<PilotWallet>().Find(minerId)!.Cents);
                Assert.Equal(PersonalOrderStatus.Open, world.Set<SavedPersonalOrder>().Find(personalOrderId)!.Status);
                var trades = world.Filter<MarketExecution>(row => row.PilotId == minerId).ToArray();
                Assert.Equal(2, trades.Length);
                Assert.All(trades, trade => Assert.Equal(0, trade.WalletAmountCents));
                Assert.True(world.Set<PilotWallet>().Find(Customer)!.Cents > sellerBalance);
                world.Commit();
            }
            await live.FlushAsync();
        }
        using var reopened = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true);
        Assert.True(reopened.GetRequiredService<LiveWorld>().Economy.ActiveShip(minerId, replaced));
    }

    public enum PvpGoalBlocker
    {
        None,
        Skills,
        Price,
    }

    [Theory]
    [InlineData(false, false, PvpGoalBlocker.None, false, false, false)]
    [InlineData(true, false, PvpGoalBlocker.None, false, false, false)]
    [InlineData(false, true, PvpGoalBlocker.None, false, false, false)]
    [InlineData(false, false, PvpGoalBlocker.Skills, false, false, false)]
    [InlineData(false, false, PvpGoalBlocker.None, true, false, false)]
    [InlineData(true, false, PvpGoalBlocker.None, true, false, false)]
    [InlineData(false, false, PvpGoalBlocker.None, false, true, false)]
    [InlineData(false, false, PvpGoalBlocker.Skills, false, true, false)]
    [InlineData(true, false, PvpGoalBlocker.Skills, false, true, false)]
    [InlineData(true, false, PvpGoalBlocker.Skills, false, true, true)]
    [InlineData(true, false, PvpGoalBlocker.Price, false, true, false)]
    [InlineData(true, false, PvpGoalBlocker.None, false, false, false, true)]
    [InlineData(true, false, PvpGoalBlocker.None, false, false, false, false, true)]
    [InlineData(true, false, PvpGoalBlocker.None, false, false, false, true, false, true)]
    public async Task EstablishedPilotBuysItsFirstPvpFitFromBountiesAndKeepsItAfterReopen(
        bool remoteSupplier,
        bool progress,
        PvpGoalBlocker goalBlocker,
        bool fundedRefit,
        bool splitAsks,
        bool withdrawStock,
        bool highsecHome = false,
        bool sameSystemSupplier = false,
        bool recoverFromDockedRefuge = false
    )
    {
        const int incursus = (int)TechOneHullType.Incursus;
        const int rifter = (int)TechOneHullType.Rifter;
        const int minmatarFrigate = 3329;
        const int gallenteDestroyer = 33093;
        int nextHull = progress ? CapsuleerPatrolFit.Catalyst : rifter;
        int nextSkill = progress ? gallenteDestroyer : minmatarFrigate;
        const int railgun = (int)CombatWeaponType.GatlingRailgun75mm;
        const int scrambler = 447;
        const int repairer = (int)StarterMarketType.SmallArmorRepairer;
        const int repairSlot = (int)InventoryFlag.LowSlot0 + 2;
        const int charge = CapsuleerAmmunitionSupplyRules.ChargeType;
        const int pirate = 30380;
        const int jitaTradeHub = 60003760;
        const int lowsecObjective = 31000001;
        const int lowsecRefuge = 69000001;
        const int localSupplier = 69000008;
        const long priceCents = MarketDefinitions.CentsPerIsk;
        const long openingCents = 100_000 * MarketDefinitions.CentsPerIsk;
        bool blockedGoal = goalBlocker != PvpGoalBlocker.None;

        using CapsuleerHaulerTests.Fixture fixture = new(legacyFounders: false, isolateRoute: true);
        CapsuleerCorporationTests.PrepareExistingSave(fixture);
        PrepareCatalog(fixture);
        if (progress)
        {
            PassiveCatalogFixture.LoadSmallHull(fixture.Database.CatalogPath, nextHull);
        }
        PassiveCatalogFixture.LoadInformation(fixture.Database.CatalogPath, new HashSet<int> { 26528 });
        PassiveCatalogFixture.LoadTackleTiers(fixture.Database.CatalogPath, new HashSet<int> { scrambler });
        PassiveCatalogFixture.LoadStarterMarket(fixture.Database.CatalogPath, new HashSet<int> { repairer, 3426, 3435, 3449 });
        using (CatalogDbContext edit = new(fixture.Database.CatalogPath, writable: true))
        {
            edit.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemCategory VALUES (11,'Entity');
                INSERT OR IGNORE INTO ItemGroup VALUES (286,'Minor Threat',11),(186,'Wreck',2);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (30380,'Test Pirate',286),(26557,'Frigate Wreck',186);
                INSERT OR REPLACE INTO SourceRecord VALUES ('client/types','30380','{{"wreckTypeID":26557}}'),
                    ('client/types','26557','{{"volume":27500}}'),('client/systems','30000141','{{"securityStatus":-0.2}}');
                UPDATE SourceRecord SET Data=json_set(Data,'$.basePrice',20)
                    WHERE Dataset='client/types' AND Key IN ('215','447');
                UPDATE SourceRecord SET Data=json_set(Data,'$.security',-0.2)
                    WHERE Dataset='client/solarsystemcontent' AND Key='30000141';
                """
            );
            if (highsecHome)
            {
                foreach (var (system, security) in new[] { (Home, 0.9), (lowsecObjective, 0.2) })
                {
                    TestCatalog.SetSystemSecurity(edit, system, security);
                }
                edit.Database.ExecuteSql(
                    $"""
                    INSERT INTO Station(Id,TypeId,OwnerId,SolarSystemId,OperationId,OrbitId,X,Y,Z)
                    SELECT {lowsecRefuge},TypeId,OwnerId,{lowsecObjective},OperationId,OrbitId,X,Y,Z FROM Station WHERE Id={Depot}
                    """
                );
            }
            if (sameSystemSupplier)
            {
                edit.Database.ExecuteSql(
                    $"""
                    INSERT INTO Station(Id,TypeId,OwnerId,SolarSystemId,OperationId,OrbitId,X,Y,Z)
                    SELECT stationIds.Id,TypeId,OwnerId,SolarSystemId,OperationId,OrbitId,X,Y,Z
                    FROM Station CROSS JOIN (SELECT {localSupplier} AS Id UNION ALL SELECT {localSupplier - 1}
                        UNION ALL SELECT {localSupplier - 2} UNION ALL SELECT {localSupplier - 3}
                        UNION ALL SELECT {localSupplier - 4}) AS stationIds
                    WHERE Station.Id={Depot}
                    """
                );
            }
        }

        using CatalogDbContext catalog = new(fixture.Database.CatalogPath);
        var listingStation = catalog.RequireStation(
            sameSystemSupplier ? localSupplier
            : remoteSupplier ? jitaTradeHub
            : Depot
        );
        if (sameSystemSupplier)
        {
            Assert.DoesNotContain(
                CapsuleerTrafficRoutes.Read(catalog, Home).Routes,
                route => route.SourceStationId == localSupplier || route.DestinationStationId == localSupplier
            );
        }
        double railCapacity = catalog.RequireItem(railgun).Capacity!.Value;
        double roundVolume = PilotInventoryStore.Volume(catalog, charge);
        int magazine = (int)Math.Floor(railCapacity / roundVolume + InventoryDefinitions.ResourceTolerance);
        const int firstHigh = (int)InventoryFlag.HighSlot0;
        TrafficProfile profile = TrafficSnapshotTests.Profile(name: "Incursus pilot") with
        {
            HullTypeId = incursus,
            SystemId = Home,
            RegionId = listingStation.RegionId,
            SecurityBand = TrafficSecurityBand.Null,
            Equipment =
            [
                new(railgun, firstHigh, 1),
                new(charge, firstHigh, magazine),
                new(railgun, firstHigh + 1, 1),
                new(charge, firstHigh + 1, magazine),
                new(scrambler, (int)InventoryFlag.MediumSlot0, 1),
                new(repairer, repairSlot, 1),
            ],
        };
        TrafficProfile unavailableSkill = profile with
        {
            CharacterId = profile.CharacterId + 1,
            KillId = profile.KillId + 1,
            Name = "Next hull pilot",
            HullTypeId = nextHull,
        };
        TrafficSnapshotTests.Install(fixture.Database, unavailableSkill, profile);
        var parts = profile
            .Equipment.GroupBy(item => item.TypeId)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.Quantity));
        parts[incursus] = 1;
        int fitUnits = parts.Values.Sum();
        // The small bounty is below the corporation tax threshold and covers the second railgun's extra ISK.
        long bountyIsk = splitAsks ? fitUnits + 1 : 2_000_000;
        long nextHullPrice = goalBlocker == PvpGoalBlocker.Price ? bountyIsk * MarketDefinitions.CentsPerIsk + 1 : priceCents / 2;
        parts[charge] *= 5;
        Assert.True(parts.Values.Sum() * priceCents < openingCents);
        var orders = parts
            .Append(new(nextHull, 1))
            .Select(
                (part, index) =>
                    new LiveMarketOrder(
                        index + 1,
                        listingStation.Id,
                        listingStation.SolarSystemId,
                        listingStation.RegionId,
                        part.Key,
                        Bid: false,
                        part.Key == nextHull ? nextHullPrice : priceCents,
                        progress && part.Key != incursus && part.Key != nextHull ? part.Value * 2 : part.Value,
                        progress && part.Key != incursus && part.Key != nextHull ? part.Value * 2 : part.Value,
                        fixture.Clock.Now,
                        MarketDefinitions.NpcOrderDays,
                        MarketDefinitions.StationRange,
                        MinimumVolume: 1
                    )
            )
            .ToArray();
        if (splitAsks)
        {
            int index = Array.FindIndex(orders, order => order.TypeId == railgun);
            orders[index] = orders[index] with { Remaining = 1, Entered = 1 };
            orders = [.. orders, orders[index] with { SourceOrderId = orders.Length + 1, PriceCents = 2 * priceCents }];
        }
        StandardMarketTests.WriteSnapshot(fixture.Database, fixture.Clock, orders);

        var config = new WorldConfigurationStore(fixture.Database, fixture.Clock);
        var initial = config.Read();
        var draft = initial.Active.Draft;
        var settings = draft.Settings;
        config.Save(
            initial.Generation,
            draft with
            {
                Settings = settings with
                {
                    Capsuleers = settings.Capsuleers with
                    {
                        EarnedPvpShips = true,
                        FundRefits = fundedRefit,
                        Exploration = false,
                        GateCamps = false,
                        RoamingGangs = false,
                        RoamPercent = 100,
                    },
                    Economy = settings.Economy with
                    {
                        ProgressiveMarkets = false,
                        StandardMarket = true,
                        RegionalHubSupply = false,
                        BeginnerMarketSupply = false,
                    },
                    DevelopmentSupply = settings.DevelopmentSupply with { TestingMarket = false, TestingGrants = false },
                },
            },
            "Earned PvP ships"
        );
        WorldInitialization.Initialize(fixture.Database, fixture.Clock);
        var snapshot = fixture.Database.Traffic;
        Assert.Equal(2, snapshot.Profiles.Count);

        long pilotId;
        long workShipId;
        long fundedBalance;
        long paidShipId;
        long walletAfterPurchase;
        long[] purchaseIds;
        TrafficJourney? departure = null;
        using (var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true))
        {
            var live = host.GetRequiredService<LiveWorld>();
            var ships = host.GetRequiredService<SqliteWorld>();
            var supply = host.GetRequiredService<CapsuleerIndustry>();
            using (var setup = live.Economy.Begin())
            {
                var agent = setup.Set<SavedCapsuleerAgent>().First(row => row.Career == CapsuleerCareer.Hauling);
                pilotId = agent.PilotId;
                foreach (var other in setup.Set<SavedCapsuleerAgent>().Where(row => row.PilotId != pilotId).ToArray())
                {
                    setup.Add(new SavedCapsuleerSuspension { PilotId = other.PilotId });
                }
                var pilot = setup.Pilots.Find(pilotId)!;
                workShipId = pilot.ActiveShipId;
                pilot.ActiveShip.StationId = Depot;
                setup.RemoveRange(
                    setup
                        .Filter<OwnedItem>(item => item.LocationId == workShipId)
                        .Where(item => ShipHoldRules.IsHold(item.FlagId))
                        .ToArray()
                );
                agent.StartingCents = openingCents;
                setup.Set<PilotWallet>().Find(pilotId)!.Cents = openingCents;
                Charter(setup, catalog, pilotId, "Ratting Patrol", "RATP", fixture.Clock.Now);

                setup.Pilots.Find(Customer)!.ActiveShip.StationId = Depot;
                if (setup.Positions.Find(setup.Pilots.Find(Customer)!.ActiveShipId) is { } customerPosition)
                {
                    setup.Remove(customerPosition);
                }
                foreach (int type in parts.Keys)
                {
                    CapsuleerCommunityStore.GrantRequirements(setup, catalog, pilotId, type, []);
                }
                if (progress)
                {
                    CapsuleerCommunityStore.GrantRequirements(setup, catalog, pilotId, nextSkill, []);
                    var skill =
                        setup.Set<PilotSkill>().Find(pilotId, nextSkill)
                        ?? setup.Add(new PilotSkill { PilotId = pilotId, TypeId = nextSkill }).Entity;
                    skill.Points = 0;
                }
                else if (setup.Set<PilotSkill>().Find(pilotId, nextSkill) is { } trained)
                {
                    setup.Remove(trained);
                }
                setup.Commit();
            }
            var market = host.GetRequiredService<IPilotMarket>();
            var seededHull = Assert.Single(market.Orders(pilotId, incursus), order => !order.Bid && order.StationId == listingStation.Id);
            Assert.Equal((priceCents, 1), (seededHull.PriceCents, seededHull.Remaining));

            using (var work = live.Economy.Begin())
            {
                var docked = ships.FindPilot(work, CapsuleerCommunityStore.MinerAccountId, pilotId)!;
                Assert.Equal(!highsecHome, CapsuleerIndustry.CanStagePvp(work, catalog, docked.SystemId));
                Assert.True(CapsuleerWorkHulls.CanLeaveShip(work, catalog, docked));
                Assert.False(CapsuleerIndustry.HasPvpShip(work, pilotId, workShipId));
                if (!fundedRefit)
                {
                    var pending = supply.TryBuyEarnedPvpShip(work, catalog, snapshot, docked, fixture.Clock.Now);
                    Assert.False(pending.Boarded);
                    Assert.False(pending.MarketChanged);
                }
                Assert.Equal(workShipId, work.Pilots.Find(pilotId)!.ActiveShipId);
                Assert.Equal(openingCents, work.Set<PilotWallet>().Find(pilotId)!.Cents);
                var organization = CapsuleerCorporations.Organization(work, pilotId);
                Assert.Null(organization.EarnedPvpShipId);
                Assert.Equal(remoteSupplier || fundedRefit ? null : incursus, organization.PvpFitGoal?.HullTypeId);
                if (!remoteSupplier && !fundedRefit)
                {
                    var pacing = Assert.IsType<CapsuleerPvpPacing>(organization.PvpPacing);
                    Assert.Equal(CapsuleerPvpPurchaseBlock.InsufficientBudget, pacing.PurchaseBlock);
                    Assert.NotNull(pacing.FirstReviewAt);
                    Assert.Null(pacing.FirstPurchaseAt);
                }
                Assert.Empty(work.Filter<MarketExecution>(row => row.PilotId == pilotId));
                work.Commit();
            }

            using (var work = live.Economy.Begin())
            {
                var pilot = work.Pilots.Find(pilotId)!;
                var station = SystemObjects.Geometry(catalog, Home).Single(body => body.Id == Depot);
                SqliteWorld.SetPosition(work, catalog, workShipId, station.Position, Home, fixture.Clock.Now);
                var target = work.Add(
                    new WorldNpc
                    {
                        Id = NpcEncounterDefinitions.FirstNpcId + 20_000,
                        SystemId = Home,
                        TypeId = pirate,
                        Role = NpcRole.Pirate,
                        X = station.Position.X,
                        Y = station.Position.Y,
                        Z = station.Position.Z,
                        UpdatedAt = fixture.Clock.Now,
                    }
                ).Entity;
                var kill = NpcDamagePersistence.Apply(
                    work,
                    catalog,
                    target,
                    pilot,
                    workShipId,
                    new Dictionary<DogmaAttributeId, double>
                    {
                        [DogmaAttributeId.StructureHitPoints] = 20,
                        [DogmaAttributeId.EntityKillBounty] = bountyIsk,
                    },
                    new DamageVector(100, 0, 0, 0),
                    fixture.Clock.Now
                );
                Assert.True(kill.Destroyed);
                Assert.Null(kill.Reward);
                Assert.Equal(openingCents, work.Set<PilotWallet>().Find(pilotId)!.Cents);
                ships.Dock(work, catalog, pilotId, workShipId, Depot);
                work.Commit();
            }
            fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(fixture.Database.Settings.Rewards.BountyTickSeconds));
            host.GetRequiredService<IActivityRewardTicks>().Advance();
            using (var work = live.Economy.Begin())
            {
                var bounty = Assert.Single(work.Filter<NpcBounty>(row => row.PilotId == pilotId));
                Assert.Equal(bountyIsk * MarketDefinitions.CentsPerIsk, bounty.AmountCents);
                fundedBalance = openingCents + bounty.AmountCents - bounty.TaxCents;
                Assert.Equal(fundedBalance, work.Set<PilotWallet>().Find(pilotId)!.Cents);
                if (splitAsks)
                {
                    Assert.Equal(openingCents + (fitUnits + 1) * priceCents, fundedBalance);
                }
                if (fundedRefit)
                {
                    // Simulate a pilot who has already spent all their earnings.
                    work.Set<PilotWallet>().Find(pilotId)!.Cents = 0;
                    fundedBalance = 0;
                }
                var docked = ships.FindPilot(work, CapsuleerCommunityStore.MinerAccountId, pilotId)!;

                if (goalBlocker == PvpGoalBlocker.Price)
                {
                    CapsuleerCommunityStore.GrantRequirements(work, catalog, pilotId, nextHull, []);
                }
                var usableHulls = PilotSkillReader.UsableTypes(work, catalog, pilotId, [incursus, nextHull]);
                Assert.Contains(incursus, usableHulls);
                Assert.Equal(goalBlocker == PvpGoalBlocker.Price, usableHulls.Contains(nextHull));
                if (blockedGoal)
                {
                    var organization = CapsuleerCorporations.Organization(work, pilotId);
                    var goal = remoteSupplier
                        ? new CapsuleerPvpFitGoal(
                            nextHull,
                            [
                                new(firstHigh, railgun),
                                new(firstHigh + 1, railgun),
                                new((int)InventoryFlag.MediumSlot0, scrambler),
                                new(repairSlot, repairer),
                            ],
                            [new(firstHigh, charge, magazine), new(firstHigh + 1, charge, magazine)]
                        )
                        : Assert.IsType<CapsuleerPvpFitGoal>(organization.PvpFitGoal) with
                        {
                            HullTypeId = nextHull,
                        };
                    if (goalBlocker == PvpGoalBlocker.Price)
                    {
                        var kit = goal.Kit();
                        Assert.True(CapsuleerIndustry.PvpFitQualified(work, catalog, docked, kit, kit.Parts(), out _));
                    }
                    CapsuleerCorporations.SaveOrganization(work, pilotId, organization with { PvpFitGoal = goal });
                }
                var turn = supply.TryBuyEarnedPvpShip(work, catalog, snapshot, docked, fixture.Clock.Now);
                Assert.Equal(!remoteSupplier, turn.Boarded);
                Assert.Equal(!remoteSupplier, turn.MarketChanged);
                if (remoteSupplier)
                {
                    Assert.Empty(work.Filter<MarketExecution>(row => row.PilotId == pilotId));
                    Assert.Equal(sameSystemSupplier, CapsuleerIndustry.CanStagePvp(work, catalog, listingStation.SolarSystemId));
                    if (goalBlocker == PvpGoalBlocker.Skills)
                    {
                        Assert.Equal(
                            CapsuleerPvpPurchaseBlock.Training,
                            CapsuleerCorporations.Organization(work, pilotId).PvpPacing?.PurchaseBlock
                        );
                    }
                }
                work.Commit();
            }
            if (remoteSupplier)
            {
                using var observer = host.GetRequiredService<IHumanPresence>().Select(Customer, Home);
                var outbound = host.GetRequiredService<CapsuleerScheduler>();
                var outboundMaintenance = host.GetRequiredService<CapsuleerMaintenance>();
                outbound.PopulationPrepared(Home);
                for (int elapsed = 0; elapsed < 1200 && departure is null; elapsed++)
                {
                    fixture.Clock.Seconds++;
                    outboundMaintenance.Tick();
                    if (
                        live.HaulerCheckpoints.GetValueOrDefault(pilotId)?.Work.Journey is { Kind: TrafficJourneyKind.PvpShopping } trip
                        && trip.DestinationStationId == listingStation.Id
                    )
                    {
                        departure = trip;
                    }
                }
                Assert.True(outbound.Read().Failures == 0, outbound.Read().LastFailure);
                var tripPlan = Assert.IsType<TrafficJourney>(departure);
                Assert.Equal(
                    (Depot, Depot, listingStation.Id),
                    (tripPlan.HomeStationId, tripPlan.SourceStationId, tripPlan.DestinationStationId)
                );
                Assert.Equal(sameSystemSupplier ? new[] { Home } : new[] { Home, listingStation.SolarSystemId }, tripPlan.Systems);
                Assert.Equal(incursus, Assert.IsType<CapsuleerPvpFitGoal>(tripPlan.PvpShoppingFit).HullTypeId);
                if (highsecHome)
                {
                    Assert.Equal(lowsecObjective, tripPlan.PvpExpeditionSystemId);
                }
                Assert.True(live.Economy.ActiveShip(pilotId, workShipId));
                if (withdrawStock)
                {
                    using (var work = live.Economy.Begin())
                    {
                        var wallet = work.Set<PilotWallet>().Find(Customer) ?? work.Add(new PilotWallet { PilotId = Customer }).Entity;
                        wallet.Cents = priceCents;
                        CapsuleerCommunityStore.GrantRequirements(work, catalog, pilotId, nextHull, []);
                        Assert.Contains(nextHull, PilotSkillReader.UsableTypes(work, catalog, pilotId, [nextHull]));
                        work.Commit();
                    }
                    var bought = Assert.Single(market.Buy(Customer, listingStation.Id, [new(incursus, priceCents, 1)]).Trades);
                    Assert.Equal((incursus, 1), (bought.TypeId, bought.Quantity));
                }
            }
            await live.FlushAsync();
        }

        using (var host = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true))
        {
            var live = host.GetRequiredService<LiveWorld>();
            if (departure is not null)
            {
                var saved = live.Economy.Read(world =>
                {
                    var row = world.Filter<SavedCapsuleerHauler>(row => row.PilotId == pilotId).Single();
                    Assert.Equal(fundedBalance, world.Set<PilotWallet>().Find(pilotId)!.Cents);
                    Assert.Empty(world.Filter<MarketExecution>(row => row.PilotId == pilotId));
                    if (blockedGoal)
                    {
                        Assert.Equal(nextHull, CapsuleerCorporations.Organization(world, pilotId).PvpFitGoal?.HullTypeId);
                    }
                    return Assert.IsType<TrafficJourney>(HaulerCheckpoint.Read(row.Progress)?.Journey);
                });
                Assert.Equal(departure.Kind, saved.Kind);
                Assert.Equal(departure.DestinationStationId, saved.DestinationStationId);
                Assert.Equal(departure.Systems, saved.Systems);
                Assert.Equal(departure.PvpExpeditionSystemId, saved.PvpExpeditionSystemId);
                var plannedFit = Assert.IsType<CapsuleerPvpFitGoal>(departure.PvpShoppingFit);
                var savedFit = Assert.IsType<CapsuleerPvpFitGoal>(saved.PvpShoppingFit);
                Assert.Equal(plannedFit.HullTypeId, savedFit.HullTypeId);
                Assert.Equal(plannedFit.Slots, savedFit.Slots);
                Assert.Equal(plannedFit.Magazines, savedFit.Magazines);
                Assert.True(live.Economy.ActiveShip(pilotId, workShipId));
                using var observer = host.GetRequiredService<IHumanPresence>().Select(Customer, Home);
                var inbound = host.GetRequiredService<CapsuleerScheduler>();
                var inboundMaintenance = host.GetRequiredService<CapsuleerMaintenance>();
                inbound.PopulationPrepared(Home);
                TrafficJourney? returning = null;
                for (int elapsed = 0; elapsed < 1200 && returning is null; elapsed++)
                {
                    fixture.Clock.Seconds++;
                    inboundMaintenance.Tick();
                    if (
                        live.HaulerCheckpoints.GetValueOrDefault(pilotId)?.Work.Journey is { Kind: TrafficJourneyKind.PvpShopping } trip
                        && trip.SourceStationId == listingStation.Id
                    )
                    {
                        returning = trip;
                    }
                }
                Assert.True(inbound.Read().Failures == 0, inbound.Read().LastFailure);
                var returnTrip = Assert.IsType<TrafficJourney>(returning);
                Assert.Equal(Depot, returnTrip.DestinationStationId);
                Assert.Null(returnTrip.PvpShoppingFit);
                if (withdrawStock)
                {
                    Assert.True(live.Economy.ActiveShip(pilotId, workShipId));
                    live.Economy.Read(world =>
                    {
                        var organization = CapsuleerCorporations.Organization(world, pilotId);
                        Assert.Null(organization.EarnedPvpShipId);
                        Assert.Equal(nextHull, organization.PvpFitGoal?.HullTypeId);
                        Assert.True(organization.PvpSupplierReviewAt > fixture.Clock.Now);
                        Assert.Equal(CapsuleerPvpPurchaseBlock.MissingStock, organization.PvpPacing?.PurchaseBlock);
                        Assert.Equal(fundedBalance, world.Set<PilotWallet>().Find(pilotId)!.Cents);
                        Assert.Empty(world.Filter<MarketExecution>(row => row.PilotId == pilotId));
                        return 0;
                    });
                    return;
                }
            }
            using (var work = live.Economy.Begin())
            {
                paidShipId = work.Pilots.Find(pilotId)!.ActiveShipId;
                Assert.NotEqual(workShipId, paidShipId);
                Assert.Equal(incursus, work.Ships.Find(paidShipId)!.TypeId);
                Assert.Equal(listingStation.Id, work.Ships.Find(workShipId)!.StationId);
                var organization = CapsuleerCorporations.Organization(work, pilotId);
                Assert.Equal(paidShipId, organization.EarnedPvpShipId);
                var pacing = Assert.IsType<CapsuleerPvpPacing>(organization.PvpPacing);
                Assert.True(pacing.FirstPurchaseAt >= pacing.FirstReviewAt);
                Assert.Equal(
                    fundedRefit ? CapsuleerPvpPurchaseFunding.World : CapsuleerPvpPurchaseFunding.PilotEarnings,
                    pacing.FirstPurchaseFunding
                );
                Assert.Null(pacing.PurchaseBlock);
                Assert.Null(pacing.FirstSortieAt);
                Assert.True(CapsuleerIndustry.HasPvpShip(work, pilotId, paidShipId));
                Assert.False(CapsuleerIndustry.HasPvpShip(work, pilotId, workShipId));

                var guns = work.FittedItems(pilotId, paidShipId).Where(item => item.TypeId == railgun && item.Online).ToArray();
                Assert.Equal(2, guns.Length);
                Assert.All(
                    guns,
                    gun =>
                    {
                        var ammo = Assert.Single(work.Filter<OwnedItem>(item => item.LocationId == gun.Id && item.TypeId == charge));
                        Assert.Equal(magazine, ammo.Quantity);
                    }
                );
                Assert.Contains(work.FittedItems(pilotId, paidShipId), item => item.TypeId == scrambler && item.Online);
                Assert.Contains(
                    work.FittedItems(pilotId, paidShipId),
                    item => item.TypeId == repairer && item.FlagId == repairSlot && item.Online
                );
                var purchases = work.Filter<MarketExecution>(row => row.PilotId == pilotId).ToArray();
                Assert.Equal(parts.Count + (splitAsks ? 1 : 0), purchases.Length);
                Assert.DoesNotContain(purchases, row => row.TypeId == nextHull);
                Assert.All(
                    purchases,
                    row =>
                    {
                        Assert.True(row.IsBuy);
                        Assert.Equal(listingStation.Id, row.StationId);
                        Assert.Equal(listingStation.OwnerId, row.CounterpartyId);
                        var stock = work.Set<NpcMarketOrder>().Find(row.OrderId)!;
                        Assert.Equal(NpcMarketKind.Standard, stock.Kind);
                        var source = orders.Single(order => order.SourceOrderId == stock.SourceOrderId);
                        Assert.Equal(source.Remaining - row.Quantity, stock.Remaining);
                    }
                );
                Assert.Equal(1, purchases.Single(row => row.TypeId == incursus).Quantity);
                var railgunFills = purchases.Where(row => row.TypeId == railgun).ToArray();
                Assert.Equal(2, railgunFills.Sum(row => row.Quantity));
                if (splitAsks)
                {
                    Assert.Equal(new[] { priceCents, 2 * priceCents }, railgunFills.Select(row => row.PriceCents).Order());
                }
                walletAfterPurchase = fundedRefit ? 0 : fundedBalance - purchases.Sum(row => row.Quantity * row.PriceCents);
                Assert.Equal(walletAfterPurchase, work.Set<PilotWallet>().Find(pilotId)!.Cents);
                if (splitAsks)
                {
                    Assert.Equal(openingCents, walletAfterPurchase);
                }
                Assert.All(
                    purchases,
                    row =>
                    {
                        if (fundedRefit)
                        {
                            Assert.Equal(0, row.WalletAmountCents);
                        }
                        else
                        {
                            Assert.True(walletAfterPurchase >= openingCents);
                        }
                    }
                );
                purchaseIds = purchases.Select(row => row.Id).Order().ToArray();
                work.Commit();
            }
            var market = host.GetRequiredService<IPilotMarket>();
            var otherHull = Assert.Single(market.Orders(pilotId, nextHull), order => !order.Bid && order.StationId == listingStation.Id);
            Assert.Equal((nextHullPrice, 1), (otherHull.PriceCents, otherHull.Remaining));
            await live.FlushAsync();
        }

        using var reopened = ServerServices.Build(fixture.Database, fixture.Clock, liveWorld: true);
        var restored = reopened.GetRequiredService<LiveWorld>();
        using (var review = restored.Economy.Begin())
        {
            var current = reopened.GetRequiredService<SqliteWorld>().FindPilot(review, CapsuleerCommunityStore.MinerAccountId, pilotId)!;
            Assert.Equal(paidShipId, current.ShipId);
            var restoredOrganization = CapsuleerCorporations.Organization(review, pilotId);
            Assert.Equal(paidShipId, restoredOrganization.EarnedPvpShipId);
            var firstPurchaseAt = Assert.IsType<long>(restoredOrganization.PvpPacing?.FirstPurchaseAt);
            var supply = reopened.GetRequiredService<CapsuleerIndustry>();
            if (progress)
            {
                var goal = Assert.IsType<CapsuleerPvpFitGoal>(CapsuleerCorporations.Organization(review, pilotId).PvpFitGoal);
                Assert.Equal(nextHull, goal.HullTypeId);
                var wallet = review.Set<PilotWallet>().Find(pilotId)!;
                wallet.Cents = openingCents;
                Assert.DoesNotContain(nextHull, PilotSkillReader.UsableTypes(review, catalog, pilotId, [nextHull]));
                PilotTrainingStore.CreditSilentFreePoints(review, pilotId, 20_000);
                for (
                    int attempt = 0;
                    attempt < 8 && !PilotSkillReader.UsableTypes(review, catalog, pilotId, [nextHull]).Contains(nextHull);
                    attempt++
                )
                {
                    Assert.False(supply.TryBuyEarnedPvpShip(review, catalog, snapshot, current, fixture.Clock.Now).Boarded);
                }
                Assert.Contains(nextHull, PilotSkillReader.UsableTypes(review, catalog, pilotId, [nextHull]));
                Assert.False(supply.TryBuyEarnedPvpShip(review, catalog, snapshot, current, fixture.Clock.Now).Boarded);
                Assert.Equal(paidShipId, review.Pilots.Find(pilotId)!.ActiveShipId);
                Assert.Equal(openingCents, wallet.Cents);
                wallet.Cents = walletAfterPurchase;
                Assert.True(supply.TryBuyEarnedPvpShip(review, catalog, snapshot, current, fixture.Clock.Now).Boarded);
                var upgraded = review.Pilots.Find(pilotId)!.ActiveShipId;
                Assert.Equal(nextHull, review.Ships.Find(upgraded)!.TypeId);
                Assert.Equal(Depot, review.Ships.Find(paidShipId)!.StationId);
                var organization = CapsuleerCorporations.Organization(review, pilotId);
                Assert.Equal(upgraded, organization.EarnedPvpShipId);
                Assert.Equal(workShipId, organization.PvpWorkShipId);
                Assert.Null(organization.PvpFitGoal);
                Assert.Equal(firstPurchaseAt, organization.PvpPacing?.FirstPurchaseAt);
                Assert.True(wallet.Cents >= openingCents);
                review.Commit();
                return;
            }
            var repeated = supply.TryBuyEarnedPvpShip(review, catalog, snapshot, current, fixture.Clock.Now);
            Assert.False(repeated.Boarded);
            Assert.False(repeated.MarketChanged);
            Assert.Equal(walletAfterPurchase, review.Set<PilotWallet>().Find(pilotId)!.Cents);
            var restoredPurchases = review.Filter<MarketExecution>(row => row.PilotId == pilotId).Select(row => row.Id).Order();
            Assert.Equal(purchaseIds, restoredPurchases);
            if (fundedRefit && !remoteSupplier)
            {
                var restock = reopened
                    .GetRequiredService<CapsuleerResupply>()
                    .Dock(fixture.Database, review, catalog, pilotId, new(Depot, 0, 0), fixture.Clock.Now);
                Assert.True(restock.SpentCents > 0);
                Assert.Equal(0, review.Set<PilotWallet>().Find(pilotId)!.Cents);
                var resupplyPurchases = review
                    .Filter<MarketExecution>(row => row.PilotId == pilotId)
                    .AsEnumerable()
                    .Where(row => !purchaseIds.Contains(row.Id))
                    .ToArray();
                Assert.NotEmpty(resupplyPurchases);
                Assert.All(resupplyPurchases, row => Assert.Equal((charge, 0L), (row.TypeId, row.WalletAmountCents)));
            }
            review.Commit();
        }

        using var human = reopened.GetRequiredService<IHumanPresence>().Select(Customer, Home);
        var scheduler = reopened.GetRequiredService<CapsuleerScheduler>();
        var maintenance = reopened.GetRequiredService<CapsuleerMaintenance>();
        scheduler.PopulationPrepared(Home);
        int patrolBudget = remoteSupplier ? 1200 : 120;
        for (
            int turn = 0;
            turn < patrolBudget && restored.HaulerCheckpoints.GetValueOrDefault(pilotId)?.Work.Ratting?.Patrol is null;
            turn++
        )
        {
            fixture.Clock.Seconds++;
            maintenance.Tick();
        }
        Assert.True(scheduler.Read().Failures == 0, scheduler.Read().LastFailure);
        var launched = Assert.IsType<HaulerObservation>(scheduler.Hauler(pilotId));
        Assert.Equal(PatrolKind.Roam, launched.Work.Ratting?.Patrol?.Kind);
        Assert.Equal(paidShipId, launched.Pilot.ShipId);
        Assert.Equal(highsecHome ? lowsecObjective : Home, launched.Pilot.SystemId);
        Assert.NotNull(launched.Pilot.Position);
        var inspection = Assert.IsType<CapsuleerPilotInspection>(reopened.GetRequiredService<ICapsuleerInspection>().Pilot(pilotId));
        var pvp = Assert.IsType<CapsuleerPvpPacingInspection>(inspection.PvpPacing);
        Assert.True(pvp.ToFirstSortie >= pvp.ToFirstPurchase);
        if (remoteSupplier && !highsecHome)
        {
            return;
        }

        long capsuleId;
        using (var loss = restored.Economy.Begin())
        {
            capsuleId = DestroyBotShip(loss, catalog, pilotId, fixture.Clock.Now);
            Assert.NotEqual(paidShipId, capsuleId);
            Assert.Equal(capsuleId, loss.Pilots.Find(pilotId)!.ActiveShipId);
            Assert.Equal(listingStation.Id, loss.Ships.Find(workShipId)!.StationId);
            if (recoverFromDockedRefuge)
            {
                var refuge = SystemObjects.Geometry(catalog, lowsecObjective).Single(body => body.Id == lowsecRefuge);
                SqliteWorld.SetPosition(loss, catalog, capsuleId, refuge.Position, lowsecObjective, fixture.Clock.Now);
                reopened.GetRequiredService<SqliteWorld>().Dock(loss, catalog, pilotId, capsuleId, lowsecRefuge);
            }
            loss.Commit();
        }

        bool headedToWorkShip = false;
        int recoveryBudget = highsecHome ? 1200 : 600;
        for (int turn = 0; turn < recoveryBudget && !restored.Economy.ActiveShip(pilotId, workShipId); turn++)
        {
            fixture.Clock.Seconds++;
            maintenance.Tick();
            if (
                restored.HaulerCheckpoints.GetValueOrDefault(pilotId)?.Work is { ShipId: var ship, Journey: { } journey }
                && ship == capsuleId
                && journey.Kind == (recoverFromDockedRefuge ? TrafficJourneyKind.ReplacementShopping : TrafficJourneyKind.CapsuleEscape)
                && journey.DestinationStationId == listingStation.Id
            )
            {
                headedToWorkShip = true;
            }
        }
        Assert.True(scheduler.Read().Failures == 0, scheduler.Read().LastFailure);
        Assert.True(headedToWorkShip);
        var recovery = Assert.IsType<HaulerObservation>(scheduler.Hauler(pilotId));
        Assert.True(
            restored.Economy.ActiveShip(pilotId, workShipId),
            $"Ship {recovery.Pilot.ShipId} in system {recovery.Pilot.SystemId} at station {recovery.Pilot.StationId}: "
                + $"{recovery.Work.Activity}, leg {recovery.Work.RouteIndex}, {recovery.Work.WaitingReason}."
        );
        restored.Economy.Read(world =>
        {
            var destroyed = Assert.Single(world.Filter<ShipLoss>(row => row.ShipId == paidShipId));
            Assert.Equal(capsuleId, destroyed.CapsuleId);
            Assert.Null(world.Ships.Find(paidShipId));
            var organization = CapsuleerCorporations.Organization(world, pilotId);
            Assert.Null(organization.EarnedPvpShipId);
            Assert.Null(organization.PvpWorkShipId);
            Assert.True(organization.PvpPacing?.LatestLossAt >= organization.PvpPacing?.FirstSortieAt);
            Assert.Null(organization.PvpPacing?.LatestReturnAt);
            Assert.Empty(world.Filter<SavedPersonalOrder>(row => row.PilotId == pilotId && row.Status == PersonalOrderStatus.Open));
            return 0;
        });
        var afterLoss = reopened.GetRequiredService<ICapsuleerInspection>().Pilot(pilotId)?.PvpPacing;
        Assert.True(afterLoss?.Recovering);
        Assert.NotNull(afterLoss?.LatestRecovery);
    }
}
