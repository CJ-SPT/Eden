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
using Eden.World.Inventory;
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
    public async Task ReserveKeyOpensFundedWindowAndPulsesSettleOnlyCurrentLinksAcrossCheckpoint()
    {
        const int keyType = 57714;
        const int longKeyType = 57715;
        const long reserveCents = 500_000_000;
        const long firstShare = 7_000_000;
        const long secondShare = 60_000_000;
        TestClock clock = new(new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero));
        EncounterSurveillanceOptions options = new(true, true);
        using TestWorld world = new(clock: clock, liveWorld: true, ess: options);
        WorldDatabase database = new(world.Path);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            SeedCatalog(catalog, extendedReserveKeys: true);
        }
        var banks = world.Services.GetRequiredService<IEncounterSurveillance>();
        var live = world.Services.GetRequiredService<LiveWorld>();
        var inventory = world.Services.GetRequiredService<IPilotInventory>();
        var owner = world.Store.FindPilot(1000001)!;
        var visitor = world.Store.FindPilot(1000002)!;
        var site = banks.Site(SystemId)!;
        using (var action = live.Economy.Begin(new(pilots: [Contributor, Thief], ships: [owner.ShipId, visitor.ShipId])))
        {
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
            ActivityRewardTickStore.RecordBounty(action, action.Pilots.Find(Contributor)!, npc, Gross * 5, 0, clock.Now);
            using CatalogDbContext catalog = new(database.CatalogPath);
            InventoryPersistence.MergeOutput(action, catalog, Contributor, owner.ShipId, (int)InventoryFlag.Cargo, keyType, 2);
            InventoryPersistence.MergeOutput(action, catalog, Thief, visitor.ShipId, (int)InventoryFlag.Cargo, longKeyType, 1);
            action.Commit();
        }
        clock.AdvanceWallTime(TimeSpan.FromSeconds(ActivityRewardTickRules.DefaultIntervalSeconds));
        world.Services.GetRequiredService<IActivityRewardTicks>().Advance();
        Assert.Equal(Main * 5 - reserveCents, banks.Bank(SystemId)!.MainCents);
        Assert.Equal(reserveCents, banks.Bank(SystemId)!.Reserve!.Cents);
        Assert.Equal(1_500_000_000, EssReserveRules.BudgetCents(10, 15));
        Assert.Equal(666_666_667, EssReserveRules.BudgetCents(15, 15));
        world.Store.SetPosition(owner.ShipId, site.Arrival, SystemId);
        world.Store.SetPosition(visitor.ShipId, site.Arrival with { X = site.Arrival.X + 1000 }, SystemId);
        using CorporationTestClient first = new(world, 1000001);
        using CorporationTestClient second = new(world, 1000002);
        first.Context.Flight.Snapshot();
        second.Context.Flight.Snapshot();
        var firstMonitor = first.Services.GetRequiredService<EssMonitor>();
        var secondMonitor = second.Services.GetRequiredService<EssMonitor>();
        Assert.Equal(false, Fields(Reply(first.CallService("machoNet", "GetGlobalConfig", [])))["ess_reserve_disabled"]);
        Assert.IsType<PilotCallResult.Failure>(Call(first, "AttemptLinkToReserveBank"));
        Assert.IsType<PilotCallResult.Failure>(Call(first, "RequestUnlockReserveBank", 57716L));
        Assert.IsType<PilotCallResult.Failure>(Call(second, "RequestUnlockReserveBank", (long)keyType));
        var presence = world.Services.GetRequiredService<IPilotCombatPresence>();
        var outside = site.Arrival with { X = site.Arrival.X + EssRules.LinkRange * 2 };
        presence.Displace(SystemId, owner.ShipId, outside);
        Assert.Equal(site.Arrival, first.Context.Pilot.Position);
        Assert.Equal(outside, presence.FindOnline(SystemId, owner.ShipId)!.Position);
        Assert.IsType<PilotCallResult.Failure>(Call(first, "RequestUnlockReserveBank", (long)keyType));
        Assert.Equal(2, Assert.Single(inventory.List(Contributor, owner.ShipId), item => item.TypeId == keyType).Quantity);
        Assert.Null(banks.Bank(SystemId)!.Reserve!.Window);
        Assert.Empty(first.Context.Notifications.OfType<EssReserveBankUnlocked>());
        presence.Displace(SystemId, owner.ShipId, site.Arrival);
        Assert.Same(PilotCallResult.None, Call(first, "RequestUnlockReserveBank", (long)keyType));
        Assert.IsType<PilotCallResult.Failure>(Call(first, "RequestUnlockReserveBank", (long)keyType));
        Assert.Equal(1, Assert.Single(inventory.List(Contributor, owner.ShipId), item => item.TypeId == keyType).Quantity);
        Assert.Single(first.Context.Notifications.OfType<EssReserveBankUnlocked>());
        secondMonitor.Advance(second.Context);
        Assert.Single(second.Context.Notifications.OfType<EssReserveBankUnlocked>());
        long firstPulse = clock.Now + EssReserveRules.PulseInterval;
        var details = Fields(Reply(first.CallService("dynamicResourceCacheMgr", "GetESSSystemDetails", [(long)SystemId])));
        Assert.Equal(15L, details["totalPulses"]);
        Assert.Equal(900L, details["reserveTimeChosen"]);
        Assert.Equal(1L, details["reserveTimeWindowState"]);

        Assert.Same(PilotCallResult.None, Call(first, "AttemptLinkToReserveBank"));
        Assert.Same(PilotCallResult.None, Call(second, "AttemptLinkToReserveBank"));
        Assert.Equal(true, Reply(Call(first, "IsClientLinkedToReserveBank")));
        Assert.IsType<PilotCallResult.Failure>(Call(first, "AttemptLinkToMainBank"));
        clock.AdvanceWallTime(TimeSpan.FromTicks(EssReserveRules.PulseInterval - 1));
        banks.AdvanceReservePulses();
        Assert.Empty(banks.ReserveThefts(SystemId));
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        banks.AdvanceReservePulses();
        banks.AdvanceReservePulses();
        firstMonitor.Advance(first.Context);
        secondMonitor.Advance(second.Context);
        var initialThefts = banks.ReserveThefts(SystemId);
        Assert.Equal(new[] { Contributor, Thief }, initialThefts.Select(receipt => receipt.PilotId));
        Assert.All(initialThefts, receipt => Assert.Equal((firstShare, firstPulse), (receipt.Cents, receipt.Time)));
        Assert.Equal(7, Assert.Single(inventory.List(Contributor, owner.ShipId), item => item.TypeId == 55931).Quantity);
        Assert.Equal(7, Assert.Single(inventory.List(Thief, visitor.ShipId), item => item.TypeId == 55931).Quantity);

        first.Services.GetRequiredService<PilotUpdateCoordinator>().Disconnect(first.Context);
        Assert.Equal(false, Reply(Call(first, "IsClientLinkedToReserveBank")));
        Assert.Same(PilotCallResult.None, Call(second, "RequestReserveBankUnlink"));
        Assert.Single(second.Context.Notifications.OfType<EssReserveBankDisconnected>());
        Assert.Equal(false, Reply(Call(second, "IsClientLinkedToReserveBank")));
        Assert.Same(PilotCallResult.None, Call(second, "AttemptLinkToReserveBank"));
        clock.AdvanceWallTime(TimeSpan.FromTicks(EssReserveRules.PulseInterval));
        banks.AdvanceReservePulses();
        secondMonitor.Advance(second.Context);
        var nextTheft = banks.ReserveThefts(SystemId)[0];
        Assert.Equal((Thief, secondShare, clock.Now), (nextTheft.PilotId, nextTheft.Cents, nextTheft.Time));
        var history = Assert.IsType<List<object?>>(Reply(Call(second, "GetReserveBankTheftsForClientSolarSystem")));
        Assert.Equal(3, history.Count);
        Assert.Equal(600_000d, Fields(history[0])["amount"]);
        Assert.Equal(7, Assert.Single(inventory.List(Contributor, owner.ShipId), item => item.TypeId == 55931).Quantity);

        await live.FlushAsync();
        string snapshot = Path.Combine(Path.GetDirectoryName(world.Path)!, "ess-reserve-checkpoint.sqlite");
        File.Copy(world.Path, snapshot);
        using var reopened = ServerServices.Build(new(snapshot), clock, liveWorld: true, ess: options);
        var restored = reopened.GetRequiredService<IEncounterSurveillance>();
        var restoredBank = restored.Bank(SystemId)!.Reserve!;
        Assert.Equal(0, restoredBank.LinkCount);
        Assert.Equal(13, restoredBank.Window!.Remaining);
        Assert.Equal(clock.Now + EssReserveRules.PulseInterval, restoredBank.Window.NextPulseAt);
        Assert.Equal(reserveCents - firstShare * 2 - secondShare, restoredBank.Cents);
        clock.AdvanceWallTime(TimeSpan.FromTicks(13 * EssReserveRules.PulseInterval));
        restored.AdvanceReservePulses();
        restored.AdvanceReservePulses();
        var closed = restored.Bank(SystemId)!.Reserve!;
        Assert.Equal(0, closed.Window!.Remaining);
        Assert.Null(closed.Window.NextPulseAt);
        Assert.Equal(restoredBank.Cents, closed.Cents);
        Assert.Equal(3, restored.ReserveThefts(SystemId).Count);

        using CorporationTestClient next = new(reopened, 1000002);
        next.Context.Flight.Snapshot();
        Assert.Same(PilotCallResult.None, Call(next, "RequestUnlockReserveBank", (long)longKeyType));
        var newWindow = restored.Bank(SystemId)!.Reserve!.Window!;
        Assert.Equal(45, newWindow.Remaining);
        Assert.Equal(clock.Now + EssReserveRules.PulseInterval, newWindow.NextPulseAt);
        var restoredInventory = reopened.GetRequiredService<IPilotInventory>();
        Assert.DoesNotContain(restoredInventory.List(Thief, visitor.ShipId), item => item.TypeId == longKeyType);

        static PilotCallResult Call(CorporationTestClient client, string method, params object?[] args) =>
            client.CallService("essMgr", method, args);
    }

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

    private static void SeedCatalog(CatalogDbContext catalog, bool extendedReserveKeys = false)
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
                (55931,'10K Bond',1248),(55932,'10M Bond',1248),(55933,'1M Bond',1248),(30380,'Pirate Rookie',557),
                (57714,'Reserve Security Key',1248);
            INSERT OR IGNORE INTO Region(Id,Name) VALUES (10000010,'Tribute');
            UPDATE Constellation SET RegionId=10000010 WHERE Id=20000020;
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
                ('client/types','57714',json_object('descriptionID',575817,'volume',0.01)),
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
        if (extendedReserveKeys)
        {
            catalog.Database.ExecuteSqlRaw(
                """
                INSERT INTO ItemType(Id,Name,GroupId) VALUES (57715,'NW 45 Reserve Security Key',1248),
                    (57716,'NE 15 Reserve Security Key',1248);
                INSERT INTO SourceRecord VALUES ('client/types','57715',json_object('descriptionID',575817,'volume',0.01)),
                    ('client/types','57716',json_object('descriptionID',575818,'volume',0.01)),
                    ('client/localization_fsd_en-us','575818',json_object('text','<a href=showinfo:3//10000016>Lonetrek</a>')),
                    ('client/essreservekeys','2',json_object('keyTypeID',57715,'locationListID',4609,'totalPulses',45)),
                    ('client/essreservekeys','3',json_object('keyTypeID',57716,'locationListID',4610,'totalPulses',15));
                """
            );
        }
    }
}
