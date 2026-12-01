using Eden.Data.World.Characters;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Transport;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class SubscriptionServiceTests
{
    private static readonly string[] StoreMethods = ["get_offers", "get_products", "get_categories"];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StoreCatalogsAdvertiseOnlyTheInGameAccountOffersBeforeAndAfterSelection(bool permanentOmega)
    {
        using TestWorld world = new(liveWorld: true);
        using (var setup = new WorldActionScope(new(world.Path)))
        {
            setup.World.Set<Account>().Find(1000001L)!.CloneGrade = permanentOmega ? AccountCloneGrade.Omega : AccountCloneGrade.Alpha;
            setup.Commit();
        }
        var pilot = world.Store.FindPilot(1000001)!;
        using var scope = world.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(world.Store, p, TimeProvider.System, new(), world.Objects),
            42,
            SignedSettings.Empty
        );
        for (int phase = 0; phase < 2; phase++)
        {
            foreach (string method in StoreMethods)
            {
                Assert.Equal(3, Assert.IsType<List<object?>>(Decode(Call(method, new object?[] { 4L }))).Count);
                foreach (long storeId in new long[] { 5, 9 })
                {
                    Assert.Empty(Assert.IsType<List<object?>>(Decode(Call(method, new object?[] { storeId }))));
                }
                foreach (
                    object? args in new object?[]
                    {
                        null,
                        Array.Empty<object?>(),
                        new List<object?> { 4L },
                        new object?[] { null },
                        new object?[] { "4" },
                        new object?[] { true },
                        new object?[] { 0L },
                        new object?[] { 1L },
                        new object?[] { long.MaxValue },
                        new object?[] { 4L, 5L },
                    }
                )
                {
                    Assert.IsType<PilotCallResult.Failure>(Call(method, args));
                }
                Assert.IsType<PilotCallResult.Failure>(Call(method, new object?[] { 4L }, new() { ["accountID"] = 1000002L }));
            }
            Assert.Same(PilotCallResult.Unsupported, Call("unknown_store_method", new object?[] { 4L }));
            var offers = Assert.IsType<List<object?>>(Decode(Call("get_offers", new object?[] { 4L })));
            var categories = Assert.IsType<List<object?>>(Decode(Call("get_categories", new object?[] { 4L })));
            var products = Assert.IsType<List<object?>>(Decode(Call("get_products", new object?[] { 4L })));
            var omega = BlueRead.Fields(offers[0]);
            var training = BlueRead.Fields(offers[1]);
            var resculpt = BlueRead.Fields(offers[2]);
            Assert.Equal(new long[] { 9200001, 9200002, 9200003 }, offers.Select(offer => BlueRead.Fields(offer)["id"]).Cast<long>());
            Assert.Equal(new long[] { 500, 485, 100 }, offers.Select(offer => (long)OfferPrice(BlueRead.Fields(offer))["price"]!));
            Assert.Equal("PLX", BlueRead.Text(OfferPrice(omega)["currency"]));
            Assert.Equal(!permanentOmega, Assert.IsType<bool>(omega["canPurchase"]));
            Assert.Equal(0L, OfferProduct(omega)["typeId"]);
            Assert.Equal((long)AccountEntitlementRules.AccountBoundTrainingCertificateType, OfferProduct(training)["typeId"]);
            Assert.Equal((long)AccountEntitlementRules.CharacterResculptCertificateType, OfferProduct(resculpt)["typeId"]);
            Assert.Equal(
                products.Select(product => BlueRead.Fields(product)["id"]),
                offers.Select(offer => OfferProduct(BlueRead.Fields(offer))["id"])
            );
            var omegaCategory = BlueRead.Fields(categories[1]);
            Assert.Equal(omegaCategory["id"], BlueRead.Fields(Assert.Single(Assert.IsType<List<object?>>(omega["categories"])))["id"]);
            Assert.Equal("gametime", BlueRead.Text(Assert.Single(Assert.IsType<List<object?>>(omegaCategory["tags"]))));
            Assert.Equal(BlueRead.Fields(categories[0])["id"], BlueRead.Fields(omegaCategory["parent"])["id"]);
            Assert.Equal(
                !permanentOmega,
                Assert.IsType<bool>(BlueRead.Fields(Decode(Call("can_purchase_offer", new object?[] { "VEVC-9200001" })))["canPurchase"])
            );
            Assert.False(
                Assert.IsType<bool>(BlueRead.Fields(Decode(Call("can_purchase_offer", new object?[] { "VEVC-10000" })))["canPurchase"])
            );
            if (!context.Selected)
            {
                context.Select(pilot);
            }
        }
        Assert.Equal(pilot, context.Pilot);
        Assert.Equal(pilot, world.Store.FindPilot(1000001));
        Assert.Empty(context.Notifications);
        Assert.Empty(context.NotificationsBeforeFlight);

        static Dictionary<string, object?> OfferPrice(Dictionary<string, object?> offer) =>
            BlueRead.Fields(Assert.Single(Assert.IsType<List<object?>>(offer["offerPricings"])));

        static Dictionary<string, object?> OfferProduct(Dictionary<string, object?> offer) =>
            BlueRead.Fields(Assert.Single(Assert.IsType<List<object?>>(offer["products"])));

        PilotCallResult Call(string method, object? args, Dictionary<string, object?>? keywords = null) =>
            router.Call(
                context,
                "storeManager",
                method,
                BlueMarshal.Decode(BlueMarshal.Encode(args)),
                _ => { },
                keywords ?? new() { ["machoVersion"] = 1L }
            );
    }

    [Fact]
    public void NativeStorePurchaseUsesTheAuthenticatedPilotAndDebitsOnlySuccessfulOrders()
    {
        TestClock clock = new(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
        using TestWorld world = new(clock: clock, liveWorld: true);
        using (var setup = new WorldActionScope(new(world.Path)))
        {
            setup.World.Set<Account>().Find(1000001L)!.PlexBalance = 600;
            setup.World.Set<Account>().Find(1000002L)!.PlexBalance = 300;
            setup.Commit();
        }
        var vault = world.Services.GetRequiredService<IPlexVault>();
        var pilot = world.Store.FindPilot(1000001)!;
        var other = world.Store.FindPilot(1000002)!;
        using var scope = world.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(world.Store, p, clock, new(), world.Objects),
            42,
            SignedSettings.Empty
        );

        Dictionary<string, object?> nativeOptions = new()
        {
            ["from_character_id"] = pilot.PilotId,
            ["to_character_id"] = null,
            ["message"] = string.Empty,
            ["is_game_time"] = false,
            ["store_id"] = 4L,
            ["machoVersion"] = 1L,
        };
        object?[] purchase = [9200002L, "PLX", 1L];
        Assert.Same(PilotCallResult.Unsupported, Buy(purchase, nativeOptions));
        context.Select(pilot);
        Assert.IsType<PilotCallResult.Failure>(Buy(purchase, new(nativeOptions) { ["from_character_id"] = other.PilotId }));
        Assert.IsType<PilotCallResult.Failure>(Buy(purchase, new(nativeOptions) { ["to_character_id"] = other.PilotId }));
        Assert.IsType<PilotCallResult.Failure>(Buy(purchase, new(nativeOptions) { ["store_id"] = 9L }));
        Assert.IsType<PilotCallResult.Failure>(Buy([9200002L, "ISK", 1L], nativeOptions));
        Assert.IsType<PilotCallResult.Failure>(Buy([9200002L, "PLX", 0L], nativeOptions));
        Assert.Same(PilotCallResult.None, Buy([100L, "PLX", 1L], nativeOptions));
        Assert.Same(PilotCallResult.None, Buy([9200002L, "PLX", 2L], nativeOptions));
        Assert.Equal(600, vault.Balance(1000001));

        var receipt = BlueRead.Fields(Decode(Buy(purchase, nativeOptions)));
        Assert.True(Assert.IsType<bool>(receipt["success"]));
        Assert.Equal(485L, receipt["spent"]);
        Assert.Equal(115L, receipt["balance"]);
        Assert.Equal(pilot.PilotId, receipt["payer_character_id"]);
        Assert.Equal(115, vault.Balance(1000001));
        Assert.Equal(300, vault.Balance(1000002));
        Assert.Same(PilotCallResult.None, Buy(purchase, nativeOptions));
        Assert.Equal(115, vault.Balance(1000001));

        PilotCallResult Buy(object?[] args, Dictionary<string, object?> keywords) =>
            router.Call(context, "storeManager", "buy_offer", BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { }, keywords);
    }

    private static readonly string[] CheckoutMethods =
    [
        "GetTestingConfiguration",
        "IsFastCheckoutEnabledForUser",
        "ClearFastCheckoutCacheForUser",
    ];

    [Fact]
    public void FastCheckoutReadsStayDisabledAcrossSelectionAndCacheResets()
    {
        using TestWorld world = new();
        var pilot = world.Store.FindPilot(1000001)!;
        using var scope = world.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(world.Store, p, TimeProvider.System, new(), world.Objects),
            42,
            SignedSettings.Empty
        );
        for (int phase = 0; phase < 2; phase++)
        {
            for (int cycle = 0; cycle < 2; cycle++)
            {
                foreach (string method in CheckoutMethods)
                {
                    AssertCheckoutReply(method, Decode(Call(method, Array.Empty<object?>(), new() { ["machoVersion"] = 1L })));
                }
            }
            foreach (string method in CheckoutMethods)
            {
                foreach (object? args in new object?[] { null, new List<object?>(), new object?[] { null }, new object?[] { 1000002L } })
                {
                    Assert.IsType<PilotCallResult.Failure>(Call(method, args));
                }
                Assert.IsType<PilotCallResult.Failure>(Call(method, Array.Empty<object?>(), new() { ["accountID"] = 1000002L }));
            }
            Assert.Same(PilotCallResult.Unsupported, Call("BuyOffer", Array.Empty<object?>()));
            Assert.Same(PilotCallResult.Unsupported, Call("UnknownCheckoutMethod", Array.Empty<object?>()));
            if (!context.Selected)
            {
                context.Select(pilot);
            }
        }
        Assert.Equal(pilot, context.Pilot);
        Assert.Equal(pilot, world.Store.FindPilot(1000001));
        Assert.Empty(context.Notifications);
        Assert.Empty(context.NotificationsBeforeFlight);

        PilotCallResult Call(string method, object? args, Dictionary<string, object?>? keywords = null) =>
            router.Call(context, "FastCheckoutService", method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { }, keywords);
    }

    [Theory]
    [InlineData(AccountCloneGrade.Alpha, false)]
    [InlineData(AccountCloneGrade.Omega, false)]
    [InlineData(AccountCloneGrade.Alpha, true)]
    [InlineData(AccountCloneGrade.Omega, true)]
    public void SubscriptionTimeMatchesSavedGradeBeforeAndAfterSelectionWithoutExpiring(AccountCloneGrade grade, bool inSpace)
    {
        TestClock clock = new(new DateTimeOffset(2026, 11, 8, 0, 0, 0, TimeSpan.Zero));
        using TestWorld world = new(clock: clock);
        SaveGrade(world, grade);
        var savedPilot = world.Store.FindPilot(1000001)!;
        var otherAccount = world.Store.ReadAccount(1000002);
        var pilot = inSpace ? savedPilot with { Position = new SpacePosition(1_000_000, 0, 0) } : savedPilot;
        using var scope = world.Services.CreateScope();
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        using PilotCallContext context = new(
            1000001,
            world.Store.ReadAccount(1000001),
            [pilot],
            p => new(world.Store, p, clock, new(), world.Objects),
            42,
            SignedSettings.Empty
        );
        CheckAccountReads();
        long before = ReadTime();
        context.Select(pilot);
        Assert.Equal(before, ReadTime());
        clock.AdvanceWallTime(TimeSpan.FromDays(3660));
        Assert.Equal(before, ReadTime());
        Assert.Equal((long)grade, Decode(Call("GetCloneGrade", Array.Empty<object?>())));
        CheckAccountReads();

        foreach (object? args in new object?[] { null, new List<object?>(), new object?[] { null }, new object?[] { pilot.PilotId } })
        {
            Assert.IsType<PilotCallResult.Failure>(Call("GetSubscriptionTime", args));
        }
        Assert.IsType<PilotCallResult.Failure>(Call("GetSubscriptionTime", Array.Empty<object?>(), new() { ["accountID"] = 1000002L }));
        Assert.Same(PilotCallResult.Unsupported, Call("UnknownSubscriptionMethod", Array.Empty<object?>()));
        Assert.Same(
            PilotCallResult.Unsupported,
            router.Call(context, "unrelatedService", "GetSubscriptionTime", Array.Empty<object?>(), _ => { })
        );
        Assert.Equal(pilot, context.Pilot);
        Assert.Equal(savedPilot, world.Store.FindPilot(1000001));
        Assert.Empty(context.Notifications);
        Assert.Empty(context.NotificationsBeforeFlight);

        // Open a separate store to verify reads did not create an expiry or change either account.
        var reopened = new Eden.World.Docking.SqliteWorld(new WorldDatabase(world.Path), clock);
        Assert.Equal(grade, reopened.ReadAccount(1000001).CloneGrade);
        Assert.Equal(otherAccount, reopened.ReadAccount(1000002));

        void CheckAccountReads()
        {
            Assert.Equal((long)grade, Decode(AccountCall("loginRewardFacilities", "get_my_clone_grade", [])));
            Assert.Equal(savedPilot.Account.CreatedAt, Decode(AccountCall("userSvc", "GetCreateDate", [])));
            Assert.Equal(
                new object?[] { CompatibilityHandshake.BootVersion, (long)CompatibilityHandshake.Build },
                BlueRead.Tuple(Decode(AccountCall("cache", "GetServerVersionAndBuild", [])), 2)
            );
            Assert.IsType<PilotCallResult.Failure>(AccountCall("loginRewardFacilities", "get_my_clone_grade", [1000002L]));
            Assert.IsType<PilotCallResult.Failure>(AccountCall("userSvc", "GetCreateDate", [1000002L]));
            Assert.IsType<PilotCallResult.Failure>(AccountCall("cache", "GetServerVersionAndBuild", [1000002L]));
        }

        long ReadTime()
        {
            long expiry = Assert.IsType<long>(Decode(Call("GetSubscriptionTime", Array.Empty<object?>(), new() { ["machoVersion"] = 1L })));
            AssertExpiry(grade, expiry);
            return expiry;
        }

        PilotCallResult Call(string method, object? args, Dictionary<string, object?>? keywords = null) =>
            router.Call(context, "subscriptionMgr", method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { }, keywords);

        PilotCallResult AccountCall(string service, string method, object?[] args) =>
            router.Call(context, service, method, BlueMarshal.Decode(BlueMarshal.Encode(args)), _ => { }, new() { ["machoVersion"] = 1L });
    }

    [Theory]
    [InlineData(AccountCloneGrade.Alpha)]
    [InlineData(AccountCloneGrade.Omega)]
    public async Task NativePilotServicesPacketsReturnSubscriptionTimeWithoutDestinationErrors(AccountCloneGrade grade)
    {
        using TestWorld world = new(liveWorld: true);
        using (var setup = new WorldActionScope(new(world.Path)))
        {
            setup.World.Set<Account>().Find(1000001L)!.CloneGrade = grade;
            setup.Commit();
        }
        Queue<object?> input = new(
            new[]
            {
                PilotServicesTests.Request("subscriptionMgr", "GetCloneGrade", []),
                PilotServicesTests.Request("subscriptionMgr", "GetSubscriptionTime", []),
                PilotServicesTests.Request("charUnboundMgr", "SelectCharacterID", [90000001L]),
                PilotServicesTests.Request("userSvc", "GetMultiCharactersTrainingSlots", []),
                PilotServicesTests.Request("subscriptionMgr", "GetSubscriptionTime", []),
                PilotServicesTests.Request("FastCheckoutService", "GetTestingConfiguration", []),
                PilotServicesTests.Request("FastCheckoutService", "IsFastCheckoutEnabledForUser", []),
                PilotServicesTests.Request("FastCheckoutService", "ClearFastCheckoutCacheForUser", []),
                PilotServicesTests.Request("storeManager", "get_offers", [4L]),
                PilotServicesTests.Request("storeManager", "get_products", [4L]),
                PilotServicesTests.Request("storeManager", "get_categories", [4L]),
            }.Select(packet => BlueMarshal.Decode(BlueMarshal.Encode(packet)))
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
        var replies = output
            .Where(packet => packet.Name.EndsWith(".CallRsp", StringComparison.Ordinal))
            .Select(packet => BlueMarshal.Decode(BlueRead.Bytes(BlueRead.Tuple(BlueRead.Tuple(packet.State, 14)[4], 1)[0])))
            .ToArray();
        Assert.Equal(11, replies.Length);
        Assert.Equal((long)grade, replies[0]);
        AssertExpiry(grade, Assert.IsType<long>(replies[1]));
        Assert.Null(replies[2]);
        Assert.Empty(Assert.IsType<Dictionary<string, object?>>(replies[3]));
        Assert.Equal(replies[1], replies[4]);
        for (int index = 0; index < CheckoutMethods.Length; index++)
        {
            AssertCheckoutReply(CheckoutMethods[index], replies[index + 5]);
        }
        Assert.All(replies.Skip(8), reply => Assert.Equal(3, Assert.IsType<List<object?>>(reply).Count));
    }

    private static void AssertCheckoutReply(string method, object? reply)
    {
        switch (method)
        {
            case "GetTestingConfiguration":
                var configuration = BlueRead.Tuple(reply, 3);
                Assert.False(Assert.IsType<bool>(configuration[0]));
                Assert.Equal(string.Empty, BlueMarshal.Text(configuration[1]));
                Assert.False(Assert.IsType<bool>(configuration[2]));
                break;
            case "IsFastCheckoutEnabledForUser":
                Assert.False(Assert.IsType<bool>(reply));
                break;
            default:
                Assert.Null(reply);
                break;
        }
    }

    private static object? Decode(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

    private static void AssertExpiry(AccountCloneGrade grade, long expiry)
    {
        if (grade == AccountCloneGrade.Alpha)
        {
            Assert.Equal(0L, expiry);
            return;
        }
        var date = DateTime.FromFileTimeUtc(expiry);
        Assert.Equal(9999, date.Year);
        Assert.Equal(12, date.Month);
        Assert.Equal(31, date.Day);
        Assert.Equal(TimeSpan.Zero, date.TimeOfDay);
    }

    private static void SaveGrade(TestWorld world, AccountCloneGrade grade)
    {
        using WorldDbContext saved = new(world.Path);
        saved.Set<Account>().Find(1000001L)!.CloneGrade = grade;
        saved.SaveChanges();
    }
}
