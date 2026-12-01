using Eden.Data.World.Inventory;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Structures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed partial class AssetSafetyTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeAssetDeliveriesListsLocalWrapsAndMigratesLegacyFlags(bool upwell)
    {
        using Fixture f = Prepare();
        var structure = f.Online();
        long destination = upwell ? structure.Id : StationId;
        var safety = f.Db.Services.GetRequiredService<IPilotAssetSafety>();
        var assets = f.Db.Services.GetRequiredService<IPilotAssets>();
        long personalOre = Item(f, structure.Id, 34, 10);
        long corporateOre = Item(f, structure.Id, 34, 20, owner: f.CorporationId);
        var personal = safety.Move(f.PilotId, Fixture.SystemId, structure.Id, false)!;
        var corporate = safety.Move(f.PilotId, Fixture.SystemId, structure.Id, true)!;
        Assert.DoesNotContain(assets.Items(f.PilotId, new(IncludeContainers: true)), item => item.Id == personalOre);

        if (upwell)
        {
            f.Db.Store.SetPosition(f.ShipId, Fixture.Point, Fixture.SystemId);
            f.Db.Services.GetRequiredService<IStationDocking>().Dock(f.PilotId, f.ShipId, destination);
        }
        else
        {
            Dock(f, StationId);
        }
        using CorporationTestClient client = new(f.Db, 1000001);
        var monitor = client.Services.GetRequiredService<AssetSafetyHandler>();
        monitor.Advance(client.Context);
        long container = upwell ? (long)InventoryContainerId.Structure : (long)InventoryContainerId.Hangar;
        var binding = Assert.IsType<PilotCallResult.Success>(client.CallService("invbroker", "GetInventory", [container, null]));
        string hangar = client.Context.ResolveReference(Assert.IsType<BlueObjectReference>(binding.Reply.ToBlue()).Id)!;
        const long flag = (long)InventoryFlag.AssetSafety;
        Assert.Empty(Rows(hangar, [], new() { ["flag"] = flag }));

        f.Clock.AdvanceWallTime(TimeSpan.FromDays(AssetSafetyRules.ManualDays));
        Assert.IsType<PilotCallResult.Success>(
            client.CallService(
                "structureAssetSafety",
                "MoveSafetyWrapToStructure",
                [personal.Id, (long)Fixture.SystemId],
                new() { ["destinationID"] = destination }
            )
        );
        if (upwell)
        {
            safety.Deliver(f.PilotId, corporate.Id, Fixture.SystemId, destination);
        }
        else
        {
            f.Clock.AdvanceWallTime(
                TimeSpan.FromDays(AssetSafetyRules.AutomaticDays - AssetSafetyRules.ManualDays) - TimeSpan.FromTicks(1)
            );
            Assert.Equal(personal.Id, Assert.Single(Rows(hangar, [flag])).Id);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            Assert.Equal(2, Rows(hangar, [flag]).Count);
        }
        monitor.Advance(client.Context);
        Assert.Equal(new[] { personal.Id, corporate.Id }, Rows(hangar, [], new() { ["flag"] = flag }).Select(row => row.Id));
        Assert.Equal(new[] { personal.Id, corporate.Id }, Rows(hangar, [flag]).Select(row => row.Id));
        Assert.DoesNotContain(Rows(hangar, [], new() { ["flag"] = (long)InventoryFlag.Hangar }), row => row.FlagId == flag);
        Assert.Equal(2, Rows(hangar, []).Count(row => row.FlagId == flag));
        Assert.Equal(
            new[] { personal.Id, corporate.Id },
            client.Context.Notifications.OfType<ItemChanged>().Where(change => change.Item.FlagId == flag).Select(change => change.Item.Id)
        );
        Assert.Equal(CorporationStorageRules.MarketDeliveriesFlag, Assert.Single(safety.Inventory(f.PilotId, corporate.Id).Items).FlagId);
        Assert.Equal(corporateOre, Assert.Single(safety.Inventory(f.PilotId, corporate.Id).Items).Id);
        Assert.Equal(personalOre, Assert.Single(Rows(BindFromId(personal.Id), [], new() { ["flag"] = null })).Id);
        string corporateInventory = BindFromId(corporate.Id);
        long marketFlag = CorporationStorageRules.MarketDeliveriesFlag;
        Assert.Equal(corporateOre, Assert.Single(Rows(corporateInventory, [], new() { ["flag"] = marketFlag })).Id);
        Assert.Empty(Rows(corporateInventory, [], new() { ["flag"] = (long)CorporationStorageRules.FirstFlag }));
        Assert.Contains(assets.Items(f.PilotId, new(destination)), item => item.Id == personal.Id && item.FlagId == flag);
        Assert.Contains(assets.Items(f.PilotId, new(IncludeContainers: true)), item => item.Id == personalOre);
        Assert.DoesNotContain(assets.Items(f.PilotId, new(IncludeContainers: true)), item => item.Id == corporateOre);
        Assert.Empty(safety.LocalDeliveries(f.PilotId, upwell ? StationId : structure.Id));
        Assert.Empty(safety.LocalDeliveries(90000002, destination));

        if (upwell)
        {
            var fittingItems = f.Db.Services.GetRequiredService<IPilotStructures>().Inventory(f.PilotId, destination);
            Assert.DoesNotContain(fittingItems, item => item.Id == corporate.Id);
            Assert.Equal(
                new[] { personal.Id, corporate.Id },
                Rows(BindFromId(destination), [], new() { ["flag"] = flag }).Select(row => row.Id)
            );
            return;
        }

        await LiveWorld.Find(f.Db.Path)!.FlushAsync();
        string copy = Path.Combine(Path.GetDirectoryName(f.Db.Path)!, "legacy-delivery-flags.sqlite");
        File.Copy(f.Db.Path, copy);
        using (WorldDbContext legacy = new(copy))
        {
            legacy.Database.ExecuteSql($"UPDATE WorldItem SET FlagId = {(int)InventoryFlag.Hangar} WHERE Id = {personal.Id}");
            legacy.Database.ExecuteSql(
                $"UPDATE WorldItem SET FlagId = {CorporationStorageRules.MarketDeliveriesFlag} WHERE Id = {corporate.Id}"
            );
            legacy.Database.ExecuteSqlRaw("PRAGMA user_version=260");
        }
        WorldInitialization.Initialize(new(copy));
        using LiveWorld restoredWorld = new(new(copy), f.Clock);
        var restored = new Eden.World.Structures.AssetSafetyStore(new(copy), f.Clock);
        Assert.Equal(new[] { personal.Id, corporate.Id }, restored.LocalDeliveries(f.PilotId, destination).Select(item => item.Id));
        Assert.All(restored.LocalDeliveries(f.PilotId, destination), item => Assert.Equal((int)flag, item.FlagId));
        Assert.Equal(personalOre, Assert.Single(restored.Inventory(f.PilotId, personal.Id).Items).Id);

        string BindFromId(long id)
        {
            var result = Assert.IsType<PilotCallResult.Success>(client.CallService("invbroker", "GetInventoryFromId", [id]));
            return client.Context.ResolveReference(Assert.IsType<BlueObjectReference>(result.Reply.ToBlue()).Id)!;
        }

        IReadOnlyList<InventoryRow> Rows(string service, object?[] args, Dictionary<string, object?>? keywords = null) =>
            Assert
                .IsType<BlueList<InventoryRow>>(
                    Assert.IsType<PilotCallResult.Success>(client.CallService(service, "List", args, keywords)).Reply
                )
                .Items;
    }
}
