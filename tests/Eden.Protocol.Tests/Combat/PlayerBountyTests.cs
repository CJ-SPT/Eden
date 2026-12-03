using Eden.Data.World.Economy;
using Eden.Data.World.Market;
using Eden.Gameplay.Alliances;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Alliances;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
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
