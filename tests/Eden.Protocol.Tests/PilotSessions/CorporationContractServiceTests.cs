using Eden.Data.World.Alliances;
using Eden.Data.World.Contracts;
using Eden.Data.World.Inventory;
using Eden.Data.World.Skills;
using Eden.Data.World.Structures;
using Eden.Gameplay.Alliances;
using Eden.Gameplay.Contracts;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Persistence;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class CorporationContractServiceTests
{
    private const long Ceo = ContractAssetTestData.Pilot;
    private const long Member = ContractAssetTestData.Other;
    private const long Outsider = CalendarTestData.Other;
    private const long OutsiderAccount = 1000100;
    private const long Station = ContractAssetTestData.Station;
    private const int Master = CorporationWalletRules.MasterKey;
    private const int WalletDivision = Master + 1;
    private const int HangarDivision = CorporationStorageRules.FirstFlag + 1;
    private const int Deliveries = CorporationStorageRules.MarketDeliveriesFlag;
    private const long Budget = 500_000_000;
    private const long Price = 12_345;

    [Fact]
    public async Task NativeCorporateIssueChecksRolesAndDivisionAndAllowsPersonalAcceptanceByMembers()
    {
        using Fixture f = new();
        long item = f.Stock(f.Corporation, f.Office.Id, HangarDivision);
        long inaccessible = f.Stock(f.Corporation, f.Office.Id, HangarDivision + 1);
        long personal = f.Stock(Member, Station, (int)InventoryFlag.Hangar);
        var draft = Request(item, f.Corporation, forCorporation: true);
        long personalBefore = f.PersonalWallet.Balance(Member);
        using (CorporationTestClient member = new(f.Db, 1000002))
        {
            Assert.IsType<PilotCallResult.Failure>(Call(member, "CreateContract", [draft]));
        }
        f.Grant(CorporationRole.ContractManager, CorporationRole.HangarCanQuery2 | CorporationRole.HangarCanTake2);
        using (CorporationTestClient member = new(f.Db, 1000002))
        {
            Assert.Equal(new[] { item }, Picker(member));
            Assert.IsType<PilotCallResult.Failure>(Call(member, "CreateContract", [draft]));
        }
        f.Grant(CorporationRole.ContractManager | CorporationRole.AccountCanTake2, CorporationRole.HangarCanQuery2);
        f.Wallet.SelectDivision(Member, WalletDivision);
        using (CorporationTestClient member = new(f.Db, 1000002))
        {
            Assert.Equal(new[] { item }, Picker(member));
            Assert.IsType<PilotCallResult.Failure>(Call(member, "SplitStack", [Station, item, 7L, true, (long)HangarDivision]));
            Assert.IsType<PilotCallResult.Failure>(Call(member, "CreateContract", [draft]));
        }
        Assert.Equal(Budget, f.Wallet.Balance(Ceo, WalletDivision));

        long issued;
        long offered;
        using (CorporationTestClient issuer = new(f.Db, 1000001))
        {
            var beforeSplit = Picker(issuer).ToHashSet();
            Assert.Equal(true, Reply(Call(issuer, "SplitStack", [Station, item, 7L, true, (long)HangarDivision])));
            long split = Assert.Single(Picker(issuer), id => !beforeSplit.Contains(id));
            draft = Request(split, f.Corporation, forCorporation: true);
            issued = Create(issuer, draft);
            var row = Contract(issuer, issued);
            Assert.Equal(true, row["forCorp"]);
            Assert.Equal(Ceo, row["issuerID"]);
            Assert.Equal((long)f.Corporation, row["issuerCorpID"]);
            Assert.Equal((long)WalletDivision, row["issuerWalletKey"]);
            Assert.Equal((long)f.Corporation, row["assigneeID"]);
            Assert.Equal(1L, Fields(Reply(Call(issuer, "NumOutstandingContracts", [])))["myCorpTotal"]);
            Assert.Equal(0L, Fields(Reply(Call(issuer, "NumOutstandingContracts", [])))["nonCorpForMyCorp"]);

            f.Grant(CorporationRole.NoRole, CorporationRole.NoRole);
            using CorporationTestClient guest = new(f.Db, 1000002);
            using CorporationTestClient outsider = new(f.Db, OutsiderAccount, Outsider);
            var query = new Dictionary<string, object?> { ["availability"] = 2L };
            Assert.Equal(1L, Fields(Reply(Call(guest, "SearchContracts", [], query)))["numFound"]);
            Assert.Equal(0L, Fields(Reply(Call(outsider, "SearchContracts", [], query)))["numFound"]);
            Assert.IsType<PilotCallResult.Failure>(Call(outsider, "GetContract", [issued]));
            Assert.IsType<PilotCallResult.Failure>(Call(guest, "AcceptContract", [issued, true]));
            Assert.IsType<PilotCallResult.Failure>(Call(guest, "CompleteContract", [issued, (long)ContractStatus.Rejected]));
            Assert.IsType<PilotCallResult.Failure>(Call(guest, "DeleteContract", [issued]));
            offered = Assert.IsType<long>(Assert.Single(Manifest(issuer, issued))["itemID"]);
            Assert.Equal(split, offered);
            var accepted = Fields(Reply(Call(guest, "AcceptContract", [issued, false])));
            Assert.Equal(Member, accepted["acceptorID"]);
            Assert.Equal((long)ContractStatus.Finished, accepted["status"]);
            Assert.IsType<PilotCallResult.Failure>(Call(guest, "AcceptContract", [issued, false]));
            Assert.Equal(personalBefore - Price, f.PersonalWallet.Balance(Member));
            Assert.Equal(Budget - 1_000_000 + Price, f.Wallet.Balance(Ceo, WalletDivision));
            Assert.Equal(0, f.Wallet.Balance(Ceo, Master));
        }

        await f.Live.FlushAsync();
        f.Db.Services.Dispose();
        using var reopened = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        var wallet = reopened.GetRequiredService<ICorporationWallet>();
        Assert.Equal(Budget - 1_000_000 + Price, wallet.Balance(Ceo, WalletDivision));
        Assert.Equal(
            new[] { -1_000_000L, Price },
            wallet
                .Journal(Ceo, true, WalletDivision)
                .Where(entry => entry.ReferenceId == issued)
                .OrderBy(entry => entry.Id)
                .Select(entry => entry.AmountCents)
        );
        using WorldDbContext saved = new(f.Db.Path);
        var stock = saved.Set<OwnedItem>();
        Assert.Equal((Member, Station, (int)InventoryFlag.Hangar, 7), Placement(stock.Find(offered)!));
        Assert.Equal(((long)f.Corporation, f.Office.Id, HangarDivision, 13), Placement(stock.Find(item)!));
        Assert.Equal(((long)f.Corporation, f.Office.Id, HangarDivision + 1, 20), Placement(stock.Find(inaccessible)!));
        Assert.Equal((Member, Station, (int)InventoryFlag.Hangar, 20), Placement(stock.Find(personal)!));
        Assert.Empty(saved.Set<SavedContractEscrow>());
    }

    [Fact]
    public async Task NativeCorporateAcceptanceAndAuctionClaimUseCorporateDeliveriesAndSavedWalletDivision()
    {
        using Fixture f = new();
        long item = f.Stock(Outsider, Station, (int)InventoryFlag.Hangar);
        long auctionStock = f.Stock(Outsider, Station, (int)InventoryFlag.Hangar);
        long requested = f.Stock(f.Corporation, f.Office.Id, HangarDivision);
        f.Grant(CorporationRole.ContractManager | CorporationRole.AccountCanTake2, CorporationRole.HangarCanTake2);
        f.Wallet.SelectDivision(Member, WalletDivision);
        long offered;
        long auctionId;
        long lot;
        using (CorporationTestClient seller = new(f.Db, OutsiderAccount, Outsider))
        {
            using CorporationTestClient buyer = new(f.Db, 1000002);
            using CorporationTestClient director = new(f.Db, 1000001);
            long personalBefore = f.PersonalWallet.Balance(Member);

            var exchange = Request(item, f.Corporation);
            DraftFields(exchange)["requestItemTypeList"] = new List<object?>
            {
                new List<object?> { (long)InventoryDefinitions.CivilianMinerType, 3L },
            };
            long exchangeId = Create(seller, exchange);
            offered = Assert.IsType<long>(Assert.Single(Manifest(seller, exchangeId), i => Equals(i["inCrate"], true))["itemID"]);
            var accepted = Fields(Reply(Call(buyer, "AcceptContract", [exchangeId, true])));
            Assert.Equal((long)f.Corporation, accepted["acceptorID"]);
            Assert.Equal((long)WalletDivision, accepted["acceptorWalletKey"]);
            Assert.Equal(Budget - Price, f.Wallet.Balance(Ceo, WalletDivision));

            var auction = Request(auctionStock, null);
            DraftFields(auction)["contractType"] = (long)ContractType.Auction;
            DraftFields(auction)["price"] = 1_000_000d;
            auctionId = Create(seller, auction);
            lot = Assert.IsType<long>(Assert.Single(Manifest(seller, auctionId))["itemID"]);
            Assert.Equal(true, Reply(Call(buyer, "PlaceBid", [auctionId, 1_000_000d, true])));
            Assert.Single(List(Reply(Call(buyer, "GetMyBids", [true])), "contracts"));
            Assert.Empty(List(Reply(Call(buyer, "GetMyBids", [false])), "contracts"));
            Assert.Equal(1L, Fields(Reply(Call(buyer, "CollectMyPageInfo", [])))["numBiddingOnCorp"]);
            Assert.Equal(1_000_000d, Escrow(director));
            object?[] corporateBids = [(long)f.Corporation, (long)ContractStatus.BidOnBy, (long)ContractType.Auction, null];
            Assert.Single(List(Reply(Call(director, "GetContractListForOwner", corporateBids)), "contracts"));
            Assert.Empty(List(Reply(Call(seller, "GetContractListForOwner", corporateBids)), "contracts"));
            Assert.Equal(Budget - Price - 100_000_000, f.Wallet.Balance(Ceo, WalletDivision));
            f.Wallet.SelectDivision(Ceo, Master);
            f.Clock.AdvanceWallTime(TimeSpan.FromDays(1) + TimeSpan.FromSeconds(1));
            object?[] corporateAttention = [(long)f.Corporation, (long)ContractStatus.RequiresAttention, (long)ContractType.Auction, null];
            Assert.Single(List(Reply(Call(director, "GetContractListForOwner", corporateAttention)), "contracts"));
            Assert.Empty(List(Reply(Call(seller, "GetContractListForOwner", corporateAttention)), "contracts"));
            Assert.Equal(true, Reply(Call(director, "FinishAuction", [auctionId, false])));
            Assert.Equal(true, Reply(Call(seller, "FinishAuction", [auctionId, true])));
            Assert.Equal((long)ContractStatus.Finished, Contract(seller, auctionId)["status"]);
            Assert.Equal(0d, Escrow(director));
            Assert.Equal(personalBefore, f.PersonalWallet.Balance(Member));
            Assert.Equal(0, f.Wallet.Balance(Ceo, Master));
        }

        await f.Live.FlushAsync();
        f.Db.Services.Dispose();
        using var reopened = ServerServices.Build(new(f.Db.Path), f.Clock, liveWorld: true);
        var wallet = reopened.GetRequiredService<ICorporationWallet>();
        Assert.Equal(Budget - Price - 100_000_000, wallet.Balance(Ceo, WalletDivision));
        Assert.Contains(
            wallet.Journal(Ceo, true, WalletDivision),
            entry =>
                entry.ReferenceId == auctionId && entry.AmountCents == -100_000_000 && entry.EntryType == WalletEntryType.ContractAuctionBid
        );
        using WorldDbContext saved = new(f.Db.Path);
        var stock = saved.Set<OwnedItem>();
        Assert.Equal(((long)f.Corporation, Station, Deliveries, 7), Placement(stock.Find(offered)!));
        Assert.Equal(((long)f.Corporation, Station, Deliveries, 7), Placement(stock.Find(lot)!));
        Assert.Equal(((long)f.Corporation, f.Office.Id, HangarDivision, 17), Placement(stock.Find(requested)!));
        Assert.Contains(stock, item => item.OwnerId == Outsider && item.LocationId == Station && item.Quantity == 3);
        Assert.Empty(saved.Set<SavedContractEscrow>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeCorporateCourierCollateralAndSettlementFollowTheAcceptingCorporation(bool deliver)
    {
        using Fixture f = new(courier: true);
        long item = f.Stock(Outsider, Station, (int)InventoryFlag.Hangar);
        f.Grant(CorporationRole.ContractManager | CorporationRole.AccountCanTake2, CorporationRole.NoRole);
        f.Wallet.SelectDivision(Member, WalletDivision);
        using CorporationTestClient sender = new(f.Db, OutsiderAccount, Outsider);
        using CorporationTestClient director = new(f.Db, 1000001);
        var request = Request(item, f.Corporation);
        var fields = DraftFields(request);
        fields["contractType"] = (long)ContractType.Courier;
        fields["destinationID"] = (long)ContractAssetTestData.RemoteStation;
        fields["numDays"] = 1L;
        fields["price"] = 0L;
        fields["reward"] = 250d;
        fields["collateral"] = 20_000d;
        long id = Create(sender, request);
        long senderBefore = f.PersonalWallet.Balance(Outsider);
        long courierBefore = f.PersonalWallet.Balance(Member);
        long package;
        using (CorporationTestClient courier = new(f.Db, 1000002))
        {
            var accepted = Fields(Reply(Call(courier, "AcceptContract", [id, true])));
            package = Assert.IsType<long>(accepted["crateID"]);
            Assert.Equal((long)f.Corporation, accepted["acceptorID"]);
            Assert.Equal((long)WalletDivision, accepted["acceptorWalletKey"]);
            Assert.Single(List(Reply(Call(director, "GetMyCurrentContractList", [true, true])), "contracts"));
            Assert.Empty(List(Reply(Call(courier, "GetMyCurrentContractList", [true, false])), "contracts"));
            Assert.Equal(Budget - CourierTestData.Collateral, f.Wallet.Balance(Ceo, WalletDivision));
            Assert.Equal(courierBefore, f.PersonalWallet.Balance(Member));
            Assert.Equal(20_000d, Escrow(courier));

            f.Grant(CorporationRole.NoRole, CorporationRole.NoRole);
            Assert.Equal(0d, Escrow(courier));
            Assert.Equal(20_000d, Escrow(director));
            Assert.IsType<PilotCallResult.Failure>(Call(courier, "CompleteContract", [id, (long)ContractStatus.Failed]));
            if (deliver)
            {
                object?[] handoff = [Member, Station, new List<object?> { package }, 1L, (long)f.Corporation, (long)Deliveries];
                Assert.IsType<PilotCallResult.Failure>(courier.CallService("invbroker", "DeliverToCorpMember", handoff));
                Assert.Same(PilotCallResult.None, director.CallService("invbroker", "DeliverToCorpMember", handoff));
            }
        }

        if (deliver)
        {
            f.Wallet.SelectDivision(Ceo, Master);
            CourierTestData.Load(f.Db, package);
            CourierTestData.Dock(f.Db, 1000002, ContractAssetTestData.RemoteStation);
            using CorporationTestClient carrier = new(f.Db, 1000002);
            var route = Fields(Reply(Call(carrier, "GetCourierContractFromItemID", [package])));
            Assert.Equal(id, route["contractID"]);
            Assert.Equal(true, Reply(Call(carrier, "CompleteContract", [id, (long)ContractStatus.Finished])));
            Assert.Equal(senderBefore, f.PersonalWallet.Balance(Outsider));
            Assert.Equal(Budget + CourierTestData.Reward, f.Wallet.Balance(Ceo, WalletDivision));
        }
        else
        {
            Assert.Equal(true, Reply(Call(director, "CompleteContract", [id, (long)ContractStatus.Failed])));
            Assert.Equal(senderBefore + CourierTestData.Collateral + CourierTestData.Reward, f.PersonalWallet.Balance(Outsider));
            Assert.Equal(Budget - CourierTestData.Collateral, f.Wallet.Balance(Ceo, WalletDivision));
        }
        Assert.Empty(List(Reply(Call(director, "GetMyCurrentContractList", [true, true])), "contracts"));
        Assert.Equal(0d, Escrow(director));
        Assert.Equal(courierBefore, f.PersonalWallet.Balance(Member));

        await f.Live.FlushAsync();
        using WorldDbContext saved = new(f.Db.Path);
        var wrap = saved.Set<OwnedItem>().Find(package);
        if (deliver)
        {
            Assert.Null(wrap);
            Assert.Equal(ContractStatus.Finished, saved.Set<SavedContract>().Find(id)!.Status);
            Assert.Contains(
                saved.Set<OwnedItem>(),
                item => item.OwnerId == Outsider && item.LocationId == ContractAssetTestData.RemoteStation && item.Quantity == 7
            );
        }
        else
        {
            Assert.Equal(((long)f.Corporation, Station, Deliveries, 1), Placement(Assert.IsType<OwnedItem>(wrap)));
            Assert.Equal(ContractStatus.Failed, saved.Set<SavedContract>().Find(id)!.Status);
        }
    }

    [Fact]
    public async Task NativeCorporateAcceptancePreservesTheUpwellDeliveriesLocation()
    {
        using Fixture f = new();
        long structureId = StructureRules.FirstStructureId + 1;
        PassiveCatalogFixture.LoadStructures(new WorldDatabase(f.Db.Path).CatalogPath);
        int system = f.Db.Store.FindPilot(1000001)!.SystemId;
        using (var setup = f.Live.Economy.Begin())
        {
            setup.Add(
                new SavedStructure
                {
                    Id = structureId,
                    TypeId = 35832,
                    Name = "Corporate contract deliveries",
                    CorporationId = f.Corporation,
                    SystemId = system,
                    State = StructureState.ShieldVulnerable,
                    PublicAccess = true,
                    HasCore = true,
                }
            );
            setup.Commit();
        }
        long item = f.Stock(Outsider, structureId, (int)InventoryFlag.Hangar);
        long offered;
        using (CorporationTestClient seller = new(f.Db, OutsiderAccount, Outsider))
        using (CorporationTestClient buyer = new(f.Db, 1000001))
        {
            var draft = Request(item, f.Corporation);
            DraftFields(draft)["startStationID"] = structureId;
            long id = Create(seller, draft);
            offered = Assert.IsType<long>(Assert.Single(Manifest(seller, id))["itemID"]);
            var accepted = Fields(Reply(Call(buyer, "AcceptContract", [id, true])));
            Assert.Equal(structureId, accepted["startStationID"]);
            Assert.Equal((long)f.Corporation, accepted["acceptorID"]);
        }
        await f.Live.FlushAsync();
        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(((long)f.Corporation, structureId, Deliveries, 7), Placement(saved.Set<OwnedItem>().Find(offered)!));
    }

    [Fact]
    public void NativeAllianceAssignmentReachesAnAlliedCorporationWithoutExposingPrivateTermsOutside()
    {
        using Fixture f = new(additionalPilot: true);
        const int alliance = AllianceRules.FirstAllianceId;
        const long unaffiliated = Outsider + 1;
        using (var setup = f.Live.Economy.Begin())
        {
            setup.Add(
                new PilotSkill
                {
                    PilotId = Outsider,
                    TypeId = CorporationRules.ManagementSkill,
                    Points = 250,
                }
            );
            setup.Commit();
        }
        var corporations = f.Db.Services.GetRequiredService<IPlayerCorporations>();
        int ally = corporations.Create(Outsider, PlayerCorporationTests.Details("Allied Pilots", "ALLY")).Corporation.Id;
        using (var setup = f.Live.Economy.Begin())
        {
            setup.Add(
                new SavedAlliance
                {
                    Id = alliance,
                    Name = "Contract Alliance",
                    Ticker = "CALL",
                    CreatorId = Ceo,
                    CreatorCorporationId = f.Corporation,
                    ExecutorCorporationId = f.Corporation,
                }
            );
            setup.Add(new SavedAllianceMember { CorporationId = f.Corporation, AllianceId = alliance });
            setup.Add(new SavedAllianceMember { CorporationId = ally, AllianceId = alliance });
            setup.Commit();
        }
        long item = f.Stock(f.Corporation, f.Office.Id, HangarDivision);
        using CorporationTestClient issuer = new(f.Db, 1000001);
        using CorporationTestClient allyPilot = new(f.Db, OutsiderAccount, Outsider);
        using CorporationTestClient unaligned = new(f.Db, OutsiderAccount + 1, unaffiliated);
        long id = Create(issuer, Request(item, alliance, forCorporation: true));
        var query = new Dictionary<string, object?> { ["availability"] = (long)ContractAvailability.Alliance };
        var match = Fields(Assert.Single(List(Reply(Call(allyPilot, "SearchContracts", [], query)), "contracts")));
        var row = Fields(match["contract"]);
        Assert.Equal(id, row["contractID"]);
        Assert.Equal((long)alliance, row["assigneeID"]);
        Assert.Equal((long)ContractAvailability.Alliance, row["availability"]);
        Assert.Empty(List(Reply(Call(unaligned, "SearchContracts", [], query)), "contracts"));
        Assert.IsType<PilotCallResult.Failure>(Call(unaligned, "GetContract", [id]));
        Assert.IsType<PilotCallResult.Failure>(Call(unaligned, "AcceptContract", [id, false]));
        Assert.IsType<PilotCallResult.Failure>(Call(allyPilot, "CompleteContract", [id, (long)ContractStatus.Rejected]));
        long before = f.PersonalWallet.Balance(Outsider);
        var accepted = Fields(Reply(Call(allyPilot, "AcceptContract", [id, false])));
        Assert.Equal(Outsider, accepted["acceptorID"]);
        Assert.Equal(before - Price, f.PersonalWallet.Balance(Outsider));
    }

    [Fact]
    public void NativeCorporationClosureRequiresSettlementButAllowsAnUnacceptedAssignment()
    {
        using Fixture f = new();
        long corporateStock = f.Stock(f.Corporation, f.Office.Id, HangarDivision);
        long auctionStock = f.Stock(Outsider, Station, (int)InventoryFlag.Hangar);
        long personalStock = f.Stock(Outsider, Station, (int)InventoryFlag.Hangar);
        var corporations = f.Db.Services.GetRequiredService<IPlayerCorporations>();
        using CorporationTestClient director = new(f.Db, 1000001);
        using CorporationTestClient outsider = new(f.Db, OutsiderAccount, Outsider);
        long offer = Create(director, Request(corporateStock, Outsider, forCorporation: true));
        var outgoing = Assert.IsType<PilotCallResult.Failure>(director.Call("ResignFromCEO", [null]));
        Assert.Contains("contracts", outgoing.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Null(corporations.Read(f.Corporation)!.ClosedAt);
        Assert.Equal(true, Reply(Call(director, "DeleteContract", [offer])));

        var auction = Request(auctionStock, f.Corporation);
        DraftFields(auction)["contractType"] = (long)ContractType.Auction;
        DraftFields(auction)["price"] = 1_000d;
        long bidOn = Create(outsider, auction);
        Assert.Equal(true, Reply(Call(director, "PlaceBid", [bidOn, 1_000d, true])));
        var leading = Assert.IsType<PilotCallResult.Failure>(director.Call("ResignFromCEO", [null]));
        Assert.Contains("contracts", leading.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Null(corporations.Read(f.Corporation)!.ClosedAt);
        f.Clock.AdvanceWallTime(TimeSpan.FromDays(1) + TimeSpan.FromSeconds(1));
        Assert.Equal(true, Reply(Call(director, "FinishAuction", [bidOn, false])));
        Assert.Equal(true, Reply(Call(outsider, "FinishAuction", [bidOn, true])));

        long assigned = Create(outsider, Request(personalStock, f.Corporation));
        Assert.Same(PilotCallResult.None, director.Call("ResignFromCEO", [null]));
        Assert.NotNull(corporations.Read(f.Corporation)!.ClosedAt);
        Assert.Equal((long)ContractStatus.Outstanding, Contract(outsider, assigned)["status"]);
        Assert.Equal(true, Reply(Call(outsider, "DeleteContract", [assigned])));
    }

    private static BlueNewObject Request(long item, long? assignee, bool forCorporation = false)
    {
        var draft = ContractServiceTests.Request(item);
        var fields = DraftFields(draft);
        fields["isPrivate"] = assignee is not null;
        fields["assignedToID"] = assignee;
        fields["forCorp"] = forCorporation;
        fields["startStationDivision"] = forCorporation ? (long)HangarDivision : (long)InventoryFlag.Hangar;
        return draft;
    }

    private static Dictionary<string, object?> DraftFields(BlueNewObject draft) => Assert.IsType<Dictionary<string, object?>>(draft.State);

    private static PilotCallResult Call(
        CorporationTestClient client,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    ) => client.CallService("contractProxy", method, args, keywords);

    private static object? Reply(PilotCallResult result)
    {
        Assert.True(result is PilotCallResult.Success, result.ToString());
        return BlueMarshal.Decode(BlueMarshal.Encode(((PilotCallResult.Success)result).Reply));
    }

    private static long Create(CorporationTestClient client, BlueNewObject draft) =>
        Assert.IsType<long>(Assert.Single(Assert.IsType<List<object?>>(Reply(Call(client, "CreateContract", [draft])))));

    private static Dictionary<string, object?> Fields(object? value) =>
        Assert.IsType<Dictionary<string, object?>>(Assert.IsType<BlueInstance>(value).State);

    private static List<object?> List(object? bundle, string field) => Assert.IsType<List<object?>>(Fields(bundle)[field]);

    private static Dictionary<string, object?> Contract(CorporationTestClient client, long id) =>
        Fields(Fields(Reply(Call(client, "GetContract", [id])))["contract"]);

    private static double Escrow(CorporationTestClient client) =>
        Assert.IsType<double>(Fields(Reply(Call(client, "GetMyContractEscrow", [])))["iskEscrow"]);

    private static IEnumerable<Dictionary<string, object?>> Manifest(CorporationTestClient client, long id) =>
        List(Reply(Call(client, "GetContract", [id])), "items").Select(Fields);

    private static IEnumerable<long> Picker(CorporationTestClient client) =>
        Assert
            .IsType<List<object?>>(WireAssertions.Materialize(Call(client, "GetItemsInDockableLocation", [Station, true])))
            .Select(row => Assert.IsType<long>(Assert.IsType<object?[]>(Assert.IsType<BlueConstructor>(row).Arguments[1])[0]));

    private static (long Owner, long Location, int Flag, int Quantity) Placement(OwnedItem item) =>
        (item.OwnerId, item.LocationId, item.FlagId, item.Quantity);

    private sealed class Fixture : IDisposable
    {
        internal TestClock Clock { get; } = CalendarTestData.Clock();
        internal TestWorld Db { get; }
        internal int Corporation { get; }
        internal CorporationOffice Office { get; }
        internal LiveWorld Live => Db.Services.GetRequiredService<LiveWorld>();
        internal ICorporationWallet Wallet => Db.Services.GetRequiredService<ICorporationWallet>();
        internal IPilotWalletReader PersonalWallet => Db.Services.GetRequiredService<IPilotWalletReader>();

        internal Fixture(bool courier = false, bool additionalPilot = false)
        {
            Db = new(clock: Clock, liveWorld: true);
            CalendarTestData.AddPilots(Db, additionalPilot ? 2 : 1);
            if (courier)
            {
                CourierTestData.Prepare(Db);
            }
            ContractTests.Fund(Db, Member, Budget);
            ContractTests.Fund(Db, Outsider, Budget);
            using (CatalogDbContext catalog = new(new WorldDatabase(Db.Path).CatalogPath, writable: true))
            {
                catalog.Database.ExecuteSqlRaw(
                    "INSERT OR REPLACE INTO SourceRecord VALUES ('client/stationoperations','14','{{\"services\":[7]}}')"
                );
            }
            Corporation = CorporationAdministrationTests.CreateAndJoin(Db);
            var storage = Db.Services.GetRequiredService<ICorporationStorage>();
            long rent = storage.Quote(Ceo);
            Wallet.Transfer(Ceo, new(false, Master, Corporation, Master, rent, "Office"));
            Office = storage.Rent(Ceo, rent);
            Wallet.Transfer(Ceo, new(false, Master, Corporation, WalletDivision, Budget, "Contract wallet"));
            Wallet.SelectDivision(Ceo, WalletDivision);
        }

        internal long Stock(long owner, long location, int flag)
        {
            using var action = Live.Economy.Begin();
            var item = action
                .Add(
                    new OwnedItem
                    {
                        Id = InventoryPersistence.NextId(action),
                        OwnerId = owner,
                        LocationId = location,
                        FlagId = flag,
                        TypeId = InventoryDefinitions.CivilianMinerType,
                        Quantity = 20,
                    }
                )
                .Entity;
            action.Commit();
            return item.Id;
        }

        internal void Grant(CorporationRole general, CorporationRole office)
        {
            long flags = (long)office;
            Db.Services.GetRequiredService<ICorporationRoles>()
                .UpdateMembers(Ceo, [new(Member, null, null, null, new((long)general, 0, flags, 0, flags, 0, flags, 0), null, 0)]);
        }

        public void Dispose() => Db.Dispose();
    }
}
