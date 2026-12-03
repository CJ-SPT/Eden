using Eden.Data.World.Combat;
using Eden.Data.World.Economy;
using Eden.Data.World.Market;
using Eden.Gameplay.Alliances;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Alliances;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Corporations;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Combat;

public sealed class PlayerBountyTests
{
    private const long Killer = 90000001;
    private const long Victim = 90000002;
    private const long Account = 1000001;
    private const int Merlin = 603;
    private const long StartingCents = 20_000_000_000;

    [Fact]
    public void NativeStaffBountyCacheClearRebuildsTheSharedReadWithoutChangingBalances()
    {
        TestClock clock = new();
        using TestWorld world = new(clock: clock, liveWorld: true, playerBounties: new(true));
        int corporation = AllianceCreationTests.Corporation(world, Killer, "Bounty Custody", "BOOK");
        var live = world.Services.GetRequiredService<LiveWorld>();
        var bounties = world.Services.GetRequiredService<IPlayerBounties>();
        using (var funding = live.Economy.Begin(new(pilots: [Killer])))
        {
            var wallet = funding.Set<PilotWallet>().Find(Killer) ?? funding.Add(new PilotWallet { PilotId = Killer }).Entity;
            wallet.Cents = StartingCents;
            funding.Commit();
        }
        using CorporationTestClient player = new(world, Account);
        using CorporationTestClient gm = new(world, Account + 1, roles: PilotRole.GameMasterLow);
        const string clear = "GMClearBountyCache";
        const long unknown = long.MaxValue;
        const long placed = 1_000_000;
        const long placedCents = placed * MarketDefinitions.CentsPerIsk;

        var cold = Read(player, 1, unknown, Victim);
        Assert.Equal([Victim, unknown], cold.Select(row => row.Id));
        Assert.All(cold, row => Assert.Equal(0d, row.Bounty));
        Assert.Equal(cold, Read(gm, 0, Victim, unknown));
        Assert.Same(PilotCallResult.Unsupported, player.CallService("bountyProxy", clear, []));
        Assert.IsType<PilotCallResult.Failure>(gm.CallService("bountyProxy", clear, [Victim]));
        Assert.Equal(cold, Read(player, 0, Victim, unknown));

        Assert.Equal((double)placed, Fields(Reply(player.CallService("bountyProxy", "AddToBounty", [Victim, placed])))["bounty"]);
        Assert.Equal(cold[1], Assert.Single(Read(player, 0, unknown)));
        var funded = Assert.Single(Read(gm, 1, Victim));
        Assert.Equal((double)placed, funded.Bounty);

        using (var uncommitted = live.Economy.Begin(new(pilots: [Victim])))
        {
            uncommitted.Set<SavedPlayerBounty>().Find(Victim)!.PoolCents = 1;
            Assert.Equal(1, Assert.Single(bounties.Read([Victim])).Cents);
        }
        Assert.Equal(funded, Assert.Single(Read(player, 0, Victim)));

        using (var membership = live.Economy.Begin(new(pilots: [Victim])))
        {
            CorporationMembershipStore.Move(membership, membership.Pilots.Find(Victim)!, corporation, clock.Now);
            membership.Commit();
        }
        var current = Assert.Single(Read(player, 1, Victim));
        Assert.Equal((long)corporation, current.Corporation);
        Assert.Equal((double)placed, current.Bounty);
        Assert.Equal(cold[1], Assert.Single(Read(player, 0, unknown)));
        Assert.Same(PilotCallResult.None, gm.CallService("bountyProxy", clear, []));
        Assert.Equal([current, cold[1]], Read(player, 1, Victim, unknown));
        Assert.Equal([current, cold[1]], Read(gm, 0, unknown, Victim));
        Assert.Equal(StartingCents - placedCents, world.Services.GetRequiredService<IPilotWalletReader>().Balance(Killer));
        Assert.Equal(placedCents, Assert.Single(bounties.Placed(Killer)).Cents);

        static (long Id, double Bounty, long? Corporation)[] Read(CorporationTestClient observer, int expectedLoads, params long[] ids)
        {
            List<PerformanceSample> metrics = [];
            var selected = new BlueConstructor("__builtin__.set", [ids.Cast<object?>().ToList()]);
            PilotCallResult result;
            using (SessionPerformance.Capture("native-bounty-lookup", metrics.Add))
            {
                result = observer.CallService("bountyProxy", "GetBounties", [selected]);
            }
            Assert.Equal(expectedLoads, metrics.Count(sample => sample.Name == "resident.playerBountyPoolLoad"));
            var call = Assert.Single(metrics, sample => sample.Name == "native-bounty-lookup");
            Assert.Equal(0, call.Commands);
            Assert.Equal(0, call.Connections);
            Assert.Equal(0, call.Fittings);
            return Assert
                .IsType<List<object?>>(Reply(result))
                .Select(row =>
                {
                    var pair = BlueRead.Tuple(row, 2);
                    var values = Fields(pair[1]);
                    return (
                        Assert.IsType<long>(pair[0]),
                        Assert.IsType<double>(values["bounty"]),
                        values.GetValueOrDefault("corporationID") as long?
                    );
                })
                .ToArray();
        }
    }

    [Fact]
    public async Task HistoricalBountiesFundNativeBoardsAndPayOnlyFromEscrowAcrossCheckpoint()
    {
        TestClock clock = new();
        PlayerBountyOptions enabled = new(true);
        using TestWorld world = new(clock: clock, liveWorld: true, playerBounties: enabled);
        WorldDatabase database = new(world.Path);
        PassiveCatalogFixture.LoadStarterProduction(database.CatalogPath);
        var live = world.Services.GetRequiredService<LiveWorld>();
        var killer = world.Store.FindPilot(Account)!;
        var victim = world.Store.FindPilot(Account + 1)!;
        int killerCorp = AllianceCreationTests.Corporation(world, Killer, "Hunters", "HNT");
        int victimCorp = AllianceCreationTests.Corporation(world, Victim, "Quarry", "QRY");
        var alliances = world.Services.GetRequiredService<IAlliances>();
        int killerAlliance = alliances.Create(Killer, AllianceCreationTests.Details("Hunters Network", "HNTR")).Alliance.Id;
        int victimAlliance = alliances.Create(Victim, AllianceCreationTests.Details("Quarry Network", "QRRY")).Alliance.Id;
        world.Store.SetPosition(victim.ShipId, SpacePosition.Zero, victim.SystemId);
        using (var action = live.Economy.Begin(new(pilots: [Killer, Victim])))
        {
            action.Ships.Find(victim.ShipId)!.TypeId = Merlin;
            action.Set<PilotWallet>().Find(Killer)!.Cents = StartingCents;
            var price = action.Set<SavedAdjustedPrice>().Find(Merlin) ?? action.Add(new SavedAdjustedPrice { TypeId = Merlin }).Entity;
            price.PriceIsk = 200_000_000m;
            action.Commit();
        }

        using (CorporationTestClient client = new(world, Account))
        {
            Assert.Equal(0L, BlueRead.Fields(Reply(client.CallService("machoNet", "GetGlobalConfig", [])))["hide_player_bounties"]);
            Assert.IsType<PilotCallResult.Failure>(Call("AddToBounty", Victim, 99_999L));
            Assert.IsType<PilotCallResult.Failure>(Call("AddToBounty", 1000125L, 100_000_000L));
            Assert.Equal(1_000_000d, Fields(Reply(Call("AddToBounty", Victim, 1_000_000L)))["bounty"]);
            Assert.Equal(20_000_000d, Fields(Reply(Call("AddToBounty", (long)victimCorp, 20_000_000L)))["bounty"]);
            Assert.Equal(100_000_000d, Fields(Reply(Call("AddToBounty", (long)victimAlliance, 100_000_000L)))["bounty"]);

            var contributions = Assert.IsType<List<object?>>(Reply(Call("GetMyBounties")));
            Assert.Equal(3, contributions.Count);
            var owners = new BlueConstructor("__builtin__.set", [new List<object?> { Victim, (long)victimCorp }]);
            var combined = BlueRead.Tuple(Reply(Call("GetBountiesAndKillRights", owners, new List<object?>())), 2);
            var pools = Assert.IsType<List<object?>>(combined[0]);
            Assert.Equal(1_000_000d, Fields(BlueRead.Tuple(pools[0], 2)[1])["bounty"]);
            Assert.Empty(Assert.IsType<List<object?>>(combined[1]));
            var board = BlueRead.Tuple(Reply(Call("GetTopCorpBounties", 0L)), 2);
            Assert.Equal((long)victimCorp, Fields(Assert.Single(Assert.IsType<List<object?>>(board[0])))["targetID"]);
            Assert.Equal(clock.Now, board[1]);
            var ranked = Assert.Single(Assert.IsType<List<object?>>(Reply(Call("SearchAllianceBounties", (long)victimAlliance))));
            Assert.Equal(0L, BlueRead.Tuple(ranked, 2)[0]);
            Assert.Equal(7_900_000_000, world.Services.GetRequiredService<IPilotWalletReader>().Balance(Killer));

            using (var action = live.Economy.Begin(new(pilots: [Killer, Victim])))
            using (CatalogDbContext catalog = new(database.CatalogPath))
            {
                var losingPilot = action.Pilots.Find(Victim)!;
                var final = PilotInteractionHistoryStore.Player(action, action.Pilots.Find(Killer)!, killer.ShipId);
                var settlement = world.Services.GetRequiredService<PilotLossSettlement>();
                var position = losingPilot.ActiveShip.Position!;
                settlement.Apply(action, catalog, losingPilot, victim.ShipId, victim.SystemId, position, clock.Now, final, true);
                Assert.Throws<InvalidDataException>(() =>
                    settlement.Apply(action, catalog, losingPilot, victim.ShipId, victim.SystemId, position, clock.Now, final, true)
                );
                action.Commit();
            }

            var hunters = BlueRead.Tuple(Reply(Call("GetTopAllianceBountyHunters", 0L)), 2);
            var rank = Fields(Assert.Single(Assert.IsType<List<object?>>(hunters[0])));
            Assert.Equal((long)killerAlliance, rank["bountyHunterID"]);
            Assert.Equal(1L, rank["numberOfKills"]);
            Assert.Equal(40_000_000d, rank["bountiesClaimed"]);
            Assert.Equal(1L, rank["rowNumber"]);

            PilotCallResult Call(string method, params object?[] args) => client.CallService("bountyProxy", method, args);
        }

        await live.FlushAsync();
        string snapshot = Path.Combine(Path.GetDirectoryName(world.Path)!, "player-bounty-checkpoint.sqlite");
        File.Copy(world.Path, snapshot);
        using var reopened = ServerServices.Build(new(snapshot), clock, liveWorld: true, playerBounties: enabled);
        var bounties = reopened.GetRequiredService<IPlayerBounties>();
        Assert.Equal(new[] { 0L, 0L, 8_100_000_000L }, bounties.Read([Victim, victimCorp, victimAlliance]).Select(pool => pool.Cents));
        Assert.Equal(11_900_000_000, reopened.GetRequiredService<IPilotWalletReader>().Balance(Killer));
        Assert.Equal(killerCorp, Assert.Single(bounties.Hunters(PlayerBountyOwnerKind.Corporation, 0)).Owner.Id);
        Assert.Empty(bounties.Placed(Victim));
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

    private static Dictionary<string, object?> Fields(object? value) => BlueRead.Fields(Assert.IsType<BlueInstance>(value).State);
}
