using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class PopulationRelocationTests
{
    private const int Origin = 30000142;
    private const int Perimeter = 30000144;
    private const int NewCaldari = 30000145;
    private const int OriginStation = 60003760;
    private const int PerimeterStation = 60003761;
    private const int NewCaldariStation = 60003762;
    private const long Account = 1000001;
    private const long OtherAccount = 1000002;
    private const long DestinationAccount = 1000003;
    private const string Move = "MoveCharacterToNewSystem";

    [Fact]
    public async Task NativePopulationCapRelocatesOnlyTheOfferedDockedHullAndKeepsSelectionUsable()
    {
        var clock = new TestClock();
        using TestWorld fixture = new(clock: clock);
        WorldDatabase database = new(fixture.Path);
        PopulateDestinations(database.CatalogPath);
        TestCatalog.AddSchool(database.CatalogPath, 18, 1, 1, 30001392, 60015159, 601);
        var options = new PopulationRelocationOptions(Origin, 1, [PerimeterStation, NewCaldariStation]);
        long movedShip;
        long otherShip;
        long cargoId = 1_900_000_000_001;
        using (WorldDbContext saved = new(database.Path))
        {
            var pilot = saved.Pilots.Single(p => p.AccountId == Account);
            saved.Add(new Account { Id = DestinationAccount, UserName = "Destination Observer" });
            saved.Add(
                new OwnedItem
                {
                    Id = cargoId,
                    OwnerId = pilot.Id,
                    LocationId = pilot.ActiveShipId,
                    TypeId = 3651,
                    Quantity = 2,
                    FlagId = (int)InventoryFlag.Cargo,
                }
            );
            saved.SaveChanges();
        }
        long observer = fixture
            .Services.GetRequiredService<ICharacterCreation>()
            .Create(DestinationAccount, new("Relocation Observer", 1, 1, 1, 64, [1], [2], 18));
        using (WorldDbContext saved = new(database.Path))
        {
            saved.Pilots.Include(pilot => pilot.ActiveShip).Single(pilot => pilot.Id == observer).ActiveShip.StationId = PerimeterStation;
            saved.SaveChanges();
        }

        using (var host = ServerServices.Build(database, clock, liveWorld: true, populationRelocation: options))
        {
            var live = host.GetRequiredService<LiveWorld>();
            using var scope = host.CreateScope();
            using var duplicateScope = host.CreateScope();
            var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            var duplicateRouter = duplicateScope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            using var context = Connection(host, Account, 1);
            using var duplicate = Connection(host, Account, 2);
            var pilot = Assert.Single(context.Roster);
            var other = Assert.Single(host.GetRequiredService<IPilotLookup>().ListPilots(OtherAccount));
            movedShip = pilot.ShipId;
            otherShip = other.ShipId;
            Assert.Equal(OriginStation, pilot.StationId);
            Assert.Equal(OriginStation, other.StationId);
            var bindArgs = BindArguments(pilot.PilotId);
            Assert.IsType<PilotCallResult.Failure>(Call(router, context, "populationCap", "MachoBindObject", BindArguments(other.PilotId)));
            var resolved = Assert.IsType<PilotCallResult.Success>(
                Call(router, context, "populationCap", "MachoResolveObject", [bindArgs[0]])
            );
            Assert.Equal((long)PilotLogin.NodeId, Assert.IsType<long>(BlueMarshal.Decode(BlueMarshal.Encode(resolved.Reply))));
            var normal = Bind(router, context, bindArgs);
            Assert.Equal(new long[] { Origin }, normal.Slots.Keys);

            var presence = host.GetRequiredService<IHumanPresence>();
            using var stays = presence.Select(other.PilotId, Origin);
            var expired = Bind(router, context, bindArgs);
            Assert.Equal(new long[] { Perimeter, NewCaldari }, expired.Slots.Keys.Order());
            clock.AdvanceWallTime(TimeSpan.FromMinutes(2));
            Assert.IsType<PilotCallResult.Failure>(MoveTo(router, context, expired, pilot.PilotId, Perimeter));
            var available = Bind(router, context, bindArgs);
            var reread = Assert.IsType<PilotCallResult.Success>(
                Call(router, context, available.Service, "GetCharacterLoadSlot", [pilot.PilotId])
            );
            var sameSlots = Assert.IsType<Dictionary<long, object?>>(BlueMarshal.Decode(BlueMarshal.Encode(reread.Reply)));
            Assert.Equal(available.Slots, sameSlots);
            Assert.NotEqual(expired.Slots[Perimeter], available.Slots[Perimeter]);
            Assert.Equal("unknown binding", duplicateRouter.ResolveService(duplicate, NodeRoute(), available.Reference.Id));
            var duplicateOffer = Bind(duplicateRouter, duplicate, bindArgs);
            Assert.IsType<PilotCallResult.Failure>(
                Call(duplicateRouter, duplicate, duplicateOffer.Service, Move, [pilot.PilotId, (long)Perimeter, available.Slots[Perimeter]])
            );
            Assert.IsType<PilotCallResult.Failure>(
                Call(router, context, "populationCap", Move, [pilot.PilotId, (long)Perimeter, available.Slots[Perimeter]])
            );
            Assert.IsType<PilotCallResult.Failure>(
                Call(router, context, available.Service, Move, [pilot.PilotId, (long)Origin, available.Slots[Perimeter]])
            );

            using (var observerScope = host.CreateScope())
            using (var observing = Connection(host, DestinationAccount, 3))
            {
                var observerRouter = observerScope.ServiceProvider.GetRequiredService<PilotCallRouter>();
                Assert.Same(PilotCallResult.None, Call(observerRouter, observing, "charUnboundMgr", "SelectCharacterID", [observer]));
                Assert.Equal(Perimeter, observing.Pilot.SystemId);
                Assert.IsType<PilotCallResult.Failure>(MoveTo(router, context, available, pilot.PilotId, Perimeter));
                Assert.Equal(new long[] { Origin }, Bind(router, context, bindArgs).Slots.Keys);
            }
            available = Bind(router, context, bindArgs);

            using (var alreadySelected = presence.Select(pilot.PilotId, Perimeter))
            {
                Assert.IsType<PilotCallResult.Failure>(MoveTo(router, context, available, pilot.PilotId, Perimeter));
            }
            using (var action = live.Economy.Begin(new(pilots: [pilot.PilotId])))
            {
                var timers =
                    action.Set<SavedCrimewatch>().Find(pilot.PilotId)
                    ?? action.Add(new SavedCrimewatch { PilotId = pilot.PilotId, SystemId = Origin }).Entity;
                timers.PvpUntil = clock.Now + TimeSpan.TicksPerMinute;
                action.Commit();
            }
            Assert.IsType<PilotCallResult.Failure>(MoveTo(router, context, available, pilot.PilotId, Perimeter));
            Assert.Equal(OriginStation, host.GetRequiredService<IPilotLookup>().ListPilots(Account).Single().StationId);
            clock.AdvanceWallTime(TimeSpan.FromMinutes(1));
            Assert.Same(PilotCallResult.None, MoveTo(router, context, available, pilot.PilotId, Perimeter));
            Assert.Same(PilotCallResult.None, MoveTo(router, context, available, pilot.PilotId, Perimeter));
            Assert.IsType<PilotCallResult.Failure>(MoveTo(router, context, available, pilot.PilotId, NewCaldari));
            Assert.IsType<PilotCallResult.Failure>(MoveTo(duplicateRouter, duplicate, duplicateOffer, pilot.PilotId, Perimeter));

            Assert.Equal(new long[] { Perimeter }, Bind(router, context, bindArgs).Slots.Keys);
            Assert.Same(PilotCallResult.None, Call(router, context, "charUnboundMgr", "SelectCharacterID", [pilot.PilotId]));
            Assert.Equal(movedShip, context.Pilot.ShipId);
            Assert.Equal(PerimeterStation, context.Pilot.StationId);
            Assert.Equal(Perimeter, context.Pilot.SystemId);
            Assert.Null(context.Pilot.Position);
            Assert.Equal(OriginStation, host.GetRequiredService<IPilotLookup>().ListPilots(OtherAccount).Single().StationId);
            await live.FlushAsync();
        }

        using var restarted = ServerServices.Build(database, clock, liveWorld: true, populationRelocation: options);
        var persisted = restarted.GetRequiredService<IPilotLookup>().ListPilots(Account).Single();
        Assert.Equal(movedShip, persisted.ShipId);
        Assert.Equal(PerimeterStation, persisted.StationId);
        Assert.Equal(otherShip, restarted.GetRequiredService<IPilotLookup>().ListPilots(OtherAccount).Single().ShipId);
        using WorldDbContext read = new(database.Path);
        var cargo = read.Set<OwnedItem>().Find(cargoId)!;
        Assert.Equal(movedShip, cargo.LocationId);
        Assert.Equal(persisted.PilotId, cargo.OwnerId);
        Assert.Equal(2, cargo.Quantity);
    }

    private static void PopulateDestinations(string path)
    {
        using CatalogDbContext catalog = new(path, writable: true);
        catalog.Database.ExecuteSql(
            $"""
            INSERT INTO SolarSystem(Id,ConstellationId,Name) VALUES ({NewCaldari},20000020,'New Caldari');
            INSERT INTO Celestial(Id,SolarSystemId,TypeId,GroupId,X,Y,Z) VALUES
                (50003000,{Origin},16,10,1000,0,0),(50003001,{NewCaldari},16,10,2000,0,0);
            INSERT INTO Stargate(Id,SolarSystemId,DestinationId) VALUES (50003000,{Origin},50003001),(50003001,{NewCaldari},50003000);
            INSERT INTO Station(Id,TypeId,OwnerId,SolarSystemId,OperationId,OrbitId,X,Y,Z) VALUES
                ({PerimeterStation},52678,1000035,{Perimeter},14,40009087,10000,0,0),
                ({NewCaldariStation},52678,1000035,{NewCaldari},14,40009087,20000,0,0);
            """
        );
        TestCatalog.SetSystemSecurity(catalog, Origin, 0.9);
        TestCatalog.SetSystemSecurity(catalog, Perimeter, 1);
        TestCatalog.SetSystemSecurity(catalog, NewCaldari, 1);
    }

    private static PilotCallContext Connection(IServiceProvider host, long accountId, long sessionId)
    {
        var pilots = host.GetRequiredService<IPilotLookup>();
        return new(
            accountId,
            pilots.ReadAccount(accountId),
            pilots.ListPilots(accountId),
            host.GetRequiredService<FlightSessionFactory>().Create,
            sessionId,
            SignedSettings.Empty
        );
    }

    private static object?[] BindArguments(long pilot) =>
        [new object?[] { pilot, 1L }, new object?[] { "GetCharacterLoadSlot", new object?[] { pilot }, new Dictionary<string, object?>() }];

    private static (BlueObjectReference Reference, string Service, Dictionary<long, object?> Slots) Bind(
        PilotCallRouter router,
        PilotCallContext context,
        object?[] args
    )
    {
        var result = Assert.IsType<PilotCallResult.Success>(Call(router, context, "populationCap", "MachoBindObject", args));
        var binding = Assert.IsType<PopulationSlotBinding>(result.Reply);
        var tuple = Assert.IsType<object?[]>(binding.ToBlue());
        Assert.Equal(binding.Reference, Assert.IsType<BlueObjectReference>(tuple[0]));
        string service = router.ResolveService(context, NodeRoute(), binding.Reference.Id);
        Assert.StartsWith(PopulationCapHandler.BindingPrefix, service);
        var slots = Assert.IsType<Dictionary<long, object?>>(BlueMarshal.Decode(BlueMarshal.Encode(tuple[1])));
        return (binding.Reference, service, slots);
    }

    private static PilotCallResult MoveTo(
        PilotCallRouter router,
        PilotCallContext context,
        (BlueObjectReference Reference, string Service, Dictionary<long, object?> Slots) offer,
        long pilot,
        int destination
    ) => Call(router, context, offer.Service, Move, [pilot, (long)destination, offer.Slots[destination]]);

    private static object?[] NodeRoute() => [1L, (long)PilotLogin.NodeId, null, 0L];

    private static PilotCallResult Call(PilotCallRouter router, PilotCallContext context, string service, string method, object?[] args) =>
        router.Call(context, service, method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { });
}
