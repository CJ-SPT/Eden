using Eden.Data.Catalog;
using Eden.Data.World.Market;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Docking;

public sealed class StationDirectoryTests
{
    [Fact]
    public void StationItemBitsReadTheCurrentNpcStation()
    {
        using TestWorld db = new();
        var pilot = db.Store.FindPilot(1000001)!;
        using var scope = db.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(db.Store, p, TimeProvider.System, new(), db.Objects),
            42,
            SignedSettings.Empty
        );

        Assert.Same(PilotCallResult.Unsupported, Call([]));
        context.Select(pilot);
        var reply = Assert.IsType<PilotCallResult.Success>(Call([])).Reply;
        Assert.Equal(
            [(long)pilot.StationOwnerId, pilot.DockedLocationId, (long)pilot.OperationId, (long)pilot.StationTypeId],
            BlueRead.Tuple(BlueMarshal.Decode(BlueMarshal.Encode(reply)), 4)
        );
        Assert.IsType<PilotCallResult.Failure>(Call([pilot.DockedLocationId]));

        context.Select(pilot with { Position = new SpacePosition(1_000_000, 0, 0) });
        Assert.IsType<PilotCallResult.Failure>(Call([]));

        PilotCallResult Call(object?[] args) => router.Call(context, "stationSvc", "GetStationItemBits", args, _ => { });
    }

    [Fact]
    public void NativeSolarSystemReadUsesTheRequestedCatalogSystem()
    {
        using TestWorld db = new(liveWorld: true);
        PassiveCatalogFixture.LoadSovereignty(new WorldDatabase(db.Path).CatalogPath);
        var pilot = db.Store.FindPilot(1000001)!;
        using var scope = db.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            selected => new(db.Store, selected, TimeProvider.System, new(), db.Objects),
            10,
            SignedSettings.Empty
        );
        const long remoteSystem = 30003990;
        Assert.Same(PilotCallResult.Unsupported, Call([remoteSystem]));
        context.Select(pilot);
        Assert.NotEqual(remoteSystem, pilot.SystemId);
        var reply = Assert.IsType<PilotCallResult.Success>(Call([remoteSystem])).Reply;
        var record = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(reply)));
        var fields = BlueRead.Fields(record.State);
        Assert.Equal("utillib.KeyVal", record.Name);
        Assert.Equal(remoteSystem, fields["solarSystemID"]);
        Assert.Equal(10000050L, fields["regionID"]);
        Assert.Equal(-0.24559, fields["security"]);
        Assert.Null(fields["factionID"]);
        Assert.Same(PilotCallResult.None, Call([(long)int.MaxValue]));
        Assert.IsType<PilotCallResult.Failure>(Call([0L]));
        Assert.IsType<PilotCallResult.Failure>(Call([remoteSystem, remoteSystem]));

        PilotCallResult Call(object?[] args) => router.Call(context, "stationSvc", "GetSolarSystem", args, _ => { });
    }

    [Fact]
    public void StationCountIncludesSystemsWithoutStationsInNativePairs()
    {
        using TestWorld db = new(liveWorld: true);
        using var scope = db.Services.CreateScope();
        var pilot = db.Store.FindPilot(1000001)!;
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(db.Store, p, TimeProvider.System, new(), db.Objects),
            42,
            SignedSettings.Empty
        );
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        Assert.Same(PilotCallResult.Unsupported, Call([]));
        context.Select(pilot);

        var reply = Assert.IsType<PilotCallResult.Success>(Call([])).Reply;
        var rows = Assert
            .IsType<List<object?>>(BlueMarshal.Decode(BlueMarshal.Encode(reply)))
            .Select(row => BlueRead.Tuple(row, 2))
            .ToDictionary(row => Assert.IsType<long>(row[0]), row => Assert.IsType<long>(row[1]));
        Assert.Equal(1L, rows[30000142]);
        Assert.Equal(0L, rows[30000144]);
        Assert.IsType<PilotCallResult.Failure>(Call([30000142L]));
        Assert.IsType<PilotCallResult.Failure>(Call([], new() { ["systemID"] = 30000142L }));

        PilotCallResult Call(object?[] args, Dictionary<string, object?>? keywords = null) =>
            router.Call(context, "map", "GetStationCount", args, _ => { }, keywords);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LpWalletCanReadIssuerStationsForNativeNearestStoreLookupWithoutChangingBalances(bool inSpace)
    {
        using TestWorld db = new();
        TestCatalog.AddSchool(new WorldDatabase(db.Path).CatalogPath, 18, 1, 1, 30001392, 60015159, 601);
        using (CatalogDbContext catalog = new(new WorldDatabase(db.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT INTO Station(Id,TypeId,OwnerId,SolarSystemId,OperationId,OrbitId,X,Y,Z)
                    SELECT 60003761,TypeId,1000044,SolarSystemId,OperationId,OrbitId,X,Y,Z FROM Station WHERE Id=60003760;
                """
            );
        }
        using (WorldDbContext world = new(db.Path))
        {
            world.Add(
                new SavedLoyaltyBalance
                {
                    PilotId = 90000001,
                    IssuerCorporationId = 1000035,
                    Points = 50,
                }
            );
            world.SaveChanges();
        }
        using var scope = db.Services.CreateScope();
        var pilot = db.Store.FindPilot(1000001)!;
        if (inSpace)
        {
            pilot = pilot with { Position = new SpacePosition(1_000_000, 0, 0) };
        }
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(db.Store, p, TimeProvider.System, new(), db.Objects),
            42,
            SignedSettings.Empty
        );
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        Assert.Same(
            PilotCallResult.Unsupported,
            router.Call(context, "stationSvc", "GetStationsForOwner", new object?[] { 1000035L }, _ => { })
        );
        context.Select(pilot);
        var balancesBefore = Read("LPSvc", "GetAllMyCharacterWalletLPBalances", []);
        var balance = BlueRead.Tuple(Assert.Single(Assert.IsType<List<object?>>(balancesBefore)), 2);
        Assert.Equal(new object?[] { 1000035L, 50L }, balance);
        var rowset = Assert.IsType<BlueInstance>(Read("stationSvc", "GetStationsForOwner", [balance[0]]));
        Assert.Equal("eve.common.script.sys.rowset.Rowset", rowset.Name);
        var fields = BlueRead.Fields(rowset.State);
        Assert.Equal(new[] { "stationID", "solarSystemID" }, Assert.IsType<List<object?>>(fields["header"]).Select(BlueMarshal.Text));
        var rows = Assert.IsType<List<object?>>(fields["lines"]).Select(value => BlueRead.Tuple(value, 2)).ToArray();
        Assert.Equal(2, rows.Length);
        Assert.Equal(new object?[] { 60003760L, 30000142L }, rows[0]);
        Assert.Equal(new object?[] { 60015159L, 30001392L }, rows[1]);
        var empty = BlueRead.Fields(Assert.IsType<BlueInstance>(Read("stationSvc", "GetStationsForOwner", [(long)int.MaxValue])).State);
        Assert.Empty(Assert.IsType<List<object?>>(empty["lines"]));
        foreach (object?[] args in new object?[][] { [], [0L], [-1L], [long.MaxValue], ["1000035"], [1000035L, 1000044L] })
        {
            Assert.IsType<PilotCallResult.Failure>(router.Call(context, "stationSvc", "GetStationsForOwner", args, _ => { }));
        }
        Assert.IsType<PilotCallResult.Failure>(
            router.Call(
                context,
                "stationSvc",
                "GetStationsForOwner",
                new object?[] { 1000035L },
                _ => { },
                new() { ["ownerID"] = 1000044L }
            )
        );
        Assert.Equal(BlueMarshal.Encode(balancesBefore), BlueMarshal.Encode(Read("LPSvc", "GetAllMyCharacterWalletLPBalances", [])));
        Assert.Empty(context.Notifications);

        object? Read(string service, string method, object?[] args) =>
            BlueMarshal.Decode(
                BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(router.Call(context, service, method, args, _ => { })).Reply)
            );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeDirectoryIncludesRemoteStationsAndCatalogServiceMasksFromAnyPilotLocation(bool inSpace)
    {
        using TestWorld db = new();
        TestCatalog.AddSchool(new WorldDatabase(db.Path).CatalogPath, 18, 1, 1, 30001392, 60015159, 601);
        using (CatalogDbContext catalog = new(new WorldDatabase(db.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR REPLACE INTO SourceRecord(Dataset,Key,Data) VALUES
                    ('client/stationservices','13','{{}}'), ('client/stationservices','5','{{}}'), ('client/stationservices','7','{{}}'),
                    ('client/stationoperations','14','{{"services":[7,13]}}');
                """
            );
        }
        using var scope = db.Services.CreateScope();
        var pilot = db.Store.FindPilot(1000001)!;
        if (inSpace)
        {
            pilot = pilot with { Position = new SpacePosition(1_000_000, 0, 0) };
        }
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(db.Store, p, TimeProvider.System, new(), db.Objects),
            42,
            SignedSettings.Empty
        );
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        Assert.IsType<PilotCallResult.UnsupportedCall>(router.Call(context, "map", "GetStationInfo", Array.Empty<object?>(), _ => { }));
        Assert.Same(PilotCallResult.Unsupported, router.Call(context, "stationSvc", "GetStation", new object?[] { 60015159L }, _ => { }));
        context.Select(pilot);
        var reply = Assert.IsType<PilotCallResult.Success>(router.Call(context, "map", "GetStationInfo", Array.Empty<object?>(), _ => { }));
        var rowset = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(reply.Reply)));
        Assert.Equal("eve.common.script.sys.rowset.Rowset", rowset.Name);
        var fields = BlueRead.Fields(rowset.State);
        var header = Assert.IsType<List<object?>>(fields["header"]).Select(BlueMarshal.Text).ToArray();
        Assert.Equal(
            new[]
            {
                "stationID",
                "stationTypeID",
                "stationName",
                "solarSystemID",
                "constellationID",
                "regionID",
                "corporationID",
                "ownerID",
                "operationID",
                "orbitID",
                "x",
                "y",
                "z",
                "serviceMask",
            },
            header
        );
        var rows = Assert.IsType<List<object?>>(fields["lines"]).Select(value => BlueRead.Tuple(value, 14)).ToArray();
        var remote = Assert.Single(rows, row => Equals(row[0], 60015159L));
        Assert.Equal(
            new object?[]
            {
                60015159L,
                52678L,
                "School system I - Caldari Navy",
                30001392L,
                20000020L,
                10000002L,
                1000035L,
                1000035L,
                14L,
                40009087L,
                1d,
                2d,
                3d,
                6L,
            },
            remote.Select((value, index) => index == 2 ? BlueMarshal.Text(value) : value)
        );
        Assert.Contains(rows, row => Equals(row[0], 60003760L));
        var directory = db.Services.GetRequiredService<IStationDirectory>();
        Assert.Same(directory.Read(), directory.Read());
        using CatalogDbContext check = new(new WorldDatabase(db.Path).CatalogPath);
        Assert.Equal(check.Set<Station>().Count(), rows.Length);
        Assert.Equal(rows.Length, rows.Select(row => row[0]).Distinct().Count());
        foreach (var row in rows)
        {
            var details = Assert.IsType<PilotCallResult.Success>(
                router.Call(context, "stationSvc", "GetStation", new object?[] { row[0] }, _ => { }, new() { ["machoVersion"] = 1L })
            );
            var native = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(details.Reply)));
            Assert.Equal("utillib.KeyVal", native.Name);
            var values = BlueRead.Fields(native.State);
            Assert.Equal(header.Length, values.Count);
            for (int index = 0; index < header.Length; index++)
            {
                Assert.Equal(index == 2 ? BlueMarshal.Text(row[index]) : row[index], values[header[index]]);
            }
        }
        Assert.Equal(PilotCallResult.None, router.Call(context, "stationSvc", "GetStation", new object?[] { 60000000L }, _ => { }));
        foreach (object?[] args in new object?[][] { [], [0L], [-1L], [long.MaxValue], ["60015159"], [60015159L, 60003760L] })
        {
            Assert.IsType<PilotCallResult.Failure>(router.Call(context, "stationSvc", "GetStation", args, _ => { }));
        }
        Assert.IsType<PilotCallResult.Failure>(
            router.Call(context, "stationSvc", "GetStation", new object?[] { 60015159L }, _ => { }, new() { ["ownerID"] = 90000002L })
        );
        Assert.IsType<PilotCallResult.Failure>(router.Call(context, "map", "GetStationInfo", new object?[] { 60015159L }, _ => { }));
        Assert.IsType<PilotCallResult.Failure>(
            router.Call(context, "map", "GetStationInfo", Array.Empty<object?>(), _ => { }, new() { ["stationId"] = 60015159L })
        );
        using var reopened = ServerServices.Build(new(db.Path));
        Assert.Equal(
            directory.Read().Stations.Select(station => station.Name),
            reopened.GetRequiredService<IStationDirectory>().Read().Stations.Select(station => station.Name)
        );
        Assert.Empty(context.Notifications);
    }

    [Fact]
    public void ServiceBitsFollowSortedCatalogKeysIncludingGapsDuplicatesAndTopSignedBit()
    {
        StationDirectoryEntry station = new(1, 2, "Station", 3, 4, 5, 6, 7, 8, new(1, 2, 3), [13, 5, 13]);
        Assert.Equal(5L, Mask(new([station], [13, 5, 7])));
        Assert.Equal(0L, Mask(new([station with { Services = [] }], [13, 5, 7])));
        int[] serviceIds = Enumerable.Range(1, 63).ToArray();
        Assert.Equal(1L << 62, Mask(new([station with { Services = [63] }], serviceIds)));
        Assert.Throws<InvalidDataException>(() => Mask(new([station], Enumerable.Range(1, 64).ToArray())));
    }

    private static object? Mask(StationDirectorySnapshot directory)
    {
        var reply = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(new StationDirectoryReply(directory))));
        return BlueRead.Tuple(Assert.Single(Assert.IsType<List<object?>>(BlueRead.Fields(reply.State)["lines"])), 14)[13];
    }
}
