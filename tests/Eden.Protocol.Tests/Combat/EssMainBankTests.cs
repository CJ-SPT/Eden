using Eden.Data.World.Combat.Npcs;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Protocol.Exploration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Combat;

public sealed class EssMainBankTests
{
    private const long Contributor = 90000001;
    private const long Thief = 90000002;
    private const int SystemId = 30000142;
    private const int OtherSystemId = 30000144;
    private const long Gross = 10_000_000_000;
    private const long Main = 4_000_000_000;
    private const long Stolen = 3_200_000_000;

    [Fact]
    public async Task BountyFundsMainBankAndNativeLinksCancelStealAndAutopayAcrossCheckpoint()
    {
        TestClock clock = new(new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero));
        EncounterSurveillanceOptions options = new(true);
        using TestWorld world = new(clock: clock, liveWorld: true, ess: options);
        WorldDatabase database = new(world.Path);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            SeedCatalog(catalog);
        }
        var banks = world.Services.GetRequiredService<IEncounterSurveillance>();
        var live = world.Services.GetRequiredService<LiveWorld>();
        var wallet = world.Services.GetRequiredService<IPilotWalletReader>();
        var rewards = world.Services.GetRequiredService<IActivityRewardTicks>();
        var site = banks.Site(SystemId)!;
        Assert.NotNull(site);
        var other = banks.Site(OtherSystemId)!;
        Assert.NotNull(other);
        Assert.Equal(site.Arrival, banks.Enter(new(Thief, 0, 0, SystemId, 601, site.Gate.Position, true), site.Gate.Id, 0));
        Assert.Throws<InvalidDataException>(() => banks.Enter(new(Thief, 0, 0, SystemId, 670, site.Gate.Position, true), site.Gate.Id, 0));
        Assert.Throws<InvalidDataException>(() => banks.Enter(new(Thief, 0, 0, SystemId, 601, site.Arrival, true), site.Gate.Id, 0));
        var objects = world.Services.GetRequiredService<ISystemObjects>().Load(SystemId);
        Assert.Contains(objects, item => item.Id == site.Beacon.Id && item.IsGlobal);
        Assert.Contains(objects, item => item.Id == site.Bank.Id && !item.IsGlobal);
        Assert.Equal(0, banks.Bank(SystemId)!.MainCents);

        QueueAward();
        clock.AdvanceWallTime(TimeSpan.FromSeconds(ActivityRewardTickRules.DefaultIntervalSeconds));
        rewards.Advance();
        Assert.Equal(Gross - Main, Assert.Single(wallet.Journal(Contributor).Rewards).AmountCents);
        long firstDue = banks.Bank(SystemId)!.AutopayAt!.Value;
        Assert.Equal(clock.Now + EssRules.AutopaymentInterval, firstDue);

        var thief = world.Store.FindPilot(1000002)!;
        world.Store.SetPosition(thief.ShipId, site.Arrival, SystemId);
        using (CorporationTestClient client = new(world, 1000002))
        {
            client.Context.Flight.Snapshot();
            var config = Fields(Reply(client.CallService("machoNet", "GetGlobalConfig", [])));
            Assert.Equal(false, config["ess_disabled"]);
            Assert.Equal(true, config["ess_reserve_disabled"]);
            var data = Fields(Reply(Call("GetDataForClientSolarSystem")));
            Assert.Equal(site.Bank.Id, data["essID"]);
            Assert.Equal(40_000_000d, data["mainValue"]);
            Assert.Equal(firstDue, data["nextScheduledAutopayment"]);
            var details = Fields(Reply(client.CallService("dynamicResourceCacheMgr", "GetESSSystemDetails", [(long)SystemId])));
            Assert.Equal(0L, details["activeLinks"]);
            var keys = Assert.IsType<List<object?>>(
                Reply(client.CallService("dynamicResourceCacheMgr", "GetESSReserveBankKeys", [(long)SystemId]))
            );
            Assert.Equal(57714L, Assert.Single(keys));
            Assert.Equal(new EssReserveKey(57714, 15), Assert.Single(banks.ReserveKeys(SystemId)));
            Assert.Same(PilotCallResult.None, Call("AttemptLinkToMainBank"));
            var link = Assert.Single(client.Context.Notifications.OfType<EssMainBankLinked>());
            Assert.Equal(SystemId, link.SystemId);
            Assert.Same(PilotCallResult.None, Call("RequestMainBankUnlink"));
            Assert.Equal(EssUnlinkReason.Manual, Assert.Single(client.Context.Notifications.OfType<EssMainBankDisconnected>()).Reason);
            Assert.Equal(Main, banks.Bank(SystemId)!.MainCents);

            QueueAward();
            clock.AdvanceWallTime(TimeSpan.FromSeconds(ActivityRewardTickRules.DefaultIntervalSeconds - EssRules.LinkSeconds));
            Assert.Same(PilotCallResult.None, Call("AttemptLinkToMainBank"));
            clock.AdvanceWallTime(TimeSpan.FromTicks(EssRules.LinkDuration - 1));
            var monitor = client.Services.GetRequiredService<EssMonitor>();
            monitor.Advance(client.Context);
            Assert.Equal(Main, banks.Bank(SystemId)!.MainCents);
            clock.AdvanceWallTime(TimeSpan.FromTicks(1));
            rewards.Advance();
            Assert.Equal(Main * 2, banks.Bank(SystemId)!.MainCents);
            Assert.Same(PilotCallResult.None, Call("RequestMainBankUnlink"));
            Assert.Same(PilotCallResult.None, Call("RequestMainBankUnlink"));
            Assert.Single(client.Context.Notifications.OfType<EssMainBankHackSuccess>());
            Assert.Equal(Main, banks.Bank(SystemId)!.MainCents);
            Assert.Equal(clock.Now + EssRules.AutopaymentInterval, banks.Bank(SystemId)!.AutopayAt);
            Assert.Equal(Stolen, Assert.Single(banks.Thefts(SystemId)).Cents);
            var history = Assert.Single(Assert.IsType<List<object?>>(Reply(Call("GetMainBankTheftsForClientSolarSystem"))));
            Assert.Equal(32_000_000d, Fields(history)["amount"]);
            var reserveHistory = Assert.IsType<List<object?>>(Reply(Call("GetReserveBankTheftsForClientSolarSystem")));
            Assert.Empty(reserveHistory);
            Assert.IsType<PilotCallResult.Failure>(client.CallService("essMgr", "GetReserveBankTheftsForClientSolarSystem", [1L]));
            Assert.Equal(0, wallet.Balance(Thief));
            var cargo = world.Services.GetRequiredService<IPilotInventory>().List(Thief, thief.ShipId);
            Assert.Equal(3, Assert.Single(cargo, item => item.TypeId == 55932).Quantity);
            Assert.Equal(2, Assert.Single(cargo, item => item.TypeId == 55933).Quantity);

            Assert.Same(PilotCallResult.None, Call("AttemptLinkToMainBank"));
            MoveTo(other);
            Assert.Equal(other.Bank.Id, Fields(Reply(Call("GetDataForClientSolarSystem")))["essID"]);
            monitor.Advance(client.Context);
            Assert.Null(banks.Bank(SystemId)!.Link);
            Assert.Equal(EssUnlinkReason.Proximity, client.Context.Notifications.OfType<EssMainBankDisconnected>().Last().Reason);

            MoveTo(site);
            Assert.Same(PilotCallResult.None, Call("AttemptLinkToMainBank"));
            MoveTo(other);
            Assert.Equal(other.Bank.Id, Fields(Reply(Call("GetDataForClientSolarSystem")))["essID"]);
            client.Services.GetRequiredService<PilotUpdateCoordinator>().Disconnect(client.Context);
            Assert.Null(banks.Bank(SystemId)!.Link);
            Assert.Equal(Main, banks.Bank(SystemId)!.MainCents);

            PilotCallResult Call(string method) => client.CallService("essMgr", method, []);

            void MoveTo(EssSite destination)
            {
                world.Store.SetPosition(thief.ShipId, destination.Arrival, destination.SystemId);
                client.Context.ChangeShip(world.Store.FindPilot(1000002)!);
                client.Context.Flight.Snapshot();
            }
        }

        long secondDue = banks.Bank(SystemId)!.AutopayAt!.Value;
        await live.FlushAsync();
        string snapshot = Path.Combine(Path.GetDirectoryName(world.Path)!, "ess-checkpoint.sqlite");
        File.Copy(world.Path, snapshot);
        using var reopened = ServerServices.Build(new(snapshot), clock, liveWorld: true, ess: options);
        var restored = reopened.GetRequiredService<IEncounterSurveillance>();
        var restoredWallet = reopened.GetRequiredService<IPilotWalletReader>();
        Assert.Equal(secondDue, restored.Bank(SystemId)!.AutopayAt);
        Assert.Equal(Stolen, Assert.Single(restored.Thefts(SystemId)).Cents);
        clock.AdvanceWallTime(TimeSpan.FromTicks(secondDue - clock.Now - 1));
        restored.AdvanceAutopay();
        Assert.Equal((Gross - Main) * 2, restoredWallet.Balance(Contributor));
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        restored.AdvanceAutopay();
        restored.AdvanceAutopay();
        Assert.Equal((Gross - Main) * 2 + Main, restoredWallet.Balance(Contributor));
        Assert.Equal(0, restored.Bank(SystemId)!.MainCents);

        void QueueAward()
        {
            using var action = live.Economy.Begin(new(pilots: [Contributor]));
            var npc = action
                .Add(
                    new WorldNpc
                    {
                        TypeId = 30380,
                        SystemId = SystemId,
                        Role = NpcRole.Pirate,
                        UpdatedAt = clock.Now,
                        DestroyedAt = clock.Now,
                    }
                )
                .Entity;
            ActivityRewardTickStore.RecordBounty(action, action.Pilots.Find(Contributor)!, npc, Gross, 0, clock.Now);
            action.Commit();
        }
    }

    private static object? Reply(PilotCallResult result) =>
        BlueMarshal.Decode(BlueMarshal.Encode(Assert.IsType<PilotCallResult.Success>(result).Reply));

    private static Dictionary<string, object?> Fields(object? result) => BlueRead.Fields(result);

    private static void SeedCatalog(CatalogDbContext catalog)
    {
        TestCatalog.SetSystemSecurity(catalog, SystemId, -0.1);
        TestCatalog.SetSystemSecurity(catalog, OtherSystemId, -0.1);
        catalog.Database.ExecuteSqlRaw(
            """
            INSERT OR IGNORE INTO ItemCategory VALUES (2,'Celestial'),(11,'Entity'),(17,'Commodity');
            INSERT OR IGNORE INTO ItemGroup VALUES (4079,'ESS',2),(366,'Acceleration Gate',2),(319,'Beacon',2),
                (1248,'Bond',17),(557,'Pirate',11);
            INSERT OR IGNORE INTO ItemType(Id,Name,GroupId) VALUES (55914,'Encounter Surveillance System',4079),
                (17831,'Acceleration Gate',366),(10645,'Beacon',319),(55930,'100K Bond',1248),
                (55931,'10K Bond',1248),(55932,'10M Bond',1248),(55933,'1M Bond',1248),(30380,'Pirate Rookie',557);
            INSERT OR REPLACE INTO SourceRecord VALUES ('sde/mapSolarSystems','30000142',
                json_object('regionID',10000010,'constellationID',20000001,'securityStatus',-0.1)),
                ('sde/mapSolarSystems','30000144',json_object('regionID',10000010,'constellationID',20000020,'securityStatus',-0.1)),
                ('sde/mapConstellations','20000001',json_object('regionID',10000010)),
                ('sde/mapConstellations','20000020',json_object('regionID',10000010)),('sde/mapRegions','10000010',json_object());
            INSERT OR REPLACE INTO SourceRecord VALUES ('client/typelist','231',json_object('includedTypeIDs',json_array(601))),
                ('client/typelist','372',json_object('includedTypeIDs',json_array(601))),
                ('client/types','55930',json_object('basePrice',100000,'volume',0.01)),
                ('client/types','55931',json_object('basePrice',10000,'volume',0.01)),
                ('client/types','55932',json_object('basePrice',10000000,'volume',0.01)),
                ('client/types','55933',json_object('basePrice',1000000,'volume',0.01)),
                ('client/types','57714',json_object('descriptionID',575817)),
                ('client/localization_fsd_en-us','575817',json_object('text','<a href=showinfo:3//10000010>Tribute</a>')),
                ('client/essreservekeys','1',json_object('keyTypeID',57714,'locationListID',4609,'totalPulses',15));
            INSERT OR REPLACE INTO SourceRecord VALUES ('client/dungeons','8872',
                json_object('connections',json_array(json_object('fromObjectID',1091848,'allowedShipsList',372)),
                'rooms',json_object('27402',json_object('objects',json_object('1091848',json_object('objectID',1091848,
                    'position',json_object('x',10951.513671875,'y',-5316.00390625,'z',0)))),
                '27403',json_object('objects',json_object('1091849',json_object('objectID',1091849,
                    'position',json_object('x',0,'y',0,'z',0)),'1091850',json_object('objectID',1091850,
                    'position',json_object('x',0,'y',0,'z',7500)))))));
            """
        );
    }
}
