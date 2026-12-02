using Eden.Data.World.Economy;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Skills;
using Eden.Data.World.Structures;
using Eden.Gameplay.AccessGroups;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Reprocessing;
using Eden.Gameplay.Structures;
using Eden.Protocol.Flight;
using Eden.Protocol.Industry;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Structures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Protocol.Tests.Reprocessing;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class IndustryFacilityRigTests
{
    private const int AmmoTimeRig = 37150;
    private const int AmmoMaterialRig = 37158;

    [Theory]
    [InlineData(.5, 1)]
    [InlineData(.25, 1.9)]
    [InlineData(0, 2.1)]
    public void FittedRigModifiersDriveNativePreviewAndValidateInstall(double security, double scale)
    {
        using Fixture fixture = new(liveWorld: true);
        using (CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlInterpolated(
                $"""
                INSERT OR REPLACE INTO SourceRecord VALUES
                    ('client/systems','30001392',json_object('securityStatus',{security})),
                    ('sde/industryTargetFilters','4',json_object('categoryIDs',json_array(8),'name','Charges')),
                    ('sde/industryModifierSources','37150',
                        json_object('manufacturing',json_object('time',json_array(json_object('dogmaAttributeID',2541,'filterID',4))))),
                    ('sde/industryModifierSources','37158',
                        json_object('manufacturing',json_object('material',json_array(json_object('dogmaAttributeID',2540,'filterID',4))))),
                    ('sde/industryModifierSources','35825',
                        json_object('manufacturing',json_object(
                            'time',json_array(json_object('dogmaAttributeID',2602)),
                            'material',json_array(json_object('dogmaAttributeID',2600)),
                            'cost',json_array(json_object('dogmaAttributeID',2601)))));
                """
            );
        }
        var structure = fixture.Online(35825);
        StartService(fixture, structure, 35878);
        var docked = fixture.Db.Services.GetRequiredService<IStationDocking>().Dock(fixture.PilotId, fixture.ShipId, structure.Id);
        using var scope = fixture.Db.Services.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<FlightSessionFactory>();
        using PilotCallContext context = new(1000001, docked.Account, [docked], factory.Create, 71, SignedSettings.Empty);
        context.Select(docked);
        var industry = fixture.Db.Services.GetRequiredService<IPilotIndustry>();
        Assert.Empty(BlueRead.Fields(Facility()["rigModifiers"]));
        long timeRig = fixture.Item(AmmoTimeRig);
        long materialRig = fixture.Item(AmmoMaterialRig);
        var fitting = fixture.Db.Services.GetRequiredService<IPilotStructureFitting>();
        var equipped = fitting.Fit(fixture.PilotId, structure.Id, [new(timeRig), new(materialRig)]);
        StructureHandler.Notify(context, equipped);
        var update = Assert.Single(context.Notifications.OfType<StructureIndustryFacilityChanged>());
        Assert.Equal([structure.Id], Assert.IsType<BlueList<long>>(Assert.Single(update.Arguments)).Items);

        var facility = Facility();
        var rigTypes = Assert.IsType<Dictionary<long, object?>>(facility["rigModifiers"]);
        Assert.Equal(new[] { (long)AmmoTimeRig, AmmoMaterialRig }, rigTypes.Keys);
        Assert.All(rigTypes.Values, value => Assert.Equal(1L, Assert.Single(Assert.IsType<List<object?>>(value))));
        var manufacturing = Assert.IsType<object?[]>(Assert.IsType<Dictionary<long, object?>>(facility["activities"])[1]);
        CheckModifier(manufacturing[0], .85, 1 - .20 * scale);
        CheckModifier(manufacturing[1], .99, 1 - .02 * scale);
        var cost = Assert.Single(Assert.IsType<List<object?>>(manufacturing[2]).OfType<object?[]>(), row => Equals(row[^1], 12L));
        Assert.Equal(new object?[] { .97, null, null, null, 12L }, cost);

        long blueprint = fixture.Item(1130);
        long tritanium = fixture.Item(34, 600);
        long pyerite = fixture.Item(35, 500);
        using (WorldDbContext world = new(fixture.Db.Path))
        {
            foreach (long id in new[] { blueprint, tritanium, pyerite })
            {
                var item = world.Set<OwnedItem>().Find(id)!;
                item.LocationId = structure.Id;
                item.FlagId = (int)InventoryFlag.Hangar;
            }
            world.Add(
                new PilotSkill
                {
                    PilotId = fixture.PilotId,
                    TypeId = (int)IndustrySkill.Industry,
                    Points = 250,
                }
            );
            world.SaveChanges();
        }
        IndustryRequest stale = new(blueprint, 1130, structure.Id, 20, 215, 4896, new Dictionary<int, int> { [34] = 535, [35] = 416 });
        Assert.Throws<InvalidDataException>(() => industry.Install(fixture.PilotId, stale));
        int Required(int units) => (int)Math.Ceiling(Math.Round(units * .99 * (1 - .02 * scale) * 20, 2));
        var installed = industry.Install(
            fixture.PilotId,
            stale with
            {
                QuotedSeconds = Math.Round(4896 * (1 - .20 * scale)),
                QuotedMaterials = new Dictionary<int, int> { [34] = Required(27), [35] = Required(21) },
            }
        );
        Assert.Equal(Math.Round(4896 * (1 - .20 * scale)), installed.Job.DurationSeconds);
        Assert.Contains(installed.Changes, change => change.Item.TypeId == 34 && change.Item.Quantity == 600 - Required(27));
        long revision = industry.FacilityRevision();
        fitting.Remove(fixture.PilotId, structure.Id, timeRig);
        Assert.NotEqual(revision, industry.FacilityRevision());
        Assert.DoesNotContain((long)AmmoTimeRig, Assert.IsType<Dictionary<long, object?>>(Facility()["rigModifiers"]).Keys);
        Assert.Equal(installed.Job.EndTime, industry.Job(fixture.PilotId, installed.Job.Id).EndTime);

        Dictionary<string, object?> Facility()
        {
            var reply = Assert.IsType<PilotCallResult.Success>(
                new IndustryHandler(industry).Call(context, "facilityManager", "GetFacilitiesByID", [new List<object?> { structure.Id }])
            );
            return BlueRead.Fields(Assert.Single(Assert.IsType<List<object?>>(BlueMarshal.Decode(BlueMarshal.Encode(reply.Reply)))));
        }
    }

    [Fact]
    public void ReprocessingAppliesFittedFamilyRigAndLeavesOtherYieldAndScrapmetalRatesDistinct()
    {
        using Fixture fixture = new(liveWorld: true);
        string catalogPath = new WorldDatabase(fixture.Db.Path).CatalogPath;
        PassiveCatalogFixture.LoadMining(catalogPath);
        ReprocessingTests.LoadScrapmetalCatalog(catalogPath);
        using (CatalogDbContext catalog = new(catalogPath, writable: true))
        {
            TestCatalog.SetSystemSecurity(catalog, Fixture.SystemId, 0);
            AddVeldsparMaterials(catalog);
            const string materials = """
                {"materials":[{"materialTypeID":16272,"quantity":69},{"materialTypeID":16273,"quantity":35},
                {"materialTypeID":16274,"quantity":414},{"materialTypeID":16275,"quantity":1}]}
                """;
            catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ({"client/typematerials"},{"16262"},{materials});");
        }
        var structure = fixture.Online(35835);
        StartService(fixture, structure, 35899);
        fixture.Db.Services.GetRequiredService<IStationDocking>().Dock(fixture.PilotId, fixture.ShipId, structure.Id);
        long rig = fixture.Item(46633);
        fixture.Db.Services.GetRequiredService<IPilotStructureFitting>().Fit(fixture.PilotId, structure.Id, [new(rig)]);
        long ore = fixture.Item(1230, 1000);
        long ice = fixture.Item(16262, 1);
        long scrap = fixture.Item(ReprocessingTests.MinerOne);

        var reprocessing = fixture.Db.Services.GetRequiredService<IPilotReprocessing>();
        var quote = reprocessing.Quote(fixture.PilotId, structure.Id, fixture.ShipId, [ore, ice, scrap]);
        Assert.Equal(.51 * 1.12 * 1.02, quote.StationEfficiency, 12);
        Assert.Equal(quote.StationEfficiency, quote.Items.Single(item => item.ItemId == ore).Efficiency, 12);
        Assert.Equal(.51, quote.Items.Single(item => item.ItemId == ice).Efficiency, 12);
        Assert.Equal(.50, quote.Items.Single(item => item.ItemId == scrap).Efficiency, 12);
        Assert.Equal(.51, quote.StationEfficiencyOverrides[16262], 12);
        Assert.Equal(.50, quote.StationEfficiencyOverrides[ReprocessingTests.MinerOne], 12);
    }

    [Fact]
    public async Task NativeFacilityProfileFeesApplyScopedRatesAndSettleReprocessingToTheOwner()
    {
        using Fixture fixture = new(liveWorld: true);
        var services = fixture.Db.Services;
        string catalogPath = new WorldDatabase(fixture.Db.Path).CatalogPath;
        PassiveCatalogFixture.LoadMining(catalogPath);
        using (CatalogDbContext catalog = new(catalogPath, writable: true))
        {
            AddVeldsparMaterials(catalog);
        }
        var structure = fixture.Online(35835);
        StartService(fixture, structure, 35899);
        StartService(fixture, structure, 35878, 1);
        services.GetRequiredService<IStationDocking>().Dock(fixture.PilotId, fixture.ShipId, structure.Id);
        var live = services.GetRequiredService<LiveWorld>();
        using (var world = live.Economy.Begin())
        {
            world.Set<SavedEconomicPolicy>().Single().ChargeServiceCosts = true;
            var price = world.Set<SavedAdjustedPrice>().Find(34) ?? world.Add(new SavedAdjustedPrice { TypeId = 34 }).Entity;
            price.PriceIsk = 100;
            var pilotWallet =
                world.Set<PilotWallet>().Find(fixture.PilotId) ?? world.Add(new PilotWallet { PilotId = fixture.PilotId }).Entity;
            pilotWallet.Cents = 1_000_000;
            world.Commit();
        }
        using CorporationTestClient owner = new(fixture.Db, 1000001);
        var group = services.GetRequiredService<IPilotAccessGroups>().Create(fixture.PilotId, "Producer discount", "");
        long corporation = fixture.CorporationId;
        object?[] manufacture = [(long)UpwellIndustryFeeKind.Manufacturing, 6.25d, 0L];
        object?[] discount = [(long)UpwellIndustryFeeKind.Manufacturing, 1.5d, group.Id];
        object?[] refine = [(long)UpwellIndustryFeeKind.Reprocessing, 4d, 0L];
        var industry = services.GetRequiredService<IPilotIndustry>();
        long beforeFees = industry.FacilityRevision();
        Assert.Same(PilotCallResult.None, Save(manufacture, discount, refine));
        long savedFees = industry.FacilityRevision();
        Assert.NotEqual(beforeFees, savedFees);
        object?[] invalid = [(long)UpwellIndustryFeeKind.Invention, 11d, 0L];
        Assert.IsType<PilotCallResult.Failure>(Save(discount, invalid));
        Assert.Equal(savedFees, industry.FacilityRevision());

        var settings = Assert.IsType<Dictionary<long, object?>>(
            Reply(owner.CallService("structureProfiles", "GetProfileSettings", [corporation]))
        );
        Assert.Equal(2, Assert.IsType<List<object?>>(settings[(long)UpwellIndustryFeeKind.Manufacturing]).Count);
        var facilities = Assert.IsType<List<object?>>(
            Reply(owner.CallService("facilityManager", "GetFacilitiesByID", [new List<object?> { structure.Id }]))
        );
        var facility = BlueRead.Fields(Assert.Single(facilities));
        Assert.Null(facility["tax"]);
        var access = Assert.IsType<Dictionary<long, object?>>(facility["serviceAccess"]);
        Assert.Equal(.015d, access[(long)StructureService.BasicManufacturing]);

        long ore = fixture.Item(1230, 1000);
        var reprocessing = services.GetRequiredService<IPilotReprocessing>();
        var quote = reprocessing.Quote(fixture.PilotId, structure.Id, fixture.ShipId, [ore]);
        Assert.Equal(.04, quote.StationTax);
        var wallet = services.GetRequiredService<ICorporationWallet>();
        long initial = wallet.Balance(fixture.PilotId, CorporationWalletRules.MasterKey);
        long fee = Assert.Single(quote.Items).CostCents;
        Assert.True(fee > 0);
        reprocessing.Reprocess(fixture.PilotId, structure.Id, [ore], fixture.ShipId, null, structure.Id, (int)InventoryFlag.Hangar);
        Assert.Equal(initial + fee, wallet.Balance(fixture.PilotId, CorporationWalletRules.MasterKey));

        await live.FlushAsync();
        using WorldDbContext checkpoint = new(fixture.Db.Path);
        Assert.Equal(3, checkpoint.Set<SavedStructureIndustryFee>().Count());
        Assert.Equal(150, checkpoint.Set<SavedStructureIndustryFee>().Single(row => row.GroupId == group.Id).BasisPoints);
        Assert.Same(PilotCallResult.None, Save(refine));
        Assert.DoesNotContain(
            services.GetRequiredService<IUpwellIndustryFees>().Read(fixture.PilotId, corporation),
            rate => rate.Kind == UpwellIndustryFeeKind.Manufacturing
        );
        await live.FlushAsync();
        Assert.Single(checkpoint.Set<SavedStructureIndustryFee>().AsNoTracking());

        PilotCallResult Save(params object?[][] rows) =>
            owner.CallService("structureProfiles", "SaveProfileSettings", [corporation, rows.Cast<object?>().ToList()]);
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

    private static void AddVeldsparMaterials(CatalogDbContext catalog)
    {
        const string materials = """{"materials":[{"materialTypeID":34,"quantity":400}]}""";
        catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ({"client/typematerials"},{"1230"},{materials});");
    }

    private static void CheckModifier(object? value, double hull, double rig)
    {
        var modifiers = Assert.IsType<List<object?>>(value);
        Assert.Equal(2, modifiers.Count);
        Assert.Equal(new object?[] { hull, null, null, null, 12L }, Assert.IsType<object?[]>(modifiers[0]));
        var fitted = Assert.IsType<object?[]>(modifiers[1]);
        Assert.Equal(rig, Assert.IsType<double>(fitted[0]), 12);
        Assert.Equal(new object?[] { (long)InventoryCategory.Charge, null, null, 11L }, fitted[1..]);
    }

    private static void StartService(Fixture fixture, StructureSnapshot structure, int typeId, int slot = 0)
    {
        long service = fixture.Item(typeId);
        fixture.Structures.FitService(fixture.PilotId, structure.Id, service, StructureRules.FirstServiceSlot + slot);
        fixture.Structures.DepositFuel(fixture.PilotId, structure.Id, fixture.Item(4051, 1200), 1200);
        fixture.Structures.SetServiceOnline(fixture.PilotId, structure.Id, service, true);
    }
}
