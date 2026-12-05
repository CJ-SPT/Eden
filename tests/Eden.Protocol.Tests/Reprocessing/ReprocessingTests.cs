using Eden.Data.Catalog;
using Eden.Data.World.Inventory;
using Eden.Data.World.Skills;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Reprocessing;
using Eden.Gameplay.Skills;
using Eden.Protocol.Characters;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.Industry;
using Eden.Protocol.Tests.Persistence;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Skills;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Reprocessing;

public sealed class ReprocessingTests
{
    [Fact]
    public async Task NativeRecommendedOperationTracksOnlyCommittedOreAndRestoresItsProgress()
    {
        const int category = HostedOperationRules.Recommendations;
        const int operation = 2780;
        const int task = 4258;
        TestClock clock = new();
        using Fixture fixture = new(hostedOperations: true);
        var database = new WorldDatabase(fixture.Db.Path);
        using (var live = new LiveWorld(database, clock, _ => { }))
        using (CorporationTestClient player = new(fixture.Db, 1000001))
        using (CorporationTestClient other = new(fixture.Db, 1000002))
        {
            Assert.Equal(21L, Reply(Call(player, "get_category_state", (long)category)));
            Assert.Equal(20L, Reply(Call(player, "get_category_state", 2113L)));
            Assert.Null(Reply(Call(player, "get_active_category_id")));
            Assert.Equal(new object?[] { (long)task, 10L, 0L }, Task(player, HostedOperationStatus.Locked));
            Assert.IsType<PilotCallResult.Failure>(Call(player, "activate_operation_in_solar_system", (long)category, 2397L));
            Assert.Equal(true, Reply(Call(player, "activate_operation_in_solar_system", (long)category, (long)operation)));
            var notice = Assert.Single(player.Context.Notifications.OfType<HostedOperationActivated>());
            var arguments = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(notice.Arguments)));
            Assert.Equal(new object?[] { (long)category, (long)operation, (long)task }, arguments[2]);
            Assert.Equal((long)category, Reply(Call(player, "get_active_category_id")));
            Assert.Null(Reply(Call(other, "get_active_category_id")));
            Assert.IsType<PilotCallResult.Failure>(Call(other, "block_task", (long)category, (long)operation, (long)task));
            Assert.Same(PilotCallResult.None, Call(player, "block_task", (long)category, (long)operation, (long)task));
            Assert.Equal(true, Reply(Call(player, "activate_operation_in_solar_system", (long)category, (long)operation)));
            Assert.Single(player.Context.Notifications.OfType<HostedOperationActivated>());
            fixture.Run(OreId);
            Assert.Equal(new object?[] { (long)task, 13L, 0L }, Task(player, HostedOperationStatus.Active));
            Assert.Same(PilotCallResult.None, Call(player, "unblock_task", (long)category, (long)operation, (long)task));
            fixture.Run(OreId + 1);
            Assert.Throws<InvalidDataException>(() => fixture.Run(OreId + 1));
            Assert.Equal(true, Reply(Call(player, "activate_operation_in_solar_system", (long)category, (long)operation)));
            Assert.Single(player.Context.Notifications.OfType<HostedOperationActivated>());
            Assert.Equal(new object?[] { (long)task, 11L, 100L }, Task(player, HostedOperationStatus.Active));
            Assert.Empty(Assert.IsType<List<object?>>(Reply(Call(player, "get_operations_completed_at_least_once", (long)category))));
            await live.FlushAsync();
        }

        using var reopened = ServerServices.Build(database, clock, liveWorld: true);
        using CorporationTestClient restored = new(reopened, 1000001);
        Assert.Equal(new object?[] { (long)task, 11L, 100L }, Task(restored, HostedOperationStatus.Active));
        var pilot = restored.Context.Pilot;
        var refinery = restored.Services.GetRequiredService<IPilotReprocessing>();
        Refine(OreId + 2);
        var monitor = restored.Services.GetRequiredService<HostedOperationsMonitor>();
        monitor.Publish(restored.Context);
        monitor.Publish(restored.Context);
        Assert.Single(restored.Context.Notifications.OfType<HostedOperationTaskCompleted>());
        Assert.Single(restored.Context.Notifications.OfType<HostedOperationCategoryCompleted>());
        Assert.Single(restored.Context.Notifications.OfType<HostedOperationDeactivated>());
        Assert.Equal(new object?[] { (long)task, 12L, 200L }, Task(restored, HostedOperationStatus.Complete));
        Assert.Equal(
            (long)operation,
            Assert.Single(Assert.IsType<List<object?>>(Reply(Call(restored, "get_operations_completed_at_least_once", (long)category))))
        );
        Assert.Equal(true, Reply(Call(restored, "is_category_complete", (long)category)));
        Assert.Equal(true, Reply(Call(restored, "activate_operation_in_solar_system", (long)category, (long)operation)));
        Assert.Equal(new object?[] { (long)task, 11L, 0L }, Task(restored, HostedOperationStatus.Reactivated));
        Refine(OreId + 3, OreId + 4);
        monitor.Publish(restored.Context);
        Assert.Equal(2, restored.Context.Notifications.OfType<HostedOperationTaskCompleted>().Count());
        Assert.Single(restored.Context.Notifications.OfType<HostedOperationCategoryCompleted>());

        void Refine(params long[] ores) =>
            refinery.Reprocess(
                pilot.PilotId,
                pilot.StationId,
                ores,
                pilot.StationId,
                pilot.PilotId,
                pilot.StationId,
                (int)InventoryFlag.Hangar
            );

        static PilotCallResult Call(CorporationTestClient client, string method, params object?[] args) =>
            client.CallService("operationsManager", method, args);

        static object? Reply(PilotCallResult result) =>
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

        static object?[] Task(CorporationTestClient client, HostedOperationStatus status)
        {
            var categories = Assert.IsType<Dictionary<long, object?>>(Reply(Call(client, "get_character_progress")));
            Assert.DoesNotContain(2113L, categories.Keys);
            var rows = Assert.IsType<List<object?>>(categories[category]);
            var row = rows.Cast<object?[]>().Single(item => Equals(item[0], (long)operation));
            Assert.Equal((long)status, row[1]);
            return Assert.IsType<object?[]>(Assert.Single(Assert.IsType<List<object?>>(row[2])));
        }
    }

    [Fact]
    public async Task PrismaticiteReprocessingRollsOneMaterialPerBatchAndKeepsTheRemainder()
    {
        const int Prismaticite = 90041;
        using Fixture f = new();
        WorldDatabase database = new(f.Db.Path);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT INTO ItemGroup VALUES (4915,'Prismaticite',4);
                INSERT INTO ItemType(Id,Name,GroupId) VALUES (90041,'Prismaticite',4915);
                INSERT INTO SourceRecord VALUES
                    ('client/types','90041','{{"published":1,"volume":0.15,"portionSize":100}}'),
                    ('client/typematerials','90041',
                        '{{"materials":[],"randomizedMaterials":[{{"materialTypeID":34,"quantityMin":368000,"quantityMax":496800}},
                            {{"materialTypeID":35,"quantityMin":89464,"quantityMax":111830}}]}}');
                """
            );
        }
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Set<OwnedItem>().Find(OreId)!.TypeId = Prismaticite;
            world.SaveChanges();
        }
        using (LiveWorld live = new(database, TimeProvider.System, _ => { }))
        {
            var quote = Assert.Single(f.Quote().Items);
            Assert.Equal((100, 33, 1), (quote.QuantityToProcess, quote.LeftOvers, quote.Portions));
            Assert.Empty(quote.Recoverables);
            Assert.Equal(2, quote.Randomized.Count);
            var output = Assert.Single(f.Run().Output);
            if (output.Key == TritaniumType)
            {
                Assert.InRange(output.Value, 184000, 248400);
            }
            else
            {
                Assert.Equal(PyeriteType, output.Key);
                Assert.InRange(output.Value, 44732, 55915);
            }
            Assert.Throws<InvalidDataException>(() => f.Run());
            await live.FlushAsync();
        }
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(33, saved.Set<OwnedItem>().Find(OreId)!.Quantity);
    }

    [Fact]
    public void ReprocessingHardwiringRaisesOreQuotesAndCommittedYieldWithoutAffectingScrapmetal()
    {
        using Fixture f = new(333);
        var pilot = f.Pilot;
        long implant = IndustryImplantTestData.Prepare(f.Db, pilot, IndustryImplantTestData.Reprocessing);
        WorldDatabase database = new(f.Db.Path);
        LoadScrapmetalCatalog(database.CatalogPath);
        long scrap = OreId + 1;
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Add(
                new OwnedItem
                {
                    Id = scrap,
                    OwnerId = pilot.PilotId,
                    TypeId = MetalScraps,
                    LocationId = pilot.StationId,
                    FlagId = (int)InventoryFlag.Hangar,
                    Quantity = 1,
                }
            );
            world.SaveChanges();
        }
        using LiveWorld live = new(database, TimeProvider.System, _ => { });
        f.Db.Services.GetRequiredService<IPilotImplants>().Install(pilot.PilotId, implant);

        var quotes = f.Quote(OreId, scrap);
        Assert.Equal(0.5, quotes.StationEfficiency);
        var oreQuote = Assert.Single(quotes.Items, quote => quote.ItemId == OreId);
        Assert.Equal(0.51, oreQuote.Efficiency, 12);
        Assert.Equal(0.5, Assert.Single(quotes.Items, quote => quote.ItemId == scrap).Efficiency, 12);
        Assert.Equal(229, f.Run().Output[TritaniumType]);
    }

    [Fact]
    public void WorldEfficiencyMatchesQuoteAndCommittedOutputsAndPreservesRemainders()
    {
        using Fixture f = new(333);
        WorldTuningTests.Activate(f.Db, settings => settings with { Industry = settings.Industry with { ReprocessingEfficiency = 100 } });
        var quote = Assert.Single(f.Quote().Items);
        Assert.Equal(1, quote.Efficiency);
        Assert.Equal(33, quote.LeftOvers);
        Assert.Equal(450, quote.Recoverables.Single(m => m.TypeId == TritaniumType).Quantity);
        var result = f.Run();
        Assert.Equal(450, result.Output[TritaniumType]);
        Assert.Equal(330, result.Output[PyeriteType]);
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(33, saved.Set<OwnedItem>().Find(OreId)!.Quantity);
    }

    [Fact]
    public async Task ReprocessingAnOwnedMutationReturnsPinnedResidueAndRetiresItsMetadata()
    {
        const int stabilizer = 9944;
        const int mutator = 49723;
        const int resultType = 49722;
        const int upgradeResidue = 85395;
        const int smallResidue = 85397;
        using Fixture f = new();
        WorldDatabase database = new(f.Db.Path);
        PassiveCatalogFixture.LoadExpandedMutations(database.CatalogPath);
        var pilot = f.Pilot;
        var service = f.Db.Services.GetRequiredService<IMutaplasmids>();
        long mutationId;
        using (LiveWorld live = new(database, TimeProvider.System, _ => { }))
        {
            long donorId;
            long mutatorId;
            using (var action = live.Economy.Begin(new(pilots: [pilot.PilotId])))
            {
                donorId = Insert(stabilizer);
                mutatorId = Insert(mutator);
                action.Commit();

                long Insert(int type)
                {
                    return action
                        .Add(
                            new OwnedItem
                            {
                                Id = InventoryPersistence.NextId(action),
                                OwnerId = pilot.PilotId,
                                LocationId = pilot.StationId,
                                FlagId = (int)InventoryFlag.Hangar,
                                TypeId = type,
                                Quantity = 1,
                            }
                        )
                        .Entity.Id;
                }
            }
            var created = service.Create(pilot.PilotId, mutatorId, donorId).Item;
            Assert.Equal(resultType, created.TypeId);
            mutationId = created.ItemId;
            var quote = Assert.Single(f.Quote(mutationId).Items);
            Assert.Equal(1, quote.QuantityToProcess);
            Assert.Equal(5, Assert.Single(quote.Recoverables, material => material.TypeId == upgradeResidue).Quantity);
            Assert.Equal(5, Assert.Single(quote.Recoverables, material => material.TypeId == smallResidue).Quantity);

            var result = f.Store.Reprocess(
                pilot.PilotId,
                pilot.StationId,
                [mutationId],
                pilot.StationId,
                pilot.PilotId,
                pilot.StationId,
                (int)InventoryFlag.Hangar
            );
            Assert.Equal(5, result.Output[upgradeResidue]);
            Assert.Equal(5, result.Output[smallResidue]);
            Assert.Null(service.Read(mutationId));
            Assert.Null(live.Economy.Inspect(world => world.Set<SavedMutatedItem>().Find(mutationId)));
            Assert.Throws<InvalidDataException>(() => f.Quote(mutationId));
            await live.FlushAsync();
        }
        using (LiveWorld reopened = new(database, TimeProvider.System, _ => { }))
        {
            Assert.Null(reopened.Economy.Inspect(world => world.Set<SavedMutatedItem>().Find(mutationId)));
            var items = f.Inventory.List(pilot.PilotId, pilot.StationId);
            Assert.DoesNotContain(items, item => item.Id == mutationId);
            Assert.Equal(5, Assert.Single(items, item => item.TypeId == upgradeResidue).Quantity);
            Assert.Equal(5, Assert.Single(items, item => item.TypeId == smallResidue).Quantity);
        }
    }

    private const long OreId = InventoryDefinitions.FirstOwnedItemId + 100;
    private const int ScorditeType = 1228;
    private const int TritaniumType = 34;
    private const int PyeriteType = 35;
    private const int SimpleOreSkill = 60377;
    internal const int MinerOne = 483;
    private const int Venture = 32880;
    private const int MetalScraps = 15331;
    private const int Mexallon = 36;

    internal static void LoadScrapmetalCatalog(string catalogPath)
    {
        using CatalogDbContext catalog = new(catalogPath, writable: true);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR IGNORE INTO ItemCategory VALUES (6,'Ship'),(7,'Module'),(17,'Commodity');
            INSERT OR IGNORE INTO ItemGroup VALUES (25,'Frigate',6),(54,'Mining Laser',7),(526,'Commodities',17);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (483,'Miner I',54),(32880,'Venture',25),
                (12196,'Scrapmetal Processing',257),(15331,'Metal Scraps',526),(36,'Mexallon',18);
            INSERT OR IGNORE INTO SourceRecord VALUES
                ('client/types','483','{{"published":1,"volume":5,"portionSize":1}}'),
                ('client/types','32880','{{"published":1,"volume":29500,"portionSize":1}}'),
                ('client/types','15331','{{"published":1,"volume":0.01,"portionSize":1}}'),
                ('client/types','36','{{"published":1,"volume":0.01}}'),
                ('client/typematerials','483',
                    '{{"materials":[{{"materialTypeID":34,"quantity":1324}},{{"materialTypeID":35,"quantity":481}},
                    {{"materialTypeID":36,"quantity":119}}]}}'),
                ('client/typematerials','32880',
                    '{{"materials":[{{"materialTypeID":34,"quantity":22400}},{{"materialTypeID":35,"quantity":4200}},
                    {{"materialTypeID":36,"quantity":1750}}]}}'),
                ('client/typematerials','15331','{{"materials":[{{"materialTypeID":34,"quantity":500}}]}}');
            INSERT OR IGNORE INTO TypeAttribute VALUES (12196,379,2),(12196,275,5);
            """
        );
    }

    [Theory]
    [InlineData(.3, 7993, 1544, 616)]
    [InlineData(.5, 13323, 2574, 1027)]
    public async Task PackagedEquipmentQuotesAndProcessesThroughTheNativeServiceAcrossCheckpoint(
        double baseEfficiency,
        int tritanium,
        int pyerite,
        int mexallon
    )
    {
        using Fixture f = new();
        WorldDatabase database = new(f.Db.Path);
        LoadScrapmetalCatalog(database.CatalogPath);
        var pilot = f.Pilot;
        int station = pilot.StationId;
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlInterpolated(
                $"""
                UPDATE SourceRecord SET Data=json_set(Data,'$.reprocessingEfficiency',{baseEfficiency})
                WHERE Dataset='sde/npcStations' AND Key={station.ToString(System.Globalization.CultureInfo.InvariantCulture)}
                """
            );
        }
        long[] ids = [OreId + 10, OreId + 11, OreId + 12];
        using (WorldDbContext world = new(f.Db.Path))
        {
            foreach (var (id, type) in ids.Zip(new[] { MinerOne, Venture, MetalScraps }))
            {
                world.Add(
                    new OwnedItem
                    {
                        Id = id,
                        OwnerId = pilot.PilotId,
                        TypeId = type,
                        LocationId = station,
                        FlagId = (int)InventoryFlag.Hangar,
                        Quantity = 1,
                    }
                );
            }
            world.AddRange(
                new PilotSkill
                {
                    PilotId = pilot.PilotId,
                    TypeId = 12196,
                    Points = TrainedSkill.PointsForLevel(5, 5),
                },
                new PilotSkill
                {
                    PilotId = pilot.PilotId,
                    TypeId = 3385,
                    Points = TrainedSkill.PointsForLevel(1, 5),
                }
            );
            world.SaveChanges();
        }

        using (var host = ServerServices.Build(database, liveWorld: true))
        {
            using PilotCallContext context = new(
                1000001,
                pilot.Account,
                [pilot],
                selected => new(f.Db.Store, selected, TimeProvider.System, new SharedSpace(), f.Db.Objects),
                1,
                SignedSettings.Empty
            );
            using var scope = host.CreateScope();
            var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            context.Select(pilot);
            BluePackedRow item = new(new([("quantity", BlueColumnType.Int32)]), [], []);
            var row = ids.Append(OreId).ToDictionary(id => id, _ => (object?)item);
            object? Call(string method, params object?[] args) => router.CallWire(context, "reprocessingSvc", method, args, _ => { });

            var payload = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(Call("GetQuotes", row, pilot.ShipId))));
            var quotes = Assert.IsType<Dictionary<long, object?>>(payload[2]);
            Dictionary<string, object?> Fields(long id) => BlueRead.Fields(Assert.IsType<BlueInstance>(quotes[id]).State);
            foreach (long id in ids)
            {
                Assert.Equal(1L, Fields(id)["quantityToProcess"]);
                Assert.Equal(baseEfficiency * 1.10, Assert.IsType<double>(Fields(id)["efficiency"]), 12);
            }
            Assert.Equal(baseEfficiency * 1.15, Assert.IsType<double>(Fields(OreId)["efficiency"]), 12);
            Assert.Empty(context.Notifications);

            var completion = Call(
                "Reprocess",
                ids.Cast<object?>().ToList(),
                (long)station,
                pilot.PilotId,
                (long)station,
                (long)InventoryFlag.Hangar
            );
            var result = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(completion)));
            Assert.Equal(ids, Assert.IsType<List<object?>>(result[0]).Cast<long>());
            var outputs = Assert.IsType<Dictionary<long, object?>>(result[1]);
            Assert.Equal((long)tritanium, outputs[TritaniumType]);
            Assert.Equal((long)pyerite, outputs[PyeriteType]);
            Assert.Equal((long)mexallon, outputs[Mexallon]);
            Assert.Equal(6, context.Notifications.Count(n => n.Name == "OnItemChange"));
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using var reopened = ServerServices.Build(database, liveWorld: true);
        var inventory = reopened.GetRequiredService<IPilotInventory>().List(pilot.PilotId, station);
        Assert.DoesNotContain(inventory, item => ids.Contains(item.Id));
        Assert.Equal(133, Assert.Single(inventory, item => item.Id == OreId).Quantity);
        Assert.Equal(tritanium, Assert.Single(inventory, item => item.TypeId == TritaniumType).Quantity);
    }

    private sealed class Fixture : IDisposable
    {
        public TestWorld Db { get; } = new();
        public DockedPilot Pilot => Db.Store.FindPilot(1000001)!;
        public IPilotReprocessing Store => Db.Services.GetRequiredService<IPilotReprocessing>();
        public IPilotInventory Inventory => Db.Services.GetRequiredService<IPilotInventory>();

        public Fixture(int quantity = 133, bool hostedOperations = false)
        {
            using CatalogDbContext catalog = new(new WorldDatabase(Db.Path).CatalogPath, writable: true);
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT INTO ItemCategory VALUES (25,'Asteroid'),(4,'Material');
                INSERT INTO ItemGroup VALUES (459,'Scordite',25),(18,'Mineral',4);
                INSERT INTO ItemType(Id,Name,GroupId) VALUES (1228,'Scordite',459),(34,'Tritanium',18),(35,'Pyerite',18),
                    (3385,'Reprocessing',257),(3389,'Reprocessing Efficiency',257),(60377,'Simple Ore Processing',257);
                INSERT INTO SourceRecord VALUES
                    ('client/types','1228','{{"published":1,"marketGroupID":1,"volume":0.15,"portionSize":100}}'),
                    ('client/types','34','{{"published":1,"marketGroupID":1,"volume":0.01}}'),
                        ('client/types','35','{{"published":1,"marketGroupID":1,"volume":0.01}}'),
                    ('client/typematerials','1228',
                        '{{"materials":[{{"materialTypeID":34,"quantity":150}},{{"materialTypeID":35,"quantity":110}}]}}'),
                    ('sde/npcStations','60003760','{{"operationID":14,"reprocessingEfficiency":0.5,"reprocessingStationsTake":0.05}}'),
                    ('client/stationoperations','14','{{"services":[5,17]}}');
                INSERT INTO DogmaAttribute VALUES (379,'refiningYieldMutator'),(790,'reprocessingSkillType');
                INSERT INTO TypeAttribute VALUES (3385,379,3),(3389,379,2),(60377,379,2),(1228,790,60377),
                    (3385,275,1),(3389,275,3),(60377,275,3);
                """
            );
            if (hostedOperations)
            {
                catalog.Database.ExecuteSqlRaw(
                    """
                    INSERT INTO ItemGroup VALUES (460,'Scordite ore',25);
                    UPDATE ItemType SET GroupId=460 WHERE Id=1228;
                    INSERT INTO SourceRecord VALUES
                        ('client/operationcategories','2113','{{"operationTrees":[]}}'),
                        ('client/operationcategories','2126','{{"operationTrees":[2468]}}'),
                        ('client/operationtreestructures','2468','{{"connections":{{"2780":[],"2397":[]}}}}'),
                        ('client/operations','2780','{{"tasksInOperation":[4258],"isReplayable":1}}'),
                        ('client/operations','2397','{{"tasksInOperation":[4258],"siteConnection":36}}'),
                        ('client/operationtasks','4258',
                            '{{"achievementEventType":72,"targetValue":200,"eventConditions":{{"groupID":["460"]}}}}');
                    """
                );
            }
            using WorldDbContext world = new(Db.Path);
            int stacks = hostedOperations ? 5 : 1;
            for (int offset = 0; offset < stacks; offset++)
            {
                world.Add(
                    new OwnedItem
                    {
                        Id = OreId + offset,
                        OwnerId = Pilot.PilotId,
                        TypeId = ScorditeType,
                        LocationId = Pilot.StationId,
                        FlagId = (int)InventoryFlag.Hangar,
                        Quantity = quantity,
                    }
                );
            }
            world.SaveChanges();
        }

        public ReprocessingQuotes Quote(params long[] ids) =>
            Store.Quote(Pilot.PilotId, Pilot.StationId, Pilot.ShipId, ids.Length == 0 ? [OreId] : ids);

        public ReprocessingResult Run(params long[] ids) =>
            Store.Reprocess(
                Pilot.PilotId,
                Pilot.StationId,
                ids.Length == 0 ? [OreId] : ids,
                Pilot.StationId,
                Pilot.PilotId,
                Pilot.StationId,
                (int)InventoryFlag.Hangar
            );

        public void Dispose() => Db.Dispose();
    }

    [Fact]
    public void QuotesNativePortionsAndAppliesCatalogSkillMultipliersBeforeFlooring()
    {
        using Fixture f = new(333);
        var baseline = f.Quote();
        Assert.Equal(0.05, baseline.StationTax);
        Assert.Equal(0.5, baseline.StationEfficiency);
        Assert.Empty(f.Store.Quote(f.Pilot.PilotId, f.Pilot.StationId, f.Pilot.ShipId, []).Items);
        var quote = Assert.Single(baseline.Items);
        Assert.Equal((300, 33, 3), (quote.QuantityToProcess, quote.LeftOvers, quote.Portions));
        Assert.Equal(new RecoveredMaterial[] { new(TritaniumType, 225, 225), new(PyeriteType, 165, 165) }, quote.Recoverables);
        using (WorldDbContext world = new(f.Db.Path))
        {
            foreach (
                var (skill, rank, level) in new[]
                {
                    ((int)ReprocessingSkill.Reprocessing, 1, 3),
                    ((int)ReprocessingSkill.ReprocessingEfficiency, 3, 2),
                    (SimpleOreSkill, 3, 4),
                }
            )
            {
                world.Add(
                    new PilotSkill
                    {
                        PilotId = f.Pilot.PilotId,
                        TypeId = skill,
                        Points = TrainedSkill.PointsForLevel(rank, level),
                    }
                );
            }
            world.SaveChanges();
        }
        quote = Assert.Single(f.Quote().Items);
        Assert.Equal(0.5 * 1.09 * 1.04 * 1.08, quote.Efficiency, 12);
        Assert.Equal(new[] { 275, 202 }, quote.Recoverables.Select(r => r.Quantity));
        Assert.Equal(333, f.Inventory.List(f.Pilot.PilotId, f.Pilot.StationId).Single(i => i.Id == OreId).Quantity);
    }

    [Fact]
    public void ConvertsCompleteBatchesAtomicallyAndPreservesLeftoversAcrossRestart()
    {
        using Fixture f = new();
        var result = f.Run();
        Assert.Equal(new[] { OreId }, result.ProcessedIds);
        Assert.Equal(75, result.Output[TritaniumType]);
        Assert.Equal(55, result.Output[PyeriteType]);
        Assert.Equal(3, result.Changes.Count);
        Assert.Equal(133, result.Changes[0].Previous!.Quantity);
        Assert.Equal(33, result.Changes[0].Item.Quantity);
        _ = WorldInitialization.Open(f.Db.Path);
        var saved = f.Inventory.List(f.Pilot.PilotId, f.Pilot.StationId);
        Assert.Equal(33, saved.Single(i => i.Id == OreId).Quantity);
        Assert.Equal(75, saved.Single(i => i.TypeId == TritaniumType).Quantity);
        Assert.Equal(55, saved.Single(i => i.TypeId == PyeriteType).Quantity);
        Assert.Throws<InvalidDataException>(() => f.Run());
        Assert.Equal(saved, f.Inventory.List(f.Pilot.PilotId, f.Pilot.StationId));
        Assert.Equal(1, TaskTrackingTestData.Count(f.Db, TaskEvents.Reprocessed));
    }

    [Fact]
    public void MultipleStacksShareOneAtomicOutputAndRetainTheirOwnRemainders()
    {
        using Fixture f = new(133);
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Add(
                new OwnedItem
                {
                    Id = OreId + 1,
                    OwnerId = f.Pilot.PilotId,
                    TypeId = ScorditeType,
                    LocationId = f.Pilot.StationId,
                    FlagId = (int)InventoryFlag.Hangar,
                    Quantity = 270,
                }
            );
            world.SaveChanges();
        }
        var result = f.Run(OreId, OreId + 1);
        Assert.Equal(new[] { OreId, OreId + 1 }, result.ProcessedIds);
        Assert.Equal(225, result.Output[TritaniumType]);
        Assert.Equal(165, result.Output[PyeriteType]);
        var saved = f.Inventory.List(f.Pilot.PilotId, f.Pilot.StationId);
        Assert.Equal(33, saved.Single(i => i.Id == OreId).Quantity);
        Assert.Equal(70, saved.Single(i => i.Id == OreId + 1).Quantity);
        Assert.Single(saved, i => i.TypeId == TritaniumType);
        Assert.Single(saved, i => i.TypeId == PyeriteType);
    }

    [Fact]
    public void NativeReprocessingReturnsOnlyTheIdsOfEligibleStacksInAMixedSelection()
    {
        using Fixture f = new(133);
        var pilot = f.Pilot;
        const long incomplete = OreId + 1;
        long unsupported = Assert
            .Single(f.Inventory.List(pilot.PilotId, pilot.StationId), item => item.TypeId == InventoryDefinitions.CivilianMinerType)
            .Id;
        using LiveWorld live = new(new(f.Db.Path), TimeProvider.System, _ => { });
        using (var world = live.Economy.Begin(new(pilots: [pilot.PilotId])))
        {
            world.Add(
                new OwnedItem
                {
                    Id = incomplete,
                    OwnerId = pilot.PilotId,
                    TypeId = ScorditeType,
                    LocationId = pilot.StationId,
                    FlagId = (int)InventoryFlag.Hangar,
                    Quantity = 99,
                }
            );
            world.Commit();
        }
        using CorporationTestClient client = new(f.Db, 1000001);
        Assert.IsType<PilotCallResult.Failure>(Reprocess(OreId, incomplete, long.MaxValue));
        Assert.Equal(133, Quantity(OreId));
        Assert.Equal(99, Quantity(incomplete));

        var reply = Assert.IsType<PilotCallResult.Success>(Reprocess(incomplete, unsupported, OreId));
        var wire = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(reply.Reply)));
        Assert.Equal(OreId, Assert.Single(Assert.IsType<List<object?>>(wire[0])));
        var outputs = Assert.IsType<Dictionary<long, object?>>(wire[1]);
        Assert.Equal(75L, outputs[TritaniumType]);
        Assert.Equal(55L, outputs[PyeriteType]);
        Assert.Equal(33, Quantity(OreId));
        Assert.Equal(99, Quantity(incomplete));
        Assert.Equal(1, Quantity(unsupported));
        Assert.IsType<PilotCallResult.Failure>(Reprocess(OreId, incomplete, unsupported));

        PilotCallResult Reprocess(params long[] ids) =>
            client.CallService(
                "reprocessingSvc",
                "Reprocess",
                [ids.Cast<object?>().ToList(), (long)pilot.StationId, pilot.PilotId, (long)pilot.StationId, (long)InventoryFlag.Hangar]
            );

        int Quantity(long itemId) => Assert.Single(f.Inventory.List(pilot.PilotId, pilot.StationId), item => item.Id == itemId).Quantity;
    }

    [Fact]
    public void EntirelyConsumedStacksLeaveNoDatabaseRowAndOutputsMerge()
    {
        using Fixture f = new(200);
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Add(
                new OwnedItem
                {
                    Id = OreId + 1,
                    OwnerId = f.Pilot.PilotId,
                    TypeId = TritaniumType,
                    LocationId = f.Pilot.StationId,
                    FlagId = (int)InventoryFlag.Hangar,
                    Quantity = 10,
                }
            );
            world.SaveChanges();
        }
        var result = f.Run();
        Assert.Equal(0, result.Changes.Single(c => c.Item.Id == OreId).Item.Quantity);
        Assert.Equal(160, result.Changes.Single(c => c.Item.Id == OreId + 1).Item.Quantity);
        Assert.DoesNotContain(f.Inventory.List(f.Pilot.PilotId, f.Pilot.StationId), i => i.Id == OreId);
        Assert.Throws<InvalidDataException>(() => f.Run());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void OnlyConsumedCargoReleasesOutputSpace(bool cargoInput, bool mixedInput)
    {
        using Fixture f = new(mixedInput ? 2000 : 100);
        PilotFleetTests.AddVenture(f.Db);
        var pilot = f.Pilot;
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Ships.Find(pilot.ShipId)!.TypeId = (int)StarterShipType.Venture;
            var ore = world.Set<OwnedItem>().Find(OreId)!;
            ore.LocationId = pilot.ShipId;
            ore.FlagId = (int)(cargoInput ? InventoryFlag.Cargo : InventoryFlag.GeneralMiningHold);
            world.Add(
                new OwnedItem
                {
                    Id = OreId + 10,
                    OwnerId = pilot.PilotId,
                    TypeId = TritaniumType,
                    LocationId = pilot.ShipId,
                    FlagId = (int)InventoryFlag.Cargo,
                    Quantity = cargoInput || mixedInput ? 3500 : 5000,
                }
            );
            if (mixedInput)
            {
                world.Add(
                    new OwnedItem
                    {
                        Id = OreId + 1,
                        OwnerId = pilot.PilotId,
                        TypeId = ScorditeType,
                        LocationId = pilot.ShipId,
                        FlagId = (int)InventoryFlag.Cargo,
                        Quantity = 100,
                    }
                );
            }
            world.SaveChanges();
        }
        long[] ids = mixedInput ? [OreId, OreId + 1] : [OreId];
        var before = f.Inventory.List(pilot.PilotId, pilot.ShipId).ToArray();
        if (cargoInput)
        {
            f.Store.Reprocess(pilot.PilotId, pilot.StationId, ids, pilot.ShipId, null, pilot.ShipId, (int)InventoryFlag.Cargo);
            Assert.True(f.Inventory.List(pilot.PilotId, pilot.ShipId).Sum(i => i.Quantity * i.Volume) <= 50);
        }
        else
        {
            Assert.Throws<CargoCapacityException>(() =>
                f.Store.Reprocess(pilot.PilotId, pilot.StationId, ids, pilot.ShipId, null, pilot.ShipId, (int)InventoryFlag.Cargo)
            );
            Assert.Equal(before, f.Inventory.List(pilot.PilotId, pilot.ShipId));
        }
    }

    [Theory]
    [InlineData(InventoryFlag.Cargo)]
    [InlineData(InventoryFlag.GeneralMiningHold)]
    public void CargoCapacityAccountsForConsumedOreAndRejectsOverflowWithoutConsumingInput(InventoryFlag inputHold)
    {
        using Fixture f = new(100);
        if (inputHold == InventoryFlag.GeneralMiningHold)
        {
            PilotFleetTests.AddVenture(f.Db);
            using WorldDbContext world = new(f.Db.Path);
            world.Ships.Find(f.Pilot.ShipId)!.TypeId = (int)StarterShipType.Venture;
            world.SaveChanges();
        }
        var pilot = f.Pilot;
        f.Inventory.Move(pilot.PilotId, [OreId], pilot.StationId, pilot.ShipId, (int)inputHold, null);
        var result = f.Store.Reprocess(pilot.PilotId, pilot.StationId, [OreId], pilot.ShipId, null, pilot.ShipId, (int)InventoryFlag.Cargo);
        Assert.Equal(130, result.Output.Values.Sum());
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Add(
                new OwnedItem
                {
                    Id = OreId + 10,
                    OwnerId = pilot.PilotId,
                    TypeId = ScorditeType,
                    LocationId = pilot.StationId,
                    FlagId = (int)InventoryFlag.Hangar,
                    Quantity = 10000,
                }
            );
            world.SaveChanges();
        }
        Assert.Throws<CargoCapacityException>(() =>
            f.Store.Reprocess(
                pilot.PilotId,
                pilot.StationId,
                [OreId + 10],
                pilot.StationId,
                pilot.PilotId,
                pilot.ShipId,
                (int)InventoryFlag.Cargo
            )
        );
        Assert.Equal(10000, f.Inventory.List(pilot.PilotId, pilot.StationId).Single(i => i.Id == OreId + 10).Quantity);
        Assert.Equal(130, f.Inventory.List(pilot.PilotId, pilot.ShipId).Sum(i => i.Quantity));
    }

    [Fact]
    public void RejectsForeignRemoteDuplicateUnsupportedAndUndockedRequests()
    {
        using Fixture f = new();
        var pilot = f.Pilot;
        var starter = f.Inventory.List(pilot.PilotId, pilot.StationId).Single(i => i.TypeId == InventoryDefinitions.CivilianMinerType);
        var foreign = Assert.Single(f.Inventory.List(90000002, pilot.StationId), i => i.TypeId == InventoryDefinitions.CivilianMinerType);
        Assert.Throws<InvalidDataException>(() => f.Run(OreId, foreign.Id));
        Assert.Throws<InvalidDataException>(() => f.Run(OreId, OreId));
        Assert.Throws<InvalidDataException>(() => f.Run(starter.Id));
        Assert.Empty(Assert.Single(f.Quote(starter.Id).Items).Recoverables);
        Assert.Throws<InvalidDataException>(() => f.Store.Quote(pilot.PilotId, pilot.StationId + 1, pilot.ShipId, [OreId]));
        Assert.Throws<InvalidDataException>(() => f.Store.Quote(pilot.PilotId, pilot.StationId, pilot.ShipId + 1, [OreId]));
        Assert.Throws<InvalidDataException>(() =>
            f.Store.Reprocess(
                pilot.PilotId,
                pilot.StationId,
                [OreId],
                pilot.StationId + 1,
                pilot.PilotId,
                pilot.StationId,
                (int)InventoryFlag.Hangar
            )
        );
        Assert.Throws<InvalidDataException>(() =>
            f.Store.Reprocess(
                pilot.PilotId,
                pilot.StationId,
                [OreId],
                pilot.StationId,
                90000002,
                pilot.StationId,
                (int)InventoryFlag.Hangar
            )
        );
        Assert.Throws<InvalidDataException>(() =>
            f.Store.Reprocess(
                pilot.PilotId,
                pilot.StationId,
                [OreId],
                pilot.StationId,
                pilot.PilotId,
                pilot.StationId + 1,
                (int)InventoryFlag.Hangar
            )
        );
        f.Db.Store.SetPosition(pilot.ShipId, SpacePosition.Zero);
        Assert.Throws<InvalidDataException>(() => f.Run());
        Assert.Equal(133, f.Inventory.List(pilot.PilotId, pilot.StationId).Single(i => i.Id == OreId).Quantity);
    }

    [Fact]
    public void InsufficientBatchIsUnchangedAndFullOutputStackReceivesASeparateStack()
    {
        using Fixture f = new(99);
        var pilot = f.Pilot;
        using LiveWorld live = new(new(f.Db.Path), TimeProvider.System, _ => { });
        Assert.Empty(Assert.Single(f.Quote().Items).Recoverables);
        Assert.Throws<InvalidDataException>(() => f.Run());
        using (var world = live.Economy.Begin(new(pilots: [pilot.PilotId])))
        {
            Assert.Equal(99, world.Set<OwnedItem>().Find(OreId)!.Quantity);
            world.Set<OwnedItem>().Find(OreId)!.Quantity = 100;
            world.Add(
                new OwnedItem
                {
                    Id = OreId + 1,
                    OwnerId = pilot.PilotId,
                    TypeId = TritaniumType,
                    LocationId = pilot.StationId,
                    FlagId = (int)InventoryFlag.Hangar,
                    Quantity = int.MaxValue,
                }
            );
            world.Commit();
        }
        var result = f.Run();
        Assert.Equal(75, result.Output[TritaniumType]);
        Assert.Equal(55, result.Output[PyeriteType]);
        var inventory = f.Inventory.List(pilot.PilotId, pilot.StationId);
        Assert.DoesNotContain(inventory, item => item.Id == OreId);
        Assert.Equal(int.MaxValue, Assert.Single(inventory, item => item.Id == OreId + 1).Quantity);
        Assert.Equal(75, Assert.Single(inventory, item => item.TypeId == TritaniumType && item.Id != OreId + 1).Quantity);
        Assert.Equal(55, Assert.Single(inventory, item => item.TypeId == PyeriteType).Quantity);
    }

    [Fact]
    public void RequiresCatalogStationServiceAndSerializesNativeQuotesAndItemChanges()
    {
        using Fixture f = new();
        var pilot = f.Pilot;
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            selected => new(f.Db.Store, selected, TimeProvider.System, new SharedSpace(), f.Db.Objects),
            1,
            SignedSettings.Empty
        );
        using var scope = f.Db.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        Assert.Same(
            PilotCallResult.Unsupported,
            router.CallWire(
                context,
                "reprocessingSvc",
                "GetQuotes",
                new object?[]
                {
                    new List<object?> { OreId },
                    pilot.ShipId,
                },
                _ => { }
            )
        );
        context.Select(pilot);
        // The native client sends itemID -> packed inventory row. Its fields
        // are untrusted; only keys identify the saved authoritative inventory.
        BluePackedRow forged = new(new([("quantity", BlueColumnType.Int32)]), [], []);
        var rows = new Dictionary<long, object?> { [OreId] = forged };
        object? Bind(int station) =>
            router.CallWire(
                context,
                "reprocessingSvc",
                "MachoBindObject",
                new object?[] { (long)station, new object?[] { "GetQuotes", new object?[] { rows, pilot.ShipId } } },
                _ => { }
            );
        Assert.Same(PilotCallResult.Unsupported, Bind(pilot.StationId + 1));
        var bound = Assert.IsType<object?[]>(Bind(pilot.StationId));
        var reference = Assert.IsType<BlueObjectReference>(bound[0]);
        var wire = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(bound[1])));
        var efficiency = Assert.IsType<BlueDictionary>(wire[1]);
        Assert.Equal((null, (object?)0.5), Assert.Single(efficiency.Entries));
        var quote = Assert.IsType<BlueInstance>(Assert.IsType<Dictionary<long, object?>>(wire[2])[OreId]);
        Assert.Equal(100L, BlueRead.Fields(quote.State)["quantityToProcess"]);
        var result = router.CallWire(
            context,
            "reprocessingSvc",
            "Reprocess",
            new object?[]
            {
                new List<object?> { OreId },
                (long)pilot.StationId,
                pilot.PilotId,
                (long)pilot.StationId,
                (long)InventoryFlag.Hangar,
            },
            _ => { }
        );
        Assert.Equal(2, Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(result))).Length);
        Assert.Equal(3, context.Notifications.Count(n => n.Name == "OnItemChange"));
        context.ReleaseLocationReferences();
        Assert.Null(context.ResolveReference(reference.Id));
        using CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath, writable: true);
        catalog.Database.ExecuteSqlRaw("UPDATE SourceRecord SET Data='{{\"services\":[17]}}' WHERE Dataset='client/stationoperations'");
        Assert.Throws<InvalidDataException>(() => f.Store.CheckStation(pilot.PilotId, pilot.StationId));
    }
}
