using Eden.Data.World.Inventory;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed partial class CorporationStorageTests
{
    [Fact]
    public void NativeCorporateContainerTransfersSeparateContentsFromWholeContainerAuthority()
    {
        using TestWorld world = new(liveWorld: true);
        int corporation = Prepare(world);
        var office = Rent(world);
        const int containerType = 3297;
        using (CatalogDbContext catalog = new(new WorldDatabase(world.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT OR IGNORE INTO ItemGroup(Id,Name,CategoryId) VALUES (12,'Cargo Container',2);
                INSERT INTO ItemType(Id,Name,GroupId,Capacity) VALUES (3297,'Small Standard Container',12,120);
                INSERT INTO SourceRecord VALUES('client/types','3297','{{"volume":100}}');
                """
            );
        }
        using CorporationTestClient ceo = new(world, 1000001);
        using CorporationTestClient member = new(world, 1000002);
        long stored;
        long cargo = PersonalItem(world).Id;
        using (var worldAction = world.Services.GetRequiredService<LiveWorld>().Economy.Begin())
        {
            stored = worldAction.NextItemId();
            worldAction.Add(
                new OwnedItem
                {
                    Id = stored,
                    OwnerId = Ceo,
                    LocationId = StationId,
                    FlagId = (int)InventoryFlag.Hangar,
                    TypeId = containerType,
                    Quantity = 1,
                    Singleton = true,
                }
            );
            worldAction.Set<OwnedItem>().Find(cargo)!.Quantity = 6;
            worldAction.Commit();
        }
        object?[] division = [office.Id, 0L];
        string ceoOffice = Bind(ceo, division);
        string personal = Bind(ceo, [stored, 0L]);
        Assert.Same(PilotCallResult.None, ceo.CallService(personal, "Add", [cargo, (long)StationId]));
        Assert.Same(
            PilotCallResult.None,
            ceo.CallService(ceoOffice, "Add", [stored, (long)StationId], new() { ["flag"] = (long)FirstDivision })
        );
        var store = world.Services.GetRequiredService<ICargoContainers>();
        Assert.Equal(corporation, Assert.Single(store.Read(Ceo, stored, new()).Items).OwnerId);

        Access(world, corporation, new(RolesAtHQ: (long)CorporationRole.HangarCanQuery1));
        string memberContainer = Bind(member, [stored, 0L]);
        Assert.IsType<PilotCallResult.Failure>(member.CallService(memberContainer, "List", []));
        Assert.IsType<PilotCallResult.Failure>(member.CallService("@hangar", "Add", [cargo, stored]));
        long personalCargo = PersonalItem(world, Member).Id;
        Assert.Same(PilotCallResult.None, member.CallService(memberContainer, "Add", [personalCargo, (long)StationId]));
        Assert.Equal(corporation, Assert.Single(store.Read(Ceo, stored, new()).Items, item => item.Id == personalCargo).OwnerId);
        member.Advance();
        Assert.DoesNotContain(member.Context.Notifications.OfType<ItemChanged>(), change => change.Item.Id == cargo);

        Access(world, corporation, new(RolesAtHQ: (long)(CorporationRole.HangarCanQuery1 | CorporationRole.HangarCanTake1)));
        ceo.Context.Notifications.Clear();
        Assert.Same(PilotCallResult.None, member.CallService("@hangar", "Add", [cargo, stored], new() { ["qty"] = 2L }));
        Assert.Equal(4, Assert.Single(store.Read(Ceo, stored, new()).Items, item => item.Id == cargo).Quantity);
        ceo.Advance();
        Assert.Contains(ceo.Context.Notifications.OfType<ItemChanged>(), change => change.Item.Id == cargo && change.Item.Quantity == 4);
        Assert.IsType<PilotCallResult.Failure>(member.CallService("@hangar", "Add", [stored, office.Id]));

        Access(world, corporation, new(RolesAtHQ: (long)(CorporationRole.HangarCanQuery1 | CorporationRole.ContainerCanTake1)));
        Assert.IsType<PilotCallResult.Failure>(member.CallService(memberContainer, "List", []));
        Assert.Same(PilotCallResult.None, member.CallService("@hangar", "Add", [stored, office.Id]));
        Assert.Empty(Storage(world).List(Ceo, office.Id, null));
        Assert.Equal(2, store.Read(Member, stored, new()).Items.Count);
        Assert.All(store.Read(Member, stored, new()).Items, item => Assert.Equal(Member, item.OwnerId));
        Assert.Throws<InvalidDataException>(() => store.Read(Ceo, stored, new()));

        static string Bind(CorporationTestClient client, object?[] args)
        {
            var result = Assert.IsType<PilotCallResult.Success>(client.CallService("invbroker", "GetInventoryFromId", args));
            var reference = Assert.IsType<BlueObjectReference>(result.Reply.ToBlue());
            return client.Context.ResolveReference(reference.Id)!;
        }
    }
}
