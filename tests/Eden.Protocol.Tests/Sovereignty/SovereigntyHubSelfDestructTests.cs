using Eden.Data.World.Structures;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Structures;
using Eden.Protocol.Flight;
using Eden.Protocol.Notifications;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;
using static Eden.Protocol.Tests.Sovereignty.SovereigntyCaptureFixture;

namespace Eden.Protocol.Tests.Sovereignty;

public sealed class SovereigntyHubSelfDestructTests
{
    private const string Start = "CmdSelfDestructStructure";
    private const string Abort = "CmdAbortSelfDestructStructure";

    [Fact]
    public async Task NativeHubCountdownChecksDirectorAndRangeThenSurvivesRestart()
    {
        using SovereigntyCaptureFixture fixture = new();
        long hub = SovereigntyUpgradeTests.Claim(fixture);
        var structure = fixture.Live.Economy.Inspect(world => world.Set<SavedStructure>().Find(hub)!);
        var nearby = new SpacePosition(structure.X + 1000, structure.Y, structure.Z);
        var distant = new SpacePosition(structure.X + 100_000, structure.Y, structure.Z);
        var services = fixture.World.Services;

        fixture.Position(nearby, OtherPilotId);
        Assert.Contains("director", Assert.IsType<PilotCallResult.Failure>(Call(Start, [hub], 1000002)).Message);
        fixture.Position(distant);
        Assert.Contains("range", Assert.IsType<PilotCallResult.Failure>(Call(Start, [hub])).Message);
        Assert.Null(fixture.Entosis.Hub(SystemId)!.SelfDestructAt);

        fixture.Position(nearby);
        Assert.IsType<PilotCallResult.Failure>(Call(Start, [hub, 1L]));
        AssertFirstBoundCall(Start);
        long deadline = fixture.Clock.Now + SovereigntyHubSelfDestructRules.Countdown;
        Assert.Equal(deadline, fixture.Entosis.Hub(SystemId)!.SelfDestructAt);
        var contacts = services.GetRequiredService<IStructureContacts>().Contacts(SystemId);
        var slim = Assert.IsType<BlueInstance>(RoundTrip(new StaticSlimItem(Assert.Single(contacts, body => body.Id == hub))));
        Assert.Equal(deadline, BlueRead.Fields(slim.State)["selfDestructTime"]);

        fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        Assert.Same(PilotCallResult.None, Call(Start, [hub]));
        Assert.Equal(deadline, fixture.Entosis.Hub(SystemId)!.SelfDestructAt);
        var requested = Notice(services, InboxNotificationType.SovereigntySelfDestructRequested);
        var fields = WireFields(requested);
        Assert.Equal((long)EntosisRules.HubTypeId, fields["structureTypeID"]);
        Assert.Equal((long)SystemId, fields["solarSystemID"]);
        Assert.Equal(PilotId, fields["charID"]);
        Assert.NotEmpty(BlueRead.Text(fields["corpName"]));
        Assert.Equal(deadline, fields["destructTime"]);
        Assert.DoesNotContain(
            services.GetRequiredService<IPilotInbox>().Read(OtherPilotId, new(Group: InboxGroup.Sovereignty)),
            item => item.Type == InboxNotificationType.SovereigntySelfDestructRequested
        );

        AssertFirstBoundCall(Abort);
        Assert.Same(PilotCallResult.None, Call(Abort, [hub]));
        Assert.Null(fixture.Entosis.Hub(SystemId)!.SelfDestructAt);
        fields = WireFields(Notice(services, InboxNotificationType.SovereigntySelfDestructCancelled));
        Assert.Equal(PilotId, fields["charID"]);
        Assert.False(fields.ContainsKey("destructTime"));

        Assert.Same(PilotCallResult.None, Call(Start, [hub]));
        deadline = fixture.Clock.Now + SovereigntyHubSelfDestructRules.Countdown;
        await fixture.Live.FlushAsync();
        services.Dispose();
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - fixture.Clock.Now - 1));
        using var reopened = Eden.Server.ServerServices.Build(new(fixture.World.Path), fixture.Clock, liveWorld: true);
        var entosis = reopened.GetRequiredService<IPilotEntosis>();
        var sovereignty = reopened.GetRequiredService<ISovereignty>();
        entosis.AdvanceAll();
        Assert.Equal(deadline, entosis.Hub(SystemId)!.SelfDestructAt);
        Assert.Equal(hub, sovereignty.Read(SystemId)!.HubId);

        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        entosis.AdvanceAll();
        entosis.AdvanceAll();
        Assert.Null(sovereignty.Read(SystemId));
        Assert.Null(entosis.Hub(SystemId));
        var destroyed = reopened.GetRequiredService<LiveWorld>().Economy.Inspect(world => world.Set<SavedStructure>().Find(hub)!);
        Assert.Equal(StructureState.Destroyed, destroyed.State);
        Assert.Equal(deadline, destroyed.StateStartedAt);
        Assert.Equal(new SovereigntyOwnershipChange(SystemId, null, fixture.AllianceId, deadline), sovereignty.RecentOwnershipChanges()[0]);
        var finished = Notice(reopened, InboxNotificationType.SovereigntySelfDestructFinished);
        Assert.Equal(deadline, finished.Created);
        Assert.Equal(2, WireFields(finished).Count);

        void AssertFirstBoundCall(string method)
        {
            object?[] embedded = [method, new object?[] { hub }, new Dictionary<string, object?>()];
            var result = Assert.IsType<PilotCallResult.Success>(Call("MachoBindObject", [(long)SystemId, embedded]));
            Assert.Null(RoundTrip(Assert.IsType<BoundPilotReply>(result.Reply).Reply));
        }

        PilotCallResult Call(string method, object?[] arguments, long account = 1000001)
        {
            using var scope = services.CreateScope();
            var pilot = fixture.World.Store.FindPilot(account)!;
            using PilotCallContext context = new(
                account,
                pilot.Account,
                [pilot],
                selected => scope.ServiceProvider.GetRequiredService<FlightSessionFactory>().Create(selected),
                1,
                SignedSettings.Empty
            );
            context.Select(pilot);
            context.Flight.Snapshot();
            context.Flight.RefreshStructures(services.GetRequiredService<IStructureContacts>().Contacts(SystemId));
            return scope
                .ServiceProvider.GetRequiredService<PilotCallRouter>()
                .Call(context, "beyonce", method, RoundTrip(arguments), _ => { });
        }
    }

    private static InboxNotification Notice(IServiceProvider services, InboxNotificationType type) =>
        Assert.Single(
            services.GetRequiredService<IPilotInbox>().Read(PilotId, new(Group: InboxGroup.Sovereignty)),
            item => item.Type == type
        );

    private static IDictionary<string, object?> WireFields(InboxNotification notification) =>
        BlueRead.Fields(BlueRead.Tuple(RoundTrip(new InboxNotificationReceived(notification).Arguments), 5)[4]);

    private static object? RoundTrip(object? value) => BlueMarshal.Decode(BlueMarshal.Encode(value));
}
