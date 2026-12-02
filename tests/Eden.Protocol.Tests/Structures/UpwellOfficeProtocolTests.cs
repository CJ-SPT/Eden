using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Structures;
using Eden.Protocol.Corporations;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Alliances;
using Eden.Protocol.Tests.Persistence;
using Eden.Protocol.Tests.PilotSessions;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class UpwellOfficeProtocolTests
{
    private const long Account = 1000001;
    private const long OfficeSetting = 20;
    private const long CloneSetting = 23;
    private const long OfficePrice = 1_250_000;

    [Fact]
    public void MixedOfficeAndCloneProfileSettingsSaveTogetherAndRejectInvalidGroups()
    {
        using Fixture f = new(liveWorld: true);
        using CorporationTestClient owner = new(f.Db, Account);
        long profile = f.CorporationId;
        Assert.Same(PilotCallResult.None, Save(owner, profile, Fee(OfficeSetting, OfficePrice), Fee(CloneSetting, 900_000)));
        var settings = Settings(owner, profile);
        AssertFee(settings, OfficeSetting, OfficePrice);
        AssertFee(settings, CloneSetting, 900_000);

        Assert.IsType<PilotCallResult.Failure>(Save(owner, profile, Fee(OfficeSetting, 40), Fee(CloneSetting, 50, long.MaxValue)));
        settings = Settings(owner, profile);
        AssertFee(settings, OfficeSetting, OfficePrice);
        AssertFee(settings, CloneSetting, 900_000);

        Assert.Same(PilotCallResult.None, Save(owner, profile, Fee(CloneSetting, 100)));
        settings = Settings(owner, profile);
        Assert.DoesNotContain(OfficeSetting, settings.Keys);
        AssertFee(settings, CloneSetting, 100);
    }

    [Fact]
    public void NativeOfficeReferencesKeepUpwellIdsAndLimitRemoteCallsToUnrent()
    {
        using Fixture f = new(liveWorld: true);
        var structure = f.Online();
        var services = f.Db.Services;
        AllianceBillingTests.Fund(f.Db, f.CorporationId, 500_000_000);
        services.GetRequiredService<IStationDocking>().Dock(f.PilotId, f.ShipId, structure.Id);
        using CorporationTestClient owner = new(f.Db, Account);
        long corporation = f.CorporationId;
        Assert.Same(PilotCallResult.None, Save(owner, corporation, Fee(OfficeSetting, OfficePrice)));
        var bound = Bind(owner, structure.Id, new object?[] { "GetPriceQuote", new object?[] { corporation } });
        Assert.Equal(OfficePrice, BlueMarshal.Decode(BlueMarshal.Encode(bound.Reply)));
        Assert.Equal($"{CorporationStorageHandler.ManagerPrefix}{structure.Id}", owner.Context.ResolveReference(bound.Reference.Id));
        var servicePrices = Assert.IsType<Dictionary<long, object?>>(
            Reply(owner.CallService("structureSettings", "CharacterGetServices", [structure.Id]))
        );
        long officeService = (long)StructureService.Offices;
        Assert.Equal((double)OfficePrice, servicePrices[officeService]);
        var browser = Assert.IsType<Dictionary<long, object?>>(
            Reply(owner.CallService("structureDirectory", "GetMyCharacterStructures", []))
        );
        var browserPrices = Assert.IsType<Dictionary<long, object?>>(BlueRead.Fields(browser[structure.Id])["services"]);
        Assert.Equal((double)OfficePrice, browserPrices[officeService]);

        f.Structures.SetAccess(f.PilotId, structure.Id, false, [new(f.PilotId, false)]);
        var denied = Assert.IsType<PilotCallResult.NamedFailure>(Bound(owner, bound, "RentOffice", [OfficePrice]));
        Assert.Equal("StructureCorpOfficesDenied", denied.Name);
        var denialValues = BlueRead.Fields(BlueMarshal.Decode(BlueMarshal.Encode(denied.Values)));
        Assert.Equal(structure.Name, BlueMarshal.Text(denialValues["structureName"]));
        Assert.Empty(services.GetRequiredService<ICorporationStorage>().Offices(f.PilotId));
        f.Structures.SetAccess(f.PilotId, structure.Id, false, []);

        Assert.Same(PilotCallResult.None, Bound(owner, bound, "GetEmptyOfficeCount", []));
        Assert.Same(PilotCallResult.None, Bound(owner, bound, "RentOffice", [OfficePrice]));
        var change = Assert.Single(owner.Context.Notifications.OfType<CorporationOfficeRentalChanged>());
        var offices = Assert.IsType<List<object?>>(Reply(owner.CallService("officeManager", "GetMyCorporationsOffices", [])));
        var office = BlueRead.Fields(Assert.IsType<BlueInstance>(Assert.Single(offices)).State);
        Assert.Equal(change.OfficeId, office["officeID"]);
        Assert.Equal(structure.Id, office["stationID"]);
        Assert.Equal((long)structure.Profile.TypeId, office["stationTypeID"]);
        Assert.Same(PilotCallResult.None, Bound(owner, bound, "PrimeOfficeItem", []));
        var inventoryReply = Assert
            .IsType<PilotCallResult.Success>(owner.CallService("invbroker", "GetInventoryFromId", [change.OfficeId, 0L]))
            .Reply;
        var inventory = Assert.IsType<BlueObjectReference>(inventoryReply.ToBlue());
        string inventoryService = owner.Context.ResolveReference(inventory.Id)!;
        var self = Assert.IsType<InventoryRow>(
            Assert.IsType<PilotCallResult.Success>(owner.CallService(inventoryService, "GetSelfInvItem", [])).Reply
        );
        Assert.Equal(structure.Id, self.LocationId);

        HomeStationTestData.Travel(f.Db, 60015159);
        owner.Context.ChangeShip(f.Db.Store.FindPilot(Account)!);
        Assert.Null(owner.Context.ResolveReference(bound.Reference.Id));
        Assert.IsType<PilotCallResult.Failure>(owner.CallService("officeManager", "MachoResolveObject", [structure.Id + 1]));
        Assert.IsType<PilotCallResult.Failure>(owner.CallService("officeManager", "MachoBindObject", [structure.Id + 1, null]));
        Assert.Equal(PilotLogin.NodeId, Convert.ToInt32(Reply(owner.CallService("officeManager", "MachoResolveObject", [structure.Id]))));
        var remote = Bind(owner, structure.Id, null);
        Assert.IsType<PilotCallResult.Failure>(Bound(owner, remote, "GetPriceQuote", [corporation]));
        Assert.IsType<PilotCallResult.Failure>(Bound(owner, remote, "RentOffice", [OfficePrice]));
        Assert.IsType<PilotCallResult.Failure>(Bound(owner, remote, "GetCorporationsWithOffices", []));
        Assert.Single(services.GetRequiredService<ICorporationStorage>().Offices(f.PilotId));
        Assert.Same(PilotCallResult.None, Bound(owner, remote, "UnrentOffice", []));
        Assert.Empty(services.GetRequiredService<ICorporationStorage>().Offices(f.PilotId));
    }

    private static object?[] Fee(long setting, long price, long group = 0) => [setting, price, group];

    private static PilotCallResult Save(CorporationTestClient client, long profile, params object?[][] rows) =>
        client.CallService("structureProfiles", "SaveProfileSettings", [profile, rows.Cast<object?>().ToList()]);

    private static Dictionary<long, object?> Settings(CorporationTestClient client, long profile) =>
        Assert.IsType<Dictionary<long, object?>>(Reply(client.CallService("structureProfiles", "GetProfileSettings", [profile])));

    private static void AssertFee(Dictionary<long, object?> settings, long setting, long price)
    {
        var row = Assert.IsType<BlueInstance>(Assert.Single(Assert.IsType<List<object?>>(settings[setting])));
        var fields = BlueRead.Fields(row.State);
        Assert.Equal(0L, fields["groupID"]);
        Assert.Equal(price, fields["value"]);
    }

    private static BoundPilotReply Bind(CorporationTestClient client, long location, object? first) =>
        Assert.IsType<BoundPilotReply>(
            Assert.IsType<PilotCallResult.Success>(client.CallService("officeManager", "MachoBindObject", [location, first])).Reply
        );

    private static PilotCallResult Bound(CorporationTestClient client, BoundPilotReply bound, string method, object?[] args)
    {
        var router = client.Services.GetRequiredService<PilotCallRouter>();
        string service = router.ResolveService(client.Context, [1L, (long)PilotLogin.NodeId, null, null], bound.Reference.Id);
        return client.CallService(service, method, args);
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
}
