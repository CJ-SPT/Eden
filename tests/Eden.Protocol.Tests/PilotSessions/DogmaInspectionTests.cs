using Eden.Gameplay.Dogma;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class DogmaInspectionTests
{
    private const string Service = "dogmaIM";
    private const string Describe = "FullyDescribeAttribute";
    private const string Query = "QueryAttributeValue";

    [Fact]
    public void NativeInspectorReportsTheCurrentOwnedFittingGraph()
    {
        using Fixture fixture = new();
        using (CatalogDbContext catalog = new(fixture.CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT INTO SourceRecord(Dataset,Key,Data) VALUES
                    ('client/dogmaattributes','263',json_object('attributeID',263,'name','shieldCapacity','stackable',1,'highIsGood',1)),
                    ('client/dogmaattributes','72',json_object('attributeID',72,'name','shieldCapacityBonus','stackable',1,'highIsGood',1))
                ON CONFLICT(Dataset,Key) DO UPDATE SET Data=json_patch(SourceRecord.Data,excluded.Data)
                """
            );
        }
        fixture.Train(3419, 3);
        long extender = fixture.Fit(377);
        using LiveWorld live = new(new(fixture.Db.Path), fixture.Clock, _ => { });
        var pilot = fixture.Db.Store.FindPilot(1000001)!;
        var otherPilot = fixture.Db.Store.FindPilot(1000002)!;
        using var scope = fixture.Db.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using var player = Context(42, PilotRole.Player);
        using var staff = Context(43, PilotRole.GameMasterLow);
        long capacity = (int)DogmaAttributeId.ShieldCapacity;

        Assert.Same(PilotCallResult.Unsupported, Call(staff, Describe, pilot.ShipId, capacity, "QA test"));
        player.Select(pilot);
        staff.Select(pilot);
        Assert.IsType<PilotCallResult.Failure>(Call(player, Describe, pilot.ShipId, capacity, "QA test"));
        Assert.IsType<PilotCallResult.Failure>(Call(staff, Describe, otherPilot.ShipId, capacity, "QA test"));
        Assert.IsType<PilotCallResult.Failure>(Call(staff, Describe, pilot.ShipId, long.MaxValue, "QA test"));

        var ship = Lines(Call(staff, Describe, pilot.ShipId, capacity, "QA test"));
        Assert.Contains("shieldCapacity", ship[0]);
        Assert.Contains("QA test", ship[0]);
        Assert.Equal("Stackable, higher value is better.", ship[1]);
        Assert.Equal("Value:690.0", ship[2]);
        Assert.Equal("Original Value:200.0", ship[3]);
        Assert.Equal("Attribute modification graph:", ship[4]);
        Assert.Contains("Fitting rules applied after the graph yield 690.0.", ship);
        Assert.Contains(ship, line => line.Contains($"item {extender}") && line.Contains("Incoming level 1: Add 400.0"));

        var module = Lines(Call(staff, Describe, extender, (long)DogmaAttributeId.ShieldCapacityBonus, "Outgoing shield modifier"));
        Assert.Contains(module, line => line.Contains($"item {pilot.ShipId}") && line.Contains("Outgoing level 1: Add 400.0"));
        Assert.Equal(690d, Assert.IsType<double>(Reply(Call(staff, Query, pilot.ShipId, capacity))), 10);
        var attributes = Assert.IsType<Dictionary<long, object?>>(Reply(Call(staff, "QueryAllAttributesForItem", pilot.ShipId)));
        Assert.Equal(690d, Assert.IsType<double>(attributes[capacity]), 10);

        fixture.Fitting.SetOnline(fixture.PilotId, pilot.ShipId, extender, false);
        ship = Lines(Call(staff, Describe, pilot.ShipId, capacity, "Extender offline"));
        Assert.Equal("Value:230.0", ship[2]);
        Assert.DoesNotContain(ship, line => line.Contains($"item {extender}") && line.Contains("Incoming level 1: Add 400.0"));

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

        PilotCallResult Call(PilotCallContext context, string method, params object?[] args) =>
            router.Call(context, Service, method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { });

        static object? Reply(PilotCallResult result) =>
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

        static string[] Lines(PilotCallResult result) => Assert.IsType<List<object?>>(Reply(result)).Select(BlueRead.Text).ToArray();
    }
}
