using Eden.Data.Catalog;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Redemption;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Redemption;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Persistence;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class QaRedemptionTests
{
    [Fact]
    public async Task QaBlueprintGrantKeepsItsOwnAccountAvailabilityAndAttributesAfterCheckpoint()
    {
        const int blueprint = 967;
        var clock = CalendarTestData.Clock();
        using var fixture = RedemptionTests.Create(clock);
        using (CatalogDbContext catalog = new(new WorldDatabase(fixture.Path).CatalogPath, writable: true))
        {
            catalog.Add(new ItemCategory { Id = (int)InventoryCategory.Blueprint, Name = "Blueprint" });
            catalog.Add(
                new ItemGroup
                {
                    Id = 105,
                    CategoryId = (int)InventoryCategory.Blueprint,
                    Name = "Ship Blueprint",
                }
            );
            catalog.Add(
                new ItemType
                {
                    Id = blueprint,
                    GroupId = 105,
                    Name = "Merlin Blueprint",
                }
            );
            catalog.Add(
                new SourceRecord
                {
                    Dataset = "client/types",
                    Key = "967",
                    Data = """{"volume":0.01,"published":1}""",
                }
            );
            catalog.Add(
                new SourceRecord
                {
                    Dataset = "client/blueprints",
                    Key = "\"967\"",
                    Data = """{"maxProductionLimit":30}""",
                }
            );
            catalog.SaveChanges();
        }

        using Client qa = new(fixture, clock, PilotRole.QualityAssurance);
        using Client player = new(fixture, clock, PilotRole.Player);
        long available = clock.Now + TimeSpan.TicksPerSecond;
        long expiry = available + TimeSpan.TicksPerMinute;
        var options = TokenOptions(blueprint);
        options["available"] = available;
        options["expiry"] = expiry;
        options["blueprintRuns"] = 6L;
        options["blueprintMaterialLevel"] = 8L;
        options["blueprintProductivityLevel"] = 14L;
        options["label"] = "";
        options["description"] = "Practice delivery";
        long id;
        var store = RedemptionTests.Store(fixture);
        using (LiveWorld world = Open(fixture, clock))
        {
            Assert.IsType<PilotCallResult.Failure>(player.Call("CreateRedeemTokenQA", [], options));
            options["userID"] = 1000002L;
            Assert.IsType<PilotCallResult.Failure>(qa.Call("CreateRedeemTokenQA", [], options));
            options["userID"] = RedemptionTests.Account;
            options["quantity"] = 2L;
            Assert.IsType<PilotCallResult.Failure>(qa.Call("CreateRedeemTokenQA", [], options));
            options["quantity"] = 1L;
            var reply = Token(qa.Call("CreateRedeemTokenQA", [], options));
            id = Assert.IsType<long>(reply["tokenID"]);
            Assert.Equal("", BlueRead.Text(reply["label"]));
            Assert.Equal("Practice delivery", BlueRead.Text(reply["description"]));
            Assert.Equal(expiry, reply["expireDateTime"]);
            Assert.Equal(6L, reply["blueprintRuns"]);
            Assert.Equal(8L, reply["blueprintMaterialLevel"]);
            Assert.Equal(14L, reply["blueprintProductivityLevel"]);
            var info = BlueRead.Fields(Assert.IsType<BlueInstance>(reply["blueprintInfo"]).State);
            Assert.Equal(true, info["isCopy"]);
            Assert.Equal(6L, info["runs"]);
            Assert.Empty(store.Read(RedemptionTests.Account));
            Assert.Empty(store.Read(1000002));
            Assert.Single(store.Claim(RedemptionTests.Account, RedemptionTests.Pilot, [new(id, blueprint)], false).Errors);
            Assert.Throws<InvalidDataException>(() => store.Trash(RedemptionTests.Account, [id]));
            await world.FlushAsync();
        }
        using (LiveWorld world = Open(fixture, clock))
        {
            Assert.Empty(store.Read(RedemptionTests.Account));
            clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
            Assert.Equal(id, Assert.Single(store.Read(RedemptionTests.Account)).Id);
            var claim = Assert
                .IsType<RedeemClaimReply>(Assert.IsType<PilotCallResult.Success>(qa.Call("ClaimRedeemTokens", Claim(id))).Reply)
                .Result;
            var delivered = Assert.Single(claim.Items).Item;
            Assert.Equal((6, 8, 14), (delivered.BlueprintRuns, delivered.MaterialEfficiency, delivered.TimeEfficiency));
            Assert.True(delivered.Singleton);
            Assert.Empty(claim.Errors);
            Assert.IsType<PilotCallResult.Failure>(qa.Call("ClaimRedeemTokens", Claim(id)));
        }
    }

    [Fact]
    public async Task SoulboundQaTokensActivateSkinAndBoosterWithoutCreatingTransferableItems()
    {
        const int licenseType = 34734;
        const int skin = 156;
        int booster = BoosterTestData.Master;
        var clock = CalendarTestData.Clock();
        using var fixture = BoosterTestData.Create(clock);
        ShipSkinLicenseTests.LoadSkins(new WorldDatabase(fixture.Path).CatalogPath);
        using Client qa = new(fixture, clock, PilotRole.GameMasterLow);
        qa.Context.Select(qa.Context.Roster.Single());
        var store = RedemptionTests.Store(fixture);
        long skinToken;
        long boosterToken;
        using (LiveWorld world = Open(fixture, clock))
        {
            var unsupported = TokenOptions(34);
            unsupported["soulbound"] = true;
            Assert.IsType<PilotCallResult.Failure>(qa.Call("CreateRedeemTokenQA", [], unsupported));
            skinToken = GrantSoulbound(licenseType);
            boosterToken = GrantSoulbound(booster);
            var result = Assert
                .IsType<RedeemClaimReply>(
                    Assert.IsType<PilotCallResult.Success>(qa.Call("ClaimRedeemTokens", Claim(skinToken, boosterToken))).Reply
                )
                .Result;
            Assert.Empty(result.Errors);
            Assert.Empty(result.Items);
            Assert.Equal(skin, Assert.Single(result.ActivatedSkins));
            Assert.Equal(booster, Assert.Single(result.ActivatedBooster!.Snapshot.Boosters).TypeId);
            Assert.Contains(qa.Context.Notifications, notice => notice.Name == "OnSkinLicenseActivated");
            Assert.Contains(qa.Context.Notifications, notice => notice.Name == "OnServerBoostersChanged");
            Assert.Empty(store.Read(RedemptionTests.Account));
            await world.FlushAsync();
        }
        using (LiveWorld world = Open(fixture, clock))
        {
            Assert.True(
                world.Economy.Inspect(rows => rows.Set<OwnedItem>().All(item => item.TypeId != licenseType && item.TypeId != booster))
            );
            var boosters = fixture.Services.GetRequiredService<IPilotBoosters>();
            Assert.Equal(booster, Assert.Single(boosters.Read(RedemptionTests.Pilot).Boosters).TypeId);
            var skins = fixture.Services.GetRequiredService<IPilotShipSkinLicenses>();
            Assert.NotNull(skins.Read(RedemptionTests.Pilot, skin));
            Assert.IsType<PilotCallResult.Failure>(qa.Call("ClaimRedeemTokens", Claim(skinToken, boosterToken)));
        }

        long GrantSoulbound(int type)
        {
            var options = TokenOptions(type);
            options["soulbound"] = true;
            var reply = Token(qa.Call("CreateRedeemTokenQA", [], options));
            Assert.Equal(true, reply["soulbound"]);
            Assert.Equal(true, reply["isAutoInject"]);
            return Assert.IsType<long>(reply["tokenID"]);
        }
    }

    private static LiveWorld Open(TestWorld fixture, TestClock clock) =>
        new(new(fixture.Path), clock, _ => { }, combatObjects: false, simulationObjects: false);

    private static Dictionary<string, object?> TokenOptions(int type) =>
        new()
        {
            ["userID"] = RedemptionTests.Account,
            ["typeID"] = (long)type,
            ["addedByContext"] = 1L,
        };

    private static object?[] Claim(params long[] ids) =>
        [ids.Select(id => (object?)new object?[] { id, null }).ToList(), RedemptionTests.Pilot];

    private static Dictionary<string, object?> Token(PilotCallResult result)
    {
        Assert.False(result is PilotCallResult.Failure, (result as PilotCallResult.Failure)?.Message);
        var reply = Assert.IsType<PilotCallResult.Success>(result);
        return BlueRead.Fields(Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(reply.Reply))).State);
    }

    private sealed class Client : IDisposable
    {
        private readonly IServiceScope _scope;
        private readonly PilotCallRouter _router;
        public PilotCallContext Context { get; }

        public Client(TestWorld fixture, TestClock clock, PilotRole role)
        {
            _scope = fixture.Services.CreateScope();
            _router = _scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
            var pilot = fixture.Store.FindPilot(RedemptionTests.Account)!;
            Context = new(
                RedemptionTests.Account,
                pilot.Account,
                [pilot],
                p => new FlightSession(fixture.Store, p, clock, new(), []),
                1,
                SignedSettings.Empty
            )
            {
                Roles = (long)role,
            };
        }

        public PilotCallResult Call(string method, object?[] args, Dictionary<string, object?>? keywords = null) =>
            _router.Call(
                Context,
                "userSvc",
                method,
                BlueMarshal.Decode(BlueMarshal.Encode(args)),
                _ => { },
                keywords is null ? null : BlueRead.Fields(BlueMarshal.Decode(BlueMarshal.Encode(keywords)))
            );

        public void Dispose()
        {
            Context.Dispose();
            _scope.Dispose();
        }
    }
}
