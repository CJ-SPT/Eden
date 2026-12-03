using System.Globalization;
using System.Text.Json;
using Eden.Data.World.Combat;
using Eden.Data.World.Market;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Market;
using Eden.Protocol.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Combat;

public sealed class BountyReimbursementTests
{
    private const long Funder = 90000001;
    private const long GameMaster = 90000002;
    private const long Funded = 100_000_003;
    private const long OtherFunding = 28_000_000;
    private const long WalletStart = 1_000_000_000;
    private const string Command = "GMReimburseBounties";

    [Fact]
    public async Task NativeStaffRefundsVerifiedUnspentRetiredBountiesAndRollsBackOnWalletOverflow()
    {
        TestClock clock = new();
        PlayerBountyOptions enabled = new(true);
        using TestWorld fixture = new(clock: clock, liveWorld: true, simulationObjects: false, playerBounties: enabled);
        WorldDatabase database = new(fixture.Path);
        TestCatalog.AddSchool(database.CatalogPath, 18, 1, 1, 30001392, 60015159, 601);
        var live = fixture.Services.GetRequiredService<LiveWorld>();
        var store = fixture.Services.GetRequiredService<IPlayerBounties>();
        var deletion = fixture.Services.GetRequiredService<ICharacterDeletion>();
        var creation = fixture.Services.GetRequiredService<ICharacterCreation>();
        var wallet = fixture.Services.GetRequiredService<IPilotWalletReader>();
        const long funderAccount = 1000001;
        const long staffAccount = 1000002;
        long retired = Create(staffAccount, "Retired Quarry");
        long partial = Create(staffAccount, "Partial Quarry");
        long pending = Create(funderAccount, "Pending Quarry");
        long unverifiable = Create(funderAccount, "Legacy Quarry");

        SetBalance(Funder, WalletStart);
        SetBalance(GameMaster, WalletStart);
        store.Place(Funder, retired, Funded);
        store.Place(GameMaster, retired, OtherFunding);
        store.Place(Funder, partial, Funded);
        store.Place(Funder, pending, Funded);
        deletion.Prepare(staffAccount, retired);
        deletion.Prepare(staffAccount, partial);
        deletion.Prepare(funderAccount, pending);
        deletion.Prepare(funderAccount, unverifiable);

        using (var custody = live.Economy.Begin(new()))
        {
            // Exercise a persisted partial payout and an imported pool with no matching debit.
            custody.Set<SavedPlayerBounty>().Find(partial)!.PoolCents--;
            custody.Add(
                new SavedPlayerBounty
                {
                    Kind = PlayerBountyOwnerKind.Character,
                    OwnerId = unverifiable,
                    PoolCents = Funded,
                }
            );
            custody.Add(
                new SavedPlayerBountyPlacement
                {
                    Id = custody.Next("WorldPlayerBountyPlacement"),
                    Kind = PlayerBountyOwnerKind.Character,
                    ActorId = Funder,
                    TargetId = unverifiable,
                    Cents = Funded,
                }
            );
            custody.Commit();
        }

        using CorporationTestClient player = new(fixture, funderAccount);
        using CorporationTestClient staff = new(fixture, staffAccount, roles: PilotRole.GameMasterLow);
        Assert.Same(PilotCallResult.Unsupported, Call(player));
        Assert.IsType<PilotCallResult.Failure>(staff.CallService("bountyProxy", Command, [retired]));
        Assert.IsType<PilotCallResult.Failure>(staff.CallService("bountyProxy", Command, [], new() { ["targetID"] = retired }));
        Assert.Same(PilotCallResult.None, Call(staff));
        Assert.Equal(Funded + OtherFunding, Pool(retired));

        clock.AdvanceWallTime(CharacterDeletionRules.PreparationDelay);
        deletion.Delete(staffAccount, retired);
        deletion.Delete(staffAccount, partial);
        deletion.Delete(funderAccount, unverifiable);
        Assert.Null(fixture.Store.FindPilot(staffAccount, retired));
        Assert.Equal(Funded + OtherFunding, Pool(retired)); // Warm the public pool view before the staff write.
        long beforeFunder = wallet.Balance(Funder);
        long beforeStaff = wallet.Balance(GameMaster);
        var monitor = player.Services.GetRequiredService<WalletBalanceMonitor>();
        monitor.Enter(player.Context);
        SetBalance(GameMaster, long.MaxValue);
        Assert.IsType<PilotCallResult.Failure>(Call(staff));
        Assert.Equal(beforeFunder, wallet.Balance(Funder));
        Assert.Equal(long.MaxValue, wallet.Balance(GameMaster));
        Assert.Equal(Funded + OtherFunding, Pool(retired));
        Assert.Empty(Refunds(player));
        Assert.Empty(Refunds(staff));

        SetBalance(GameMaster, beforeStaff);
        Assert.Same(PilotCallResult.None, Call(staff));
        Assert.Equal(0, Pool(retired));
        Assert.Equal(Funded - 1, Pool(partial));
        Assert.Equal(Funded, Pool(pending));
        Assert.Equal(Funded, Pool(unverifiable));
        Assert.Equal(beforeFunder + Funded / 2, wallet.Balance(Funder));
        Assert.Equal(beforeStaff + OtherFunding / 2, wallet.Balance(GameMaster));
        long funderPlacement = store.Placed(Funder).Single(x => x.Target.Id == retired).Id;
        long staffPlacement = Assert.Single(store.Placed(GameMaster)).Id;
        clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        monitor.Advance(player.Context);
        Assert.Equal(
            (beforeFunder + Funded / 2) / 100d,
            Assert.Single(player.Context.Notifications.OfType<AccountBalanceChanged>()).Balance
        );
        AssertJournal(Assert.Single(Refunds(player)), Funder, funderPlacement, Funded / 2);
        AssertJournal(Assert.Single(Refunds(staff)), GameMaster, staffPlacement, OtherFunding / 2);
        Assert.Same(PilotCallResult.None, Call(staff));
        Assert.Single(Refunds(player));
        Assert.Single(Refunds(staff));

        await live.FlushAsync();
        string snapshot = Path.Combine(Path.GetDirectoryName(fixture.Path)!, "bounty-reimburse-checkpoint.sqlite");
        File.Copy(fixture.Path, snapshot);
        using var reopened = ServerServices.Build(new(snapshot), clock, liveWorld: true, simulationObjects: false, playerBounties: enabled);
        using CorporationTestClient restored = new(reopened, staffAccount, roles: PilotRole.GameMasterLow);
        Assert.Equal(0, Assert.Single(reopened.GetRequiredService<IPlayerBounties>().Read([retired])).Cents);
        Assert.Equal(beforeStaff + OtherFunding / 2, reopened.GetRequiredService<IPilotWalletReader>().Balance(GameMaster));
        Assert.Same(PilotCallResult.None, Call(restored));
        AssertJournal(Assert.Single(Refunds(restored)), GameMaster, staffPlacement, OtherFunding / 2);

        long Create(long account, string name) => creation.Create(account, new(name, 1, 1, 1, 64, [1], [2], 18));

        long Pool(long target) => Assert.Single(store.Read([target])).Cents;

        void SetBalance(long pilot, long balance)
        {
            using var world = live.Economy.Begin(new(pilots: [pilot]));
            var row = world.Set<PilotWallet>().Find(pilot) ?? world.Add(new PilotWallet { PilotId = pilot }).Entity;
            row.Cents = balance;
            world.Commit();
        }

        void AssertJournal(Dictionary<string, object?> journal, long recipient, long placement, long cents)
        {
            Assert.Equal(retired, journal["ownerID1"]);
            Assert.Equal(recipient, journal["ownerID2"]);
            Assert.Equal(placement, journal["referenceID"]);
            Assert.Equal(cents / 100d, journal["amount"]);
            using var metadata = JsonDocument.Parse(BlueMarshal.Text(journal["description"]));
            Assert.Equal(retired.ToString(CultureInfo.InvariantCulture), metadata.RootElement.GetProperty("OWNERIDS").GetString());
        }
    }

    [Fact]
    public void NativeStaffReimbursementRequiresHistoricalMode()
    {
        using TestWorld fixture = new();
        using CorporationTestClient staff = new(fixture, 1000002, roles: PilotRole.GameMasterLow);
        Assert.IsType<PilotCallResult.Failure>(Call(staff));
    }

    private static PilotCallResult Call(CorporationTestClient client) => client.CallService("bountyProxy", Command, []);

    private static IEnumerable<Dictionary<string, object?>> Refunds(CorporationTestClient client)
    {
        var result = client.CallService("account", "GetTransactions", [(long)WalletAccountKey.Cash, null, null, false]);
        var reply = BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
        return Assert
            .IsType<List<object?>>(reply)
            .Select(row => BlueRead.Fields(Assert.IsType<BlueInstance>(row).State))
            .Where(entry => Equals(entry["entryTypeID"], (long)WalletEntryType.PlayerBountyReimbursement));
    }
}
