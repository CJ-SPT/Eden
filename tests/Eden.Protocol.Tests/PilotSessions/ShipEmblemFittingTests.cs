using System.Text.Json;
using Eden.Data.World.Market;
using Eden.Gameplay.Alliances;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Market;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.Gateway;
using Eden.Protocol.Gateway.ShipLogoFitting;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Alliances;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class ShipEmblemFittingTests
{
    private const long Owner = 1000001;
    private const long Observer = 1000002;
    private const int CorporationSlot = 64;
    private const int AllianceSlot = 65;

    [Fact]
    public async Task LogoRequestsChangeNativeFittingAndObserverAppearanceAcrossCheckpoint()
    {
        using TestWorld db = new(liveWorld: true);
        WorldDatabase database = new(db.Path);
        var pilot = db.Store.FindPilot(Owner)!;
        var observer = db.Store.FindPilot(Observer)!;
        var live = db.Services.GetRequiredService<LiveWorld>();
        var gateway = db.Services.GetRequiredService<GatewayRequests>();
        var corp = Display(new() { Corporation = new() }, CorporationSlot);
        var alliance = Display(new() { Alliance = new() }, AllianceSlot);

        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            SeedSlot(catalog, pilot.ShipTypeId, 72964, ShipEmblemKind.Corporation);
            SeedSlot(catalog, pilot.ShipTypeId, 72965, ShipEmblemKind.Alliance);
        }
        Assert.Equal(401u, Send(corp, null).StatusCode);
        Assert.Equal(403u, Send(corp, Observer).StatusCode);
        Assert.Equal(403u, Send(corp).StatusCode);

        using (var world = live.Economy.Begin(new(pilots: [pilot.PilotId])))
        {
            world.Add(
                new SavedShipEmblemLicense
                {
                    PilotId = pilot.PilotId,
                    LicenseTypeId = 72964,
                    HullTypeId = pilot.ShipTypeId,
                    Kind = ShipEmblemKind.Corporation,
                }
            );
            world.Add(
                new SavedShipEmblemLicense
                {
                    PilotId = pilot.PilotId,
                    LicenseTypeId = 72965,
                    HullTypeId = pilot.ShipTypeId,
                    Kind = ShipEmblemKind.Alliance,
                }
            );
            world.Commit();
        }
        Assert.Equal(403u, Send(alliance).StatusCode);
        _ = AllianceCreationTests.Corporation(db, pilot.PilotId);
        _ = db.Services.GetRequiredService<IAlliances>().Create(pilot.PilotId, AllianceCreationTests.Details());
        db.Store.SetPosition(pilot.ShipId, new SpacePosition(0, 0, 0));
        db.Store.SetPosition(observer.ShipId, new SpacePosition(1000, 0, 0));
        using (CorporationTestClient owner = new(db, Owner))
        using (CorporationTestClient peer = new(db, Observer))
        {
            var monitor = owner.Services.GetRequiredService<ShipEmblemMonitor>();
            monitor.Enter(owner.Context);
            owner.Context.Flight.Snapshot();
            peer.Context.Flight.Snapshot();
            owner.Context.Flight.Updates.Clear();
            peer.Context.Flight.Updates.Clear();

            Assert.Empty(Assert.IsType<Dictionary<string, object?>>(Read(owner, pilot.ShipId)));
            Assert.IsType<PilotCallResult.Failure>(peer.CallService("shipCosmeticsMgr", "GetEnabledCosmetics", [pilot.ShipId]));
            Assert.Equal(403u, Send(Display(corp.Attr, CorporationSlot, observer.ShipId)).StatusCode);
            Assert.Equal(400u, Send(Display(corp.Attr, AllianceSlot)).StatusCode);
            Assert.Equal(400u, Send(Display(new(), CorporationSlot)).StatusCode);

            var result = Send(corp);
            Assert.Equal(200u, result.StatusCode);
            Assert.True(result.Payload.Is(DisplayResponse.Descriptor));
            Assert.Equal(200u, Send(corp).StatusCode);
            Assert.Equal(200u, Send(alliance).StatusCode);
            var fitted = Assert.IsType<Dictionary<long, object?>>(Read(owner, pilot.ShipId));
            Assert.Equal(1L, fitted[CorporationSlot]);
            Assert.Equal(2L, fitted[AllianceSlot]);
            monitor.Advance(owner.Context);
            Assert.Equal(
                new[] { CorporationSlot, CorporationSlot, AllianceSlot },
                owner.Context.Notifications.OfType<ShipEmblemChanged>().Select(notice => notice.Slot)
            );
            var notice = Assert.Single(owner.Context.Notifications.OfType<ShipEmblemsChanged>());
            Assert.Equal("OnShipCosmeticsChanged", notice.Name);
            Assert.Equal(2, notice.Fitting.Slots.Length);
            Assert.Empty(peer.Context.Notifications.OfType<ShipEmblemChanged>());
            peer.Context.Flight.RefreshPeers();
            Assert.Equal([1L, 2L], Emblems(owner));
            Assert.Equal([1L, 2L], Emblems(peer));

            owner.Context.Flight.Updates.Clear();
            peer.Context.Flight.Updates.Clear();
            owner.Context.Notifications.Clear();
            var cleared = Send(new ClearRequest { Logo = alliance.Id });
            Assert.Equal(200u, cleared.StatusCode);
            Assert.True(cleared.Payload.Is(ClearResponse.Descriptor));
            monitor.Advance(owner.Context);
            var confirmation = Assert.Single(owner.Context.Notifications.OfType<ShipEmblemChanged>());
            Assert.Equal("OnShipCosmeticChanged", confirmation.Name);
            Assert.Equal(new object?[] { pilot.ShipId, AllianceSlot, 0 }, confirmation.Arguments);
            peer.Context.Flight.RefreshPeers();
            Assert.Equal([1L], Emblems(owner));
            Assert.Equal([1L], Emblems(peer));

            monitor.Dispose();
            owner.Context.LogOff();
            Assert.Empty(Assert.IsType<Dictionary<string, object?>>(Read(owner, null)));
            Assert.Equal(1L, Assert.IsType<Dictionary<long, object?>>(Read(owner, pilot.ShipId))[CorporationSlot]);
        }
        await live.FlushAsync();
        db.Services.Dispose();
        using var reopened = ServerServices.Build(database, liveWorld: true);
        var store = reopened.GetRequiredService<IPilotShipEmblems>();
        Assert.Equal(
            new ShipEmblemSlot(CorporationSlot, ShipEmblemKind.Corporation),
            Assert.Single(store.Read(Owner, pilot.PilotId, pilot.ShipId)!.Slots)
        );

        DisplayRequest Display(Attributes attributes, int slot, long? hull = null) =>
            new()
            {
                Id = new()
                {
                    Ship = new() { Sequential = checked((ulong)(hull ?? pilot.ShipId)) },
                    Index = slot,
                },
                Attr = attributes,
            };

        Response Send(IMessage message, long? account = Owner) =>
            gateway.Handle(
                new Request
                {
                    Payload = Any.Pack(message),
                    AuthoritativeContext = new() { Identity = new() { Character = new() { Sequential = checked((uint)pilot.PilotId) } } },
                },
                account
            );

        object?[] Emblems(CorporationTestClient client)
        {
            var changed = Assert.Single(
                client.Context.Flight.Updates.Select(update => update.Command).OfType<DestinyCommand.OnSlimItemChange>(),
                change => change.Id == pilot.ShipId
            );
            var slim = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(changed.Item)));
            return Assert.IsType<List<object?>>(BlueRead.Fields(slim.State)["cosmeticsItems"]).ToArray();
        }
    }

    private static object? Read(CorporationTestClient client, long? ship)
    {
        var result = client.CallService("shipCosmeticsMgr", "GetEnabledCosmetics", [ship]);
        return BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));
    }

    private static void SeedSlot(CatalogDbContext catalog, int hull, int license, ShipEmblemKind kind)
    {
        string key = license.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string row = JsonSerializer.Serialize(
            new
            {
                shipCosmeticLicenseTypeID = license,
                shipTypeID = hull,
                cosmeticType = (int)kind,
                slotGroup = 1,
            }
        );
        catalog.Database.ExecuteSql($"INSERT INTO SourceRecord VALUES ('client/shipcosmeticlicenses',{key},{row})");
    }
}
