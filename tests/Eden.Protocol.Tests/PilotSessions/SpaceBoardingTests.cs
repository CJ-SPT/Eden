using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Skills;
using Eden.Protocol.Tests.Combat;
using Eden.World.Catalog;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class SpaceBoardingTests
{
    [Fact]
    public async Task BoundEjectAndBoardChangeEgoWithoutReplacingTheBallpark()
    {
        const long account = 1000001;
        const long client = 42;
        using var fixture = new NpcCombatTests.Fixture(liveWorld: true, useTestClock: true);
        using (CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO SourceRecord(Dataset,Key,Data) VALUES
                    ('client/asteroidcountbytypeidbeltid','40009232','{{}}'),('client/asteroidcountbytypeidbeltid','40009245','{{}}');
                """
            );
        }
        var position = new SpacePosition(400_000_000, -200_000_000, 100_000_000);
        fixture.Db.Store.SetPosition(fixture.Pilot.ShipId, position, fixture.Pilot.SystemId);
        var pilot = fixture.Pilot;
        using var scope = fixture.Db.Services.CreateScope();
        var services = scope.ServiceProvider;
        var flights = services.GetRequiredService<FlightSessionFactory>();
        using PilotCallContext context = new(account, pilot.Account, [pilot], flights.Create, client, SignedSettings.Empty);
        context.Select(pilot);
        var flight = context.Flight;
        flight.Snapshot();
        flight.Updates.Clear();
        const long scannedContact = 12345;
        context.RecordCombatProbeContacts(
            pilot.SystemId,
            [new(new(scannedContact, pilot.ShipTypeId, pilot.ShipGroupId, CombatProbeGroup.Ship, position, 10, 1), 1, position, 0)]
        );
        Assert.Equal(position, context.CombatProbePosition(scannedContact));

        List<BlueInstance> packets = [];
        PilotSessionOutput output = new(
            context,
            account,
            client,
            value =>
            {
                packets.Add(Assert.IsType<BlueInstance>(value));
                return Task.CompletedTask;
            },
            _ => { }
        );
        PilotSessionCalls calls = new(
            context,
            output,
            services.GetRequiredService<PilotCallRouter>(),
            services.GetRequiredService<PilotUpdateCoordinator>(),
            services.GetRequiredService<SkillHandler>(),
            fixture.Clock,
            _ => { },
            account,
            client
        );

        // The first call to the solar system ship moniker can accompany MachoBindObject.
        await calls.ProcessAsync(
            PilotServicesTests.Request(
                "ship",
                "MachoBindObject",
                [new object?[] { (long)pilot.SystemId, 5L }, new object?[] { "Eject", Array.Empty<object?>(), null }]
            )
        );
        var binding = context.Reference("ship", PilotBindingLifetime.Location);
        Assert.Equal(BlueMarshal.Encode(new object?[] { binding, null }), Reply(packets));
        var capsule = context.Pilot;
        Assert.Equal(FleetDefinitions.CapsuleGroup, capsule.ShipGroupId);
        Assert.Equal(position, capsule.Position);
        Assert.Equal(new object?[] { pilot.ShipId, capsule.ShipId }, SessionDelta(packets)["shipid"]);
        Assert.Contains("AddBalls", DestinyCommands(packets));
        Assert.DoesNotContain("SetState", DestinyCommands(packets));
        Assert.Same(flight, context.Flight);
        Assert.Null(context.CombatProbePosition(scannedContact));

        fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(10));
        packets.Clear();
        await calls.ProcessAsync(PilotServicesTests.Request(null, "Board", [pilot.ShipId, pilot.ShipId], binding.Id));
        Assert.Single(packets, packet => packet.Name.EndsWith(".ErrorResponse", StringComparison.Ordinal));
        Assert.Equal(capsule.ShipId, context.Pilot.ShipId);

        packets.Clear();
        await calls.ProcessAsync(PilotServicesTests.Request(null, "Board", [pilot.ShipId, capsule.ShipId], binding.Id));
        var activation = BlueRead.Tuple(BlueMarshal.Decode(Reply(packets)), 4);
        var instances = Assert.IsType<Dictionary<long, object?>>(activation[0]);
        Assert.Contains(pilot.ShipId, instances.Keys);
        Assert.Contains(pilot.PilotId, instances.Keys);
        Assert.Equal(new object?[] { capsule.ShipId, pilot.ShipId }, SessionDelta(packets)["shipid"]);
        Assert.Contains("SetBallInteractive", DestinyCommands(packets));
        Assert.DoesNotContain("SetState", DestinyCommands(packets));
        Assert.Same(flight, context.Flight);
        Assert.Equal(pilot.ShipId, context.Pilot.ShipId);
    }

    private static byte[] Reply(List<BlueInstance> packets) =>
        BlueRead.Bytes(
            BlueRead.Tuple(
                BlueRead.Tuple(Assert.Single(packets, p => p.Name.EndsWith(".CallRsp", StringComparison.Ordinal)).State, 14)[4],
                1
            )[0]
        );

    private static Dictionary<string, object?> SessionDelta(List<BlueInstance> packets)
    {
        var session = Assert.Single(packets, p => p.Name.EndsWith(".SessionChangeNotification", StringComparison.Ordinal));
        var body = BlueRead.Tuple(BlueRead.Tuple(session.State, 14)[4], 3);
        return BlueRead.Fields(BlueRead.Tuple(body[1], 2)[1]);
    }

    private static IEnumerable<string> DestinyCommands(List<BlueInstance> packets)
    {
        foreach (var packet in packets.Where(p => p.Name.EndsWith(".Notification", StringComparison.Ordinal)))
        {
            var fields = BlueRead.Tuple(packet.State, 14);
            if (fields[2] is not BlueInstance route || BlueRead.Text(BlueRead.Tuple(route.State, 4)[1]) != "DoDestinyUpdate")
            {
                continue;
            }
            var payload = BlueRead.Tuple(BlueRead.Tuple(fields[4], 1)[0], 2);
            var notification = BlueRead.Tuple(BlueMarshal.Decode(BlueRead.Bytes(payload[1])), 2);
            var args = BlueRead.Tuple(notification[1], 2)[1];
            foreach (var update in Assert.IsType<List<object?>>(BlueRead.Tuple(args, 3)[0]))
            {
                yield return BlueRead.Text(BlueRead.Tuple(BlueRead.Tuple(update, 2)[1], 2)[0]);
            }
        }
    }
}
