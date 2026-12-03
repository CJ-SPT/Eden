using Eden.Gameplay.Configuration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Transport;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class MissionDialogStyleTests
{
    [Fact]
    public async Task ProgrammerChangesCareerDialogPresentationForIdleSessionsAndCheckpoint()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock, simulationObjects: false);
        WorldDatabase database = new(fixture.Path);
        using var controller = fixture.Services.CreateScope();
        var router = controller.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var styles = controller.ServiceProvider.GetRequiredService<IMissionDialogStyle>();
        var pilot = fixture.Store.FindPilot(1000001)!;
        using var programmer = Context(PilotRole.Programmer);
        using var qa = Context(PilotRole.QualityAssurance);
        string setting = MissionDialogStyleHandler.SettingName;

        using (LiveWorld world = new(database, clock, combatObjects: false, simulationObjects: false))
        using (var observer = fixture.Services.CreateScope())
        {
            var session = observer.ServiceProvider.GetRequiredService<IPilotSession>();
            var baseline = styles.Observe();
            Assert.Null(baseline.Override);
            Assert.DoesNotContain(setting, Read());
            Assert.IsType<PilotCallResult.Failure>(Set(qa, setting, "0"));
            Assert.IsType<PilotCallResult.Failure>(Set(programmer, "hide_player_bounties", "0"));
            Assert.IsType<PilotCallResult.Failure>(Set(programmer, setting, 0L));
            Assert.False(baseline.Changed.IsCompleted);

            var incoming = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var pushed = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var watching = session.RunAsync(
                () => incoming.Task,
                notification =>
                {
                    pushed.TrySetResult(notification);
                    return Task.CompletedTask;
                },
                _ => { },
                1000001,
                41,
                SignedSettings.Empty,
                CancellationToken.None
            );
            try
            {
                Assert.Same(PilotCallResult.None, Set(programmer, setting, "0"));
                Assert.True(baseline.Changed.IsCompletedSuccessfully);
                Assert.Equal("0", BlueRead.Text(Read()[setting]));

                var packet = Assert.IsType<BlueInstance>(await pushed.Task.WaitAsync(TimeSpan.FromSeconds(5)));
                Assert.EndsWith(".Notification", packet.Name);
                var state = BlueRead.Tuple(packet.State, 14);
                Assert.Equal("OnGlobalConfigUpdated", BlueRead.Tuple(Assert.IsType<BlueInstance>(state[2]).State, 4)[1]);
                Assert.Equal(1000001L, state[3]);
                var payload = BlueRead.Tuple(BlueRead.Tuple(state[4], 1)[0], 2);
                var message = BlueRead.Tuple(BlueMarshal.Decode(BlueRead.Bytes(payload[1])), 2);
                var args = BlueRead.Tuple(BlueRead.Tuple(message[1], 2)[1], 2);
                Assert.Equal("new_mission_giver_enabled", BlueRead.Text(args[0]));
                Assert.Equal("0", BlueRead.Text(args[1]));
            }
            finally
            {
                incoming.SetException(new EndOfStreamException());
                await Assert.ThrowsAsync<EndOfStreamException>(() => watching);
            }

            var changed = styles.Observe();
            Assert.False(changed.Override);
            Assert.Same(PilotCallResult.None, Set(programmer, setting, "0"));
            Assert.False(changed.Changed.IsCompleted);
            await world.FlushAsync();
        }

        using (LiveWorld reopened = new(database, clock, combatObjects: false, simulationObjects: false))
        {
            Assert.Equal("0", BlueRead.Text(Read()[setting]));
            var loginConfig = new ClientGlobalConfiguration(MissionDialogStyle: styles.Observe().Override);
            Assert.Equal("0", BlueRead.Text(BlueRead.Fields(loginConfig.ToBlue())[setting]));
            Assert.Same(PilotCallResult.None, Set(programmer, setting, "1"));
            Assert.Equal("1", BlueRead.Text(Read()[setting]));
            Assert.Equal(1L, Read()["hide_player_bounties"]);
        }

        PilotCallContext Context(PilotRole role) =>
            new(1000001, pilot.Account, [pilot], p => new(fixture.Store, p, clock, new(), []), 42, SignedSettings.Empty)
            {
                Roles = (long)role,
            };

        PilotCallResult Set(PilotCallContext context, string key, object value) =>
            router.Call(
                context,
                "machoNet",
                "SetGlobalConfigValue",
                Array.Empty<object?>(),
                _ => { },
                new() { ["key"] = key, ["value"] = value }
            );

        Dictionary<string, object?> Read()
        {
            var result = router.Call(programmer, "machoNet", "GetGlobalConfig", Array.Empty<object?>(), _ => { });
            var model = Assert.IsType<PilotCallResult.Success>(result).Reply;
            return BlueRead.Fields(BlueMarshal.Decode(BlueMarshal.Encode(model)));
        }
    }
}
