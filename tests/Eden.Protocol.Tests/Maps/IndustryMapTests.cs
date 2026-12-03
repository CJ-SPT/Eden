using Eden.Data.World.Economy;
using Eden.Data.World.Industry;
using Eden.Data.World.Market;
using Eden.Gameplay.Industry;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Industry;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.Industry;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Economy;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Maps;

public sealed class IndustryMapTests
{
    private const string Starts = "GetIndustryJobsOverLast24Hours";
    private const string Costs = "GetIndustryCostModifier";

    [Fact]
    public async Task ActivityCostsShareCommittedWorkWithNativeQuotesAndExpireAfterRestart()
    {
        using IndustryTests.Fixture fixture = new();
        var pilot = fixture.Pilot;
        WorldDatabase database = new(fixture.Db.Path);
        const long otherStation = 60003761;
        const int otherSystem = 30000144;
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT INTO Station(Id,TypeId,OwnerId,SolarSystemId,OperationId,OrbitId,X,Y,Z)
                VALUES (60003761,52678,1000035,30000144,14,40009087,1,2,3)
                """
            );
            TestCatalog.SetSystemSecurity(catalog, pilot.SystemId, 0.9);
        }
        using (WorldDbContext saved = new(database.Path))
        {
            saved.Set<SavedEconomicPolicy>().Single().ChargeServiceCosts = true;
            saved.Add(new SavedAdjustedPrice { TypeId = 34, PriceIsk = 100 });
            saved.Add(new SavedAdjustedPrice { TypeId = 35, PriceIsk = 100 });
            var wallet = saved.Set<PilotWallet>().Find(pilot.PilotId) ?? saved.Add(new PilotWallet { PilotId = pilot.PilotId }).Entity;
            wallet.Cents = 1_000_000;
            saved.SaveChanges();
        }
        using (var services = ServerServices.Build(database, fixture.Clock, liveWorld: true))
        {
            using var scope = services.CreateScope();
            var live = services.GetRequiredService<LiveWorld>();
            var map = services.GetRequiredService<IIndustryMap>();
            var handler = scope.ServiceProvider.GetRequiredService<IndustryHandler>();
            var store = services.GetRequiredService<Eden.World.Docking.SqliteWorld>();
            using PilotCallContext context = new(
                1000001,
                pilot.Account,
                [pilot],
                p => new(store, p, fixture.Clock, new(), []),
                42,
                SignedSettings.Empty
            );
            context.Select(pilot);
            Assert.Equal(.01d, NativeIndex(IndustryActivity.Manufacturing));
            long revision = fixture.Store.FacilityRevision();
            using (var aborted = live.Economy.Begin())
            {
                AddJob(aborted, pilot.PilotId, IndustryActivity.Manufacturing, pilot.StationId, fixture.Clock.Now, 100);
            }
            Assert.Equal(revision, fixture.Store.FacilityRevision());
            using (var install = live.Economy.Begin())
            {
                AddJob(install, pilot.PilotId, IndustryActivity.Manufacturing, pilot.StationId, fixture.Clock.Now, 100);
                AddJob(install, pilot.PilotId, IndustryActivity.Manufacturing, otherStation, fixture.Clock.Now, 300);
                AddJob(install, pilot.PilotId, IndustryActivity.Copying, otherStation, fixture.Clock.Now, 100);
                install.Commit();
            }
            Assert.Equal(0.5d, NativeIndex(IndustryActivity.Manufacturing));
            Assert.Equal(0.01d, NativeIndex(IndustryActivity.Copying));
            Assert.Equal(1m, Rate(map, IndustryActivity.Copying, otherSystem));
            handler.Advance(context);
            Assert.Empty(Assert.Single(context.Notifications.OfType<IndustrySystemActivityUpdated>()).Arguments);
            handler.Advance(context);
            Assert.Single(context.Notifications.OfType<IndustrySystemActivityUpdated>());

            var request = fixture.Request();
            var charge = live.Economy.Inspect(world =>
                EconomicStore.Manufacturing(world, pilot.PilotId, pilot.SystemId, request.QuotedMaterials, fixture.Clock.Now)
            );
            // Index component is 0.5 times the full material value, plus the pilot's Alpha adjustment when applicable.
            Assert.Contains(charge.CostCents, new[] { 240_000L, 241_200L });
            using (var metrics = SessionPerformance.Begin("warm industry cost index", _ => { }, force: true)!)
            {
                var indices = map.CostModifiers(IndustryActivity.Manufacturing);
                Assert.Same(indices, map.CostModifiers(IndustryActivity.Manufacturing));
                Assert.Equal(0, metrics.Commands);
                Assert.Equal(0, metrics.Connections);
                Assert.Equal(0, metrics.FittingCalculations);
            }
            var installed = fixture.Store.Install(pilot.PilotId, request with { QuotedCharge = charge });
            Assert.Equal(charge.TotalCents, installed.Job.CostCents);
            Assert.Equal(1_000_000L - charge.TotalCents, installed.BalanceCents);
            await live.FlushAsync();

            double NativeIndex(IndustryActivity activity)
            {
                var result = Assert.IsType<PilotCallResult.Success>(
                    handler.Call(context, "facilityManager", "GetFacility", [(long)pilot.StationId])
                );
                var wire = BlueRead.Fields(BlueMarshal.Decode(BlueMarshal.Encode(result.Reply)));
                var global = BlueRead.Fields(wire["globalModifiers"]);
                return Assert.IsType<double>(Assert.IsType<Dictionary<long, object?>>(global["system"])[(long)activity]);
            }
        }

        fixture.Clock.AdvanceWallTime(TimeSpan.FromDays(28) - TimeSpan.FromMilliseconds(1));
        using var reopened = ServerServices.Build(database, fixture.Clock, liveWorld: true);
        var restored = reopened.GetRequiredService<IIndustryMap>();
        Assert.Equal((decimal)Math.Sqrt(388d / 688), Rate(restored, IndustryActivity.Manufacturing, pilot.SystemId));
        Assert.Empty(restored.JobsStarted(null));
        long beforeExpiry = fixture.Store.FacilityRevision();
        fixture.Clock.AdvanceWallTime(TimeSpan.FromMilliseconds(1));
        Assert.NotEqual(beforeExpiry, fixture.Store.FacilityRevision());
        Assert.Equal(.01m, Rate(restored, IndustryActivity.Manufacturing, pilot.SystemId));
        Assert.Equal(.01m, Rate(restored, IndustryActivity.Copying, otherSystem));
    }

    private static decimal Rate(IIndustryMap map, IndustryActivity activity, int system) =>
        map.CostModifiers(activity).Single(row => row.SystemId == system).Index;

    private static void AddJob(WorldAction world, long pilot, IndustryActivity activity, long facility, long start, long duration = 1) =>
        world.Add(
            new IndustryJob
            {
                PilotId = pilot,
                Activity = activity,
                StationId = facility,
                Runs = 1,
                OutputQuantity = 1,
                StartTime = start,
                EndTime = start + duration * TimeSpan.TicksPerSecond,
                DurationSeconds = duration,
                Status = IndustryJobStatus.Delivered,
            }
        );

    [Fact]
    public async Task InstalledJobCountsOnceAfterCommitAndSurvivesCancellationAndRestartUntilExpiry()
    {
        using IndustryTests.Fixture fixture = new();
        var pilot = fixture.Pilot;
        var request = fixture.Request(runs: 2);
        WorldDatabase database = new(fixture.Db.Path);
        var map = fixture.Db.Services.GetRequiredService<IIndustryMap>();
        using (LiveWorld live = new(database, fixture.Clock))
        {
            using CatalogDbContext catalog = new(database.CatalogPath);
            using (var aborted = live.Economy.Begin(new(pilots: [pilot.PilotId])))
            {
                fixture.Store.InstallManufacturing(aborted, catalog, pilot.PilotId, request);
                Assert.Empty(map.JobsStarted(null));
            }
            Assert.Empty(map.JobsStarted(null));

            var job = fixture.Store.Install(pilot.PilotId, request).Job;
            Assert.Equal(2, job.Runs);
            Assert.Equal(new IndustryMapJobCount(pilot.SystemId, 1), Assert.Single(map.JobsStarted(null)));
            Assert.Empty(map.JobsStarted(IndustryActivity.Copying));
            fixture.Store.Cancel(pilot.PilotId, job.Id, pilot.SystemId);
            using (var metrics = SessionPerformance.Begin("warm industry map", _ => { }, force: true)!)
            {
                var counts = map.JobsStarted(IndustryActivity.Manufacturing);
                Assert.Equal(new IndustryMapJobCount(pilot.SystemId, 1), Assert.Single(counts));
                Assert.Same(counts, map.JobsStarted(IndustryActivity.Manufacturing));
                Assert.Equal(0, metrics.Commands);
                Assert.Equal(0, metrics.Connections);
                Assert.Equal(0, metrics.FittingCalculations);
            }
            await live.FlushAsync();
        }

        fixture.Clock.AdvanceWallTime(TimeSpan.FromDays(1) - TimeSpan.FromMilliseconds(1));
        using var reopened = ServerServices.Build(database, fixture.Clock, liveWorld: true);
        var restored = reopened.GetRequiredService<IIndustryMap>();
        Assert.Equal(new IndustryMapJobCount(pilot.SystemId, 1), Assert.Single(restored.JobsStarted(null)));
        fixture.Clock.AdvanceWallTime(TimeSpan.FromMilliseconds(1));
        Assert.Empty(restored.JobsStarted(null));
        Assert.Empty(restored.JobsStarted(IndustryActivity.Manufacturing));
    }

    [Fact]
    public void NativeIndustryFiltersUseTypedActivitySelectorsAndSavedCostIndices()
    {
        using IndustryTests.Fixture fixture = new();
        var pilot = fixture.Pilot;
        WorldDatabase database = new(fixture.Db.Path);
        const double systemOverride = 0.075;
        const double defaultIndex = 0.04;
        using (WorldDbContext saved = new(database.Path))
        {
            saved.Add(new SavedManufacturingIndex { SystemId = pilot.SystemId, Index = (decimal)systemOverride });
            saved.SaveChanges();
        }
        using var services = ServerServices.Build(database, fixture.Clock, liveWorld: true);
        using var scope = services.CreateScope();
        var live = services.GetRequiredService<LiveWorld>();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var store = services.GetRequiredService<Eden.World.Docking.SqliteWorld>();
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(store, p, fixture.Clock, new(), []),
            42,
            SignedSettings.Empty
        );
        Assert.Same(PilotCallResult.Unsupported, Call(Starts, [null]));
        context.Select(pilot);
        Assert.Empty(Jobs([null]));
        Assert.All(Indices(IndustryActivity.Manufacturing).Values, value => Assert.Equal(0d, value));

        using (var install = live.Economy.Begin(new(pilots: [pilot.PilotId])))
        {
            foreach (var activity in IndustryDefinitions.Activities)
            {
                int count = (int)activity;
                for (int i = 0; i < count; i++)
                {
                    AddJob(install, pilot.PilotId, activity, pilot.StationId, fixture.Clock.Now);
                }
            }
            // One expired start, one future start, and one job without a known-space facility.
            AddJob(install, pilot.PilotId, IndustryActivity.Copying, pilot.StationId, fixture.Clock.Now - TimeSpan.TicksPerDay);
            AddJob(install, pilot.PilotId, IndustryActivity.Copying, pilot.StationId, fixture.Clock.Now + TimeSpan.TicksPerSecond);
            AddJob(install, pilot.PilotId, IndustryActivity.Copying, long.MaxValue, fixture.Clock.Now);
            var policy = install.Set<SavedEconomicPolicy>().Single();
            policy.ChargeServiceCosts = true;
            policy.DefaultManufacturingIndex = (decimal)defaultIndex;
            install.Commit();
        }

        int total = IndustryDefinitions.Activities.Sum(activity => (int)activity);
        AssertJobs(Jobs([null]), total);
        AssertJobs(Jobs([0L]), total);
        foreach (var activity in IndustryDefinitions.Activities)
        {
            AssertJobs(Jobs([(long)activity]), (int)activity);
            var indices = Indices(activity);
            Assert.Equal(systemOverride, indices[pilot.SystemId]);
            Assert.All(indices.Where(system => system.Key != pilot.SystemId), system => Assert.Equal(defaultIndex, system.Value));
            Assert.Contains(indices.Keys, system => system != pilot.SystemId);
        }
        Assert.Equal(systemOverride, fixture.Store.Facility(pilot.PilotId, pilot.StationId).CostIndex);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        AssertJobs(Jobs([(long)IndustryActivity.Copying]), (int)IndustryActivity.Copying + 1);
        AssertJobs(Jobs([null]), total + 1);
        Assert.IsType<PilotCallResult.Failure>(Call(Costs, [null]));
        Assert.IsType<PilotCallResult.Failure>(Call(Costs, [0L]));
        Assert.IsType<PilotCallResult.Failure>(Call(Starts, [6L]));
        Assert.IsType<PilotCallResult.Failure>(Call(Starts, ["1"]));
        Assert.IsType<PilotCallResult.Failure>(Call(Starts, []));
        Assert.IsType<PilotCallResult.Failure>(Call(Starts, [1L, 1L]));
        Assert.IsType<PilotCallResult.Failure>(Call(Costs, [1L], new() { ["unsupported"] = true }));

        PilotCallResult Call(string method, object?[] args, Dictionary<string, object?>? keywords = null) =>
            router.Call(context, "map", method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { }, keywords);

        object? Reply(string method, object?[] args) =>
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(Call(method, args)).Reply));

        Dictionary<long, object?> Indices(IndustryActivity activity) =>
            Assert.IsType<Dictionary<long, object?>>(Reply(Costs, [(long)activity]));

        List<object?> Jobs(object?[] args)
        {
            var rowset = Assert.IsType<BlueInstance>(Reply(Starts, args));
            Assert.Equal("eve.common.script.sys.rowset.Rowset", rowset.Name);
            var fields = BlueRead.Fields(rowset.State);
            Assert.Equal(new[] { "solarSystemID", "noOfJobs" }, Assert.IsType<List<object?>>(fields["header"]).Select(BlueMarshal.Text));
            return Assert.IsType<List<object?>>(fields["lines"]);
        }

        void AssertJobs(List<object?> rows, int count) =>
            Assert.Equal(new object?[] { (long)pilot.SystemId, (long)count }, Assert.IsType<object?[]>(Assert.Single(rows)));
    }
}
