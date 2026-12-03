using System.Text.Json;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Redemption;
using Eden.Protocol.Docking;
using Eden.Protocol.Gateway;
using Eden.Protocol.Gateway.ShipLogoEntitlements;
using Eden.Protocol.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Google.Protobuf.WellKnownTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Market;

public sealed class LoyaltyStoreEntitlementTests
{
    private const long Account = 1000001;
    private const int SistersOfEve = 1000130;
    private const int Paragon = CurrencyRewardRules.ParagonCorporation;
    private const int BoosterOffer = 16187;
    private const int BoosterType = 36908;
    private const int RifterOffer = 17208;
    private const int RifterEmblem = 72964;
    private const int Rifter = 587;
    private const int ImperialCrusade = 1000179;
    private const int NavyCrateOffer = 19432;
    private const int NavyCrateType = 87349;
    private const int NavyPinpointingBlueprint = 87326;
    private const int ScorchedAngelLogs = 78864;
    private const long Isk = 10_000_000_000;

    [Fact]
    public async Task LegacyAnalysisKreditOfferSpendsPersonalBalanceAcrossCheckpoint()
    {
        using TestWorld db = new(liveWorld: true);
        WorldDatabase database = new(db.Path);
        var pilot = db.Store.FindPilot(Account)!;
        SeedStation(database, pilot.StationId, SistersOfEve);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemCategory VALUES (20,'Implant');
                INSERT OR IGNORE INTO ItemGroup VALUES (303,'Booster',20);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (36908,'Antipharmakon Thureo',303);
                """
            );
            TypeRecord(catalog, BoosterType, new { volume = 1, published = 1 });
        }
        var live = db.Services.GetRequiredService<LiveWorld>();
        SeedWallet(live, pilot.PilotId, SistersOfEve);
        var wallet = db.Services.GetRequiredService<IAnalysisKreditWallet>();
        using (CorporationTestClient client = new(db, Account))
        {
            var row = FindOffer(client, SistersOfEve, BoosterOffer);
            Assert.Equal(30_000L, row["akCost"]);
            Assert.Equal(3L, row["qty"]);
            Assert.Equal(0L, Reply(client.CallService("ProjectDiscovery", "get_player_analysis_kredits", [])));
            Assert.IsType<PilotCallResult.Failure>(Buy("TakeOfferForCharacter"));
            Assert.Equal(60_000, wallet.Grant(pilot.PilotId, 60_000));
            Assert.Equal(60_000L, Reply(client.CallService("ProjectDiscovery", "get_player_analysis_kredits", [])));
            Assert.IsType<PilotCallResult.Failure>(Buy("TakeOfferForCorporation"));
            Assert.Equal(true, Reply(Buy("TakeOfferForCharacter")));
            Assert.Single(client.Context.Notifications.OfType<AnalysisKreditsChanged>());
            Assert.Equal(30_000L, wallet.Balance(pilot.PilotId));

            PilotCallResult Buy(string method) => client.CallService("LPStoreMgr", method, [(long)SistersOfEve, (long)BoosterOffer, 1L]);
        }
        await live.FlushAsync();
        db.Services.Dispose();
        using var reopened = ServerServices.Build(database, liveWorld: true);
        Assert.Equal(30_000, reopened.GetRequiredService<IAnalysisKreditWallet>().Balance(pilot.PilotId));
        var hangar = reopened.GetRequiredService<IPilotInventory>().List(pilot.PilotId, pilot.StationId);
        Assert.Equal(3, Assert.Single(hangar, item => item.TypeId == BoosterType).Quantity);
        Assert.Equal(Isk - 200_000_000, reopened.GetRequiredService<IPilotWalletReader>().Balance(pilot.PilotId));
    }

    [Fact]
    public async Task ParagonEmblemsArePrivatePermanentUniqueEntitlements()
    {
        using TestWorld db = new(liveWorld: true);
        WorldDatabase database = new(db.Path);
        var pilot = db.Store.FindPilot(Account)!;
        SeedStation(database, pilot.StationId, Paragon);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemCategory VALUES (2118,'Personalization'),(6,'Ship');
                INSERT OR IGNORE INTO ItemGroup VALUES (4471,'Ship Cosmetic License',2118),(25,'Frigate',6);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (72964,'Rifter Corporation Emblem',4471),(587,'Rifter',25);
                """
            );
            catalog.Database.ExecuteSql(
                $"INSERT INTO SourceRecord VALUES ('client/shipcosmeticlicenses','1',{JsonSerializer.Serialize(new
                {
                    shipCosmeticLicenseTypeID = RifterEmblem,
                    shipTypeID = Rifter,
                    cosmeticType = 1,
                    slotGroup = 1,
                })})"
            );
        }
        var live = db.Services.GetRequiredService<LiveWorld>();
        SeedWallet(live, pilot.PilotId, Paragon);
        var gateway = db.Services.GetRequiredService<GatewayRequests>();
        var request = new Request
        {
            Payload = Any.Pack(new GetAllRequest()),
            AuthoritativeContext = new() { Identity = new() { Character = new() { Sequential = checked((uint)pilot.PilotId) } } },
        };
        Assert.Empty(gateway.Handle(request, Account).Payload.Unpack<GetAllResponse>().Entitlements);
        using (CorporationTestClient client = new(db, Account))
        {
            var row = FindOffer(client, Paragon, RifterOffer);
            Assert.Equal((long)RifterEmblem, row["typeID"]);
            Assert.IsType<PilotCallResult.Failure>(Buy("TakeOfferForCorporation", 1));
            Assert.IsType<PilotCallResult.Failure>(Buy("TakeOfferForCharacter", 2));
            Assert.Equal(true, Reply(Buy("TakeOfferForCharacter", 1)));
            Assert.IsType<PilotCallResult.Failure>(Buy("TakeOfferForCharacter", 1));
            Assert.DoesNotContain(client.Context.Notifications.OfType<ItemChanged>(), change => change.Item.TypeId == RifterEmblem);

            PilotCallResult Buy(string method, long count) =>
                client.CallService("LPStoreMgr", method, [(long)Paragon, (long)RifterOffer, count]);
        }
        var notice = Assert.Single(gateway.DrainPendingNotices(Account));
        Assert.Equal("type.googleapis.com/eve_public.entitlement.character.ship.corplogo.GrantedNotice", notice.Payload.TypeUrl);
        Assert.Equal(401u, gateway.Handle(request, Account + 1).StatusCode);
        var entitlement = Assert.Single(gateway.Handle(request, Account).Payload.Unpack<GetAllResponse>().Entitlements);
        Assert.Equal((uint)Rifter, entitlement.CorporationLogo.ShipType.Sequential);
        await live.FlushAsync();
        db.Services.Dispose();
        using var reopened = ServerServices.Build(database, liveWorld: true);
        Assert.Equal(
            [new(Rifter, ShipEmblemKind.Corporation)],
            reopened.GetRequiredService<IShipEmblemLicenses>().ReadOwned(Account, pilot.PilotId)
        );
    }

    [Fact]
    public async Task NavyCratesConsumeLogsAndDeliverDistinctCopiesAcrossCheckpoint()
    {
        using TestWorld db = new(liveWorld: true);
        WorldDatabase database = new(db.Path);
        var pilot = db.Store.FindPilot(Account)!;
        SeedStation(database, pilot.StationId, ImperialCrusade);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemCategory VALUES (63,'Special Edition Assets'),(17,'Commodity'),(9,'Blueprint'),(7,'Module');
                INSERT OR IGNORE INTO ItemGroup VALUES
                    (1194,'Special Edition Commodities',63),(400,'Blueprint',9),(280,'Data',17),(1274,'Scanning',7);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES
                    (87349,'Imperial Navy Scanning Upgrade Blueprint Crate',1194),
                    (78864,'Scorched Angel Navigation Log',280),
                    (87326,'Navy Scan Pinpointing Array Blueprint',400),
                    (87322,'Navy Scan Pinpointing Array',1274);
                INSERT INTO SourceRecord VALUES ('client/blueprints','"87326"','{{"blueprintTypeID":87326,"maxProductionLimit":1,
                    "activities":{{"manufacturing":{{"time":10,"materials":[{{"typeID":78864,"quantity":1}}],
                        "products":[{{"typeID":87322,"quantity":1}}]}}}}}}');
                """
            );
            foreach (int type in new[] { NavyCrateType, ScorchedAngelLogs, NavyPinpointingBlueprint, 87322 })
            {
                TypeRecord(catalog, type, new { volume = 1, published = 1 });
            }
        }
        var live = db.Services.GetRequiredService<LiveWorld>();
        SeedWallet(live, pilot.PilotId, ImperialCrusade);
        StoreStack(live, pilot.PilotId, pilot.StationId, ScorchedAngelLogs, 30);
        using (CorporationTestClient client = new(db, Account))
        {
            Assert.Equal((long)NavyCrateType, FindOffer(client, ImperialCrusade, NavyCrateOffer)["typeID"]);
            Assert.Equal(
                true,
                Reply(client.CallService("LPStoreMgr", "TakeOfferForCharacter", [(long)ImperialCrusade, (long)NavyCrateOffer, 3L]))
            );
            long crateId = Assert
                .Single(client.Context.Notifications.OfType<ItemChanged>(), change => change.Item.TypeId == NavyCrateType)
                .Item.Id;
            Assert.IsType<PilotCallResult.Failure>(client.CallService("crateService", "PeekInsideFixedCrate", [crateId]));
            object?[] location = Assert.IsType<object?[]>(Reply(client.CallService("crateService", "GetCrateLocation", [crateId])));
            Assert.Equal([(long)pilot.StationId, (long)InventoryFlag.Hangar], location);
            var loot = Assert.IsType<object?[]>(
                Assert.Single(Assert.IsType<List<object?>>(Reply(client.CallService("crateService", "OpenCrate", [crateId]))))
            );
            long copy = Assert.IsType<long>(loot[0]);
            Assert.Equal((long)NavyPinpointingBlueprint, loot[1]);
            Assert.Equal(-1L, loot[2]);
            Assert.Same(PilotCallResult.None, client.CallService("crateService", "ClaimLoot", [copy, .. location]));
            Assert.Same(PilotCallResult.None, client.CallService("crateService", "ClaimLoot", [copy, .. location]));
            Assert.IsType<PilotCallResult.Failure>(client.CallService("crateService", "ClaimLootFromCrateStack", [crateId, 3L]));
            Assert.Equal(
                [2L, 2L],
                Assert.IsType<object?[]>(Reply(client.CallService("crateService", "ClaimLootFromCrateStack", [crateId, 2L])))
            );
            Assert.IsType<PilotCallResult.Failure>(client.CallService("crateService", "OpenCrate", [crateId]));
        }
        await live.FlushAsync();
        db.Services.Dispose();
        using var reopened = ServerServices.Build(database, liveWorld: true);
        var hangar = reopened.GetRequiredService<IPilotInventory>().List(pilot.PilotId, pilot.StationId);
        Assert.DoesNotContain(hangar, item => item.TypeId is NavyCrateType or ScorchedAngelLogs);
        var copies = hangar.Where(item => item.TypeId == NavyPinpointingBlueprint).ToArray();
        Assert.Equal(3, copies.Select(item => item.Id).Distinct().Count());
        Assert.All(copies, item => Assert.True(item.Singleton && item.BlueprintRuns == 1));
    }

    [Fact]
    public async Task FixedCratePreviewUsesPinnedContentsAndMatchesDeliveryAfterCheckpoint()
    {
        const int crateType = 50036;
        const int mensType = 50051;
        const int womensType = 50052;
        using TestWorld db = new(liveWorld: true);
        WorldDatabase database = new(db.Path);
        var pilot = db.Store.FindPilot(Account)!;
        var other = db.Store.FindPilot(Account + 1)!;
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemCategory VALUES (63,'Special Edition Assets'),(30,'Apparel');
                INSERT OR IGNORE INTO ItemGroup VALUES (1194,'Special Edition Commodities',63),(1670,'Augmentations',30);
                INSERT OR IGNORE INTO ItemType (Id,Name,GroupId) VALUES
                    (50036,'Amaranthine Divide Facial Augmentation Package',1194),
                    (50051,'Male Facial Augmentation',1670),(50052,'Female Facial Augmentation',1670);
                """
            );
            catalog.Database.ExecuteSql(
                $"INSERT INTO SourceRecord VALUES ('client/crates','145',{JsonSerializer.Serialize(new
                {
                    typeID = crateType,
                    lootPresentationType = "fixed",
                    lootTableType = "byType",
                    fixedLootItems = new[] { mensType, womensType },
                })})"
            );
            foreach (int type in new[] { crateType, mensType, womensType })
            {
                TypeRecord(catalog, type, new { volume = 1, published = 1 });
            }
        }
        var live = db.Services.GetRequiredService<LiveWorld>();
        long crate = StoreStack(live, pilot.PilotId, pilot.StationId, crateType, 3);
        long foreign = StoreStack(live, other.PilotId, pilot.StationId, crateType, 1);
        long remote = StoreStack(live, pilot.PilotId, pilot.StationId + 1, crateType, 1);
        using (CorporationTestClient client = new(db, Account))
        {
            var preview = Assert.IsType<List<object?>>(Reply(Call("PeekInsideFixedCrate", [crate])));
            Assert.Collection(
                preview,
                item => Assert.Equal([(long)mensType, 1L, Array.Empty<byte>()], Assert.IsType<object?[]>(item)),
                item => Assert.Equal([(long)womensType, 1L, Array.Empty<byte>()], Assert.IsType<object?[]>(item))
            );
            Assert.IsType<PilotCallResult.Failure>(Call("PeekInsideFixedCrate", [foreign]));
            Assert.IsType<PilotCallResult.Failure>(Call("PeekInsideFixedCrate", [remote]));
            Assert.Empty(client.Context.Notifications.OfType<ItemChanged>());
            var inventory = db.Services.GetRequiredService<IPilotInventory>();
            Assert.Equal(3, Assert.Single(inventory.List(pilot.PilotId, pilot.StationId), item => item.Id == crate).Quantity);

            object?[] location = Assert.IsType<object?[]>(Reply(Call("GetCrateLocation", [crate])));
            Assert.Equal([(long)pilot.StationId, (long)InventoryFlag.Hangar], location);
            var loot = Assert.IsType<List<object?>>(Reply(Call("OpenCrate", [crate]))).Cast<object?[]>().ToArray();
            Assert.Equal(preview.Select(item => Assert.IsType<object?[]>(item).Take(2).ToArray()), loot.Select(item => item[1..]));
            Assert.Same(PilotCallResult.None, Call("ClaimLoot", [loot[0][0], .. location]));
            Assert.Same(PilotCallResult.None, Call("ClaimLoot", [loot[0][0], .. location]));
            Assert.IsType<PilotCallResult.Failure>(Call("ClaimLoot", [loot[0][0], (long)pilot.StationId + 1, (long)InventoryFlag.Hangar]));
            Assert.Equal([2L, 2L], Assert.IsType<object?[]>(Reply(Call("ClaimLootFromCrateStack", [crate, 2L]))));
            Assert.IsType<PilotCallResult.Failure>(Call("PeekInsideFixedCrate", [crate]));

            PilotCallResult Call(string method, object?[] args) => client.CallService("crateService", method, args);
        }
        await live.FlushAsync();
        db.Services.Dispose();
        using var reopened = ServerServices.Build(database, liveWorld: true);
        var hangar = reopened.GetRequiredService<IPilotInventory>().List(pilot.PilotId, pilot.StationId);
        Assert.DoesNotContain(hangar, item => item.Id == crate);
        Assert.Equal(3, hangar.Where(item => item.TypeId == mensType).Sum(item => item.Quantity));
        Assert.Equal(3, hangar.Where(item => item.TypeId == womensType).Sum(item => item.Quantity));
    }

    [Theory]
    [InlineData(1000436)]
    [InlineData(1000437)]
    [InlineData(1000284)]
    [InlineData(1000270)]
    public void EventIssuerSettlesOnlyAtItsPinnedLoyaltyOutlet(int issuer)
    {
        const int Fulcrum = 60015187;
        const int StateMilitaryStockpile = 1000284;
        const int CaldariNavy = 1000035;
        const int OuterRingDevelopment = 1000270;
        const int OuterRingExcavations = 1000129;
        bool resourceWars = issuer == StateMilitaryStockpile;
        bool ore = issuer == OuterRingDevelopment;
        int offer =
            resourceWars ? 17117
            : ore ? 16429
            : 3414;
        int type =
            resourceWars ? 59222
            : ore ? 53989
            : 9943;
        using TestWorld db = new(liveWorld: true);
        WorldDatabase database = new(db.Path);
        var pilot = db.Store.FindPilot(Account)!;
        SeedStation(database, pilot.StationId, ore ? OuterRingExcavations : CaldariNavy);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO NpcCorporation VALUES ({issuer},'Event issuer')");
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemCategory VALUES (20,'Implant'),(30,'Apparel'),(17,'Commodity');
                INSERT OR IGNORE INTO ItemGroup VALUES (745,'Implant',20),(1089,'Clothing',30),(280,'Data',17);
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES
                    (59222,'State uniform',1089),(9943,'Basic implant',745),(53989,'ORE commodity',280);
                INSERT OR IGNORE INTO NpcCorporation VALUES (1000438,'The Deathless Circle');
                INSERT INTO Station(Id,SolarSystemId,TypeId,OwnerId,OperationId,OrbitId,X,Y,Z)
                    SELECT 60015187,SolarSystemId,TypeId,1000438,121,OrbitId,X,Y,Z FROM Station WHERE Id=60003760;
                """
            );
            if (resourceWars)
            {
                string system = JsonSerializer.Serialize(new { securityStatus = 0.95, factionID = 500001 });
                catalog.Database.ExecuteSql(
                    $"INSERT OR REPLACE INTO SourceRecord VALUES ('client/systems',{pilot.SystemId.ToString()},{system})"
                );
            }
            TypeRecord(catalog, type, new { volume = 1, published = 1 });
        }
        var live = db.Services.GetRequiredService<LiveWorld>();
        SeedWallet(live, pilot.PilotId, issuer);
        var store = db.Services.GetRequiredService<IPilotLoyaltyStore>();
        Assert.Contains(store.Offers(pilot.PilotId, issuer), row => row.Id == offer);
        if (!resourceWars && !ore)
        {
            Assert.Throws<InvalidDataException>(() => store.Purchase(pilot.PilotId, issuer, offer, 1));
            using var action = live.Economy.Begin(new(pilots: [pilot.PilotId]));
            action.Ships.Find(pilot.ShipId)!.StationId = Fulcrum;
            action.Commit();
        }
        store.CheckStation(pilot.PilotId, resourceWars || ore ? pilot.StationId : Fulcrum);
        var purchase = store.Purchase(pilot.PilotId, issuer, offer, 1);
        Assert.Equal(type, Assert.Single(purchase.Changes).Item.TypeId);
    }

    private static Dictionary<string, object?> FindOffer(CorporationTestClient client, int issuer, int offerId)
    {
        var rows = Assert.IsType<List<object?>>(Reply(client.CallService("LPStoreMgr", "GetAvailableOffersFromCorp", [(long)issuer])));
        return Assert.Single(
            rows.Select(row => BlueRead.Fields(Assert.IsType<BlueInstance>(row).State)),
            row => Equals(row["offerID"], (long)offerId)
        );
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

    private static void SeedStation(WorldDatabase database, int station, int issuer)
    {
        using CatalogDbContext catalog = new(database.CatalogPath, writable: true);
        catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO NpcCorporation VALUES ({issuer},'LP issuer')");
        catalog.Database.ExecuteSql($"UPDATE Station SET OwnerId={issuer} WHERE Id={station}");
        catalog.Database.ExecuteSqlRaw(
            "INSERT OR REPLACE INTO SourceRecord VALUES ('client/stationoperations','14','{{\"services\":[7,17,25]}}');"
        );
    }

    private static void SeedWallet(LiveWorld live, long pilotId, int issuer)
    {
        using var action = live.Economy.Begin(new(pilots: [pilotId]));
        action.Add(new PilotWallet { PilotId = pilotId, Cents = Isk });
        action.Add(
            new SavedLoyaltyBalance
            {
                PilotId = pilotId,
                IssuerCorporationId = issuer,
                Points = 100_000,
            }
        );
        action.Commit();
    }

    private static void TypeRecord(CatalogDbContext catalog, int type, object definition) =>
        catalog.Database.ExecuteSql(
            $"INSERT OR REPLACE INTO SourceRecord VALUES ('client/types',{type.ToString()},{JsonSerializer.Serialize(definition)})"
        );

    private static long StoreStack(LiveWorld live, long pilotId, int station, int typeId, int quantity)
    {
        using var action = live.Economy.Begin(new(pilots: [pilotId]));
        long id = action.NextItemId();
        action.Add(
            new OwnedItem
            {
                Id = id,
                OwnerId = pilotId,
                LocationId = station,
                FlagId = (int)InventoryFlag.Hangar,
                TypeId = typeId,
                Quantity = quantity,
            }
        );
        action.Commit();
        return id;
    }
}
