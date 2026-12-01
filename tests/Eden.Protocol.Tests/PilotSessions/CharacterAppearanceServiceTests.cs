using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Characters;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class CharacterAppearanceServiceTests
{
    private const long Account = 1000001;
    private const long Character = 90000001;
    private const long Other = 90000002;
    private const long Certificate = 510000000;
    private const int Shirt = 4058;
    private const int Backdrop = 92554;

    [Fact]
    public async Task NativeAppearanceSavesPreserveCosmeticRestrictionsAndSpendOneDurableResculpt()
    {
        var clock = new TestClock();
        using TestWorld db = new(clock: clock);
        AddCertificate(db);
        AddApparelResources(db);
        db.Services.GetRequiredService<CatalogProvider>().PrepareRuntime();
        var original = Doll(1, 0.25, 10);
        var cosmetic = Doll(1000, 0.75, 20);
        var cosmeticResult = Doll(1000, 0.25, 10);
        var resculpt = Doll(3, 0.75, 20);
        var full = new Dictionary<string, object?> { ["flush"] = true };

        using (LiveWorld live = new(new(db.Path), clock, _ => { }))
        {
            using (var action = live.Economy.Begin(TransactionParticipants.None))
            {
                action.Pilots.Find(Character)!.Appearance = AvatarWire.Encode(original);
                action.Commit();
            }
            using CourierServiceTests.Client client = new(db, clock, Account);
            Assert.Same(
                PilotCallResult.Unsupported,
                client.Call("UpdateExistingCharacterLimited", [Character, cosmetic, Portrait(100), true], "paperDollServer")
            );
            client.Context.Select(Assert.Single(client.Context.Roster));
            Assert.Equal(0L, Reply(client.Call("GetPaperdollState", [], "charMgr")));
            Assert.IsType<PilotCallResult.Failure>(client.Call("UpdateCharacterGender", [Character, 0L], "charUnboundMgr"));
            Assert.Same(
                PilotCallResult.None,
                client.Call("UpdateCharacterBloodline", [Character, (long)client.Context.Pilot.Profile.BloodlineId], "charUnboundMgr")
            );
            Assert.IsType<PilotCallResult.Failure>(client.Call("UpdateCharacterBloodline", [Character, 99L], "charUnboundMgr"));
            Assert.IsType<PilotCallResult.Failure>(
                client.Call("UpdateExistingCharacterLimited", [Other, cosmetic, Portrait(100), true], "paperDollServer")
            );
            Assert.IsType<PilotCallResult.Failure>(
                client.Call("UpdateExistingCharacterLimited", [Character, cosmetic, "bad portrait", true], "paperDollServer")
            );
            Assert.IsType<PilotCallResult.Failure>(
                client.Call("UpdateExistingCharacterFull", [Character, resculpt, Portrait(100), true], "paperDollServer", full)
            );
            AssertApparelMissing(SaveCosmetic(), Shirt);
            AddApparel(live, Certificate + 2, Shirt, Character, InventoryFlag.Wardrobe);
            AssertApparelMissing(SaveCosmetic(), Backdrop);
            AddApparel(live, Certificate + 3, Backdrop, client.Context.Pilot.DockedLocationId, InventoryFlag.Hangar);
            Assert.Same(PilotCallResult.None, SaveCosmetic());
            Assert.Equal(
                BlueMarshal.Encode(cosmeticResult),
                BlueMarshal.Encode(Reply(client.Call("GetMyPaperDollData", [Character], "paperDollServer")))
            );
            Assert.IsType<PilotCallResult.Failure>(client.Call("ActivateCharacterReSculpt", [Certificate + 1], "userSvc"));
            Assert.True(Assert.IsType<bool>(Reply(client.Call("ActivateCharacterReSculpt", [Certificate], "userSvc"))));
            Assert.True(Assert.IsType<bool>(Reply(client.Call("ActivateCharacterReSculpt", [Certificate], "userSvc"))));
            Assert.Single(client.Context.Notifications, notice => notice.Name == "OnItemChange");
            Assert.Contains(client.Context.Notifications, notice => notice is PaperdollStateChanged && notice.Arguments.Length == 0);
            Assert.Equal(1L, Reply(client.Call("GetPaperdollState", [], "charMgr")));
            await live.FlushAsync();

            PilotCallResult SaveCosmetic() =>
                client.Call("UpdateExistingCharacterLimited", [Character, cosmetic, Portrait(117), true], "paperDollServer");
        }

        WorldInitialization.Initialize(new(db.Path));
        using (LiveWorld live = new(new(db.Path), clock, _ => { }))
        {
            using CourierServiceTests.Client client = new(db, clock, Account);
            client.Context.Select(Assert.Single(client.Context.Roster));
            Assert.Equal(1L, Reply(client.Call("GetPaperdollState", [], "charMgr")));
            Assert.Same(PilotCallResult.None, client.Call("UpdateCharacterGender", [Character, 0L], "charUnboundMgr"));
            Assert.Equal(1, db.Store.FindPilot(Account)!.Profile.GenderId);
            Assert.IsType<PilotCallResult.Failure>(
                client.Call("UpdateExistingCharacterFull", [Character, resculpt, "bad portrait", true], "paperDollServer", full)
            );
            Assert.Equal(1, db.Store.FindPilot(Account)!.Profile.GenderId);
            Assert.Same(
                PilotCallResult.None,
                client.Call("UpdateExistingCharacterFull", [Character, resculpt, Portrait(101), true], "paperDollServer", full)
            );
            Assert.Equal(0, client.Context.Pilot.Profile.GenderId);
            Assert.Equal(0L, Reply(client.Call("GetPaperdollState", [], "charMgr")));
            Assert.Same(
                PilotCallResult.None,
                client.Call("UpdateExistingCharacterFull", [Character, resculpt, Portrait(101), true], "paperDollServer", full)
            );
            await live.FlushAsync();
        }

        using WorldDbContext saved = new(db.Path);
        var pilot = saved.Pilots.Find(Character)!;
        Assert.Null(pilot.PendingResculptCertificateId);
        Assert.Equal(0, pilot.GenderId);
        Assert.Equal(AvatarWire.Encode(resculpt), pilot.Appearance);
        Assert.Equal(AvatarWire.Encode(Portrait(101)), pilot.Portrait);
        Assert.Equal(1, saved.Set<OwnedItem>().Find(Certificate)!.Quantity);
        Assert.Equal(1, saved.Set<OwnedItem>().Find(Certificate + 1)!.Quantity);
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

    private static PaperDollRow Row(string kind, params object?[] values) =>
        new("eve.common.script.paperDoll.paperDollDefinitions." + kind, values);

    private static BlueInstance Avatar(Dictionary<string, object?> fields) => new("utillib.KeyVal", fields);

    private static BlueInstance Doll(long resource, double sculpt, long skinTone) =>
        Avatar(
            new()
            {
                ["appearance"] = Row("AppearanceRow", 0.5),
                ["modifiers"] = new List<object?> { Row("ModifierRow", 9L, resource, 0L) },
                ["sculpts"] = new List<object?> { Row("SculptingRow", 4L, 0d, sculpt, 0d) },
                ["colors"] = new List<object?> { Row("ColorSelectionRow", 5L, skinTone, 0L, 0d, 0d) },
            }
        );

    private static BlueInstance Portrait(long background) =>
        Avatar(
            new()
            {
                ["cameraPosition"] = new object?[] { 1d, 2d, 3d },
                ["cameraPoi"] = new object?[] { 4d, 5d, 6d },
                ["cameraFieldOfView"] = 0.5d,
                ["backgroundID"] = background,
                ["lightID"] = 10745L,
                ["lightColorID"] = 10747L,
                ["lightIntensity"] = 0.5d,
                ["poseData"] = new Dictionary<string, object?> { ["SmileRight"] = 0.2d },
            }
        );

    private static void AddCertificate(TestWorld db)
    {
        int type = (int)CharacterResculptCertificate.Tradeable;
        using WorldDbContext world = new(db.Path);
        long location = db.Store.FindPilot(Account)!.DockedLocationId;
        world.AddRange(
            new[] { (Certificate, Character, 2), (Certificate + 1, Other, 1) }.Select(item => new OwnedItem
            {
                Id = item.Item1,
                TypeId = type,
                OwnerId = item.Item2,
                LocationId = location,
                FlagId = (int)InventoryFlag.Hangar,
                Quantity = item.Item3,
            })
        );
        world.SaveChanges();
    }

    private static void AddApparelResources(TestWorld db)
    {
        using CatalogDbContext catalog = new(new WorldDatabase(db.Path).CatalogPath, writable: true);
        catalog.AddRange(
            new SourceRecord
            {
                Dataset = "client/character_resources",
                Key = "1000",
                Data = "{\"typeID\":4058}",
            },
            new SourceRecord
            {
                Dataset = "client/character_portraitresources",
                Key = "117",
                Data = "{\"typeID\":92554}",
            }
        );
        catalog.SaveChanges();
    }

    private static void AddApparel(LiveWorld live, long id, int type, long location, InventoryFlag flag)
    {
        using var action = live.Economy.Begin(new(pilots: [Character]));
        action.Add(
            new OwnedItem
            {
                Id = id,
                OwnerId = Character,
                TypeId = type,
                LocationId = location,
                FlagId = (int)flag,
                Quantity = 1,
            }
        );
        action.Commit();
    }

    private static void AssertApparelMissing(PilotCallResult result, long type)
    {
        var error = Assert.IsType<PilotCallResult.NamedFailure>(result);
        Assert.Equal("ItemNotAtStation", error.Name);
        var fields = BlueRead.Fields(BlueMarshal.Decode(BlueMarshal.Encode(error.Values)));
        Assert.Equal(type, fields["item"]);
    }
}
