using Eden.Data.World.Exploration;
using Eden.Data.World.Mining;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Exploration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Persistence;
using Eden.World.Catalog;
using Eden.World.Exploration;
using Eden.World.Mining;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Exploration;

public sealed partial class AgencyTests
{
    [Theory]
    [InlineData("item")]
    [InlineData("scan")]
    public void MiningSiteWarpResolvesLocalIceAndRejectsUnknownTargets(string subject)
    {
        using Fixture fixture = new(select: false);
        PassiveCatalogFixture.LoadMining(fixture.Database.CatalogPath);
        int system = AddIceSystem(fixture.Database.CatalogPath);
        var pilot = fixture.Db.Store.FindPilot(1000001)!;
        fixture.Db.Store.SetPosition(pilot.ShipId, SpacePosition.Zero, system);
        fixture.Context.Select(fixture.Db.Store.FindPilot(1000001)!);
        using LiveWorld live = new(fixture.Database, fixture.Clock, _ => { });
        fixture.Context.Flight.Snapshot();

        var sites = fixture.Db.Services.GetRequiredService<ICombatAnomalies>();
        var site = Assert.Single(sites.List(system, fixture.Clock.Now), site => site.Mining == MiningFamily.Ice);
        var directory = Assert.IsType<Dictionary<long, object?>>(fixture.Reply("dungeonInstanceCacheMgr", "GetIceBeltInstances"));
        var fields = Fields(Assert.Single(Assert.IsType<List<object?>>(directory[system])));
        object? target = subject == "item" ? fields["siteID"] : fields["targetID"];
        object missing = subject == "item" ? site.Id + 1 : "EDN-MISSING";
        Dictionary<string, object?> keywords = new() { ["minRange"] = 0L };

        Assert.IsType<PilotCallResult.Failure>(fixture.Call("beyonce", "CmdWarpToStuff", [subject, missing], keywords));
        Assert.Same(PilotCallResult.None, fixture.Call("beyonce", "CmdWarpToStuff", [subject, target], keywords));
    }

    [Fact]
    public void IceDiscoveryKeepsUnknownFieldsSeparateAndTracksDepletionReplacementAndReopen()
    {
        using Fixture f = new();
        PassiveCatalogFixture.LoadMining(f.Database.CatalogPath);
        int system = AddIceSystem(f.Database.CatalogPath);
        var directory = f.Db.Services.GetRequiredService<IAgencyDirectory>();
        var available = directory.Ice(f.Clock.Now);
        Assert.Empty(available.Known);
        Assert.Equal(1, Assert.Single(available.Available, s => s.SystemId == system).Count);
        using (WorldDbContext world = new(f.Db.Path))
        {
            Assert.Empty(world.Set<SavedMiningSite>());
            Assert.Empty(world.Set<WorldCombatAnomaly>());
        }
        MiningSiteStore sites = new(f.Database);
        var site = Assert.Single(sites.Anomalies(system, f.Clock.Now));
        var reply = Assert.IsType<Dictionary<long, object?>>(f.Reply("dungeonInstanceCacheMgr", "GetIceBeltInstances"));
        var fields = Fields(Assert.Single(Assert.IsType<List<object?>>(reply[system])));
        Assert.Equal(site.Id, fields["siteID"]);
        Assert.Equal(site.Id, fields["instanceID"]);
        Assert.Equal(site.TargetId, BlueMarshal.Text(fields["targetID"]));
        Assert.Equal((long)MiningSiteRules.IceArchetype, fields["archetypeID"]);
        Assert.Equal(211L, fields["scanStrengthAttribute"]);
        Assert.Equal((long)site.DungeonId, fields["dungeonID"]);
        Assert.Equal((long)site.NameId, fields["dungeonNameID"]);
        Assert.Equal(new object?[] { site.Position.X, site.Position.Y, site.Position.Z }, Assert.IsType<object?[]>(fields["position"]));
        long due = f.Clock.Now + MiningSiteRules.IceReplacementDelay;
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.Set<SavedMiningSite>().Find(site.Id)!.ReplaceAt = due;
            world.SaveChanges();
        }
        Assert.Empty(directory.Ice(due - 1).Known);
        Assert.Equal(0, Assert.Single(directory.Ice(due - 1).Available, s => s.SystemId == system).Count);
        Assert.Equal(1, Assert.Single(directory.Ice(due).Available, s => s.SystemId == system).Count);
        Assert.Empty(directory.Ice(due).Known);
        // Discovery reports that a replacement is due, without creating it.
        using (WorldDbContext world = new(f.Db.Path))
        {
            Assert.Equal(site.Id, Assert.Single(world.Set<SavedMiningSite>()).Id);
        }
        var replacement = Assert.Single(sites.Anomalies(system, due));
        Assert.NotEqual(site.Id, replacement.Id);
        WorldInitialization.Open(f.Db.Path);
        var reopened = new AgencyDirectory(new(f.Db.Path)).Ice(due);
        Assert.Equal(replacement.Id, Assert.Single(Assert.Single(reopened.Known).Sites).Id);
        Assert.Equal(1, Assert.Single(reopened.Available, s => s.SystemId == system).Count);
        Assert.Empty(f.Context.Notifications);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SignatureCountsIncludeCombatHackingAndGasWithoutLeakingOrRecreatingRetiredSites(bool resident)
    {
        using Fixture f = new();
        int system = CombatAnomalyRules.SystemId;
        long now = f.Clock.Now;
        using (WorldDbContext world = new(f.Db.Path))
        {
            world.AddRange(
                new WorldCombatAnomaly
                {
                    Id = 1,
                    SystemId = system,
                    Slot = 0,
                    IsSignature = true,
                },
                new WorldCombatAnomaly
                {
                    Id = 2,
                    SystemId = system,
                    Slot = 0,
                    IsSignature = true,
                },
                new WorldCombatAnomaly
                {
                    Id = 3,
                    SystemId = system,
                    Slot = 1,
                    IsSignature = true,
                },
                new WorldCombatAnomaly
                {
                    Id = 4,
                    SystemId = system,
                    Slot = 1,
                    IsSignature = true,
                    CompletedAt = now,
                },
                new WorldCombatAnomaly
                {
                    Id = 5,
                    SystemId = system,
                    Slot = 2,
                },
                new SavedExplorationSite
                {
                    Id = 1,
                    SystemId = system,
                    Kind = 0,
                    ExpiresAt = now + 1,
                },
                new SavedExplorationSite
                {
                    Id = 2,
                    SystemId = system,
                    Kind = 1,
                    ExpiresAt = now + 1,
                },
                new SavedExplorationSite
                {
                    Id = 3,
                    SystemId = system,
                    Kind = 1,
                    ExpiresAt = now + 1,
                    ReplaceAt = now + 1,
                },
                new SavedMiningSite
                {
                    Id = 1,
                    SystemId = system,
                    Family = MiningFamily.Gas,
                    ExpiresAt = now + 1,
                },
                new SavedMiningSite
                {
                    Id = 2,
                    SystemId = system,
                    Family = MiningFamily.Ice,
                    ExpiresAt = long.MaxValue,
                }
            );
            world.SaveChanges();
        }
        using var live = resident ? new LiveWorld(new(f.Db.Path), f.Clock, _ => { }) : null;
        if (resident)
        {
            live!.Economy.Inspect(_ => true);
        }
        using (var metrics = SessionPerformance.Begin("Agency signature counts", _ => { }, force: true)!)
        {
            var counts = Assert.IsType<Dictionary<long, object?>>(f.Reply("dungeonInstanceCacheMgr", "GetSignatureInstances"));
            Assert.Equal(3L, Assert.Single(counts).Value);
            Assert.Equal((long)system, Assert.Single(counts).Key);
            if (resident)
            {
                Assert.Equal(0, metrics.Commands);
                Assert.Equal(0, metrics.Connections);
            }
        }
        var directory = f.Db.Services.GetRequiredService<IAgencyDirectory>();
        Assert.Equal(1, Assert.Single(directory.Signatures(now + 1)).Count);
        live?.Dispose();
        WorldTuningTests.Activate(f.Db, s => s with { NpcPopulation = s.NpcPopulation with { Pirates = false } });
        Assert.Equal(1, Assert.Single(directory.Signatures(now)).Count);
        Assert.Empty(directory.Signatures(now + 1));
        WorldInitialization.Open(f.Db.Path);
        Assert.Empty(new AgencyDirectory(new(f.Db.Path)).Signatures(now + 1));
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(5, saved.Set<WorldCombatAnomaly>().Count());
        Assert.Equal(3, saved.Set<SavedExplorationSite>().Count());
        Assert.Equal(2, saved.Set<SavedMiningSite>().Count());
        Assert.Empty(f.Context.Notifications);
    }

    public static TheoryData<string, string> ReadMethods =>
        new()
        {
            { "dungeonInstanceCacheMgr", "GetSignatureInstances" },
            { "dungeonInstanceCacheMgr", "GetIceBeltInstances" },
            { "dungeonInstanceCacheMgr", "GetIceBeltsCount" },
            { "dungeonInstanceCacheMgr", "GetCombatAnomalyInstances" },
            { "dungeonInstanceCacheMgr", "GetCombatAnomaliesCount" },
            { "dungeonInstanceCacheMgr", "GetOreAnomalyInstances" },
            { "dungeonInstanceCacheMgr", "GetOreAnomaliesCount" },
            { "dungeonInstanceCacheMgr", "GetOreAnomaliesCountInRange" },
            { "dungeonInstanceCacheMgr", "GetBulwarkMiningSiteCounts" },
            { "dungeonInstanceCacheMgr", "GetFactionWarfareInstances" },
            { "dungeonInstanceCacheMgr", "GetFactionWarfareBattlefieldInstances" },
            { "dungeonInstanceCacheMgr", "GetHomefrontSiteInstances" },
            { "dungeonInstanceCacheMgr", "GetPirateInsurgencyInstances" },
            { "dungeonInstanceCacheMgr", "GetPirateInsurgencyIceHeistInstances" },
            { "dungeonInstanceCacheMgr", "GetTriglavianSiteInstances" },
            { "custom_agency_provider", "get_content_data" },
            { "map", "GetIncursionGlobalReport" },
            { "map", "GetSystemsInIncursions" },
            { "dynamicResourceCacheMgr", "GetESSAgencyData" },
            { "dynamicResourceCacheMgr", "GetDynamicResourceSettings" },
            { "dynamicResourceCacheMgr", "GetDBSMapData" },
        };

    [Theory]
    [MemberData(nameof(ReadMethods))]
    public void ProvidersRequireSelectionRejectForgedFiltersAndPreserveNativeCollections(string service, string method)
    {
        using Fixture f = new(select: false);
        Assert.Same(PilotCallResult.Unsupported, f.Call(service, method));
        f.Context.Select(f.Db.Store.FindPilot(1000001)!);
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, method, [90000002L]));
        Assert.IsType<PilotCallResult.Failure>(f.Call(service, method, keywords: new() { ["characterID"] = 90000002L }));
        object? reply = f.Reply(service, method, new() { ["machoVersion"] = 1L });
        if (method == "GetDynamicResourceSettings")
        {
            var settings = Assert.IsType<Dictionary<string, object?>>(reply);
            // ESSFiltersCont uses these as percent-edit bounds even with no banks.
            double minimum = Assert.IsType<double>(settings["minOutput"]);
            double maximum = Assert.IsType<double>(settings["maxOutput"]);
            Assert.True(minimum < maximum);
            Assert.Equal(0.5d, minimum);
            Assert.Equal(2d, maximum);
            Assert.Equal(86400L, settings["timeIntervalSeconds"]);
            Assert.Equal(9900L, settings["autopaymentIntervalSeconds"]);
            Assert.Equal(360L, settings["bufferTimeSeconds"]);
            Assert.Equal(60L, settings["reservePulseIntervalSeconds"]);
            Assert.Equal(0.4, settings["bountiesCut"]);
            Assert.Equal(0.975, settings["mainBankPayRatio"]);
            Assert.Equal(15000000L, settings["reserveBankMaxPayout"]);
            Assert.Equal(3L, settings["reserveBankTimeAccessFactor"]);
        }
        else if (method is "get_content_data" or "GetIncursionGlobalReport")
        {
            Assert.Empty(Assert.IsType<List<object?>>(reply));
        }
        else if (method == "GetSystemsInIncursions")
        {
            var fields = Fields(reply);
            Assert.Equal(
                new[] { "locationID", "sceneType", "templateNameID" },
                Assert.IsType<List<object?>>(fields["header"]).Select(BlueMarshal.Text)
            );
            Assert.Empty(Assert.IsType<List<object?>>(fields["lines"]));
        }
        else
        {
            Assert.Empty(Assert.IsType<Dictionary<string, object?>>(reply));
        }
        Assert.Same(PilotCallResult.Unsupported, f.Call(service, "UnknownAgencyMethod"));
        Assert.Empty(f.Context.Notifications);
        using WorldDbContext world = new(f.Db.Path);
        Assert.Empty(world.Set<SavedMiningSite>());
        Assert.Empty(world.Set<SavedExplorationSite>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ActiveIncursionUsesNativeAgencyMapAndPendingLoyaltyShapes(bool hasFinalEncounter)
    {
        using Fixture fixture = new(select: false);
        const long taleId = 5_000_000_000;
        const long otherTaleId = 6_000_000_000;
        const int staging = 30000001;
        const int vanguard = 30000002;
        const int assault = 30000003;
        const int headquarters = 30000004;
        var focus = new IncursionFocus(
            taleId,
            staging,
            20000001,
            fixture.Clock.Now - TimeSpan.TicksPerMinute,
            fixture.Clock.Now + TimeSpan.TicksPerHour,
            0.75,
            [
                new(staging, IncursionScene.Staging),
                new(vanguard, IncursionScene.Vanguard),
                new(assault, IncursionScene.Assault),
                new(headquarters, IncursionScene.Headquarters),
            ],
            hasFinalEncounter
        );
        var other = focus with
        {
            TaleId = otherTaleId,
            StagingSystemId = 30000005,
            ConstellationId = 20000002,
            Systems = [new(30000005, IncursionScene.Staging)],
        };
        var pilot = fixture.Db.Store.FindPilot(1000001)!;
        PilotCallRouter router = new([], [new IncursionHandler(new IncursionDirectory([focus, other], pilot.PilotId), fixture.Clock)]);
        PilotCallResult Call(string service, string method, object?[] args, Dictionary<string, object?>? keywords = null) =>
            router.Call(fixture.Context, service, method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { }, keywords);
        static object? Reply(PilotCallResult result) =>
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

        Assert.Same(PilotCallResult.Unsupported, Call("map", "GetIncursionGlobalReport", []));
        fixture.Context.Select(pilot);
        Assert.IsType<PilotCallResult.Failure>(Call("map", "GetSystemsInIncursions", [staging]));
        Assert.IsType<PilotCallResult.Failure>(Call("rewardMgr", "GetDelayedRewardsByGroupIDs", [new List<object?> { taleId }]));

        var report = Assert.IsType<List<object?>>(Reply(Call("map", "GetIncursionGlobalReport", [], new() { ["machoVersion"] = 1L })));
        Assert.Equal(new[] { taleId, otherTaleId }, report.Select(row => Assert.IsType<long>(Fields(row)["taleID"])));
        var nativeReport = Assert.IsType<BlueInstance>(report[0]);
        Assert.Equal("util.KeyVal", nativeReport.Name);
        var fields = Fields(nativeReport);
        Assert.Equal(taleId, fields["taleID"]);
        Assert.Equal(taleId, fields["rewardGroupID"]);
        Assert.Equal((long)staging, fields["stagingSolarSystemID"]);
        Assert.Equal(500019L, fields["aggressorFactionID"]);
        Assert.Equal(2L, fields["templateClassID"]);
        Assert.Equal(2L, fields["state"]);
        Assert.Equal(hasFinalEncounter, fields["hasFinalEncounter"]);
        Assert.Equal(0.25, fields["influence"]);
        Assert.Equal(focus.LastUpdated, fields["lastUpdated"]);
        Assert.Equal(0L, fields["graceTime"]);
        Assert.Equal(0d, fields["decayRate"]);
        Assert.Equal(4, Assert.IsType<List<object?>>(fields["effects"]).Count);
        Assert.Equal(
            new object?[] { (long)staging, (long)vanguard, (long)assault, (long)headquarters },
            Assert.IsType<List<object?>>(fields["incursedSystems"])
        );

        var systemRowset = Assert.IsType<BlueInstance>(Reply(Call("map", "GetSystemsInIncursions", [])));
        Assert.Equal("eve.common.script.sys.rowset.Rowset", systemRowset.Name);
        var systems = Fields(systemRowset);
        Assert.Equal(
            new[] { "locationID", "sceneType", "templateNameID" },
            Assert.IsType<List<object?>>(systems["header"]).Select(BlueMarshal.Text)
        );
        Assert.Equal(new BlueGlobal("util.Row"), systems["RowClass"]);
        Assert.Collection(
            Assert.IsType<List<object?>>(systems["lines"]),
            row => Assert.Equal(new object?[] { (long)staging, 4L, fields["templateNameID"] }, Assert.IsType<object?[]>(row)),
            row => Assert.Equal(new object?[] { (long)vanguard, 3L, fields["templateNameID"] }, Assert.IsType<object?[]>(row)),
            row => Assert.Equal(new object?[] { (long)assault, 2L, fields["templateNameID"] }, Assert.IsType<object?[]>(row)),
            row => Assert.Equal(new object?[] { (long)headquarters, 1L, fields["templateNameID"] }, Assert.IsType<object?[]>(row)),
            row => Assert.Equal(new object?[] { (long)other.StagingSystemId, 4L, fields["templateNameID"] }, Assert.IsType<object?[]>(row))
        );

        var rewards = Assert.IsType<Dictionary<long, object?>>(
            Reply(Call("rewardMgr", "GetDelayedRewardsByGroupIDs", [new object?[] { 123L, taleId, otherTaleId }]))
        );
        Assert.Equal(new[] { taleId, otherTaleId }, rewards.Keys);
        var loyalty = Fields(Assert.Single(Assert.IsType<List<object?>>(rewards[taleId])));
        Assert.Equal(1L, loyalty["rewardTypeID"]);
        Assert.Equal(1400L, loyalty["rewardQuantity"]);
        Assert.Equal(1401L, Fields(Assert.Single(Assert.IsType<List<object?>>(rewards[otherTaleId])))["rewardQuantity"]);
        Assert.Empty(
            Assert.IsType<Dictionary<string, object?>>(Reply(Call("rewardMgr", "GetDelayedRewardsByGroupIDs", [new object?[] { 123L }])))
        );
    }

    [Fact]
    public void IncursionAgencyInvalidatesForCommittedUnlockAndRetirementOnce()
    {
        using Fixture fixture = new();
        const long taleId = 8510;
        const int staging = 30000001;
        var focus = new IncursionFocus(
            taleId,
            staging,
            20000001,
            fixture.Clock.Now,
            fixture.Clock.Now + TimeSpan.TicksPerHour,
            0.125,
            [new(staging, IncursionScene.Staging)]
        );
        IncursionAgencyUpdate initial = new(taleId, focus.LastUpdated, focus.Influence, HasFinalEncounter: false, IsActive: true);
        var other = initial with { TaleId = taleId + 2 };
        var directory = new IncursionDirectory([focus], fixture.Context.Pilot.PilotId) { AgencyUpdates = [initial, other] };
        IncursionAgencyMonitor monitor = new(directory, fixture.Clock);
        IncursionHandler handler = new(directory, fixture.Clock, monitor);
        void Advance() => monitor.Publish(fixture.Context, monitor.Sample(fixture.Context));

        Advance();
        Assert.Empty(fixture.Context.Notifications);
        Assert.IsType<PilotCallResult.Success>(handler.Call(fixture.Context, "map", "GetIncursionGlobalReport", []));
        Advance();
        Assert.Empty(fixture.Context.Notifications);

        var unlocked = initial with { LastUpdated = focus.LastUpdated + 1, Influence = 0, HasFinalEncounter = true };
        directory.AgencyUpdates = [unlocked, other];
        Advance();
        Advance();
        var update = Assert.Single(fixture.Context.Notifications);
        Assert.Equal("OnInfluenceUpdate", update.Name);
        var args = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(update.Arguments)));
        Assert.Equal(taleId, args[0]);
        var state = Fields(args[1]);
        Assert.Equal(1d, state["influence"]);
        Assert.Equal(focus.LastUpdated + 1, state["lastUpdated"]);

        fixture.Context.Notifications.Clear();
        var retired = unlocked with { LastUpdated = focus.EndsAt, IsActive = false, HasFinalEncounter = false };
        directory.AgencyUpdates = [other, retired];
        fixture.Clock.AdvanceWallTime(TimeSpan.FromHours(1));
        Advance();
        Assert.Equal(taleId, Assert.Single(fixture.Context.Notifications).Arguments[0]);
        fixture.Context.Notifications.Clear();
        Assert.IsType<PilotCallResult.Success>(handler.Call(fixture.Context, "map", "GetIncursionGlobalReport", []));
        Advance();
        Assert.Empty(fixture.Context.Notifications);

        directory.AgencyUpdates = [other, retired, initial with { TaleId = taleId + 1 }];
        Advance();
        Assert.Equal(taleId + 1, Assert.Single(fixture.Context.Notifications).Arguments[0]);

        monitor.Reset();
        Assert.False(monitor.IsMonitoring);
    }

    [Theory]
    [InlineData(IncursionScene.Staging, 2)]
    [InlineData(IncursionScene.Headquarters, 4)]
    public void IncursionHudTracksLocalSceneAndExpiresBeforeMaintenance(IncursionScene scene, int effectCount)
    {
        using Fixture fixture = new();
        const long taleId = 8510;
        int systemId = fixture.Context.Pilot.SystemId;
        IncursionAgencyUpdate update = new(
            taleId,
            fixture.Clock.Now,
            0.75,
            HasFinalEncounter: false,
            IsActive: true,
            [new(systemId, scene)],
            fixture.Clock.Now + TimeSpan.TicksPerMinute
        );
        var unrelated = update with { TaleId = taleId + 1, Systems = [new(30000008, IncursionScene.Assault)] };
        var directory = new IncursionDirectory([], fixture.Context.Pilot.PilotId) { AgencyUpdates = [unrelated, update] };
        IncursionAgencyMonitor monitor = new(directory, fixture.Clock);
        void Advance() => monitor.Publish(fixture.Context, monitor.Sample(fixture.Context));

        Advance();
        Advance();
        var entry = Assert.Single(fixture.Context.Notifications);
        Assert.Equal("OnTaleData", entry.Name);
        var args = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(entry.Arguments)));
        Assert.Equal((long)systemId, args[0]);
        var tales = Assert.IsType<Dictionary<long, object?>>(args[1]);
        Assert.Equal(taleId, Assert.Single(tales).Key);
        var tale = Fields(tales[taleId]);
        Assert.Equal(2L, tale["templateClassID"]);
        Assert.Equal((long)scene, tale["severity"]);
        Assert.Equal(new object?[] { (long)systemId }, Assert.IsType<List<object?>>(tale["incursedSystems"]));
        Assert.Equal(0.25, Fields(tale["influenceData"])["influence"]);
        var effects = Assert.IsType<List<object?>>(tale["effects"]);
        Assert.Equal(effectCount, effects.Count);
        Assert.Equal("UI/Incursion/HUD/SystemEffectCynoHint", BlueMarshal.Text(BlueRead.Fields(effects[0])["hint"]));
        Assert.Equal(effectCount - 2, effects.Count(effect => Equals(true, BlueRead.Fields(effect)["isScalable"])));

        fixture.Context.Notifications.Clear();
        var progressed = update with { LastUpdated = update.LastUpdated + 1, Influence = 0.125 };
        directory.AgencyUpdates = [unrelated with { Influence = 0 }, progressed];
        Advance();
        Assert.Equal("OnInfluenceUpdate", Assert.Single(fixture.Context.Notifications).Name);

        fixture.Context.Notifications.Clear();
        IncursionScene otherScene = scene == IncursionScene.Staging ? IncursionScene.Assault : IncursionScene.Staging;
        directory.AgencyUpdates = [unrelated, progressed with { Systems = [new(systemId, otherScene)] }];
        Advance();
        Assert.Equal(new[] { "OnTaleRemove", "OnTaleData" }, fixture.Context.Notifications.Select(notification => notification.Name));

        fixture.Context.Notifications.Clear();
        fixture.Clock.AdvanceWallTime(TimeSpan.FromMinutes(1));
        Advance();
        Advance();
        var removal = Assert.Single(fixture.Context.Notifications);
        Assert.Equal("OnTaleRemove", removal.Name);
        Assert.Equal(
            new object?[] { taleId, 2L, null },
            Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(removal.Arguments)))
        );
    }

    private sealed class IncursionDirectory(IReadOnlyList<IncursionFocus> focuses, long ownerId) : IIncursionDirectory
    {
        public IReadOnlyList<IncursionAgencyUpdate> AgencyUpdates { get; set; } = [];

        public IReadOnlyList<IncursionFocus> Read(long now) => focuses.Where(focus => now < focus.EndsAt).ToArray();

        public IReadOnlyList<IncursionPendingLoyalty> PendingLoyalties(long pilotId, long now) =>
            pilotId == ownerId ? Read(now).Select((focus, index) => new IncursionPendingLoyalty(focus.TaleId, 1400 + index)).ToArray() : [];
    }

    private static int AddIceSystem(string path)
    {
        int system = MiningSiteCatalog.Sites.Single(s => s.DungeonId == 5497).Systems![0];
        using CatalogDbContext catalog = new(path, writable: true);
        catalog.Add(
            new Eden.Data.Catalog.SolarSystem
            {
                Id = system,
                Name = "Agency ice system",
                ConstellationId = catalog.Set<Eden.Data.Catalog.Constellation>().First().Id,
            }
        );
        var anchor = catalog.Set<Eden.Data.Catalog.Celestial>().AsNoTracking().First();
        anchor.Id = system + 20000000;
        anchor.SolarSystemId = system;
        catalog.Add(anchor);
        catalog.SaveChanges();
        return system;
    }

    private static Dictionary<string, object?> Fields(object? value) => BlueRead.Fields(Assert.IsType<BlueInstance>(value).State);

    private sealed class Fixture : IDisposable
    {
        internal TestClock Clock { get; } = new();
        internal TestWorld Db { get; }
        internal WorldDatabase Database { get; }
        internal PilotCallContext Context { get; }
        private readonly IServiceScope _scope;

        internal Fixture(bool select = true)
        {
            Db = new(clock: Clock);
            Database = Db.Services.GetRequiredService<WorldDatabase>();
            _scope = Db.Services.CreateScope();
            var pilot = Db.Store.FindPilot(1000001)!;
            Context = new(1000001, pilot.Account, [pilot], p => new(Db.Store, p, Clock, new(), Db.Objects), 42, SignedSettings.Empty);
            if (select)
            {
                Context.Select(pilot);
            }
        }

        internal PilotCallResult Call(
            string service,
            string method,
            object?[]? args = null,
            Dictionary<string, object?>? keywords = null
        ) =>
            _scope
                .ServiceProvider.GetRequiredService<PilotCallRouter>()
                .Call(Context, service, method, BlueMarshal.Decode(BlueMarshal.Encode(args ?? [])), _ => { }, keywords);

        internal object? Reply(string service, string method, Dictionary<string, object?>? keywords = null) =>
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(Call(service, method, keywords: keywords)).Reply));

        public void Dispose()
        {
            Context.Dispose();
            _scope.Dispose();
            Db.Dispose();
        }
    }
}
