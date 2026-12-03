using Eden.Data.World.Characters;
using Eden.Gameplay.Docking;
using Eden.Infrastructure.Operations;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Transport;
using Eden.Server;
using Eden.Server.Launcher;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class GroupedLoginTests
{
    [Fact]
    public void EmptyGroupedRosterUsesTheAuthoritativeRuleOnItsFirstNativeCreate()
    {
        const long existingAccount = 1000001;
        const long newAccount = 1000003;
        TestClock clock = new();
        using TestWorld world = new(
            clock: clock,
            launcher: new()
            {
                AlphaLoginGroups =
                [
                    [existingAccount, newAccount],
                ],
            }
        );
        TestCatalog.AddSchool(new WorldDatabase(world.Path).CatalogPath, 18, 1, 1, 30001392, 60015159, 601);
        var account = world.Services.GetRequiredService<LauncherStore>().Register(new("FreshGroupedAccount", "test-password"));
        Assert.Equal(newAccount, account.AccountId);
        using var session = new ConnectionAdmission(world.Services.GetRequiredService<PilotGate>());
        session.Enter(account.AccountId);
        using var scope = world.Services.CreateScope();
        using PilotCallContext context = new(
            account.AccountId,
            new(account.UserName, clock.Now, AccountCloneGrade.Omega),
            [],
            pilot => new(world.Store, pilot, clock, new(), world.Objects),
            123,
            SignedSettings.Empty
        );
        var avatar = new BlueInstance("utillib.KeyVal", new Dictionary<string, object?>());
        object?[] args = ["Fresh Group Pilot", 1L, 1L, 0L, 64L, avatar, avatar, 18L, null, null];
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var reply = Assert.IsType<PilotCallResult.Success>(
            router.Call(context, "charUnboundMgr", "CreateCharacterWithDoll", args, _ => { })
        );
        Assert.Equal(Assert.Single(context.Roster).PilotId, Assert.IsType<long>(reply.Reply.ToBlue()));
    }

    [Fact]
    public void NativeGroupedLoginUsesTheIssuedChallengeAndCurrentCloneEntitlements()
    {
        const long firstAccount = 1000001;
        const long secondAccount = 1000002;
        const long firstSession = 110;
        const long secondSession = 111;
        const long laterSession = 112;
        TestClock clock = new();
        LauncherOptions options = new()
        {
            AlphaLoginGroups =
            [
                [firstAccount, secondAccount],
            ],
        };
        using TestWorld world = new(clock: clock, launcher: options);
        var firstPilot = world.Store.FindPilot(firstAccount)!;
        var secondPilot = world.Store.FindPilot(secondAccount)!;
        using (var change = new WorldActionScope(new WorldDatabase(world.Path), new(pilots: [firstPilot.PilotId, secondPilot.PilotId])))
        {
            change.World.Set<Account>().Find(firstAccount)!.CloneGrade = AccountCloneGrade.Omega;
            var timed = change.World.Set<Account>().Find(secondAccount)!;
            timed.CloneGrade = AccountCloneGrade.Alpha;
            timed.OmegaExpiresAt = clock.Now + TimeSpan.TicksPerSecond;
            change.Commit();
        }

        var gate = world.Services.GetRequiredService<PilotGate>();
        var grouped = world.Services.GetRequiredService<IGroupedLogins>();
        using var first = new ConnectionAdmission(gate);
        using var second = new ConnectionAdmission(gate);
        first.Enter(firstAccount);
        second.Enter(secondAccount);
        using var firstScope = world.Services.CreateScope();
        using var secondScope = world.Services.CreateScope();
        var firstRouter = firstScope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var secondRouter = secondScope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using var firstContext = Open(firstAccount, firstSession, firstPilot);
        using var secondContext = Open(secondAccount, secondSession, secondPilot);
        string firstChallenge = NativeChallenge(firstAccount, firstSession);
        string secondChallenge = NativeChallenge(secondAccount, secondSession);
        Assert.NotEqual(firstChallenge, secondChallenge);
        Assert.False(Check(secondRouter, secondContext, firstChallenge));
        Assert.True(Check(firstRouter, firstContext, firstChallenge));
        Assert.Same(PilotCallResult.None, Select(firstRouter, firstContext, firstPilot));
        Assert.True(Check(secondRouter, secondContext, secondChallenge));

        clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        Assert.False(Check(secondRouter, secondContext, secondChallenge));
        Assert.IsType<PilotCallResult.Failure>(Select(secondRouter, secondContext, secondPilot));
        first.Dispose();
        Assert.True(Check(secondRouter, secondContext, secondChallenge));
        Assert.Same(PilotCallResult.None, Select(secondRouter, secondContext, secondPilot));

        second.Dispose();
        using var reconnect = new ConnectionAdmission(gate);
        reconnect.Enter(secondAccount);
        using var laterContext = Open(secondAccount, laterSession, secondPilot);
        Assert.False(Check(secondRouter, laterContext, secondChallenge));
        Assert.Same(PilotCallResult.None, Select(secondRouter, laterContext, secondPilot));

        PilotCallContext Open(long account, long session, DockedPilot pilot) =>
            new(
                account,
                pilot.Account,
                [pilot],
                selected => new(world.Store, selected, clock, new(), world.Objects),
                session,
                SignedSettings.Empty
            );

        string NativeChallenge(long account, long session)
        {
            var reply = new LoginSession(account, session, ComputerHash: grouped.Challenge(account, session));
            string token = BlueRead.Text(BlueRead.Fields(BlueMarshal.Decode(reply.EncodeReply()))["computer_hash"]);
            Assert.Equal(64, token.Length);
            return token;
        }

        static bool Check(PilotCallRouter router, PilotCallContext context, string token)
        {
            var result = router.Call(
                context,
                "multiLoginBlocker",
                "Login",
                BlueMarshal.Decode(BlueMarshal.Encode(new object?[] { token })),
                _ => { }
            );
            return Assert.IsType<bool>(Assert.IsType<PilotCallResult.Success>(result).Reply.ToBlue());
        }

        static PilotCallResult Select(PilotCallRouter router, PilotCallContext context, DockedPilot pilot) =>
            router.Call(context, "charUnboundMgr", "SelectCharacterID", new object?[] { pilot.PilotId }, _ => { });
    }
}
