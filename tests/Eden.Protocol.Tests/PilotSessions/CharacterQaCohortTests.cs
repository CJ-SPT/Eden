using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class CharacterQaCohortTests
{
    private const long Account = 1000001;
    private const long OtherAccount = 1000002;
    private const string Method = "GetCohortsForCharacter";

    [Fact]
    public void NativeCharacterCohortsShowOnlyTheSelectedCharactersConfiguredQaAssignments()
    {
        var clock = new TestClock();
        using TestWorld fixture = new(clock: clock);
        WorldDatabase database = new(fixture.Path);
        TestCatalog.AddSchool(database.CatalogPath, 18, 1, 1, 30001392, 60015159, 601);
        long pilot = fixture.Store.FindPilot(Account)!.PilotId;
        long otherPilot = fixture.Store.FindPilot(OtherAccount)!.PilotId;
        long sibling = fixture
            .Services.GetRequiredService<ICharacterCreation>()
            .Create(Account, new("Second QA Pilot", 1, 1, 1, 64, [1], [2], 18));
        var settings = CharacterQaCohortOptions.Read(
            $$"""
            [
                {"AccountId":{{Account}},"PilotId":{{pilot}},"Cohorts":[2,1,2]},
                {"AccountId":{{Account}},"PilotId":{{sibling}},"Cohorts":[2]},
                {"AccountId":{{Account}},"PilotId":{{otherPilot}},"Cohorts":[1]}
            ]
            """
        );
        Assert.True(settings.Enabled);
        Assert.False(CharacterQaCohortOptions.Read(null).Enabled);
        Assert.Throws<InvalidDataException>(() =>
            CharacterQaCohortOptions.Read($$"""[{"AccountId":{{Account}},"PilotId":{{pilot}},"Cohorts":[2026]}]""")
        );

        using (var host = ServerServices.Build(database, clock, liveWorld: true, characterQaCohorts: settings))
        {
            _ = host.GetRequiredService<LiveWorld>();
            using var scope = host.CreateScope();
            var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            using var context = Connection(host, Account);
            Assert.Same(PilotCallResult.Unsupported, Call(router, context));
            Select(router, context, pilot);
            Assert.Equal(new long[] { 1, 2 }, Read(Call(router, context)));
            Assert.Equal(new long[] { 1, 2 }, Read(Call(router, context)));
            Assert.IsType<PilotCallResult.Failure>(Call(router, context, [sibling]));
            Assert.IsType<PilotCallResult.Failure>(Call(router, context, keywords: new() { ["characterID"] = otherPilot }));

            context.LogOff();
            Select(router, context, sibling);
            Assert.Equal(new long[] { 2 }, Read(Call(router, context)));

            using var otherScope = host.CreateScope();
            var otherRouter = otherScope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            using var other = Connection(host, OtherAccount);
            Select(otherRouter, other, otherPilot);
            Assert.Empty(Read(Call(otherRouter, other)));
            Assert.Throws<InvalidDataException>(() => host.GetRequiredService<IPilotQaCohorts>().Read(Account, otherPilot));
        }

        using var disabled = ServerServices.Build(database, clock, liveWorld: true, characterQaCohorts: CharacterQaCohortOptions.Disabled);
        _ = disabled.GetRequiredService<LiveWorld>();
        using var disabledScope = disabled.CreateScope();
        var disabledRouter = disabledScope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using var reopened = Connection(disabled, Account);
        Select(disabledRouter, reopened, pilot);
        Assert.Same(PilotCallResult.Unsupported, Call(disabledRouter, reopened));
    }

    private static PilotCallContext Connection(IServiceProvider host, long account)
    {
        var pilots = host.GetRequiredService<IPilotLookup>();
        return new(
            account,
            pilots.ReadAccount(account),
            pilots.ListPilots(account),
            host.GetRequiredService<FlightSessionFactory>().Create,
            account,
            SignedSettings.Empty
        );
    }

    private static void Select(PilotCallRouter router, PilotCallContext context, long pilot) =>
        Assert.Same(PilotCallResult.None, router.Call(context, "charUnboundMgr", "SelectCharacterID", new object?[] { pilot }, _ => { }));

    private static PilotCallResult Call(
        PilotCallRouter router,
        PilotCallContext context,
        object?[]? args = null,
        Dictionary<string, object?>? keywords = null
    ) => router.Call(context, "charMgr", Method, BlueMarshal.Decode(BlueMarshal.Encode(args ?? [])), _ => { }, keywords);

    private static IEnumerable<long> Read(PilotCallResult result) =>
        Assert
            .IsType<List<object?>>(BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply)))
            .Select(Assert.IsType<long>);
}
