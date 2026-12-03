using Eden.Data.World.Characters;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.FactionWarfare;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Corporations;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Server;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class CorporationStandingServiceTests
{
    private const long Ceo = 90000001;
    private const long Member = 90000002;
    private const long FirstFaction = 500001;
    private const long SecondFaction = 500003;
    private const long ThirdFaction = 500004;

    [Fact]
    public async Task NativeCorporationStandingsUseEligibleRawValuesAndRevokeDepartedMembers()
    {
        TestClock clock = new();
        using TestWorld world = new(clock: clock, liveWorld: true);
        int corporation = CorporationAdministrationTests.CreateAndJoin(world);
        var live = world.Services.GetRequiredService<LiveWorld>();
        using (var action = live.Economy.Begin(TransactionParticipants.None))
        {
            action.Add(
                new SavedNpcStanding
                {
                    PilotId = Ceo,
                    SourceId = FirstFaction,
                    Value = 4,
                }
            );
            action.Add(
                new SavedNpcStanding
                {
                    PilotId = Member,
                    SourceId = FirstFaction,
                    Value = -2,
                }
            );
            action.Add(
                new SavedNpcStanding
                {
                    PilotId = Ceo,
                    SourceId = SecondFaction,
                    Value = -1,
                }
            );
            action.Add(
                new SavedNpcStanding
                {
                    PilotId = Ceo,
                    SourceId = ThirdFaction,
                    Value = 6,
                }
            );
            action.Add(
                new SavedNpcStanding
                {
                    PilotId = Member,
                    SourceId = ThirdFaction,
                    Value = 0,
                }
            );
            action.Commit();
        }

        using CorporationTestClient ceo = new(world, 1000001);
        using CorporationTestClient member = new(world, 1000002);
        clock.AdvanceWallTime(MilitiaOrganizationRules.StandingMembershipAge - TimeSpan.FromTicks(1));
        Assert.Empty(Assert.IsType<Dictionary<string, object?>>(Reply(ceo.CallService("standingMgr", "GetCorpStandings", []))));
        Assert.Empty(Composition(ceo, FirstFaction, corporation));

        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        using (var measured = SessionPerformance.Begin("corporation NPC standings", _ => { }, force: true)!)
        {
            Assert.Equal([(Ceo, 4d), (Member, -2d)], Composition(member, FirstFaction, corporation));
            Assert.Equal([(Ceo, -1d)], Composition(member, SecondFaction, corporation));
            Assert.Equal([(Ceo, 6d), (Member, 0d)], Composition(member, ThirdFaction, corporation));
            var values = Assert.IsType<Dictionary<long, object?>>(Reply(member.CallService("standingMgr", "GetCorpStandings", [])));
            Assert.Equal(new[] { FirstFaction, SecondFaction, ThirdFaction }, values.Keys);
            AssertStanding(values[FirstFaction], FirstFaction, corporation, 1d);
            AssertStanding(values[SecondFaction], SecondFaction, corporation, -1d);
            AssertStanding(values[ThirdFaction], ThirdFaction, corporation, 3d);
            Assert.Equal(0, measured.Commands);
            Assert.Equal(0, measured.Connections);
        }

        Assert.IsType<PilotCallResult.Failure>(member.CallService("standingMgr", "GetCorpStandings", [(long)corporation]));
        Assert.IsType<PilotCallResult.Failure>(member.CallService("standingMgr", "GetStandingCompositions", [0L, (long)corporation]));
        Assert.IsType<PilotCallResult.Failure>(member.CallService("standingMgr", "GetStandingCompositions", [FirstFaction, long.MaxValue]));
        Assert.IsType<PilotCallResult.Failure>(
            member.CallService("standingMgr", "GetStandingCompositions", [FirstFaction, (long)corporation], new() { ["ownerID"] = Ceo })
        );

        await live.FlushAsync();
        string snapshot = Path.Combine(Path.GetDirectoryName(world.Path)!, "standing-checkpoint.sqlite");
        File.Copy(world.Path, snapshot);
        using var reopened = ServerServices.Build(new(snapshot), clock, population: new TestNpcPopulationSeeder(), liveWorld: true);
        using CorporationTestClient reconnected = new(reopened, 1000002);
        Assert.Equal([(Ceo, 4d), (Member, -2d)], Composition(reconnected, FirstFaction, corporation));

        member.Services.GetRequiredService<ICorporationMembership>().Remove(Member, Member);
        Assert.IsType<PilotCallResult.Failure>(
            member.CallService("standingMgr", "GetStandingCompositions", [FirstFaction, (long)corporation])
        );
        Assert.Empty(Assert.IsType<Dictionary<string, object?>>(Reply(member.CallService("standingMgr", "GetCorpStandings", []))));
        Assert.Equal([(Ceo, 4d)], Composition(ceo, FirstFaction, corporation));
    }

    private static void AssertStanding(object? row, long faction, int corporation, double standing)
    {
        var fields = BlueRead.Fields(Assert.IsType<BlueInstance>(row).State);
        Assert.Equal(faction, fields["fromID"]);
        Assert.Equal((long)corporation, fields["toID"]);
        Assert.Equal(standing, fields["standing"]);
    }

    private static (long Member, double Standing)[] Composition(CorporationTestClient client, long source, int corporation)
    {
        var call = Assert.IsType<PilotCallResult.Success>(
            client.CallService("standingMgr", "GetStandingCompositions", [source, (long)corporation])
        );
        var result = Assert.IsType<CorporationStandingCompositionReply>(call.Reply);
        var reply = Assert.IsType<BlueInstance>(Reply(call));
        Assert.Equal("carbon.common.script.net.objectCaching.CachedMethodCallResult", reply.Name);
        var envelope = BlueRead.Tuple(reply.State, 3);
        Assert.Equal("corpid", BlueRead.Text(BlueRead.Fields(envelope[0])["sessionInfo"]));
        Assert.Equal("5 minutes", BlueRead.Text(BlueRead.Fields(envelope[0])["versionCheck"]));
        byte[] payload = BlueRead.Bytes(envelope[1]);
        var version = BlueRead.Tuple(envelope[2], 2);
        Assert.Equal(client.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.ToFileTimeUtc(), version[0]);
        Assert.Equal((long)CachedMethodPayload.Checksum(payload), version[1]);
        var rowset = result.Rows();
        Assert.Equal(BlueMarshal.Encode(rowset), payload);
        Assert.Equal("carbon.common.script.sys.crowset.CRowset", rowset.Name);
        Assert.Equal(
            new[] { ("standing", BlueColumnType.Float64), ("ownerID", BlueColumnType.Int32) },
            Assert.IsType<BlueRowDescriptor>(BlueMarshal.Decode(BlueMarshal.Encode(rowset.Arguments[0]))).Columns
        );
        return Assert
            .IsType<List<object?>>(rowset.Arguments[1])
            .Select(row =>
            {
                var dbRow = Assert.IsType<BlueConstructor>(row);
                Assert.Equal("blue.DBRow", dbRow.Name);
                var fields = BlueRead.Tuple(dbRow.Arguments[1], 2);
                return ((long)Assert.IsType<int>(fields[1]), Assert.IsType<double>(fields[0]));
            })
            .ToArray();
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
}
