using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Maps;

public sealed class CorporationMapTests
{
    [Fact]
    public void CorporationMapShowsOnlyCurrentOnlineMembersInKnownSpace()
    {
        const int Perimeter = 30000144;
        using TestWorld world = new(liveWorld: true);
        CorporationAdministrationTests.CreateAndJoin(world);
        using CorporationTestClient ceo = new(world, 1000001);
        long ceoId = ceo.Context.Pilot.PilotId;
        long ceoSystem = ceo.Context.Pilot.SystemId;
        Assert.Equal(new object?[] { ceoId, ceoSystem }, BlueRead.Tuple(Assert.Single(Rows(ceo)), 2));

        using CorporationTestClient member = new(world, 1000002);
        var pilot = member.Context.Pilot;
        var presence = world.Services.GetRequiredService<IHumanPresence>();
        using var duplicate = presence.Select(pilot.PilotId, pilot.SystemId);
        world.Store.SetPosition(pilot.ShipId, SpacePosition.Zero, Perimeter);
        using (var metrics = SessionPerformance.Begin("corporation map presence", _ => { }, force: true)!)
        {
            Assert.Collection(
                Rows(member),
                row => Assert.Equal(new object?[] { ceoId, ceoSystem }, BlueRead.Tuple(row, 2)),
                row => Assert.Equal(new object?[] { pilot.PilotId, (long)Perimeter }, BlueRead.Tuple(row, 2))
            );
            Assert.Equal(0, metrics.Commands);
            Assert.Equal(0, metrics.Connections);
            Assert.Equal(0, metrics.FittingCalculations);
        }
        world.Store.SetPosition(pilot.ShipId, SpacePosition.Zero, AbyssalRules.FirstSystem);
        Assert.Equal(new object?[] { ceoId, ceoSystem }, BlueRead.Tuple(Assert.Single(Rows(ceo)), 2));

        world.Store.SetPosition(pilot.ShipId, null);
        world.Services.GetRequiredService<ICorporationMembership>().Remove(ceoId, pilot.PilotId);
        Assert.Equal(new object?[] { ceoId, ceoSystem }, BlueRead.Tuple(Assert.Single(Rows(ceo)), 2));
        Assert.Empty(Rows(member));
        Assert.IsType<PilotCallResult.Failure>(member.CallService("map", "GetMyExtraMapInfo", [ceoId]));
        Assert.IsType<PilotCallResult.Failure>(
            member.CallService("map", "GetMyExtraMapInfo", [], new() { ["corporationID"] = ceo.Context.Pilot.CorpId })
        );
        member.Context.LogOff();
        Assert.Same(PilotCallResult.Unsupported, member.CallService("map", "GetMyExtraMapInfo", []));
    }

    private static List<object?> Rows(CorporationTestClient client)
    {
        var reply = Assert.IsType<PilotCallResult.Success>(client.CallService("map", "GetMyExtraMapInfo", []));
        var rowset = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(reply.Reply)));
        Assert.Equal("eve.common.script.sys.rowset.Rowset", rowset.Name);
        var fields = BlueRead.Fields(rowset.State);
        Assert.Equal(new[] { "characterID", "locationID" }, Assert.IsType<List<object?>>(fields["header"]).Select(BlueMarshal.Text));
        return Assert.IsType<List<object?>>(fields["lines"]);
    }
}
