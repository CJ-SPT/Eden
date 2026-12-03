using Eden.Gameplay.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class CharacterReadTests
{
    [Fact]
    public void PetitionCharacterListReadsOnlyTheAuthenticatedRosterAtSelection()
    {
        using TestWorld world = new(liveWorld: true);
        var pilots = world.Services.GetRequiredService<IPilotLookup>();
        var owned = Assert.Single(pilots.ListPilots(1000001));
        var other = Assert.Single(pilots.ListPilots(1000002));
        using var scope = world.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using PilotCallContext context = new(
            1000001,
            owned.Account,
            [other],
            p => new(world.Store, p, TimeProvider.System, new(), world.Objects),
            42,
            SignedSettings.Empty
        );

        var reply = Assert.IsType<PilotCallResult.Success>(Call([])).Reply;
        var row = Assert.IsType<BlueInstance>(Assert.Single(Assert.IsType<List<object?>>(BlueMarshal.Decode(BlueMarshal.Encode(reply)))));
        var fields = BlueRead.Fields(row.State);
        Assert.Equal(owned.PilotId, fields["characterID"]);
        Assert.Equal(owned.Name, BlueMarshal.Text(fields["characterName"]));
        Assert.IsType<PilotCallResult.Failure>(Call([other.PilotId]));

        context.Select(owned);
        Assert.Same(PilotCallResult.Unsupported, Call([]));

        PilotCallResult Call(object?[] args) => router.Call(context, "charUnboundMgr", "GetCharacterInfo", args, _ => { });
    }

    [Fact]
    public void SignedSettingsReadReturnsTheLoginExpressionAfterSelection()
    {
        using TestWorld world = new();
        var pilot = world.Store.FindPilot(1000001)!;
        using var scope = world.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        SignedSettings signed = new([1, 2, 3], [4, 5, 6]);
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(world.Store, p, TimeProvider.System, new(), world.Objects),
            42,
            signed
        );

        Assert.Same(PilotCallResult.Unsupported, Call([]));
        context.Select(pilot);
        var reply = Assert.IsType<PilotCallResult.Success>(Call([])).Reply;
        Assert.Same(signed, reply);
        Assert.Equal(BlueMarshal.Encode(signed), BlueMarshal.Encode(reply));
        Assert.IsType<PilotCallResult.Failure>(Call([1L]));

        PilotCallResult Call(object?[] args) => router.Call(context, "charMgr", "GetSettingsInfo", args, _ => { });
    }
}
