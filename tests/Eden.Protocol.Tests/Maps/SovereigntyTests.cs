using Eden.Data.World.Sovereignty;
using Eden.Gameplay.Alliances;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Sovereignty;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Protocol.Tests.Sovereignty;
using Eden.Server;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Maps;

public sealed class SovereigntyTests
{
    private const long HomeSystemId = 30000142;
    private const long NullSecuritySystemId = 30003995; // C-7SBM in the build 3662168 catalog.

    [Fact]
    public async Task NativeRecentSovereigntyMapReportsClaimAndLossAcrossReopen()
    {
        using SovereigntyCaptureFixture fixture = new();
        int alliance = fixture.AllianceId;
        int system = SovereigntyCaptureFixture.SystemId;
        SovereigntyOwnershipChange[] expected;
        using (CorporationTestClient client = new(fixture.World, 1000002))
        {
            const string method = "GetRecentSovActivity";
            Assert.Empty(Rows());
            Assert.IsType<PilotCallResult.Failure>(client.CallService("map", method, [NullSecuritySystemId]));
            Assert.IsType<PilotCallResult.Failure>(client.CallService("map", method, [], new() { ["systemID"] = NullSecuritySystemId }));

            _ = SovereigntyUpgradeTests.Claim(fixture);
            var claim = Assert.IsType<SovereigntyClaim>(fixture.Claims.Read(system));
            object?[] gain = [(long)system, (long)alliance, null, null, claim.ClaimedAt];
            Assert.Equal(gain, Assert.Single(Rows()));

            var membership = fixture.World.Services.GetRequiredService<IAllianceMembership>();
            long closing = AllianceBillingRules.NextDowntime(fixture.Clock.Now);
            membership.Remove(SovereigntyCaptureFixture.PilotId, fixture.CorporationId);
            fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(closing - fixture.Clock.Now - 1));
            membership.Advance();
            Assert.Equal(gain, Assert.Single(Rows()));

            fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            membership.Advance();
            Assert.Null(fixture.Claims.Read(system));
            using (var metrics = SessionPerformance.Begin("warm sovereignty map ownership history", _ => { }, force: true)!)
            {
                Assert.Collection(
                    Rows(),
                    loss => Assert.Equal(new object?[] { (long)system, null, (long)alliance, null, closing }, loss),
                    row => Assert.Equal(gain, row)
                );
                Assert.Equal(0, metrics.Commands);
                Assert.Equal(0, metrics.Connections);
            }
            var ownerTable = BlueRead.Tuple(
                Reply(client.CallService("config", "GetMultiOwnersEx", [new List<object?> { (long)alliance }])),
                2
            );
            var owner = BlueRead.Tuple(Assert.Single(Assert.IsType<List<object?>>(ownerTable[1])), 5);
            Assert.Equal((long)alliance, owner[0]);
            Assert.Equal("Sovereignty Alpha", BlueMarshal.Text(owner[1]));
            Assert.Equal((long)AllianceRules.AllianceTypeId, owner[2]);

            client.Context.LogOff();
            Assert.Same(PilotCallResult.Unsupported, client.CallService("map", method, []));
            expected = [new(system, null, alliance, closing), new(system, alliance, null, claim.ClaimedAt)];

            object?[][] Rows()
            {
                var rowset = Assert.IsType<BlueInstance>(Reply(client.CallService("map", method, [])));
                Assert.Equal("eve.common.script.sys.rowset.Rowset", rowset.Name);
                var fields = BlueRead.Fields(rowset.State);
                string[] columns = ["solarSystemID", "ownerID", "oldOwnerID", "stationID", "changeTime"];
                Assert.Equal(columns, Assert.IsType<List<object?>>(fields["header"]).Select(BlueMarshal.Text));
                return Assert.IsType<List<object?>>(fields["lines"]).Select(row => BlueRead.Tuple(row, columns.Length)).ToArray();
            }
        }

        await fixture.Live.FlushAsync();
        fixture.World.Services.Dispose();
        using var reopened = ServerServices.Build(new(fixture.World.Path), fixture.Clock, liveWorld: true);
        Assert.Equal(expected, reopened.GetRequiredService<ISovereignty>().RecentOwnershipChanges());

        static object? Reply(PilotCallResult result) =>
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
    }

    [Fact]
    public async Task RecentSovereigntyMapUpgradeKeepsOlderClaimsWithoutBackfillingHistory()
    {
        using SovereigntyCaptureFixture fixture = new();
        _ = SovereigntyUpgradeTests.Claim(fixture);
        var original = Assert.IsType<SovereigntyClaim>(fixture.Claims.Read(SovereigntyCaptureFixture.SystemId));
        await fixture.Live.FlushAsync();
        fixture.World.Services.Dispose();
        using (WorldDbContext old = new(fixture.World.Path))
        {
            old.Database.ExecuteSqlRaw("DROP TABLE WorldSovereigntyOwnershipChange; PRAGMA user_version=244;");
        }
        WorldInitialization.Initialize(new(fixture.World.Path));
        using var reopened = ServerServices.Build(new(fixture.World.Path), fixture.Clock, liveWorld: true);
        var sovereignty = reopened.GetRequiredService<ISovereignty>();
        Assert.Equal(original, sovereignty.Read(SovereigntyCaptureFixture.SystemId));
        Assert.Empty(sovereignty.RecentOwnershipChanges());
    }

    [Fact]
    public void NativeSovereigntyMapReadsIncludeUnclaimedSystemsAndCommittedClaimsAtEveryScope()
    {
        using SovereigntyCaptureFixture fixture = new();
        long hub = fixture.Deploy();
        var geography = new WorldDatabase(fixture.World.Path).Catalog.Systems;
        var system = geography[SovereigntyCaptureFixture.SystemId];
        long constellation = system.ConstellationId;
        long region = system.RegionId;
        using CorporationTestClient client = new(fixture.World, 1000002);
        string[] columns =
        [
            "locationID",
            "solarSystemID",
            "constellationID",
            "regionID",
            "ownerID",
            "allianceID",
            "corporationID",
            "claimStructureID",
            "infrastructureHubID",
            "stationID",
            "claimTime",
        ];
        const string current = "GetCurrentSovData";
        const string loyalty = "GetConstellationLPData";
        object?[] withoutClaim =
        [
            NullSecuritySystemId,
            NullSecuritySystemId,
            constellation,
            region,
            null,
            null,
            null,
            null,
            null,
            null,
            0L,
        ];
        Assert.Equal(withoutClaim, Assert.Single(Rows(current, NullSecuritySystemId, columns)));
        Assert.Equal(withoutClaim, ScopeRow(constellation));
        Assert.Equal(withoutClaim, ScopeRow(region));
        Assert.Empty(Rows(current, int.MaxValue, columns));
        Assert.Empty(Rows(loyalty, constellation, ["solarSystemID", "loyaltyPoints"]));

        using (var action = fixture.Live.Economy.Begin(TransactionParticipants.None))
        {
            action.Add(
                new SavedSovereigntyClaim
                {
                    SystemId = SovereigntyCaptureFixture.SystemId,
                    HubId = hub,
                    CorporationId = fixture.CorporationId,
                    AllianceId = fixture.AllianceId,
                    ClaimedAt = fixture.Clock.Now,
                }
            );
            action.Commit();
        }
        object?[] withClaim =
        [
            NullSecuritySystemId,
            NullSecuritySystemId,
            constellation,
            region,
            (long)fixture.AllianceId,
            (long)fixture.AllianceId,
            (long)fixture.CorporationId,
            hub,
            hub,
            null,
            fixture.Clock.Now,
        ];
        using (var metrics = SessionPerformance.Begin("warm sovereignty map", _ => { }, force: true)!)
        {
            Assert.Equal(withClaim, Assert.Single(Rows(current, NullSecuritySystemId, columns)));
            Assert.Equal(withClaim, ScopeRow(constellation));
            Assert.Equal(withClaim, ScopeRow(region));
            Assert.Equal(0, metrics.Commands);
            Assert.Equal(0, metrics.Connections);
        }

        Assert.IsType<PilotCallResult.Failure>(client.CallService("map", current, ["30003995"]));
        Assert.IsType<PilotCallResult.Failure>(client.CallService("map", current, [region], new() { ["scope"] = region }));
        client.Context.LogOff();
        Assert.Same(PilotCallResult.Unsupported, client.CallService("map", current, [region]));

        object?[] ScopeRow(long scope)
        {
            var rows = Rows(current, scope, columns);
            Assert.Equal(
                geography.Values.Where(s => s.ConstellationId == scope || s.RegionId == scope).Select(s => (long)s.Id).Order(),
                rows.Select(row => Assert.IsType<long>(row[0]))
            );
            return Assert.Single(rows, row => Equals(row[0], NullSecuritySystemId));
        }

        object?[][] Rows(string method, long location, string[] header)
        {
            var success = Assert.IsType<PilotCallResult.Success>(client.CallService("map", method, [location]));
            var rowset = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(success.Reply)));
            Assert.Equal("eve.common.script.sys.rowset.Rowset", rowset.Name);
            var fields = BlueRead.Fields(rowset.State);
            Assert.Equal(header, Assert.IsType<List<object?>>(fields["header"]).Select(BlueMarshal.Text));
            return Assert.IsType<List<object?>>(fields["lines"]).Select(row => BlueRead.Tuple(row, header.Length)).ToArray();
        }
    }

    // PanelSov reads indices twice and obtains hub information while computing the
    // strategic index. Include those repeated calls in their native loading order.
    private static SovereigntyCall[] PanelCalls(long systemId) =>
        [
            new("sovMgr", "GetSovStructuresInfoForLocalSolarSystem", []),
            new("beyonce", "GetCynoJammerState", []),
            new("sovMgr", "GetSovStructuresInfoForSolarSystem", [systemId]),
            new("devIndexManager", "GetDevelopmentIndicesForSystem", [systemId]),
            new("sovMgr", "GetInfrastructureHubInfo", [systemId]),
            new("sovMgr", "GetSystemSovereigntyInfo", [systemId]),
            new("devIndexManager", "GetDevelopmentIndicesForSystem", [systemId]),
            new("sovMgr", "GetInfrastructureHubInfo", [systemId]),
        ];

    [Theory]
    [InlineData(false, HomeSystemId)]
    [InlineData(true, HomeSystemId)]
    [InlineData(false, NullSecuritySystemId)]
    [InlineData(true, NullSecuritySystemId)]
    public void SovereigntyReadsPreserveNativeShapesSelectionAndSavedState(bool inSpace, long systemId)
    {
        using TestWorld world = new(liveWorld: true);
        using var scope = world.Services.CreateScope();
        var savedPilot = world.Store.FindPilot(1000001)!;
        var pilot = inSpace
            ? savedPilot with
            {
                Position = new SpacePosition(1_000_000, 0, 0),
                CurrentSystem = savedPilot.Home.System with { Id = checked((int)systemId) },
            }
            : savedPilot;
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(world.Store, p, TimeProvider.System, new(), world.Objects),
            42,
            SignedSettings.Empty
        );
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        foreach (var call in PanelCalls(systemId))
        {
            Assert.Same(PilotCallResult.Unsupported, Call(call));
        }
        context.Select(pilot);
        for (int cycle = 0; cycle < 2; cycle++)
        {
            foreach (var call in PanelCalls(systemId))
            {
                var success = Assert.IsType<PilotCallResult.Success>(Call(call, new() { ["machoVersion"] = 1L }));
                AssertReply(call.Method, BlueMarshal.Decode(BlueMarshal.Encode(success.Reply)));
            }
        }
        foreach (var call in PanelCalls(systemId).DistinctBy(call => (call.Service, call.Method)))
        {
            object?[][] invalidArguments = call.Method is "GetSovStructuresInfoForLocalSolarSystem" or "GetCynoJammerState"
                ?
                [
                    [systemId],
                    [null],
                    [systemId, systemId],
                ]
                :
                [
                    [],
                    [null],
                    [true],
                    ["30000142"],
                    [1.0],
                    [0L],
                    [-1L],
                    [(long)int.MaxValue + 1],
                    [systemId, systemId],
                ];
            foreach (var args in invalidArguments)
            {
                Assert.IsType<PilotCallResult.Failure>(Call(call with { Args = args }));
            }
            Assert.IsType<PilotCallResult.Failure>(Call(call, new() { ["solarSystemID"] = systemId }));
            Assert.Same(PilotCallResult.Unsupported, Call(call with { Method = "UnknownSovereigntyMethod" }));
        }
        Assert.Same(PilotCallResult.Unsupported, Call(new("unrelatedService", "GetDevelopmentIndicesForSystem", [systemId])));
        Assert.Equal(pilot, context.Pilot);
        Assert.Equal(savedPilot, world.Store.FindPilot(1000001));
        Assert.Empty(context.Notifications);
        Assert.Empty(context.NotificationsBeforeFlight);

        PilotCallResult Call(SovereigntyCall call, Dictionary<string, object?>? keywords = null) =>
            router.Call(context, call.Service, call.Method, BlueMarshal.Decode(BlueMarshal.Encode(call.Args)), _ => { }, keywords);
    }

    [Fact]
    public async Task NativeSovereigntyPanelPacketsReturnUnclaimedSystemInformationWithoutDestinationErrors()
    {
        using TestWorld world = new(liveWorld: true);
        var calls = PanelCalls(NullSecuritySystemId);
        Queue<object?> input = new(
            new[] { PilotServicesTests.Request("charUnboundMgr", "SelectCharacterID", [90000001L]) }
                .Concat(calls.Select(call => PilotServicesTests.Request(call.Service, call.Method, call.Args)))
                .Select(packet => BlueMarshal.Decode(BlueMarshal.Encode(packet)))
        );
        List<BlueInstance> output = [];
        using var scope = world.Services.CreateScope();
        var session = scope.ServiceProvider.GetRequiredService<IPilotSession>();
        await Assert.ThrowsAsync<EndOfStreamException>(() =>
            session.RunAsync(
                () => input.TryDequeue(out var packet) ? Task.FromResult(packet) : throw new EndOfStreamException(),
                packet =>
                {
                    output.Add(Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(packet))));
                    return Task.CompletedTask;
                },
                _ => { },
                1000001,
                42,
                SignedSettings.Empty,
                CancellationToken.None
            )
        );
        Assert.DoesNotContain(output, packet => packet.Name.EndsWith(".ErrorResponse", StringComparison.Ordinal));
        var responses = output.Where(packet => packet.Name.EndsWith(".CallRsp", StringComparison.Ordinal)).ToArray();
        Assert.Equal(calls.Length + 1, responses.Length);
        for (int index = 0; index < calls.Length; index++)
        {
            var body = BlueRead.Tuple(BlueRead.Tuple(responses[index + 1].State, 14)[4], 1);
            AssertReply(calls[index].Method, BlueMarshal.Decode(BlueRead.Bytes(body[0])));
        }
    }

    private static void AssertReply(string method, object? reply)
    {
        switch (method)
        {
            case "GetSovStructuresInfoForSolarSystem":
            case "GetSovStructuresInfoForLocalSolarSystem":
                Assert.Empty(Assert.IsType<List<object?>>(reply));
                break;
            case "GetDevelopmentIndicesForSystem":
                var indices = Assert.IsType<Dictionary<long, object?>>(reply);
                // Independent catalog IDs ensure the wire keys remain the native dogma attributes.
                Assert.Equal(new long[] { 1583, 1584 }, indices.Keys.Order().ToArray());
                foreach (var value in indices.Values)
                {
                    var row = Assert.IsType<BlueInstance>(value);
                    Assert.Equal("utillib.KeyVal", row.Name);
                    var fields = BlueRead.Fields(row.State);
                    Assert.Equal(2, fields.Count);
                    Assert.Equal(0L, fields["points"]);
                    Assert.Equal(false, fields["increasing"]);
                }
                break;
            default:
                Assert.Null(reply);
                break;
        }
    }

    private sealed record SovereigntyCall(string Service, string Method, object?[] Args);
}
