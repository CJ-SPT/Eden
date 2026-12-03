using System.Text.Json;
using Eden.Data.World.Combat;
using Eden.Data.World.Contracts;
using Eden.Data.World.Fittings;
using Eden.Data.World.Industry;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Redemption;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Redemption;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Eden.World.Storage.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Persistence;

public sealed class RetiredMiningForemanLinkMigrationTests
{
    private const int VersionBeforeConversion = 281;
    private const int HarvesterCapacitorOne = 22553;
    private const int HarvesterCapacitorTwo = 4274;
    private const int LaserOptimizationOne = 22557;
    private const int LaserOptimizationOneBlueprint = 22558;
    private const int LaserOptimizationTwoBlueprint = 4277;
    private const int FieldEnhancementOne = 22555;
    private const int FieldEnhancementTwo = 4278;
    private const int BurstOne = 42528;
    private const int BurstTwo = 43551;
    private const int BurstOneBlueprint = 43544;
    private const int BurstTwoBlueprint = 43609;
    private const long FirstItem = InventoryDefinitions.FirstOwnedItemId + 63_000;

    [Fact]
    public void UpgradeConvertsEveryRetiredItemAndOpenJobAcrossResidentReopen()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        WorldDatabase database = new(fixture.Path);
        var pilot = fixture.Store.FindPilot(1000001)!;
        AddCatalog(database);
        int[] priorIds = [4274, 4275, 4276, 4277, 4278, 4279, 22553, 22554, 22555, 22556, 22557, 22558];
        int[] expectedIds = [43551, 43609, 43551, 43609, 43551, 43609, 42528, 43544, 42528, 43544, 42528, 43544];
        const long fitted = FirstItem + 12;
        const long manufactured = 101;
        const long invented = 102;
        const long delivered = 103;
        const long account = 1000001;
        const long claimedToken = 105;
        const long pendingToken = 106;
        const long redeemedItem = FirstItem + 6;
        IndustryJobStatus[] openStatuses = [IndustryJobStatus.Paused, IndustryJobStatus.Ready];
        long end = clock.Now - TimeSpan.TicksPerSecond;
        using (WorldDbContext saved = new(fixture.Path))
        {
            for (int index = 0; index < priorIds.Length; index++)
            {
                var item = Item(FirstItem + index, pilot.PilotId, pilot.StationId, priorIds[index], (int)InventoryFlag.Hangar);
                if (!RetiredMiningForemanLinks.IsModule(item.TypeId))
                {
                    item.Singleton = true;
                    item.BlueprintRuns = 4;
                    item.MaterialEfficiency = 3;
                    item.TimeEfficiency = 6;
                }
                else
                {
                    item.Quantity = 4;
                }
                saved.Add(item);
            }
            var module = Item(fitted, pilot.PilotId, pilot.ShipId, HarvesterCapacitorOne, (int)InventoryFlag.HighSlot0);
            module.Singleton = true;
            module.Online = true;
            saved.Add(module);
            saved.Add(
                new ActiveFittedModule
                {
                    ModuleId = fitted,
                    ShipId = pilot.ShipId,
                    ExpiresAt = end,
                }
            );
            saved.Add(new ModuleCooldown { ModuleId = fitted, ReadyAt = end });
            saved.Add(Job(manufactured, 22554, HarvesterCapacitorOne, FirstItem + 7, IndustryJobStatus.Installed));
            var invention = Job(
                invented,
                LaserOptimizationOneBlueprint,
                LaserOptimizationTwoBlueprint,
                FirstItem + 11,
                IndustryJobStatus.Installed
            );
            invention.Activity = IndustryActivity.Invention;
            invention.OutputRuns = 10;
            invention.Probability = .48;
            saved.Add(invention);
            saved.Add(Job(delivered, LaserOptimizationOneBlueprint, LaserOptimizationOne, FirstItem + 11, IndustryJobStatus.Delivered));
            foreach (var status in openStatuses)
            {
                saved.Add(Job(delivered + (int)status, LaserOptimizationOneBlueprint, LaserOptimizationOne, FirstItem + 11, status));
            }
            saved.Add(
                new SavedRedeemToken
                {
                    Id = claimedToken,
                    AccountId = account,
                    Reference = "claimed-link",
                    TypeId = HarvesterCapacitorOne,
                    Quantity = 4,
                    Label = "Claimed link",
                    State = RedeemTokenState.Claimed,
                    ItemId = redeemedItem,
                    PilotId = pilot.PilotId,
                }
            );
            saved.Add(
                new SavedRedeemToken
                {
                    Id = pendingToken,
                    AccountId = account,
                    Reference = "pending-blueprint",
                    TypeId = LaserOptimizationTwoBlueprint,
                    Quantity = 1,
                    Label = "Pending blueprint",
                }
            );
            saved.SaveChanges();
            MarkPreviousVersion(saved);
        }

        WorldInitialization.Initialize(database, clock);
        WorldInitialization.Initialize(database, clock);
        using var reopened = ServerServices.Build(database, clock, liveWorld: true);
        var live = reopened.GetRequiredService<LiveWorld>().Economy;
        live.Inspect(world =>
        {
            for (int index = 0; index < priorIds.Length; index++)
            {
                var item = world.Set<OwnedItem>().Find(FirstItem + index)!;
                Assert.Equal(expectedIds[index], item.TypeId);
                Assert.Equal(pilot.PilotId, item.OwnerId);
                Assert.Equal(pilot.StationId, item.LocationId);
                if (!RetiredMiningForemanLinks.IsModule(priorIds[index]))
                {
                    Assert.Equal((4, 3, 6), (item.BlueprintRuns, item.MaterialEfficiency, item.TimeEfficiency));
                }
                else
                {
                    Assert.Equal(4, item.Quantity);
                }
            }
            var module = world.Set<OwnedItem>().Find(fitted)!;
            Assert.Equal(
                (BurstOne, pilot.ShipId, (int)InventoryFlag.HighSlot0, false),
                (module.TypeId, module.LocationId, module.FlagId, module.Online)
            );
            Assert.Null(world.Set<ActiveFittedModule>().Find(fitted));
            Assert.Null(world.Set<ModuleCooldown>().Find(fitted));
            var job = world.Set<IndustryJob>().Find(manufactured)!;
            Assert.Equal((BurstOneBlueprint, BurstOne, end, 31L), (job.BlueprintTypeId, job.ProductTypeId, job.EndTime, job.CostCents));
            job = world.Set<IndustryJob>().Find(invented)!;
            Assert.Equal(
                (BurstOneBlueprint, BurstTwoBlueprint, 10, .48),
                (job.BlueprintTypeId, job.ProductTypeId, job.OutputRuns, job.Probability)
            );
            job = world.Set<IndustryJob>().Find(delivered)!;
            Assert.Equal((LaserOptimizationOneBlueprint, LaserOptimizationOne), (job.BlueprintTypeId, job.ProductTypeId));
            foreach (var status in openStatuses)
            {
                job = world.Set<IndustryJob>().Find(delivered + (int)status)!;
                Assert.Equal((BurstOneBlueprint, BurstOne, status, end), (job.BlueprintTypeId, job.ProductTypeId, job.Status, job.EndTime));
            }
            Assert.Equal(HarvesterCapacitorOne, world.Set<SavedRedeemToken>().Find(claimedToken)!.TypeId);
            Assert.Equal(BurstTwoBlueprint, world.Set<SavedRedeemToken>().Find(pendingToken)!.TypeId);
            return 0;
        });
        var redemption = reopened.GetRequiredService<IAccountRedemption>();
        var retriedGrant = redemption.Grant(new(account, "pending-blueprint", LaserOptimizationTwoBlueprint, 1, "Pending blueprint"));
        Assert.Equal((pendingToken, BurstTwoBlueprint), (retriedGrant.Id, retriedGrant.TypeId));
        redemption.Reverse(account, pilot.PilotId, redeemedItem);
        Assert.Contains(redemption.Read(account), token => token.TypeId == BurstOne && token.Quantity == 4);
        var ready = reopened.GetRequiredService<IPilotIndustry>().Deliver(pilot.PilotId, manufactured, pilot.SystemId);
        Assert.Equal(IndustryJobStatus.Delivered, ready.Job.Status);
        var product = Assert.Single(ready.Changes);
        Assert.Equal(BurstOne, product.Item.TypeId);
        Assert.Equal(2, product.Item.Quantity - product.Previous!.Quantity);

        IndustryJob Job(long id, int blueprintType, int product, long blueprint, IndustryJobStatus status) =>
            new()
            {
                Id = id,
                PilotId = pilot.PilotId,
                StationId = pilot.StationId,
                BlueprintId = blueprint,
                BlueprintTypeId = blueprintType,
                ProductTypeId = product,
                Status = status,
                Runs = 1,
                OutputQuantity = 2,
                StartTime = end - TimeSpan.TicksPerSecond,
                EndTime = end,
                DurationSeconds = 1,
                CostCents = 31,
            };
    }

    [Fact]
    public void UpgradeRefundsOpenListingsAndContractsOnlyOnceAndConvertsTheirReturnedCustody()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        WorldDatabase database = new(fixture.Path);
        var seller = fixture.Store.FindPilot(1000001)!;
        var buyer = fixture.Store.FindPilot(1000002)!;
        AddCatalog(database);
        long now = clock.Now;
        long expires = now + TimeSpan.TicksPerHour;
        const long auction = 71;
        const long courier = 72;
        const long openForwarding = 73;
        const long paidCourier = 74;
        const long paidForwarding = 75;
        const long sell = 83;
        const long bid = 84;
        const long package = FirstItem + 4;
        const long paidPackage = FirstItem + 5;
        const long paidCargo = FirstItem + 6;
        const long paidLooseItem = FirstItem + 7;
        using (WorldDbContext saved = new(fixture.Path))
        {
            saved.Add(new PilotWallet { PilotId = seller.PilotId, Cents = 1000 });
            saved.Add(new PilotWallet { PilotId = buyer.PilotId, Cents = 1000 });
            saved.Add(Order(sell, seller.PilotId, FieldEnhancementOne));
            var bidding = Order(bid, buyer.PilotId, LaserOptimizationOneBlueprint);
            bidding.Bid = true;
            bidding.EscrowCents = 600;
            saved.Add(bidding);

            var offered = Contract(auction, ContractType.Auction);
            offered.CurrentBidCents = 700;
            offered.DepositCents = 5;
            saved.Add(offered);
            AddOffered(auction, FirstItem, HarvesterCapacitorTwo);

            var shipping = Contract(courier, ContractType.Courier);
            shipping.Status = ContractStatus.InProgress;
            shipping.Accepted = now;
            shipping.PackageId = package;
            shipping.DepositCents = 10;
            shipping.RewardCents = 20;
            shipping.CollateralCents = 300;
            saved.Add(shipping);
            AddOffered(courier, FirstItem + 1, FieldEnhancementTwo);

            var open = Contract(openForwarding, ContractType.ItemExchange);
            open.IssuerId = buyer.PilotId;
            open.IssuerCorporationId = buyer.CorpId;
            open.AcceptorId = null;
            saved.Add(open);
            AddOffered(openForwarding, package, CourierRules.PackageType, buyer.PilotId);

            var paidDelivery = Contract(paidCourier, ContractType.Courier);
            paidDelivery.Status = ContractStatus.InProgress;
            paidDelivery.Accepted = now;
            paidDelivery.PackageId = paidPackage;
            saved.Add(paidDelivery);
            AddOffered(paidCourier, paidCargo, HarvesterCapacitorTwo);

            var paid = Contract(paidForwarding, ContractType.Auction);
            paid.Status = ContractStatus.FinishedIssuer;
            paid.IssuerId = buyer.PilotId;
            paid.IssuerCorporationId = buyer.CorpId;
            paid.AcceptorId = seller.PilotId;
            paid.IssuerCollected = true;
            paid.CurrentBidCents = 800;
            paid.Expires = now;
            saved.Add(paid);
            AddOffered(paidForwarding, paidPackage, CourierRules.PackageType, buyer.PilotId);
            AddOffered(paidForwarding, paidLooseItem, FieldEnhancementTwo, buyer.PilotId);
            saved.SaveChanges();
            MarkPreviousVersion(saved);

            void AddOffered(long id, long asset, int type, long? owner = null)
            {
                var item = Item(asset, owner ?? seller.PilotId, seller.StationId, type, (int)InventoryFlag.Hangar);
                item.Singleton = type == CourierRules.PackageType;
                saved.Add(item);
                saved.Add(new SavedContractEscrow { ItemId = asset, ContractId = id });
                saved.Add(
                    new SavedContractItem
                    {
                        ContractId = id,
                        ItemId = asset,
                        TypeId = type,
                        Quantity = 1,
                        Offered = true,
                    }
                );
            }
        }

        WorldInitialization.Initialize(database, clock);
        WorldInitialization.Initialize(database, clock);
        using var reopened = ServerServices.Build(database, clock, liveWorld: true);
        var live = reopened.GetRequiredService<LiveWorld>().Economy;
        live.Inspect(world =>
        {
            Assert.Equal(1035, world.Set<PilotWallet>().Find(seller.PilotId)!.Cents);
            Assert.Equal(2600, world.Set<PilotWallet>().Find(buyer.PilotId)!.Cents);
            Assert.Equal(0, world.Set<SavedPersonalOrder>().Find(bid)!.EscrowCents);
            Assert.All(
                new[] { sell, bid },
                id => Assert.Equal(PersonalOrderStatus.Cancelled, world.Set<SavedPersonalOrder>().Find(id)!.Status)
            );
            Assert.All(
                new[] { auction, courier, openForwarding },
                id => Assert.Equal(ContractStatus.Cancelled, world.Set<SavedContract>().Find(id)!.Status)
            );
            Assert.Equal(BurstTwo, world.Set<OwnedItem>().Find(FirstItem)!.TypeId);
            Assert.Equal(BurstTwo, world.Set<OwnedItem>().Find(FirstItem + 1)!.TypeId);
            Assert.Null(world.Set<OwnedItem>().Find(package));
            Assert.Null(world.Set<SavedContractEscrow>().Find(package));
            Assert.Null(world.Set<SavedContractEscrow>().Find(FirstItem));
            Assert.Null(world.Set<SavedContractEscrow>().Find(FirstItem + 1));
            Assert.Equal(ContractStatus.FinishedIssuer, world.Set<SavedContract>().Find(paidForwarding)!.Status);
            Assert.Equal(ContractStatus.InProgress, world.Set<SavedContract>().Find(paidCourier)!.Status);
            var cargo = Assert.Single(world.Filter<SavedContractItem>(item => item.ContractId == paidCourier));
            Assert.Equal(BurstTwo, cargo.TypeId);
            Assert.Equal(BurstTwo, world.Filter<SavedContractItem>(item => item.ItemId == paidLooseItem).Single().TypeId);
            Assert.Single(
                world.Filter<OwnedItem>(item => item.OwnerId == seller.PilotId && item.TypeId == BurstOne),
                item => item.Quantity == 2
            );
            return 0;
        });
        var contracts = reopened.GetRequiredService<IPilotContracts>();
        contracts.FinishAuction(seller.PilotId, paidForwarding, issuer: false);
        Assert.Equal(seller.PilotId, contracts.Package(seller.PilotId, paidPackage)!.Item.OwnerId);
        live.Inspect(world =>
        {
            var loose = world.Set<OwnedItem>().Find(paidLooseItem)!;
            Assert.Equal((BurstTwo, seller.PilotId), (loose.TypeId, loose.OwnerId));
            return 0;
        });

        SavedPersonalOrder Order(long id, long pilot, int type) =>
            new()
            {
                Id = id,
                PilotId = pilot,
                StationId = seller.StationId,
                SystemId = seller.SystemId,
                RegionId = seller.RegionId,
                TypeId = type,
                Remaining = 2,
                Entered = 2,
                PriceCents = 300,
                Issued = now,
                Modified = now,
                Expires = expires,
                DurationDays = 1,
                Status = PersonalOrderStatus.Open,
            };

        SavedContract Contract(long id, ContractType type) =>
            new()
            {
                Id = id,
                Type = type,
                Status = ContractStatus.Outstanding,
                IssuerId = seller.PilotId,
                IssuerCorporationId = seller.CorpId,
                AcceptorId = buyer.PilotId,
                StationId = seller.StationId,
                SystemId = seller.SystemId,
                RegionId = seller.RegionId,
                EndStationId = seller.StationId,
                DurationDays = 1,
                Issued = now,
                Expires = expires,
                PriceCents = 100,
            };
    }

    [Fact]
    public void UpgradeRefundsRunningPrizesAndPreservesClaimOfAPaidConvertedPrize()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        WorldDatabase database = new(fixture.Path);
        var seller = fixture.Store.FindPilot(1000001)!;
        var buyer = fixture.Store.FindPilot(1000002)!;
        AddCatalog(database);
        const long runningId = 901;
        const long wonId = 902;
        var running = Offer(runningId, FirstItem, HarvesterCapacitorOne, HypernetStatus.Running);
        var won = Offer(wonId, FirstItem + 1, HarvesterCapacitorTwo, HypernetStatus.Unclaimed);
        using (WorldDbContext saved = new(fixture.Path))
        {
            saved.Add(new PilotWallet { PilotId = buyer.PilotId, Cents = 500 });
            foreach (var offer in new[] { running, won })
            {
                var item = Item(offer.Draft.ItemId, seller.PilotId, seller.StationId, offer.Draft.TypeId, HypernetRules.CustodyFlag);
                item.Singleton = true;
                saved.Add(item);
                saved.Add(
                    new SavedHypernetOffer
                    {
                        Id = offer.RunningId,
                        LinkId = offer.Id,
                        OwnerId = seller.PilotId,
                        TypeId = offer.Draft.TypeId,
                        Status = offer.Status,
                        ExpiresAt = offer.ExpiresAt,
                        Payload = JsonSerializer.Serialize(offer),
                    }
                );
                saved.Add(new SavedHypernetEscrow { ItemId = item.Id, OfferId = offer.RunningId });
            }
            saved.SaveChanges();
            MarkPreviousVersion(saved);
        }

        WorldInitialization.Initialize(database, clock);
        WorldInitialization.Initialize(database, clock);
        using var reopened = ServerServices.Build(database, clock, liveWorld: true);
        var hypernet = reopened.GetRequiredService<IHypernet>();
        Assert.Equal(HypernetStatus.Expired, hypernet.Find(buyer.PilotId, running.Id)!.Status);
        Assert.Equal(BurstTwo, hypernet.Find(buyer.PilotId, won.Id)!.Draft.TypeId);
        var prize = Assert.Single(hypernet.Claim(buyer.PilotId, won.Id).InventoryChanges).Item;
        Assert.Equal((BurstTwo, buyer.PilotId, seller.StationId), (prize.TypeId, prize.OwnerId, prize.LocationId));
        var live = reopened.GetRequiredService<LiveWorld>().Economy;
        live.Inspect(world =>
        {
            Assert.Equal(800, world.Set<PilotWallet>().Find(buyer.PilotId)!.Cents);
            Assert.Equal(BurstOne, world.Set<OwnedItem>().Find(FirstItem)!.TypeId);
            Assert.Null(world.Set<SavedHypernetEscrow>().Find(FirstItem));
            Assert.Null(world.Set<SavedHypernetEscrow>().Find(FirstItem + 1));
            return 0;
        });

        HypernetOffer Offer(long id, long item, int type, HypernetStatus status)
        {
            string link = Guid.NewGuid().ToString();
            var ticket = new HypernetTicket(id, link, buyer.PilotId, 0);
            return new(
                id,
                link,
                new(seller.PilotId, item, type, seller.StationId, 0, seller.StationId, 8, 3, false),
                seller.SystemId,
                clock.Now,
                clock.Now + TimeSpan.TicksPerHour,
                null,
                status,
                false,
                [ticket],
                status == HypernetStatus.Unclaimed ? ticket : null
            );
        }
    }

    private static OwnedItem Item(long id, long owner, long location, int type, int flag) =>
        new()
        {
            Id = id,
            OwnerId = owner,
            LocationId = location,
            TypeId = type,
            FlagId = flag,
            Quantity = 1,
        };

    private static void AddCatalog(WorldDatabase database)
    {
        using CatalogDbContext catalog = new(database.CatalogPath, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR IGNORE INTO ItemCategory(Id,Name) VALUES (9,'Blueprint');
            INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES
                (316,'Gang Coordinator',7),(532,'Leadership Module Blueprint',9),
                (1770,'Command Burst',7),(1812,'Command Burst Blueprint',9),(649,'Freight Container',2);
            INSERT OR IGNORE INTO SourceRecord(Dataset,Key,Data) VALUES ('client/stationoperations','14','{{"services":[7,14,17]}}');
            """
        );
        foreach (var (retired, replacement) in RetiredMiningForemanLinks.Replacements)
        {
            bool module = RetiredMiningForemanLinks.IsModule(retired);
            Add(retired, module ? 316 : 532);
            Add(replacement, module ? 1770 : 1812);
        }
        Add(CourierRules.PackageType, CourierRules.PackageGroup);

        void Add(int type, int group)
        {
            catalog.Database.ExecuteSql(
                $"INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES({type},'Test foreman conversion',{group})"
            );
            string definition = JsonSerializer.Serialize(new { published = 1, volume = 5.0 });
            catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO SourceRecord VALUES('client/types',{type.ToString()},{definition})");
        }
    }

    private static void MarkPreviousVersion(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw($"PRAGMA user_version={VersionBeforeConversion}");
}
