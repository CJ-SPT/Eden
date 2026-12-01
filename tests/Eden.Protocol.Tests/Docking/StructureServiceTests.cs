using Eden.Data.World.Characters;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Repair;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Docking;

public sealed class StructureServiceTests
{
    [Fact]
    public void NativeNpcDockingAndRepairUseTheCatalogFactionStandingBoundary()
    {
        const long account = 1000001;
        long faction = (long)AgentStandingFaction.Triglavian;
        using TestWorld db = new();
        var database = new WorldDatabase(db.Path);
        var pilot = db.Store.FindPilot(account)!;
        string operation = pilot.OperationId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            string system = pilot.SystemId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string factionKey = faction.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string restrictions = "{\"services\":{\"13\":-0.05,\"17\":-0.05,\"22\":-0.05}}";
            catalog.Database.ExecuteSql(
                $"""
                INSERT INTO SourceRecord VALUES ('client/systems',{system},json_object('factionID',{faction})),
                    ('client/stationstandingsrestrictions',{factionKey},{restrictions}),
                    ('client/stationoperations',{operation},json_object('services',json_array(17)))
                ON CONFLICT(Dataset,Key) DO UPDATE SET Data=json_patch(SourceRecord.Data,excluded.Data)
                """
            );
            int highSlots = (int)DogmaAttributeId.HighSlots;
            catalog.Database.ExecuteSql(
                $"""
                INSERT OR IGNORE INTO DogmaAttribute VALUES ({highSlots},'hiSlots');
                INSERT INTO TypeAttribute VALUES ({pilot.ShipTypeId},{highSlots},2);
                """
            );
            TestCatalog.SetSystemSecurity(catalog, pilot.SystemId, 0.5);
        }
        database.Catalog.PrepareRuntime();
        using LiveWorld live = new(database, TimeProvider.System, _ => { });
        var station = pilot.Home.Position;
        db.Store.SetPosition(pilot.ShipId, station, pilot.SystemId);
        using var scope = db.Services.CreateScope();
        var services = scope.ServiceProvider;
        var docking = services.GetRequiredService<IStationDocking>();
        var fitting = services.GetRequiredService<IPilotFitting>();
        var inventory = services.GetRequiredService<IPilotInventory>();
        var repair = services.GetRequiredService<IPilotRepair>();
        var router = services.GetRequiredService<PilotCallRouter>();
        var flying = db.Store.FindPilot(account)!;
        using PilotCallContext context = new(
            account,
            flying.Account,
            [flying],
            p => new(db.Store, p, TimeProvider.System, new(), db.Objects),
            42,
            SignedSettings.Empty
        );
        context.Select(flying);
        SetStanding(-0.056);
        Assert.False(CanDock());
        Assert.Contains(
            "standings",
            Assert.Throws<InvalidDataException>(() => docking.Dock(pilot.PilotId, pilot.ShipId, pilot.StationId)).Message
        );
        Assert.Equal(station, db.Store.FindPilot(account)!.Position);
        SetStanding(-0.054);
        Assert.True(CanDock());
        var arrived = docking.Dock(pilot.PilotId, pilot.ShipId, pilot.StationId);
        Assert.Null(arrived.Position);
        context.ChangeShip(arrived);
        Assert.Same(PilotCallResult.None, CheckFitting());
        repair.CheckStation(pilot.PilotId, pilot.StationId);
        SetStanding(-0.056);
        Assert.Contains("standings", Assert.IsType<PilotCallResult.Failure>(CheckFitting()).Message);
        Assert.Contains(
            "standings",
            Assert.Throws<InvalidDataException>(() => repair.CheckStation(pilot.PilotId, pilot.StationId)).Message
        );
        var miner = Assert.Single(
            inventory.List(pilot.PilotId, pilot.StationId),
            item => item.TypeId == InventoryDefinitions.CivilianMinerType
        );
        Assert.Contains("standings", Assert.Throws<InvalidDataException>(() => Fit(miner.Id)).Message);
        Assert.Contains(inventory.List(pilot.PilotId, pilot.StationId), item => item.Id == miner.Id);
        SetStanding(-0.054);
        Assert.Contains(Fit(miner.Id), change => change.Item.Id == miner.Id && change.Item.LocationId == pilot.ShipId);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSql(
                $"""
                UPDATE SourceRecord SET Data=json_object('services',json_array(7))
                WHERE Dataset='client/stationoperations' AND Key={operation}
                """
            );
        }
        database.Catalog.PrepareRuntime();
        Assert.Contains("does not provide", Assert.IsType<PilotCallResult.Failure>(CheckFitting()).Message);

        PilotCallResult CheckFitting() =>
            router.Call(
                context,
                "corpStationMgr",
                "DoStandingCheckForStationService",
                new object?[] { (long)StationService.Fitting },
                _ => { }
            );

        IReadOnlyList<InventoryChange> Fit(long moduleId) =>
            fitting.Fit(pilot.PilotId, [moduleId], pilot.StationId, (int)InventoryFlag.HighSlot0);

        bool CanDock() =>
            Assert.IsType<bool>(
                router.CallWire(context, "structureSettings", "CharacterHasService", new object?[] { (long)pilot.StationId, 1L }, _ => { })
            );

        void SetStanding(double value)
        {
            using var world = live.Economy.Begin(new(pilots: [pilot.PilotId]));
            var standings =
                world.Set<SavedNpcStanding>().Find(pilot.PilotId, faction)
                ?? world.Add(new SavedNpcStanding { PilotId = pilot.PilotId, SourceId = faction }).Entity;
            standings.Value = value;
            world.Commit();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectedPilotsReceiveBooleanDockingAccessForKnownStationsAndDenialsForUnsupportedLocations(bool inSpace)
    {
        using TestWorld db = new();
        TestCatalog.AddSchool(new WorldDatabase(db.Path).CatalogPath, 18, 1, 1, 30001392, 60015159, 601);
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
        Assert.Same(PilotCallResult.Unsupported, Call([60003760L, 1L]));
        context.Select(pilot);
        foreach (
            var (location, service, allowed) in new (long, long, bool)[]
            {
                (60003760, 1, true),
                (60015159, 1, true),
                (0, 1, false),
                (60000000, 1, false),
                (1000000000001, 1, false),
                (long.MaxValue, 1, false),
                (60003760, 2, false),
                (60003760, long.MaxValue, false),
            }
        )
        {
            var result = Assert.IsType<PilotCallResult.Success>(Call([location, service]));
            Assert.Equal(allowed, Assert.IsType<bool>(BlueMarshal.Decode(BlueMarshal.Encode(result.Reply))));
        }
        foreach (
            var args in new object?[][]
            {
                [],
                [60003760L],
                [60003760L, 1L, 90000001L],
                [null, 1L],
                ["60003760", 1L],
                [60003760d, 1L],
                [60003760L, true],
                [-1L, 1L],
                [60003760L, 0L],
                [60003760L, -1L],
            }
        )
        {
            Assert.IsType<PilotCallResult.Failure>(Call(args));
        }
        Assert.IsType<PilotCallResult.Failure>(Call([60003760L, 1L], new() { ["characterID"] = 90000002L }));
        Assert.Equal(pilot, context.Pilot);
        Assert.Empty(context.Notifications);

        PilotCallResult Call(object?[] args, Dictionary<string, object?>? keywords = null) =>
            router.Call(
                context,
                "structureSettings",
                "CharacterHasService",
                BlueMarshal.Decode(BlueMarshal.Encode(args)),
                _ => { },
                keywords
            );
    }

    [Fact]
    public async Task NativeLocalServicePacketsReturnBooleansInsteadOfInvalidPacketDestination()
    {
        // This exercises the full session ticker, which requires the resident gameplay owner.
        using TestWorld db = new(liveWorld: true);
        Queue<object?> input = new(
            new[]
            {
                PilotServicesTests.Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
                PilotServicesTests.Request("structureSettings", "CharacterHasService", [0L, 1L]),
                PilotServicesTests.Request("structureSettings", "CharacterHasService", [60003760L, 1L]),
                PilotServicesTests.Request("structureSettings", "CharacterHasService", [1000000000001L, 1L]),
            }.Select(packet => BlueMarshal.Decode(BlueMarshal.Encode(packet)))
        );
        List<BlueInstance> output = [];
        List<string> reports = [];
        using var scope = db.Services.CreateScope();
        var session = scope.ServiceProvider.GetRequiredService<IPilotSession>();
        await Assert.ThrowsAsync<EndOfStreamException>(() =>
            session.RunAsync(
                () => input.TryDequeue(out var packet) ? Task.FromResult(packet) : throw new EndOfStreamException(),
                packet =>
                {
                    output.Add(Assert.IsType<BlueInstance>(packet));
                    return Task.CompletedTask;
                },
                reports.Add,
                1000001,
                42,
                SignedSettings.Empty,
                CancellationToken.None
            )
        );
        Assert.DoesNotContain(output, packet => packet.Name.EndsWith(".ErrorResponse", StringComparison.Ordinal));
        var responses = output.Where(packet => packet.Name.EndsWith(".CallRsp", StringComparison.Ordinal)).TakeLast(3).ToArray();
        Assert.Equal(3, responses.Length);
        Assert.Equal(
            new[] { false, true, false },
            responses.Select(packet =>
            {
                var body = BlueRead.Tuple(BlueRead.Tuple(packet.State, 14)[4], 1);
                return Assert.IsType<bool>(BlueMarshal.Decode(BlueRead.Bytes(body[0])));
            })
        );
        Assert.Equal(3, reports.Count(report => report == "Call structureSettings.CharacterHasService."));
    }
}
