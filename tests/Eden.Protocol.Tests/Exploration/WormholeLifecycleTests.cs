using Eden.Data.World.Exploration;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Exploration;
using Eden.Protocol.Flight;
using Eden.Protocol.Serialization;
using Eden.World.Catalog;
using Eden.World.Exploration;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed class WormholeLifecycleTests
{
    private const int Known = 30002813;
    private const int Remote = 31000356;

    [Fact]
    public async Task DormantWormholeSignaturesRemainReadableDuringUnrelatedWorldWork()
    {
        using Fixture f = new();
        WormholeTravelTests.AddRoute(f);
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var travel = f.Db.Services.GetRequiredService<IWormholeTravel>();
        var source = travel.Signatures(Known);
        Assert.Single(source);
        Assert.Empty(travel.Signatures(Remote));
        using ManualResetEventSlim acquired = new();
        using ManualResetEventSlim release = new();
        var holder = Task.Run(() =>
        {
            using var owner = live.EnterShared("unrelated world work");
            acquired.Set();
            Assert.True(release.Wait(TimeSpan.FromSeconds(15)));
        });
        try
        {
            Assert.True(acquired.Wait(TimeSpan.FromSeconds(15)));
            await Task.Run(() =>
                {
                    using var metrics = SessionPerformance.Begin("warm wormhole signatures", _ => { }, force: true)!;
                    Assert.Same(source, travel.Signatures(Known));
                    Assert.Empty(travel.Signatures(Remote));
                    Assert.Equal(0, metrics.Commands);
                    Assert.Equal(0, metrics.Connections);
                    Assert.Equal(0, metrics.FittingCalculations);
                })
                .WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            release.Set();
            await holder;
        }
    }

    [Fact]
    public void OversizedShipRejectionPreservesMassPositionAndPolarization()
    {
        using Fixture f = new();
        WormholeTravelTests.AddRoute(f);
        long ship = f.ShipId;
        using (CatalogDbContext catalog = new(f.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw("UPDATE TypeAttribute SET Value=1 WHERE ItemTypeId=30583 AND AttributeId=1385");
        }
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var travel = f.Db.Services.GetRequiredService<IWormholeTravel>();
        var source = Assert.Single(Assert.Single(travel.Signatures(Known)).Objects);
        f.Db.Store.SetPosition(ship, source.Position, Known);
        double remaining = live.Economy.Inspect(w => Assert.Single(w.Set<SavedWormholeConnection>()).RemainingMass);
        Assert.Throws<InvalidDataException>(() => travel.Prepare(f.PilotId, ship, source.Id));
        Assert.Throws<InvalidDataException>(() => travel.Transfer(f.PilotId, ship, source.Id, source.Id + 1));
        Assert.Equal(remaining, live.Economy.Inspect(w => Assert.Single(w.Set<SavedWormholeConnection>()).RemainingMass));
        Assert.Null(travel.Polarization(f.PilotId, Known, source.Id));
        Assert.Equal(Known, f.Db.Store.FindPilot(1000001)!.SystemId);
    }

    [Fact]
    public void CatalogUsesMappedStaticsAndKnownSpaceWanderers()
    {
        using Fixture f = new();
        WormholeTravelTests.AddRoute(f);
        (int System, int Class, int[] Types)[] mapped =
        [
            (31000007, 1, [30668]),
            (31001001, 3, [30687]),
            (31001494, 4, [30689, 30692]),
            (31001939, 5, [30698]),
            (31002403, 6, [30710]),
            (31002505, 1, [30666, 30668]),
            (31002584, 13, [34134, 34137, 34140]),
        ];
        using (CatalogDbContext catalog = new(f.CatalogPath, writable: true))
        {
            foreach (var (system, @class, _) in mapped)
            {
                AddSystem(catalog, system, @class);
            }
            AddSystem(catalog, 30000067, 7);
            AddSystem(catalog, 30000194, 9);
            (int Type, int Target)[] types =
            [
                (30666, 7),
                (30668, 9),
                (30687, 8),
                (30689, 1),
                (30692, 4),
                (30698, 1),
                (30710, 4),
                (34134, 1),
                (34137, 4),
                (34140, 9),
            ];
            AddSystem(catalog, 31001495, 4);
            foreach (var (type, target) in types)
            {
                AddType(catalog, type, target, type >= 34134 ? 5_000_000 : 375_000_000);
            }
        }
        using CatalogDbContext source = new(f.CatalogPath);
        List<string> queries = [];
        WormholeAuthority authority;
        using (SessionPerformance.Begin("cold wormhole catalog", _ => { }, force: true, command: queries.Add))
        {
            authority = WormholeCatalog.Read(source);
        }
        Assert.Single(queries, sql => sql.Contains("\"Celestial\"", StringComparison.Ordinal));
        Assert.Equal(2604, WormholeCatalog.Routes.Statics.Count);
        Assert.Equal(3805, WormholeCatalog.Routes.Statics.Values.Sum(types => types.Length));
        Assert.Equal(1022, WormholeCatalog.Routes.Observatories.Length);
        foreach (var (system, _, types) in mapped)
        {
            Assert.Equal(new SpacePosition(1, 2, 3), authority.Systems[system].Anchor);
            Assert.Equal(types, authority.Slots[system].Select(s => s.Type));
        }
        Assert.Equal(30583, Assert.Single(authority.Slots[Known]).Type);
    }

    [Fact]
    public void SpecialWormholesUseNativeDestinationsPresentationAndTransitMass()
    {
        const int Observatory = 30000005;
        const int HighSec = 30000067;
        const int NullSec = 30000194;
        const int Thera = 31000005;
        const int FrigateShattered = 31002584;
        const int Sentinel = 31000001;
        using Fixture f = new();
        WormholeTravelTests.AddRoute(f);
        using (CatalogDbContext catalog = new(f.CatalogPath, writable: true))
        {
            AddSystem(catalog, Observatory, 8);
            AddSystem(catalog, HighSec, 7);
            AddSystem(catalog, NullSec, 9);
            AddSystem(catalog, Thera, 12);
            AddSystem(catalog, FrigateShattered, 13);
            AddSystem(catalog, Sentinel, 14);
            AddType(catalog, 34338, 12, 62_000_000);
            AddType(catalog, 34368, 7, 62_000_000);
            AddType(catalog, 34369, 8);
            AddType(catalog, 34370, 9);
            AddType(catalog, 34439, 13, 5_000_000);
            AddType(catalog, 34140, 9, 5_000_000);
            AddType(catalog, 35650, 14);
            AddType(catalog, 30672, 2);
            const string Region = """{"nebulaID":11806}""";
            catalog.Database.ExecuteSql($"INSERT INTO SourceRecord VALUES ('client/regions','10000002',{Region})");
        }
        using LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { });
        var travel = f.Db.Services.GetRequiredService<IWormholeTravel>();
        var thera = travel.Signatures(Thera);
        Assert.Equal(8, thera.Count);
        Assert.Equal([7, 7, 8, 8, 8, 9, 9, 9], thera.Select(s => Assert.Single(s.Objects).Wormhole!.DestinationClass));
        Assert.Equal(Thera, Entrance(HighSec, 34338).Wormhole!.DestinationSystem);
        Assert.Equal(NullSec, Entrance(FrigateShattered, 34140).Wormhole!.DestinationSystem);

        var frigateEntrance = Entrance(NullSec, 34439);
        Assert.Equal(5_000_000, frigateEntrance.Wormhole!.MaximumShipMass);
        Assert.Equal(11806, frigateEntrance.Wormhole.NebulaId);
        f.Db.Store.SetPosition(f.ShipId, frigateEntrance.Position, NullSec);
        var frigateJump = travel.Prepare(f.PilotId, f.ShipId, frigateEntrance.Id);
        Assert.Equal(FrigateShattered, travel.Transfer(f.PilotId, f.ShipId, frigateEntrance.Id, frigateJump.Exit.Id).SystemId);
        Assert.Equal(WormholeRules.ExitType, Entrance(FrigateShattered, WormholeRules.ExitType).TypeId);

        var unidentified = Assert.Single(travel.Signatures(Observatory), site => Assert.Single(site.Objects).TypeId == 35650);
        var partial = Assert.IsType<Dictionary<string, object?>>(
            ProbeScanningWire.Result(new(unidentified, .5, unidentified.Position, 0)).State
        );
        Assert.Null(partial["dungeonNameID"]);
        var resolved = Assert.IsType<Dictionary<string, object?>>(
            ProbeScanningWire.Result(new(unidentified, 1, unidentified.Position, 0)).State
        );
        Assert.Equal(298934, resolved["dungeonNameID"]);
        Assert.Equal(5643, resolved["dungeonID"]);
        Assert.Equal(38, resolved["archetypeID"]);
        Assert.Equal(1, resolved["difficulty"]);
        var entrance = Assert.Single(unidentified.Objects);
        Assert.Equal(new SpacePosition(-71965.53125, -21114.9375, 1178.65771484375), unidentified.Position - entrance.Position);
        Assert.True(unidentified.Position.Y < entrance.Position.Y);
        f.Db.Store.SetPosition(f.ShipId, unidentified.Position, Observatory);
        Assert.Throws<InvalidDataException>(() => travel.Prepare(f.PilotId, f.ShipId, entrance.Id));
        f.Db.Store.SetPosition(f.ShipId, entrance.Position, Observatory);
        var jump = travel.Prepare(f.PilotId, f.ShipId, entrance.Id);
        Assert.Equal(Sentinel, travel.Transfer(f.PilotId, f.ShipId, entrance.Id, jump.Exit.Id).SystemId);
        var standard = Entrance(Sentinel, 30672);
        Assert.Equal(Remote, standard.Wormhole!.DestinationSystem);
        Assert.Null(standard.Wormhole.WarpIn);
        var reverse = Assert.Single(travel.Signatures(Sentinel), site => site.Id == jump.Exit.Id);
        var exit = Assert.Single(reverse.Objects);
        Assert.Equal(Observatory, exit.Wormhole!.DestinationSystem);
        Assert.Equal(WormholeRules.ExitType, exit.TypeId);
        Assert.Equal(308313, reverse.NameId);
        Assert.Equal(5681, reverse.DungeonId);
        Assert.Equal(0, reverse.Difficulty);
        Assert.Equal(new SpacePosition(-79851.90625, -36910.453125, -520.763671875), reverse.Position - exit.Position);
        Assert.True(reverse.Position.Y < exit.Position.Y);

        StaticSpaceObject Entrance(int system, int type) =>
            Assert.Single(travel.Signatures(system).Select(s => Assert.Single(s.Objects)), body => body.TypeId == type);
    }

    private static void AddSystem(CatalogDbContext catalog, int system, int @class)
    {
        string key = system.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string data = System.Text.Json.JsonSerializer.Serialize(new { wormholeClassID = @class });
        long celestial = system * 100L;
        catalog.Database.ExecuteSql($"INSERT INTO SolarSystem VALUES ({system},'Test system',20000020)");
        catalog.Database.ExecuteSql($"INSERT INTO SourceRecord VALUES ('client/systems',{key},{data})");
        catalog.Database.ExecuteSql(
            $"""
            INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,Radius,X,Y,Z)
            VALUES ({celestial + 1},{system},52673,8,2000,0,0,0),({celestial},{system},52673,8,2000,1,2,3)
            """
        );
    }

    private static void AddType(CatalogDbContext catalog, int type, int target, long jumpMass = 375_000_000)
    {
        catalog.Database.ExecuteSql($"INSERT INTO ItemType(Id,Name,GroupId,Radius) VALUES ({type},'Test wormhole',988,3000)");
        catalog.Database.ExecuteSql(
            $"""
            INSERT INTO TypeAttribute VALUES ({type},1381,{target}),({type},1382,960),
                ({type},1383,750000000),({type},1384,0),({type},1385,{jumpMass})
            """
        );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExistingStaticMigratesToTheMappedTypeAtItsLifecycleBoundary(bool activated)
    {
        using Fixture f = new();
        WormholeTravelTests.AddRoute(f);
        using (CatalogDbContext catalog = new(f.CatalogPath, writable: true))
        {
            AddType(catalog, 30677, 8);
            AddType(catalog, 30678, 8);
        }
        long endpoint;
        long expiry = f.Clock.Now + TimeSpan.TicksPerHour;
        using (LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }))
        {
            using (var action = live.Economy.Begin())
            {
                long sequence = action.Next("WorldWormholeEndpoint", minimum: 3);
                endpoint = WormholeRules.FirstEndpointId + 2 * (sequence - 1);
                action.Add(
                    new SavedWormholeConnection
                    {
                        Id = Remote * 10L,
                        SourceSystem = Remote,
                        DestinationSystem = Known,
                        TypeId = 30678,
                        EndpointId = endpoint,
                        ActivatedAt = activated ? f.Clock.Now : 0,
                        ExpiresAt = activated ? expiry : 0,
                        ExitVisible = activated,
                        RemainingMass = 600_000_000,
                        TotalMass = 750_000_000,
                        MassUpdatedAt = f.Clock.Now,
                    }
                );
                action.Commit();
            }
            await live.FlushAsync();
        }
        using LiveWorld restarted = new(new(f.Db.Path), f.Clock, _ => { });
        var travel = f.Db.Services.GetRequiredService<IWormholeTravel>();
        var original = Assert.Single(travel.Signatures(Remote));
        if (activated)
        {
            Assert.Equal(endpoint, original.Id);
            Assert.Equal(30678, Assert.Single(original.Objects).TypeId);
            Assert.Contains(travel.Signatures(Known), s => s.Id == endpoint + 1);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(expiry - f.Clock.Now));
            Assert.Empty(travel.Signatures(Remote));
            f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(WormholeRules.ReplacementSeconds));
        }
        var replacement = Assert.Single(travel.Signatures(Remote));
        Assert.True(replacement.Id > endpoint);
        Assert.Equal(30677, Assert.Single(replacement.Objects).TypeId);
        Assert.DoesNotContain(travel.Signatures(Known), s => s.Id == endpoint + 1);
    }

    [Fact]
    public async Task FinalTransitCollapsesBothEndsAndReplacementRejectsOldIdentityAfterRestart()
    {
        using Fixture f = new();
        WormholeTravelTests.AddRoute(f);
        long ship = f.ShipId;
        long sourceId;
        long replacementId;
        using (LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }))
        {
            var travel = f.Db.Services.GetRequiredService<IWormholeTravel>();
            var source = Assert.Single(Assert.Single(travel.Signatures(Known)).Objects);
            sourceId = source.Id;
            f.Db.Store.SetPosition(ship, source.Position, Known);
            var exit = travel.Prepare(f.PilotId, ship, source.Id).Exit;
            using (var action = live.Economy.Begin())
            {
                var saved = Assert.Single(action.Set<SavedWormholeConnection>());
                saved.RemainingMass = 1;
                action.Commit();
            }
            Assert.Throws<InvalidDataException>(() => travel.Transfer(f.PilotId, ship, source.Id, source.Id));
            Assert.Equal(1, live.Economy.Inspect(w => Assert.Single(w.Set<SavedWormholeConnection>()).RemainingMass));
            Assert.Null(travel.Polarization(f.PilotId, Known, source.Id));
            Assert.Equal(Remote, travel.Transfer(f.PilotId, ship, source.Id, exit.Id).SystemId);
            Assert.Empty(travel.Signatures(Known));
            Assert.Empty(travel.Signatures(Remote));
            f.Db.Store.SetPosition(ship, exit.Position, Remote);
            Assert.Throws<InvalidDataException>(() => travel.Prepare(f.PilotId, ship, exit.Id));
            f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(WormholeRules.ReplacementSeconds));
            var replacement = Assert.Single(Assert.Single(travel.Signatures(Known)).Objects);
            replacementId = replacement.Id;
            Assert.NotEqual(source.Id, replacement.Id);
            Assert.NotEqual(source.Position, replacement.Position);
            Assert.Empty(travel.Signatures(Remote));
            f.Db.Store.SetPosition(ship, replacement.Position, Known);
            Assert.Throws<InvalidDataException>(() => travel.Prepare(f.PilotId, ship, source.Id));
            await live.FlushAsync();
        }
        using (LiveWorld restarted = new(new(f.Db.Path), f.Clock, _ => { }))
        {
            var travel = f.Db.Services.GetRequiredService<IWormholeTravel>();
            var replacement = Assert.Single(Assert.Single(travel.Signatures(Known)).Objects);
            Assert.Equal(replacementId, replacement.Id);
            Assert.Throws<InvalidDataException>(() => travel.Prepare(f.PilotId, ship, sourceId));
            var jump = travel.Prepare(f.PilotId, ship, replacement.Id);
            Assert.Equal(Remote, jump.System.Id);
            using (var action = restarted.Economy.Begin())
            {
                Assert.Single(action.Set<SavedWormholeConnection>()).RemainingMass = 1;
                action.Commit();
            }
            travel.Transfer(f.PilotId, ship, replacement.Id, jump.Exit.Id);
            f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(WormholeRules.ReplacementSeconds));
            Assert.True(Assert.Single(travel.Signatures(Known)).Id > replacementId);
        }
    }

    [Fact]
    public async Task ActivationExpiryAndHiddenExitUseSavedDeadlinesAndWarmReadsStayResident()
    {
        using Fixture f = new();
        WormholeTravelTests.AddRoute(f);
        long ship = f.ShipId;
        long endpoint;
        long expiry;
        using (LiveWorld live = new(new(f.Db.Path), f.Clock, _ => { }))
        {
            var travel = f.Db.Services.GetRequiredService<IWormholeTravel>();
            var source = Assert.Single(Assert.Single(travel.Signatures(Known)).Objects);
            endpoint = source.Id;
            Assert.Empty(travel.Signatures(Remote));
            f.Clock.AdvanceWallTime(TimeSpan.FromDays(2));
            Assert.Equal(endpoint, Assert.Single(travel.Signatures(Known)).Id);
            travel.Activate(Known, endpoint);
            expiry = live.Economy.Inspect(w => Assert.Single(w.Set<SavedWormholeConnection>()).ExpiresAt);
            travel.Activate(Known, endpoint);
            Assert.Equal(expiry, live.Economy.Inspect(w => Assert.Single(w.Set<SavedWormholeConnection>()).ExpiresAt));
            Assert.Empty(travel.Signatures(Remote));
            f.Clock.AdvanceWallTime(TimeSpan.FromHours(1) - TimeSpan.FromTicks(1));
            Assert.Empty(travel.Signatures(Remote));
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            Assert.Single(travel.Signatures(Remote));
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(expiry - f.Clock.Now - 4 * TimeSpan.TicksPerHour - 1));
            Assert.Equal(1, Assert.Single(Assert.Single(travel.Signatures(Known)).Objects).Wormhole!.Age);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            var warmed = travel.Signatures(Known);
            Assert.Equal(2, Assert.Single(Assert.Single(warmed).Objects).Wormhole!.Age);
            using (var measured = SessionPerformance.Begin("wormhole lifecycle warm reads", _ => { }, force: true)!)
            {
                Assert.Same(warmed, travel.Signatures(Known));
                Assert.Same(warmed, travel.Signatures(Known));
                Assert.Equal(0, measured.Commands);
                Assert.Equal(0, measured.Connections);
                Assert.Equal(0, measured.FittingCalculations);
            }
            await live.FlushAsync();
        }
        using (LiveWorld restarted = new(new(f.Db.Path), f.Clock, _ => { }))
        {
            var travel = f.Db.Services.GetRequiredService<IWormholeTravel>();
            Assert.Equal(expiry, restarted.Economy.Inspect(w => Assert.Single(w.Set<SavedWormholeConnection>()).ExpiresAt));
            var source = Assert.Single(Assert.Single(travel.Signatures(Known)).Objects);
            f.Db.Store.SetPosition(ship, source.Position, Known);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(expiry - f.Clock.Now - 1));
            Assert.Equal(Remote, travel.Prepare(f.PilotId, ship, endpoint).System.Id);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            Assert.Throws<InvalidDataException>(() => travel.Prepare(f.PilotId, ship, endpoint));
            Assert.Empty(travel.Signatures(Known));
            Assert.Empty(travel.Signatures(Remote));
        }
    }

    [Theory]
    [InlineData(100, 1)]
    [InlineData(51, 1)]
    [InlineData(50, .7)]
    [InlineData(11, .7)]
    [InlineData(10, .4)]
    public void StabilityBandsUseRemainingMassAndNativeMassCategories(double remaining, double expected)
    {
        Assert.Equal(expected, WormholeRules.Size(remaining, 100));
        var body = new StaticSpaceObject(WormholeRules.FirstEndpointId, 30583, WormholeRules.Group, 2, 1, SpacePosition.Zero, 3000)
        {
            Wormhole = new(Remote, 2, 375_000_000, 2, expected),
        };
        var slim = Assert.IsType<BlueInstance>(new StaticSlimItem(body).ToBlue());
        var fields = Assert.IsType<Dictionary<string, object?>>(slim.State);
        Assert.Equal(3, fields["maxShipJumpMass"]);
        Assert.Equal(2, fields["wormholeAge"]);
        Assert.Equal(expected, fields["wormholeSize"]);
    }

    [Fact]
    public void RegenerationCapsMassAndCannotReviveACollapsedHole()
    {
        Assert.Equal(75, WormholeRules.Regenerate(50, 100, 50, 1, 1 + TimeSpan.TicksPerDay / 2));
        Assert.Equal(100, WormholeRules.Regenerate(50, 100, 50, 1, 1 + TimeSpan.TicksPerDay * 2));
        Assert.Equal(0, WormholeRules.Regenerate(0, 100, 50, 1, 1 + TimeSpan.TicksPerDay));
        Assert.Equal(50, WormholeRules.Regenerate(50, 100, 50, 2, 1));
    }
}
