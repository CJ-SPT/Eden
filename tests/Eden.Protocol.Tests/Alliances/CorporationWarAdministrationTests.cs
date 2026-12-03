using Eden.Gameplay.Corporations;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Corporations;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;
using static Eden.Protocol.Tests.Alliances.AllianceCreationTests;

namespace Eden.Protocol.Tests.Alliances;

public sealed class CorporationWarAdministrationTests
{
    [Fact]
    public async Task NativeWarAdministrationAppliesOnlyAuthorizedResidentChanges()
    {
        TestClock clock = new();
        using TestWorld world = new(clock: clock, liveWorld: true);
        int attacker = Corporation(world);
        int defender = Corporation(world, Other, "Defending Corporation", "DEFC");
        CorporationWarTests.SeedHeadquarters(world, attacker, defender);
        AllianceBillingTests.Fund(world, attacker, CorporationWarRules.WeeklyFeeCents);
        long allyPilot = CorporationWarNegotiationWireTests.CreateAlly(world);
        using CorporationTestClient ordinary = new(world, 1000001);
        using CorporationTestClient operatorClient = new(world, 1000001, roles: PilotRole.GameMasterLow);
        using CorporationTestClient allyClient = new(world, 1000002, allyPilot, PilotRole.GameMasterLow);
        var wars = world.Services.GetRequiredService<ICorporationWars>();
        var live = world.Services.GetRequiredService<LiveWorld>();
        int ally = allyClient.Context.Pilot.CorpId;
        var war = wars.Declare(Ceo, defender, CorporationWarTests.Headquarters, false);
        long id = war.Id;
        long declaration = clock.Now - CorporationWarRules.Warmup;

        Assert.Same(PilotCallResult.Unsupported, ordinary.CallService("warRegistry", "GMSetDeclareTime", [id, declaration]));
        Assert.IsType<PilotCallResult.Failure>(allyClient.CallService("warRegistry", "GMSetDeclareTime", [id, declaration]));
        Assert.IsType<PilotCallResult.Failure>(operatorClient.CallService("warRegistry", "GMSetDeclareTime", [id, long.MaxValue]));
        Assert.Equal(war.DeclaredAt, wars.War(id)!.DeclaredAt);
        Assert.Same(PilotCallResult.None, operatorClient.CallService("warRegistry", "GMSetDeclareTime", [id, declaration]));
        var started = wars.War(id)!;
        Assert.Equal((declaration, clock.Now, war.BillId), (started.DeclaredAt, started.StartsAt, started.BillId));

        Assert.IsType<PilotCallResult.Failure>(
            allyClient.CallService("warRegistry", "GMJoinDefender", [id, (long)attacker, (long)defender])
        );
        var join = new object?[] { id, (long)attacker, (long)ally };
        Assert.Same(PilotCallResult.None, allyClient.CallService("warRegistry", "GMJoinDefender", join));
        Assert.Same(PilotCallResult.None, allyClient.CallService("warRegistry", "GMJoinDefender", join));
        var joined = Assert.Single(wars.War(id)!.Allies);
        Assert.Equal(clock.Now + CorporationWarRules.AllyWarmup, joined.StartsAt);
        bool ActiveAgainstAlly() => live.Economy.Inspect(view => CorporationWarStore.HasActiveWar(view, attacker, ally, clock.Now));
        Assert.False(ActiveAgainstAlly());

        var adjustment = new object?[] { id, (long)ally };
        Assert.IsType<PilotCallResult.Failure>(operatorClient.CallService("warRegistry", "GMActivateDefender", adjustment));
        Assert.Same(PilotCallResult.None, allyClient.CallService("warRegistry", "GMActivateDefender", adjustment));
        Assert.True(ActiveAgainstAlly());
        Assert.Same(
            PilotCallResult.None,
            allyClient.CallService("warRegistry", "GMExtendAllyContract", [id, (long)ally, CorporationWarRules.BillingPeriod])
        );
        Assert.Equal(joined.EndsAt + CorporationWarRules.BillingPeriod, Assert.Single(wars.War(id)!.Allies).EndsAt);
        Assert.Same(PilotCallResult.None, allyClient.CallService("warRegistry", "GMDeactivateDefender", adjustment));
        Assert.False(ActiveAgainstAlly());

        long finish = clock.Now + TimeSpan.TicksPerHour;
        Assert.IsType<PilotCallResult.Failure>(allyClient.CallService("warRegistry", "GMSetWarFinishTime", [id, finish]));
        Assert.Same(PilotCallResult.None, operatorClient.CallService("warRegistry", "GMSetWarFinishTime", [id, finish]));
        Assert.Equal(finish, wars.War(id)!.EndsAt);
        Assert.Same(
            PilotCallResult.None,
            operatorClient.CallService("warRegistry", "GMSetWarFinishTime", [id, clock.Now - TimeSpan.TicksPerDay])
        );
        Assert.Equal(clock.Now, wars.War(id)!.EndsAt);
        Assert.False(live.Economy.Inspect(view => CorporationWarStore.HasActiveWar(view, attacker, defender, clock.Now)));

        await live.FlushAsync();
        world.Services.Dispose();
        using var reopened = ServerServices.Build(new(world.Path), clock, liveWorld: true);
        var saved = reopened.GetRequiredService<ICorporationWars>().War(id)!;
        Assert.Equal((long?)clock.Now, saved.EndsAt);
        Assert.Equal(CorporationWarEndReason.Retracted, saved.ReasonEnded);
        Assert.Empty(saved.Allies);
    }

    [Fact]
    public void NativeOrganizationUnbindReleasesOnlyItsConnectionReference()
    {
        using TestWorld world = new(liveWorld: true);
        int owner = Corporation(world);
        using CorporationTestClient client = new(world, 1000001);
        using CorporationTestClient independent = new(world, 1000001);
        var router = client.Services.GetRequiredService<PilotCallRouter>();
        var independentRouter = independent.Services.GetRequiredService<PilotCallRouter>();
        object?[] address = [1L, (long)PilotLogin.NodeId, null, null];
        object?[] warArgs = [new object?[] { (long)owner, true }, null];
        object?[] corporationArgs = [(long)owner, null];
        var corporation = Bind(client, "corpRegistry", corporationArgs);
        var war = Bind(client, "warRegistry", warArgs);
        var independentWar = Bind(independent, "warRegistry", warArgs);
        string boundService = router.ResolveService(client.Context, address, war.Reference.Id);
        Assert.Equal("warRegistry", boundService);
        Assert.IsType<PilotCallResult.Failure>(client.CallService(boundService, "UnBind", [1L]));
        Assert.Equal(boundService, router.ResolveService(client.Context, address, war.Reference.Id));
        Assert.Same(PilotCallResult.None, client.CallService(boundService, "UnBind", []));
        Assert.Equal("unknown binding", router.ResolveService(client.Context, address, war.Reference.Id));
        Assert.Equal("warRegistry", independentRouter.ResolveService(independent.Context, address, independentWar.Reference.Id));
        Assert.Equal("corpRegistry", router.ResolveService(client.Context, address, corporation.Reference.Id));

        var rebound = Bind(client, "warRegistry", warArgs);
        Assert.NotEqual(war.Reference.Id, rebound.Reference.Id);
        string corporationService = router.ResolveService(client.Context, address, corporation.Reference.Id);
        Assert.Same(PilotCallResult.None, client.CallService(corporationService, "UnBind", []));
        Assert.Equal("unknown binding", router.ResolveService(client.Context, address, corporation.Reference.Id));
        Assert.Equal("warRegistry", router.ResolveService(client.Context, address, rebound.Reference.Id));
    }

    private static BoundPilotReply Bind(CorporationTestClient client, string service, object?[] args) =>
        Assert.IsType<BoundPilotReply>(Assert.IsType<PilotCallResult.Success>(client.CallService(service, "MachoBindObject", args)).Reply);
}
