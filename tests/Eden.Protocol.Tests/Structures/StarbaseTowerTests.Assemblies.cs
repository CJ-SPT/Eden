using Eden.Data.World.Economy;
using Eden.Data.World.Inventory;
using Eden.Data.World.Skills;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Economy;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.Protocol.Industry;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Structures;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Economy;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Structures;

public sealed partial class StarbaseTowerTests
{
    [Fact]
    public async Task NativeAssemblyTaxSettlesCorporateAmmunitionAndPausesAtFuelExpiry()
    {
        const int system = 30000142;
        const int division = CorporationStorageRules.FirstFlag;
        const int walletKey = CorporationWalletRules.MasterKey;
        const long accountId = 1000001;
        const long budget = 100_000_000;
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock);
        int corporation = CorporationAdministrationTests.CreateAndJoin(fixture);
        var commander = fixture.Store.FindPilot(accountId)!;
        fixture
            .Services.GetRequiredService<ICorporationWallet>()
            .Transfer(commander.PilotId, new(false, walletKey, corporation, walletKey, budget, "Assembly budget"));
        var database = new WorldDatabase(fixture.Path);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            InstallBatteryCatalog(catalog);
            InstallAssemblyCatalog(catalog, commander.ShipTypeId);
        }
        var moon = fixture.Objects.Single(item => item.Id == 40009087);
        var point = moon.Position + new SpacePosition(moon.Radius + 100_000, 0, 0);
        fixture.Store.SetPosition(commander.ShipId, point + new SpacePosition(7_000, 0, 0), system);
        var other = fixture.Store.FindPilot(1000002)!;
        fixture.Store.SetPosition(other.ShipId, point + new SpacePosition(9_000, 0, 0), system);
        fixture.Services.Dispose();
        using (var world = new WorldDbContext(database.Path))
        using (var catalog = new CatalogDbContext(database.CatalogPath))
        {
            var policy = world.Set<SavedEconomicPolicy>().Single();
            policy.ChargeServiceCosts = true;
            foreach (var (type, points) in new[] { (11584, 750), (3380, 250) })
            {
                var skill = world.Set<PilotSkill>().Find(commander.PilotId, type);
                if (skill is null)
                {
                    world.Add(
                        new PilotSkill
                        {
                            PilotId = commander.PilotId,
                            TypeId = type,
                            Points = points,
                        }
                    );
                }
                else
                {
                    skill.Points = points;
                }
            }
            world.SaveChanges();
            EconomicStore.ReconcileIndustryPrices(world, catalog);
        }

        long towerId;
        long packageId;
        long blueprintId;
        long arrayId;
        long jobId;
        long started;
        long fuelExpiry = clock.Now + TimeSpan.TicksPerSecond * 20;
        ManufacturingCharge charge;
        Dictionary<int, int> materials = new()
        {
            [34] = 204,
            [35] = 17,
            [38] = 1,
        };
        using (var host = Host())
        {
            var stock = new List<long>();
            using (WorldActionScope setup = new(database, new(pilots: [commander.PilotId], systems: [system])))
            {
                var world = setup.World;
                towerId = world.NextItemId();
                world.Add(
                    new SavedStarbaseTower
                    {
                        Id = towerId,
                        TypeId = 20062,
                        CorporationId = corporation,
                        SystemId = system,
                        MoonId = checked((int)moon.Id),
                        X = point.X,
                        Y = point.Y,
                        Z = point.Z,
                        State = StarbasePositionState.Online,
                        NextFuelAt = fuelExpiry,
                    }
                );
                packageId = Item(world, StarbaseAssemblyRules.AmmunitionArray, 1, 1250);
                blueprintId = Item(world, StarbaseAssemblyRules.Blueprint, 1, 0.01);
                stock.Add(blueprintId);
                foreach (var (type, quantity) in materials)
                {
                    stock.Add(Item(world, type, quantity, 0.01));
                }
                setup.Commit();
            }
            using var owner = Client(host, accountId);
            using var employee = Client(host, 1000002);
            var launch = owner.CallService("ship", "Drop", [new List<object?> { new object?[] { packageId, 1L } }, corporation, true]);
            var launched = Assert.IsType<Dictionary<long, object?>>(Reply(launch));
            arrayId = Assert.IsType<long>(Assert.Single(Assert.IsType<List<object?>>(launched[packageId])));
            Success(owner.CallService("facilityManager", "GetFacilities", []));
            var anchor = point + new SpacePosition(10_000, 0, 0);
            Assert.Same(
                PilotCallResult.None,
                owner.CallService("posMgr", "AnchorStructure", [arrayId, new object?[] { anchor.X, anchor.Y, anchor.Z }])
            );
            clock.AdvanceWallTime(TimeSpan.FromSeconds(5));
            Assert.Equal(1L, Reply(Online(owner, arrayId)));
            clock.AdvanceWallTime(TimeSpan.FromSeconds(3));
            host.GetRequiredService<IStarbaseTowers>().AdvanceFuel();
            Assert.IsType<PilotCallResult.Failure>(
                employee.CallService("facilityManager", "SetFacilityTaxes", [arrayId, (long)corporation, Rates(0.04)])
            );
            Assert.Same(
                PilotCallResult.None,
                owner.CallService("facilityManager", "SetFacilityTaxes", [arrayId, (long)corporation, Rates(0.04)])
            );
            owner.Services.GetRequiredService<IndustryHandler>().Advance(owner.Context);
            Assert.Contains(
                owner.Context.Notifications.OfType<StructureIndustryFacilityChanged>(),
                notice => notice.StructureId == arrayId
            );
            var facility = Assert.IsType<Dictionary<string, object?>>(
                Reply(owner.CallService("facilityManager", "GetFacility", [arrayId]))
            );
            Assert.Equal(0.04, facility["tax"]);
            Assert.Equal(true, facility["online"]);
            Assert.Equal(
                0.04,
                Assert
                    .IsType<IndustryFacilityTaxReply>(
                        Success(owner.CallService("facilityManager", "GetFacilityTaxes", [arrayId, (long)corporation]))
                    )
                    .CorporationRate
            );
            var binding = Assert.IsType<BlueObjectReference>(
                Success(owner.CallService("invbroker", "GetInventoryFromId", [arrayId, 0L])).ToBlue()
            );
            string service = owner.Context.ResolveReference(binding.Id)!;
            Assert.Same(
                PilotCallResult.None,
                owner.CallService(service, "MultiAdd", [stock.Select(id => (object?)id).ToList(), commander.ShipId])
            );
            var industry = host.GetRequiredService<IPilotIndustry>();
            Assert.Equal(blueprintId, Assert.Single(industry.Blueprints(commander.PilotId, arrayId, corporation)).Item.Id);
            Assert.Equal(arrayId, Assert.Single(industry.Locations(commander.PilotId, arrayId, ownerId: corporation)).Id);
            using CatalogDbContext catalog = new(database.CatalogPath);
            charge = host.GetRequiredService<LiveWorld>()
                .Economy.Inspect(world =>
                    EconomicStore.Manufacturing(world, commander.PilotId, system, materials, clock.Now, 0.3, facilityTax: 0.04m)
                );
            Assert.True(charge.TaxCents > 0);
            var quote = JobQuote(arrayId, blueprintId, charge);
            var staleQuote = new Dictionary<string, object?>(quote) { ["tax"] = 0d };
            Assert.IsType<PilotCallResult.Failure>(owner.CallService("industryManager", "InstallJob", [staleQuote]));
            Assert.Null(industry.Blueprint(commander.PilotId, blueprintId).JobId);
            var wallet = host.GetRequiredService<ICorporationWallet>();
            var balance = wallet.Balance(commander.PilotId, walletKey);
            jobId = Assert.IsType<long>(Reply(owner.CallService("industryManager", "InstallJob", [quote])));
            var job = industry.Job(commander.PilotId, jobId);
            started = job.StartTime;
            Assert.Equal(charge.TotalCents, job.CostCents);
            Assert.Equal(balance - charge.TotalCents + charge.TaxCents, wallet.Balance(commander.PilotId, walletKey));
            Assert.Equal(
                charge.TaxCents,
                Assert
                    .Single(
                        wallet.Journal(commander.PilotId, true, walletKey),
                        row => row.ReferenceId == jobId && row.EntryType == WalletEntryType.IndustryFacilityTax
                    )
                    .AmountCents
            );
            clock.AdvanceWallTime(TimeSpan.FromSeconds(350));
            Assert.IsType<PilotCallResult.Failure>(owner.CallService("industryManager", "CompleteJob", [jobId, (long)system]));
            Assert.Equal(fuelExpiry, industry.Job(commander.PilotId, jobId).SuspendedAt);
            var offline = Assert.IsType<Dictionary<string, object?>>(Reply(owner.CallService("facilityManager", "GetFacility", [arrayId])));
            Assert.Equal(false, offline["online"]);
            Assert.IsType<PilotCallResult.Failure>(owner.CallService("dogmaIM", "Activate", [arrayId, 1023L]));
            await host.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using var reopened = Host();
        using var returned = Client(reopened, accountId);
        var reopenedIndustry = reopened.GetRequiredService<IPilotIndustry>();
        Assert.Equal(fuelExpiry, reopenedIndustry.Job(commander.PilotId, jobId).SuspendedAt);
        using (WorldActionScope loadFuel = new(database, new(systems: [system])))
        {
            var world = loadFuel.World;
            world.Add(
                new OwnedItem
                {
                    Id = world.NextItemId(),
                    OwnerId = corporation,
                    LocationId = towerId,
                    TypeId = 4247,
                    Quantity = 50,
                }
            );
            loadFuel.Commit();
        }
        Assert.Equal(1L, Reply(Online(returned, towerId)));
        clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        var towers = reopened.GetRequiredService<IStarbaseTowers>();
        towers.AdvanceFuel();
        Assert.Equal(1L, Reply(Online(returned, arrayId)));
        clock.AdvanceWallTime(TimeSpan.FromSeconds(3));
        towers.AdvanceFuel();
        var resumed = reopenedIndustry.Job(commander.PilotId, jobId);
        Assert.Null(resumed.SuspendedAt);
        Assert.Equal(clock.Now + TimeSpan.TicksPerSecond * resumed.DurationSeconds - (fuelExpiry - started), resumed.EndTime);
        clock.AdvanceWallTime(TimeSpan.FromTicks(resumed.EndTime - clock.Now));
        Assert.Same(PilotCallResult.None, returned.CallService("industryManager", "CompleteJob", [jobId, (long)system]));
        Assert.Same(PilotCallResult.None, returned.CallService("industryManager", "CompleteJob", [jobId, (long)system]));
        var output = Assert.Single(
            reopened.GetRequiredService<IStarbaseAssemblies>().AssemblyBay(commander.PilotId, commander.ShipId, arrayId).Contents,
            item => item.TypeId == StarbaseAssemblyRules.Product
        );
        Assert.Equal(((long)corporation, arrayId, division, 100), (output.OwnerId, output.LocationId, output.FlagId, output.Quantity));
        await reopened.GetRequiredService<LiveWorld>().FlushAsync();
        returned.Dispose();
        reopened.Dispose();

        using (var disabled = Host(enabled: false))
        using (var dormant = Client(disabled, accountId))
        {
            var denied = Assert.IsType<PilotCallResult.Failure>(
                dormant.CallService("industryManager", "InstallJob", [JobQuote(arrayId, blueprintId, charge)])
            );
            Assert.Contains("disabled", denied.Message, StringComparison.OrdinalIgnoreCase);
            Assert.IsType<PilotCallResult.Failure>(
                dormant.CallService("facilityManager", "SetFacilityTaxes", [arrayId, (long)corporation, Rates(0.03)])
            );
            var historical = Assert.IsType<Dictionary<string, object?>>(
                Reply(dormant.CallService("facilityManager", "GetFacility", [arrayId]))
            );
            Assert.Equal(false, historical["online"]);
            Assert.DoesNotContain(disabled.GetRequiredService<IPilotIndustry>().Facilities(commander.PilotId), item => item.Id == arrayId);
        }
        using (var recovery = Host())
        using (var recoverer = Client(recovery, accountId))
        {
            var cargo = Assert.IsType<BlueObjectReference>(
                Success(recoverer.CallService("invbroker", "GetInventoryFromId", [commander.ShipId, 0L])).ToBlue()
            );
            string cargoService = recoverer.Context.ResolveReference(cargo.Id)!;
            Assert.Same(PilotCallResult.None, recoverer.CallService(cargoService, "Add", [blueprintId, arrayId]));
            Assert.Same(PilotCallResult.None, recoverer.CallService(cargoService, "Add", [output.Id, arrayId]));
            Assert.Same(PilotCallResult.None, recoverer.CallService("dogmaIM", "Deactivate", [arrayId, 901L]));
            Assert.Equal(1L, Reply(recoverer.CallService("dogmaIM", "Activate", [arrayId, 1023L])));
            clock.AdvanceWallTime(TimeSpan.FromSeconds(5));
            Assert.Same(PilotCallResult.None, recoverer.CallService("ship", "Scoop", [arrayId]));
            Assert.DoesNotContain(recovery.GetRequiredService<IStructureContacts>().Contacts(system), item => item.Id == arrayId);
            await recovery.GetRequiredService<LiveWorld>().FlushAsync();
        }
        using var history = Host();
        using var historian = Client(history, accountId);
        Success(historian.CallService("industryManager", "GetJobsByOwner", [(long)corporation, true]));
        var retired = Assert.IsType<Dictionary<string, object?>>(Reply(historian.CallService("facilityManager", "GetFacility", [arrayId])));
        Assert.Equal(false, retired["online"]);
        Assert.Equal(0.04, retired["tax"]);
        Assert.False(history.GetRequiredService<IStarbaseAssemblies>().OwnsAssembly(arrayId));

        ServiceProvider Host(bool enabled = true) =>
            ServerServices.Build(database, clock, population: new TestNpcPopulationSeeder(), liveWorld: true, starbases: new(enabled));
        static CorporationTestClient Client(IServiceProvider host, long account)
        {
            CorporationTestClient client = new(host, account);
            client.Context.Flight.Snapshot();
            return client;
        }
        static PilotCallResult Online(CorporationTestClient client, long id) => client.CallService("dogmaIM", "Activate", [id, 901L]);
        long Item(WorldAction world, int type, int quantity, double volume)
        {
            long id = world.NextItemId();
            world.Add(
                new OwnedItem
                {
                    Id = id,
                    OwnerId = commander.PilotId,
                    LocationId = commander.ShipId,
                    TypeId = type,
                    FlagId = (int)InventoryFlag.Cargo,
                    Quantity = quantity,
                    VolumeOverride = volume,
                }
            );
            return id;
        }
        static Dictionary<string, object?> Rates(double rate) =>
            new()
            {
                ["taxCorporation"] = rate,
                ["taxAlliance"] = null,
                ["taxStandingsHorrible"] = null,
                ["taxStandingsBad"] = null,
                ["taxStandingsNeutral"] = null,
                ["taxStandingsGood"] = null,
                ["taxStandingsHigh"] = null,
            };
        Dictionary<string, object?> JobQuote(long array, long blueprint, ManufacturingCharge quoted)
        {
            var location = new BlueNewObject(
                BlueNewObject.IndustryLocationClass,
                new Dictionary<string, object?>
                {
                    ["itemID"] = array,
                    ["flagID"] = (long)division,
                    ["ownerID"] = (long)corporation,
                }
            );
            return new()
            {
                ["facilityID"] = array,
                ["blueprintID"] = blueprint,
                ["blueprintTypeID"] = (long)StarbaseAssemblyRules.Blueprint,
                ["characterID"] = commander.PilotId,
                ["corporationID"] = (long)corporation,
                ["activityID"] = (long)IndustryActivity.Manufacturing,
                ["productTypeID"] = null,
                ["runs"] = 1L,
                ["time"] = 288d,
                ["account"] = new object?[] { (long)corporation, (long)walletKey },
                ["inputLocation"] = location,
                ["outputLocation"] = location,
                ["materials"] = materials.ToDictionary(pair => (long)pair.Key, pair => (object?)(long)pair.Value),
                ["cost"] = quoted.CostCents / 100d,
                ["tax"] = quoted.TaxCents / 100d,
            };
        }
    }

    private static void InstallAssemblyCatalog(CatalogDbContext catalog, int cargoShipType) =>
        catalog.Database.ExecuteSqlInterpolated(
            $$$"""
            INSERT OR IGNORE INTO ItemCategory VALUES (9,'Blueprint'),(8,'Charge');
            INSERT OR IGNORE INTO ItemGroup VALUES (397,'Assembly Array',23),(167,'Hybrid Charge Blueprint',9),
                (85,'Hybrid Charge',8),(18,'Mineral',4);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Mass,Radius,Capacity) VALUES
                (24658,'Ammunition Assembly Array',397,100000000,937,1000000),
                (1137,'Antimatter Charge S Blueprint',167,0,0,0),(222,'Antimatter Charge S',85,0,0,0),
                (34,'Tritanium',18,0,0,0),(35,'Pyerite',18,0,0,0),(38,'Nocxium',18,0,0,0),(3380,'Industry',257,0,0,0);
            INSERT OR IGNORE INTO DogmaAttribute(Id,Name) VALUES (440,'manufacturingTimeBonus'),(715,'maxOperationalDistance');
            INSERT OR REPLACE INTO TypeAttribute VALUES
                (24658,556,5000),(24658,676,5000),(24658,677,3000),(24658,715,3000),(24658,30,50000),(24658,50,150),
                (24658,182,11584),(24658,277,1),(3380,275,1),(3380,440,-4);
            UPDATE ItemType SET Capacity=10000 WHERE Id={{{cargoShipType}}};
            INSERT OR REPLACE INTO SourceRecord VALUES
                ('client/types','24658','{"published":1,"volume":1250}'),
                ('client/typedogma','24658','{"dogmaEffects":[{"effectID":901},{"effectID":1022},{"effectID":1023}],"dogmaAttributes":[]}'),
                ('sde/industryInstallationTypes','24658','{"assemblyLines":[{"assemblyLineID":25}]}'),
                ('sde/industryAssemblyLines','25','{"activityID":1,"baseCostMultiplier":1,' ||
                    '"baseTimeMultiplier":1,"baseMaterialMultiplier":1,' ||
                    '"detailsPerCategory":[{"categoryID":8,"materialMultiplier":1,"timeMultiplier":1}]}'),
                ('client/types','1137','{"published":1,"marketGroupID":1,"volume":0.01}'),
                ('client/types','222','{"published":1,"marketGroupID":1,"volume":0.0025}'),
                ('client/types','34','{"published":1,"marketGroupID":1,"volume":0.01,"basePrice":100}'),
                ('client/types','35','{"published":1,"marketGroupID":1,"volume":0.01,"basePrice":100}'),
                ('client/types','38','{"published":1,"marketGroupID":1,"volume":0.01,"basePrice":100}'),
                ('client/blueprints','"1137"','{"activities":{"manufacturing":{"skills":[{"typeID":3380,"level":1}],' ||
                    '"materials":[{"typeID":34,"quantity":204},{"typeID":35,"quantity":17},{"typeID":38,"quantity":1}],' ||
                    '"products":[{"typeID":222,"quantity":100}],"time":300}},"blueprintTypeID":1137,"maxProductionLimit":600}');
            """
        );
}
