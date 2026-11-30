using Eden.Data.World.Corporations;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Catalog;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed partial class AssetSafetyTests
{
    [Fact]
    public void NativeCorporationAssetSafetySearchListsAndExpandsCurrentWraps()
    {
        const string selector = "assetwraps";
        const int oreTypeId = 34;
        using Fixture f = Prepare();
        var structure = f.Online();
        Assert.True(structure.Id > int.MaxValue);
        var safety = f.Db.Services.GetRequiredService<IPilotAssetSafety>();
        using CorporationTestClient ceo = new(f.Db, 1000001);
        using CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath);
        var type = catalog.RequireItem(AssetSafetyRules.WrapTypeId);

        _ = Item(f, structure.Id, oreTypeId, 100);
        var personalWrap = safety.Move(f.PilotId, Fixture.SystemId, structure.Id, false)!;
        AssertSearch(ceo, []);
        AssertDetails(ceo, Fixture.SystemId);

        using (var action = Scope(f))
        {
            action.World.Set<SavedCorporation>().Find(f.CorporationId)!.BalanceCents = Budget;
            action.Commit();
        }
        long stationOre = Item(f, structure.Id, oreTypeId, 100, owner: f.CorporationId);
        var stationWrap = safety.Move(f.PilotId, Fixture.SystemId, structure.Id, true)!;
        _ = Item(f, structure.Id, oreTypeId, 200, owner: f.CorporationId);
        var upwellWrap = safety.Move(f.PilotId, Fixture.SystemId, structure.Id, true)!;

        using (CorporationTestClient visitor = new(f.Db, 1000002))
        {
            Assert.IsType<PilotCallResult.Failure>(CallDetails(visitor, Fixture.SystemId));
            Assert.Null(WrapNames(visitor, stationWrap.Id)[stationWrap.Id]);
        }
        var membership = f.Db.Services.GetRequiredService<ICorporationMembership>();
        var application = membership.Apply(90000002, f.CorporationId, "Application");
        CorporationApplicationUpdate offer = new(
            application.Id,
            application.PilotId,
            f.CorporationId,
            application.Text,
            CorporationApplicationStatus.Offered,
            "",
            application.AppliedAt
        );
        membership.Update(f.PilotId, offer);
        membership.Update(application.PilotId, offer with { Status = CorporationApplicationStatus.Joined });
        using CorporationTestClient member = new(f.Db, 1000002);
        AssertSearch(member, []);
        AssertDetails(member, Fixture.SystemId);
        Assert.Null(WrapNames(member, stationWrap.Id)[stationWrap.Id]);
        SetRoles(CorporationRole.JuniorAccountant);

        AssertSearch(member, [Fixture.SystemId], type.CategoryId, type.GroupId, AssetSafetyRules.WrapTypeId, 1);
        AssertSearch(member, [], typeId: oreTypeId);
        AssertSearch(member, [], minimumQuantity: 2);
        AssertSearch(member, [], category: int.MaxValue, typeId: AssetSafetyRules.WrapTypeId);
        AssertDetails(member, Fixture.SystemId, stationWrap, upwellWrap);
        var names = WrapNames(member, stationWrap.Id, personalWrap.Id);
        Assert.Equal(stationWrap.Name, BlueRead.Text(names[stationWrap.Id]));
        Assert.Null(names[personalWrap.Id]);
        Assert.IsType<PilotCallResult.Failure>(CallDetails(member, 0));
        Assert.IsType<PilotCallResult.Failure>(member.CallService("corpmgr", "SearchAssets", [selector, null, null, null, -1L]));

        f.Clock.AdvanceWallTime(TimeSpan.FromDays(AssetSafetyRules.ManualDays));
        Assert.IsType<PilotCallResult.Failure>(
            member.CallService(
                "structureAssetSafety",
                "MoveSafetyWrapToStructure",
                [stationWrap.Id, (long)Fixture.SystemId],
                new() { ["destinationID"] = (long)StationId }
            )
        );
        Assert.Equal(StationId, safety.Deliver(f.PilotId, stationWrap.Id, Fixture.SystemId, StationId).DestinationId);
        Assert.Equal(structure.Id, safety.Deliver(f.PilotId, upwellWrap.Id, Fixture.SystemId, structure.Id).DestinationId);
        using (var metrics = SessionPerformance.Begin("warm corporation asset safety search", _ => { }, force: true)!)
        {
            AssertSearch(member, [StationId, structure.Id]);
            AssertDetails(member, Fixture.SystemId);
            AssertDetails(member, StationId, stationWrap);
            AssertDetails(member, structure.Id, upwellWrap);
            Assert.Equal(0, metrics.Connections);
            Assert.Equal(0, metrics.Commands);
        }

        Dock(f, StationId);
        safety.Recover(f.PilotId, StationId, new([stationOre], stationWrap.Id, CorporationStorageRules.MarketDeliveriesFlag, null));
        AssertSearch(member, [structure.Id]);
        AssertDetails(member, StationId);
        SetRoles(CorporationRole.NoRole);
        AssertSearch(member, []);
        AssertDetails(member, structure.Id);
        Assert.Null(WrapNames(member, upwellWrap.Id)[upwellWrap.Id]);
        AssertDetails(ceo, structure.Id, upwellWrap);

        void SetRoles(CorporationRole role) =>
            f
                .Db.Services.GetRequiredService<ICorporationRoles>()
                .UpdateMembers(f.PilotId, [new(application.PilotId, null, null, null, new((long)role, 0, 0, 0, 0, 0, 0, 0), null, 0)]);

        PilotCallResult CallDetails(CorporationTestClient client, long location) =>
            client.CallService("corpmgr", "GetAssetInventoryForLocation", [(long)f.CorporationId, location, selector]);

        void AssertDetails(CorporationTestClient client, long location, params AssetSafetyWrap[] wraps)
        {
            const int assetSafetyFlag = 36; // Build 3662168 inventorycommon.const.flagAssetSafety.
            var rows = wraps.Select(wrap =>
                (object?)
                    new InventoryRow(
                        wrap.Id,
                        AssetSafetyRules.WrapTypeId,
                        f.CorporationId,
                        location,
                        assetSafetyFlag,
                        InventoryWireDefinitions.AssembledQuantity,
                        type.GroupId,
                        type.CategoryId,
                        wrap.Name
                    )
            );
            AssertCrowset(CallDetails(client, location), InventoryWire.Descriptor(), rows);
        }

        static Dictionary<long, object?> WrapNames(CorporationTestClient client, params long[] ids)
        {
            var reply = Assert.IsType<PilotCallResult.Success>(
                client.CallService("structureAssetSafety", "GetWrapNames", [ids.Cast<object?>().ToList()])
            );
            return Assert.IsType<Dictionary<long, object?>>(BlueMarshal.Decode(BlueMarshal.Encode(reply.Reply)));
        }

        static void AssertSearch(
            CorporationTestClient client,
            long[] locations,
            int? category = null,
            int? group = null,
            int? typeId = null,
            long? minimumQuantity = null
        )
        {
            var result = client.CallService(
                "corpmgr",
                "SearchAssets",
                [selector, (long?)category, (long?)group, (long?)typeId, minimumQuantity]
            );
            var descriptor = BlueRows.Descriptor([("locationID", BlueColumnType.Int64)]);
            var rows = locations.Select(location => (object?)new BlueConstructor("blue.DBRow", [descriptor, new object?[] { location }]));
            AssertCrowset(result, descriptor, rows);
        }

        static void AssertCrowset(PilotCallResult result, BlueConstructor descriptor, IEnumerable<object?> rows)
        {
            var reply = Assert.IsType<PilotCallResult.Success>(result);
            BlueConstructor expected = new("carbon.common.script.sys.crowset.CRowset", [descriptor, rows.ToList()]);
            Assert.Equal(BlueMarshal.Encode(expected), BlueMarshal.Encode(reply.Reply));
        }
    }
}
