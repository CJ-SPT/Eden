using Eden.Protocol.Characters;
using Eden.Protocol.Combat;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Redemption;
using Eden.Protocol.Serialization;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class TypedCallResultTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RouterSeparatesNativeCacheMetadataFromDirectAndBoundServiceKeywords(bool bound)
    {
        using TestWorld world = new();
        var pilot = world.Store.FindPilot(1000001)!;
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            selected => new FlightSession(world.Store, selected, TimeProvider.System, new(), world.Objects),
            42,
            SignedSettings.Empty
        );
        context.Select(pilot);
        KeywordHandler handler = new();
        PilotCallRouter router = new([], [handler]);
        object?[] cacheVersion = [123L, 456L];
        Dictionary<string, object?> keywords = new() { ["machoVersion"] = cacheVersion, ["qty"] = 7L };
        var result = bound
            ? router.Call(
                context,
                "invbroker",
                "MachoBindObject",
                new object?[] { null, new object?[] { "Capture", Array.Empty<object?>(), keywords } },
                _ => { },
                new() { ["machoVersion"] = 1L }
            )
            : router.Call(context, "invbroker", "Capture", Array.Empty<object?>(), _ => { }, keywords);
        var success = Assert.IsType<PilotCallResult.Success>(result);
        if (bound)
        {
            Assert.IsType<BoundPilotReply>(success.Reply);
        }
        var argument = Assert.Single(handler.Keywords!);
        Assert.Equal("qty", argument.Key);
        Assert.Equal(7L, argument.Value);
        Assert.Equal(2, keywords.Count);
        Assert.Same(cacheVersion, keywords["machoVersion"]);
    }

    private sealed class KeywordHandler : ISelectedPilotCallHandler
    {
        public Dictionary<string, object?>? Keywords { get; private set; }

        public PilotCallResult Call(
            PilotCallContext context,
            string service,
            string method,
            object?[] args,
            Dictionary<string, object?>? keywords = null
        )
        {
            Keywords = keywords;
            return PilotCallResult.None;
        }
    }

    [Fact]
    public void TypedOutcomesKeepFalseZeroAndNoneDistinctFromUnsupported()
    {
        PilotCallResult boolean = false;
        PilotCallResult integer = 0;
        PilotCallResult floating = 0d;
        Assert.Equal(BlueMarshal.Encode(false), Encode(boolean));
        Assert.Equal(BlueMarshal.Encode(0), Encode(integer));
        Assert.Equal(BlueMarshal.Encode(0d), Encode(floating));
        Assert.Equal(BlueMarshal.Encode(null), Encode(PilotCallResult.None));
        Assert.IsType<PilotCallResult.UnsupportedCall>(PilotCallResult.Unsupported);
    }

    [Fact]
    public void RouterReportsKnownClientRoutesWhenNoHandlerAcceptsThem()
    {
        using TestWorld world = new();
        using var scope = world.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var unconfigured = new PilotCallRouter([], []);
        var pilot = world.Store.FindPilot(1000001)!;
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            selected => new FlightSession(world.Store, selected, TimeProvider.System, new(), world.Objects),
            42,
            SignedSettings.Empty
        );
        List<string> reports = [];
        PilotCallResult Call(string service, string method, params object?[] args) =>
            router.Call(context, service, method, args, reports.Add);
        PilotCallResult ReportMissing(string service, string method, params object?[] args) =>
            unconfigured.Call(context, service, method, args, reports.Add);

        Assert.Same(PilotCallResult.Unsupported, ReportMissing("charUnboundMgr", "UpdateCharacterBloodline", 1L));
        Assert.Equal("Known client route not handled: charUnboundMgr.UpdateCharacterBloodline.", Assert.Single(reports));

        reports.Clear();
        Assert.Same(PilotCallResult.Unsupported, ReportMissing("UnknownService", "UpdateCharacterBloodline", 1L));
        Assert.Same(PilotCallResult.Unsupported, ReportMissing("charUnboundMgr", "updateCharacterBloodline", 1L));
        Assert.IsType<PilotCallResult.Success>(Call("charUnboundMgr", "GetCohortsForUser"));
        Assert.Empty(reports);

        Assert.Same(PilotCallResult.None, Call("charUnboundMgr", "SelectCharacterID", pilot.PilotId));
        object?[] binding = [null, new object?[] { "FullyDescribeAttribute", new object?[] { 1L } }];
        Assert.IsType<PilotCallResult.Failure>(Call("dogmaIM", "MachoBindObject", binding));
        Assert.Equal("Bound call dogmaIM.FullyDescribeAttribute.", Assert.Single(reports));
        reports.Clear();
        Assert.Same(PilotCallResult.Unsupported, ReportMissing("dogmaIM", "MachoBindObject", binding));
        Assert.Equal(
            ["Bound call dogmaIM.FullyDescribeAttribute.", "Known client route not handled: dogmaIM.FullyDescribeAttribute."],
            reports
        );

        reports.Clear();
        var skills = Assert.IsType<PilotCallResult.Success>(Call("skillMgr2", "GetMySkillHandler"));
        var reference = Assert.IsType<BlueObjectReference>(skills.Reply.ToBlue());
        string boundService = router.ResolveService(context, [1L, (long)PilotLogin.NodeId, null, null], reference.Id);
        Assert.Same(PilotCallResult.Unsupported, ReportMissing(boundService, "GetSkillBundleInfo"));
        Assert.Equal("Known client route not handled: @skills.GetSkillBundleInfo.", Assert.Single(reports));
        Assert.Equal("unknown binding", router.ResolveService(context, [8L, "@skills", null], null));
    }

    [Fact]
    public void RouterKeepsSelectionGatingAndPropagatesFailedNestedBindings()
    {
        using TestWorld world = new();
        using var scope = world.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var pilot = world.Store.FindPilot(1000001)!;
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            selected => new FlightSession(world.Store, selected, TimeProvider.System, new(), world.Objects),
            42,
            SignedSettings.Empty
        );
        Assert.IsType<PilotCallResult.UnsupportedCall>(router.Call(context, "dogmaIM", "GetAllInfo", Array.Empty<object?>(), _ => { }));
        Assert.Same(
            PilotCallResult.None,
            router.Call(context, "charUnboundMgr", "SelectCharacterID", new object?[] { pilot.PilotId }, _ => { })
        );
        var binding = router.Call(
            context,
            "invbroker",
            "MachoBindObject",
            new object?[] { new object?[] { (long)pilot.StationId, 15L }, new object?[] { "UnimplementedMethod", Array.Empty<object?>() } },
            _ => { }
        );
        Assert.IsType<PilotCallResult.UnsupportedCall>(binding);
        var success = Assert.IsType<PilotCallResult.Success>(
            router.Call(context, "dogmaIM", "GetAllInfo", Array.Empty<object?>(), _ => { })
        );
        Assert.IsType<DogmaAllInfo>(success.Reply);
    }

    [Fact]
    public void StructuredEmptyCompatibilityStatesKeepTheirNativeForms()
    {
        (BlueModel Model, object Value)[] fixtures =
        [
            (
                new Eden.Protocol.Contracts.ContractLoginReply(new(0, [], [])),
                new BlueInstance(
                    "utillib.KeyVal",
                    new Dictionary<string, object?>
                    {
                        ["assignedToMe"] = new List<object?>(),
                        ["needsAttention"] = new List<object?>(),
                        ["inProgress"] = new List<object?>(),
                    }
                )
            ),
            (
                new PersonalContactsReply(new([], [])),
                new BlueInstance(
                    "utillib.KeyVal",
                    new Dictionary<string, object?> { ["addresses"] = new List<object?>(), ["blocked"] = new List<object?>() }
                )
            ),
            (new SeasonalCampaignState(), new object?[] { null, null, null, 0 }),
            (new LocalSystemState(30000142), new object?[] { 30000142, null }),
            (new Eden.Protocol.Exploration.DynamicBountyReply(new(1m, false)), new object?[] { 1d, false }),
            (new JumpTimerState(), new object?[] { null, null, null }),
            (
                new Eden.Protocol.Fighters.FighterDeckReply(new([], [])),
                new object?[] { new List<object?>(), new List<object?>(), new Dictionary<string, object?>() }
            ),
            (new BountiesAndKillRightsReply(new([]), new([])), new object?[] { new List<object?>(), new List<object?>() }),
            (new Eden.Protocol.Agents.MissionJournal([]), new object?[] { new List<object?>(), new List<object?>() }),
            (
                new TaskProgressReply(new([], [], false)),
                new Dictionary<string, object?>
                {
                    ["completedDict"] = new Dictionary<string, object?>(),
                    ["eventDict"] = new Dictionary<string, object?>(),
                }
            ),
        ];
        foreach (var (model, original) in fixtures)
        {
            Assert.Equal(BlueMarshal.Encode(original), BlueMarshal.Encode(model));
        }
        Assert.NotEqual(BlueMarshal.Encode(BlueEmpty.Tuple), BlueMarshal.Encode(BlueEmpty.List));
        Assert.NotEqual(BlueMarshal.Encode(BlueEmpty.List), BlueMarshal.Encode(BlueEmpty.Dictionary));
    }

    [Fact]
    public void ErrorValueModelsPreserveNamedFields()
    {
        Assert.Equal(
            BlueMarshal.Encode(new Dictionary<string, object?> { ["info"] = "reason" }),
            BlueMarshal.Encode(new InformationErrorValues("reason"))
        );
        Assert.Equal(
            BlueMarshal.Encode(new Dictionary<string, object?> { ["available"] = 1d, ["volume"] = 2d }),
            BlueMarshal.Encode(new CargoSpaceErrorValues(1, 2))
        );
        Assert.Equal(
            BlueMarshal.Encode(new Dictionary<string, object?> { ["limit"] = 3 }),
            BlueMarshal.Encode(new TargetLimitErrorValues(3))
        );
    }

    [Fact]
    public void LoginAdaptersRequireTheExistingBytesAndCredentialShapes()
    {
        var credentials = LoginCredentials.Read(
            new object?[]
            {
                new byte[] { 1 },
                new Dictionary<string, object?> { ["user_sso_token"] = "ticket" },
            }
        );
        Assert.Equal("ticket", credentials.Ticket);
        Assert.Equal(new byte[] { 1 }, credentials.Challenge);
        Assert.Throws<InvalidDataException>(() =>
            LoginCredentials.Read(
                new object?[]
                {
                    1L,
                    new Dictionary<string, object?> { ["user_sso_token"] = "ticket" },
                }
            )
        );
        Assert.Throws<InvalidDataException>(() =>
            LoginKeyExchange.Read(
                new object?[]
                {
                    "exchange",
                    new Dictionary<string, object?> { ["crypting_sessionkey"] = "invalid", ["crypting_sessioniv"] = new byte[] { 1 } },
                }
            )
        );
    }

    private static byte[] Encode(PilotCallResult result) => BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply);
}
