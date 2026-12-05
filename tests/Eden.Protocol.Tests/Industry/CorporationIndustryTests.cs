using Eden.Data.World.Economy;
using Eden.Data.World.Inventory;
using Eden.Data.World.Skills;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Economy;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Corporations;
using Eden.Protocol.Industry;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Economy;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Industry.IndustryTests.Fixture;

namespace Eden.Protocol.Tests.Industry;

public sealed class CorporationIndustryTests
{
    private const long Ceo = 90000001;
    private const long Installer = 90000002;
    private const int BlueprintDivision = CorporationStorageRules.FirstFlag;
    private const int MaterialsDivision = BlueprintDivision + 1;
    private const int OutputDivision = BlueprintDivision + 2;
    private const long OtherBlueprint = Fixture.BlueprintId + 4;
    private const long OutputContainer = Fixture.BlueprintId + 20;
    private const int OutputContainerType = 17366;
    private const int Account = CorporationWalletRules.MasterKey + 1;
    private const long Budget = 10_000_000;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeCorporationJobsRequireCurrentRolesAndDeliverToTheSelectedDivisionAfterRestart(bool containerOutput)
    {
        using Fixture f = new();
        int corporation = CorporationAdministrationTests.CreateAndJoin(f.Db);
        var setupWallet = f.Db.Services.GetRequiredService<ICorporationWallet>();
        setupWallet.Transfer(Ceo, new(false, CorporationWalletRules.MasterKey, corporation, CorporationWalletRules.MasterKey, Budget, ""));
        setupWallet.Transfer(Ceo, new(false, CorporationWalletRules.MasterKey, corporation, Account, Budget, ""));
        var offices = f.Db.Services.GetRequiredService<ICorporationStorage>();
        var office = offices.Rent(Ceo, offices.Quote(Ceo));
        long station = f.Pilot.StationId;
        int system = f.Pilot.SystemId;
        ManufacturingCharge charge;
        using (CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath, writable: true))
        {
            string security = "{\"securityStatus\":1.0}";
            catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ({"client/systems"},{system.ToString()},{security})");
            if (containerOutput)
            {
                catalog.Database.ExecuteSqlRaw(
                    """
                    INSERT INTO ItemGroup(Id,Name,CategoryId) VALUES (448,'Audit Log Secure Container',2);
                    INSERT INTO ItemType(Id,Name,GroupId,Capacity) VALUES (17366,'Station Container',448,1000000);
                    INSERT INTO SourceRecord VALUES ('client/types','17366','{{"volume":2000000}}');
                    """
                );
            }
        }
        using (CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath))
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Set<SavedEconomicPolicy>().Single().ChargeServiceCosts = true;
            world.Add(
                new PilotSkill
                {
                    PilotId = Installer,
                    TypeId = (int)IndustrySkill.Industry,
                    Points = 250,
                }
            );
            if (containerOutput)
            {
                world.Add(
                    new OwnedItem
                    {
                        Id = OutputContainer,
                        OwnerId = corporation,
                        LocationId = office.Id,
                        FlagId = OutputDivision,
                        TypeId = OutputContainerType,
                        Quantity = 1,
                        Singleton = true,
                    }
                );
            }
            foreach (var item in world.Set<OwnedItem>().Where(item => item.Id >= Fixture.BlueprintId && item.Id <= Fixture.BlueprintId + 3))
            {
                item.OwnerId = corporation;
                item.LocationId = office.Id;
                item.FlagId = item.Id == Fixture.BlueprintId ? BlueprintDivision : MaterialsDivision;
            }
            world.Add(
                new OwnedItem
                {
                    Id = OtherBlueprint,
                    OwnerId = corporation,
                    LocationId = office.Id,
                    FlagId = OutputDivision,
                    TypeId = 1130,
                    Quantity = 1,
                }
            );
            world.SaveChanges();
            EconomicStore.ReconcileIndustryPrices(world, catalog);
            charge = EconomicStore.Manufacturing(
                world,
                Installer,
                system,
                f.Request().QuotedMaterials,
                f.Clock.GetUtcNow().ToFileTime(),
                1
            );
        }
        Assert.True(charge.TotalCents > 0);
        long jobId;
        using (var services = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true))
        using (var context = Context(services, 1000002, f))
        using (var observer = Context(services, 1000001, f))
        {
            var industry = services.GetRequiredService<IPilotIndustry>();
            var roles = services.GetRequiredService<ICorporationRoles>();
            var wallet = services.GetRequiredService<ICorporationWallet>();
            IndustryHandler handler = new(industry);
            IndustryHandler observing = new(industry);
            observing.Call(observer, "industryManager", "GetJobsByOwner", [(long)corporation, false]);
            Assert.Empty(industry.Blueprints(Installer, station, corporation));
            SetRoles(CorporationRole.CanRentResearchSlot, CorporationRole.HangarCanQuery1);
            var blueprints = Assert.IsType<BlueprintOwnerReply>(
                Assert
                    .IsType<PilotCallResult.Success>(
                        handler.Call(context, "blueprintManager", "GetBlueprintDataByOwner", [(long)corporation, station])
                    )
                    .Reply
            );
            Assert.Equal(Fixture.BlueprintId, Assert.Single(blueprints.Blueprints).Item.Id);
            Assert.IsType<PilotCallResult.Success>(handler.Call(context, "blueprintManager", "GetBlueprintData", [Fixture.BlueprintId]));
            Assert.IsType<PilotCallResult.Failure>(handler.Call(context, "blueprintManager", "GetBlueprintData", [OtherBlueprint]));
            var renterLocation = Assert.Single(industry.Locations(Installer, station, ownerId: corporation));
            Assert.Equal(BlueprintDivision, renterLocation.FlagId);
            Assert.False(renterLocation.CanTake);
            Assert.Empty(industry.Materials(Installer, station, new(office.Id, BlueprintDivision, OwnerId: corporation)));
            var renterQuote = Quote(office.Id, station, corporation, charge, BlueprintDivision, BlueprintDivision);
            var renterDenied = Assert.IsType<PilotCallResult.Failure>(
                handler.Call(context, "industryManager", "InstallJob", [renterQuote])
            );
            Assert.Contains("Factory Manager", renterDenied.Message);
            var factory = CorporationRole.FactoryManager | CorporationRole.AccountCanTake2;
            SetRoles(factory, CorporationRole.NoRole);
            wallet.SelectDivision(Installer, Account);
            Assert.Equal(2, industry.Blueprints(Installer, station, corporation).Count);
            var request = Quote(office.Id, station, corporation, charge, outputId: containerOutput ? OutputContainer : null);
            Assert.IsType<PilotCallResult.Failure>(handler.Call(context, "industryManager", "InstallJob", [request]));
            SetRoles(factory | CorporationRole.CanRentFactorySlot, CorporationRole.NoRole);
            var locations = Assert.IsType<BlueList<IndustryInventoryLocationReply>>(
                Assert
                    .IsType<PilotCallResult.Success>(
                        handler.Call(context, "facilityManager", "GetFacilityLocations", [station, (long)corporation])
                    )
                    .Reply
            );
            Assert.False(Assert.Single(locations.Items, l => l.Location.FlagId == MaterialsDivision).Location.CanTake);
            var hidden = Assert.IsType<object?[]>(handler.CallWire(context, "industryMonitor", "ConnectJob", [request]));
            Assert.Empty(Assert.IsType<Dictionary<long, object?>>(hidden[1]));
            Assert.IsType<PilotCallResult.Failure>(handler.Call(context, "industryManager", "InstallJob", [request]));
            SetRoles(factory | CorporationRole.CanRentFactorySlot, CorporationRole.HangarCanTake2);
            var wrongAccount = new Dictionary<string, object?>(request)
            {
                ["account"] = new object?[] { (long)corporation, (long)CorporationWalletRules.MasterKey },
            };
            Assert.IsType<PilotCallResult.Failure>(handler.Call(context, "industryManager", "InstallJob", [wrongAccount]));
            var monitor = Assert.IsType<object?[]>(handler.CallWire(context, "industryMonitor", "ConnectJob", [request]));
            Assert.Equal(81L, Assert.IsType<Dictionary<long, object?>>(monitor[1])[34]);
            jobId = Assert.IsType<long>(handler.CallWire(context, "industryManager", "InstallJob", [request]));
            var job = Assert.Single(industry.Jobs(Installer, false, corporation));
            Assert.Empty(industry.Jobs(Installer, false));
            Assert.Equal(1, industry.JobCounts(Installer)[IndustryActivity.Manufacturing]);
            Assert.Equal(0, industry.JobCounts(Ceo)[IndustryActivity.Manufacturing]);
            Assert.Equal(Budget - charge.TotalCents, wallet.Balance(Ceo, Account));
            Assert.Equal(
                -charge.TotalCents,
                Assert.Single(wallet.Journal(Ceo, true, Account), row => row.ReferenceId == jobId).AmountCents
            );
            Assert.Equal(Account, Assert.Single(context.Notifications.OfType<CorporationBalanceChanged>()).Key);
            Assert.Equal((long)corporation, job.OwnerId);
            Assert.Equal(Installer, job.PilotId);
            Assert.Equal(BlueprintDivision, job.BlueprintFlagId);
            Assert.Equal(containerOutput ? (int)InventoryFlag.Unlocked : OutputDivision, job.OutputFlagId);
            var notification = Assert.Single(context.Notifications.OfType<IndustryJobChanged>());
            Assert.Equal(
                new object?[] { jobId, (long)corporation, Fixture.BlueprintId, Installer, (int)IndustryJobStatus.Installed, null },
                notification.Arguments
            );
            observing.Advance(observer);
            Assert.Equal(notification.Arguments, Assert.Single(observer.Notifications.OfType<CorporationIndustryJobChanged>()).Arguments);
            Assert.Throws<InvalidDataException>(() => industry.Deliver(Ceo, jobId, system));
            SetRoles(CorporationRole.NoRole, CorporationRole.NoRole);
            Assert.Throws<InvalidDataException>(() => industry.Cancel(Installer, jobId, system));
            Assert.Empty(industry.Jobs(Installer, false, corporation));
            await services.GetRequiredService<LiveWorld>().FlushAsync();

            void SetRoles(CorporationRole global, CorporationRole atHeadquarters) =>
                roles.UpdateMembers(
                    Ceo,
                    [new(Installer, null, null, null, new((long)global, 0, (long)atHeadquarters, 0, 0, 0, 0, 0), null, 0)]
                );
        }

        f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(288));
        using var reopened = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        var corporateIndustry = reopened.GetRequiredService<IPilotIndustry>();
        var completed = corporateIndustry.Deliver(Ceo, jobId, system);
        var output = Assert.Single(completed.Changes, change => change.Item.TypeId == 215).Item;
        Assert.Equal(
            (
                (long)corporation,
                containerOutput ? OutputContainer : office.Id,
                containerOutput ? (int)InventoryFlag.Unlocked : OutputDivision,
                100
            ),
            (output.OwnerId, output.LocationId, output.FlagId, output.Quantity)
        );
        Assert.Equal(Ceo, completed.Job.CompletedBy);
        Assert.Equal(Installer, completed.Job.PilotId);
        var row = Assert.IsType<Dictionary<string, object?>>(
            Assert.IsType<BlueInstance>(new IndustryJobReply(completed.Job).ToBlue()).State
        );
        Assert.Equal((long)corporation, row["ownerID"]);
        Assert.Equal(Ceo, row["completedCharacterID"]);
        Assert.Equal(containerOutput ? OutputContainer : office.Id, row["outputLocationID"]);
        Assert.Equal(OutputDivision, row["outputFlagID"]);
        Assert.Empty(corporateIndustry.Deliver(Ceo, jobId, system).Changes);
        await reopened.GetRequiredService<LiveWorld>().FlushAsync();
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(corporation, saved.Set<OwnedItem>().Find(output.Id)!.OwnerId);
    }

    private static PilotCallContext Context(IServiceProvider services, long account, Fixture f)
    {
        var pilot = services.GetRequiredService<Eden.World.Docking.SqliteWorld>().FindPilot(account)!;
        PilotCallContext context = new(
            account,
            pilot.Account,
            [pilot],
            p => new(f.Db.Store, p, f.Clock, new(), []),
            7,
            SignedSettings.Empty
        );
        context.Select(pilot);
        return context;
    }

    private static Dictionary<string, object?> Quote(
        long office,
        long station,
        int corporation,
        ManufacturingCharge charge,
        int inputFlag = MaterialsDivision,
        int outputFlag = OutputDivision,
        long? outputId = null
    )
    {
        BlueNewObject Location(long id, int flag) =>
            new(
                BlueNewObject.IndustryLocationClass,
                new Dictionary<string, object?>
                {
                    ["itemID"] = id,
                    ["ownerID"] = (long)corporation,
                    ["flagID"] = (long)flag,
                }
            );
        return new()
        {
            ["blueprintID"] = Fixture.BlueprintId,
            ["blueprintTypeID"] = 1130L,
            ["facilityID"] = station,
            ["characterID"] = Installer,
            ["corporationID"] = (long)corporation,
            ["activityID"] = (long)IndustryActivity.Manufacturing,
            ["account"] = new object?[] { (long)corporation, (long)Account },
            ["cost"] = charge.CostCents / 100d,
            ["tax"] = charge.TaxCents / 100d,
            ["time"] = 288d,
            ["runs"] = 1L,
            ["productTypeID"] = null,
            ["inputLocation"] = Location(office, inputFlag),
            ["outputLocation"] = Location(outputId ?? office, outputFlag),
            ["materials"] = new Dictionary<long, object?> { [34] = 27L, [35] = 21L },
        };
    }
}
