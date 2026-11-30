using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Corporations;
using Eden.Protocol.Notifications;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Alliances;
using Eden.Protocol.Tests.Fixtures;
using Eden.Protocol.Tests.Persistence;
using Eden.Protocol.Tests.PilotSessions;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class UpwellOfficeBillingTests
{
    private const long TenantAccount = 1000002;
    private const long Tenant = 90000002;
    private const int LocalNpcStation = 60015159;
    private const long NativeRentalBill = 2;
    private const long NativeOfficeType = 26;
    private const int BillingDivision = CorporationWalletRules.MasterKey + 1;
    private const int HangarDivision = CorporationStorageRules.FirstFlag + 2;
    private const long OpeningFeeIsk = 71_235;
    private const long OpeningFee = OpeningFeeIsk * MarketDefinitions.CentsPerIsk;
    private const long RenewalFeeIsk = 98_765;
    private const long Budget = 50_000_000;

    [Fact]
    public async Task NativeOfficeBillsUseAuthorizedDivisionAndRenewFromSavedDeadlineAfterRestart()
    {
        using Lease lease = new();
        var services = lease.Services;
        var billing = services.GetRequiredService<ICorporationBilling>();
        var wallet = services.GetRequiredService<ICorporationWallet>();
        var invoice = Assert.Single(billing.OfficeInvoices(Tenant));
        Assert.Equal(lease.Office.Id, invoice.OfficeId);
        Assert.Equal(lease.Office.RentedAt, invoice.IssuedAt);
        Assert.Equal(lease.Office.RentedAt + CorporationOfficeBillingRules.PeriodTicks, invoice.DueAt);
        Assert.Equal(OpeningFee, invoice.AmountCents);
        var notification = Assert.Single(services.GetRequiredService<IPilotInbox>().Read(Tenant, new(Group: InboxGroup.Bills)));
        Assert.Equal(InboxNotificationType.OfficeRentalBill, notification.Type);
        var data = Assert.IsType<Dictionary<string, object?>>(InboxNotificationReply.Data(notification).ToBlue());
        Assert.Equal(NativeRentalBill, Convert.ToInt64(data["billTypeID"]));
        Assert.Equal(NativeOfficeType, Convert.ToInt64(data["externalID"]));
        Assert.Equal(lease.Structure.Id, data["externalID2"]);
        Assert.Equal(invoice.DueAt, data["dueDate"]);
        long ownerBalance = wallet.Balance(lease.Host.PilotId, CorporationWalletRules.MasterKey);
        AllianceBillingTests.Fund(lease.Host.Db, lease.TenantCorporation, OpeningFee + 17, BillingDivision);
        long accountant = AddAccountant(lease);
        using (CorporationTestClient debtor = new(lease.Host.Db, TenantAccount, accountant))
        using (CorporationTestClient creditor = new(lease.Host.Db, 1000001))
        {
            var payable = Bill(debtor, "GetCorporationBills");
            var receivable = Bill(creditor, "GetCorporationBillsReceivable");
            foreach (var row in new[] { payable, receivable })
            {
                Assert.Equal(invoice.Id, row["billID"]);
                Assert.Equal(NativeRentalBill, row["billTypeID"]);
                Assert.Equal(lease.TenantCorporation, Convert.ToInt32(row["debtorID"]));
                Assert.Equal(lease.Host.CorporationId, Convert.ToInt32(row["creditorID"]));
                Assert.Equal(OpeningFeeIsk, Convert.ToInt64(row["amount"]));
                Assert.Equal(NativeOfficeType, row["externalID"]);
                Assert.Equal(lease.Structure.Id, row["externalID2"]);
                Assert.Equal(invoice.DueAt, row["dueDateTime"]);
                Assert.Equal(0L, row["paid"]);
            }
            Assert.IsType<PilotCallResult.Failure>(
                creditor.CallService("billMgr", "PayCorporationBill", [invoice.Id, (long)CorporationWalletRules.MasterKey])
            );
            Assert.IsType<PilotCallResult.Failure>(
                debtor.CallService("billMgr", "PayCorporationBill", [invoice.Id, (long)CorporationWalletRules.MasterKey])
            );
            Assert.Equal(OpeningFee + 17, wallet.Balance(Tenant, BillingDivision));
            Assert.Equal(ownerBalance, wallet.Balance(lease.Host.PilotId, CorporationWalletRules.MasterKey));

            services.GetRequiredService<IUpwellOfficeFees>().Save(lease.Host.PilotId, lease.Host.CorporationId, [new(0, RenewalFeeIsk)]);
            Assert.IsType<PilotCallResult.Success>(
                debtor.CallService("billMgr", "PayCorporationBill", [invoice.Id], new() { ["fromAccountKey"] = (long)BillingDivision })
            );
            Assert.Single(debtor.Context.Notifications.OfType<CorporationBillsChanged>());
            Assert.True(billing.PayOfficeInvoice(Tenant, invoice.Id, BillingDivision));
            Assert.Equal(17, wallet.Balance(Tenant, BillingDivision));
            var debit = Assert.Single(wallet.Journal(Tenant, true, BillingDivision));
            Assert.Equal((-OpeningFee, WalletEntryType.OfficeRentalFee), (debit.AmountCents, debit.EntryType));
            Assert.Equal(ownerBalance + OpeningFee, wallet.Balance(lease.Host.PilotId, CorporationWalletRules.MasterKey));
            Assert.Empty(Bills(debtor, "GetCorporationBills"));
            var paid = Bill(creditor, "GetCorporationBillsReceivable");
            Assert.Equal(1L, paid["paid"]);
            Assert.Equal(lease.Host.Clock.Now, paid["paidDateTime"]);
            Assert.Equal((long)lease.TenantCorporation, paid["paidByOwnerID"]);
        }

        await services.GetRequiredService<LiveWorld>().FlushAsync();
        services.Dispose();
        using var reopened = ServerServices.Build(lease.Database, lease.Host.Clock, liveWorld: true);
        var maintenance = reopened.GetRequiredService<ICorporationOfficeBillingMaintenance>();
        lease.Host.Clock.UtcNow = DateTimeOffset.FromFileTime(invoice.DueAt - 1);
        maintenance.Advance(lease.Host.Clock.Now);
        billing = reopened.GetRequiredService<ICorporationBilling>();
        Assert.Empty(billing.OfficeInvoices(Tenant));

        lease.Host.Clock.UtcNow = DateTimeOffset.FromFileTime(invoice.DueAt);
        maintenance.Advance(lease.Host.Clock.Now);
        maintenance.Advance(lease.Host.Clock.Now);
        var renewal = Assert.Single(billing.OfficeInvoices(Tenant));
        Assert.Equal(
            (lease.Office.Id, invoice.DueAt, invoice.DueAt + CorporationOfficeBillingRules.PeriodTicks),
            (renewal.OfficeId, renewal.IssuedAt, renewal.DueAt)
        );
        Assert.NotEqual(invoice.Id, renewal.Id);
        Assert.Equal(RenewalFeeIsk * MarketDefinitions.CentsPerIsk, renewal.AmountCents);
        Assert.Equal(renewal.Id, Assert.Single(billing.OfficeInvoices(lease.Host.PilotId, receivable: true)).Id);
        Assert.Equal(lease.Office.Id, Assert.Single(reopened.GetRequiredService<ICorporationStorage>().Offices(Tenant)).Id);
        wallet = reopened.GetRequiredService<ICorporationWallet>();
        Assert.Equal(17, wallet.Balance(Tenant, BillingDivision));
        Assert.Equal(ownerBalance + OpeningFee, wallet.Balance(lease.Host.PilotId, CorporationWalletRules.MasterKey));
    }

    [Fact]
    public async Task OverdueUpwellOfficeMovesContentsToCorporateAssetSafetyOnceAtTheSavedTick()
    {
        using Lease lease = new();
        var services = lease.Services;
        var invoice = Assert.Single(services.GetRequiredService<ICorporationBilling>().OfficeInvoices(Tenant));
        long material = lease.DepositMaterial();
        var storage = services.GetRequiredService<ICorporationStorage>();
        Assert.Equal(material, Assert.Single(storage.List(Tenant, lease.Office.Id, HangarDivision)).Id);
        lease.DockAtLocalNpcStation();
        var home = services.GetRequiredService<IPilotHomeStation>();
        Assert.Contains(home.Candidates(Tenant), candidate => candidate.Station.Id == lease.Structure.Id && candidate.Remote);
        SetAutomaticPayment(lease);
        AllianceBillingTests.Fund(lease.Host.Db, lease.TenantCorporation, OpeningFee - 1, BillingDivision);
        await services.GetRequiredService<LiveWorld>().FlushAsync();
        services.Dispose();

        using var reopened = ServerServices.Build(lease.Database, lease.Host.Clock, liveWorld: true);
        storage = reopened.GetRequiredService<ICorporationStorage>();
        var safety = reopened.GetRequiredService<IPilotAssetSafety>();
        var maintenance = reopened.GetRequiredService<ICorporationOfficeBillingMaintenance>();
        lease.Host.Clock.UtcNow = DateTimeOffset.FromFileTime(invoice.DueAt - 1);
        maintenance.Advance(lease.Host.Clock.Now);
        Assert.Equal(lease.Office.Id, Assert.Single(storage.Offices(Tenant)).Id);
        Assert.Empty(safety.List(Tenant, corporation: true));

        lease.Host.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.Empty(storage.Offices(Tenant));
        var wrap = Assert.Single(safety.List(Tenant, corporation: true));
        maintenance.Advance(lease.Host.Clock.Now);
        maintenance.Advance(lease.Host.Clock.Now);
        Assert.Equal(wrap, Assert.Single(safety.List(Tenant, corporation: true)));
        Assert.Empty(reopened.GetRequiredService<ICorporationBilling>().OfficeInvoices(Tenant));
        var wallet = reopened.GetRequiredService<ICorporationWallet>();
        Assert.Equal(OpeningFee - 1, wallet.Balance(Tenant, BillingDivision));
        Assert.Empty(wallet.Journal(Tenant, true, BillingDivision));
        home = reopened.GetRequiredService<IPilotHomeStation>();
        Assert.DoesNotContain(home.Candidates(Tenant), candidate => candidate.Station.Id == lease.Structure.Id);
        Assert.Equal(lease.Structure.Id, wrap.StructureId);
        Assert.Equal(invoice.DueAt, wrap.CreatedAt);
        lease.Host.Clock.UtcNow = DateTimeOffset.FromFileTime(wrap.ManualAt);
        Assert.Equal(LocalNpcStation, safety.Deliver(Tenant, wrap.Id, Fixture.SystemId, LocalNpcStation).DestinationId);
        var stored = Assert.Single(safety.Inventory(Tenant, wrap.Id).Items);
        Assert.Equal((material, HangarDivision), (stored.Id, stored.FlagId));
    }

    [Fact]
    public async Task OfflineAutomaticOfficePaymentsCatchUpOncePerPeriodFromTheConfiguredDivision()
    {
        using Lease lease = new();
        var services = lease.Services;
        var invoice = Assert.Single(services.GetRequiredService<ICorporationBilling>().OfficeInvoices(Tenant));
        long ownerBalance = services.GetRequiredService<ICorporationWallet>().Balance(lease.Host.PilotId, CorporationWalletRules.MasterKey);
        SetAutomaticPayment(lease);
        AllianceBillingTests.Fund(lease.Host.Db, lease.TenantCorporation, 3 * OpeningFee + 17, BillingDivision);
        await services.GetRequiredService<LiveWorld>().FlushAsync();
        services.Dispose();

        using var reopened = ServerServices.Build(lease.Database, lease.Host.Clock, liveWorld: true);
        var billing = reopened.GetRequiredService<ICorporationBilling>();
        var maintenance = reopened.GetRequiredService<ICorporationOfficeBillingMaintenance>();
        var wallet = reopened.GetRequiredService<ICorporationWallet>();
        lease.Host.Clock.UtcNow = DateTimeOffset.FromFileTime(invoice.DueAt + CorporationOfficeBillingRules.PeriodTicks + 1);
        maintenance.Advance(lease.Host.Clock.Now);
        var next = Assert.Single(billing.OfficeInvoices(Tenant));
        Assert.Equal(invoice.DueAt + 2 * CorporationOfficeBillingRules.PeriodTicks, next.DueAt);
        Assert.Equal(OpeningFee + 17, wallet.Balance(Tenant, BillingDivision));
        Assert.Equal(Budget - OpeningFee, wallet.Balance(Tenant, CorporationWalletRules.MasterKey));
        Assert.Equal(ownerBalance + 2 * OpeningFee, wallet.Balance(lease.Host.PilotId, CorporationWalletRules.MasterKey));
        Assert.Equal(2, wallet.Journal(Tenant, true, BillingDivision).Count);
        var storage = reopened.GetRequiredService<ICorporationStorage>();
        Assert.Equal(lease.Office.Id, Assert.Single(storage.Offices(Tenant)).Id);
        using (var metrics = SessionPerformance.Begin("idle Upwell office invoices", _ => { }, force: true)!)
        {
            maintenance.Advance(lease.Host.Clock.Now);
            maintenance.Advance(lease.Host.Clock.Now);
            Assert.Equal(0, metrics.Commands);
            Assert.Equal(0, metrics.Connections);
        }
        Assert.Equal(next, Assert.Single(billing.OfficeInvoices(Tenant)));
        Assert.Equal(2, wallet.Journal(Tenant, true, BillingDivision).Count);
    }

    [Fact]
    public async Task Version254GivesExistingUpwellLeaseAFullBillingPeriodWithoutAnotherOpeningDebit()
    {
        using Lease lease = new();
        var services = lease.Services;
        var wallet = services.GetRequiredService<ICorporationWallet>();
        long tenantBalance = wallet.Balance(Tenant, CorporationWalletRules.MasterKey);
        long ownerBalance = wallet.Balance(lease.Host.PilotId, CorporationWalletRules.MasterKey);
        await services.GetRequiredService<LiveWorld>().FlushAsync();
        services.Dispose();

        using (WorldDbContext old = new(lease.Database.Path))
        {
            old.Database.ExecuteSqlRaw("DROP TABLE WorldUpwellOfficeInvoice; PRAGMA user_version=254;");
        }
        lease.Host.Clock.AdvanceWallTime(TimeSpan.FromDays(90));
        WorldInitialization.Initialize(lease.Database, lease.Host.Clock);
        WorldInitialization.Initialize(lease.Database, lease.Host.Clock);
        using (WorldDbContext migrated = new(lease.Database.Path))
        {
            Assert.Equal(WorldMigration.CurrentVersion, migrated.Database.SqlQueryRaw<int>("PRAGMA user_version").AsEnumerable().Single());
        }
        using var reopened = ServerServices.Build(lease.Database, lease.Host.Clock, liveWorld: true);
        var survivor = Assert.Single(reopened.GetRequiredService<ICorporationStorage>().Offices(Tenant));
        Assert.Equal(lease.Office, survivor);
        var invoice = Assert.Single(reopened.GetRequiredService<ICorporationBilling>().OfficeInvoices(Tenant));
        Assert.Equal(lease.Office.Id, invoice.OfficeId);
        Assert.Equal(lease.Host.Clock.Now, invoice.IssuedAt);
        Assert.Equal(lease.Host.Clock.Now + CorporationOfficeBillingRules.PeriodTicks, invoice.DueAt);
        Assert.Equal(lease.Office.FeeCents, invoice.AmountCents);
        Assert.Null(invoice.PaidAt);
        wallet = reopened.GetRequiredService<ICorporationWallet>();
        Assert.Equal(tenantBalance, wallet.Balance(Tenant, CorporationWalletRules.MasterKey));
        Assert.Equal(ownerBalance, wallet.Balance(lease.Host.PilotId, CorporationWalletRules.MasterKey));
    }

    private static Dictionary<string, object?> Bill(CorporationTestClient client, string method) =>
        BlueRead.Fields(Assert.IsType<BlueInstance>(Assert.Single(Bills(client, method))).State);

    private static List<object?> Bills(CorporationTestClient client, string method)
    {
        var result = Assert.IsType<PilotCallResult.Success>(client.CallService("billMgr", method, []));
        return Assert.IsType<List<object?>>(BlueMarshal.Decode(BlueMarshal.Encode(result.Reply)));
    }

    private static long AddAccountant(Lease lease)
    {
        var services = lease.Services;
        long pilot = services
            .GetRequiredService<ICharacterCreation>()
            .Create(TenantAccount, new("Eden Lease Accountant", 1, 1, 1, 64, [1], [2], 18));
        var membership = services.GetRequiredService<ICorporationMembership>();
        var application = membership.Apply(pilot, lease.TenantCorporation, "Lease accounting");
        CorporationApplicationUpdate offered = new(
            application.Id,
            pilot,
            lease.TenantCorporation,
            application.Text,
            CorporationApplicationStatus.Offered,
            "",
            application.AppliedAt
        );
        membership.Update(Tenant, offered);
        membership.Update(pilot, offered with { Status = CorporationApplicationStatus.Joined });
        long roles = (long)(CorporationRole.Accountant | CorporationRole.AccountCanTake2);
        services
            .GetRequiredService<ICorporationRoles>()
            .UpdateMembers(Tenant, [new(pilot, null, null, null, new(roles, 0, 0, 0, 0, 0, 0, 0), null, 0)]);
        return pilot;
    }

    private static void SetAutomaticPayment(Lease lease)
    {
        Dictionary<long, object?> settings = new()
        {
            [lease.TenantCorporation] = new BlueDictionary([("divisionID", (long)BillingDivision), (NativeRentalBill, true)]),
        };
        using CorporationTestClient tenant = new(lease.Host.Db, TenantAccount);
        Assert.IsType<PilotCallResult.Success>(tenant.CallService("billMgr", "SendAutomaticPaySettings", [settings]));
    }

    private sealed class Lease : IDisposable
    {
        private readonly long _tenantShip;
        internal Fixture Host { get; } = new(liveWorld: true);
        internal WorldDatabase Database => new(Host.Db.Path);
        internal ServiceProvider Services => Host.Db.Services;
        internal int TenantCorporation { get; }
        internal StructureSnapshot Structure { get; }
        internal CorporationOffice Office { get; }

        internal Lease()
        {
            HomeStationTestData.PrepareLocations(Host.Db);
            using (CatalogDbContext catalog = new(Database.CatalogPath, writable: true))
            {
                TestCatalog.SetSystemSecurity(catalog, Fixture.SystemId, 0.4);
                const string rentalBill = "{\"billTypeName\":\"Rental Bill\"}";
                catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO SourceRecord VALUES ('client/billtypes','2',{rentalBill})");
            }
            PlayerCorporationTests.Prepare(Host.Db, Tenant);
            TenantCorporation = Services
                .GetRequiredService<IPlayerCorporations>()
                .Create(Tenant, PlayerCorporationTests.Details("Eden Office Tenants", "EOT"))
                .Corporation.Id;
            Structure = Host.Online();
            Host.Structures.SetAccess(Host.PilotId, Structure.Id, true, []);
            Services.GetRequiredService<IUpwellOfficeFees>().Save(Host.PilotId, Host.CorporationId, [new(0, OpeningFeeIsk)]);
            _tenantShip = Host.Db.Store.FindPilot(TenantAccount)!.ShipId;
            Host.Db.Store.SetPosition(_tenantShip, Fixture.Point, Fixture.SystemId);
            Services.GetRequiredService<IStationDocking>().Dock(Tenant, _tenantShip, Structure.Id);
            AllianceBillingTests.Fund(Host.Db, TenantCorporation, Budget);
            var storage = Services.GetRequiredService<ICorporationStorage>();
            Office = storage.Rent(Tenant, storage.Quote(Tenant));
        }

        internal long DepositMaterial()
        {
            long material;
            using (var setup = Services.GetRequiredService<LiveWorld>().Economy.Begin(new(pilots: [Tenant], systems: [Fixture.SystemId])))
            {
                material = setup.NextItemId();
                setup.Add(
                    new OwnedItem
                    {
                        Id = material,
                        OwnerId = Tenant,
                        TypeId = 34,
                        LocationId = Structure.Id,
                        FlagId = (int)InventoryFlag.Hangar,
                        Quantity = 20,
                    }
                );
                setup.Commit();
            }
            Services.GetRequiredService<ICorporationStorage>().Move(Tenant, Office.Id, new([material], Structure.Id, HangarDivision, null));
            return material;
        }

        internal void DockAtLocalNpcStation()
        {
            using CatalogDbContext catalog = new(Database.CatalogPath);
            var station = catalog.RequireStation(LocalNpcStation);
            Host.Db.Store.SetPosition(_tenantShip, new(station.X, station.Y, station.Z), Fixture.SystemId);
            Services.GetRequiredService<IStationDocking>().Dock(Tenant, _tenantShip, LocalNpcStation);
        }

        public void Dispose() => Host.Dispose();
    }
}
