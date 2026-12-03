using Eden.Data.World.Flight;
using Eden.Gameplay.Flight;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Flight;

public sealed class StarterShipcasterTests
{
    private const int Dettisolin = 30100077;
    private const int Amo = 30002055;
    private const int RepublicLauncherType = 94018;
    private const int RepublicLandingStation = 60015186;

    [Fact]
    public void NativeStarterShipcasterConsumesOnePilotUseOnlyAtSuccessfulTransfer()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock, liveWorld: true);
        AddCatalog(fixture);
        using var scope = fixture.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var travel = fixture.Services.GetRequiredService<IStarterShipcasters>();
        var systems = fixture.Services.GetRequiredService<ISystemObjects>();
        var launcher = Assert.Single(systems.Load(Dettisolin), body => body.TypeId == RepublicLauncherType);
        var pilot = fixture.Store.FindPilot(1000001)!;
        MoveToLauncher(40_000);
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            scope.ServiceProvider.GetRequiredService<FlightSessionFactory>().Create,
            42,
            SignedSettings.Empty
        );
        Assert.Same(PilotCallResult.Unsupported, Call("CanCharacterJump"));
        context.Select(pilot);
        Assert.True(CanJump());
        Assert.IsType<PilotCallResult.Failure>(Call("CmdJumpThroughStarterShipcaster", launcher.Id));
        Assert.True(CanJump());

        MoveToLauncher(8_500);
        context.ChangeShip(pilot);
        var flight = context.Flight;
        flight.Snapshot();
        Assert.IsType<PilotCallResult.Failure>(Call("CmdJumpThroughStarterShipcaster", launcher.Id + 1));
        Assert.IsType<PilotCallResult.Failure>(Call("CanCharacterJump", pilot.PilotId));
        var prepared = travel.Prepare(pilot.PilotId, pilot.ShipId, launcher.Id);
        Assert.Equal(RepublicLandingStation, prepared.Landing.Id);
        Assert.Same(PilotCallResult.None, Call("CmdJumpThroughStarterShipcaster", launcher.Id));
        Assert.True(CanJump());
        Assert.Contains(flight.Updates, update => update.Command is DestinyCommand.JumpOut { Shipcaster: true, SystemId: Amo });
        clock.Seconds += 3;
        Assert.False(flight.CompleteJump());
        flight.GateDeparturePublished();
        clock.Seconds += 3;
        Assert.True(flight.CompleteJump());
        Assert.Equal(Amo, flight.Pilot.SystemId);
        Assert.False(CanJump());
        flight.Snapshot();
        Assert.True(flight.Cloaked);

        var live = fixture.Services.GetRequiredService<LiveWorld>();
        using var captured = Assert.IsType<WorldSnapshot>(live.CaptureSnapshot());
        captured.Project();
        using WorldDbContext saved = new(captured.Database);
        Assert.Equal(clock.Now, saved.Set<SavedStarterShipcasterUse>().Find(pilot.PilotId)!.UsedAt);
        Assert.Equal(Amo, saved.Positions.Find(pilot.ShipId)!.SystemId);

        MoveToLauncher(8_500);
        Assert.Throws<InvalidDataException>(() => travel.Transfer(pilot.PilotId, pilot.ShipId, prepared));
        Assert.Equal(Dettisolin, fixture.Store.FindPilot(1000001)!.SystemId);

        PilotCallResult Call(string method, params object?[] args) =>
            router.Call(context, "starterShipcasterTravelMgr", method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { });

        bool CanJump() => Assert.IsType<bool>(Assert.IsType<PilotCallResult.Success>(Call("CanCharacterJump")).Reply.ToBlue());

        void MoveToLauncher(double distance)
        {
            fixture.Store.SetPosition(pilot.ShipId, launcher.Position + new SpacePosition(distance, 0, 0), Dettisolin);
            pilot = fixture.Store.FindPilot(1000001)!;
        }
    }

    private static void AddCatalog(TestWorld fixture)
    {
        using CatalogDbContext catalog = new(new WorldDatabase(fixture.Path).CatalogPath, writable: true);
        catalog.Database.ExecuteSql(
            $"""
            INSERT INTO SolarSystem(Id,ConstellationId,Name) VALUES ({Dettisolin},20000020,'Dettisolin'),({Amo},20000020,'Amo');
            INSERT INTO Station(Id,TypeId,OwnerId,SolarSystemId,OperationId,OrbitId,X,Y,Z) VALUES
                (60015187,52678,1000035,{Dettisolin},14,40009087,0,0,0),
                ({RepublicLandingStation},52678,1000035,{Amo},14,40009087,400,500,600);
            INSERT INTO ItemGroup(Id,Name,CategoryId) VALUES (4549,'Interstellar Shipcaster',2);
            INSERT INTO ItemType(Id,Name,GroupId,Radius) VALUES ({RepublicLauncherType},'Republic Rookie Shipcaster',4549,8000);
            """
        );
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT INTO SourceRecord(Dataset,Key,Data) VALUES ('client/spacecomponentsbytype','94018',
                '{{"starterShipcaster":{{"destinationID":30002055,"landingPadID":60015186}}}}');
            """
        );
        TestCatalog.SetSystemSecurity(catalog, Dettisolin, 1);
        TestCatalog.SetSystemSecurity(catalog, Amo, .5);
    }
}
