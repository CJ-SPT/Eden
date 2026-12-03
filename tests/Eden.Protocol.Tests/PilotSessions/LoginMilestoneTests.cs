using Eden.Gameplay.Market;
using Eden.Gameplay.Redemption;
using Eden.Protocol.Flight;
using Eden.Protocol.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Redemption;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Server;
using Eden.World.Docking;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class LoginMilestoneTests
{
    private const long Account = 1000001;
    private const long Pilot = 90000001;
    private const long Reward = LoginMilestone.RewardIsk * MarketDefinitions.CentsPerIsk;

    [Fact]
    public async Task NativeLoginMilestonePersistsOnlyOnlineTimeAndCreditsAnAccountOnce()
    {
        TestClock clock = new(new DateTimeOffset(2026, 12, 3, 17, 0, 0, TimeSpan.Zero));
        using TestWorld fixture = new(clock: clock, liveWorld: true, simulationObjects: false);
        long initial;
        using (Client first = new(fixture.Services, Account, 17))
        {
            var wallet = fixture.Services.GetRequiredService<IPilotWalletReader>();
            initial = wallet.Balance(Pilot);
            Assert.IsType<PilotCallResult.Failure>(first.Call("ProcessCharacterLogon", [1L]));
            Assert.Same(PilotCallResult.None, first.Call("ProcessCharacterLogon", []));
            Assert.Equal(clock.Now + LoginMilestone.Duration, Timer(first));
            Assert.Same(PilotCallResult.None, first.Call("ProcessCharacterLogon", []));
            Assert.Equal(clock.Now + LoginMilestone.Duration, Timer(first));
            clock.Seconds += 2 * 60;
            Assert.Same(PilotCallResult.None, first.Call("ClaimRewards", [1L]));
            Assert.Equal(initial, wallet.Balance(Pilot));
            clock.Seconds += 58 * 60;

            // Abrupt shutdown resumes the online portion captured while the original lease was still live.
            await fixture.Services.GetRequiredService<LiveWorld>().FlushAsync();
        }
        fixture.Services.Dispose();
        clock.Seconds += 2 * 24 * 60 * 60;

        using (var services = ServerServices.Build(new(fixture.Path), clock, liveWorld: true, simulationObjects: false))
        {
            using (Client resumed = new(services, Account, 18))
            {
                Assert.Same(PilotCallResult.None, resumed.Call("ProcessCharacterLogon", []));
                Assert.Equal(clock.Now + TimeSpan.TicksPerHour, Timer(resumed));
                clock.Seconds += 15 * 60;
                resumed.Leave();
            }
            clock.Seconds += 3 * 60 * 60;
            using Client previous = new(services, Account, 19);
            Assert.Same(PilotCallResult.None, previous.Call("ProcessCharacterLogon", []));
            Assert.Equal(clock.Now + 45 * TimeSpan.TicksPerMinute, Timer(previous));
            clock.Seconds += 15 * 60;
            using Client current = new(services, Account, 20);
            Assert.Same(PilotCallResult.None, current.Call("ProcessCharacterLogon", []));
            Assert.Equal(clock.Now + 30 * TimeSpan.TicksPerMinute, Timer(current));
            previous.Leave(); // An older session cannot stop the new account lease.

            using Client other = new(services, 1000002, 21);
            Assert.Same(PilotCallResult.None, other.Call("ProcessCharacterLogon", []));
            Assert.Equal(clock.Now + LoginMilestone.Duration, Timer(other));
            Assert.False(services.GetRequiredService<IAccountLoginMilestone>().Claim(Account, 90000002, 20));

            var wallet = services.GetRequiredService<IPilotWalletReader>();
            clock.Milliseconds += 30 * 60 * 1000 - 1;
            current.Advance();
            Assert.Empty(current.Context.Notifications.OfType<LoginMilestoneAchieved>());
            Assert.IsType<PilotCallResult.Failure>(current.Call("ClaimRewards", [2L]));
            Assert.Same(PilotCallResult.None, current.Call("ClaimRewards", [1L]));
            Assert.Equal(initial, wallet.Balance(Pilot));

            clock.Milliseconds++;
            current.Advance();
            current.Advance();
            var achievement = Assert.Single(current.Context.Notifications.OfType<LoginMilestoneAchieved>());
            Assert.Equal(new object?[] { 1L, 500_000L }, BlueRead.Tuple(RoundTrip(achievement.Arguments), 2));
            Assert.Same(PilotCallResult.None, current.Call("ClaimRewards", [1L]));
            Assert.Same(PilotCallResult.None, current.Call("ClaimRewards", [1L]));
            Assert.Equal(initial + Reward, wallet.Balance(Pilot));
            var balance = Assert.Single(current.Context.Notifications.OfType<AccountBalanceChanged>());
            Assert.Equal((initial + Reward) / (double)MarketDefinitions.CentsPerIsk, balance.Balance);
            var entry = Assert.Single(wallet.Journal(Pilot).ServicePayments!, row => row.Kind == WalletEntryType.LoginMilestoneReward);
            Assert.Equal(Reward, entry.AmountCents);
            Assert.Equal(initial + Reward, entry.BalanceCents);
            Assert.Equal(clock.Now, entry.Time);
            Assert.Same(PilotCallResult.None, other.Call("ClaimRewards", [1L]));
            Assert.Empty(wallet.Journal(90000002).ServicePayments!);
            other.Leave();
            await services.GetRequiredService<LiveWorld>().FlushAsync();
        }

        using var restored = ServerServices.Build(new(fixture.Path), clock, liveWorld: true, simulationObjects: false);
        using Client final = new(restored, Account, 22);
        Assert.Same(PilotCallResult.None, final.Call("ProcessCharacterLogon", []));
        Assert.Empty(final.Context.Notifications);
        Assert.Same(PilotCallResult.None, final.Call("ClaimRewards", [1L]));
        Assert.Equal(initial + Reward, restored.GetRequiredService<IPilotWalletReader>().Balance(Pilot));
    }

    private static long Timer(Client client) =>
        Assert.IsType<long>(
            BlueRead.Tuple(RoundTrip(Assert.Single(client.Context.Notifications.OfType<LoginMilestoneTimerStarted>()).Arguments), 1)[0]
        );

    private static object? RoundTrip(object? value) => BlueMarshal.Decode(BlueMarshal.Encode(value));

    private sealed class Client : IDisposable
    {
        private readonly IServiceScope _scope;
        private readonly PilotCallRouter _router;
        private readonly LoginMilestoneMonitor _monitor;
        internal PilotCallContext Context { get; }

        internal Client(IServiceProvider services, long account, long session)
        {
            _scope = services.CreateScope();
            var provider = _scope.ServiceProvider;
            var pilot = provider.GetRequiredService<SqliteWorld>().FindPilot(account)!;
            Context = new(
                account,
                pilot.Account,
                [pilot],
                provider.GetRequiredService<FlightSessionFactory>().Create,
                session,
                SignedSettings.Empty
            );
            Context.Select(pilot);
            _router = provider.GetRequiredService<PilotCallRouter>();
            _monitor = provider.GetRequiredService<LoginMilestoneMonitor>();
        }

        internal PilotCallResult Call(string method, object?[] args) =>
            _router.Call(Context, "milestoneMgr", method, RoundTrip(args), _ => { });

        internal void Advance() => _monitor.Advance(Context);

        internal void Leave() => _monitor.Leave(Context);

        public void Dispose()
        {
            Context.Dispose();
            _scope.Dispose();
        }
    }
}
