using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.AccessGroups;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Structures;
using Eden.Protocol.Flight;
using Eden.Protocol.Notifications;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Structures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class StructureOwnershipTransferTests
{
    [Fact]
    public async Task NativeTransferHonorsRecipientConsentAndPreservesHangarOwnershipAcrossCheckpoint()
    {
        const long recipientPilot = 90000002;
        using Fixture f = new(liveWorld: true);
        PlayerCorporationTests.Prepare(f.Db, recipientPilot);
        int recipient = f
            .Db.Services.GetRequiredService<IPlayerCorporations>()
            .Create(recipientPilot, PlayerCorporationTests.Details("Eden Receiver", "RECV"))
            .Corporation.Id;
        var structure = f.Online();
        var profiles = f.Db.Services.GetRequiredService<IStructureAccessProfiles>();
        long receiverDefault = profiles.Create(recipientPilot, "Receiver's default", "");
        var access = f.Db.Services.GetRequiredService<IPilotAccessGroups>().Create(recipientPilot, "Receiver access", "");
        profiles.SaveSettings(recipientPilot, receiverDefault, [new(StructureSetting.CanDock, access.Id)]);
        profiles.SetDefault(recipientPilot, receiverDefault);
        profiles.Assign(f.PilotId, f.CorporationId, [structure.Id]);
        f.Structures.SetAccess(f.PilotId, structure.Id, true, [new(recipientPilot, false)]);
        long cargo = f.Item(34, 20);
        using (WorldDbContext seed = new(f.Db.Path))
        {
            var item = seed.Set<OwnedItem>().Find(cargo)!;
            item.LocationId = structure.Id;
            item.FlagId = (int)InventoryFlag.Hangar;
            seed.SaveChanges();
        }
        f.Db.Services.GetRequiredService<IStationDocking>().Dock(f.PilotId, f.ShipId, structure.Id);
        var control = f.Db.Services.GetRequiredService<IPilotStructureControl>();
        using var lease = control.Acquire(structure.Id, f.PilotId, 101);
        // Simulate a controller session whose ship was moved by an independent world operation.
        f.Db.Store.SetPosition(f.ShipId, Fixture.Point, Fixture.SystemId);
        using var scope = f.Db.Services.CreateScope();
        var services = scope.ServiceProvider;
        var owner = f.Db.Store.FindPilot(1000001)!;
        using PilotCallContext context = new(
            1000001,
            owner.Account,
            [owner],
            services.GetRequiredService<FlightSessionFactory>().Create,
            42,
            SignedSettings.Empty
        );
        context.Select(owner);
        context.Flight.Snapshot();
        var router = services.GetRequiredService<PilotCallRouter>();
        PilotCallResult Transfer(int previous) =>
            router.Call(
                context,
                "beyonce",
                "CmdTransferCorpAssetOwnership",
                new object?[] { structure.Id, (long)previous, (long)recipient },
                _ => { }
            );

        Assert.IsType<PilotCallResult.Failure>(Transfer(f.CorporationId));
        Assert.True(control.IsActive(lease.Token));
        f.Db.Services.GetRequiredService<ICorporationAdministration>().SetAcceptStructureTransfers(recipientPilot, true);
        Assert.IsType<PilotCallResult.Failure>(Transfer(recipient));
        Assert.Equal(f.CorporationId, f.Structures.Read(f.PilotId, structure.Id)!.CorporationId);
        Assert.Equal(PilotCallResult.None, Transfer(f.CorporationId));
        Assert.False(control.IsActive(lease.Token));
        Assert.Contains(context.Notifications, n => n is StructureCorporationDirectoryChanged);
        Assert.True(f.Structures.HasService(recipientPilot, structure.Id, StructureService.Docking));
        Assert.False(f.Structures.HasService(f.PilotId, structure.Id, StructureService.Docking));
        Assert.Equal(recipient, f.Structures.Read(recipientPilot, structure.Id)!.CorporationId);
        Assert.Equal(receiverDefault, f.Structures.Read(recipientPilot, structure.Id)!.AccessProfileId);
        Assert.IsType<PilotCallResult.Failure>(Transfer(f.CorporationId));

        var inbox = f.Db.Services.GetRequiredService<IPilotInbox>();
        var sent = Assert.Single(inbox.Read(f.PilotId, new(Group: InboxGroup.Structures)));
        var received = Assert.Single(inbox.Read(recipientPilot, new(Group: InboxGroup.Structures)));
        Assert.Equal(InboxNotificationType.StructureOwnershipTransferred, received.Type);
        Assert.Equal(sent.StructureOwnershipTransfer, received.StructureOwnershipTransfer);
        var data = BlueRead.Fields(new InboxStructureOwnershipTransferData(received.StructureOwnershipTransfer!).ToBlue());
        Assert.Equal(recipient, data["newOwnerCorpID"]);
        Assert.Equal(f.CorporationId, data["oldOwnerCorpID"]);
        Assert.Equal(structure.Id, data["structureID"]);

        await LiveWorld.Find(f.Db.Path)!.FlushAsync();
        string copy = Path.Combine(Path.GetDirectoryName(f.Db.Path)!, "structure-transfer.sqlite");
        File.Copy(f.Db.Path, copy);
        using var reopened = ServerServices.Build(new(copy), f.Clock, population: new TestNpcPopulationSeeder(), liveWorld: true);
        var saved = reopened.GetRequiredService<IPilotStructures>().Read(recipientPilot, structure.Id)!;
        Assert.Equal(recipient, saved.CorporationId);
        Assert.Equal(receiverDefault, saved.AccessProfileId);
        Assert.True(saved.HasCore);
        using WorldDbContext durable = new(copy);
        Assert.Equal(f.PilotId, durable.Set<OwnedItem>().Find(cargo)!.OwnerId);
        Assert.Equal(
            recipient,
            durable.Set<OwnedItem>().Single(i => i.LocationId == structure.Id && i.FlagId == StructureRules.CoreRoomFlag).OwnerId
        );
        Assert.Empty(durable.Set<SavedStructureAccess>());
    }
}
