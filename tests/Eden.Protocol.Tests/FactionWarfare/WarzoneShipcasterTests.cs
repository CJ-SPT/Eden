using Eden.Data.World.FactionWarfare;
using Eden.Gameplay.Docking;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.FactionWarfare;

public sealed class WarzoneShipcasterTests
{
    private const int Headquarters = 30002055;
    private const int FirstSite = 30002087;
    private const int SecondSite = 30002088;
    private const int ThirdSite = 30002089;

    [Fact]
    public void NativeShipcasterDirectoryRotatesAndTransfersTheEnlistedShipThroughAResidentCheckpoint()
    {
        var start = DateTimeOffset.FromFileTime(DateTimeOffset.UtcNow.ToFileTime() / TimeSpan.TicksPerDay * TimeSpan.TicksPerDay);
        TestClock clock = new(start.AddSeconds(56));
        using TestWorld fixture = new(clock: clock, liveWorld: true);
        AddCatalog(fixture);
        using var scope = fixture.Services.CreateScope();
        var live = fixture.Services.GetRequiredService<LiveWorld>();
        var shipcasters = fixture.Services.GetRequiredService<IWarzoneShipcasters>();
        var systems = fixture.Services.GetRequiredService<ISystemObjects>();
        var pilot = fixture.Store.FindPilot(1000001)!;
        var launcher = Assert.Single(systems.Load(Headquarters), body => body.Shipcaster is not null);
        var active = Assert.IsType<ShipcasterLandingPad>(launcher.Shipcaster!.ActivePad);
        Assert.Equal(FirstSite, active.SystemId);
        using (var measured = SessionPerformance.Begin("resident shipcaster contacts", _ => { }, force: true)!)
        {
            Assert.Same(launcher, Assert.Single(shipcasters.Contacts(Headquarters)));
            Assert.Equal(3, shipcasters.LandingPads(MilitiaFaction.Minmatar).Count);
            Assert.Equal(0, measured.Commands);
            Assert.Equal(0, measured.Connections);
            Assert.Equal(0, measured.FittingCalculations);
        }
        fixture.Store.SetPosition(pilot.ShipId, launcher.Position + new SpacePosition(20_000, 0, 0), Headquarters);
        pilot = fixture.Store.FindPilot(1000001)!;
        using PilotCallContext client = new(
            1000001,
            pilot.Account,
            [pilot],
            scope.ServiceProvider.GetRequiredService<FlightSessionFactory>().Create,
            42,
            SignedSettings.Empty
        );
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        const string travel = "shipcasterTravelMgr";
        const string jump = "CmdJumpThroughShipcaster";
        const string pads = "shipCasterLandingPadMgr";
        object?[] request = [launcher.Id, active.SystemId, active.Id];
        Assert.Same(PilotCallResult.Unsupported, Call(travel, jump, request));
        client.Select(pilot);
        var flight = client.Flight;
        flight.Snapshot();
        Assert.Equal(new object?[] { 500002L }, Reply("shipCasterLauncherMgr", "GetFactionsWithShipcaster", []));
        var listings = Reply(pads, "GetFactionLandingPads", [500002L]).Select(Assert.IsType<BlueConstructor>).ToArray();
        Assert.Equal(3, listings.Length);
        Assert.All(listings, row => Assert.Equal(BlueConstructor.ShipcasterLandingPadClass, row.Name));
        Assert.Equal(new object?[] { active.Id, (long)active.SystemId, 500002L, true, active.LinkedAt, false }, listings[0].Arguments);
        Assert.Empty(Reply(pads, "GetFactionLandingPads", [500001L]));
        Assert.IsType<PilotCallResult.Failure>(Call(travel, jump, request));

        using (var enlist = live.Economy.Begin(new(pilots: [pilot.PilotId])))
        {
            enlist.Add(new SavedMilitiaEnlistment { PilotId = pilot.PilotId, DirectFaction = MilitiaFaction.Minmatar });
            enlist.Commit();
        }
        Assert.IsType<PilotCallResult.Failure>(Call(travel, jump, request));
        client.ChangeShip(MoveNear());
        flight = client.Flight;
        flight.Snapshot();
        Assert.IsType<PilotCallResult.Failure>(Call(travel, jump, [launcher.Id, active.SystemId, active.Id + 1]));
        Assert.IsType<PilotCallResult.Failure>(Call(travel, jump, [launcher.Id, SecondSite, active.Id]));
        Assert.IsType<PilotCallResult.Failure>(Call(travel, jump, [launcher.Id, "bad", active.Id]));

        var second = fixture.Store.FindPilot(1000002)!;
        fixture.Store.SetPosition(second.ShipId, launcher.Position + new SpacePosition(11_000, 0, 0), Headquarters);
        using var observerScope = fixture.Services.CreateScope();
        using var observer = observerScope
            .ServiceProvider.GetRequiredService<FlightSessionFactory>()
            .Create(fixture.Store.FindPilot(1000002)!);
        observer.Snapshot();
        observer.Updates.Clear();

        var slim = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(new StaticSlimItem(launcher))));
        var fields = BlueRead.Fields(slim.State);
        var advertised = Assert.IsType<List<object?>>(fields["component_shipcaster_linked_targets"]);
        Assert.Equal(new object?[] { (long)active.SystemId, active.Id, 500002L }, BlueRead.Tuple(BlueRead.Tuple(advertised[0], 3)[0], 3));
        clock.Seconds++;
        Assert.Same(PilotCallResult.None, Call(travel, jump, request));
        var departure = Assert.Single(flight.Updates, update => update.Command is DestinyCommand.JumpOut);
        var effect = Assert.IsType<DestinyCommand.JumpOut>(departure.Command);
        Assert.True(effect.Shipcaster);
        Assert.Equal(active.SystemId, effect.SystemId);
        observer.RefreshPeers();
        Assert.Single(observer.Updates, update => update.Command is DestinyCommand.JumpOut { Shipcaster: true });

        clock.Seconds += 3;
        Assert.False(flight.CompleteJump());
        flight.GateDeparturePublished();
        clock.Seconds += 3;
        Assert.Null(Assert.Single(shipcasters.Contacts(Headquarters)).Shipcaster!.ActivePad);
        observer.RefreshPeers();
        Assert.Contains(observer.Updates, update => update.Command is DestinyCommand.OnSlimItemChange changed && changed.Id == launcher.Id);
        Assert.True(flight.CompleteJump());
        Assert.Equal(active.SystemId, flight.Pilot.SystemId);
        var pad = Assert.Single(shipcasters.Contacts(active.SystemId));
        Assert.Equal(pad.Radius + pilot.Flight.ShipRadius + 12_000, flight.Pilot.Position!.DistanceTo(pad.Position), 6);
        Assert.IsType<PilotCallResult.Failure>(Call(travel, jump, request));
        flight.Snapshot();
        Assert.True(flight.Cloaked);

        using var captured = Assert.IsType<WorldSnapshot>(live.CaptureSnapshot());
        captured.Project();
        using WorldDbContext saved = new(captured.Database);
        Assert.Equal(active.SystemId, saved.Positions.Find(pilot.ShipId)!.SystemId);

        DockedPilot MoveNear()
        {
            fixture.Store.SetPosition(pilot.ShipId, launcher.Position + new SpacePosition(9000, 0, 0), Headquarters);
            return fixture.Store.FindPilot(1000001)!;
        }

        List<object?> Reply(string service, string method, object?[] args) =>
            Assert.IsType<List<object?>>(
                BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(Call(service, method, args)).Reply))
            );

        PilotCallResult Call(string service, string method, object?[] args) =>
            router.Call(client, service, method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LandingPadCaptureInvalidatesAcceptedTravelOnlyWhenItsDestinationIsLost(bool captureDestination)
    {
        var start = DateTimeOffset.FromFileTime(DateTimeOffset.UtcNow.ToFileTime() / TimeSpan.TicksPerDay * TimeSpan.TicksPerDay);
        TestClock clock = new(start.AddSeconds(captureDestination ? 1 : 241));
        using TestWorld fixture = new(clock: clock, liveWorld: true);
        AddCatalog(fixture);
        var live = fixture.Services.GetRequiredService<LiveWorld>();
        var travel = fixture.Services.GetRequiredService<IWarzoneShipcasters>();
        var pilot = fixture.Store.FindPilot(1000001)!;
        var launcher = Assert.Single(travel.Contacts(Headquarters));
        var active = Assert.IsType<ShipcasterLandingPad>(launcher.Shipcaster!.ActivePad);
        Assert.Equal(captureDestination ? FirstSite : ThirdSite, active.SystemId);
        fixture.Store.SetPosition(pilot.ShipId, launcher.Position + new SpacePosition(9000, 0, 0), Headquarters);
        using (var enlist = live.Economy.Begin(new(pilots: [pilot.PilotId])))
        {
            enlist.Add(new SavedMilitiaEnlistment { PilotId = pilot.PilotId, DirectFaction = MilitiaFaction.Minmatar });
            enlist.Commit();
        }
        var request = new ShipcasterJump(launcher.Id, active.SystemId, active.Id);
        var pending = travel.Prepare(pilot.PilotId, pilot.ShipId, request);
        using (var capture = live.Economy.Begin(TransactionParticipants.None))
        {
            capture.Add(new SavedWarzoneOccupation { SystemId = FirstSite, Occupier = MilitiaFaction.Amarr });
            capture.Commit();
        }
        Assert.Equal(SecondSite, Assert.Single(travel.Contacts(Headquarters)).Shipcaster!.ActivePad!.SystemId);
        Assert.Equal(ShipcasterPadState.Disrupted, Assert.Single(travel.Contacts(FirstSite)).Shipcaster!.PadState);
        Assert.True(travel.LandingPads(MilitiaFaction.Minmatar).Single(pad => pad.SystemId == FirstSite).Disrupted);
        if (captureDestination)
        {
            Assert.Throws<InvalidDataException>(() => travel.Transfer(pilot.PilotId, pilot.ShipId, pending));
            Assert.Equal(Headquarters, fixture.Store.FindPilot(1000001)!.SystemId);
        }
        else
        {
            Assert.Equal(ThirdSite, travel.Transfer(pilot.PilotId, pilot.ShipId, pending).SystemId);
        }
    }

    private static void AddCatalog(TestWorld fixture)
    {
        using CatalogDbContext catalog = new(new WorldDatabase(fixture.Path).CatalogPath, writable: true);
        catalog.Database.ExecuteSql(
            $"""
            INSERT INTO SolarSystem(Id,ConstellationId,Name) VALUES
                ({Headquarters},20000020,'Amo'), ({FirstSite},20000020,'First site'), ({SecondSite},20000020,'Second site'),
                ({ThirdSite},20000020,'Third site');
            INSERT INTO ItemGroup(Id,Name,CategoryId) VALUES (4547,'Interstellar Shipcaster Beacon',2),(4549,'Interstellar Shipcaster',2);
            INSERT INTO ItemType(Id,Name,GroupId,Radius) VALUES
                (75931,'Republic Shipcaster Beacon',4547,30000),(76468,'Republic Interstellar Shipcaster',4549,8000);
            """
        );
        TestCatalog.SetSystemSecurity(catalog, Headquarters, .6);
        TestCatalog.SetSystemSecurity(catalog, FirstSite, .3);
        TestCatalog.SetSystemSecurity(catalog, SecondSite, .3);
        TestCatalog.SetSystemSecurity(catalog, ThirdSite, .3);
    }
}
