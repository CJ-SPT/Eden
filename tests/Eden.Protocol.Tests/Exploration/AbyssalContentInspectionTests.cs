using System.Text.Json;
using Eden.Data.World.Combat.Npcs;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed class AbyssalContentInspectionTests
{
    private const string Service = "abyssal_content_manager";
    private const string ReadMethod = "GetContentDetailsForShipLocation";

    [Fact]
    public void QaExportsTheCurrentRunAndItsSpawnPlanThroughTheNativeBinding()
    {
        using Fixture fixture = new();
        AbyssalTests.Prepare(fixture);
        long filament = fixture.Grant(AbyssalRules.TranquilDarkFilament, cargo: true);
        using LiveWorld live = new(new(fixture.Db.Path), fixture.Clock, _ => { });
        using var scope = fixture.Db.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var abyss = scope.ServiceProvider.GetRequiredService<IAbyssalDeadspace>();
        var pilot = fixture.Db.Store.FindPilot(1000001)!;
        using var qa = Context(42, PilotRole.QualityAssurance);
        using var player = Context(43, PilotRole.Player);
        object?[] address = [1L, (long)PilotLogin.NodeId, null, null];

        Assert.Same(PilotCallResult.Unsupported, Call(qa, Service, "MachoResolveObject", [(long)pilot.SystemId]));
        qa.Select(pilot);
        player.Select(pilot);
        Assert.IsType<PilotCallResult.Failure>(Call(player, Service, "MachoBindObject", [(long)pilot.SystemId, null]));
        Assert.IsType<PilotCallResult.Failure>(Call(qa, Service, "MachoResolveObject", [(long)pilot.SystemId + 1]));
        var (originBinding, originReference) = BoundAt(pilot.SystemId);
        Assert.Same(PilotCallResult.None, Call(qa, originBinding, ReadMethod, []));

        var departure = abyss.Deploy(fixture.PilotId, fixture.ShipId, filament, AbyssalMode.Cruiser);
        qa.ChangeShip(departure.Pilot);
        Assert.Equal("unknown binding", router.ResolveService(qa, address, originReference.Id));
        var (bound, _) = BoundAt(departure.Run.SystemId);
        Assert.IsType<PilotCallResult.Failure>(Call(qa, Service, ReadMethod, []));
        Assert.IsType<PilotCallResult.Failure>(Call(qa, bound, ReadMethod, [fixture.ShipId]));
        var inspection = scope.ServiceProvider.GetRequiredService<IAbyssalContentInspection>();
        Assert.Null(inspection.ReadAtShip(fixture.PilotId, fixture.ShipId + 1, departure.Run.SystemId));
        var reply = Assert.IsType<PilotCallResult.Success>(Call(qa, bound, ReadMethod, [])).Reply;
        var fields = Assert.IsType<Dictionary<string, object?>>(BlueMarshal.Decode(BlueMarshal.Encode(reply)));
        Assert.Equal(departure.Run.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), BlueRead.Text(fields["content_id"]));
        Assert.Empty(Assert.IsType<Dictionary<string, object?>>(fields["entry_item_ids_by_location_id"]));
        using var plan = JsonDocument.Parse(BlueRead.Text(fields["plan"]));
        var root = plan.RootElement;
        Assert.Equal(departure.Run.Id, root.GetProperty("runId").GetInt64());
        Assert.Equal(departure.Run.SystemId, root.GetProperty("systemId").GetInt32());
        Assert.Equal(0, root.GetProperty("currentRoom").GetInt32());
        Assert.Equal(AbyssalRules.TranquilDarkFilament, root.GetProperty("filamentTypeId").GetInt32());
        var rooms = root.GetProperty("rooms");
        Assert.Equal(AbyssalRules.RoomCount, rooms.GetArrayLength());
        Assert.Equal(departure.Run.ConduitId, rooms[0].GetProperty("conduitId").GetInt64());
        var expected = live.Economy.Inspect(world =>
            world
                .Filter<WorldNpc>(npc => npc.EncounterId == departure.Run.Id && npc.Role == NpcRole.Pirate)
                .OrderBy(npc => npc.SpawnSlot)
                .AsEnumerable()
                .Select(npc => (npc.TypeId, npc.FactionId, npc.HomeX))
                .ToArray()
        );
        Assert.NotEmpty(expected);
        Assert.Equal(
            expected,
            rooms[0]
                .GetProperty("opponents")
                .EnumerateArray()
                .Select(opponent =>
                    (
                        opponent.GetProperty("typeId").GetInt32(),
                        opponent.GetProperty("factionId").GetInt32(),
                        (double?)opponent.GetProperty("position").GetProperty("x").GetDouble()
                    )
                )
                .ToArray()
        );
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(departure.Run.ExpiresAt - fixture.Clock.Now));
        Assert.Same(PilotCallResult.None, Call(qa, bound, ReadMethod, []));

        PilotCallContext Context(long session, PilotRole role) =>
            new(
                1000001,
                pilot.Account,
                [pilot],
                p => new FlightSession(fixture.Db.Store, p, fixture.Clock, new(), []),
                session,
                SignedSettings.Empty
            )
            {
                Roles = (long)role,
            };

        PilotCallResult Call(PilotCallContext context, string service, string method, object?[] args) =>
            router.Call(context, service, method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { });

        (string Service, BlueObjectReference Reference) BoundAt(long system)
        {
            var node = Assert.IsType<PilotCallResult.Success>(Call(qa, Service, "MachoResolveObject", [system])).Reply;
            Assert.Equal((long)PilotLogin.NodeId, BlueMarshal.Decode(BlueMarshal.Encode(node)));
            var binding = Assert.IsType<PilotCallResult.Success>(Call(qa, Service, "MachoBindObject", [system, null])).Reply;
            var reference = Assert.IsType<BoundPilotReply>(binding).Reference;
            Assert.Equal("unknown binding", router.ResolveService(player, address, reference.Id));
            return (router.ResolveService(qa, address, reference.Id), reference);
        }
    }
}
