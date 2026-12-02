using Eden.Data.World.Market;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Mail;
using Eden.Gameplay.Market;
using Eden.Protocol.Mail;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Alliances;
using Eden.Protocol.Tests.Persistence;
using Eden.Server;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class MailingListServiceTests
{
    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

    private static Dictionary<string, object?> Fields(object? value) =>
        Assert.IsType<Dictionary<string, object?>>(Assert.IsType<BlueInstance>(value).State);

    private static object?[] Post(long list) =>
        [new List<object?>(), list, null, new BlueUnicode("Fleet update"), new BlueUnicode("Undock soon"), false, false];

    [Fact]
    public void NativeCreateJoinWelcomeAndBroadcastUseTheActualListAndMailWireShapes()
    {
        var clock = CalendarTestData.Clock();
        using TestWorld db = new(clock: clock, liveWorld: true);
        using CourierServiceTests.Client owner = new(db, clock, 1000001);
        using CourierServiceTests.Client member = new(db, clock, 1000002);
        Assert.Same(PilotCallResult.Unsupported, owner.Call("Create", ["Fleet List", 1L, 1L, 0L], "mailingListsMgr"));
        owner.Refresh();
        member.Refresh();
        long id = Assert.IsType<long>(Reply(owner.Call("Create", [new BlueUnicode("Fleet  List"), 1L, 1L, 0L], "mailingListsMgr")));
        var joined = Assert.IsType<Dictionary<long, object?>>(Reply(owner.Call("GetJoinedLists", [], "mailingListsMgr")));
        Assert.Equal(true, Fields(joined[id])["isOwner"]);
        Assert.Equal("fleetlist", Fields(joined[id])["name"]);
        Assert.Empty(Assert.IsType<List<object?>>(Reply(owner.Call("GetWelcomeMail", [id], "mailingListsMgr"))));
        Assert.Null(
            Reply(owner.Call("SaveWelcomeMail", [id, new BlueUnicode("Welcome 学習"), new BlueUnicode("Hello")], "mailingListsMgr"))
        );
        var welcome = Fields(Assert.Single(Assert.IsType<List<object?>>(Reply(owner.Call("GetWelcomeMail", [id], "mailingListsMgr")))));
        Assert.Equal("Welcome 学習", welcome["title"]);
        Assert.Equal("Hello", welcome["body"]);
        var subscription = Fields(Reply(member.Call("Join", ["FLEETLIST"], "mailingListsMgr")));
        Assert.Equal(id, subscription["id"]);
        Assert.Equal(false, subscription["isMuted"]);
        clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        member.Advance();
        var automatic = Assert.Single(member.Context.Notifications.OfType<MailSent>());
        var automaticArgs = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(automatic.Arguments)));
        Assert.Equal(8, automaticArgs.Length);
        Assert.Equal(id, automaticArgs[1]);
        Assert.Equal(id, automaticArgs[4]);
        Assert.Equal(32L, automaticArgs[7]);
        var memberSync = Fields(Reply(member.Call("SyncMail", [null, 0L], "mailMgr")));
        var welcomeHeader = Fields(Assert.Single(Assert.IsType<List<object?>>(memberSync["newMail"])));
        Assert.Equal(id, Assert.IsType<long>(welcomeHeader["senderID"]));
        Assert.Equal(id, Assert.IsType<long>(welcomeHeader["toListID"]));

        long posted = Assert.IsType<long>(Reply(member.Call("SendMail", Post(id), "mailMgr")));
        clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        owner.Advance();
        var broadcast = Assert.Single(owner.Context.Notifications.OfType<MailSent>());
        var args = Assert.IsType<object?[]>(BlueMarshal.Decode(BlueMarshal.Encode(broadcast.Arguments)));
        Assert.Equal(8, args.Length);
        Assert.Equal(posted, args[0]);
        Assert.Empty(Assert.IsType<List<object?>>(args[3]));
        Assert.Equal(id, args[4]);
        var synced = Fields(Reply(owner.Call("SyncMail", [null, 0L], "mailMgr")));
        var header = Fields(Assert.Single(Assert.IsType<List<object?>>(synced["newMail"])));
        Assert.Equal(id, Assert.IsType<long>(header["toListID"]));
        Assert.Equal("", BlueMarshal.Text(header["toCharacterIDs"]));
        var fetched = Reply(owner.Call("GetMailHeaders", [new List<object?> { posted }], "mailMgr"));
        var fetchedHeader = Fields(Assert.Single(Assert.IsType<List<object?>>(fetched)));
        Assert.Equal(id, Assert.IsType<long>(fetchedHeader["toListID"]));
    }

    [Fact]
    public void RolesSelfDemotionAndKicksEmitCallbacksOnlyForKnownMemberships()
    {
        var clock = CalendarTestData.Clock();
        using TestWorld db = new(clock: clock);
        using CourierServiceTests.Client owner = new(db, clock, 1000001);
        using CourierServiceTests.Client member = new(db, clock, 1000002);
        owner.Refresh();
        member.Refresh();
        long id = Assert.IsType<long>(Reply(owner.Call("Create", ["Roles", 1L, 1L, 0d], "mailingListsMgr")));
        Reply(member.Call("Join", ["Roles"], "mailingListsMgr"));
        List<object?> members = [MailingListTestData.Member];
        Assert.Null(Reply(owner.Call("SetMembersOperator", [id, members], "mailingListsMgr")));
        clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        member.Advance();
        Assert.Equal("OnMailingListSetOperator", Assert.Single(member.Context.Notifications.OfType<MailingListRoleChanged>()).Name);
        member.Context.Notifications.Clear();
        Assert.Null(Reply(member.Call("SetMembersClear", [id, members], "mailingListsMgr")));
        clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        member.Advance();
        Assert.Equal("OnMailingListSetClear", Assert.Single(member.Context.Notifications.OfType<MailingListRoleChanged>()).Name);
        Assert.Null(Reply(owner.Call("KickMembers", [id, members], "mailingListsMgr")));
        clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        member.Advance();
        var left = Assert.Single(member.Context.Notifications.OfType<MailingListLeft>());
        Assert.Equal(new object?[] { id, MailingListTestData.Member }, left.Arguments);
        Assert.IsType<PilotCallResult.Failure>(member.Call("Join", ["Roles"], "mailingListsMgr"));
        Assert.Null(Reply(owner.Call("ClearEntityAccess", [id, MailingListTestData.Member], "mailingListsMgr")));
        Assert.Equal(id, Fields(Reply(member.Call("Join", ["Roles"], "mailingListsMgr")))["id"]);
    }

    [Fact]
    public async Task OwnerBiomassRetiresTheListAndPreservesHistoricalMessagesAcrossReopen()
    {
        var clock = CalendarTestData.Clock();
        using TestWorld db = new(clock: clock, liveWorld: true);
        var live = db.Services.GetRequiredService<LiveWorld>();
        var lists = MailingListTestData.Store(db);
        const long ownerId = MailingListTestData.Owner;
        const long memberId = MailingListTestData.Member;
        long owned = lists.Create(ownerId, "Biomass fleet", MailingListTestData.Open, Guid.NewGuid());
        long other = lists.Create(memberId, "Other fleet", MailingListTestData.Open, Guid.NewGuid());
        lists.Join(memberId, "Biomass fleet", Guid.NewGuid());
        lists.Join(ownerId, "Other fleet", Guid.NewGuid());
        long message = MailTestData.Store(db).Send(ownerId, MailingListTestData.Broadcast(owned), Guid.NewGuid());
        long replacement;
        using (CourierServiceTests.Client member = new(db, clock, 1000002))
        {
            member.Refresh();
            Reply(member.Call("GetJoinedLists", [], "mailingListsMgr"));
            var deletion = db.Services.GetRequiredService<ICharacterDeletion>();
            deletion.Prepare(1000001, ownerId);
            clock.AdvanceWallTime(CharacterDeletionRules.PreparationDelay);
            deletion.Delete(1000001, ownerId);

            member.Advance();
            Assert.Equal(owned, Assert.Single(member.Context.Notifications.OfType<MailingListDeleted>()).ListId);
            Assert.Equal(other, Assert.Single(lists.Joined(memberId)).Id);
            Assert.Single(lists.Members(memberId, other));
            replacement = lists.Create(memberId, "Biomass Fleet", MailingListTestData.Open, Guid.NewGuid());
            Assert.NotEqual(owned, replacement);
        }
        await live.FlushAsync();
        db.Services.Dispose();
        using var reopened = ServerServices.Build(new(db.Path), clock, liveWorld: true);
        lists = reopened.GetRequiredService<IPilotMailingLists>();
        Assert.Equal("Biomass fleet", lists.Info(memberId, owned)!.Name.Display);
        Assert.Equal(new[] { other, replacement }, lists.Joined(memberId).Select(list => list.Id));
        var mail = reopened.GetRequiredService<IPilotMail>();
        Assert.Equal(owned, Assert.Single(mail.Headers(memberId, [message])).ListId);
        Assert.Equal(MailTestData.Draft.Body, mail.Body(memberId, message, false, Guid.NewGuid()));
    }

    [Fact]
    public void AccessEditorLookupReturnsNativeOwnerRowsAndSettingsValidateAllArguments()
    {
        var clock = CalendarTestData.Clock();
        using TestWorld db = new(clock: clock);
        using CourierServiceTests.Client owner = new(db, clock, 1000001);
        owner.Refresh();
        var found = Fields(
            Assert.Single(Assert.IsType<List<object?>>(Reply(owner.Call("LookupPCOwners", ["Eden Wing", 2L], "lookupSvc"))))
        );
        Assert.Equal(MailingListTestData.Member, found["ownerID"]);
        Assert.Equal(1L, found["groupID"]);
        Assert.Equal(1373L, found["typeID"]);
        long id = Assert.IsType<long>(Reply(owner.Call("Create", ["Access", 1L, 1L, 0L], "mailingListsMgr")));
        Dictionary<long, object?> access = new() { [MailingListTestData.Member] = 0L };
        Assert.Null(Reply(owner.Call("SetEntitiesAccess", [id, access], "mailingListsMgr")));
        var settings = Fields(Reply(owner.Call("GetSettings", [id], "mailingListsMgr")));
        Assert.Equal(0L, Assert.IsType<Dictionary<long, object?>>(settings["access"])[MailingListTestData.Member]);
        Assert.Equal(0L, settings["mailCost"]);
        Assert.Null(Reply(owner.Call("SetDefaultAccess", [id, 0L, 0L, 0d], "mailingListsMgr")));
        Assert.Equal(0L, Fields(Reply(owner.Call("GetSettings", [id], "mailingListsMgr")))["defaultAccess"]);
        Assert.IsType<PilotCallResult.Failure>(owner.Call("Create", ["Paid", 1L, 1L, 1_000_001L], "mailingListsMgr"));
        Assert.IsType<PilotCallResult.Failure>(owner.Call("SetDefaultAccess", [id, 1L, 1L, 1.5d], "mailingListsMgr"));
        Assert.IsType<PilotCallResult.Failure>(owner.Call("SetDefaultAccess", [id, 1L, 3L, 0L], "mailingListsMgr"));
        Assert.IsType<PilotCallResult.Failure>(owner.Call("SetMembersMuted", [id, new List<object?> { true }], "mailingListsMgr"));
        Assert.IsType<PilotCallResult.Failure>(
            owner.Call("GetSettings", [id], "mailingListsMgr", new() { ["pilotID"] = MailingListTestData.Member })
        );
        Assert.Null(Reply(owner.Call("Delete", [id], "mailingListsMgr")));
        Assert.Equal("Access", Fields(Reply(owner.Call("GetInfo", [id], "mailingListsMgr")))["displayName"]);
    }

    [Fact]
    public async Task NativePaidListMailRequotesAndCommitsOneChargePerDestination()
    {
        const long ownerId = MailingListTestData.Owner;
        const long memberId = MailingListTestData.Member;
        var clock = CalendarTestData.Clock();
        using TestWorld db = new(clock: clock, liveWorld: true);
        var live = db.Services.GetRequiredService<LiveWorld>();
        var mail = MailTestData.Store(db);
        using (var world = live.Economy.Begin(new(pilots: [ownerId, memberId])))
        {
            world.Pilots.Find(ownerId)!.CorporationId = 1000035;
            world.Add(new PilotWallet { PilotId = memberId, Cents = 9_000 });
            world.Commit();
        }
        long id;
        long delivered;
        using (CourierServiceTests.Client owner = new(db, clock, 1000001))
        using (CourierServiceTests.Client member = new(db, clock, 1000002))
        {
            owner.Refresh();
            member.Refresh();
            id = Assert.IsType<long>(Reply(owner.Call("Create", ["Paid posts", 1L, 1L, 40L], "mailingListsMgr")));
            Assert.Equal(40L, Fields(Reply(owner.Call("GetSettings", [id], "mailingListsMgr")))["mailCost"]);
            Assert.Null(Reply(owner.Call("SetContactCost", [25L], "account")));
            Assert.Null(Reply(owner.Call("SaveWelcomeMail", [id, "Welcome", "Hello"], "mailingListsMgr")));
            Assert.Equal(id, Fields(Reply(member.Call("Join", ["Paid posts"], "mailingListsMgr")))["id"]);
            var welcome = Assert.Single(mail.Sync(memberId, null, 0).New);
            Assert.Equal(id, welcome.SenderId);
            Assert.Equal("Welcome", welcome.Subject);
            Assert.Empty(Journal(member));
            Quote(Send(), 40L);
            Assert.IsType<PilotCallResult.Failure>(member.Call("SetDefaultAccess", [id, 1L, 1L, 1L], "mailingListsMgr"));
            Assert.Null(Reply(owner.Call("SetDefaultAccess", [id, 1L, 1L, 75d], "mailingListsMgr")));
            Assert.Equal(75L, Fields(Reply(owner.Call("GetSettings", [id], "mailingListsMgr")))["cost"]);
            Quote(Send(40), 75L);
            Quote(Send(75, includeOwner: true), 100L);
            Assert.IsType<PilotCallResult.Failure>(Send(100, includeOwner: true));
            Assert.Empty(Journal(member));
            Assert.Empty(mail.Sync(ownerId, null, 0).New);
            Assert.Equal(MailStatus.Automated, Assert.Single(mail.Sync(memberId, null, 0).Status).Status);
            Assert.Equal(90d, Reply(member.Call("GetCashBalance", [], "account")));

            using (var world = live.Economy.Begin(new(pilots: [memberId])))
            {
                world.Set<PilotWallet>().Find(memberId)!.Cents = 12_000;
                world.Commit();
            }
            var members = new List<object?> { memberId };
            Assert.Null(Reply(owner.Call("SetMembersMuted", [id, members], "mailingListsMgr")));
            Assert.IsType<PilotCallResult.Failure>(Send(100, includeOwner: true));
            Assert.Empty(Journal(member));
            Assert.Null(Reply(owner.Call("SetMembersClear", [id, members], "mailingListsMgr")));
            delivered = Assert.IsType<long>(Reply(Send(100, includeOwner: true)));
            Assert.Equal(20d, Reply(member.Call("GetCashBalance", [], "account")));
            Assert.Equal(delivered, Assert.Single(mail.Sync(ownerId, null, 0).New).Id);
            Assert.Equal(2, mail.Sync(memberId, null, 0).New.Count);
            Assert.Equal(MailStatus.Automated | MailStatus.Replied, mail.Sync(memberId, null, 0).Status.First().Status);
            var charges = Journal(member).ToDictionary(row => (long)row["referenceID"]!);
            Assert.Equal(2, charges.Count);
            Assert.All(charges.Values, row => Assert.Equal((long)WalletEntryType.Cspa, row["entryTypeID"]));
            Assert.Equal(-75d, charges[id]["amount"]);
            Assert.Equal(-25d, charges[ownerId]["amount"]);
            Assert.Empty(Journal(owner));

            PilotCallResult Send(long? approval = null, bool includeOwner = false)
            {
                var arguments = Post(id);
                if (includeOwner)
                {
                    arguments[0] = new List<object?> { ownerId };
                }
                arguments[5] = welcome.Id;
                return member.Call("SendMail", arguments, "mailMgr", approval is long cost ? new() { ["approvedCost"] = cost } : null);
            }
        }
        await live.FlushAsync();
        db.Services.Dispose();
        using var reopened = ServerServices.Build(new(db.Path), clock, liveWorld: true);
        var lists = reopened.GetRequiredService<IPilotMailingLists>();
        Assert.Equal(75L, lists.Settings(ownerId, id).Defaults.MailCostIsk);
        Assert.Equal(2_000L, reopened.GetRequiredService<IPilotWalletReader>().Balance(memberId));
        var journal = reopened.GetRequiredService<ICorporationWallet>().Journal(memberId, false, (int)WalletAccountKey.Cash);
        Assert.Equal(-7_500L, Assert.Single(journal, row => row.ReferenceId == id).AmountCents);
        Assert.Equal(delivered, Assert.Single(reopened.GetRequiredService<IPilotMail>().Sync(ownerId, null, 0).New).Id);

        static void Quote(PilotCallResult result, long expected)
        {
            var quote = Assert.IsType<PilotCallResult.NamedFailure>(result);
            Assert.Equal("ContactCostNotApproved", quote.Name);
            var values = BlueRead.Fields(BlueMarshal.Decode(BlueMarshal.Encode(quote.Values)));
            Assert.Equal(expected, values["totalCost"]);
        }

        static IEnumerable<Dictionary<string, object?>> Journal(CourierServiceTests.Client client) =>
            Assert.IsType<List<object?>>(Reply(client.Call("GetTransactions", [1000L, null, null, false], "account"))).Select(Fields);
    }

    [Fact]
    public async Task ExistingListsUpgradeWithFreePostingAndPreserveMembership()
    {
        const long owner = MailingListTestData.Owner;
        const long member = MailingListTestData.Member;
        var clock = CalendarTestData.Clock();
        using TestWorld db = new(clock: clock, liveWorld: true);
        var lists = MailingListTestData.Store(db);
        long id = lists.Create(owner, "Legacy", MailingListTestData.Open, Guid.Empty);
        lists.Join(member, "Legacy", Guid.Empty);
        await db.Services.GetRequiredService<LiveWorld>().FlushAsync();
        db.Services.Dispose();
        using (WorldDbContext old = new(db.Path))
        {
            old.Database.ExecuteSqlRaw("ALTER TABLE WorldMailingList DROP COLUMN MailCostIsk; PRAGMA user_version=274;");
        }

        WorldInitialization.Initialize(new WorldDatabase(db.Path), clock);
        using var reopened = ServerServices.Build(new(db.Path), clock, liveWorld: true);
        lists = reopened.GetRequiredService<IPilotMailingLists>();
        Assert.Equal(0L, lists.Settings(owner, id).Defaults.MailCostIsk);
        Assert.Equal(id, Assert.Single(lists.Joined(member)).Id);
        var mail = reopened.GetRequiredService<IPilotMail>();
        long message = mail.Send(member, MailingListTestData.Broadcast(id), Guid.Empty);
        Assert.Equal(message, Assert.Single(mail.Sync(owner, null, 0).New).Id);
    }

    [Fact]
    public async Task NativeOrganizationAccessLookupPrecedenceAndEvictionSurviveCheckpoint()
    {
        var clock = CalendarTestData.Clock();
        using TestWorld db = new(clock: clock, liveWorld: true);
        var setup = AllianceSocialTests.Admit(db, clock);
        long id;
        const string name = "Organization Access";
        using (CourierServiceTests.Client owner = new(db, clock, 1000001))
        using (CourierServiceTests.Client member = new(db, clock, 1000002))
        {
            owner.Refresh();
            member.Refresh();
            CheckLookup("Applicant Corporation", setup.Member, 2, 2);
            CheckLookup("Eden Alliance", setup.Alliance, 16159, 32);
            id = Assert.IsType<long>(Reply(owner.Call("Create", [name, 0L, 1L, 0L], "mailingListsMgr")));
            Assert.IsType<PilotCallResult.Failure>(member.Call("Join", [name], "mailingListsMgr"));
            SetAccess(new() { [setup.Alliance] = 1L });
            Assert.Equal(id, Fields(Reply(member.Call("Join", [name], "mailingListsMgr")))["id"]);

            SetAccess(new() { [setup.Member] = 0L });
            clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
            member.Advance();
            Assert.Equal(
                new object?[] { id, AllianceCreationTests.Other },
                Assert.Single(member.Context.Notifications.OfType<MailingListLeft>()).Arguments
            );
            Assert.IsType<PilotCallResult.Failure>(member.Call("Join", [name], "mailingListsMgr"));
            SetAccess(new() { [AllianceCreationTests.Other] = 1L });
            Assert.Equal(id, Fields(Reply(member.Call("Join", [name], "mailingListsMgr")))["id"]);

            SetAccess(
                new()
                {
                    [setup.Alliance] = 0L,
                    [setup.Member] = 1L,
                    [setup.Founder] = 0L,
                }
            );
            Assert.Null(Reply(owner.Call("ClearEntityAccess", [id, AllianceCreationTests.Other], "mailingListsMgr")));
            Assert.Equal(id, Fields(Reply(member.Call("Join", [name], "mailingListsMgr")))["id"]);
            Assert.Null(Reply(owner.Call("ClearEntityAccess", [id, (long)setup.Member], "mailingListsMgr")));
            Assert.Empty(
                Assert.IsAssignableFrom<System.Collections.IDictionary>(Reply(member.Call("GetJoinedLists", [], "mailingListsMgr")))
            );
            Assert.IsType<PilotCallResult.Failure>(member.Call("Join", [name], "mailingListsMgr"));

            Dictionary<long, object?> invalid = new() { [setup.Alliance] = 1L, [long.MaxValue] = 1L };
            Assert.IsType<PilotCallResult.Failure>(owner.Call("SetEntitiesAccess", [id, invalid], "mailingListsMgr"));

            void SetAccess(Dictionary<long, object?> rules) =>
                Assert.Null(Reply(owner.Call("SetEntitiesAccess", [id, rules], "mailingListsMgr")));

            void CheckLookup(string query, long ownerId, long typeId, long groupId)
            {
                var row = Fields(
                    Assert.Single(Assert.IsType<List<object?>>(Reply(owner.Call("LookupPCOwners", [query, 3L], "lookupSvc"))))
                );
                Assert.Equal(ownerId, row["ownerID"]);
                Assert.Equal(query, row["ownerName"]);
                Assert.Equal(typeId, row["typeID"]);
                Assert.Equal(groupId, row["groupID"]);
            }
        }
        await db.Services.GetRequiredService<LiveWorld>().FlushAsync();
        db.Services.Dispose();
        using var reopened = ServerServices.Build(new(db.Path), clock, liveWorld: true);
        var lists = reopened.GetRequiredService<IPilotMailingLists>();
        var access = lists.Settings(AllianceCreationTests.Ceo, id).Access;
        Assert.Equal(2, access.Count);
        Assert.Equal(MailingListAccess.Blocked, access[setup.Alliance]);
        Assert.Equal(MailingListAccess.Blocked, access[setup.Founder]);
        Assert.Equal(MailingListRole.Owner, Assert.Single(lists.Members(AllianceCreationTests.Ceo, id)).Value);
        Assert.Throws<InvalidDataException>(() => lists.Join(AllianceCreationTests.Other, name, Guid.NewGuid()));
    }

    [Theory]
    [InlineData("SetMembersMuted", 0, "OnMailingListSetMuted")]
    [InlineData("SetMembersOperator", 2, "OnMailingListSetOperator")]
    [InlineData("SetMembersClear", 1, "OnMailingListSetClear")]
    public void NativeRoleAndMemberRepliesHaveThePinnedValues(string method, long role, string eventName)
    {
        var clock = CalendarTestData.Clock();
        using TestWorld db = new(clock: clock);
        using CourierServiceTests.Client owner = new(db, clock, 1000001);
        using CourierServiceTests.Client member = new(db, clock, 1000002);
        owner.Refresh();
        member.Refresh();
        long id = Assert.IsType<long>(Reply(owner.Call("Create", ["Flags", 1L, 1L, 0L], "mailingListsMgr")));
        Reply(member.Call("Join", ["Flags"], "mailingListsMgr"));
        Assert.Null(Reply(owner.Call(method, [id, new List<object?> { MailingListTestData.Member }], "mailingListsMgr")));
        var members = Assert.IsType<Dictionary<long, object?>>(Reply(owner.Call("GetMembers", [id], "mailingListsMgr")));
        Assert.Equal(3L, members[MailingListTestData.Owner]);
        Assert.Equal(role, members[MailingListTestData.Member]);
        clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        member.Advance();
        var change = Assert.Single(member.Context.Notifications.OfType<MailingListRoleChanged>());
        Assert.Equal(eventName, change.Name);
        Assert.Equal(new object?[] { id }, BlueMarshal.Decode(BlueMarshal.Encode(change.Arguments)));
    }

    [Theory]
    [InlineData("MarkAsReadByList", MailStatus.Read)]
    [InlineData("MarkAsUnreadByList", MailStatus.None)]
    [InlineData("MoveToTrashByList", MailStatus.Trashed)]
    public void NativeListMailboxActionsUseOnlyTheCallersCopy(string method, MailStatus expected)
    {
        var clock = CalendarTestData.Clock();
        using TestWorld db = new(clock: clock);
        var lists = MailingListTestData.Store(db);
        long id = lists.Create(MailingListTestData.Owner, "Select", MailingListTestData.Open, Guid.NewGuid());
        lists.Join(MailingListTestData.Member, "Select", Guid.NewGuid());
        long message = MailTestData.Store(db).Send(MailingListTestData.Owner, MailingListTestData.Broadcast(id), Guid.NewGuid());
        if (method == "MarkAsUnreadByList")
        {
            MailTestData.Store(db).Change(MailingListTestData.Member, new MailSelection.List(id), MailOperation.Read, 0, Guid.NewGuid());
        }
        using CourierServiceTests.Client member = new(db, clock, 1000002);
        member.Refresh();
        Assert.Null(Reply(member.Call(method, [id], "mailMgr")));
        Assert.Equal(expected, Assert.Single(MailTestData.Store(db).Sync(MailingListTestData.Member, null, 0).Status).Status);
        Assert.Equal(message, Assert.Single(MailTestData.Store(db).Sync(MailingListTestData.Owner, null, 0).New).Id);
        Assert.Equal(MailStatus.None, Assert.Single(MailTestData.Store(db).Sync(MailingListTestData.Owner, null, 0).Status).Status);
    }

    [Fact]
    public void UnknownExternalJoinDoesNotCauseARoleCallbackBeforeCacheRefreshAndDeletionRemovesTheMembership()
    {
        var clock = CalendarTestData.Clock();
        using TestWorld db = new(clock: clock);
        var lists = MailingListTestData.Store(db);
        using CourierServiceTests.Client observer = new(db, clock, 1000002);
        observer.Refresh();
        long id = lists.Create(MailingListTestData.Owner, "External", MailingListTestData.Open, Guid.NewGuid());
        lists.Join(MailingListTestData.Member, "External", Guid.NewGuid());
        lists.ChangeMembers(MailingListTestData.Owner, id, [MailingListTestData.Member], MailingListRole.Operator, Guid.NewGuid());
        clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        observer.Advance();
        Assert.Empty(observer.Context.Notifications.OfType<MailingListRoleChanged>());
        Assert.True(
            Fields(Assert.IsType<Dictionary<long, object?>>(Reply(observer.Call("GetJoinedLists", [], "mailingListsMgr")))[id])[
                "isOperator"
            ]
                is true
        );
        lists.ChangeMembers(MailingListTestData.Owner, id, [MailingListTestData.Member], MailingListRole.Muted, Guid.NewGuid());
        clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        observer.Advance();
        Assert.Single(observer.Context.Notifications.OfType<MailingListRoleChanged>());
        lists.Delete(MailingListTestData.Owner, id, Guid.NewGuid());
        clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        observer.Advance();
        Assert.Equal(id, Assert.Single(observer.Context.Notifications.OfType<MailingListDeleted>()).ListId);
    }
}
